using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// Models already read, by the hash of their bytes. Content never changes under
/// a hash, so nothing here can go stale; it only has to stay small.
/// </summary>
public sealed class CharacterCache
{
    internal sealed record Header(int Joints, string JointNames, string[] Clips, CharacterMotionScript? Script);
    internal sealed record Loaded(SkinnedModel? Model, HumanoidMap? Map, string? Problem, GlbRigProfile Rig, GlbClipSummary[] Clips, Shape Shape);
    internal sealed record Shape(int Triangles, double[] Min, double[] Max);

    /// <summary>What a list of motions needs to know of a clip file, kept long after the file itself is let go.</summary>
    internal sealed record ClipFile(string Fingerprint, (string Name, double Duration, bool Supported, string[] Findings)[] Clips);

    private const int Kept = 4;
    private readonly object gate = new();
    private readonly LinkedList<(string Hash, Loaded Value)> recent = [];
    internal ConcurrentDictionary<string, Header?> Headers { get; } = new(StringComparer.Ordinal);
    internal ConcurrentDictionary<string, ClipFile> ClipFiles { get; } = new(StringComparer.Ordinal);

    internal Loaded? Find(string hash)
    {
        lock (gate)
        {
            for (var node = recent.First; node is not null; node = node.Next)
                if (node.Value.Hash == hash) { recent.Remove(node); recent.AddFirst(node); return node.Value.Value; }
            return null;
        }
    }

    internal void Keep(string hash, Loaded value)
    {
        lock (gate)
        {
            if (recent.Any(entry => entry.Hash == hash)) return;
            recent.AddFirst((hash, value));
            while (recent.Count > Kept) recent.RemoveLast();
        }
    }
}

/// <summary>
/// Rig &amp; Animate: everything the page and the MCP tools can ask of a character.
///
/// Both ask here, so an assistant and an artist looking at the same pose are
/// looking at the same numbers. Nothing in this service changes a character. It
/// writes a new clip in the library, which starts unreviewed like any other
/// import, and notes about what looks wrong.
/// </summary>
public sealed class CharacterStudio(StudioDbContext db, AssetStore assets, CharacterCache cache, ICompilerSkeletonProfiles profiles, StudioRepository repository)
{
    public const string MadeHere = "Rig & Animate";
    public const string MadeByAssistant = "Rig & Animate (assistant)";
    private const double LeastClip = 0.1;

    public async Task<IReadOnlyList<CharacterListItem>> ListAsync(CancellationToken cancellationToken)
    {
        var models = await ModelsAsync(cancellationToken);
        var items = new List<CharacterListItem>();
        foreach (var asset in models)
            if (await HeaderAsync(asset, cancellationToken) is { Script: null } header)
                items.Add(new CharacterListItem(asset.Id, asset.RevisionFamilyId ?? asset.Id, asset.DisplayName, asset.RevisionNumber ?? 1,
                    asset.RevisionFamilyId is null || asset.IsCurrentRevision, header.Joints > 0, header.Joints, header.Clips.Length,
                    asset.RevisionEngine is { Length: > 0 } engine ? engine : asset.Source, asset.CreatedAt));
        return items;
    }

    /// <summary>The key poses of a built-in motion, to copy and change.</summary>
    public static RepositoryResult<CharacterMotionScript> BuiltIn(string id) => CharacterMotions.Find(id) is { } entry
        ? RepositoryResult<CharacterMotionScript>.Ok(entry.Script) : RepositoryResult<CharacterMotionScript>.NotFound();

    public async Task<RepositoryResult<CharacterDetail>> DetailAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(assetId, cancellationToken);
        if (opened.Kind != RepositoryResultKind.Ok) return Pass<CharacterDetail>(opened);
        var (asset, loaded) = opened.Value!;
        var body = Body(loaded);
        var checks = body is null ? [] : CharacterChecks.Rig(body).ToArray();
        return RepositoryResult<CharacterDetail>.Ok(new CharacterDetail(
            asset.Id, asset.DisplayName, asset.ContentHash, $"/api/assets/{asset.Id}/content", asset.RevisionNumber ?? 1,
            asset.RevisionFamilyId is null || asset.IsCurrentRevision,
            loaded.Rig.HasSkeleton, loaded.Rig.AnimationReady, loaded.Rig.ProfileName, loaded.Rig.Fingerprint, loaded.Rig.Findings,
            body is not null, body is null ? loaded.Problem : null,
            body is null ? new Dictionary<string, string>() : body.Map.Roles.ToDictionary(pair => pair.Key, pair => body.Model.Nodes[pair.Value].Name),
            Round(body?.Height ?? 0), Round(body?.LegLength ?? 0), Round(body?.ArmLength ?? 0), body is null ? [0, 0, 1] : Numbers(body.Forward), checks,
            body is null ? [] : [.. CharacterMotions.All.Select(entry => new CharacterMotionSummary(
                entry.Id, entry.Name, entry.Kind, entry.Description, Round(entry.Script.Duration), entry.Script.Loop))],
            await ClipsAsync(asset, loaded, cancellationToken), body is null ? [] : Handles(body),
            body is null ? [] : [.. Lines(body).Select(line => new[] { line.Node, line.Parent })],
            await RiggingAsync(asset.Id, cancellationToken), loaded.Rig.HasSkeleton ? await RepairableAsync(asset, body, cancellationToken) : null));
    }

    // ---- putting a rig right ----

    private async Task<CharacterRepair> RepairableAsync(AssetRecord asset, CharacterBody? body, CancellationToken cancellationToken)
    {
        var (unrigged, archived) = await UnriggedAsync(asset, cancellationToken);
        return new CharacterRepair(unrigged?.Id, unrigged?.RevisionNumber ?? (unrigged is null ? null : 1),
            unrigged is not null ? null : archived is not null
                ? $"Version {archived.RevisionNumber ?? 1}, the one without a skeleton, is archived. Restore it in Assets to rig this character again."
                : "Framewright has no version of this character without a skeleton, so there is nothing to rig again.",
            body is not null && RigRepair.Fits(body) ? RigRepair.Of(body) : []);
    }

    /// <summary>The nearest version this one came from that has no skeleton, or the archived one that could be restored for it.</summary>
    private async Task<(AssetRecord? Unrigged, AssetRecord? Archived)> UnriggedAsync(AssetRecord rigged, CancellationToken cancellationToken)
    {
        var seen = new HashSet<Guid> { rigged.Id };
        AssetRecord? archived = null;
        for (var parent = rigged.ParentAssetId; parent is { } id && seen.Add(id);)
        {
            var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (asset is null) break;
            if (asset.Kind == nameof(AssetKind.Model) && await HeaderAsync(asset, cancellationToken) is { Joints: 0 })
            {
                if (!asset.IsArchived) return (asset, null);
                archived ??= asset;
            }
            parent = asset.ParentAssetId;
        }
        return (null, archived);
    }

    /// <summary>What to ask the compiler for. Nothing is started here.</summary>
    public async Task<RepositoryResult<RigRepairPlan>> PlanRepairAsync(Guid assetId, RepairCharacterRequest? request, CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(assetId, cancellationToken);
        if (opened.Kind != RepositoryResultKind.Ok) return Pass<RigRepairPlan>(opened);
        var (asset, loaded) = opened.Value!;
        if (!loaded.Rig.HasSkeleton) return RepositoryResult<RigRepairPlan>.Invalid("This version has no skeleton yet, so there is no rig to put right.");
        if (await RiggingAsync(assetId, cancellationToken) is not null) return RepositoryResult<RigRepairPlan>.Conflict("A new rig is already being made for this character.");
        var body = Body(loaded);
        var able = await RepairableAsync(asset, body, cancellationToken);
        if (able.UnriggedAssetId is not { } source) return RepositoryResult<RigRepairPlan>.Invalid(able.Problem!);
        RigRepairPlan Plan(IReadOnlyDictionary<string, double[]> from, IReadOnlyDictionary<string, double[]> moved, string said) =>
            new(source, asset.Id, asset.RevisionNumber ?? 1, asset.ContentHash, from, moved, $"Made after version {asset.RevisionNumber ?? 1}, with {said}.");
        var none = new Dictionary<string, double[]>();
        if (request?.Joints is not { Count: > 0 } asked) return RepositoryResult<RigRepairPlan>.Ok(Plan(none, none, "every joint found again from the mesh"));

        if (body is null || able.Joints.Length == 0)
            return RepositoryResult<RigRepairPlan>.Invalid("This skeleton is not one the compiler builds, so one joint of it cannot be moved. Every joint can still be found again.");
        var (moved, problem) = RigRepair.Read(body, asked);
        if (moved is null) return RepositoryResult<RigRepairPlan>.Invalid(problem!);
        if (moved.Count == 0) return RepositoryResult<RigRepairPlan>.Invalid("No joint was moved.");
        // Joints are places on one exact mesh. A version reshaped since the rig was made is another mesh.
        var plain = await OpenAsync(source, cancellationToken);
        if (plain.Kind != RepositoryResultKind.Ok) return Pass<RigRepairPlan>(plain);
        var (here, there) = (loaded.Shape, plain.Value!.Loaded.Shape);
        if (here.Triangles != there.Triangles || here.Min.Concat(here.Max).Zip(there.Min.Concat(there.Max)).Any(pair => Math.Abs(pair.First - pair.Second) > 0.005 * body.Height))
            return RepositoryResult<RigRepairPlan>.Invalid($"Version {able.UnriggedRevision}, the one without a skeleton, has a different shape from this one, so its joints cannot be carried over. Every joint can still be found again.");
        return RepositoryResult<RigRepairPlan>.Ok(Plan(RigRepair.Base(body), RigRepair.Named(moved), RigRepair.Said(body, moved)));
    }

    /// <summary>The character standing, with its skeleton drawn as it would be with these joints moved.</summary>
    public async Task<RepositoryResult<byte[]>> JointPictureAsync(Guid assetId, IReadOnlyDictionary<string, double[]>? joints, CancellationToken cancellationToken)
    {
        var ready = await BodyAsync(assetId, cancellationToken);
        if (ready.Kind != RepositoryResultKind.Ok) return Pass<byte[]>(ready);
        var body = ready.Value!.Body;
        var (moved, problem) = RigRepair.Read(body, joints ?? new Dictionary<string, double[]>());
        if (moved is null) return RepositoryResult<byte[]>.Invalid(problem!);
        body.Reset();
        var places = RigRepair.Places(body, moved);
        Vector3 At(int node) => places.TryGetValue(node, out var place) ? place : body.Rest(node);
        var surface = body.Skin();
        return RepositoryResult<byte[]>.Ok(CharacterPicture.Sheet(body,
            [new CharacterPicture.Shot("now", surface, [.. Lines(body).Select(line => (body.Rest(line.Node), body.Rest(line.Parent)))]),
             new CharacterPicture.Shot("moved", surface, [.. Lines(body).Select(line => (At(line.Node), At(line.Parent)))])],
            ["front", "left"], 520, showBones: true, showStretch: false));
    }

    // ---- notes ----

    private static readonly JsonSerializerOptions NoteJson = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private const int LongestContext = 200_000;

    /// <summary>What has been said about every version of this character that can still be opened, the newest first.</summary>
    public async Task<RepositoryResult<IReadOnlyList<CharacterNote>>> NotesAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == assetId, cancellationToken);
        if (asset is null) return RepositoryResult<IReadOnlyList<CharacterNote>>.NotFound();
        var versions = asset.RevisionFamilyId is { } family
            ? await db.Assets.AsNoTracking().Where(x => x.RevisionFamilyId == family && (!x.IsArchived || x.Id == assetId)).Select(x => new { x.Id, x.RevisionNumber }).ToListAsync(cancellationToken)
            : [new { asset.Id, asset.RevisionNumber }];
        var numbers = versions.ToDictionary(version => version.Id, version => version.RevisionNumber ?? 1);
        var ids = numbers.Keys.ToArray();
        var notes = await db.AssetReviewNotes.AsNoTracking().Where(note => ids.Contains(note.AssetId)).ToListAsync(cancellationToken);
        return RepositoryResult<IReadOnlyList<CharacterNote>>.Ok([.. notes.OrderByDescending(note => note.CreatedAt).Select(note =>
            new CharacterNote(note.Id, note.AssetId, numbers[note.AssetId], note.Body, note.State, note.CreatedAt, note.ViewYaw, note.ViewPitch, Context(note.Context)))]);
    }

    private static CharacterNoteContext Context(string? stored)
    {
        try { return stored is null ? new() : JsonSerializer.Deserialize<CharacterNoteContext>(stored, NoteJson) ?? new(); }
        catch (JsonException) { return new(); }
    }

    /// <summary>A note's context after its project was copied: a clip it names in the library has a new id there, or is not there at all.</summary>
    internal static string? Moved(string? stored, IReadOnlyDictionary<Guid, Guid> assets)
    {
        if (stored is null || Context(stored) is not { Source.ClipAssetId: { } clip } context) return stored;
        return JsonSerializer.Serialize(context with { Source = assets.TryGetValue(clip, out var now) ? context.Source with { ClipAssetId = now } : null }, NoteJson);
    }

    public async Task<RepositoryResult<CharacterNote>> AddNoteAsync(Guid assetId, CharacterNoteRequest? request, bool byAssistant, CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(assetId, cancellationToken);
        if (opened.Kind != RepositoryResultKind.Ok) return Pass<CharacterNote>(opened);
        if (request is null) return RepositoryResult<CharacterNote>.Invalid("Say what looks wrong.");
        if (request.Part is { } part && !RigRepair.Joints.Any(joint => joint.Role == part)) return RepositoryResult<CharacterNote>.Invalid($"There is no \"{part}\" to point at. Choose from {string.Join(", ", RigRepair.Joints.Select(joint => joint.Role))}.");
        if (request.Time is { } time && (!double.IsFinite(time) || time is < 0 or > 3600)) return RepositoryResult<CharacterNote>.Invalid("A moment is a number of seconds from the start.");
        if (request.Source is { } source)
        {
            if (new object?[] { source.Motion, source.Clip, source.Pose, source.Script }.Count(given => given is not null) != 1) return RepositoryResult<CharacterNote>.Invalid("A note is about one motion, clip, pose or script.");
            if ((source.Script is { } script ? CharacterMotions.Problem(script) : source.Pose is { } pose ? CharacterMotions.Problem(pose) : null) is { } wrong) return RepositoryResult<CharacterNote>.Invalid(wrong);
        }
        if (request.Joints is { Count: > 0 } joints)
        {
            if (Body(opened.Value!.Loaded) is not { } body) return RepositoryResult<CharacterNote>.Invalid("This character has no body whose joints could be placed.");
            var (moved, problem) = RigRepair.Read(body, joints);
            if (moved is null) return RepositoryResult<CharacterNote>.Invalid(problem!);
            if (moved.Count == 0) return RepositoryResult<CharacterNote>.Invalid("Those joints are already where they are.");
        }
        var context = JsonSerializer.Serialize(new CharacterNoteContext(request.Part, request.Source, request.Time, byAssistant, request.Joints is { Count: > 0 } ? request.Joints : null), NoteJson);
        if (context.Length > LongestContext) return RepositoryResult<CharacterNote>.Invalid("That motion is too long to keep with a note. Save the motion first, then write about it.");
        var saved = await repository.AddAssetReviewNoteAsync(assetId, new CreateAssetReviewNoteRequest(null, null, request.Body, null, request.ViewYaw, request.ViewPitch), cancellationToken, context);
        return saved is { Kind: RepositoryResultKind.Ok, Value: { } note }
            ? RepositoryResult<CharacterNote>.Ok(new CharacterNote(note.Id, assetId, opened.Value!.Asset.RevisionNumber ?? 1, note.Body, note.State, note.CreatedAt, note.ViewYaw, note.ViewPitch, Context(context)))
            : Same<CharacterNote>(saved.Kind, saved.Error);
    }

    public async Task<RepositoryResult<CharacterPoseResult>> PoseAsync(Guid assetId, CharacterPoseRequest request, CancellationToken cancellationToken)
    {
        var ready = await BodyAsync(assetId, cancellationToken);
        if (ready.Kind != RepositoryResultKind.Ok) return Pass<CharacterPoseResult>(ready);
        var body = ready.Value!.Body;
        var pose = request?.Pose ?? new CharacterPose();
        if (request?.Script is { } script)
        {
            if (request.Pose is not null) return RepositoryResult<CharacterPoseResult>.Invalid("Start from a pose or from a moment of a script, not both.");
            if (CharacterMotions.Problem(script) is { } broken) return RepositoryResult<CharacterPoseResult>.Invalid(broken);
            if (request.Time is not { } time || !double.IsFinite(time)) return RepositoryResult<CharacterPoseResult>.Invalid("Say which moment of the script, in seconds.");
            pose = BakedMotion.Words(body, script, time);
        }
        if (CharacterMotions.Problem(pose) is { } wrong) return RepositoryResult<CharacterPoseResult>.Invalid(wrong);
        var notes = new List<string>();
        if (request?.Drag is { } drag)
        {
            if (!CharacterBody.Handles.Contains(drag.Part)) return RepositoryResult<CharacterPoseResult>.Invalid($"Drag one of {string.Join(", ", CharacterBody.Handles)}.");
            if (drag.To is not { Length: 3 } to || to.Any(part => !double.IsFinite(part) || Math.Abs(part) > 1000))
                return RepositoryResult<CharacterPoseResult>.Invalid("A drag goes to three numbers, in metres.");
            var place = new Vector3((float)to[0], (float)to[1], (float)to[2]);
            pose = body.Dragged(pose, drag.Part, place);
            body.Take(body.Resolve(pose));
            var arrived = body.At(drag.Part);
            // Pulled past its reach, a limb goes as far as it can and the pose says that, not the wish.
            if (drag.Part != "hips" && Vector3.Distance(arrived, place) > 0.002f * body.Height)
            {
                pose = body.Dragged(pose, drag.Part, arrived);
                notes.Add($"The {(drag.Part.StartsWith("left", StringComparison.Ordinal) ? "left" : "right")} {(drag.Part.EndsWith("Hand", StringComparison.Ordinal) ? "hand" : "foot")} stopped {Vector3.Distance(arrived, place) * 100:0.#} cm short of there: that is as far as it reaches.");
            }
        }
        body.Take(body.Resolve(pose, notes), notes);
        return RepositoryResult<CharacterPoseResult>.Ok(new CharacterPoseResult(pose, Tracks(body.Model, [body.Capture()]),
            [.. body.Map.Roles.Select(pair => new CharacterJoint(pair.Key, body.Model.Nodes[pair.Value].Name, Numbers(body.At(pair.Value))))],
            Handles(body), [.. notes.Distinct()]));
    }

    public async Task<RepositoryResult<CharacterMotionFrames>> FramesAsync(Guid assetId, CharacterMotionSource source, CancellationToken cancellationToken)
    {
        var baked = await BakeAsync(assetId, source, cancellationToken);
        if (baked.Kind != RepositoryResultKind.Ok) return Pass<CharacterMotionFrames>(baked);
        var (body, motion) = baked.Value!;
        return RepositoryResult<CharacterMotionFrames>.Ok(new CharacterMotionFrames(
            motion.Name, motion.FramesPerSecond, motion.Frames.Length, motion.Duration, motion.Loop, Tracks(body.Model, motion.Frames), [.. motion.Notes.Select(note => note.Text)],
            motion.Journey(body)?.Select(place => new[] { Round(place.X), Round(place.Z) }).ToArray()));
    }

    public async Task<RepositoryResult<CharacterMotionReport>> MeasureAsync(Guid assetId, CharacterMotionSource source, CancellationToken cancellationToken)
    {
        var baked = await BakeAsync(assetId, source, cancellationToken);
        if (baked.Kind != RepositoryResultKind.Ok) return Pass<CharacterMotionReport>(baked);
        var (body, motion) = baked.Value!;
        var findings = CharacterChecks.Motion(body, motion);
        return RepositoryResult<CharacterMotionReport>.Ok(new CharacterMotionReport(motion.Name, Round(motion.Duration), motion.Frames.Length,
            findings.All(finding => finding.Level == "info"), [.. findings], CharacterChecks.Measured));
    }

    /// <summary>The rig itself, standing and then bent through every test pose.</summary>
    public async Task<RepositoryResult<CharacterMotionReport>> CheckRigAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var ready = await BodyAsync(assetId, cancellationToken);
        if (ready.Kind != RepositoryResultKind.Ok) return Pass<CharacterMotionReport>(ready);
        var body = ready.Value!.Body;
        CharacterFinding[] findings = [.. CharacterChecks.Rig(body), .. CharacterChecks.Bending(body)];
        return RepositoryResult<CharacterMotionReport>.Ok(new CharacterMotionReport("Rig check", 0, CharacterMotions.All.Count(entry => entry.Kind == CharacterMotions.PoseKind),
            findings.All(finding => finding.Level == "info"), [.. findings.OrderBy(finding => finding.Level switch { "problem" => 0, "watch" => 1, _ => 2 })],
            "Which way it faces, its size, left against right, surface held by no bone, and surface stretched to more than twice its length in each test pose. Whether a bend looks right is for a person to say."));
    }

    public async Task<RepositoryResult<byte[]>> PictureAsync(Guid assetId, CharacterPictureRequest request, CancellationToken cancellationToken)
    {
        if (request?.Source is null) return RepositoryResult<byte[]>.Invalid("Say what to picture: a motion, a clip, a pose or a script.");
        string[] views = request.Views is { Length: > 0 } asked ? [.. asked.Distinct()] : ["front", "left"];
        if (views.FirstOrDefault(view => !CharacterPicture.Views.Contains(view)) is { } unknown)
            return RepositoryResult<byte[]>.Invalid($"There is no \"{unknown}\" view. Choose {string.Join(", ", CharacterPicture.Views)}.");
        if (request.CellHeight is < 120 or > 900) return RepositoryResult<byte[]>.Invalid("A picture is 120 to 900 pixels tall.");
        if (request.Times is { } times && times.Any(time => !double.IsFinite(time))) return RepositoryResult<byte[]>.Invalid("Times are in seconds.");
        if ((request.Times?.Length ?? 0) * views.Length > CharacterPicture.MaxCells) return RepositoryResult<byte[]>.Invalid($"One sheet holds at most {CharacterPicture.MaxCells} pictures.");
        var baked = await BakeAsync(assetId, request.Source, cancellationToken);
        if (baked.Kind != RepositoryResultKind.Ok) return Pass<byte[]>(baked);
        var (body, motion) = baked.Value!;
        // With no times asked for, a motion is seen at six moments, or fewer when there are many views.
        var count = Math.Min(6, CharacterPicture.MaxCells / views.Length);
        var moments = request.Times is { Length: > 0 } chosen ? chosen
            : motion.Frames.Length == 1 ? [0d]
            : [.. Enumerable.Range(0, count).Select(index => motion.Duration * index / (motion.Loop ? count : count - 1d))];
        if ((long)moments.Length * views.Length * request.CellHeight * request.CellHeight > CharacterPicture.MaxArea)
            return RepositoryResult<byte[]>.Invalid($"{moments.Length * views.Length} pictures {request.CellHeight} pixels tall are more than one sheet holds. Ask for fewer, or smaller ones.");
        // A character that walks away is followed, or the sheet would be mostly the ground it crossed.
        var journey = motion.Journey(body);
        var shots = moments.Select(time =>
        {
            var frame = motion.FrameAt(time);
            body.Show(motion.Frames[frame]);
            var gone = journey?[frame] ?? Vector3.Zero;
            return new CharacterPicture.Shot(motion.Frames.Length == 1 ? "" : FormattableString.Invariant($"{frame / motion.FramesPerSecond:0.00}s"),
                [.. body.Skin().Select(part => part.Select(point => point - gone).ToArray())], [.. Bones(body).Select(bone => (bone.From - gone, bone.To - gone))]);
        }).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        return RepositoryResult<byte[]>.Ok(CharacterPicture.Sheet(body, shots, views, request.CellHeight, request.Bones, request.Stretch));
    }

    public async Task<RepositoryResult<AssetSummary>> SaveAsync(Guid assetId, SaveCharacterMotionRequest request, string madeBy, CancellationToken cancellationToken)
    {
        var name = request?.Name?.Trim() ?? "";
        if (name.Length is 0 or > 80) return RepositoryResult<AssetSummary>.Invalid("Name this motion in 1 to 80 characters.");
        if (request!.Script is null) return RepositoryResult<AssetSummary>.Invalid("There is no motion to save.");
        if (CharacterMotions.Problem(request.Script) is { } wrong) return RepositoryResult<AssetSummary>.Invalid(wrong);
        if (request.Script.Duration < LeastClip) return RepositoryResult<AssetSummary>.Invalid("A single pose is not a motion yet. Give it a length and a second key pose.");
        var ready = await BodyAsync(assetId, cancellationToken);
        if (ready.Kind != RepositoryResultKind.Ok) return Pass<AssetSummary>(ready);
        var (asset, loaded, body) = ready.Value!;
        if (loaded.Rig.Fingerprint is null) return RepositoryResult<AssetSummary>.Invalid("This skeleton cannot be identified exactly, so a clip made for it could not be matched to it again.");

        var script = request.Script with { Name = name };
        var (source, motion) = (await File.ReadAllBytesAsync(assets.ResolveContentPath(asset), cancellationToken), BakedMotion.Of(body, script));
        var clip = MotionClipWriter.Write(source, body, motion, script);
        // The promise a clip makes is that it fits this skeleton, so it is checked before it is kept.
        var inspected = GlbModelInspector.Inspect(clip, skeletonProfiles: profiles.Load());
        if (!inspected.Ok) return RepositoryResult<AssetSummary>.Invalid($"The motion could not be written as a clip: {inspected.Error}");
        if (inspected.Profile!.Rig.Fingerprint != loaded.Rig.Fingerprint) return RepositoryResult<AssetSummary>.Invalid("The motion could not be written onto this exact skeleton, so nothing was saved.");
        if (inspected.Profile.Clips is not [{ Supported: true }]) return RepositoryResult<AssetSummary>.Invalid("Nothing moves in this motion, so there is no clip to save.");

        // Asked last, so the answer is about the library as it is now and not as it was when the page was opened.
        if (request.Replaces is { } replaces)
        {
            var before = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == replaces, cancellationToken);
            if (before is null) return RepositoryResult<AssetSummary>.NotFound();
            if (before.Kind != nameof(AssetKind.Model) || await HeaderAsync(before, cancellationToken) is not { Script: not null })
                return RepositoryResult<AssetSummary>.Invalid("Only a motion made here can be saved over with a new version.");
            if (await ClipFileAsync(before, cancellationToken) is not { } made || made.Fingerprint != loaded.Rig.Fingerprint)
                return RepositoryResult<AssetSummary>.Invalid("That motion was made for a different skeleton, so this cannot be a new version of it.");
            if (before.IsArchived) return RepositoryResult<AssetSummary>.Conflict("That motion was archived meanwhile. Save this as another motion, or restore it first.");
            if (before.RevisionFamilyId is not null && !before.IsCurrentRevision)
                return RepositoryResult<AssetSummary>.Conflict("A newer version of that motion was saved meanwhile. Save this as another motion, or open the newer one.");
        }

        // The library keeps one asset for one set of bytes. Saving a motion that is already there and in use changes nothing;
        // going back to an older version of it, or to one that was archived, is a new thing to keep and gets bytes of its own.
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(clip)).ToLowerInvariant();
        if (await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.ContentHash == hash, cancellationToken) is { } same
            && same.Id != request.Replaces
            && (request.Replaces is not null || same.IsArchived || same.RevisionFamilyId is not null && !same.IsCurrentRevision))
            clip = MotionClipWriter.Write(source, body, motion, script, Guid.NewGuid());

        using var stream = new MemoryStream(clip);
        var saved = await assets.ImportGeneratedModelAsync(stream, "motion.glb", clip.Length, cancellationToken, madeBy);
        if (saved.Kind != RepositoryResultKind.Ok || saved.Value!.Id == request.Replaces) return saved;
        if (request.Replaces is { } parent)
        {
            saved = await assets.AddRevisionAsync(parent, new AddAssetRevisionRequest(saved.Value!.Id, $"Changed in {MadeHere}", madeBy), cancellationToken);
            if (saved.Kind != RepositoryResultKind.Ok) return saved;
        }
        // Named afterwards rather than by a file name, which would lose everything before a slash.
        var kept = saved.Value!;
        return kept.DisplayName == name ? saved : await assets.UpdateAsync(kept.Id, new UpdateAssetRequest(name, kept.CollectionId, kept.Tags ?? [], kept.Notes), cancellationToken);
    }

    // ---- reading ----

    private Task<List<AssetRecord>> ModelsAsync(CancellationToken cancellationToken) => db.Assets.AsNoTracking()
        .Where(asset => asset.Kind == nameof(AssetKind.Model) && !asset.IsArchived).ToListAsync(cancellationToken);

    internal sealed record Opened(AssetRecord Asset, CharacterCache.Loaded Loaded);
    internal sealed record Ready(AssetRecord Asset, CharacterCache.Loaded Loaded, CharacterBody Body);
    internal sealed record Baked(CharacterBody Body, BakedMotion Motion);

    private static CharacterBody? Body(CharacterCache.Loaded loaded) => loaded is { Model: { } model, Map: { } map } ? new CharacterBody(model, map) : null;

    private async Task<RepositoryResult<Opened>> OpenAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == assetId, cancellationToken);
        if (asset is null) return RepositoryResult<Opened>.NotFound();
        if (asset.Kind != nameof(AssetKind.Model)) return RepositoryResult<Opened>.Invalid("Only a model can be a character.");
        if (cache.Find(asset.ContentHash) is { } known) return RepositoryResult<Opened>.Ok(new(asset, known));
        if (!assets.StoredFileExists(asset.StoragePath)) return RepositoryResult<Opened>.Unavailable("The stored model file is missing from the asset root.");
        var bytes = await File.ReadAllBytesAsync(assets.ResolveContentPath(asset), cancellationToken);
        var inspection = GlbModelInspector.Inspect(bytes, skeletonProfiles: profiles.Load());
        if (!inspection.Ok) return RepositoryResult<Opened>.Invalid(inspection.Error!);
        var (model, error) = SkinnedModel.Read(bytes);
        var (map, problem) = model is null ? (null, error) : HumanoidMap.Find(model);
        var loaded = new CharacterCache.Loaded(model, map, problem, inspection.Profile!.Rig, inspection.Profile.Clips,
            new(inspection.Profile.TriangleCount, inspection.Profile.BoundsMin, inspection.Profile.BoundsMax));
        cache.Keep(asset.ContentHash, loaded);
        return RepositoryResult<Opened>.Ok(new(asset, loaded));
    }

    private async Task<RepositoryResult<Ready>> BodyAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(assetId, cancellationToken);
        if (opened.Kind != RepositoryResultKind.Ok) return Pass<Ready>(opened);
        return Body(opened.Value!.Loaded) is { } body
            ? RepositoryResult<Ready>.Ok(new(opened.Value.Asset, opened.Value.Loaded, body))
            : RepositoryResult<Ready>.Invalid(opened.Value.Loaded.Problem ?? "This skeleton is not a person's, so it cannot be posed as one.");
    }

    private async Task<RepositoryResult<Baked>> BakeAsync(Guid assetId, CharacterMotionSource? source, CancellationToken cancellationToken)
    {
        if (source is null || new object?[] { source.Motion, source.Clip, source.Pose, source.Script }.Count(given => given is not null) != 1)
            return RepositoryResult<Baked>.Invalid("Give exactly one of motion, clip, pose or script.");
        var ready = await BodyAsync(assetId, cancellationToken);
        if (ready.Kind != RepositoryResultKind.Ok) return Pass<Baked>(ready);
        var (_, loaded, body) = ready.Value!;
        if (source.Clip is { } clipName)
        {
            var (clips, holder) = (loaded.Clips, ready.Value!.Asset);
            if (source.ClipAssetId is { } file && file != assetId)
            {
                var from = await OpenAsync(file, cancellationToken);
                if (from.Kind != RepositoryResultKind.Ok) return Pass<Baked>(from);
                if (loaded.Rig.Fingerprint is null || from.Value!.Loaded.Rig.Fingerprint != loaded.Rig.Fingerprint)
                    return RepositoryResult<Baked>.Invalid("That clip was made for a different skeleton. Having it moved onto this one is the compiler's work.");
                (clips, holder) = (from.Value.Loaded.Clips, from.Value.Asset);
            }
            if (clips.FirstOrDefault(clip => clip.Name == clipName) is not { } chosen) return RepositoryResult<Baked>.Invalid($"There is no clip called \"{clipName}\" there.");
            if (!chosen.Supported) return RepositoryResult<Baked>.Invalid($"\"{clipName}\" cannot be played exactly: {string.Join(" ", chosen.Findings)}");
            // A clip file cannot say that it loops, but one made here was written as a script that does.
            var loops = await HeaderAsync(holder, cancellationToken) is { Script.Loop: true };
            return RepositoryResult<Baked>.Ok(new(body, BakedMotion.Of(body.Model, chosen) with { Loop = loops }));
        }
        var script = source.Script ?? (source.Pose is { } pose ? new CharacterMotionScript("Pose", 0, false, [new(0, pose)]) : CharacterMotions.Find(source.Motion)?.Script);
        if (script is null) return RepositoryResult<Baked>.Invalid($"There is no \"{source.Motion}\". Choose {string.Join(", ", CharacterMotions.All.Select(entry => entry.Id))}.");
        if (CharacterMotions.Problem(script) is { } wrong) return RepositoryResult<Baked>.Invalid(wrong);
        return RepositoryResult<Baked>.Ok(new(body, BakedMotion.Of(body, script)));
    }

    /// <summary>Every clip in the library made for this exact skeleton, the character's own first.</summary>
    private async Task<CharacterClipSummary[]> ClipsAsync(AssetRecord character, CharacterCache.Loaded loaded, CancellationToken cancellationToken)
    {
        var found = loaded.Clips.Select(clip => new CharacterClipSummary(character.Id, clip.Name, Round(clip.Duration), true, clip.Supported, clip.Findings)).ToList();
        if (loaded.Rig.Fingerprint is not { } wanted || await HeaderAsync(character, cancellationToken) is not { } own) return [.. found];
        foreach (var asset in (await ModelsAsync(cancellationToken)).OrderByDescending(asset => asset.CreatedAt))
        {
            if (asset.Id == character.Id || asset.RevisionFamilyId is not null && !asset.IsCurrentRevision) continue;
            // The same bones by name is cheap to ask, and only then is a whole file read.
            if (await HeaderAsync(asset, cancellationToken) is not { Clips.Length: > 0 } header || header.JointNames != own.JointNames) continue;
            if (await ClipFileAsync(asset, cancellationToken) is { } file && file.Fingerprint == wanted)
                found.AddRange(file.Clips.Select(clip => new CharacterClipSummary(
                    asset.Id, clip.Name, clip.Duration, false, clip.Supported, clip.Findings, header.Script, header.Script is null ? null : asset.Source)));
        }
        return [.. found];
    }

    /// <summary>The clips in a file and the skeleton they are for. Read once and remembered small, so listing motions never pushes the open character out of memory.</summary>
    private async Task<CharacterCache.ClipFile?> ClipFileAsync(AssetRecord asset, CancellationToken cancellationToken)
    {
        if (cache.ClipFiles.TryGetValue(asset.ContentHash, out var known)) return known;
        if (!assets.StoredFileExists(asset.StoragePath)) return null;
        var inspection = GlbModelInspector.Inspect(await File.ReadAllBytesAsync(assets.ResolveContentPath(asset), cancellationToken), skeletonProfiles: profiles.Load());
        // One that cannot be read fits no skeleton, and is not read again to find that out.
        if (!inspection.Ok) return cache.ClipFiles[asset.ContentHash] = new("", []);
        return cache.ClipFiles[asset.ContentHash] = new(inspection.Profile!.Rig.Fingerprint ?? "",
            [.. inspection.Profile.Clips.Select(clip => (clip.Name, Round(clip.Duration), clip.Supported, clip.Findings))]);
    }

    /// <summary>A rig already being made from this model, so coming back to the page finds it rather than starting another.</summary>
    private async Task<Guid?> RiggingAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var waiting = await db.Jobs.AsNoTracking()
            .Where(job => job.Kind == "Rig" && (job.State == nameof(JobState.Queued) || job.State == nameof(JobState.Running)) && job.RequestJson != null)
            .Select(job => new { job.Id, job.RequestJson, job.CreatedAt }).ToListAsync(cancellationToken);
        return waiting.OrderByDescending(job => job.CreatedAt)
            .FirstOrDefault(job => job.RequestJson!.Contains(assetId.ToString(), StringComparison.OrdinalIgnoreCase))?.Id;
    }

    /// <summary>What a file says about itself, from its JSON chunk alone.</summary>
    private async Task<CharacterCache.Header?> HeaderAsync(AssetRecord asset, CancellationToken cancellationToken)
    {
        if (cache.Headers.TryGetValue(asset.ContentHash, out var known)) return known;
        if (!assets.StoredFileExists(asset.StoragePath)) return null;
        CharacterCache.Header? header = null;
        try
        {
            await using var file = File.OpenRead(assets.ResolveContentPath(asset));
            var start = new byte[20];
            await file.ReadExactlyAsync(start, cancellationToken);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(12));
            if (length <= file.Length - 20)
            {
                var json = new byte[length];
                await file.ReadExactlyAsync(json, cancellationToken);
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                var nodes = SkinnedModel.Items(root, "nodes");
                var skins = SkinnedModel.Items(root, "skins");
                string[] joints = skins.Length == 0 ? [] : [.. SkinnedModel.Items(skins[0], "joints").Select(joint =>
                    joint.TryGetInt32(out var index) && index >= 0 && index < nodes.Length && nodes[index].TryGetProperty("name", out var name) ? name.ToString() : "").Order(StringComparer.Ordinal)];
                header = new(joints.Length, string.Join('\n', joints),
                    [.. SkinnedModel.Items(root, "animations").Select(clip => clip.TryGetProperty("name", out var name) ? name.ToString() : "")], MotionClipWriter.ScriptIn(root));
            }
        }
        catch (Exception reason) when (reason is JsonException or EndOfStreamException or InvalidOperationException) { header = null; }
        return cache.Headers[asset.ContentHash] = header;
    }

    // ---- answering ----

    private static CharacterHandle[] Handles(CharacterBody body) =>
        [.. CharacterBody.Handles.Select(part => new CharacterHandle(part, body.Map[part], Numbers(body.At(part))))];

    private static (Vector3 From, Vector3 To)[] Bones(CharacterBody body) => [.. Lines(body).Select(line => (body.At(line.Node), body.At(line.Parent)))];

    private static List<(int Node, int Parent)> Lines(CharacterBody body)
    {
        var shown = body.Map.Roles.Values.Concat(body.Map.Spine).Concat(body.Map.Neck).ToHashSet();
        var lines = new List<(int, int)>();
        foreach (var node in shown)
        {
            if (node == body.Map["hips"]) continue;
            var parent = body.Model.Nodes[node].Parent;
            while (parent >= 0 && !shown.Contains(parent)) parent = body.Model.Nodes[parent].Parent;
            if (parent >= 0) lines.Add((node, parent));
        }
        return lines;
    }

    /// <summary>Only what moves away from the file's own rest, so a player starts from the file and adds this.</summary>
    private static CharacterNodeTrack[] Tracks(SkinnedModel model, BodyFrame[] frames)
    {
        var tracks = new List<CharacterNodeTrack>();
        foreach (var node in model.Nodes)
        {
            var at = node.Index;
            var turns = frames.Any(frame => Math.Abs(Quaternion.Dot(frame.Rotations[at], node.Rotation)) < 0.9999999f);
            var moves = frames.Any(frame => Vector3.Distance(frame.Translations[at], node.Translation) > 1e-6f);
            var grows = frames.Any(frame => Vector3.Distance(frame.Scales[at], node.Scale) > 1e-6f);
            if (!turns && !moves && !grows) continue;
            tracks.Add(new CharacterNodeTrack(at, node.Name,
                [.. MotionClipWriter.Continuous(frames.Select(frame => frame.Rotations[at])).SelectMany(turn => new[] { Round(turn.X), Round(turn.Y), Round(turn.Z), Round(turn.W) })],
                moves ? [.. frames.SelectMany(frame => Numbers(frame.Translations[at]))] : null,
                grows ? [.. frames.SelectMany(frame => Numbers(frame.Scales[at]))] : null));
        }
        return [.. tracks];
    }

    private static double[] Numbers(Vector3 value) => [Round(value.X), Round(value.Y), Round(value.Z)];
    private static double Round(double value) => Math.Round(value, 5);

    private static RepositoryResult<T> Pass<T>(object failed) => failed switch
    {
        RepositoryResult<Opened> one => Same<T>(one.Kind, one.Error),
        RepositoryResult<Ready> two => Same<T>(two.Kind, two.Error),
        RepositoryResult<Baked> three => Same<T>(three.Kind, three.Error),
        _ => throw new InvalidOperationException("Only this service's own answers are passed on."),
    };

    private static RepositoryResult<T> Same<T>(RepositoryResultKind kind, string? error) => kind switch
    {
        RepositoryResultKind.NotFound => RepositoryResult<T>.NotFound(),
        RepositoryResultKind.Unavailable => RepositoryResult<T>.Unavailable(error ?? "That is not available."),
        RepositoryResultKind.Conflict => RepositoryResult<T>.Conflict(error ?? "That changed meanwhile."),
        _ => RepositoryResult<T>.Invalid(error ?? "That cannot be done."),
    };
}
