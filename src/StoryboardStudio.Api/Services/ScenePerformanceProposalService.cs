using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// P05 · a bounded, reviewable change to one actor's performance over one frame
/// range (docs/goals/directed-performance.md, sections 5 and 7).
///
/// The artist stages one from the Performance panel, an agent through server
/// MCP, a browser agent through WebMCP. Every origin stages through the same
/// path: the shape, scene and lock checks a save makes
/// (<see cref="ScenePerformanceService.CheckChangeAsync"/>), then the
/// proposal's own rules. It is bound to the scene version, the performance
/// revision and the payload hash (the state token) it was read at; it cannot
/// lock or unlock anything; and it cannot change anything outside its range.
/// Staging writes no revision.
///
/// Applying is the artist's action, from the panel only: no MCP or WebMCP tool
/// can reach it. It writes exactly one revision through
/// <see cref="ScenePerformanceService.SaveAsync"/>, against the proposal's
/// base, with an idempotency key derived from the proposal, so a retry is the
/// same revision and a base that moved on is refused and marks the proposal
/// stale. Applying approves, renders, dispatches and ships nothing.
/// </summary>
public sealed class ScenePerformanceProposalService(
    StudioDbContext db, IProjectScope projectScope, TimeProvider timeProvider, ScenePerformanceService performances)
{
    public const string ManualOrigin = "manual";
    public const string McpOrigin = "mcp";
    public const string WebMcpOrigin = "webmcp";
    public const string Pending = "Pending";
    public const string Applied = "Applied";
    public const string Rejected = "Rejected";
    public const string Stale = "Stale";
    private const int ContextVersion = 1;
    private const int MaxRationale = 600;
    private const int MaxBeatChanges = 16;
    private const int MaxContactChanges = 8;
    private const int MaxListed = 60;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Actions = ["get_performance_context", "propose_performance_change"];

    /// <summary>The key a proposal's one revision is written under, so applying it twice writes it once.</summary>
    internal static string ApplyKey(Guid proposalId) => $"performance-proposal:{proposalId:N}";

    /// <summary>
    /// One actor's performance as an agent reads it: the revision, its hash as
    /// the state token, every beat, contact and span, the locks, the scene
    /// camera and, when given, the range a proposal would be bound to. Reading
    /// writes nothing.
    /// </summary>
    public async Task<WebMcpEnvelope> ContextAsync(
        Guid sceneId, Guid instanceId, int? rangeStart, int? rangeEnd, double? time, CancellationToken cancellationToken)
    {
        if (time is { } at && (!double.IsFinite(at) || at is < 0 or > 86_400))
            return Failure("invalid_scene_time", "Scene time must be finite and between 0 and 86400 seconds.");
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return Failure("scene_not_found", "That scene is not part of the active project.");
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var actor = instances.FirstOrDefault(x => x.Id == instanceId);
        if (actor is null) return Failure("instance_not_found", "That actor is not part of this scene.");
        var read = await performances.GetAsync(scene.Id, actor.Id, cancellationToken);
        if (read.Kind != RepositoryResultKind.Ok || read.Value is null)
            return Failure("needs_clip", read.Error ?? $"{actor.Name} has no performance to read.");
        var current = read.Value;
        var payload = current.Payload;
        if ((rangeStart is null) != (rangeEnd is null))
            return Failure("invalid_range", "Give a range as both its first and last frame, or neither.");
        if (rangeStart is { } start && rangeEnd is { } end && (start < 0 || end < start || end > payload.DurationFrames))
            return Failure("invalid_range", $"A range runs inside the performance's frames 0 to {payload.DurationFrames}, first frame first.");

        string PropName(Guid id) => instances.FirstOrDefault(x => x.Id == id)?.Name ?? "an object no longer in the scene";
        var pending = await db.ScenePerformanceProposals.AsNoTracking()
            .CountAsync(x => x.SceneId == scene.Id && x.InstanceId == actor.Id && x.State == Pending, cancellationToken);
        return Success("performance_context",
            rangeStart is null
                ? $"{actor.Name}'s performance in {scene.Name}, revision {current.Revision}."
                : $"{actor.Name}'s performance in {scene.Name}, revision {current.Revision}, frames {rangeStart}–{rangeEnd} selected.",
            new
            {
                contextVersion = ContextVersion,
                stateToken = current.PayloadHash,
                scene = new { id = scene.Id, scene.Name, scene.Version },
                actor = new { instanceId = actor.Id, actor.Name, assetId = actor.AssetId, clipName = actor.ClipName },
                performance = new
                {
                    id = current.Id, current.Revision, current.Source, payloadHash = current.PayloadHash,
                    payload.FramesPerSecond, payload.DurationFrames,
                    spans = payload.Spans,
                    events = payload.Events,
                    contacts = payload.Contacts.Select(contact => new
                    {
                        contact.Id, contact.Effector, held = ScenePerformanceService.Effector(contact.Effector),
                        contact.PropInstanceId, propName = PropName(contact.PropInstanceId), contact.PropAssetId,
                        contact.LocalTarget, contact.StartFrame, contact.EndFrame, contact.ToleranceMm,
                    }).ToArray(),
                    locks = payload.Locks,
                    lockedNames = ScenePerformanceService.LockNames(payload.Locks),
                    cast = payload.Cast,
                    note = payload.Rationale,
                    findings = current.Findings,
                },
                range = rangeStart is null ? null : new { start = rangeStart, end = rangeEnd },
                view = new { time = time is null ? (double?)null : Math.Round(time.Value, 4), camera = Camera(scene) },
                // What a contact can hold: every other object, by identity.
                objects = instances.Where(x => x.Id != actor.Id)
                    .Select(x => new { instanceId = x.Id, x.Name, assetId = x.AssetId }).ToArray(),
                pendingProposals = pending,
                availableActions = Actions,
                note = "A proposal changes only beats and contacts, by id, inside its frame range, and cannot lock or unlock anything. "
                    + "It writes no revision. Applying it is the artist's action in the Performance panel, and approves, renders and ships nothing.",
            });
    }

    /// <summary>The artist stages their own edit, restricted to a range, instead of saving it.</summary>
    public async Task<RepositoryResult<ScenePerformanceProposalSummary>> StageAsync(
        Guid sceneId, Guid instanceId, StagePerformanceProposalRequest request, CancellationToken cancellationToken)
    {
        if (request.Payload is null) return RepositoryResult<ScenePerformanceProposalSummary>.Invalid("A proposal needs the performance it proposes.");
        var staged = await StageCoreAsync(sceneId, instanceId, request.ExpectedSceneVersion, request.ExpectedRevision,
            request.ObservedStateToken, request.RangeStart, request.RangeEnd, request.Rationale, request.IdempotencyKey,
            request.ObservedTime, ManualOrigin, (_, _) => (request.Payload, null), cancellationToken);
        return staged.Kind switch
        {
            RepositoryResultKind.Ok => RepositoryResult<ScenePerformanceProposalSummary>.Ok(staged.Value!),
            RepositoryResultKind.NotFound => RepositoryResult<ScenePerformanceProposalSummary>.NotFound(),
            RepositoryResultKind.Conflict => RepositoryResult<ScenePerformanceProposalSummary>.Conflict(staged.Message),
            _ => RepositoryResult<ScenePerformanceProposalSummary>.Invalid(staged.Message),
        };
    }

    /// <summary>
    /// An agent stages a bounded change set: beats and contacts by id, applied
    /// to the revision it read. Origin is set by the caller (mcp or webmcp),
    /// never by the request.
    /// </summary>
    public async Task<WebMcpEnvelope> ProposeAsync(ProposePerformanceChangeRequest request, string origin, CancellationToken cancellationToken)
    {
        var beats = request.Beats ?? [];
        var contacts = request.Contacts ?? [];
        var staged = await StageCoreAsync(request.SceneId, request.InstanceId, request.ExpectedSceneVersion, request.ExpectedRevision,
            request.ObservedStateToken, request.RangeStart, request.RangeEnd, request.Rationale, request.IdempotencyKey,
            request.ObservedTime, origin, (basePayload, instances) =>
            {
                var composed = Compose(basePayload, beats, contacts, instances, out var error);
                return (composed, error);
            }, cancellationToken);
        if (staged.Kind == RepositoryResultKind.Ok)
            return Success(staged.Code, staged.Message, staged.Value);
        return staged.Kind == RepositoryResultKind.Conflict
            ? new WebMcpEnvelope(false, "conflict", staged.Code, staged.Message, null, true)
            : Failure(staged.Code, staged.Message);
    }

    /// <summary>This actor's proposals, newest first. A pending one whose base moved on reads as stale; reading writes nothing.</summary>
    public async Task<RepositoryResult<ScenePerformanceProposalSummary[]>> ListAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceProposalSummary[]>.NotFound();
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        if (instances.All(x => x.Id != instanceId)) return RepositoryResult<ScenePerformanceProposalSummary[]>.NotFound();
        var current = await CurrentAsync(scene.Id, instanceId, cancellationToken);
        var rows = (await db.ScenePerformanceProposals.AsNoTracking()
                .Where(x => x.SceneId == scene.Id && x.InstanceId == instanceId).ToArrayAsync(cancellationToken))
            .OrderByDescending(x => x.CreatedAtUnixMs).ThenByDescending(x => x.Id).Take(MaxListed);
        return RepositoryResult<ScenePerformanceProposalSummary[]>.Ok([.. rows.Select(row => Describe(row, scene, instances, current))]);
    }

    /// <summary>
    /// Writes the proposal's one revision through the ordinary save, against
    /// the base it was made on. Applying again returns the same revision; a
    /// base that moved on is refused and the proposal is marked stale.
    /// </summary>
    public async Task<RepositoryResult<ScenePerformanceProposalSummary>> ApplyAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var proposal = await db.ScenePerformanceProposals.SingleOrDefaultAsync(x => x.Id == proposalId, cancellationToken);
        if (proposal is null) return RepositoryResult<ScenePerformanceProposalSummary>.NotFound();
        if (proposal.State == Rejected)
            return RepositoryResult<ScenePerformanceProposalSummary>.Invalid("This proposal was rejected, so it cannot be applied. Stage it again to reconsider it.");
        if (proposal.State == Applied) return RepositoryResult<ScenePerformanceProposalSummary>.Ok(await DescribeAsync(proposal, cancellationToken));
        if (proposal.State == Stale)
            return RepositoryResult<ScenePerformanceProposalSummary>.Conflict(proposal.StaleReason ?? "This proposal is stale. Read the performance again and propose anew.");

        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == proposal.SceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceProposalSummary>.NotFound();
        var key = ApplyKey(proposal.Id);
        var now = timeProvider.GetUtcNow();
        // The revision this proposal owns may already exist without its decision
        // (an apply whose answer was lost). That revision is the outcome: record
        // it rather than refuse the proposal as stale or write a second one.
        if (await db.ScenePerformanceRevisions.AsNoTracking().Where(x => x.IdempotencyKey == key)
                .Select(x => (int?)x.Revision).SingleOrDefaultAsync(cancellationToken) is { } owned)
        {
            proposal.State = Applied;
            proposal.AppliedRevision = owned;
            proposal.DecidedAt ??= now;
            proposal.UpdatedAt = now;
            try { await db.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                proposal = await db.ScenePerformanceProposals.SingleAsync(x => x.Id == proposalId, cancellationToken);
            }
            return RepositoryResult<ScenePerformanceProposalSummary>.Ok(await DescribeAsync(proposal, cancellationToken));
        }
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var current = await CurrentAsync(scene.Id, proposal.InstanceId, cancellationToken);
        // A proposal made on a scene, revision or payload that is no longer the
        // newest would be laid over work it never saw. It is refused, and says so.
        if (StaleReason(proposal, scene, instances, current) is { } stale)
            return await MarkStaleAsync(proposal, stale, now, cancellationToken);

        // The decision is written in the same transaction as the revision, so the
        // proposal reads as applied exactly when its revision exists.
        proposal.State = Applied;
        proposal.AppliedRevision = proposal.BaseRevision + 1;
        proposal.DecidedAt = proposal.UpdatedAt = now;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "ScenePerformanceProposalApplied", TargetType = "ScenePerformanceProposal",
            TargetId = proposal.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { sceneId = scene.Id, instanceId = proposal.InstanceId, proposal.Origin, proposal.BaseRevision, proposal.PayloadHash }),
            CreatedAt = now,
        });
        var saved = await performances.SaveAsync(scene.Id, proposal.InstanceId,
            new SaveScenePerformanceRequest(proposal.BaseSceneVersion, proposal.BaseRevision, key, ScenePerformanceService.Read(proposal.PayloadJson)),
            RevisionOrigin(proposal.Origin), cancellationToken);
        if (saved.Kind == RepositoryResultKind.Ok)
        {
            // A retried apply finds its revision already written; the decision is kept either way.
            var written = await db.ScenePerformanceRevisions.AsNoTracking()
                .Where(x => x.IdempotencyKey == key).Select(x => (int?)x.Revision).SingleOrDefaultAsync(cancellationToken);
            if (written is { } number) proposal.AppliedRevision = number;
            try { await db.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException)
            {
                // A second apply of this proposal recorded the same revision first.
                db.ChangeTracker.Clear();
                proposal = await db.ScenePerformanceProposals.SingleAsync(x => x.Id == proposalId, cancellationToken);
            }
            return RepositoryResult<ScenePerformanceProposalSummary>.Ok(await DescribeAsync(proposal, cancellationToken));
        }

        // Nothing was written. Forget the decision and read the proposal as it is now.
        db.ChangeTracker.Clear();
        var fresh = await db.ScenePerformanceProposals.SingleAsync(x => x.Id == proposalId, cancellationToken);
        if (fresh.State == Applied) return RepositoryResult<ScenePerformanceProposalSummary>.Ok(await DescribeAsync(fresh, cancellationToken));
        if (fresh.State == Rejected)
            return RepositoryResult<ScenePerformanceProposalSummary>.Invalid("This proposal was rejected, so it cannot be applied. Stage it again to reconsider it.");
        return saved.Kind switch
        {
            RepositoryResultKind.Conflict => await MarkStaleAsync(fresh, saved.Error ?? "The performance moved on before this proposal was applied.", now, cancellationToken),
            RepositoryResultKind.NotFound => RepositoryResult<ScenePerformanceProposalSummary>.NotFound(),
            _ => RepositoryResult<ScenePerformanceProposalSummary>.Invalid(saved.Error ?? "The performance refused this proposal."),
        };
    }

    /// <summary>Marks the proposal rejected. Writes no revision.</summary>
    public async Task<RepositoryResult<ScenePerformanceProposalSummary>> RejectAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        var proposal = await db.ScenePerformanceProposals.SingleOrDefaultAsync(x => x.Id == proposalId, cancellationToken);
        if (proposal is null) return RepositoryResult<ScenePerformanceProposalSummary>.NotFound();
        if (proposal.State == Applied)
            return RepositoryResult<ScenePerformanceProposalSummary>.Invalid(
                $"This proposal was already applied as revision {proposal.AppliedRevision}. Undo that revision in the Performance panel instead.");
        if (proposal.State != Rejected)
        {
            var now = timeProvider.GetUtcNow();
            proposal.State = Rejected;
            proposal.DecidedAt = proposal.UpdatedAt = now;
            db.AuditEvents.Add(new AuditEventRecord
            {
                Id = Guid.NewGuid(), Type = "ScenePerformanceProposalRejected", TargetType = "ScenePerformanceProposal",
                TargetId = proposal.Id.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { sceneId = proposal.SceneId, instanceId = proposal.InstanceId, proposal.Origin }),
                CreatedAt = now,
            });
            try { await db.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                var fresh = await db.ScenePerformanceProposals.AsNoTracking().SingleAsync(x => x.Id == proposalId, cancellationToken);
                return RepositoryResult<ScenePerformanceProposalSummary>.Invalid($"This proposal was {fresh.State.ToLowerInvariant()} while it was being rejected.");
            }
        }
        return RepositoryResult<ScenePerformanceProposalSummary>.Ok(await DescribeAsync(proposal, cancellationToken));
    }

    private sealed record Staged(RepositoryResultKind Kind, string Code, string Message, ScenePerformanceProposalSummary? Value = null);

    /// <summary>
    /// The one staging path every origin takes. The proposed payload is built
    /// from the base the request was bound to, then checked as a save would
    /// check it, then held to the proposal's own rules.
    /// </summary>
    private async Task<Staged> StageCoreAsync(
        Guid sceneId, Guid instanceId, int expectedSceneVersion, int expectedRevision, string? observedStateToken,
        int rangeStart, int rangeEnd, string? rationaleText, string? idempotencyKey, double? observedTime, string origin,
        Func<ScenePerformancePayloadV1, IReadOnlyList<SceneInstanceRecord>, (ScenePerformancePayloadV1? Payload, string? Error)> propose,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
            return Refused("invalid_idempotency_key", "Supply an idempotency key of 1 to 128 characters.");
        var key = idempotencyKey.Trim();
        var rationale = (rationaleText ?? "").Trim();
        if (rationale.Length > MaxRationale) return Refused("invalid_rationale", $"A proposal's rationale is {MaxRationale} characters or fewer.");
        if (observedTime is { } time && (!double.IsFinite(time) || time is < 0 or > 86_400))
            return Refused("invalid_scene_time", "Scene time must be finite and between 0 and 86400 seconds.");
        if (string.IsNullOrWhiteSpace(observedStateToken) || observedStateToken.Length > 128)
            return Refused("invalid_state_token", "Read the performance context first and pass its state token.");

        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return new Staged(RepositoryResultKind.NotFound, "scene_not_found", "That scene is not part of the active project.");
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var actor = instances.FirstOrDefault(x => x.Id == instanceId);
        if (actor is null) return new Staged(RepositoryResultKind.NotFound, "instance_not_found", "That actor is not part of this scene.");

        // A retried stage returns what the first one staged, built on the base it was built on.
        var earlier = await db.ScenePerformanceProposals.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (earlier is not null)
        {
            var same = earlier.SceneId == scene.Id && earlier.InstanceId == actor.Id
                && earlier.RangeStart == rangeStart && earlier.RangeEnd == rangeEnd
                && earlier.BaseRevision == expectedRevision && string.Equals(earlier.BasePayloadHash, observedStateToken, StringComparison.Ordinal)
                && propose(ScenePerformanceService.Read(earlier.BasePayloadJson), instances).Payload is { } again
                && ScenePerformanceService.Normalize(again, out _) is { } normalized
                && ScenePerformanceService.Hash(normalized) == earlier.PayloadHash;
            return same
                ? new Staged(RepositoryResultKind.Ok, "performance_proposal_replayed", "The proposal already staged with that key was returned; nothing new was staged.",
                    Describe(earlier, scene, instances, await CurrentAsync(scene.Id, actor.Id, cancellationToken)))
                : new Staged(RepositoryResultKind.Conflict, "idempotency_conflict", "That idempotency key already belongs to a different proposal.");
        }

        var read = await performances.GetAsync(scene.Id, actor.Id, cancellationToken);
        if (read.Kind != RepositoryResultKind.Ok || read.Value is null)
            return Refused("needs_clip", read.Error ?? $"{actor.Name} has no performance to propose a change to.");
        var current = read.Value;
        var basePayload = current.Payload;

        // The proposal is about the performance the proposer read, or about nothing.
        if (scene.Version != expectedSceneVersion)
            return new Staged(RepositoryResultKind.Conflict, "stale_scene",
                $"This scene is now version {scene.Version}. Read the performance context again before proposing.");
        if (current.Revision != expectedRevision)
            return new Staged(RepositoryResultKind.Conflict, "stale_context",
                $"{actor.Name}'s performance is now revision {current.Revision}. Read the performance context again before proposing.");
        if (!string.Equals(current.PayloadHash, observedStateToken, StringComparison.Ordinal))
            return new Staged(RepositoryResultKind.Conflict, "stale_context",
                $"{actor.Name}'s performance changed since that context was read. Read it again before proposing.");

        var (raw, composeError) = propose(basePayload, instances);
        if (raw is null) return Refused("invalid_proposal", composeError ?? "The proposal could not be read.");
        if (ScenePerformanceService.Normalize(raw, out var shapeError) is not { } proposed) return Refused("invalid_proposal", shapeError!);
        var hash = ScenePerformanceService.Hash(proposed);
        if (hash == current.PayloadHash) return Refused("empty_proposal", "This proposal changes nothing, so nothing was staged.");

        var limit = Math.Max(basePayload.DurationFrames, proposed.DurationFrames);
        if (rangeStart < 0 || rangeEnd < rangeStart || rangeEnd > limit)
            return Refused("invalid_range", $"A range runs inside the performance's frames 0 to {basePayload.DurationFrames}, first frame first.");

        // Exactly what a save of this payload would refuse, refused now.
        var head = current.Source == "Performance" ? basePayload : null;
        if (await performances.CheckChangeAsync(proposed, actor, instances, head, cancellationToken) is { } refused)
            return Refused(head is not null && ScenePerformanceService.LockViolation(head, proposed) is not null ? "locked" : "invalid_proposal", refused);
        // A lock is the artist's to take on and off, in a save of its own.
        if (proposed.Locks != basePayload.Locks)
            return Refused("lock_change", "A proposal cannot lock or unlock anything. Change locks in the Performance panel and save that on its own.");
        if (OutsideRange(basePayload, proposed, rangeStart, rangeEnd, instances) is { } outside)
            return Refused("out_of_range", outside);

        var now = timeProvider.GetUtcNow();
        var record = new ScenePerformanceProposalRecord
        {
            Id = Guid.NewGuid(), ProjectId = projectScope.ProjectId, SceneId = scene.Id, InstanceId = actor.Id,
            BaseSceneVersion = scene.Version, BaseRevision = current.Revision, BasePayloadHash = current.PayloadHash!,
            BasePayloadJson = ScenePerformanceService.Serialize(basePayload),
            RangeStart = rangeStart, RangeEnd = rangeEnd,
            ObservedTime = observedTime is null ? null : Math.Round(observedTime.Value, 4),
            CameraJson = JsonSerializer.Serialize(Camera(scene), Json),
            Origin = origin, Rationale = rationale,
            PayloadJson = ScenePerformanceService.Serialize(proposed), PayloadHash = hash,
            State = Pending, IdempotencyKey = key,
            CreatedAt = now, CreatedAtUnixMs = now.ToUnixTimeMilliseconds(), UpdatedAt = now,
        };
        db.ScenePerformanceProposals.Add(record);
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "ScenePerformanceProposalStaged", TargetType = "ScenePerformanceProposal",
            TargetId = record.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { sceneId = scene.Id, instanceId = actor.Id, origin, baseRevision = current.Revision, rangeStart, rangeEnd, hash }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return new Staged(RepositoryResultKind.Conflict, "idempotency_conflict", "Another proposal took that idempotency key at the same moment. Read the context again.");
        }
        return new Staged(RepositoryResultKind.Ok, "performance_proposal_staged",
            $"A change to {actor.Name}'s performance over frames {rangeStart}–{rangeEnd} was staged for the artist to review. No revision was written.",
            Describe(record, scene, instances, current));
    }

    /// <summary>
    /// The agent's change set laid over the base: beats and contacts by id,
    /// nothing else. A contact's model revision is the one the scene holds for
    /// the object it names.
    /// </summary>
    internal static ScenePerformancePayloadV1? Compose(
        ScenePerformancePayloadV1 basePayload, IReadOnlyList<PerformanceBeatChangeV1> beats, IReadOnlyList<PerformanceContactChangeV1> contacts,
        IReadOnlyList<SceneInstanceRecord> instances, out string? error)
    {
        error = null;
        if (beats.Count == 0 && contacts.Count == 0) { error = "Name at least one beat or contact to change."; return null; }
        if (beats.Count > MaxBeatChanges) { error = $"A proposal changes up to {MaxBeatChanges} beats."; return null; }
        if (contacts.Count > MaxContactChanges) { error = $"A proposal changes up to {MaxContactChanges} contacts."; return null; }
        if (beats.Any(x => x is null || string.IsNullOrWhiteSpace(x.Id)) || contacts.Any(x => x is null || string.IsNullOrWhiteSpace(x.Id)))
        { error = "Every change names the beat or contact it changes by id."; return null; }
        if (beats.Select(x => x.Id.Trim()).Distinct(StringComparer.Ordinal).Count() != beats.Count
            || contacts.Select(x => x.Id.Trim()).Distinct(StringComparer.Ordinal).Count() != contacts.Count)
        { error = "A proposal names each beat and contact at most once."; return null; }

        var events = basePayload.Events.ToList();
        foreach (var change in beats)
        {
            var id = change.Id.Trim();
            var index = events.FindIndex(x => x.Id == id);
            if (change.Remove)
            {
                if (index < 0) { error = $"There is no beat {id} to remove."; return null; }
                if (change.Name is not null || change.Frame is not null) { error = $"Removing beat {events[index].Name} takes no name or frame."; return null; }
                events.RemoveAt(index);
                continue;
            }
            if (index < 0)
            {
                if (change.Name is null || change.Frame is null) { error = $"A new beat ({id}) needs a name and a frame."; return null; }
                events.Add(new PerformanceEventV1(id, change.Name, change.Frame.Value));
                continue;
            }
            if (change.Name is null && change.Frame is null) { error = $"Say what changes about beat {events[index].Name}: its name or its frame."; return null; }
            events[index] = events[index] with { Name = change.Name ?? events[index].Name, Frame = change.Frame ?? events[index].Frame };
        }

        Guid? HeldRevision(Guid prop) => instances.FirstOrDefault(x => x.Id == prop)?.AssetId;
        var held = basePayload.Contacts.ToList();
        foreach (var change in contacts)
        {
            var id = change.Id.Trim();
            var index = held.FindIndex(x => x.Id == id);
            if (change.Remove)
            {
                if (index < 0) { error = $"There is no contact {id} to remove."; return null; }
                if (change.Effector is not null || change.PropInstanceId is not null || change.LocalTarget is not null
                    || change.StartFrame is not null || change.EndFrame is not null || change.ToleranceMm is not null)
                { error = "Removing a contact takes nothing else."; return null; }
                held.RemoveAt(index);
                continue;
            }
            if (index < 0)
            {
                if (change.Effector is null || change.PropInstanceId is not { } prop || change.LocalTarget is null
                    || change.StartFrame is not { } start || change.EndFrame is not { } end)
                { error = $"A new contact ({id}) needs who holds it, what it holds, the point and its first and last frame."; return null; }
                held.Add(new PerformanceContactV1(id, change.Effector, prop, HeldRevision(prop), change.LocalTarget, start, end, change.ToleranceMm ?? 10));
                continue;
            }
            var was = held[index];
            if (change.Effector is null && change.PropInstanceId is null && change.LocalTarget is null
                && change.StartFrame is null && change.EndFrame is null && change.ToleranceMm is null)
            { error = $"Say what changes about contact {id}."; return null; }
            var target = change.PropInstanceId ?? was.PropInstanceId;
            held[index] = was with
            {
                Effector = change.Effector ?? was.Effector,
                PropInstanceId = target,
                PropAssetId = change.PropInstanceId is null ? was.PropAssetId : HeldRevision(target),
                LocalTarget = change.LocalTarget ?? was.LocalTarget,
                StartFrame = change.StartFrame ?? was.StartFrame,
                EndFrame = change.EndFrame ?? was.EndFrame,
                ToleranceMm = change.ToleranceMm ?? was.ToleranceMm,
            };
        }
        return basePayload with { Events = [.. events], Contacts = [.. held] };
    }

    /// <summary>
    /// Every beat, contact and whole-timeline value the proposal changes that
    /// touches a frame outside its range, named; null when there is none. A
    /// beat touches its old and new frame. A contact touches its whole window
    /// when what or where it holds changes, and the frames between each moved
    /// edge when only its window moves. The rate, length, clip span, cast and
    /// note touch every frame.
    /// </summary>
    internal static string? OutsideRange(
        ScenePerformancePayloadV1 before, ScenePerformancePayloadV1 after, int start, int end, IReadOnlyList<SceneInstanceRecord> instances)
    {
        var outside = new List<string>();
        bool Inside(int frame) => frame >= start && frame <= end;
        bool Covers((int From, int To) span) => span.From >= start && span.To <= end;
        var whole = Math.Max(before.DurationFrames, after.DurationFrames);
        void Everywhere(string what) { if (!Covers((0, whole))) outside.Add($"{what}, which touches every frame from 0 to {whole}"); }

        if (before.FramesPerSecond != after.FramesPerSecond) Everywhere($"the frame rate ({before.FramesPerSecond} → {after.FramesPerSecond} fps)");
        if (before.DurationFrames != after.DurationFrames) Everywhere($"the length ({before.DurationFrames} → {after.DurationFrames} frames)");
        else if (!before.Spans.SequenceEqual(after.Spans)) Everywhere("the clip span");
        if (before.Cast != after.Cast) Everywhere("the cast");
        if (before.Rationale != after.Rationale) Everywhere("the performance note");

        var oldBeats = before.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newBeats = after.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var id in oldBeats.Keys.Union(newBeats.Keys, StringComparer.Ordinal))
        {
            oldBeats.TryGetValue(id, out var was);
            newBeats.TryGetValue(id, out var now);
            if (was == now) continue;
            int[] frames = [.. new[] { was?.Frame, now?.Frame }.Where(x => x is not null).Select(x => x!.Value)];
            if (frames.All(Inside)) continue;
            outside.Add(was is null ? $"{now!.Name} (added at frame {now.Frame})"
                : now is null ? $"{was.Name} (removed from frame {was.Frame})"
                : was.Frame != now.Frame ? $"{now.Name} (frame {was.Frame} → {now.Frame})"
                : $"{now.Name} (renamed at frame {now.Frame})");
        }

        var oldContacts = before.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newContacts = after.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var id in oldContacts.Keys.Union(newContacts.Keys, StringComparer.Ordinal))
        {
            oldContacts.TryGetValue(id, out var was);
            newContacts.TryGetValue(id, out var now);
            if (was is not null && now is not null && SameContact(was, now)) continue;
            var touched = new List<(int From, int To)>();
            if (was is null) touched.Add((now!.StartFrame, now.EndFrame));
            else if (now is null) touched.Add((was.StartFrame, was.EndFrame));
            else if (!SameHold(was, now)) touched.Add((Math.Min(was.StartFrame, now.StartFrame), Math.Max(was.EndFrame, now.EndFrame)));
            else
            {
                if (was.StartFrame != now.StartFrame) touched.Add((Math.Min(was.StartFrame, now.StartFrame), Math.Max(was.StartFrame, now.StartFrame)));
                if (was.EndFrame != now.EndFrame) touched.Add((Math.Min(was.EndFrame, now.EndFrame), Math.Max(was.EndFrame, now.EndFrame)));
            }
            if (touched.All(Covers)) continue;
            var label = ContactLabel(now ?? was!, instances);
            outside.Add(was is null ? $"{label} (added over frames {now!.StartFrame}–{now.EndFrame})"
                : now is null ? $"{label} (removed from frames {was.StartFrame}–{was.EndFrame})"
                : $"{label} (frames {was.StartFrame}–{was.EndFrame} → {now.StartFrame}–{now.EndFrame})");
        }

        return outside.Count == 0 ? null
            : $"A proposal changes nothing outside its frames {start}–{end}, but this one changes {string.Join("; ", outside)}. Widen the range or leave {(outside.Count == 1 ? "it" : "them")} as {(outside.Count == 1 ? "it is" : "they are")}.";
    }

    /// <summary>The proposal's change against its base: each beat, contact and span before and after, and the locks it leaves held.</summary>
    internal static PerformanceProposalDiffV1 Diff(
        ScenePerformancePayloadV1 before, ScenePerformancePayloadV1 after, int start, int end, IReadOnlyList<SceneInstanceRecord> instances)
    {
        var events = new List<(int Frame, PerformanceDiffItemV1 Item)>();
        var oldBeats = before.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newBeats = after.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var id in oldBeats.Keys.Union(newBeats.Keys, StringComparer.Ordinal))
        {
            oldBeats.TryGetValue(id, out var was);
            newBeats.TryGetValue(id, out var now);
            if (was == now) continue;
            events.Add((Math.Min(was?.Frame ?? int.MaxValue, now?.Frame ?? int.MaxValue),
                new PerformanceDiffItemV1(id, (now ?? was!).Name, Change(was, now),
                    was is null ? null : $"{was.Name} · frame {was.Frame}", now is null ? null : $"{now.Name} · frame {now.Frame}")));
        }

        var contacts = new List<(int Frame, PerformanceDiffItemV1 Item)>();
        var oldContacts = before.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newContacts = after.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var id in oldContacts.Keys.Union(newContacts.Keys, StringComparer.Ordinal))
        {
            oldContacts.TryGetValue(id, out var was);
            newContacts.TryGetValue(id, out var now);
            if (was is not null && now is not null && SameContact(was, now)) continue;
            contacts.Add((Math.Min(was?.StartFrame ?? int.MaxValue, now?.StartFrame ?? int.MaxValue),
                new PerformanceDiffItemV1(id, ContactLabel(now ?? was!, instances), Change(was, now),
                    was is null ? null : ContactState(was, instances), now is null ? null : ContactState(now, instances))));
        }

        var spans = new List<PerformanceDiffItemV1>();
        var oldSpans = before.Spans.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newSpans = after.Spans.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var id in oldSpans.Keys.Union(newSpans.Keys, StringComparer.Ordinal))
        {
            oldSpans.TryGetValue(id, out var was);
            newSpans.TryGetValue(id, out var now);
            if (was == now) continue;
            spans.Add(new PerformanceDiffItemV1(id, (now ?? was!).ClipName, Change(was, now),
                was is null ? null : SpanState(was), now is null ? null : SpanState(now)));
        }

        // Held in the base and still held, so every locked value is as it was.
        var held = ScenePerformanceService.LockNames(after.Locks);
        string[] preserved = [.. ScenePerformanceService.LockNames(before.Locks).Where(held.Contains)];
        return new PerformanceProposalDiffV1(
            ScenePerformanceService.DescribeChanges(before, after, instances),
            [.. events.OrderBy(x => x.Frame).Select(x => x.Item)],
            [.. contacts.OrderBy(x => x.Frame).Select(x => x.Item)],
            [.. spans],
            preserved,
            OutsideRange(before, after, start, end, instances) is null);
    }

    private static string Change(object? was, object? now) => was is null ? "Added" : now is null ? "Removed" : "Changed";

    private static bool SameHold(PerformanceContactV1 a, PerformanceContactV1 b) =>
        a.Effector == b.Effector && a.PropInstanceId == b.PropInstanceId && a.PropAssetId == b.PropAssetId
        && a.LocalTarget.SequenceEqual(b.LocalTarget) && a.ToleranceMm.Equals(b.ToleranceMm);

    private static bool SameContact(PerformanceContactV1 a, PerformanceContactV1 b) =>
        SameHold(a, b) && a.StartFrame == b.StartFrame && a.EndFrame == b.EndFrame;

    private static string ContactLabel(PerformanceContactV1 contact, IReadOnlyList<SceneInstanceRecord> instances) =>
        $"{ScenePerformanceService.Effector(contact.Effector)} on {instances.FirstOrDefault(x => x.Id == contact.PropInstanceId)?.Name ?? "a removed object"}";

    private static string ContactState(PerformanceContactV1 contact, IReadOnlyList<SceneInstanceRecord> instances) =>
        $"{ContactLabel(contact, instances)} · frames {contact.StartFrame}–{contact.EndFrame} · at {string.Join(", ", contact.LocalTarget.Select(Number))} m · {Number(contact.ToleranceMm)} mm";

    private static string SpanState(PerformanceSpanV1 span) =>
        $"{span.ClipName} · {Number(span.SourceIn)}–{Number(span.SourceOut)} s · frames {span.StartFrame}–{span.EndFrame}";

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string RevisionOrigin(string origin) => $"Proposal ({origin})";

    /// <summary>Why a pending proposal can no longer be applied, or null when its base is still the newest.</summary>
    private static string? StaleReason(
        ScenePerformanceProposalRecord proposal, SceneRecord scene, IReadOnlyList<SceneInstanceRecord> instances, ScenePerformanceSummary? current)
    {
        var actor = instances.FirstOrDefault(x => x.Id == proposal.InstanceId);
        if (actor is null) return "That actor is no longer in the scene.";
        if (current is null) return $"{actor.Name} no longer has a performance this proposal could change.";
        if (scene.Version != proposal.BaseSceneVersion)
            return $"The scene is now version {scene.Version}; this was proposed on version {proposal.BaseSceneVersion}. Read the performance again and propose anew.";
        if (current.Revision != proposal.BaseRevision || !string.Equals(current.PayloadHash, proposal.BasePayloadHash, StringComparison.Ordinal))
            return $"{actor.Name}'s performance is now revision {current.Revision}; this was proposed on revision {proposal.BaseRevision}. Read the performance again and propose anew.";
        return null;
    }

    private async Task<RepositoryResult<ScenePerformanceProposalSummary>> MarkStaleAsync(
        ScenePerformanceProposalRecord proposal, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        proposal.State = Stale;
        proposal.StaleReason = reason;
        proposal.UpdatedAt = now;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
        return RepositoryResult<ScenePerformanceProposalSummary>.Conflict(reason);
    }

    private async Task<ScenePerformanceSummary?> CurrentAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var read = await performances.GetAsync(sceneId, instanceId, cancellationToken);
        return read.Kind == RepositoryResultKind.Ok ? read.Value : null;
    }

    private async Task<ScenePerformanceProposalSummary> DescribeAsync(ScenePerformanceProposalRecord proposal, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleAsync(x => x.Id == proposal.SceneId, cancellationToken);
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        return Describe(proposal, scene, instances, await CurrentAsync(scene.Id, proposal.InstanceId, cancellationToken));
    }

    private static ScenePerformanceProposalSummary Describe(
        ScenePerformanceProposalRecord proposal, SceneRecord scene, IReadOnlyList<SceneInstanceRecord> instances, ScenePerformanceSummary? current)
    {
        var basePayload = ScenePerformanceService.Read(proposal.BasePayloadJson);
        var payload = ScenePerformanceService.Read(proposal.PayloadJson);
        var state = proposal.State;
        var staleReason = proposal.StaleReason;
        if (state == Pending && StaleReason(proposal, scene, instances, current) is { } reason) (state, staleReason) = (Stale, reason);
        SceneCameraSummary? camera = null;
        if (!string.IsNullOrWhiteSpace(proposal.CameraJson))
        {
            try { camera = JsonSerializer.Deserialize<SceneCameraSummary>(proposal.CameraJson, Json); }
            catch (JsonException) { camera = null; }
        }
        return new ScenePerformanceProposalSummary(
            proposal.Id, proposal.SceneId, proposal.InstanceId,
            instances.FirstOrDefault(x => x.Id == proposal.InstanceId)?.Name ?? "Removed actor",
            proposal.BaseSceneVersion, proposal.BaseRevision, proposal.BasePayloadHash,
            proposal.RangeStart, proposal.RangeEnd, proposal.ObservedTime, camera,
            proposal.Origin, proposal.Rationale, state, staleReason,
            payload, proposal.PayloadHash, Diff(basePayload, payload, proposal.RangeStart, proposal.RangeEnd, instances),
            proposal.AppliedRevision, proposal.CreatedAt, proposal.DecidedAt);
    }

    private static SceneCameraSummary Camera(SceneRecord scene) => new(
        scene.CameraYaw, scene.CameraPitch, scene.CameraDistance,
        [scene.CameraTargetX, scene.CameraTargetY, scene.CameraTargetZ], scene.CameraFieldOfView);

    private async Task<SceneInstanceRecord[]> InstancesAsync(Guid sceneId, CancellationToken cancellationToken) =>
        await db.SceneInstances.AsNoTracking().Where(x => x.SceneId == sceneId).OrderBy(x => x.SortOrder).ToArrayAsync(cancellationToken);

    private static Staged Refused(string code, string message) => new(RepositoryResultKind.Invalid, code, message);
    private static WebMcpEnvelope Success(string code, string message, object? data) => new(true, "success", code, message, data);
    private static WebMcpEnvelope Failure(string code, string message) => new(false, "error", code, message);
}
