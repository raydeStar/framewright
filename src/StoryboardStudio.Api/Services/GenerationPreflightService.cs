using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;
using System.Text.Json;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Turns the frozen generation packet into an artist-readable dispatch proof.
/// This is deliberately deterministic: it reports what Framewright will send,
/// never a hopeful description of what a model might understand.
/// </summary>
public sealed class GenerationPreflightService(
    StudioDbContext db,
    GenerationOrchestrator orchestrator,
    WorkflowLibrary workflows,
    IConfiguration configuration,
    ComfyUiInstallCheck? installCheck = null,
    GenerationSettingsStore? settings = null)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<RepositoryResult<GenerationPreflightSummary>> InspectAsync(
        Guid manifestId, string adapterId, CancellationToken cancellationToken)
    {
        var manifest = await db.GenerationManifests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == manifestId, cancellationToken);
        if (manifest is null) return RepositoryResult<GenerationPreflightSummary>.NotFound();
        var adapter = orchestrator.ListAdapters().SingleOrDefault(item => item.Id.Equals(adapterId, StringComparison.OrdinalIgnoreCase));
        if (adapter is null) return RepositoryResult<GenerationPreflightSummary>.Invalid("The selected generation adapter is not installed.");

        var project = await db.Projects.AsNoTracking().SingleAsync(item => item.Id == manifest.ProjectId, cancellationToken);
        var bindings = JsonSerializer.Deserialize<AuthorityBinding[]>(manifest.AuthoritiesJson, WebJson) ?? [];
        var referenceRows = new List<(AuthorityBinding Binding, bool HasImage)>();
        foreach (var binding in bindings)
        {
            var version = await db.ReferenceVersions.AsNoTracking().SingleOrDefaultAsync(
                item => item.ReferenceId == binding.Id && item.Version == binding.Version, cancellationToken);
            referenceRows.Add((binding, version?.ImageAssetId is not null));
        }
        // An end to match binds its start draft before every authority.
        var anchor = SceneBlockoutContinuity.Read(manifest.ManifestJson);
        if (anchor is not null) referenceRows.Insert(0, (anchor.Binding, true));

        var currentFrameEdit = GenerationReferenceDispatchPlanner.IsCurrentFrameManifest(manifest.ManifestJson, manifest.CreativeBrief);
        var workflowPath = ResolveWorkflowPath(manifest.CompositionAssetId is not null, adapterId, referenceRows.Any(item => item.HasImage), currentFrameEdit);
        var workflow = ResolveWorkflow(workflowPath);
        var validation = workflow is null ? null : workflows.Validate(workflow);
        var (maxReferences, references) = await PlanReferencesAsync(adapterId, workflowPath, referenceRows, currentFrameEdit, cancellationToken);
        // A follow-motion packet froze its pictures in tag order; say which go.
        var follow = BlockoutMotion.Read(manifest.ManifestJson);
        if (follow is not null)
        {
            var tags = follow.Pictures.Where(item => item.ReferenceId is not null).ToDictionary(item => item.ReferenceId!, item => item.Tag, StringComparer.OrdinalIgnoreCase);
            references = [.. references.Select(item => item with
            {
                WillBindVisually = tags.ContainsKey(item.Id),
                Detail = tags.TryGetValue(item.Id, out var tag) ? $"Sent as {tag}." : "Travels as text only.",
            })];
            maxReferences = 0;
        }

        var checks = new List<GenerationPreflightCheck>();
        var frozenEngine = GenerationReferenceDispatchPlanner.SceneBlockoutAdapter(manifest.ManifestJson);
        if (frozenEngine is not null)
            AddCheck(checks, string.Equals(frozenEngine, adapter.Id, StringComparison.OrdinalIgnoreCase),
                "Prepared for this engine", $"This render from blockout was frozen for {frozenEngine}.");
        if (anchor is not null)
        {
            var start = await db.Assets.AsNoTracking().SingleOrDefaultAsync(item => item.Id == anchor.Image.Id, cancellationToken);
            AddCheck(checks, start is not null && string.Equals(start.ContentHash, anchor.Image.ContentHash, StringComparison.OrdinalIgnoreCase),
                "Start frame is the one it was prepared with", $"This end frame matches start draft v{anchor.CandidateVersion}.");
        }
        var motionEngine = string.Equals(adapter.Id, ComfyUiBlockoutMotionAdapter.AdapterId, StringComparison.OrdinalIgnoreCase);
        if (follow is not null || motionEngine)
            AddCheck(checks, follow is not null && motionEngine, "Prepared for this engine", follow is not null
                ? "This video follows the blockout take; only ComfyUI H3 · follow blockout motion can make it."
                : "This engine makes only videos prepared with Follow blockout motion.");
        if (follow is not null)
        {
            var video = await db.Assets.AsNoTracking().SingleOrDefaultAsync(item => item.Id == follow.ReferenceVideo.Asset.Id, cancellationToken);
            AddCheck(checks, video is not null && string.Equals(video.ContentHash, follow.ReferenceVideo.Asset.ContentHash, StringComparison.OrdinalIgnoreCase),
                "Blockout take is the one it was prepared with",
                $"<Video 1>: {follow.ReferenceVideo.FrameCount} frames at {follow.ReferenceVideo.FramesPerSecond} fps{(follow.Reencoded ? $", re-encoded from the {follow.Take.FramesPerSecond} fps take" : "")}; H3 reads the first {follow.FramesRead}.");
        }
        AddCheck(checks, adapter.Routes.Contains(Enum.Parse<GenerationRoute>(manifest.Route)) && adapter.Purposes.Contains(Enum.Parse<GenerationPurpose>(manifest.Purpose)),
            "Adapter supports this packet", $"{adapter.Name} declares {manifest.Route} / {manifest.Purpose} support.");
        AddCheck(checks, adapter.CanDispatch, "Provider is ready", adapter.Detail);
        AddCheck(checks, manifest.State == ManifestState.Prepared.ToString(), "Packet has not been dispatched", $"Current manifest state: {manifest.State}.");
        if (validation is not null)
            AddCheck(checks, validation.Valid, "Workflow contract is valid", validation.Valid ? validation.Summary : string.Join("; ", validation.Problems));
        // Only once the artist has turned the route on: ask ComfyUI, read-only,
        // whether it has the nodes and model files this exact file selects. A
        // missing file would make ComfyUI refuse the prompt anyway.
        if (installCheck is not null && workflowPath is not null && adapter.CanDispatch
            && Uri.TryCreate(settings?.ComfyUiEndpoint ?? configuration["Integrations:ComfyUi:Endpoint"], UriKind.Absolute, out var endpoint))
        {
            const string title = "ComfyUI has this workflow's nodes and models";
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                var installed = await installCheck.CheckFileAsync(endpoint, workflowPath, adapter.Name, manifest.Purpose == nameof(GenerationPurpose.Video) ? "Video" : "Image", budget.Token);
                checks.Add(new(installed.State switch { "Ready" => "Pass", "Missing" or "Mismatch" => "Block", _ => "Review" }, title, installed.Detail));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                checks.Add(new("Review", title, "ComfyUI took too long to describe its nodes, so the installed models were not confirmed."));
            }

            // H3 can fill a smaller GPU partway through a take and stall for
            // many minutes. Say so before the render, not after: advice only,
            // since the margin is ComfyUI's launch setting, not Framewright's.
            if (adapter.Id.Equals(ComfyUiVideoGenerationAdapter.AdapterId, StringComparison.OrdinalIgnoreCase) || motionEngine)
            {
                using var headroomBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                headroomBudget.CancelAfter(TimeSpan.FromSeconds(5));
                try
                {
                    if (await installCheck.CheckH3HeadroomAsync(endpoint, headroomBudget.Token) is { } headroom) checks.Add(headroom);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    checks.Add(new("Review", ComfyUiHeadroom.Title, "ComfyUI took too long to describe its GPU, so how much memory it keeps free for H3 was not checked."));
                }
            }
        }
        if (references.Count(item => item.HasApprovedImage) > maxReferences && maxReferences > 0)
            checks.Add(new("Review", "Visual reference capacity is bounded", $"{references.Count(item => item.HasApprovedImage)} approved images are available; {maxReferences} fit this workflow. All textual canon still travels."));
        checks.Add(new("Pass", "Project delivery contract attached", $"{project.DeliveryWidth} × {project.DeliveryHeight} at {project.FramesPerSecond} fps ({project.AspectRatio}), {project.ColorSpace}; audio {project.AudioSampleRate / 1000d:0.#} kHz."));
        checks.Add(new("Pass", "Locked rules attached", $"{JsonSerializer.Deserialize<string[]>(manifest.ConstraintsJson)?.Length ?? 0} shot constraints plus immutable authority canon."));

        var summary = new GenerationPreflightSummary(
            manifest.Id,
            manifest.ManifestHash,
            adapter.Id,
            adapter.Name,
            manifest.Route,
            manifest.Purpose,
            workflow?.Id ?? adapter.Id,
            workflow?.Name ?? adapter.Name,
            workflow?.Capabilities ?? [],
            maxReferences,
            manifest.CompositionAssetId is not null,
            references,
            JsonSerializer.Deserialize<string[]>(manifest.ConstraintsJson) ?? [],
            project.DeliveryWidth,
            project.DeliveryHeight,
            project.FramesPerSecond,
            project.ColorSpace,
            project.AudioSampleRate,
            checks,
            checks.All(check => check.State != "Block"));
        return RepositoryResult<GenerationPreflightSummary>.Ok(summary);
    }

    /// <summary>
    /// What a render whose composition is a scene still would bind visually on
    /// one engine, before any packet is prepared: the same workflow choice,
    /// capacity, and planner as <see cref="InspectAsync"/>.
    /// </summary>
    internal async Task<(int MaxReferences, GenerationPreflightReference[] References)> PlanCompositionReferencesAsync(
        string adapterId, IReadOnlyList<(AuthorityBinding Binding, bool HasImage)> referenceRows, CancellationToken cancellationToken)
    {
        var workflowPath = ResolveWorkflowPath(true, adapterId, referenceRows.Any(item => item.HasImage), false);
        return await PlanReferencesAsync(adapterId, workflowPath, referenceRows, false, cancellationToken);
    }

    private static async Task<(int MaxReferences, GenerationPreflightReference[] References)> PlanReferencesAsync(
        string adapterId, string? workflowPath, IReadOnlyList<(AuthorityBinding Binding, bool HasImage)> referenceRows, bool currentFrameEdit, CancellationToken cancellationToken)
    {
        var workflowCapacity = workflowPath is null
            ? 0
            : GenerationReferenceDispatchPlanner.CountComfyVisualSlots(await File.ReadAllTextAsync(workflowPath, cancellationToken));
        var maxReferences = GenerationReferenceDispatchPlanner.CapacityForAdapter(adapterId, workflowCapacity);
        var dispatchPlan = GenerationReferenceDispatchPlanner.Plan(
            referenceRows.Select(item => (item.Binding, item.HasImage)).ToArray(),
            maxReferences,
            currentFrameEdit);
        return (maxReferences, dispatchPlan.Select(item => new GenerationPreflightReference(
            item.Binding.Id,
            item.Binding.Name,
            item.Binding.Category,
            item.Binding.Version,
            item.HasApprovedImage,
            item.WillBindVisually,
            item.Detail)).ToArray());
    }

    private string? ResolveWorkflowPath(bool hasComposition, string adapterId, bool hasVisualReferences, bool currentFrameEdit)
    {
        if (adapterId.Equals(ComfyUiNewAngleAdapter.AdapterId, StringComparison.OrdinalIgnoreCase))
            return ComfyUi.ResolveWorkflowPath(configuration[NewAngle.WorkflowKey]);
        if (adapterId.Equals(ComfyUiBlockoutMotionAdapter.AdapterId, StringComparison.OrdinalIgnoreCase))
            return ComfyUi.ResolveWorkflowPath(configuration[BlockoutMotion.WorkflowKey]);
        if (adapterId.Equals(ComfyUiGenerationAdapter.AdapterId, StringComparison.OrdinalIgnoreCase))
        {
            if (currentFrameEdit)
                return ComfyUi.ResolveWorkflowPath(configuration["Integrations:ComfyUi:ExternalCurrentFrameWorkflowPath"]
                    ?? configuration["Integrations:ComfyUi:ExternalWorkflowPath"]);
            if (hasComposition)
                return ComfyUi.ResolveWorkflowPath(configuration["Integrations:ComfyUi:ExternalWorkflowPath"]);
            if (hasVisualReferences
                && ComfyUi.ResolveWorkflowPath(configuration["Integrations:ComfyUi:ExternalReferenceWorkflowPath"]) is { } referencePath)
                return referencePath;
            return ComfyUi.ResolveWorkflowPath(configuration["Integrations:ComfyUi:ExternalTextWorkflowPath"]);
        }
        if (adapterId.Equals(ComfyUiVideoGenerationAdapter.AdapterId, StringComparison.OrdinalIgnoreCase))
            return ComfyUi.ResolveWorkflowPath(configuration["Integrations:ComfyUi:ExternalVideoWorkflowPath"]);
        return null;
    }

    private WorkflowEntry? ResolveWorkflow(string? workflowPath)
        => workflowPath is null ? null : workflows.FindEntry(workflowPath);

    private static void AddCheck(List<GenerationPreflightCheck> checks, bool pass, string title, string detail)
        => checks.Add(new(pass ? "Pass" : "Block", title, detail));
}
