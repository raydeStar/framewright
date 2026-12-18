using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;
using Vector = StoryboardStudio.Api.Services.SceneFraming.Vector;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Builds the compiler requests from a scene, a performance and a checked plan:
/// the recipe and the interaction, and for a plan compiled whole the sequence
/// between them. Everything the compiler is told is derived here, on the server,
/// from ids and validated numbers: the anchor, the surface it faces, the
/// effector, the spans, and every event in the clip's own seconds.
/// <para>
/// Coordinates convert once, at this boundary. The scene and the GLB keep
/// glTF's metres with +Y up and the actor facing +Z; the compiler's actor space
/// is UE-local centimetres with Z up and the actor facing +Y, +X on the actor's
/// left in both. So a point (x, y, z) in the actor's model space is
/// (100x, 100z, 100y) to the compiler. P03 proved the pair against HALL-010:
/// the anchor (0.142, 1.2759, 0.543) m is (14.2, 54.3, 127.59) cm, and the
/// candidate's left hand arrives 6.08 cm from it, the palm offset.
/// </para>
/// </summary>
internal static class MotionCandidateRequests
{
    public const string RecipeRequestSchema = "reference-asset-compiler.animation-recipe-request.v1";
    public const string RecipeReceiptSchema = "reference-asset-compiler.animation-recipe-receipt.v1";
    public const string InteractionRequestSchema = "reference-asset-compiler.interaction-request.v1";
    public const string InteractionReceiptSchema = "reference-asset-compiler.interaction-receipt.v1";
    public const string SequenceRequestSchema = "reference-asset-compiler.animation-sequence-request.v1";
    public const string SequenceReceiptSchema = "reference-asset-compiler.animation-sequence-receipt.v1";
    public const string RecipeStage = "animation-recipe";
    public const string SequenceStage = "animation-sequence";
    public const string InteractionStage = "interaction-candidate";
    /// <summary>The name of the clip the compiler assembles from a whole plan.</summary>
    public const string AssembledClip = "Directed performance";
    public const string InPlace = "in_place";
    public const string RootDriven = "root_driven";
    public const double BlendSeconds = 0.1;
    public const double PenetrationToleranceMm = 5;
    public const string Coordinates = "Compiler actor space: UE-local centimetres, Z up, the actor facing +Y; converted once from the scene's glTF metres, Y up.";

    internal sealed record Event(string Name, int Frame, double SourceSeconds);

    internal sealed record Built(
        JsonObject Recipe, JsonObject Interaction, MotionCandidateInputsSummary Inputs,
        Event[] Sent, MotionCandidateEventSummary[] Events, string InputsHash, string[] Parts,
        JsonObject? Sequence = null, string[]? RecipeClips = null, int RecipeRate = 0);

    public static Built Build(
        Guid attemptId, MotionLibraryOptions library, MotionLibraryOptions resolved,
        SceneInstanceRecord actor, SceneInstanceRecord prop, ScenePerformancePayloadV1 payload,
        MotionCandidatePlanner.Checked plan, double[] adjustCm, double driftToleranceMm)
    {
        var contact = plan.Contact!;
        var span = plan.CompiledSpan!;
        var coverage = plan.CompiledCoverage!;
        var fps = payload.FramesPerSecond;
        // Assembled, the clip is the whole plan from frame 0 at the performance's rate;
        // otherwise it is the compiled span's source clip, placed at plan.ClipStartFrame.
        var assembled = plan.Assembled;
        var (first, last) = assembled ? (plan.Spans!.Min(x => x.Span.StartFrame), plan.Spans!.Max(x => x.Span.EndFrame)) : (span.StartFrame, span.EndFrame);
        var clip = assembled ? AssembledClip : coverage.Clip;
        var clipStart = assembled ? 0 : plan.ClipStartFrame;
        var sampleRate = assembled ? fps : resolved.SampleRate;
        var effector = MotionCandidateCatalog.Rig(library.Rig)![contact.Effector];
        var anchor = AnchorCm(actor, prop, contact.LocalTarget);
        var normal = SurfaceNormal(actor, prop, contact.LocalTarget);
        var position = new[] { Round(anchor[0] + adjustCm[0]), Round(anchor[1] + adjustCm[1]), Round(anchor[2] + adjustCm[2]) };

        // Every beat inside what is compiled, in the clip's own seconds.
        var inside = payload.Events.Where(x => x.Frame >= first && x.Frame <= last)
            .OrderBy(x => x.Frame).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
        var sent = inside.Select(x => new Event(x.Id, x.Frame, Source(x.Frame, clipStart, fps))).ToList();
        string Opening(int frame, string suffix)
        {
            var at = sent.FirstOrDefault(x => x.Frame == frame);
            if (at is not null) return at.Name;
            var made = new Event($"{contact.Id}-{suffix}", frame, Source(frame, clipStart, fps));
            sent.Add(made);
            return made.Name;
        }
        var opens = Opening(contact.StartFrame, "open");
        var closes = Opening(contact.EndFrame, "close");
        sent = [.. sent.OrderBy(x => x.Frame).ThenBy(x => x.Name, StringComparer.Ordinal)];

        // Assembled, the recipe binds every clip the plan plays, sampled at the
        // performance's rate (the sequence does not retime); the events go to the sequence.
        string[] recipeClips = assembled ? [.. plan.Spans!.Select(x => x.Coverage.Clip).Distinct(StringComparer.Ordinal)] : [coverage.Clip];
        var recipe = new JsonObject
        {
            ["schema"] = RecipeRequestSchema,
            ["request_id"] = RecipeRequestId(attemptId),
            ["asset"] = string.IsNullOrWhiteSpace(resolved.Asset) ? resolved.Name : resolved.Asset,
            ["library"] = new JsonObject { ["path"] = resolved.Path, ["sha256"] = resolved.Sha256.Trim().ToLowerInvariant() },
            ["license"] = new JsonObject
            {
                ["id"] = resolved.LicenseId.Trim(),
                ["evidence"] = new JsonObject
                {
                    ["path"] = resolved.LicenseEvidencePath,
                    ["sha256"] = resolved.LicenseEvidenceSha256.Trim().ToLowerInvariant(),
                },
            },
            ["clips"] = new JsonArray([.. recipeClips.Select(x => (JsonNode)x)]),
            ["rate"] = new JsonObject { ["numerator"] = sampleRate, ["denominator"] = 1 },
        };
        if (!assembled)
            recipe["events"] = new JsonObject
            {
                [coverage.Clip] = new JsonArray([.. sent.Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["source_s"] = x.SourceSeconds })]),
            };
        var sequence = assembled ? Sequence(attemptId, library, plan, sent, fps) : null;
        var anchorId = $"{Slug(prop.Name)}.{contact.Id}";
        var interaction = new JsonObject
        {
            ["schema"] = InteractionRequestSchema,
            ["request_id"] = InteractionRequestId(attemptId),
            // The recipe binding is filled in from the validated receipt of the
            // stage before, the one thing about this request not known in advance.
            ["clip"] = clip,
            ["effector"] = new JsonObject
            {
                ["name"] = effector.Name,
                ["chain"] = new JsonArray([.. effector.Chain.Select(x => (JsonNode)x)]),
                ["offset_cm"] = Array(effector.OffsetCm),
            },
            ["anchor"] = new JsonObject
            {
                ["id"] = anchorId,
                ["surface_normal"] = Array(normal),
                ["calibration"] = new JsonObject { ["method"] = "explicit", ["position_cm"] = Array(position) },
            },
            ["contact"] = new JsonObject { ["opens"] = opens, ["closes"] = closes, ["blend_s"] = BlendSeconds },
            ["events"] = new JsonArray([.. sent.Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["source_s"] = x.SourceSeconds })]),
            ["placement"] = new JsonObject
            {
                ["rate"] = new JsonObject { ["numerator"] = fps, ["denominator"] = 1 },
                ["clip_start_frame"] = clipStart,
            },
            ["tolerances"] = new JsonObject { ["drift_mm"] = driftToleranceMm, ["penetration_mm"] = PenetrationToleranceMm },
        };

        var inputs = new MotionCandidateInputsSummary(
            contact.Effector, effector.Name, anchorId, anchor, [.. adjustCm], normal, clip, clipStart,
            sampleRate, fps, BlendSeconds, driftToleranceMm, PenetrationToleranceMm, Coordinates);
        var events = payload.Events.OrderBy(x => x.Frame).Select(x =>
        {
            var match = sent.FirstOrDefault(s => s.Name == x.Id);
            return match is null
                ? new MotionCandidateEventSummary(x.Id, x.Name, x.Frame, 0, null, false, assembled
                    ? "Outside the plan: no action covers it, so the clip holds its last pose there."
                    : "Outside the compiled span: another span holds it, and this build does not assemble spans.")
                : new MotionCandidateEventSummary(x.Id, x.Name, x.Frame, match.SourceSeconds, null, false, null);
        }).Concat(sent.Where(s => payload.Events.All(e => e.Id != s.Name))
            .Select(s => new MotionCandidateEventSummary(s.Name, s.Name, s.Frame, s.SourceSeconds, null, false, "Marks the contact's edge; made for the compiler.")))
            .OrderBy(x => x.Frame).ToArray();
        var parts = Parts(actor, prop, contact, inside, fps);
        return new Built(recipe, interaction, inputs, [.. sent], events, Hash(parts), parts, sequence, recipeClips, sampleRate);
    }

    /// <summary>
    /// The sequence request: every span as source frames on the performance's
    /// timeline from frame 0, each later one blending in over its overlap with the
    /// one before, and every beat in the source seconds of the span that plays it.
    /// The recipe binding is filled in once the recipe stage has answered.
    /// </summary>
    private static JsonObject Sequence(Guid attemptId, MotionLibraryOptions library, MotionCandidatePlanner.Checked plan, List<Event> sent, int fps)
    {
        var spans = plan.Spans!;
        var events = new JsonObject();
        foreach (var beat in sent)
        {
            // A beat in a blend belongs to the span blending in; any other to the one span that plays it.
            var owner = spans.Last(x => x.Span.StartFrame <= beat.Frame && beat.Frame <= x.Span.EndFrame);
            var id = SpanId(owner);
            if (events[id] is not JsonArray list) events[id] = list = [];
            list.Add(new JsonObject { ["name"] = beat.Name, ["source_s"] = Math.Round((owner.SourceInFrame + beat.Frame - owner.Span.StartFrame) / (double)fps, 9) });
        }
        var travels = spans.Any(x => x.Coverage.SpeedCmPerSecond > 0);
        return new JsonObject
        {
            ["schema"] = SequenceRequestSchema,
            ["request_id"] = SequenceRequestId(attemptId),
            ["rate"] = new JsonObject { ["numerator"] = fps, ["denominator"] = 1 },
            ["spans"] = new JsonArray([.. spans.Select((x, index) =>
            {
                var item = new JsonObject
                {
                    ["id"] = SpanId(x), ["action"] = x.Action.Id, ["clip"] = x.Coverage.Clip,
                    ["source_in_frame"] = x.SourceInFrame, ["source_out_frame"] = x.SourceInFrame + x.Span.EndFrame - x.Span.StartFrame,
                    ["start_frame"] = x.Span.StartFrame,
                };
                if (index > 0) item["blend_in_frames"] = spans[index - 1].Span.EndFrame - x.Span.StartFrame;
                return (JsonNode)item;
            })]),
            // Declared travel is carried on from span to span; otherwise each span keeps its own root.
            ["root"] = travels ? RootDriven : InPlace,
            ["feet"] = new JsonArray([.. MotionCandidateCatalog.Feet(library.Rig).Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["bone"] = x.Bone })]),
            ["clip"] = AssembledClip,
            ["events"] = events,
        };
    }

    public static string SpanId(MotionCandidatePlanner.PlannedSpan span) => $"span-{span.Index}-{span.Action.Id}";

    /// <summary>The scene facts a candidate was made from, one line each, so a change can be named.</summary>
    public static string[] Parts(SceneInstanceRecord actor, SceneInstanceRecord prop, PerformanceContactV1 contact, IEnumerable<PerformanceEventV1> events, int fps) =>
    [
        $"actor|{actor.AssetId}|{Numbers(actor.PositionX, actor.PositionY, actor.PositionZ)}|{Numbers(actor.RotationX, actor.RotationY, actor.RotationZ)}|{Numbers(actor.ScaleX, actor.ScaleY, actor.ScaleZ)}",
        $"prop|{prop.Id}|{prop.AssetId}|{Numbers(prop.PositionX, prop.PositionY, prop.PositionZ)}|{Numbers(prop.RotationX, prop.RotationY, prop.RotationZ)}|{Numbers(prop.ScaleX, prop.ScaleY, prop.ScaleZ)}",
        $"contact|{contact.Id}|{contact.Effector}|{contact.PropInstanceId}|{Numbers([.. contact.LocalTarget])}|{contact.StartFrame}|{contact.EndFrame}",
        $"events|{string.Join(",", events.OrderBy(x => x.Frame).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => $"{x.Id}@{x.Frame}"))}",
        $"rate|{fps}",
    ];

    public static string? Changed(string[] frozen, string[] now)
    {
        string[] reasons =
        [
            "the actor moved or is pinned to another model revision",
            "the object it holds moved or changed",
            "the contact changed",
            "the beats inside the compiled span changed",
            "the project's frame rate changed",
        ];
        for (var i = 0; i < Math.Min(frozen.Length, now.Length); i++)
            if (!string.Equals(frozen[i], now[i], StringComparison.Ordinal)) return reasons[Math.Min(i, reasons.Length - 1)];
        return frozen.Length == now.Length ? null : "the performance changed";
    }

    public static string Hash(string[] parts) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", parts)))).ToLowerInvariant();

    public static string RecipeRequestId(Guid attemptId) => $"framewright-{attemptId:N}-recipe";
    public static string InteractionRequestId(Guid attemptId) => $"framewright-{attemptId:N}-interaction";
    public static string SequenceRequestId(Guid attemptId) => $"framewright-{attemptId:N}-sequence";

    /// <summary>
    /// The contact point in the compiler's actor space: the prop's local target
    /// to the world, the world into the actor's model space, then glTF metres
    /// (Y up) to UE-local centimetres (Z up), once.
    /// </summary>
    public static double[] AnchorCm(SceneInstanceRecord actor, SceneInstanceRecord prop, double[] localTarget)
    {
        var world = SceneFraming.ToWorld(new Vector(localTarget[0], localTarget[1], localTarget[2]),
            [prop.PositionX, prop.PositionY, prop.PositionZ], [prop.RotationX, prop.RotationY, prop.RotationZ], [prop.ScaleX, prop.ScaleY, prop.ScaleZ]);
        var local = ToModel(world, actor);
        return [Round(local.X * 100), Round(local.Z * 100), Round(local.Y * 100)];
    }

    /// <summary>
    /// The surface the hand meets: the prop's own axis that faces the actor
    /// most directly, level with the anchor, in the compiler's actor space.
    /// For a door square to the actor that is the door's face, (0, -1, 0).
    /// </summary>
    public static double[] SurfaceNormal(SceneInstanceRecord actor, SceneInstanceRecord prop, double[] localTarget)
    {
        var world = SceneFraming.ToWorld(new Vector(localTarget[0], localTarget[1], localTarget[2]),
            [prop.PositionX, prop.PositionY, prop.PositionZ], [prop.RotationX, prop.RotationY, prop.RotationZ], [prop.ScaleX, prop.ScaleY, prop.ScaleZ]);
        var anchor = ToModel(world, actor);
        var towards = new Vector(-anchor.X, 0, -anchor.Z);
        var length = Math.Sqrt(towards.X * towards.X + towards.Z * towards.Z);
        towards = length < 1e-9 ? new Vector(0, 0, -1) : new Vector(towards.X / length, 0, towards.Z / length);
        Vector[] axes = [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)];
        var best = axes
            .Select(axis => InverseRotate(SceneFraming.Rotate(axis, [prop.RotationX, prop.RotationY, prop.RotationZ]), actor))
            .OrderByDescending(axis => axis.X * towards.X + axis.Y * towards.Y + axis.Z * towards.Z)
            .First();
        return [Clean(best.X), Clean(best.Z), Clean(best.Y)];
    }

    private static Vector ToModel(Vector world, SceneInstanceRecord actor)
    {
        var moved = new Vector(world.X - actor.PositionX, world.Y - actor.PositionY, world.Z - actor.PositionZ);
        var turned = InverseRotate(moved, actor);
        return new Vector(
            turned.X / NonZero(actor.ScaleX), turned.Y / NonZero(actor.ScaleY), turned.Z / NonZero(actor.ScaleZ));
    }

    /// <summary>Undoes the actor's XYZ turn: the transpose of the rotation SceneFraming applies.</summary>
    private static Vector InverseRotate(Vector v, SceneInstanceRecord actor)
    {
        double[] rotation = [actor.RotationX, actor.RotationY, actor.RotationZ];
        var x = SceneFraming.Rotate(new Vector(1, 0, 0), rotation);
        var y = SceneFraming.Rotate(new Vector(0, 1, 0), rotation);
        var z = SceneFraming.Rotate(new Vector(0, 0, 1), rotation);
        return new Vector(
            x.X * v.X + x.Y * v.Y + x.Z * v.Z,
            y.X * v.X + y.Y * v.Y + y.Z * v.Z,
            z.X * v.X + z.Y * v.Y + z.Z * v.Z);
    }

    private static double NonZero(double value) => Math.Abs(value) < 1e-9 ? 1 : value;

    public static double Source(int frame, int clipStartFrame, int fps) => Math.Round((frame - clipStartFrame) / (double)fps, 9);

    private static double Round(double value) => Clean(Math.Round(value, 4));

    private static double Clean(double value) => Math.Abs(value) < 1e-9 ? 0 : Math.Round(value, 6);

    private static JsonArray Array(double[] values) => new([.. values.Select(x => (JsonNode)JsonValue.Create(x))]);

    private static string Numbers(params double[] values) =>
        string.Join(",", values.Select(x => Math.Round(x, 6).ToString("R", CultureInfo.InvariantCulture)));

    public static string Slug(string name)
    {
        var chars = name.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join("-", new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length == 0 ? "prop" : slug.Length > 40 ? slug[..40] : slug;
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static byte[] Serialize(JsonObject request) => JsonSerializer.SerializeToUtf8Bytes(request, Indented);
}
