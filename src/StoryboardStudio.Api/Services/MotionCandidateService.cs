using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// P04 · motion candidates. The artist chooses an ordered plan of actions
/// from a cleared library around one held contact; this service checks it,
/// freezes the inputs, owns one compiler attempt per request, validates what
/// comes back, imports the candidate clip, and keeps the artist's decision.
/// <para>
/// When the compiler offers <c>animation-sequence</c>, an attempt compiles the whole
/// checked plan: <c>animation-recipe</c> binds every clip it plays at the
/// performance's rate, <c>animation-sequence</c> assembles them into one clip from
/// the performance's frame 0 and measures each hand-over, and
/// <c>interaction-candidate</c> holds the contact on that clip. A compiler without it
/// compiles only the span that holds the contact, as before, and says so.
/// </para>
/// <para>
/// The browser sends identifiers and checked numbers only. Library paths,
/// request files and receipts stay here, under the data root, one directory
/// per attempt. An attempt's identity and state are written before the
/// compiler starts, so a restart reconciles that attempt and never starts a
/// second one. Approving a candidate binds nothing: putting it in the
/// performance is a separate, explicit step that writes a new revision.
/// </para>
/// </summary>
public sealed class MotionCandidateService(
    StudioDbContext db,
    IProjectScope projectScope,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ICompilerGateway compiler,
    AssetStore assets,
    SceneService scenes,
    ScenePerformanceService performances,
    MotionCandidateSignal queue,
    TimeProvider timeProvider)
{
    private const string Section = "Integrations:ReferenceAssetCompiler:MotionLibraries";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static class States
    {
        public const string Queued = "Queued";
        public const string Running = "Running";
        public const string Completed = "Completed";
        public const string Refused = "Refused";
        public const string Failed = "Failed";
        public const string Interrupted = "Interrupted";
    }

    public static class Decisions
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
    }

    internal sealed record StoredPlan(MotionPlanSpanSummary[] Spans, MotionTransitionSummary[] Transitions, string[] Notes);
    internal sealed record StoredInputs(MotionCandidateInputsSummary Inputs, MotionCandidateEventSummary[] Events, string[] Parts);
    internal sealed record StoredResult(
        MotionContactMeasureSummary Baseline, MotionContactMeasureSummary Candidate, MotionCandidateEventSummary[] Events,
        bool OnlyChainChanged, bool ModelPreserved, int SkeletonBones, double ClipDuration, MotionSequenceSummary? Sequence = null);
    /// <summary>
    /// What an attempt froze before dispatch. The last four are written only for an
    /// assembled attempt; an attempt frozen before they existed reads them as null and
    /// is the single-span attempt it always was.
    /// </summary>
    internal sealed record Frozen(
        string Directory, string Clip, int SampleRate, int FramesPerSecond, string Opens, string Closes,
        MotionCandidateRequests.Event[] Sent, JsonObject Recipe, JsonObject Interaction, string RecipeSha256,
        JsonObject? Sequence = null, string[]? RecipeClips = null, int? RecipeRate = null,
        MotionCandidateReceipts.PlacedSpan[]? Spans = null)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Assembled => Sequence is not null;
    }

    private MotionLibraryOptions[] Libraries() =>
        configuration.GetSection(Section).Get<MotionLibraryOptions[]>()?.Where(x => !string.IsNullOrWhiteSpace(x.Id)).ToArray() ?? [];

    private string Root => Path.Combine(StudioPaths.ResolveDataRoot(configuration, environment), "motion-candidates");

    /// <summary>What can be made here: the compiler, the libraries and the nine actions.</summary>
    public async Task<MotionLibraryOverview> OverviewAsync(CancellationToken cancellationToken)
    {
        var compilerStatus = await CompilerAsync(cancellationToken);
        var fps = await FramesPerSecondAsync(cancellationToken);
        var libraries = Libraries().Select(library => (library, problems: MotionCandidateCatalog.Problems(library))).ToArray();
        var actions = MotionCandidateCatalog.Actions.Select(action =>
        {
            var sources = libraries
                .Where(x => x.library.Actions.ContainsKey(action.Id))
                .Select(x => MotionCandidateCatalog.Source(x.library, action, x.library.Actions[action.Id], x.problems))
                .ToArray();
            var available = sources.Any(x => x.Available);
            var reason = available ? null
                : sources.Length == 0 ? $"No cleared library covers {action.Label}."
                : $"Every library that covers {action.Label} is unavailable: {sources[0].Unavailable}";
            return new MotionActionSummary(action.Id, action.Label, action.TargetKind, action.Variations, sources, available, reason);
        }).ToArray();
        return new MotionLibraryOverview(
            compilerStatus,
            [.. libraries.Select(x => new MotionLibrarySummary(
                x.library.Id, string.IsNullOrWhiteSpace(x.library.Name) ? x.library.Id : x.library.Name,
                x.library.LicenseId, x.library.SampleRate, x.library.Rig, x.problems.Length == 0, x.problems,
                [.. MotionCandidateCatalog.Rig(x.library.Rig)?.Keys ?? []]))],
            actions, MotionCandidateCatalog.MaxSpans, MotionCandidateCatalog.MaxOverlapFrames(fps),
            MotionCandidateCatalog.Note(compilerStatus.Assembles, compilerStatus.AssemblyUnavailable));
    }

    /// <summary>Checks a plan against the actor's current performance. Writes nothing.</summary>
    public async Task<RepositoryResult<MotionPlanVerdict>> CheckAsync(
        Guid sceneId, Guid instanceId, CheckMotionPlanRequest request, CancellationToken cancellationToken)
    {
        var context = await ContextAsync(sceneId, instanceId, cancellationToken);
        if (context.Error is { } error) return Map<MotionPlanVerdict>(error);
        var library = Libraries().FirstOrDefault(x => x.Id == request.LibraryId?.Trim());
        if (library is null) return RepositoryResult<MotionPlanVerdict>.Invalid("Choose a cleared motion library this workstation has.");
        var contact = context.Payload!.Contacts.FirstOrDefault(x => x.Id == request.ContactId?.Trim());
        var prop = contact is null ? null : context.Instances!.FirstOrDefault(x => x.Id == contact.PropInstanceId);
        var plan = MotionCandidatePlanner.Check(library, MotionCandidateCatalog.Problems(library), context.Payload,
            request.ContactId, request.Spans, prop?.Name ?? "the object", request.Assemble);
        return RepositoryResult<MotionPlanVerdict>.Ok(plan.Verdict);
    }

    public async Task<RepositoryResult<MotionCandidateSummary[]>> ListAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<MotionCandidateSummary[]>.NotFound();
        var rows = await db.MotionCandidates.AsNoTracking()
            .Where(x => x.SceneId == sceneId && x.InstanceId == instanceId).ToArrayAsync(cancellationToken);
        var staleness = await StalenessAsync(sceneId, instanceId, cancellationToken);
        return RepositoryResult<MotionCandidateSummary[]>.Ok([.. rows.OrderByDescending(x => x.Number).Select(x => Describe(x, staleness(x)))]);
    }

    public async Task<RepositoryResult<MotionCandidateSummary>> GetAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var row = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null) return RepositoryResult<MotionCandidateSummary>.NotFound();
        var staleness = await StalenessAsync(row.SceneId, row.InstanceId, cancellationToken);
        return RepositoryResult<MotionCandidateSummary>.Ok(Describe(row, staleness(row)));
    }

    /// <summary>
    /// Freezes one attempt and hands it to the runner. Refuses a stale view,
    /// an unchecked plan and an unavailable compiler, and queues nothing then.
    /// The same idempotency key returns the same attempt.
    /// </summary>
    public async Task<RepositoryResult<MotionCandidateSummary>> CreateAsync(
        Guid sceneId, Guid instanceId, CreateMotionCandidateRequest request, CancellationToken cancellationToken)
    {
        var key = request.IdempotencyKey?.Trim() ?? "";
        if (key.Length is < 8 or > 128) return RepositoryResult<MotionCandidateSummary>.Invalid("A motion candidate request needs an idempotency key of 8 to 128 characters.");
        var requestHash = MotionCandidateRequests.Hash([JsonSerializer.Serialize(request with { IdempotencyKey = "" }, Json), sceneId.ToString(), instanceId.ToString()]);

        var earlier = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (earlier is not null)
        {
            if (earlier.SceneId != sceneId || earlier.InstanceId != instanceId || earlier.RequestHash != requestHash)
                return RepositoryResult<MotionCandidateSummary>.Conflict("That idempotency key already belongs to a different motion candidate.");
            return await GetAsync(earlier.Id, cancellationToken);
        }

        var context = await ContextAsync(sceneId, instanceId, cancellationToken);
        if (context.Error is { } error) return Map<MotionCandidateSummary>(error);
        var (scene, actor, payload, revision) = (context.Scene!, context.Actor!, context.Payload!, context.Revision);
        if (scene.Version != request.ExpectedSceneVersion)
            return RepositoryResult<MotionCandidateSummary>.Conflict(
                $"This scene is now version {scene.Version}. Reopen it before making a candidate, so it is made from the scene you see.");
        if (revision != request.ExpectedPerformanceRevision)
            return RepositoryResult<MotionCandidateSummary>.Conflict(
                $"This performance is now revision {revision}. Reopen it before making a candidate, so it is made from the performance you see.");

        var library = Libraries().FirstOrDefault(x => x.Id == request.LibraryId?.Trim());
        if (library is null) return RepositoryResult<MotionCandidateSummary>.Invalid("Choose a cleared motion library this workstation has.");
        // What the compiler offers decides how the plan is compiled, so it is read
        // before the plan is checked; an unavailable compiler is still reported only
        // after the plan and any correction have been checked.
        var compilerStatus = await CompilerAsync(cancellationToken);
        MotionCandidateRecord? corrected = null;
        if (request.CorrectionOf is { } correctionOfId)
            corrected = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == correctionOfId, cancellationToken);
        // A correction keeps the way its attempt was compiled: one local change, not a new kind of clip.
        // (An attempt for another actor is refused below; it decides nothing here.)
        var assemble = corrected is not null && corrected.SceneId == sceneId && corrected.InstanceId == instanceId
            ? Read<Frozen>(corrected.FrozenJson).Assembled
            : compilerStatus.Assembles;
        var contact = payload.Contacts.FirstOrDefault(x => x.Id == request.ContactId?.Trim());
        var prop = contact is null ? null : context.Instances!.FirstOrDefault(x => x.Id == contact.PropInstanceId);
        var plan = MotionCandidatePlanner.Check(library, MotionCandidateCatalog.Problems(library), payload, request.ContactId, request.Spans, prop?.Name ?? "the object", assemble);
        if (!plan.Verdict.Ok || prop is null)
            return RepositoryResult<MotionCandidateSummary>.Invalid(string.Join(" ", plan.Verdict.Problems.DefaultIfEmpty("The plan holds no contact.")));

        // A correction changes one local thing on an attempt the artist turned
        // down or the compiler refused: the anchor nudge, or the tolerance.
        var adjust = request.AdjustCm ?? [0, 0, 0];
        var tolerance = request.DriftToleranceMm ?? contact!.ToleranceMm;
        if (request.CorrectionOf is not null)
        {
            if (corrected is null || corrected.SceneId != sceneId || corrected.InstanceId != instanceId)
                return RepositoryResult<MotionCandidateSummary>.Invalid("A correction must name an attempt for this actor.");
            if (!(corrected.Decision == Decisions.Rejected || corrected.State == States.Refused))
                return RepositoryResult<MotionCandidateSummary>.Conflict(
                    $"Attempt {corrected.Number} is {Words(corrected)}. Only a rejected or refused attempt is corrected.");
            if (await db.MotionCandidates.AsNoTracking().FirstOrDefaultAsync(x => x.CorrectionOfId == corrected.Id, cancellationToken) is { } already)
                return RepositoryResult<MotionCandidateSummary>.Conflict($"Attempt {corrected.Number} was already corrected by attempt {already.Number}.");
            var before = Read<StoredInputs>(corrected.InputsJson).Inputs;
            if (corrected.ContactId != contact!.Id || corrected.LibraryId != library.Id
                || !Read<StoredPlan>(corrected.PlanJson).Spans.Select(x => (x.ActionId, x.StartFrame, x.EndFrame))
                    .SequenceEqual(plan.Verdict.Spans.Select(x => (x.ActionId, x.StartFrame, x.EndFrame))))
                return RepositoryResult<MotionCandidateSummary>.Invalid(
                    $"A correction keeps attempt {corrected.Number}'s contact, library and plan; only the anchor nudge or the tolerance changes.");
            if (adjust.Length == 3 && before.AdjustCm.Zip(adjust).All(x => Math.Abs(x.First - x.Second) < 1e-9) && Math.Abs(before.DriftToleranceMm - tolerance) < 1e-9)
                return RepositoryResult<MotionCandidateSummary>.Invalid("A correction nudges the anchor or changes the tolerance; this one changes neither.");
        }
        else if (request.AdjustCm is not null || request.DriftToleranceMm is not null)
            return RepositoryResult<MotionCandidateSummary>.Invalid("An anchor nudge or a new tolerance belongs to a correction of an earlier attempt.");
        if (adjust.Length != 3 || adjust.Any(x => !double.IsFinite(x) || Math.Abs(x) > 200))
            return RepositoryResult<MotionCandidateSummary>.Invalid("An anchor nudge is three numbers in centimetres, each within 200.");
        if (!double.IsFinite(tolerance) || tolerance is < 1 or > 50)
            return RepositoryResult<MotionCandidateSummary>.Invalid("A drift tolerance is 1 to 50 millimetres.");

        if (!compilerStatus.Available)
            return RepositoryResult<MotionCandidateSummary>.Unavailable(compilerStatus.Unavailable ?? "The compiler cannot make motion candidates here.");
        if (assemble && !compilerStatus.Assembles)
            return RepositoryResult<MotionCandidateSummary>.Unavailable(
                $"Attempt {corrected!.Number} was assembled from the whole plan, so its correction is assembled too, and the compiler cannot do that here. "
                + (compilerStatus.AssemblyUnavailable ?? "It cannot assemble a plan now."));

        // Freeze: both requests, written into this attempt's own directory.
        var id = Guid.NewGuid();
        var directory = Path.Combine(Root, id.ToString("N"));
        var built = MotionCandidateRequests.Build(id, library, library, actor, prop, payload, plan, adjust, tolerance);
        Directory.CreateDirectory(Path.Combine(directory, "recipe"));
        Directory.CreateDirectory(Path.Combine(directory, "candidate"));
        if (built.Sequence is not null) Directory.CreateDirectory(Path.Combine(directory, "sequence"));
        var recipeBytes = MotionCandidateRequests.Serialize(built.Recipe);
        await File.WriteAllBytesAsync(Path.Combine(directory, "recipe-request.json"), recipeBytes, cancellationToken);
        var opens = built.Interaction["contact"]!["opens"]!.GetValue<string>();
        var closes = built.Interaction["contact"]!["closes"]!.GetValue<string>();
        var frozen = new Frozen(directory, built.Inputs.Clip, built.Inputs.SampleRate, payload.FramesPerSecond, opens, closes,
            built.Sent, built.Recipe, built.Interaction, Sha(recipeBytes),
            built.Sequence, built.Sequence is null ? null : built.RecipeClips, built.Sequence is null ? null : built.RecipeRate,
            built.Sequence is null ? null : [.. plan.Spans!.Select(x => new MotionCandidateReceipts.PlacedSpan(
                MotionCandidateRequests.SpanId(x), x.Span.StartFrame, x.Span.EndFrame, x.Action.Label))]);

        var number = (await db.MotionCandidates.Where(x => x.SceneId == sceneId && x.InstanceId == instanceId)
            .MaxAsync(x => (int?)x.Number, cancellationToken) ?? 0) + 1;
        var now = timeProvider.GetUtcNow();
        var record = new MotionCandidateRecord
        {
            Id = id, ProjectId = projectScope.ProjectId, SceneId = sceneId, InstanceId = instanceId, Number = number,
            CorrectionOfId = corrected?.Id, ContactId = contact!.Id, State = States.Queued,
            Progress = "Queued for the compiler.", Version = 1,
            RecipeRequestId = MotionCandidateRequests.RecipeRequestId(id),
            InteractionRequestId = MotionCandidateRequests.InteractionRequestId(id),
            IdempotencyKey = key, RequestHash = requestHash, SceneVersion = scene.Version, PerformanceRevision = revision,
            InputsHash = built.InputsHash, LibraryId = library.Id,
            LibraryName = string.IsNullOrWhiteSpace(library.Name) ? library.Id : library.Name, LibrarySha256 = library.Sha256.Trim().ToLowerInvariant(),
            PlanJson = JsonSerializer.Serialize(new StoredPlan(plan.Verdict.Spans, plan.Verdict.Transitions, plan.Verdict.Notes), Json),
            InputsJson = JsonSerializer.Serialize(new StoredInputs(built.Inputs, built.Events, built.Parts), Json),
            FrozenJson = JsonSerializer.Serialize(frozen, Json),
            Decision = Decisions.Pending, CreatedAt = now, UpdatedAt = now,
        };
        db.MotionCandidates.Add(record);
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "MotionCandidateSignald", TargetType = "MotionCandidate", TargetId = id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { sceneId, instanceId, number, record.RecipeRequestId, record.InteractionRequestId, correctionOf = corrected?.Id }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            TryDelete(directory);
            var raced = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
            return raced is not null && raced.RequestHash == requestHash
                ? await GetAsync(raced.Id, cancellationToken)
                : RepositoryResult<MotionCandidateSummary>.Conflict("Another candidate was asked for at the same moment. Reopen the list and try again.");
        }
        queue.Enqueue(projectScope.ProjectId, id);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>Approves or rejects a finished attempt, once.</summary>
    public async Task<RepositoryResult<MotionCandidateSummary>> DecideAsync(Guid attemptId, DecideMotionCandidateRequest request, CancellationToken cancellationToken)
    {
        var decision = request.Decision?.Trim() switch
        {
            "Approved" or "Approve" => Decisions.Approved,
            "Rejected" or "Reject" => Decisions.Rejected,
            _ => null,
        };
        if (decision is null) return RepositoryResult<MotionCandidateSummary>.Invalid("A decision is Approved or Rejected.");
        var note = request.Note?.Trim() ?? "";
        if (note.Length > 1000) return RepositoryResult<MotionCandidateSummary>.Invalid("A decision note is at most 1000 characters.");
        if (decision == Decisions.Rejected && note.Length == 0)
            return RepositoryResult<MotionCandidateSummary>.Invalid("Say what is wrong when rejecting, so a correction has something to answer.");
        var row = await db.MotionCandidates.SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null) return RepositoryResult<MotionCandidateSummary>.NotFound();
        if (row.Decision != Decisions.Pending)
            return RepositoryResult<MotionCandidateSummary>.Conflict(
                $"Attempt {row.Number} was already {row.Decision.ToLowerInvariant()}. A decision is final; make a correction instead.");
        if (row.State != States.Completed)
            return RepositoryResult<MotionCandidateSummary>.Conflict($"Attempt {row.Number} is {Words(row)}; only a finished candidate is approved or rejected.");
        var now = timeProvider.GetUtcNow();
        row.Decision = decision;
        row.DecisionNote = note.Length == 0 ? null : note;
        row.DecidedAt = now;
        row.UpdatedAt = now;
        row.Version += 1;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = decision == Decisions.Approved ? "MotionCandidateApproved" : "MotionCandidateRejected",
            TargetType = "MotionCandidate", TargetId = row.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { row.Number, note, row.ClipAssetId, row.ClipContentHash, row.ReceiptSha256 }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return RepositoryResult<MotionCandidateSummary>.Conflict($"Attempt {row.Number} changed while it was being decided. Reopen it.");
        }
        return await GetAsync(row.Id, cancellationToken);
    }

    /// <summary>
    /// Puts an approved candidate into the actor's performance: the actor's
    /// clip binding plays the approved clip, and a new performance revision
    /// records it, both in one transaction against the versions the artist read.
    /// </summary>
    public async Task<RepositoryResult<UsedMotionCandidateSummary>> UseAsync(Guid attemptId, UseMotionCandidateRequest request, CancellationToken cancellationToken)
    {
        var key = request.IdempotencyKey?.Trim() ?? "";
        if (key.Length is < 8 or > 120) return RepositoryResult<UsedMotionCandidateSummary>.Invalid("Using a candidate needs an idempotency key of 8 to 120 characters.");
        var row = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null) return RepositoryResult<UsedMotionCandidateSummary>.NotFound();
        if (row.UseIdempotencyKey == key) return await UsedAsync(row.Id, cancellationToken);
        if (row.UsedInRevision is { } used)
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"Attempt {row.Number} is already in performance revision {used}.");
        if (row.Decision != Decisions.Approved || row.ClipAssetId is null || row.ClipName is null)
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"Attempt {row.Number} is not approved. Approve it before using it in the performance.");
        var staleness = await StalenessAsync(row.SceneId, row.InstanceId, cancellationToken);
        if (staleness(row) is { } stale)
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"Attempt {row.Number} is stale: {stale} It is kept, but not used.");

        var sceneResult = await scenes.GetAsync(row.SceneId, cancellationToken);
        if (sceneResult.Value is not { } scene) return RepositoryResult<UsedMotionCandidateSummary>.NotFound();
        var performance = await performances.GetAsync(row.SceneId, row.InstanceId, cancellationToken);
        if (performance.Value is not { } current) return Map<UsedMotionCandidateSummary>(performance);
        if (scene.Version != request.ExpectedSceneVersion)
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"This scene is now version {scene.Version}. Reopen it before using the candidate.");
        if (current.Revision != request.ExpectedPerformanceRevision)
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"This performance is now revision {current.Revision}. Reopen it before using the candidate.");

        var clips = await assets.RigAndClipsAsync(row.ClipAssetId.Value, cancellationToken);
        var clip = clips?.Clips.FirstOrDefault(x => x.Name == row.ClipName);
        if (clip is null) return RepositoryResult<UsedMotionCandidateSummary>.Unavailable("The approved clip cannot be read from the library any more.");
        // A new binding plays under scene motion; nothing new is bound under the legacy rules.
        var binding = new SceneClipBindingSummary(row.ClipAssetId.Value, row.ClipName, null, 0, clip.Duration, 1, 0, false,
            nameof(ClipRootMotion.Hold));
        var save = new SaveSceneRequest(scene.Version, scene.Name, scene.Camera, scene.Environment,
            [.. scene.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale,
                x.Placeholder, x.Id == row.InstanceId ? binding : x.Clip, x.Motion))]);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var savedScene = await scenes.SaveAsync(row.SceneId, save, cancellationToken);
        if (savedScene.Value is not { } nextScene)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return Map<UsedMotionCandidateSummary>(savedScene);
        }
        var span = current.Payload.Spans[0] with
        {
            ClipAssetId = binding.ClipAssetId, ClipName = binding.ClipName, SourceIn = 0, SourceOut = clip.Duration, Speed = 1,
            Loop = false, RootMotion = binding.RootMotion,
            MotionVersion = nextScene.Instances.Single(x => x.Id == row.InstanceId).Clip?.MotionVersion ?? SceneMotion.CurrentVersion,
        };
        var saved = await performances.SaveAsync(row.SceneId, row.InstanceId,
            new SaveScenePerformanceRequest(nextScene.Version, current.Revision, $"{key}:performance", current.Payload with { Spans = [span] }),
            $"Motion candidate {row.Number}", cancellationToken);
        if (saved.Value is not { } nextPerformance)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return Map<UsedMotionCandidateSummary>(saved);
        }
        var tracked = await db.MotionCandidates.SingleAsync(x => x.Id == row.Id, cancellationToken);
        tracked.UsedInRevision = nextPerformance.Revision;
        tracked.UseIdempotencyKey = key;
        tracked.UpdatedAt = timeProvider.GetUtcNow();
        tracked.Version += 1;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "MotionCandidateUsed", TargetType = "MotionCandidate", TargetId = row.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { row.Number, revision = nextPerformance.Revision, row.ClipAssetId, row.ClipContentHash }),
            CreatedAt = tracked.UpdatedAt,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return RepositoryResult<UsedMotionCandidateSummary>.Conflict($"Attempt {row.Number} changed while it was being used. Reopen it.");
        }
        return await UsedAsync(row.Id, cancellationToken);
    }

    private async Task<RepositoryResult<UsedMotionCandidateSummary>> UsedAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var attempt = await GetAsync(attemptId, cancellationToken);
        if (attempt.Value is not { } summary) return Map<UsedMotionCandidateSummary>(attempt);
        var scene = await scenes.GetAsync(summary.SceneId, cancellationToken);
        var performance = await performances.GetAsync(summary.SceneId, summary.InstanceId, cancellationToken);
        return scene.Value is null || performance.Value is null
            ? RepositoryResult<UsedMotionCandidateSummary>.NotFound()
            : RepositoryResult<UsedMotionCandidateSummary>.Ok(new UsedMotionCandidateSummary(summary, scene.Value, performance.Value));
    }

    // ---- The runner's side: one owned attempt, run once, delivered once. ----

    /// <summary>Runs a queued attempt through both stages. An attempt that is not queued is left alone.</summary>
    internal async Task RunAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var row = await db.MotionCandidates.SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null || row.State != States.Queued) return;
        // Running is written before the compiler is started, so a restart
        // knows this attempt may have reached it and never starts it again.
        if (!await MoveAsync(row, States.Running, "Binding the library: animation-recipe.", cancellationToken)) return;
        var frozen = Read<Frozen>(row.FrozenJson);
        var library = Libraries().FirstOrDefault(x => x.Id == row.LibraryId);
        var problems = library is null ? ["it is no longer configured."] : MotionCandidateCatalog.Problems(library);
        if (library is null || problems.Length > 0
            || !string.Equals(library.Sha256?.Trim(), row.LibrarySha256, StringComparison.OrdinalIgnoreCase))
        {
            await FinishAsync(row, States.Failed,
                failure: $"The cleared library changed after this attempt was frozen, so nothing was sent: {string.Join(" ", problems.DefaultIfEmpty("its hash changed."))}",
                cancellationToken: cancellationToken);
            return;
        }

        var recipeOut = Path.Combine(frozen.Directory, "recipe", "recipe.json");
        var recipeReport = Path.Combine(frozen.Directory, "recipe", "receipt.json");
        var recipeRun = await compiler.RunStageAsync(MotionCandidateRequests.RecipeStage,
            Path.Combine(frozen.Directory, "recipe-request.json"), recipeOut, recipeReport, cancellationToken);
        if (!recipeRun.Ok)
        {
            await StageEndedAsync(row, recipeRun, "binding the library", cancellationToken);
            return;
        }
        var (recipe, recipeJson, recipeError) = ReadRecipe(row, frozen, library, recipeRun.ReceiptJson);
        if (recipe is null)
        {
            await FinishAsync(row, States.Failed, failure: $"The compiler's recipe receipt failed a check: {recipeError}", cancellationToken: cancellationToken);
            return;
        }
        row.RecipeReceiptJson = recipeJson;

        // Assembled: the whole plan becomes one clip, and the contact is held on it.
        var heldRecipe = recipeOut;
        if (frozen.Assembled)
        {
            if (!await MoveAsync(row, States.Running, "Assembling the plan: animation-sequence.", cancellationToken)) return;
            var sequence = (JsonObject)frozen.Sequence!.DeepClone();
            sequence["recipe"] = new JsonObject { ["path"] = recipeOut, ["sha256"] = MotionCandidateCatalog.FreshSha256(recipeOut) };
            var sequenceRequest = Path.Combine(frozen.Directory, "sequence-request.json");
            await File.WriteAllBytesAsync(sequenceRequest, MotionCandidateRequests.Serialize(OrderedSequence(sequence)), cancellationToken);
            heldRecipe = Path.Combine(frozen.Directory, "sequence", "recipe.json");
            var sequenceRun = await compiler.RunStageAsync(MotionCandidateRequests.SequenceStage, sequenceRequest,
                heldRecipe, Path.Combine(frozen.Directory, "sequence", "receipt.json"), cancellationToken);
            if (!sequenceRun.Ok)
            {
                await StageEndedAsync(row, sequenceRun, "assembling the plan", cancellationToken);
                return;
            }
            var (assembled, _, sequenceError) = ReadSequence(row, frozen, sequenceRun.ReceiptJson);
            if (assembled is null)
            {
                await FinishAsync(row, States.Failed, failure: $"The compiler's sequence receipt failed a check: {sequenceError} Nothing was sent to hold the contact.",
                    cancellationToken: cancellationToken);
                return;
            }
        }
        if (!await MoveAsync(row, States.Running, "Holding the contact: interaction-candidate.", cancellationToken)) return;

        var interaction = (JsonObject)frozen.Interaction.DeepClone();
        interaction["recipe"] = new JsonObject { ["path"] = heldRecipe, ["sha256"] = MotionCandidateCatalog.FreshSha256(heldRecipe) };
        var requestPath = Path.Combine(frozen.Directory, "interaction-request.json");
        await File.WriteAllBytesAsync(requestPath, MotionCandidateRequests.Serialize(Ordered(interaction)), cancellationToken);
        var run = await compiler.RunStageAsync(MotionCandidateRequests.InteractionStage, requestPath,
            Path.Combine(frozen.Directory, "candidate", "candidate.glb"), Path.Combine(frozen.Directory, "candidate", "receipt.json"), cancellationToken);
        if (!run.Ok)
        {
            await StageEndedAsync(row, run, "holding the contact", cancellationToken);
            return;
        }
        await DeliverAsync(row.Id, adopted: false, run.ReceiptJson, cancellationToken);
    }

    /// <summary>
    /// Validates and imports a finished candidate, exactly once. A second
    /// delivery of the same attempt finds it already finished and changes nothing.
    /// </summary>
    internal async Task DeliverAsync(Guid attemptId, bool adopted, string? reportedReceipt, CancellationToken cancellationToken)
    {
        var row = await db.MotionCandidates.SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null || row.State != States.Running) return;
        var frozen = Read<Frozen>(row.FrozenJson);
        var library = Libraries().FirstOrDefault(x => x.Id == row.LibraryId);
        if (library is null)
        {
            await FinishAsync(row, States.Failed, failure: "The cleared library went away before the candidate could be checked.", cancellationToken: cancellationToken);
            return;
        }
        if (row.RecipeReceiptJson is null)
        {
            var (_, recipeJson, recipeError) = ReadRecipe(row, frozen, library, null);
            if (recipeJson is null)
            {
                await FinishAsync(row, States.Failed, failure: $"The compiler's recipe receipt failed a check: {recipeError}", cancellationToken: cancellationToken);
                return;
            }
            row.RecipeReceiptJson = recipeJson;
        }
        var (recipeCheck, _) = CheckRecipe(row.RecipeReceiptJson, row, frozen, library,
            MotionCandidateCatalog.FreshSha256(Path.Combine(frozen.Directory, "recipe", "recipe.json")) ?? "");
        if (recipeCheck is null)
        {
            await FinishAsync(row, States.Failed, failure: "The compiler's recipe no longer matches its receipt.", cancellationToken: cancellationToken);
            return;
        }
        MotionSequenceSummary? sequenceSummary = null;
        var heldRecipe = Path.Combine(frozen.Directory, "recipe", "recipe.json");
        if (frozen.Assembled)
        {
            var (assembled, _, sequenceError) = ReadSequence(row, frozen, null);
            if (assembled is null)
            {
                await FinishAsync(row, States.Failed, failure: $"The compiler's sequence receipt failed a check: {sequenceError} The candidate was not imported.",
                    cancellationToken: cancellationToken);
                return;
            }
            sequenceSummary = assembled;
            heldRecipe = Path.Combine(frozen.Directory, "sequence", "recipe.json");
        }

        var output = Path.Combine(frozen.Directory, "candidate", "candidate.glb");
        var report = Path.Combine(frozen.Directory, "candidate", "receipt.json");
        var receiptBytes = File.Exists(report) ? await File.ReadAllBytesAsync(report, cancellationToken)
            : reportedReceipt is null ? null : System.Text.Encoding.UTF8.GetBytes(reportedReceipt);
        if (receiptBytes is null)
        {
            await FinishAsync(row, States.Failed, failure: "The compiler finished without a receipt, so the candidate was not imported.", cancellationToken: cancellationToken);
            return;
        }
        var receipt = System.Text.Encoding.UTF8.GetString(receiptBytes);
        var outputSha = MotionCandidateCatalog.FreshSha256(output);
        var requestSha = MotionCandidateCatalog.FreshSha256(Path.Combine(frozen.Directory, "interaction-request.json"));
        var recipeSha = MotionCandidateCatalog.FreshSha256(heldRecipe);
        if (outputSha is null || requestSha is null || recipeSha is null)
        {
            await FinishAsync(row, States.Failed, failure: "The candidate's files are incomplete, so nothing was imported.", cancellationToken: cancellationToken);
            return;
        }
        var (checkedResult, error) = MotionCandidateReceipts.CheckInteraction(receipt, row.InteractionRequestId, requestSha, recipeSha, outputSha,
            recipeCheck.BoneCount, frozen.Clip, frozen.SampleRate, frozen.FramesPerSecond, frozen.Sent, frozen.Opens, frozen.Closes);
        if (checkedResult is null)
        {
            await FinishAsync(row, States.Failed, receipt: receipt, receiptBytes: receiptBytes,
                failure: $"The compiler's candidate receipt failed a check: {error} The candidate was not imported.", cancellationToken: cancellationToken);
            return;
        }

        // The candidate enters the library through the same gate an imported
        // model does, content-addressed: the same bytes are one asset.
        var actorName = await db.SceneInstances.AsNoTracking().Where(x => x.Id == row.InstanceId).Select(x => x.Name).FirstOrDefaultAsync(cancellationToken) ?? "Actor";
        await using var stream = File.OpenRead(output);
        var imported = await assets.ImportGeneratedModelAsync(stream, $"{actorName} motion candidate {row.Number}.glb", stream.Length, cancellationToken, "Motion candidate");
        if (imported.Value is not { } asset || !string.Equals(asset.ContentHash, outputSha, StringComparison.OrdinalIgnoreCase))
        {
            await FinishAsync(row, States.Failed, receipt: receipt, receiptBytes: receiptBytes,
                failure: $"The candidate could not be imported: {imported.Error ?? "its bytes changed while importing."}", cancellationToken: cancellationToken);
            return;
        }
        var clips = await assets.RigAndClipsAsync(asset.Id, cancellationToken);
        var clip = clips?.Clips.FirstOrDefault(x => x.Name == frozen.Clip);
        if (clip is null)
        {
            await FinishAsync(row, States.Failed, receipt: receipt, receiptBytes: receiptBytes,
                failure: $"The candidate file does not hold the clip {frozen.Clip}.", cancellationToken: cancellationToken);
            return;
        }

        var inputs = Read<StoredInputs>(row.InputsJson);
        var events = inputs.Events.Select(x =>
            frozen.Sent.Any(s => s.Name == x.Id) && checkedResult.Events.TryGetValue(x.Id, out var placed)
                ? x with { OutputFrame = placed.OutputFrame, Covered = placed.Covered, Note = placed.Note ?? x.Note }
                : x).ToArray();
        var result = new StoredResult(checkedResult.Baseline, checkedResult.Candidate, events, checkedResult.OnlyChainChanged,
            checkedResult.ModelPreserved, checkedResult.SkeletonBones, clip.Duration, sequenceSummary);
        row.ClipAssetId = asset.Id;
        row.ClipName = clip.Name;
        row.ClipContentHash = asset.ContentHash;
        row.Adopted = adopted;
        row.ResultJson = JsonSerializer.Serialize(result, Json);
        await FinishAsync(row, States.Completed, receipt: receipt, receiptBytes: receiptBytes, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// After a restart: a queued or running attempt is adopted only when its
    /// own finished output and receipt are there and answer its own request;
    /// otherwise it is interrupted. Nothing is ever started again by itself.
    /// </summary>
    internal async Task ReconcileAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var row = await db.MotionCandidates.SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null) return;
        if (row.State == States.Queued)
        {
            await FinishAsync(row, States.Interrupted,
                failure: "Framewright stopped before the compiler was started. Nothing was sent; make the candidate again if you still want it.",
                cancellationToken: cancellationToken);
            return;
        }
        if (row.State != States.Running) return;
        var frozen = Read<Frozen>(row.FrozenJson);
        var report = Path.Combine(frozen.Directory, "candidate", "receipt.json");
        var output = Path.Combine(frozen.Directory, "candidate", "candidate.glb");
        if (File.Exists(report) && File.Exists(output))
        {
            var answered = MotionCandidateReceipts.RequestId(await File.ReadAllTextAsync(report, cancellationToken));
            if (answered == row.InteractionRequestId)
            {
                await DeliverAsync(row.Id, adopted: true, null, cancellationToken);
                return;
            }
            await FinishAsync(row, States.Interrupted,
                failure: "Framewright stopped while the compiler was running. A receipt was found, but it answers another request, so it was not adopted and nothing was resubmitted.",
                cancellationToken: cancellationToken);
            return;
        }
        await FinishAsync(row, States.Interrupted,
            failure: "Framewright stopped while the compiler was running, and no finished candidate was found. Nothing was resubmitted; make the candidate again if you still want it.",
            cancellationToken: cancellationToken);
    }

    /// <summary>An attempt the runner could not finish because of an error here: failed, and never resubmitted.</summary>
    internal async Task EscapedAsync(Guid attemptId, string message, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var row = await db.MotionCandidates.SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (row is null || row.State is not (States.Queued or States.Running)) return;
        await FinishAsync(row, States.Failed,
            failure: $"The attempt stopped on an error in Framewright ({message}). Nothing was resubmitted.", cancellationToken: cancellationToken);
    }

    /// <summary>Attempts a restart must reconcile, across every project.</summary>
    internal async Task<(Guid ProjectId, Guid AttemptId)[]> UnfinishedAsync(CancellationToken cancellationToken) =>
        [.. (await db.MotionCandidates.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.State == States.Queued || x.State == States.Running)
                .Select(x => new { x.ProjectId, x.Id }).ToArrayAsync(cancellationToken))
            .Select(x => (x.ProjectId, x.Id))];

    private async Task StageEndedAsync(MotionCandidateRecord row, CompilerStageRun run, string doing, CancellationToken cancellationToken)
    {
        // A stage that never started is a failure of this workstation; one that
        // ran and said no is the compiler's refusal, kept in its own words.
        if (run.ExitCode < 0)
            await FinishAsync(row, States.Failed, failure: $"The compiler could not be run while {doing}: {run.Error}", cancellationToken: cancellationToken);
        else
            await FinishAsync(row, States.Refused, refusal: run.Error ?? $"The compiler refused while {doing}.", cancellationToken: cancellationToken);
    }

    private static (MotionCandidateReceipts.Recipe? Recipe, string? Json, string? Error) ReadRecipe(
        MotionCandidateRecord row, Frozen frozen, MotionLibraryOptions library, string? reported)
    {
        var recipeOut = Path.Combine(frozen.Directory, "recipe", "recipe.json");
        var report = Path.Combine(frozen.Directory, "recipe", "receipt.json");
        var json = File.Exists(report) ? File.ReadAllText(report) : reported;
        if (json is null) return (null, null, "the compiler wrote no recipe receipt.");
        if (MotionCandidateCatalog.FreshSha256(recipeOut) is not { } recipeSha) return (null, null, "the compiler wrote no recipe.");
        var (recipe, error) = CheckRecipe(json, row, frozen, library, recipeSha);
        return (recipe, recipe is null ? null : json, error);
    }

    /// <summary>An assembled attempt's recipe binds every clip the plan plays at the performance's rate; a single-span attempt's, its one clip at the library's.</summary>
    private static (MotionCandidateReceipts.Recipe? Recipe, string? Error) CheckRecipe(
        string json, MotionCandidateRecord row, Frozen frozen, MotionLibraryOptions library, string recipeSha) =>
        frozen.Assembled
            ? MotionCandidateReceipts.CheckRecipe(json, row.RecipeRequestId, recipeSha, library, frozen.RecipeClips!, frozen.RecipeRate!.Value)
            : MotionCandidateReceipts.CheckRecipe(json, row.RecipeRequestId, recipeSha, library, frozen.Clip);

    /// <summary>Reads and checks an assembled attempt's sequence receipt, from disk when it is there.</summary>
    private static (MotionSequenceSummary? Sequence, string? Json, string? Error) ReadSequence(MotionCandidateRecord row, Frozen frozen, string? reported)
    {
        var report = Path.Combine(frozen.Directory, "sequence", "receipt.json");
        var bytes = File.Exists(report) ? File.ReadAllBytes(report) : reported is null ? null : System.Text.Encoding.UTF8.GetBytes(reported);
        if (bytes is null) return (null, null, "the compiler wrote no sequence receipt.");
        var requestSha = MotionCandidateCatalog.FreshSha256(Path.Combine(frozen.Directory, "sequence-request.json"));
        var inputSha = MotionCandidateCatalog.FreshSha256(Path.Combine(frozen.Directory, "recipe", "recipe.json"));
        var outputSha = MotionCandidateCatalog.FreshSha256(Path.Combine(frozen.Directory, "sequence", "recipe.json"));
        if (requestSha is null || inputSha is null || outputSha is null) return (null, null, "the sequence's files are incomplete.");
        var json = System.Text.Encoding.UTF8.GetString(bytes);
        var (sequence, error) = MotionCandidateReceipts.CheckSequence(json, MotionCandidateRequests.SequenceRequestId(row.Id), requestSha, inputSha, outputSha,
            frozen.Clip, frozen.FramesPerSecond, frozen.Spans!, frozen.Sent);
        return sequence is null ? (null, null, error) : (sequence with { ReceiptSha256 = Sha(bytes) }, json, null);
    }

    private async Task<bool> MoveAsync(MotionCandidateRecord row, string state, string progress, CancellationToken cancellationToken)
    {
        row.State = state;
        row.Progress = progress;
        row.UpdatedAt = timeProvider.GetUtcNow();
        row.Version += 1;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private async Task FinishAsync(
        MotionCandidateRecord row, string state, string? refusal = null, string? failure = null,
        string? receipt = null, byte[]? receiptBytes = null, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        row.State = state;
        row.Progress = state switch
        {
            States.Completed => row.Adopted ? "Finished; adopted after a restart." : "Finished.",
            States.Refused => "Refused by the compiler.",
            States.Interrupted => "Interrupted.",
            _ => "Failed.",
        };
        row.Refusal = refusal;
        row.Failure = failure;
        if (receipt is not null)
        {
            row.ReceiptJson = receipt;
            row.ReceiptSha256 = receiptBytes is null ? null : Sha(receiptBytes);
        }
        row.CompletedAt = now;
        row.UpdatedAt = now;
        row.Version += 1;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = $"MotionCandidate{state}", TargetType = "MotionCandidate", TargetId = row.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { row.Number, row.InteractionRequestId, row.ClipAssetId, row.ClipContentHash, row.ReceiptSha256, row.Adopted, refusal, failure }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
    }

    // ---- Reading what is there now. ----

    private sealed record Context(
        SceneRecord? Scene, SceneInstanceRecord? Actor, SceneInstanceRecord[]? Instances,
        ScenePerformancePayloadV1? Payload, int Revision, (RepositoryResultKind Kind, string? Message)? Error);

    private async Task<Context> ContextAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return new(null, null, null, null, 0, (RepositoryResultKind.NotFound, null));
        var instances = await db.SceneInstances.AsNoTracking().Where(x => x.SceneId == sceneId).ToArrayAsync(cancellationToken);
        var actor = instances.FirstOrDefault(x => x.Id == instanceId);
        if (actor is null) return new(null, null, null, null, 0, (RepositoryResultKind.NotFound, null));
        var performance = await db.ScenePerformances.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SceneId == sceneId && x.InstanceId == instanceId, cancellationToken);
        if (performance is null)
            return new(scene, actor, instances, null, 0, (RepositoryResultKind.Invalid,
                $"{actor.Name} has no saved performance yet. Save a performance with a contact before making a motion candidate."));
        var head = await db.ScenePerformanceRevisions.AsNoTracking().SingleAsync(x => x.Id == performance.HeadRevisionId, cancellationToken);
        var payload = JsonSerializer.Deserialize<ScenePerformancePayloadV1>(head.PayloadJson, Json)!;
        return new(scene, actor, instances, payload, performance.Revision, null);
    }

    /// <summary>
    /// Whether an attempt still describes the scene: its frozen facts are
    /// compared with the scene as it is now, and the first difference is named.
    /// A stale attempt is kept and shown, never promoted.
    /// </summary>
    private async Task<Func<MotionCandidateRecord, string?>> StalenessAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var context = await ContextAsync(sceneId, instanceId, cancellationToken);
        return row =>
        {
            if (context.Payload is null || context.Actor is null) return "the actor's performance is gone.";
            var frozen = Read<StoredInputs>(row.InputsJson);
            var contact = context.Payload.Contacts.FirstOrDefault(x => x.Id == row.ContactId);
            if (contact is null) return "the contact it holds is no longer in the performance.";
            var prop = context.Instances!.FirstOrDefault(x => x.Id == contact.PropInstanceId);
            if (prop is null) return "the object it holds is no longer in the scene.";
            var plan = Read<StoredPlan>(row.PlanJson);
            // The beats the compiler was given: those inside the compiled spans, all of them for an assembled plan.
            var compiled = plan.Spans.Where(x => x.Compiled).ToArray();
            var events = compiled.Length == 0 ? []
                : context.Payload.Events.Where(x => x.Frame >= compiled.Min(c => c.StartFrame) && x.Frame <= compiled.Max(c => c.EndFrame));
            var now = MotionCandidateRequests.Parts(context.Actor, prop, contact, events, context.Payload.FramesPerSecond);
            return MotionCandidateRequests.Changed(frozen.Parts, now) is { } reason ? $"since it was made, {reason}." : null;
        };
    }

    private static MotionCandidateSummary Describe(MotionCandidateRecord row, string? stale)
    {
        var plan = Read<StoredPlan>(row.PlanJson);
        var inputs = Read<StoredInputs>(row.InputsJson);
        var result = row.ResultJson is null ? null : Read<StoredResult>(row.ResultJson);
        var assembled = Read<Frozen>(row.FrozenJson).Assembled;
        return new MotionCandidateSummary(
            row.Id, row.SceneId, row.InstanceId, row.Number, row.CorrectionOfId,
            row.State, row.Progress, row.Refusal, row.Failure,
            row.SceneVersion, row.PerformanceRevision, row.ContactId, row.LibraryId, row.LibraryName,
            plan.Spans, plan.Transitions, assembled ? MotionCandidateCatalog.SequenceNote : MotionCandidateCatalog.AssemblyNote, inputs.Inputs,
            result?.Baseline, result?.Candidate, result?.Events ?? inputs.Events,
            result?.OnlyChainChanged, result?.ModelPreserved, result?.SkeletonBones,
            row.ClipAssetId, row.ClipName, row.ClipContentHash, row.ReceiptSha256,
            row.Adopted, row.Decision, row.DecisionNote, row.DecidedAt,
            stale is not null, stale, row.UsedInRevision, row.CreatedAt, row.UpdatedAt,
            assembled, result?.Sequence);
    }

    private async Task<MotionCompilerSummary> CompilerAsync(CancellationToken cancellationToken)
    {
        if (Libraries().Length == 0)
            return new MotionCompilerSummary(false, "No cleared motion library is configured on this workstation.", null);
        var capabilities = await compiler.DescribeAsync(cancellationToken);
        if (!capabilities.Installed)
            return new MotionCompilerSummary(false, capabilities.Detail ?? "The Reference Asset Compiler is not installed.", capabilities.Version);
        if (!capabilities.Commissioned)
            return new MotionCompilerSummary(false, "The compiler route is not commissioned on this workstation, so no candidate is made.", capabilities.Version);
        foreach (var (stage, schema) in new[]
                 {
                     (MotionCandidateRequests.RecipeStage, MotionCandidateRequests.RecipeRequestSchema),
                     (MotionCandidateRequests.InteractionStage, MotionCandidateRequests.InteractionRequestSchema),
                 })
        {
            var found = capabilities.Stages.FirstOrDefault(x => x.Stage == stage);
            if (found is null)
                return new MotionCompilerSummary(false, $"This compiler has no {stage} stage. Update it to make motion candidates.", capabilities.Version);
            if (!found.Available)
                return new MotionCompilerSummary(false, $"The compiler's {stage} stage is unavailable here: {string.Join(", ", found.Missing)}.", capabilities.Version);
            if (found.Accepts is not { } accepts || !accepts.Contains(schema, StringComparer.Ordinal))
                return new MotionCompilerSummary(false, $"The compiler's {stage} stage does not read {schema}. Update it to make motion candidates.", capabilities.Version);
        }
        // Assembling the whole plan is optional: without it an attempt compiles the span that holds the contact.
        var sequence = capabilities.Stages.FirstOrDefault(x => x.Stage == MotionCandidateRequests.SequenceStage);
        var assemblyUnavailable = sequence is null
            ? $"This compiler has no {MotionCandidateRequests.SequenceStage} stage, so it cannot assemble the whole plan."
            : !sequence.Available
                ? $"The compiler's {MotionCandidateRequests.SequenceStage} stage is unavailable here ({string.Join(", ", sequence.Missing)}), so it cannot assemble the whole plan."
                : sequence.Accepts is not { } reads || !reads.Contains(MotionCandidateRequests.SequenceRequestSchema, StringComparer.Ordinal)
                    ? $"The compiler's {MotionCandidateRequests.SequenceStage} stage does not read {MotionCandidateRequests.SequenceRequestSchema}, so it cannot assemble the whole plan."
                    : null;
        return new MotionCompilerSummary(true, null, capabilities.Version, assemblyUnavailable is null, assemblyUnavailable);
    }

    private async Task<int> FramesPerSecondAsync(CancellationToken cancellationToken)
    {
        var fps = await db.Projects.AsNoTracking().Where(x => x.Id == projectScope.ProjectId)
            .Select(x => x.FramesPerSecond).FirstOrDefaultAsync(cancellationToken);
        return fps is >= 1 and <= 120 ? fps : 24;
    }

    private static string Words(MotionCandidateRecord row) =>
        row.State == States.Completed ? row.Decision.ToLowerInvariant() switch { "pending" => "waiting for a decision", var d => d } : row.State.ToLowerInvariant();

    private static JsonObject OrderedSequence(JsonObject request)
    {
        string[] order = ["schema", "request_id", "recipe", "rate", "clip", "root", "feet", "spans", "events"];
        var ordered = new JsonObject();
        foreach (var name in order.Where(request.ContainsKey)) ordered[name] = request[name]!.DeepClone();
        return ordered;
    }

    private static JsonObject Ordered(JsonObject request)
    {
        // The compiler reads fields by name; the order only keeps the files easy to compare.
        string[] order = ["schema", "request_id", "recipe", "clip", "effector", "anchor", "contact", "events", "placement", "tolerances"];
        var ordered = new JsonObject();
        foreach (var name in order.Where(request.ContainsKey)) ordered[name] = request[name]!.DeepClone();
        return ordered;
    }

    private static RepositoryResult<T> Map<T>((RepositoryResultKind Kind, string? Message) error) => error.Kind switch
    {
        RepositoryResultKind.NotFound => RepositoryResult<T>.NotFound(),
        RepositoryResultKind.Conflict => RepositoryResult<T>.Conflict(error.Message ?? ""),
        RepositoryResultKind.Unavailable => RepositoryResult<T>.Unavailable(error.Message ?? ""),
        _ => RepositoryResult<T>.Invalid(error.Message ?? ""),
    };

    private static RepositoryResult<T> Map<T, TFrom>(RepositoryResult<TFrom> result) => Map<T>((result.Kind, result.Error));

    private static RepositoryResult<T> Map<T>(RepositoryResult<SceneSummary> result) => Map<T, SceneSummary>(result);
    private static RepositoryResult<T> Map<T>(RepositoryResult<ScenePerformanceSummary> result) => Map<T, ScenePerformanceSummary>(result);
    private static RepositoryResult<T> Map<T>(RepositoryResult<MotionCandidateSummary> result) => Map<T, MotionCandidateSummary>(result);

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    private static string Sha(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    private static void TryDelete(string directory)
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Attempts waiting for the runner, by project and id.</summary>
public sealed class MotionCandidateSignal
{
    private readonly Channel<(Guid ProjectId, Guid AttemptId)> channel = Channel.CreateUnbounded<(Guid, Guid)>();

    public void Enqueue(Guid projectId, Guid attemptId) => channel.Writer.TryWrite((projectId, attemptId));

    internal ChannelReader<(Guid ProjectId, Guid AttemptId)> Reader => channel.Reader;
}

/// <summary>
/// Runs owned motion-candidate attempts one at a time, outside any request.
/// At startup it reconciles what a previous run left, before taking new work,
/// and never resubmits anything on its own.
/// </summary>
public sealed partial class MotionCandidateRunner(MotionCandidateSignal queue, IServiceScopeFactory scopes, ILogger<MotionCandidateRunner> logger) : BackgroundService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Motion candidate {AttemptId} escaped its runner")]
    private static partial void LogEscaped(ILogger logger, Exception exception, Guid attemptId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            (Guid ProjectId, Guid AttemptId)[] unfinished;
            await using (var scope = scopes.CreateAsyncScope())
                unfinished = await scope.ServiceProvider.GetRequiredService<MotionCandidateService>().UnfinishedAsync(stoppingToken);
            foreach (var (projectId, attemptId) in unfinished)
                await WithProjectAsync(projectId, service => service.ReconcileAsync(attemptId, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        catch (Exception exception) { LogEscaped(logger, exception, Guid.Empty); }

        try
        {
            await foreach (var (projectId, attemptId) in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try { await WithProjectAsync(projectId, service => service.RunAsync(attemptId, stoppingToken)); }
                // Left as it is: the next startup reconciles it, by its own identity.
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception exception)
                {
                    LogEscaped(logger, exception, attemptId);
                    try { await WithProjectAsync(projectId, service => service.EscapedAsync(attemptId, exception.GetType().Name, stoppingToken)); }
                    catch (Exception again) when (again is not OperationCanceledException) { LogEscaped(logger, again, attemptId); }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task WithProjectAsync(Guid projectId, Func<MotionCandidateService, Task> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IProjectScope>().Bind(projectId);
        await work(scope.ServiceProvider.GetRequiredService<MotionCandidateService>());
    }
}
