using System.Globalization;
using System.Text.Json;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Reads the compiler's receipts (recipe, sequence when the plan is assembled,
/// interaction) and refuses any one that does not prove what this attempt asked for. Nothing here re-derives a verdict: it
/// checks that the compiler answered this request, about these files, on this
/// skeleton, at this rate, without touching the model or the bones outside
/// the chain, and without claiming a human approved anything.
/// </summary>
internal static class MotionCandidateReceipts
{
    internal sealed record Recipe(int BoneCount, double ClipDuration);

    internal sealed record Interaction(
        MotionContactMeasureSummary Baseline, MotionContactMeasureSummary Candidate,
        Dictionary<string, (double OutputFrame, bool Covered, string? Note)> Events,
        bool OnlyChainChanged, bool ModelPreserved, int SkeletonBones, string Clip);

    public static (Recipe? Recipe, string? Error) CheckRecipe(
        string json, string requestId, string recipeSha256, MotionLibraryOptions library, string clip) =>
        CheckRecipe(json, requestId, recipeSha256, library, [clip], library.SampleRate);

    /// <summary>A recipe receipt that binds every one of <paramref name="clips"/>, each sampled at <paramref name="rate"/>.</summary>
    public static (Recipe? Recipe, string? Error) CheckRecipe(
        string json, string requestId, string recipeSha256, MotionLibraryOptions library, IReadOnlyList<string> clips, int rate)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var r = document.RootElement;
            if (Text(r, "schema") != MotionCandidateRequests.RecipeReceiptSchema)
                return (null, $"it is not a {MotionCandidateRequests.RecipeReceiptSchema} receipt.");
            if (Text(r, "operation") != "animation-recipe") return (null, "it names another operation.");
            if (Int(r, "contract_version") != 1) return (null, "it is not contract version 1.");
            if (Text(r, "request_id") != requestId)
                return (null, $"it answers request {Text(r, "request_id") ?? "(none)"}, not this attempt's {requestId}.");
            if (Text(Get(r, "recipe"), "sha256") != recipeSha256)
                return (null, "its recipe hash does not match the recipe file it wrote.");
            if (!Same(Text(Get(Get(r, "inputs"), "library"), "sha256"), library.Sha256))
                return (null, "it bound a library other than the cleared one.");
            if (!Same(Text(Get(Get(Get(r, "inputs"), "license"), "evidence"), "sha256"), library.LicenseEvidenceSha256))
                return (null, "it bound licence evidence other than the cleared one.");
            var held = Get(r, "clips");
            double? duration = null;
            foreach (var clip in clips)
            {
                if (held is not { ValueKind: JsonValueKind.Object } || !held.Value.TryGetProperty(clip, out var bound))
                    return (null, $"it does not hold {clip}.");
                var sampled = Get(bound, "rate");
                if (Int(sampled, "numerator") != rate || Int(sampled, "denominator") != 1)
                    return (null, rate == library.SampleRate
                        ? $"it sampled {clip} at another rate than the library's {library.SampleRate} fps."
                        : $"it sampled {clip} at another rate than the {rate} fps this attempt asked for.");
                duration ??= Number(bound, "duration_s") ?? 0;
            }
            var skeleton = Get(r, "skeleton");
            var count = Int(skeleton, "bone_count");
            var bones = Get(skeleton, "bones");
            if (count is not > 0 || bones is not { ValueKind: JsonValueKind.Array } || bones.Value.GetArrayLength() != count)
                return (null, "it does not describe the skeleton and its bone count.");
            if (Text(skeleton, "units") != "cm" || Text(skeleton, "up_axis") != "Z" || Text(Get(skeleton, "coordinates"), "space") != "UE-local")
                return (null, "its skeleton is not in UE-local centimetres with Z up.");
            if (!False(r, "human_approved")) return (null, "it claims a human approved it.");
            return (new Recipe(count.Value, duration ?? 0), null);
        }
        catch (JsonException) { return (null, "it could not be read as JSON."); }
    }

    public static (Interaction? Result, string? Error) CheckInteraction(
        string json, string requestId, string requestSha256, string recipeSha256, string outputSha256,
        int boneCount, string clip, int sampleRate, int fps, IReadOnlyList<MotionCandidateRequests.Event> sent,
        string opens, string closes)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var r = document.RootElement;
            if (Text(r, "schema") != MotionCandidateRequests.InteractionReceiptSchema)
                return (null, $"it is not a {MotionCandidateRequests.InteractionReceiptSchema} receipt.");
            if (Int(r, "contract_version") != 1) return (null, "it is not contract version 1.");
            if (Text(r, "request_id") != requestId)
                return (null, $"it answers request {Text(r, "request_id") ?? "(none)"}, not this attempt's {requestId}.");
            if (Text(Get(r, "request"), "sha256") != requestSha256) return (null, "it was made from another request file than the one this attempt wrote.");
            if (Text(Get(r, "recipe"), "sha256") != recipeSha256) return (null, "it was made from another recipe than this attempt's.");
            if (Text(Get(r, "output"), "sha256") != outputSha256)
                return (null, "its output hash does not match the candidate file.");
            if (Int(r, "skeleton_bones") != boneCount)
                return (null, $"it names {Int(r, "skeleton_bones")?.ToString(CultureInfo.InvariantCulture) ?? "no"} skeleton bones, not the recipe's {boneCount}.");
            var units = Get(r, "units");
            var packet = Text(units, "packet") ?? "";
            var glb = Text(units, "glb") ?? "";
            if (!packet.Contains("centimetres", StringComparison.Ordinal) || !packet.Contains("Z up", StringComparison.Ordinal)
                || !glb.Contains("metres", StringComparison.Ordinal) || !glb.Contains("+Y up", StringComparison.Ordinal))
                return (null, "its units are not UE-local centimetres (Z up) for the solve and glTF metres (+Y up) for the file.");
            var motion = Get(r, "motion");
            if (Text(motion, "clip") != clip) return (null, $"it moved {Text(motion, "clip") ?? "no clip"}, not {clip}.");
            if (Int(motion, "source_fps") != sampleRate) return (null, $"its source rate is not the library's {sampleRate} fps.");
            if (!False(motion, "retimed") || !False(r, "retimed")) return (null, "it retimed the motion.");

            var contact = Get(r, "contact");
            var interval = Get(contact, "interval_s");
            var opensAt = sent.First(x => x.Name == opens).SourceSeconds;
            var closesAt = sent.First(x => x.Name == closes).SourceSeconds;
            if (interval is not { ValueKind: JsonValueKind.Array } || interval.Value.GetArrayLength() != 2
                || Math.Abs(interval.Value[0].GetDouble() - opensAt) > 1e-6 || Math.Abs(interval.Value[1].GetDouble() - closesAt) > 1e-6)
                return (null, "it held the contact over another interval than the one asked for.");

            var events = new Dictionary<string, (double OutputFrame, bool Covered, string? Note)>(StringComparer.Ordinal);
            double? last = null;
            foreach (var item in Array(r, "events"))
            {
                var name = Text(item, "name") ?? "";
                var frame = Number(item, "output_frame");
                var seconds = Number(item, "output_s");
                if (frame is null || seconds is null) return (null, $"its event {name} has no output frame.");
                if (last is { } previous && frame < previous - 1e-9) return (null, "its events are out of order.");
                last = frame;
                if (seconds.Value > 0 && Math.Abs(frame.Value / seconds.Value - fps) > 1e-6)
                    return (null, $"it placed {name} at another rate than the performance's {fps} fps.");
                events[name] = (frame.Value, true, null);
            }
            foreach (var item in Array(r, "events_not_covered"))
                events[Text(item, "name") ?? ""] = (Number(item, "output_frame") ?? 0, false, Text(item, "reason"));
            foreach (var beat in sent)
            {
                if (!events.TryGetValue(beat.Name, out var placed))
                    return (null, $"it does not account for {beat.Name}.");
                if (Math.Abs(placed.OutputFrame - beat.Frame) > 1e-6)
                    return (null, $"it put {beat.Name} on frame {placed.OutputFrame:0.###}, not the performance's frame {beat.Frame}.");
                if ((beat.Name == opens || beat.Name == closes) && !placed.Covered)
                    return (null, $"it did not hold the contact's {beat.Name}.");
            }

            var untouched = Get(r, "untouched_bones");
            var onlyChain = Bool(untouched, "only_chain_changed");
            var others = Get(untouched, "other_bones_changed");
            if (onlyChain != true || others is not { ValueKind: JsonValueKind.Array } || others.Value.GetArrayLength() != 0)
                return (null, "it changed bones outside the effector's chain.");
            if (Bool(Get(r, "model_comparison"), "model_preserved") != true)
                return (null, "it changed the model, not only the motion.");
            if (!False(r, "human_approved")) return (null, "it claims a human approved it.");
            var baseline = Measure(Get(r, "baseline_contact"));
            var candidate = Measure(Get(r, "candidate_contact"));
            if (baseline is null || candidate is null) return (null, "it does not measure the baseline and the candidate against the anchor.");
            return (new Interaction(baseline, candidate, events, true, true, boneCount, clip), null);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return (null, "it could not be read as the receipt it claims to be.");
        }
    }

    /// <summary>One span as this attempt asked the sequence stage to place it.</summary>
    internal sealed record PlacedSpan(string Id, int StartFrame, int EndFrame, string Label);

    /// <summary>
    /// The sequence receipt: it answers this request, from this recipe, wrote the
    /// recipe this attempt holds, placed every span and every beat on the
    /// performance's own frame from frame 0 without retiming, kept the library's
    /// skeleton exactly, and measured every hand-over within its tolerances.
    /// </summary>
    public static (MotionSequenceSummary? Sequence, string? Error) CheckSequence(
        string json, string requestId, string requestSha256, string inputRecipeSha256, string outputRecipeSha256,
        string clip, int fps, IReadOnlyList<PlacedSpan> spans, IReadOnlyList<MotionCandidateRequests.Event> sent)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var r = document.RootElement;
            if (Text(r, "schema") != MotionCandidateRequests.SequenceReceiptSchema)
                return (null, $"it is not a {MotionCandidateRequests.SequenceReceiptSchema} receipt.");
            if (Text(r, "operation") != MotionCandidateRequests.SequenceStage) return (null, "it names another operation.");
            if (Int(r, "contract_version") != 1) return (null, "it is not contract version 1.");
            if (Text(r, "request_id") != requestId)
                return (null, $"it answers request {Text(r, "request_id") ?? "(none)"}, not this attempt's {requestId}.");
            if (Text(Get(r, "request"), "sha256") != requestSha256) return (null, "it was made from another request file than the one this attempt wrote.");
            if (Text(Get(Get(r, "inputs"), "recipe"), "sha256") != inputRecipeSha256) return (null, "it assembled clips from another recipe than this attempt's.");
            if (Text(Get(r, "recipe"), "sha256") != outputRecipeSha256 || Text(Get(Get(r, "outputs"), "recipe"), "sha256") != outputRecipeSha256)
                return (null, "its recipe hash does not match the recipe file it wrote.");
            if (Text(r, "clip") != clip) return (null, $"it assembled {Text(r, "clip") ?? "no clip"}, not {clip}.");
            var rate = Get(r, "rate");
            if (Int(rate, "numerator") != fps || Int(rate, "denominator") != 1) return (null, $"it assembled at another rate than the performance's {fps} fps.");
            if (!False(r, "retimed")) return (null, "it retimed the motion.");
            if (Int(r, "start_frame") != 0) return (null, "its clip does not start on the performance's frame 0.");
            var total = spans.Max(x => x.EndFrame) + 1;
            if (Int(r, "total_frames") != total) return (null, $"its clip is {Int(r, "total_frames")?.ToString(CultureInfo.InvariantCulture) ?? "no"} frames long, not the plan's {total}.");

            var placed = Array(r, "spans");
            if (placed.Length != spans.Count) return (null, $"it placed {placed.Length} spans, not the plan's {spans.Count}.");
            for (var i = 0; i < spans.Count; i++)
            {
                if (Text(placed[i], "id") != spans[i].Id || Int(placed[i], "start_frame") != spans[i].StartFrame || Int(placed[i], "end_frame") != spans[i].EndFrame)
                    return (null, $"it placed span {i + 1} ({spans[i].Label}) somewhere other than frames {spans[i].StartFrame}–{spans[i].EndFrame}.");
            }
            var events = Array(r, "events").ToDictionary(x => Text(x, "name") ?? "", x => Number(x, "output_frame"), StringComparer.Ordinal);
            foreach (var beat in sent)
            {
                if (!events.TryGetValue(beat.Name, out var frame) || frame is null) return (null, $"it does not place {beat.Name}.");
                if (Math.Abs(frame.Value - beat.Frame) > 1e-6)
                    return (null, $"it put {beat.Name} on frame {frame.Value:0.###}, not the performance's frame {beat.Frame}.");
            }

            var identity = Get(r, "skeleton_identity");
            if (Bool(identity, "equal") != true || Get(identity, "animated_non_joints") is not { ValueKind: JsonValueKind.Array } moved || moved.GetArrayLength() != 0)
                return (null, "its clip does not keep the library's skeleton exactly.");
            var export = Get(r, "export");
            if (Bool(Get(export, "glb_roundtrip"), "passed") != true || Bool(Get(export, "fbx_roundtrip"), "passed") != true)
                return (null, "its clip did not reopen within tolerance after export.");

            var transitions = Array(r, "transitions");
            if (transitions.Length != spans.Count - 1) return (null, $"it measured {transitions.Length} hand-overs, not the plan's {spans.Count - 1}.");
            var measured = new List<MotionSequenceTransitionSummary>();
            for (var i = 0; i < transitions.Length; i++)
            {
                var t = transitions[i];
                var label = $"{spans[i].Label} → {spans[i + 1].Label}";
                if (Text(t, "from") != spans[i].Id || Text(t, "to") != spans[i + 1].Id) return (null, $"its hand-over {i + 1} is not {label}.");
                if (Bool(t, "passed") != true) return (null, $"its hand-over {label} is beyond the compiler's tolerances.");
                var window = Get(t, "window");
                var pose = Get(t, "pose_gap_cm");
                var jump = Get(t, "velocity_jump_cm_s");
                var root = Get(t, "root");
                if (window is not { ValueKind: JsonValueKind.Array } w || w.GetArrayLength() != 2 || pose is null || jump is null || root is null)
                    return (null, $"it does not measure the hand-over {label}.");
                double Required(JsonElement? e, string name) => Number(e, name) ?? throw new FormatException(name);
                // The root's gap where the blend starts or ends, whichever is wider.
                double Worst(JsonElement? e) => Math.Max(Required(e, "start"), Required(e, "end"));
                var feet = Array(t, "foot_slide").Select(f => new MotionFootSlideSummary(
                    Text(f, "foot") ?? "", Text(f, "bone") ?? "", Bool(f, "planted_in_both") == true, Number(f, "slide_cm"), Number(f, "source_slide_cm"))).ToArray();
                measured.Add(new MotionSequenceTransitionSummary(
                    i + 1, i + 2, label, w[0].GetInt32(), w[1].GetInt32(),
                    Required(pose, "start"), Required(pose, "end"), Text(pose, "start_joint") ?? "",
                    Required(jump, "worst"), Text(jump, "joint") ?? "", Int(jump, "frame") ?? -1,
                    Required(jump, "sources_worst"), Required(jump, "allowed"),
                    feet, Worst(Get(root, "position_gap_cm")), Worst(Get(root, "heading_gap_deg")), true));
            }
            if (Bool(r, "passed") != true) return (null, "it does not say every hand-over passed.");
            if (!False(r, "human_approved")) return (null, "it claims a human approved it.");
            return (new MotionSequenceSummary(clip, total, Text(r, "root") ?? "", [.. measured], ""), null);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return (null, "it could not be read as the receipt it claims to be.");
        }
    }

    /// <summary>The request id a receipt answers, or null when it cannot be read.</summary>
    public static string? RequestId(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Text(document.RootElement, "request_id");
        }
        catch (JsonException) { return null; }
    }

    private static MotionContactMeasureSummary? Measure(JsonElement? e)
    {
        if (e is not { ValueKind: JsonValueKind.Object }) return null;
        var drift = Number(e, "tangential_drift_mm");
        var depth = Number(e, "penetration_mm");
        var passed = Bool(e, "passed");
        if (drift is null || depth is null || passed is null) return null;
        var tolerances = Get(e, "tolerances");
        return new MotionContactMeasureSummary(
            drift.Value, depth.Value, Number(e, "separation_mm") ?? 0, Number(e, "worst_drift_at_s") ?? 0,
            Int(e, "samples") ?? 0, passed.Value, Number(tolerances, "drift_mm") ?? 0, Number(tolerances, "penetration_mm") ?? 0);
    }

    private static bool Same(string? a, string? b) =>
        a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static JsonElement? Get(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var found) ? found : null;

    private static string? Text(JsonElement? e, string name) =>
        Get(e, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? Int(JsonElement? e, string name) =>
        Get(e, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;

    private static double? Number(JsonElement? e, string name) =>
        Get(e, name) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

    private static bool? Bool(JsonElement? e, string name) => Get(e, name)?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    private static bool False(JsonElement? e, string name) => Bool(e, name) == false;

    private static JsonElement[] Array(JsonElement e, string name) =>
        Get(e, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray().ToArray() : [];
}
