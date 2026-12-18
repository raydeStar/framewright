using System.Globalization;
using System.Text.Json;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Reads the compiler's two receipts and refuses either one that does not
/// prove what this attempt asked for. Nothing here re-derives a verdict: it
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
        string json, string requestId, string recipeSha256, MotionLibraryOptions library, string clip)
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
            var clips = Get(r, "clips");
            if (clips is not { ValueKind: JsonValueKind.Object } || !clips.Value.TryGetProperty(clip, out var bound))
                return (null, $"it does not hold {clip}.");
            var rate = Get(bound, "rate");
            if (Int(rate, "numerator") != library.SampleRate || Int(rate, "denominator") != 1)
                return (null, $"it sampled {clip} at another rate than the library's {library.SampleRate} fps.");
            var skeleton = Get(r, "skeleton");
            var count = Int(skeleton, "bone_count");
            var bones = Get(skeleton, "bones");
            if (count is not > 0 || bones is not { ValueKind: JsonValueKind.Array } || bones.Value.GetArrayLength() != count)
                return (null, "it does not describe the skeleton and its bone count.");
            if (Text(skeleton, "units") != "cm" || Text(skeleton, "up_axis") != "Z" || Text(Get(skeleton, "coordinates"), "space") != "UE-local")
                return (null, "its skeleton is not in UE-local centimetres with Z up.");
            if (!False(r, "human_approved")) return (null, "it claims a human approved it.");
            return (new Recipe(count.Value, Number(bound, "duration_s") ?? 0), null);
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
