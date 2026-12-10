using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Render from blockout: a scene still becomes the spatial plan for a finished
/// draft. The plan says what each engine would receive and prepares nothing;
/// preparing freezes one manifest per engine from the still's frozen snapshot,
/// its blocking contract, and its cast. Dispatch, preflight, and import are the
/// ordinary generation path.
/// </summary>
public sealed class SceneBlockoutRenderService(
    StudioDbContext db,
    SceneBlockingService blocking,
    StudioRepository repository,
    GenerationOrchestrator orchestrator,
    GenerationPreflightService preflight)
{
    /// <summary>The engines Regenerate from feedback offers, and so the ones a blockout can use (decision D4).</summary>
    internal static readonly string[] Engines = [ComfyUiGenerationAdapter.AdapterId, OpenAiImageGenerationAdapter.AdapterId, CodexImageGenerationAdapter.AdapterId];

    public async Task<RepositoryResult<SceneBlockoutRenderPlanSummary>> PlanAsync(Guid bindingId, CancellationToken cancellationToken)
    {
        var binding = await db.SceneShotBindings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == bindingId, cancellationToken);
        if (binding is null) return RepositoryResult<SceneBlockoutRenderPlanSummary>.NotFound();
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == binding.ShotId, cancellationToken);
        if (shot is null) return RepositoryResult<SceneBlockoutRenderPlanSummary>.NotFound();
        var derived = await blocking.DeriveAsync(bindingId, cancellationToken);
        if (derived.Value is null) return RepositoryResult<SceneBlockoutRenderPlanSummary>.NotFound();

        // The same references, in the same order, at the same versions as the
        // manifest Render from blockout prepares: the cast in contract order,
        // then the shot's own references.
        var referenceIds = CastReferenceIds(derived.Value)
            .Concat(JsonSerializer.Deserialize<string[]>(shot.ReferenceIdsJson) ?? [])
            .Where(referenceId => !string.IsNullOrWhiteSpace(referenceId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var references = await db.References.AsNoTracking().Where(x => referenceIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var versions = await db.ReferenceVersions.AsNoTracking().Where(x => referenceIds.Contains(x.ReferenceId)).ToListAsync(cancellationToken);
        var rows = referenceIds
            .Select((referenceId, sourceOrder) => (Reference: references.SingleOrDefault(x => string.Equals(x.Id, referenceId, StringComparison.OrdinalIgnoreCase)), SourceOrder: sourceOrder))
            .Where(item => item.Reference is not null)
            .Select(item =>
            {
                var reference = item.Reference!;
                var version = versions.SingleOrDefault(x => x.ReferenceId == reference.Id && x.Version == reference.CurrentVersion);
                return (new AuthorityBinding(reference.Id, reference.Name, reference.Category, reference.CurrentVersion, false, [], item.SourceOrder),
                    version?.ImageAssetId is not null);
            })
            .ToArray();

        var engines = new List<SceneBlockoutEngineSummary>();
        foreach (var adapter in orchestrator.ListAdapters()
            .Where(item => Engines.Contains(item.Id, StringComparer.OrdinalIgnoreCase) && item.Purposes.Contains(GenerationPurpose.Draft))
            .OrderBy(item => Array.FindIndex(Engines, id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase))))
        {
            var (maxReferences, planned) = await preflight.PlanCompositionReferencesAsync(adapter.Id, rows, cancellationToken);
            engines.Add(new SceneBlockoutEngineSummary(adapter.Id, adapter.Name, adapter.CanDispatch, adapter.Detail, maxReferences, planned));
        }
        var currentSceneVersion = await db.Scenes.AsNoTracking().Where(x => x.Id == binding.SceneId).Select(x => (int?)x.Version).SingleOrDefaultAsync(cancellationToken);
        return RepositoryResult<SceneBlockoutRenderPlanSummary>.Ok(new SceneBlockoutRenderPlanSummary(
            binding.Id, binding.ShotId, binding.SceneId, binding.SceneVersion, currentSceneVersion, [.. engines]));
    }

    public async Task<RepositoryResult<GenerationManifestSummary>> PrepareAsync(Guid bindingId, RenderFromBlockoutRequest request, CancellationToken cancellationToken)
    {
        var binding = await db.SceneShotBindings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == bindingId, cancellationToken);
        if (binding is null) return RepositoryResult<GenerationManifestSummary>.NotFound();
        if (!Engines.Contains(request.AdapterId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            return RepositoryResult<GenerationManifestSummary>.Invalid("Render from blockout uses ComfyUI, GPT Image, or Codex ImageGen.");
        var adapter = orchestrator.ListAdapters().SingleOrDefault(item => string.Equals(item.Id, request.AdapterId, StringComparison.OrdinalIgnoreCase));
        if (adapter is null || !adapter.Purposes.Contains(GenerationPurpose.Draft))
            return RepositoryResult<GenerationManifestSummary>.Invalid("The selected engine is not installed for drafts.");
        var route = adapter.Routes.Contains(GenerationRoute.PrecisionDraft) ? GenerationRoute.PrecisionDraft : GenerationRoute.FastDraft;
        var derived = await blocking.DeriveAsync(bindingId, cancellationToken);
        if (derived.Value is null) return RepositoryResult<GenerationManifestSummary>.NotFound();

        return await repository.PrepareManifestAsync(
            binding.ShotId,
            new PrepareGenerationManifestRequest(request.ExpectedShotVersion, 0, route, GenerationPurpose.Draft, binding.StillAssetId, AllowSketchCompositionFallback: false),
            new SceneBlockoutSource(binding.Id, binding.SnapshotHash, binding.SceneId, binding.SceneVersion, binding.StillAssetId,
                derived.Value.Contract, CastReferenceIds(derived.Value), adapter.Id),
            cancellationToken);
    }

    /// <summary>The still's cast in contract order: each framed person's character, then what it wears.</summary>
    internal static string[] CastReferenceIds(SceneBlockingContractSummary contract) => contract.Objects
        .SelectMany(item => new[] { item.CharacterReferenceId, item.WardrobeReferenceId })
        .OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
