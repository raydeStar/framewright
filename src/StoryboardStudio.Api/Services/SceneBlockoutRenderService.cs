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

    public async Task<RepositoryResult<SceneBlockoutRenderPlanSummary>> PlanAsync(Guid bindingId, CancellationToken cancellationToken, Guid? startCandidateId = null)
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
            .ToList();

        // The drafts an end render from this still can match, and the one the
        // engines' lists assume: it comes ahead of every authority.
        var drafts = await BlockoutDraftsAsync(binding.ShotId, cancellationToken);
        var startDrafts = drafts
            .Where(item => item.Binding.SceneId == binding.SceneId && item.Binding.Id != binding.Id)
            .OrderByDescending(item => item.Candidate.Version)
            .Select(item => new SceneBlockoutStartDraftSummary(item.Candidate.Id, item.Candidate.Version, item.Binding.Id,
                item.Binding.StillTime, item.Candidate.AssetId!.Value, $"/api/assets/{item.Candidate.AssetId}/content"))
            .ToArray();
        var start = startCandidateId is { } wanted ? startDrafts.SingleOrDefault(item => item.CandidateId == wanted) : null;
        if (startCandidateId is not null && start is null)
            return RepositoryResult<SceneBlockoutRenderPlanSummary>.Invalid("That start draft cannot be matched from this still.");
        if (start is not null) rows.Insert(0, (SceneBlockoutContinuity.Binding(start.CandidateId, start.Version), true));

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
            binding.Id, binding.ShotId, binding.SceneId, binding.SceneVersion, currentSceneVersion, [.. engines],
            startDrafts, start?.CandidateId));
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

        SceneBlockoutAnchorSource? anchor = null;
        if (request.StartCandidateId is { } startCandidateId)
        {
            var candidate = await db.CandidateVersions.AsNoTracking().SingleOrDefaultAsync(
                x => x.Id == startCandidateId && x.ShotId == binding.ShotId, cancellationToken);
            if (candidate?.AssetId is null)
                return RepositoryResult<GenerationManifestSummary>.Invalid("The start draft must be a finished draft of this shot.");
            var source = (await BlockoutDraftsAsync(binding.ShotId, cancellationToken)).SingleOrDefault(item => item.Candidate.Id == candidate.Id);
            if (source.Binding is null)
                return RepositoryResult<GenerationManifestSummary>.Invalid("The start draft must be rendered from blockout.");
            if (source.Binding.Id == binding.Id)
                return RepositoryResult<GenerationManifestSummary>.Invalid("The start draft came from this same still. Pick a draft rendered from another still.");
            if (source.Binding.SceneId != binding.SceneId)
                return RepositoryResult<GenerationManifestSummary>.Invalid("The start draft must come from a still of the same scene.");
            var (capacity, _) = await preflight.PlanCompositionReferencesAsync(adapter.Id,
                [(SceneBlockoutContinuity.Binding(candidate.Id, candidate.Version), true)], cancellationToken);
            if (capacity < 1)
                return RepositoryResult<GenerationManifestSummary>.Invalid($"{adapter.Name} has no room for a reference picture here, so it cannot match a start frame.");
            var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == candidate.AssetId, cancellationToken);
            if (asset is null) return RepositoryResult<GenerationManifestSummary>.Invalid("The start draft's picture is missing.");
            anchor = new SceneBlockoutAnchorSource(candidate.Id, candidate.Version, source.Binding.Id, asset);
        }

        return await repository.PrepareManifestAsync(
            binding.ShotId,
            new PrepareGenerationManifestRequest(request.ExpectedShotVersion, 0, route, GenerationPurpose.Draft, binding.StillAssetId, AllowSketchCompositionFallback: false),
            new SceneBlockoutSource(binding.Id, binding.SnapshotHash, binding.SceneId, binding.SceneVersion, binding.StillAssetId,
                derived.Value.Contract, CastReferenceIds(derived.Value), adapter.Id, anchor),
            cancellationToken);
    }

    /// <summary>
    /// Every end draft of this shot rendered to match a start draft, with the
    /// motion between their two stills in words, newest first. Reading it
    /// saves nothing; the words are a starting brief the artist may edit.
    /// </summary>
    public async Task<RepositoryResult<SceneBlockoutPairSummary[]>> PairsAsync(Guid shotId, CancellationToken cancellationToken)
    {
        if (!await db.Shots.AsNoTracking().AnyAsync(x => x.Id == shotId, cancellationToken))
            return RepositoryResult<SceneBlockoutPairSummary[]>.NotFound();
        var drafts = await BlockoutDraftsAsync(shotId, cancellationToken);
        var byCandidate = drafts.ToDictionary(item => item.Candidate.Id);
        var stills = new Dictionary<Guid, SceneBlockoutMotion.Still?>();
        var pairs = new List<SceneBlockoutPairSummary>();
        foreach (var end in drafts.Where(item => item.Anchor is not null).OrderByDescending(item => item.Candidate.Version))
        {
            if (!byCandidate.TryGetValue(end.Anchor!.CandidateId, out var start)) continue;
            var from = await StillAsync(start.Binding, stills, cancellationToken);
            var to = await StillAsync(end.Binding, stills, cancellationToken);
            if (from is null || to is null) continue;
            pairs.Add(new SceneBlockoutPairSummary(
                start.Candidate.Id, start.Candidate.Version, start.Binding.Id, start.Binding.StillTime,
                end.Candidate.Id, end.Candidate.Version, end.Binding.Id, end.Binding.StillTime,
                SceneBlockoutMotion.Brief(from, to)));
        }
        return RepositoryResult<SceneBlockoutPairSummary[]>.Ok([.. pairs]);
    }

    private async Task<SceneBlockoutMotion.Still?> StillAsync(SceneShotBindingRecord binding, Dictionary<Guid, SceneBlockoutMotion.Still?> cache, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(binding.Id, out var known)) return known;
        var derived = await blocking.DeriveAsync(binding.Id, cancellationToken);
        SceneBlockoutMotion.Still? still = null;
        if (derived.Value is { } contract)
        {
            using var snapshot = JsonDocument.Parse(binding.SnapshotJson);
            var scene = snapshot.RootElement.GetProperty("scene").Deserialize<SceneSummary>(SnapshotJson);
            var camera = snapshot.RootElement.GetProperty("camera").Deserialize<SceneCameraSummary>(SnapshotJson);
            if (scene is not null && camera is not null) still = SceneBlockoutMotion.At(contract, scene, camera, binding.StillTime);
        }
        cache[binding.Id] = still;
        return still;
    }

    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// This shot's finished drafts that a render from blockout made: each with
    /// the still it came from and, for an end to match, the start draft it was
    /// frozen with. Read from each draft's own frozen manifest.
    /// </summary>
    private async Task<List<(CandidateVersionRecord Candidate, SceneShotBindingRecord Binding, SceneBlockoutContinuity.Anchor? Anchor)>> BlockoutDraftsAsync(
        Guid shotId, CancellationToken cancellationToken)
    {
        var candidates = await db.CandidateVersions.AsNoTracking()
            .Where(x => x.ShotId == shotId && x.AssetId != null && x.SourceManifestId != null)
            .ToListAsync(cancellationToken);
        var manifestIds = candidates.Select(x => x.SourceManifestId!.Value).Distinct().ToArray();
        var manifests = await db.GenerationManifests.AsNoTracking()
            .Where(x => manifestIds.Contains(x.Id))
            .Select(x => new { x.Id, x.ManifestJson })
            .ToDictionaryAsync(x => x.Id, x => x.ManifestJson, cancellationToken);
        var sources = manifests.ToDictionary(item => item.Key, item => SceneBlockoutContinuity.SourceBinding(item.Value));
        var bindingIds = sources.Values.OfType<Guid>().Distinct().ToArray();
        var bindings = await db.SceneShotBindings.AsNoTracking()
            .Where(x => bindingIds.Contains(x.Id) && x.ShotId == shotId)
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var drafts = new List<(CandidateVersionRecord, SceneShotBindingRecord, SceneBlockoutContinuity.Anchor?)>();
        foreach (var candidate in candidates)
        {
            if (sources.GetValueOrDefault(candidate.SourceManifestId!.Value) is not { } bindingId
                || !bindings.TryGetValue(bindingId, out var still)) continue;
            drafts.Add((candidate, still, SceneBlockoutContinuity.Read(manifests[candidate.SourceManifestId!.Value])));
        }
        return drafts;
    }

    /// <summary>The still's cast in contract order: each framed person's character, then what it wears.</summary>
    internal static string[] CastReferenceIds(SceneBlockingContractSummary contract) => contract.Objects
        .SelectMany(item => new[] { item.CharacterReferenceId, item.WardrobeReferenceId })
        .OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
