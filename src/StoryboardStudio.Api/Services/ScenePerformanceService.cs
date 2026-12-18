using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// P02 · the performance one actor gives in a scene (docs/goals/directed-performance.md,
/// sections 5 and 7).
///
/// A performance belongs to one scene instance and is a chain of immutable
/// revisions. Only an explicit save or undo writes one, always against the
/// scene version and revision it was read at, and an undo restores older
/// content as a new revision rather than rewriting history. In this build a
/// performance holds exactly one span, the actor's own clip binding, so the
/// binding stays the one thing that moves the actor and a scene plays exactly
/// as it did before it had a performance. The manual controls and an applied
/// P05 proposal (<see cref="ScenePerformanceProposalService"/>) both write
/// through <see cref="SaveAsync"/>, and staging a proposal makes the same
/// checks first (<see cref="CheckChangeAsync"/>).
/// </summary>
public sealed class ScenePerformanceService(StudioDbContext db, IProjectScope projectScope, TimeProvider timeProvider)
{
    public const string Schema = "framewright.performance/1";
    internal const string ManualOrigin = "Manual";
    internal static readonly string[] Effectors = ["RightHand", "LeftHand", "RightFoot", "LeftFoot"];
    private const int MaxEvents = 64;
    private const int MaxContacts = 8;
    private const int MaxDurationFrames = 2400;
    private const int MaxHistory = 200;
    private const double Tolerance = 1e-9;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Every actor in the scene that has a performance or a clip it could have one for.</summary>
    public async Task<RepositoryResult<ScenePerformanceSummary[]>> ListAsync(Guid sceneId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceSummary[]>.NotFound();
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var performances = await db.ScenePerformances.AsNoTracking().Where(x => x.SceneId == scene.Id).ToArrayAsync(cancellationToken);
        var fps = await FramesPerSecondAsync(cancellationToken);
        var result = new List<ScenePerformanceSummary>();
        foreach (var instance in instances)
        {
            var performance = performances.FirstOrDefault(x => x.InstanceId == instance.Id);
            if (performance is null && !HasClip(instance)) continue;
            result.Add(await DescribeAsync(scene, instance, instances, performance, fps, cancellationToken));
        }
        return RepositoryResult<ScenePerformanceSummary[]>.Ok([.. result]);
    }

    /// <summary>
    /// The actor's performance, or the read-only one-span projection of its clip
    /// binding when it has none. Reading writes nothing.
    /// </summary>
    public async Task<RepositoryResult<ScenePerformanceSummary>> GetAsync(Guid sceneId, Guid instanceId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var instance = instances.FirstOrDefault(x => x.Id == instanceId);
        if (instance is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();
        var performance = await db.ScenePerformances.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SceneId == scene.Id && x.InstanceId == instanceId, cancellationToken);
        if (performance is null && !HasClip(instance))
            return RepositoryResult<ScenePerformanceSummary>.Invalid(NeedsClip(instance));
        return RepositoryResult<ScenePerformanceSummary>.Ok(
            await DescribeAsync(scene, instance, instances, performance, await FramesPerSecondAsync(cancellationToken), cancellationToken));
    }

    /// <summary>Writes one new revision, or refuses and writes nothing.</summary>
    public async Task<RepositoryResult<ScenePerformanceSummary>> SaveAsync(
        Guid sceneId, Guid instanceId, SaveScenePerformanceRequest request, string origin, CancellationToken cancellationToken)
    {
        if (KeyError(request.IdempotencyKey) is { } keyError) return RepositoryResult<ScenePerformanceSummary>.Invalid(keyError);
        if (request.Payload is null) return RepositoryResult<ScenePerformanceSummary>.Invalid("A performance save needs its content.");
        var key = request.IdempotencyKey.Trim();

        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var instance = instances.FirstOrDefault(x => x.Id == instanceId);
        if (instance is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();

        if (Normalize(request.Payload, out var shapeError) is not { } payload)
            return RepositoryResult<ScenePerformanceSummary>.Invalid(shapeError!);
        var hash = Hash(payload);

        // A retried save returns what the first one wrote instead of writing it twice.
        if (await ReplayAsync(scene, instance, instances, key, "Save", hash, cancellationToken) is { } replay) return replay;

        if (scene.Version != request.ExpectedSceneVersion)
            return RepositoryResult<ScenePerformanceSummary>.Conflict(
                $"This scene is now version {scene.Version}. Reopen it before saving the performance, so newer work is not overwritten.");
        if (!HasClip(instance)) return RepositoryResult<ScenePerformanceSummary>.Invalid(NeedsClip(instance));

        var performance = await db.ScenePerformances.SingleOrDefaultAsync(x => x.SceneId == scene.Id && x.InstanceId == instance.Id, cancellationToken);
        var headNumber = performance?.Revision ?? 0;
        if (request.ExpectedRevision != headNumber)
            return RepositoryResult<ScenePerformanceSummary>.Conflict(headNumber == 0
                ? $"{instance.Name} has no saved performance yet. Reopen it before saving."
                : $"This performance is now revision {headNumber}. Reopen it before saving, so newer work is not overwritten.");

        var head = performance is null ? null
            : await db.ScenePerformanceRevisions.AsNoTracking().SingleAsync(x => x.Id == performance.HeadRevisionId, cancellationToken);
        var headPayload = head is null ? null : Read(head.PayloadJson);
        if (await CheckChangeAsync(payload, instance, instances, headPayload, cancellationToken) is { } refused)
            return RepositoryResult<ScenePerformanceSummary>.Invalid(refused);
        if (head is not null && head.PayloadHash == hash)
            return RepositoryResult<ScenePerformanceSummary>.Invalid($"Nothing has changed since revision {head.Revision}, so no revision was written.");

        var changes = headPayload is null ? ["First revision, made from the clip binding."] : DescribeChanges(headPayload, payload, instances);
        return await WriteAsync(scene, instance, instances, performance, payload, hash, "Save", Origin(origin),
            parent: head?.Revision, restores: null, changes, key, cancellationToken);
    }

    /// <summary>
    /// Restores the content the head revision was built on, as a new revision.
    /// Repeating it steps further back; nothing already written changes.
    /// </summary>
    public async Task<RepositoryResult<ScenePerformanceSummary>> UndoAsync(
        Guid sceneId, Guid instanceId, UndoScenePerformanceRequest request, string origin, CancellationToken cancellationToken)
    {
        if (KeyError(request.IdempotencyKey) is { } keyError) return RepositoryResult<ScenePerformanceSummary>.Invalid(keyError);
        var key = request.IdempotencyKey.Trim();
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();
        var instances = await InstancesAsync(scene.Id, cancellationToken);
        var instance = instances.FirstOrDefault(x => x.Id == instanceId);
        if (instance is null) return RepositoryResult<ScenePerformanceSummary>.NotFound();

        if (await ReplayAsync(scene, instance, instances, key, "Undo", null, cancellationToken) is { } replay) return replay;

        if (scene.Version != request.ExpectedSceneVersion)
            return RepositoryResult<ScenePerformanceSummary>.Conflict(
                $"This scene is now version {scene.Version}. Reopen it before undoing, so newer work is not overwritten.");
        var performance = await db.ScenePerformances.SingleOrDefaultAsync(x => x.SceneId == scene.Id && x.InstanceId == instance.Id, cancellationToken);
        if (performance is null) return RepositoryResult<ScenePerformanceSummary>.Invalid($"{instance.Name} has no saved performance to undo.");
        if (request.ExpectedRevision != performance.Revision)
            return RepositoryResult<ScenePerformanceSummary>.Conflict(
                $"This performance is now revision {performance.Revision}. Reopen it before undoing, so newer work is not overwritten.");

        var head = await db.ScenePerformanceRevisions.AsNoTracking().SingleAsync(x => x.Id == performance.HeadRevisionId, cancellationToken);
        if (head.ParentRevision is not { } parentNumber)
            return RepositoryResult<ScenePerformanceSummary>.Invalid($"Revision {head.Revision} is where this performance starts, so there is nothing to undo.");
        var target = await db.ScenePerformanceRevisions.AsNoTracking()
            .SingleAsync(x => x.PerformanceId == performance.Id && x.Revision == parentNumber, cancellationToken);
        var headPayload = Read(head.PayloadJson);
        var restored = Read(target.PayloadJson);

        if (await ValidateAgainstSceneAsync(restored, instance, instances, cancellationToken) is { } sceneError)
            return RepositoryResult<ScenePerformanceSummary>.Invalid(
                $"Undo would restore revision {target.Revision}, which no longer fits the scene: {sceneError}");
        if (LockViolation(headPayload, restored) is { } locked) return RepositoryResult<ScenePerformanceSummary>.Invalid(locked);

        string[] changes = [$"Undid revision {head.Revision}, restoring revision {target.Revision}.", .. DescribeChanges(headPayload, restored, instances)];
        return await WriteAsync(scene, instance, instances, performance, restored, target.PayloadHash, "Undo", Origin(origin),
            parent: target.ParentRevision, restores: target.Revision, changes, key, cancellationToken);
    }

    /// <summary>
    /// The scene-side half of the locks: refuses a scene save that would move a
    /// locked camera, change or remove a timing-locked actor's clip, or re-pin
    /// or remove a prop an anchor-locked contact holds. Called by
    /// <see cref="SceneService.SaveAsync"/> before anything is written.
    /// </summary>
    internal static async Task<string?> SceneSaveViolationAsync(
        StudioDbContext db, SceneRecord scene, SaveSceneRequest request, IReadOnlyList<SceneInstanceRecord> existing,
        CancellationToken cancellationToken)
    {
        var performances = await db.ScenePerformances.AsNoTracking().Where(x => x.SceneId == scene.Id).ToArrayAsync(cancellationToken);
        if (performances.Length == 0) return null;
        var headIds = performances.Select(x => x.HeadRevisionId).ToArray();
        var heads = await db.ScenePerformanceRevisions.AsNoTracking().Where(x => headIds.Contains(x.Id)).ToArrayAsync(cancellationToken);
        var requested = (request.Instances ?? []).ToDictionary(x => x.Id);
        foreach (var performance in performances)
        {
            var head = heads.FirstOrDefault(x => x.Id == performance.HeadRevisionId);
            if (head is null) continue;
            var payload = Read(head.PayloadJson);
            // An actor already removed holds nothing: it could only be removed with every lock off.
            var actor = existing.FirstOrDefault(x => x.Id == performance.InstanceId);
            if (actor is null) continue;
            var name = actor.Name;
            // Removing the actor would release its locks without a revision that says so, and
            // leave a locked camera no panel could unlock. Every lock comes off first.
            var held = LockNames(payload.Locks);
            if (!requested.TryGetValue(actor.Id, out var kept))
            {
                if (held.Length > 0)
                    return $"{name}'s performance locks its {string.Join(", ", held)}, so {name} cannot be removed. Unlock {(held.Length == 1 ? "it" : "them")} in the performance first.";
                continue;
            }
            if (payload.Locks.Camera && !SameCamera(scene, request.Camera))
                return $"{name}'s performance locks the camera. Unlock the camera in the performance before moving it.";
            if (payload.Locks.Timing && !SameClip(actor, kept.Clip))
                return $"{name}'s performance locks its timing, so its clip, trim, speed, loop and root motion cannot change. Unlock timing in the performance first.";
            if (payload.Locks.PropAnchors)
            {
                foreach (var contact in payload.Contacts)
                {
                    var prop = existing.FirstOrDefault(x => x.Id == contact.PropInstanceId);
                    if (prop is null) continue;
                    if (!requested.TryGetValue(prop.Id, out var keptProp))
                        return $"{name}'s performance locks its prop anchors, so {prop.Name} cannot be removed. Unlock prop anchors in the performance first.";
                    if (keptProp.AssetId != prop.AssetId)
                        return $"{name}'s performance locks its prop anchors, so {prop.Name} cannot be pinned to another model. Unlock prop anchors in the performance first.";
                }
            }
        }
        return null;
    }

    /// <summary>The stable content hash of a payload, as stored and compared.</summary>
    internal static string Hash(ScenePerformancePayloadV1 payload) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload, Json))).ToLowerInvariant();

    internal static string Serialize(ScenePerformancePayloadV1 payload) => JsonSerializer.Serialize(payload, Json);

    internal static ScenePerformancePayloadV1 Read(string json) =>
        JsonSerializer.Deserialize<ScenePerformancePayloadV1>(json, Json)
        ?? throw new InvalidDataException("A stored performance revision is empty.");

    /// <summary>
    /// Checks the payload's own shape and returns it in its stored form: names
    /// trimmed, beats ordered by frame, contacts by start, the cast holding only
    /// what it means. Null with an error when the shape is wrong.
    /// </summary>
    internal static ScenePerformancePayloadV1? Normalize(ScenePerformancePayloadV1 payload, out string? error)
    {
        error = null;
        if (!string.Equals(payload.Schema, Schema, StringComparison.Ordinal))
        { error = $"Only a {Schema} performance can be saved."; return null; }
        if (payload.FramesPerSecond is < 1 or > 120)
        { error = "A performance runs at 1 to 120 frames per second."; return null; }
        if (payload.DurationFrames is < 1 or > MaxDurationFrames)
        { error = $"A performance lasts 1 to {MaxDurationFrames} frames."; return null; }
        if (payload.Spans is not { Length: 1 } || payload.Spans[0] is null)
        { error = "A performance in this build holds exactly one clip span: the actor's own clip."; return null; }
        if (payload.Events is null || payload.Contacts is null || payload.Cast is null || payload.Locks is null)
        { error = "A performance needs its beats, contacts, cast and locks, even when they are empty."; return null; }
        if (payload.Events.Length > MaxEvents) { error = $"A performance holds up to {MaxEvents} beats."; return null; }
        if (payload.Contacts.Length > MaxContacts) { error = $"A performance holds up to {MaxContacts} contacts."; return null; }
        if ((payload.Rationale ?? "").Trim().Length > 600) { error = "The performance note must be 600 characters or fewer."; return null; }

        var span = payload.Spans[0];
        if (!ValidId(span.Id)) { error = "The clip span needs an id of 1 to 64 characters."; return null; }

        var events = new List<PerformanceEventV1>();
        foreach (var beat in payload.Events)
        {
            if (beat is null || !ValidId(beat.Id)) { error = "Every beat needs an id of 1 to 64 characters."; return null; }
            var name = (beat.Name ?? "").Trim();
            if (name.Length is 0 or > 60) { error = "Every beat needs a name of 1 to 60 characters."; return null; }
            if (beat.Frame < 0 || beat.Frame > payload.DurationFrames)
            { error = $"{name} at frame {beat.Frame} lies outside the performance's 0 to {payload.DurationFrames} frames."; return null; }
            events.Add(beat with { Id = beat.Id.Trim(), Name = name });
        }
        if (events.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != events.Count) { error = "Two beats share one id."; return null; }
        if (events.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != events.Count)
        { error = "Two beats share one name. Give each beat its own name, so a change names the beat it moved."; return null; }

        var contacts = new List<PerformanceContactV1>();
        foreach (var contact in payload.Contacts)
        {
            if (contact is null || !ValidId(contact.Id)) { error = "Every contact needs an id of 1 to 64 characters."; return null; }
            if (!Effectors.Contains(contact.Effector, StringComparer.Ordinal))
            { error = $"A contact is held by one of {string.Join(", ", Effectors)}."; return null; }
            if (contact.LocalTarget is not { Length: 3 } || contact.LocalTarget.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100))
            { error = "A contact's target is three finite values, in metres, within 100 m of the prop's origin."; return null; }
            if (contact.StartFrame < 0 || contact.EndFrame > payload.DurationFrames || contact.EndFrame < contact.StartFrame)
            { error = $"{Effector(contact.Effector)}'s contact must start and end inside the performance's 0 to {payload.DurationFrames} frames, start first."; return null; }
            if (!double.IsFinite(contact.ToleranceMm) || contact.ToleranceMm is <= 0 or > 100)
            { error = "A contact's tolerance is more than 0 and at most 100 mm."; return null; }
            contacts.Add(contact with
            {
                Id = contact.Id.Trim(),
                LocalTarget = [.. contact.LocalTarget.Select(value => Math.Round(value, 6))],
            });
        }
        if (contacts.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != contacts.Count) { error = "Two contacts share one id."; return null; }
        // One hand cannot hold two places at once.
        foreach (var group in contacts.GroupBy(x => x.Effector))
        {
            var ordered = group.OrderBy(x => x.StartFrame).ToArray();
            for (var index = 1; index < ordered.Length; index++)
                if (ordered[index].StartFrame <= ordered[index - 1].EndFrame)
                { error = $"{Effector(group.Key)} would hold two contacts at once, from frame {ordered[index].StartFrame}. One hand or foot holds one place at a time."; return null; }
        }

        var mode = (payload.Cast.IdentityMode ?? "").Trim();
        if (mode.Length == 0) mode = BlockingCast.UniquePerson;
        var character = mode == BlockingCast.ExactCharacter && !string.IsNullOrWhiteSpace(payload.Cast.CharacterReferenceId)
            ? payload.Cast.CharacterReferenceId.Trim() : null;
        var wardrobe = string.IsNullOrWhiteSpace(payload.Cast.WardrobeReferenceId) ? null : payload.Cast.WardrobeReferenceId.Trim();
        if (BlockingCast.Validate("actor", mode, character, wardrobe) is { } castError) { error = castError; return null; }

        return new ScenePerformancePayloadV1(
            Schema, payload.FramesPerSecond, payload.DurationFrames,
            [span with { Id = span.Id.Trim() }],
            [.. events.OrderBy(x => x.Frame).ThenBy(x => x.Name, StringComparer.Ordinal)],
            [.. contacts.OrderBy(x => x.StartFrame).ThenBy(x => x.Id, StringComparer.Ordinal)],
            new PerformanceCastV1(mode, character, wardrobe),
            payload.Locks,
            (payload.Rationale ?? "").Trim());
    }

    /// <summary>
    /// What every write of a payload must pass, whoever asked for it: the actor
    /// still has its clip, the payload fits the scene as it is now, and no value
    /// the head revision locks changes. A save and a staged proposal both call
    /// this, so a proposal that stages is one a save of the same payload accepts.
    /// </summary>
    internal async Task<string?> CheckChangeAsync(
        ScenePerformancePayloadV1 payload, SceneInstanceRecord actor, IReadOnlyList<SceneInstanceRecord> instances,
        ScenePerformancePayloadV1? head, CancellationToken cancellationToken)
    {
        if (!HasClip(actor)) return NeedsClip(actor);
        if (await ValidateAgainstSceneAsync(payload, actor, instances, cancellationToken) is { } sceneError) return sceneError;
        return head is null ? null : LockViolation(head, payload);
    }

    /// <summary>
    /// The checks a payload needs against the scene as it is now: the span is
    /// the actor's own clip binding, every contact holds another object of this
    /// scene on the revision it is pinned to, and the cast names authorities
    /// this project holds.
    /// </summary>
    private async Task<string?> ValidateAgainstSceneAsync(
        ScenePerformancePayloadV1 payload, SceneInstanceRecord actor, IReadOnlyList<SceneInstanceRecord> instances,
        CancellationToken cancellationToken)
    {
        var span = payload.Spans[0];
        if (SpanMismatch(span, actor) is { } mismatch)
            return $"The performance's clip span must be {actor.Name}'s clip binding as the scene holds it: {mismatch}. Reopen the scene and save again.";
        if (span.StartFrame != 0 || span.EndFrame != payload.DurationFrames)
            return $"The clip span covers the whole performance, frames 0 to {payload.DurationFrames}.";

        foreach (var contact in payload.Contacts)
        {
            var prop = instances.FirstOrDefault(x => x.Id == contact.PropInstanceId);
            if (prop is null) return $"{Effector(contact.Effector)}'s contact holds an object that is not in this scene.";
            if (prop.Id == actor.Id) return $"{Effector(contact.Effector)}'s contact must hold another object, not {actor.Name} itself.";
            if (contact.PropAssetId != prop.AssetId)
                return $"{Effector(contact.Effector)}'s anchor was chosen on another revision of {prop.Name}. Choose the point on the revision the scene holds.";
        }

        var referenceIds = new[] { payload.Cast.CharacterReferenceId, payload.Cast.WardrobeReferenceId }
            .Where(x => x is not null).Select(x => x!).Distinct(StringComparer.Ordinal).ToArray();
        if (referenceIds.Length > 0)
        {
            var known = await db.References.AsNoTracking().Where(x => referenceIds.Contains(x.Id))
                .Select(x => new { x.Id, x.Category }).ToArrayAsync(cancellationToken);
            var missing = referenceIds.Except(known.Select(x => x.Id), StringComparer.Ordinal).ToArray();
            if (missing.Length > 0)
                return $"The cast names an authority this project does not hold: {string.Join(", ", missing)}.";
            if (payload.Cast.CharacterReferenceId is { } characterId
                && known.Single(x => x.Id == characterId).Category != "Character")
                return "An exact-character actor is cast as a character authority.";
        }
        return null;
    }

    internal static string[] LockNames(PerformanceLocksV1 locks) =>
    [
        .. locks.Timing ? ["timing"] : Array.Empty<string>(),
        .. locks.ContactWindows ? ["contact windows"] : Array.Empty<string>(),
        .. locks.PropAnchors ? ["prop anchors"] : Array.Empty<string>(),
        .. locks.Camera ? ["camera"] : Array.Empty<string>(),
        .. locks.Casting ? ["casting"] : Array.Empty<string>(),
    ];

    /// <summary>The first locked value the next payload changes, worded for the artist; null when none.</summary>
    internal static string? LockViolation(ScenePerformancePayloadV1 head, ScenePerformancePayloadV1 next)
    {
        var locks = head.Locks;
        if (locks.Timing && !SameTiming(head, next))
            return "Timing is locked. Unlock timing and save that first; then a beat, the duration or the clip can change.";
        if (locks.ContactWindows && !SameWindows(head, next))
            return "Contact windows are locked. Unlock them and save that first; then a contact's frames can change.";
        if (locks.PropAnchors && !SameAnchors(head, next))
            return "Prop anchors are locked. Unlock them and save that first; then what a contact holds can change.";
        if (locks.Casting && head.Cast != next.Cast)
            return "Casting is locked. Unlock casting and save that first; then the actor's identity or appearance can change.";
        return null;
    }

    private static bool SameTiming(ScenePerformancePayloadV1 a, ScenePerformancePayloadV1 b) =>
        a.FramesPerSecond == b.FramesPerSecond && a.DurationFrames == b.DurationFrames
        && a.Spans.Length == b.Spans.Length && a.Spans.Zip(b.Spans).All(pair => SameSpan(pair.First, pair.Second))
        && a.Events.Select(x => (x.Id, x.Frame)).OrderBy(x => x.Id, StringComparer.Ordinal)
            .SequenceEqual(b.Events.Select(x => (x.Id, x.Frame)).OrderBy(x => x.Id, StringComparer.Ordinal));

    private static bool SameWindows(ScenePerformancePayloadV1 a, ScenePerformancePayloadV1 b) =>
        a.Contacts.Select(x => (x.Id, x.StartFrame, x.EndFrame)).OrderBy(x => x.Id, StringComparer.Ordinal)
            .SequenceEqual(b.Contacts.Select(x => (x.Id, x.StartFrame, x.EndFrame)).OrderBy(x => x.Id, StringComparer.Ordinal));

    private static bool SameAnchors(ScenePerformancePayloadV1 a, ScenePerformancePayloadV1 b) =>
        a.Contacts.Length == b.Contacts.Length
        && a.Contacts.OrderBy(x => x.Id, StringComparer.Ordinal).Zip(b.Contacts.OrderBy(x => x.Id, StringComparer.Ordinal))
            .All(pair => pair.First.Id == pair.Second.Id && pair.First.Effector == pair.Second.Effector
                && pair.First.PropInstanceId == pair.Second.PropInstanceId && pair.First.PropAssetId == pair.Second.PropAssetId
                && pair.First.LocalTarget.SequenceEqual(pair.Second.LocalTarget));

    private static bool SameSpan(PerformanceSpanV1 a, PerformanceSpanV1 b) =>
        a.Id == b.Id && a.ClipAssetId == b.ClipAssetId && a.ClipName == b.ClipName
        && Near(a.SourceIn, b.SourceIn) && Near(a.SourceOut, b.SourceOut) && Near(a.Speed, b.Speed)
        && a.Loop == b.Loop && a.RootMotion == b.RootMotion && a.MotionVersion == b.MotionVersion
        && a.StartFrame == b.StartFrame && a.EndFrame == b.EndFrame;

    private static string? SpanMismatch(PerformanceSpanV1 span, SceneInstanceRecord actor)
    {
        if (actor.ClipAssetId != span.ClipAssetId || actor.ClipName != span.ClipName)
            return $"it holds {actor.ClipName}, not {span.ClipName}";
        if (!Near(actor.ClipStart, span.SourceIn) || !Near(actor.ClipEnd, span.SourceOut))
            return $"its trim is {Seconds(actor.ClipStart)} to {Seconds(actor.ClipEnd)} s, not {Seconds(span.SourceIn)} to {Seconds(span.SourceOut)} s";
        if (!Near(actor.ClipSpeed, span.Speed)) return $"its speed is {Seconds(actor.ClipSpeed)}, not {Seconds(span.Speed)}";
        if (actor.ClipLoop != span.Loop) return actor.ClipLoop ? "it loops" : "it does not loop";
        if ((actor.ClipRootMotion ?? nameof(ClipRootMotion.Hold)) != span.RootMotion)
            return $"its root motion is {actor.ClipRootMotion ?? nameof(ClipRootMotion.Hold)}, not {span.RootMotion}";
        if (actor.ClipMotionVersion != span.MotionVersion)
            return $"it plays under motion version {actor.ClipMotionVersion}, not {span.MotionVersion}";
        return null;
    }

    private static bool SameClip(SceneInstanceRecord actor, SceneClipBindingSummary? clip) =>
        clip is not null && clip.ClipAssetId == actor.ClipAssetId && clip.ClipName == actor.ClipName
        && Near(clip.Start, actor.ClipStart) && Near(clip.End, actor.ClipEnd) && Near(clip.Speed, actor.ClipSpeed)
        && clip.Loop == actor.ClipLoop && clip.RootMotion == (actor.ClipRootMotion ?? nameof(ClipRootMotion.Hold))
        && (clip.MotionVersion ?? actor.ClipMotionVersion) == actor.ClipMotionVersion;

    private static bool SameCamera(SceneRecord scene, SceneCameraSummary? camera) =>
        camera is { Target.Length: 3 }
        && scene.CameraYaw == camera.Yaw && scene.CameraPitch == camera.Pitch && scene.CameraDistance == camera.Distance
        && scene.CameraTargetX == camera.Target[0] && scene.CameraTargetY == camera.Target[1] && scene.CameraTargetZ == camera.Target[2]
        && scene.CameraFieldOfView == camera.FieldOfView;

    /// <summary>What differs between two payloads, in the artist's words.</summary>
    internal static string[] DescribeChanges(ScenePerformancePayloadV1 before, ScenePerformancePayloadV1 after, IReadOnlyList<SceneInstanceRecord> instances)
    {
        var changes = new List<string>();
        if (before.FramesPerSecond != after.FramesPerSecond) changes.Add($"Rate {before.FramesPerSecond} → {after.FramesPerSecond} fps.");
        if (before.DurationFrames != after.DurationFrames) changes.Add($"Duration {before.DurationFrames} → {after.DurationFrames} frames.");
        if (!SameSpan(before.Spans[0] with { StartFrame = 0, EndFrame = 0 }, after.Spans[0] with { StartFrame = 0, EndFrame = 0 }))
            changes.Add($"The clip span now follows the scene's binding: {after.Spans[0].ClipName}, {Seconds(after.Spans[0].SourceIn)} to {Seconds(after.Spans[0].SourceOut)} s.");

        var oldBeats = before.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newBeats = after.Events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        foreach (var beat in after.Events)
        {
            if (!oldBeats.TryGetValue(beat.Id, out var was)) { changes.Add($"Added beat {beat.Name} at frame {beat.Frame}."); continue; }
            if (was.Name != beat.Name) changes.Add($"Renamed beat {was.Name} to {beat.Name}.");
            if (was.Frame != beat.Frame) changes.Add($"{beat.Name}: frame {was.Frame} → {beat.Frame}.");
        }
        foreach (var beat in before.Events.Where(x => !newBeats.ContainsKey(x.Id))) changes.Add($"Removed beat {beat.Name} (frame {beat.Frame}).");

        var oldContacts = before.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var newContacts = after.Contacts.ToDictionary(x => x.Id, StringComparer.Ordinal);
        string Prop(Guid id) => instances.FirstOrDefault(x => x.Id == id)?.Name ?? "a removed object";
        foreach (var contact in after.Contacts)
        {
            var label = $"{Effector(contact.Effector)} on {Prop(contact.PropInstanceId)}";
            if (!oldContacts.TryGetValue(contact.Id, out var was)) { changes.Add($"Added contact: {label}, frames {contact.StartFrame}–{contact.EndFrame}."); continue; }
            if (was.StartFrame != contact.StartFrame || was.EndFrame != contact.EndFrame)
                changes.Add($"{label}: frames {was.StartFrame}–{was.EndFrame} → {contact.StartFrame}–{contact.EndFrame}.");
            if (was.Effector != contact.Effector || was.PropInstanceId != contact.PropInstanceId || was.PropAssetId != contact.PropAssetId
                || !was.LocalTarget.SequenceEqual(contact.LocalTarget))
                changes.Add($"{label}: the anchor moved to {string.Join(", ", contact.LocalTarget.Select(Seconds))} m.");
            if (!Near(was.ToleranceMm, contact.ToleranceMm)) changes.Add($"{label}: tolerance {Seconds(was.ToleranceMm)} → {Seconds(contact.ToleranceMm)} mm.");
        }
        foreach (var contact in before.Contacts.Where(x => !newContacts.ContainsKey(x.Id)))
            changes.Add($"Removed contact: {Effector(contact.Effector)} on {Prop(contact.PropInstanceId)}.");

        if (before.Cast != after.Cast) changes.Add($"Cast: {DescribeCast(before.Cast)} → {DescribeCast(after.Cast)}.");
        foreach (var (name, was, now) in new[]
        {
            ("timing", before.Locks.Timing, after.Locks.Timing),
            ("contact windows", before.Locks.ContactWindows, after.Locks.ContactWindows),
            ("prop anchors", before.Locks.PropAnchors, after.Locks.PropAnchors),
            ("camera", before.Locks.Camera, after.Locks.Camera),
            ("casting", before.Locks.Casting, after.Locks.Casting),
        })
        {
            if (was != now) changes.Add(now ? $"Locked {name}." : $"Unlocked {name}.");
        }
        if (before.Rationale != after.Rationale) changes.Add("Edited the note.");
        return [.. changes];
    }

    private async Task<RepositoryResult<ScenePerformanceSummary>> WriteAsync(
        SceneRecord scene, SceneInstanceRecord actor, IReadOnlyList<SceneInstanceRecord> instances,
        ScenePerformanceRecord? performance, ScenePerformancePayloadV1 payload, string hash,
        string kind, string origin, int? parent, int? restores, string[] changes, string key,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var number = (performance?.Revision ?? 0) + 1;
        if (performance is null)
        {
            performance = new ScenePerformanceRecord
            {
                Id = Guid.NewGuid(), ProjectId = projectScope.ProjectId, SceneId = scene.Id, InstanceId = actor.Id,
                CreatedAt = now,
            };
            db.ScenePerformances.Add(performance);
        }
        var revision = new ScenePerformanceRevisionRecord
        {
            Id = Guid.NewGuid(), ProjectId = projectScope.ProjectId, PerformanceId = performance.Id,
            Revision = number, ParentRevision = parent, RestoresRevision = restores,
            Kind = kind, Origin = origin, PayloadJson = Serialize(payload), PayloadHash = hash,
            ChangesJson = JsonSerializer.Serialize(changes, Json), SceneVersion = scene.Version,
            ActorAssetId = actor.AssetId, IdempotencyKey = key, CreatedAt = now,
        };
        db.ScenePerformanceRevisions.Add(revision);
        performance.Revision = number;
        performance.HeadRevisionId = revision.Id;
        performance.UpdatedAt = now;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = kind == "Undo" ? "ScenePerformanceUndone" : "ScenePerformanceSaved",
            TargetType = "ScenePerformance", TargetId = performance.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { sceneId = scene.Id, instanceId = actor.Id, revision = number, restores, hash, origin }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            // Another save took this revision number, this actor or this key first.
            db.ChangeTracker.Clear();
            return RepositoryResult<ScenePerformanceSummary>.Conflict(
                "This performance changed while it was being saved. Reopen it before saving again.");
        }
        return RepositoryResult<ScenePerformanceSummary>.Ok(
            await DescribeAsync(scene, actor, instances, performance, await FramesPerSecondAsync(cancellationToken), cancellationToken));
    }

    private async Task<RepositoryResult<ScenePerformanceSummary>?> ReplayAsync(
        SceneRecord scene, SceneInstanceRecord actor, IReadOnlyList<SceneInstanceRecord> instances,
        string key, string kind, string? hash, CancellationToken cancellationToken)
    {
        var earlier = await db.ScenePerformanceRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (earlier is null) return null;
        var performance = await db.ScenePerformances.AsNoTracking().SingleOrDefaultAsync(x => x.Id == earlier.PerformanceId, cancellationToken);
        var same = performance is not null && performance.SceneId == scene.Id && performance.InstanceId == actor.Id
            && earlier.Kind == kind && (hash is null || earlier.PayloadHash == hash);
        return same
            ? RepositoryResult<ScenePerformanceSummary>.Ok(
                await DescribeAsync(scene, actor, instances, performance, await FramesPerSecondAsync(cancellationToken), cancellationToken))
            : RepositoryResult<ScenePerformanceSummary>.Conflict("That idempotency key already belongs to a different performance change.");
    }

    private async Task<ScenePerformanceSummary> DescribeAsync(
        SceneRecord scene, SceneInstanceRecord actor, IReadOnlyList<SceneInstanceRecord> instances,
        ScenePerformanceRecord? performance, int fps, CancellationToken cancellationToken)
    {
        if (performance is null)
        {
            var projection = Projection(actor, fps);
            return new ScenePerformanceSummary(
                null, scene.Id, actor.Id, actor.Name, scene.Version, 0, "Clip binding", true,
                projection, Hash(projection),
                ["This clip has no performance yet. It plays as a single span; start a performance to add beats, a contact and locks."], []);
        }

        var revisions = (await db.ScenePerformanceRevisions.AsNoTracking()
                .Where(x => x.PerformanceId == performance.Id).ToArrayAsync(cancellationToken))
            .OrderByDescending(x => x.Revision).Take(MaxHistory).ToArray();
        var head = revisions.Single(x => x.Id == performance.HeadRevisionId);
        var payload = Read(head.PayloadJson);
        var findings = new List<string>();
        if (!HasClip(actor))
            findings.Add($"{actor.Name} no longer has a clip in the scene. Bind one again before saving the performance.");
        else if (SpanMismatch(payload.Spans[0], actor) is { } mismatch)
            findings.Add($"The scene's clip binding changed after revision {head.Revision}: {mismatch}. Save to make the performance follow it.");
        if (head.ActorAssetId != actor.AssetId)
            findings.Add($"{actor.Name} is now pinned to another model revision than revision {head.Revision} was saved against.");
        foreach (var contact in payload.Contacts)
        {
            var prop = instances.FirstOrDefault(x => x.Id == contact.PropInstanceId);
            if (prop is null) findings.Add($"{Effector(contact.Effector)}'s contact holds an object that is no longer in the scene.");
            else if (prop.AssetId != contact.PropAssetId)
                findings.Add($"{Effector(contact.Effector)}'s anchor was chosen on another revision of {prop.Name}. Choose the point again.");
        }
        return new ScenePerformanceSummary(
            performance.Id, scene.Id, actor.Id, actor.Name, scene.Version, performance.Revision, "Performance", false,
            payload, head.PayloadHash, [.. findings],
            [.. revisions.Select(x => new ScenePerformanceRevisionSummary(
                x.Revision, x.Kind, x.Origin, x.RestoresRevision,
                JsonSerializer.Deserialize<string[]>(x.ChangesJson, Json) ?? [], x.PayloadHash, x.SceneVersion, x.CreatedAt))],
            head.ParentRevision);
    }

    /// <summary>
    /// The clip binding read as a one-span performance with nothing else. Never
    /// stored: it is what an actor without a performance already plays.
    /// </summary>
    internal static ScenePerformancePayloadV1 Projection(SceneInstanceRecord actor, int fps)
    {
        var speed = actor.ClipSpeed > 0 ? actor.ClipSpeed : 1;
        var frames = (int)Math.Clamp(Math.Round((actor.ClipEnd - actor.ClipStart) / speed * fps, MidpointRounding.AwayFromZero), 1, MaxDurationFrames);
        return new ScenePerformancePayloadV1(
            Schema, fps, frames,
            [new PerformanceSpanV1("clip", actor.ClipAssetId ?? Guid.Empty, actor.ClipName ?? "", actor.ClipStart, actor.ClipEnd,
                actor.ClipSpeed, actor.ClipLoop, actor.ClipRootMotion ?? nameof(ClipRootMotion.Hold), actor.ClipMotionVersion, 0, frames)],
            [], [], new PerformanceCastV1(BlockingCast.UniquePerson, null, null),
            new PerformanceLocksV1(false, false, false, false, false), "");
    }

    private async Task<SceneInstanceRecord[]> InstancesAsync(Guid sceneId, CancellationToken cancellationToken) =>
        await db.SceneInstances.AsNoTracking().Where(x => x.SceneId == sceneId).OrderBy(x => x.SortOrder).ToArrayAsync(cancellationToken);

    private async Task<int> FramesPerSecondAsync(CancellationToken cancellationToken)
    {
        var fps = await db.Projects.AsNoTracking().Where(x => x.Id == projectScope.ProjectId)
            .Select(x => x.FramesPerSecond).FirstOrDefaultAsync(cancellationToken);
        return fps is >= 1 and <= 120 ? fps : 24;
    }

    private static bool HasClip(SceneInstanceRecord instance) => instance.ClipAssetId is not null && instance.ClipName is not null;

    private static string NeedsClip(SceneInstanceRecord instance) =>
        $"Bind a clip to {instance.Name} before giving it a performance: a performance in this build follows one clip.";

    private static string? KeyError(string? key) =>
        string.IsNullOrWhiteSpace(key) || key.Trim().Length > 128 ? "Supply an idempotency key of 1 to 128 characters." : null;

    private static string Origin(string origin) => string.IsNullOrWhiteSpace(origin) ? ManualOrigin : origin.Trim();

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Trim().Length <= 64;

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;

    private static string Seconds(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    internal static string Effector(string effector) => effector switch
    {
        "RightHand" => "Right hand",
        "LeftHand" => "Left hand",
        "RightFoot" => "Right foot",
        "LeftFoot" => "Left foot",
        _ => effector,
    };

    private static string DescribeCast(PerformanceCastV1 cast) =>
        cast.IdentityMode == BlockingCast.ExactCharacter ? $"{cast.CharacterReferenceId}{(cast.WardrobeReferenceId is null ? "" : $" wearing {cast.WardrobeReferenceId}")}"
        : $"{cast.IdentityMode}{(cast.WardrobeReferenceId is null ? "" : $" wearing {cast.WardrobeReferenceId}")}";
}
