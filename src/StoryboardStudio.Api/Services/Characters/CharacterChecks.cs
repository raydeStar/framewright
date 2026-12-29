using System.Globalization;
using System.Numerics;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// What can be found wrong with a rig or a motion by arithmetic.
///
/// Every limit is a share of the character's own height, so a goblin and a giant
/// are held to the same standard. The foot, floor, jump and loop limits follow
/// neko-animator's motion inspector (MIT, github.com/neko-legends/neko-animator).
/// A clean answer means these measurements found nothing; it is not a judgement
/// that the motion looks right, which stays with a person.
/// </summary>
internal static class CharacterChecks
{
    public const string Measured = "Feet below the floor, feet sliding while they are down, sudden jumps, joints bent past a person's range, and the gap where a loop meets itself. Whether it looks right is for a person to say.";

    /// <summary>The rig standing still: does it face the right way, stand on the floor, and match left to right.</summary>
    public static List<CharacterFinding> Rig(CharacterBody body)
    {
        var findings = new List<CharacterFinding>();
        if (!body.FacesItsToes) findings.Add(new("problem", "Left and right look swapped: the toes point the opposite way from the hips.", "whole body"));
        if (body.Height is < 0.2f or > 5) findings.Add(new("watch", "This figure is an unusual size for a person, so check its scale.", "whole body", Amount: Round(body.Height), Unit: "m"));
        foreach (var (name, a, b, c) in new[] { ("arm", "upperArm", "lowerArm", "hand"), ("leg", "upperLeg", "lowerLeg", "foot") })
        {
            var (left, right) = (body.Length("left", a, b, c), body.Length("right", a, b, c));
            if (left <= 0 || right <= 0) { findings.Add(new("problem", $"An {name} has no length.", name)); continue; }
            var uneven = Math.Abs(left - right) / Math.Max(left, right);
            if (uneven > 0.04f) findings.Add(new("watch", $"The {(left > right ? "left" : "right")} {name} is longer than the other.", $"{name}s", Amount: Round(uneven * 100), Unit: "%"));
        }
        findings.AddRange(Proportions(body));
        var ankles = body.Rest("leftFoot").Y - body.Rest("rightFoot").Y;
        if (Math.Abs(ankles) > 0.015f * body.Height) findings.Add(new("watch", "One ankle rests higher than the other.", "feet", Amount: Round(Math.Abs(ankles) * 100), Unit: "cm"));

        long loose = 0, total = 0;
        foreach (var part in body.Model.Parts.Where(part => part.Influences > 0))
            for (var vertex = 0; vertex < part.Positions.Length; vertex++)
            {
                total++;
                if (!part.Weights.AsSpan(vertex * part.Influences, part.Influences).ContainsAnyExcept(0f)) loose++;
            }
        if (loose > 0) findings.Add(new("problem", "Some of the surface is held by no bone, so it stays behind when the character moves.", "skin", Amount: loose, Unit: $"of {total} points"));
        foreach (var side in HumanoidMap.Sides)
        {
            if (body.Map.Fingers[side].Length == 0) findings.Add(new("info", $"No finger bones on the {side} hand, so it cannot close.", $"{side} hand"));
            if (!body.Map.Has(HumanoidMap.Role(side, "toe"))) findings.Add(new("info", $"No toe bone on the {side} foot, so it lifts its heel as one stiff piece.", $"{side} foot"));
        }
        return findings;
    }

    /// <summary>
    /// Joints that are not where a body has them. A hip built halfway down the
    /// thigh bends the leg there, which reads as a second knee, and nothing about
    /// the surface says why. The limits are wide enough for a goblin and a child.
    /// </summary>
    private static IEnumerable<CharacterFinding> Proportions(CharacterBody body)
    {
        var below = (body.Rest("hips").Y - (body.Rest("leftUpperLeg").Y + body.Rest("rightUpperLeg").Y) / 2) / body.Height;
        if (below > 0.1f)
            yield return new("problem", "The hip joints sit too far down the legs, so each leg bends partway down the thigh as if it had a second knee.", "hips", Amount: Round(below * body.Height * 100), Unit: "cm below the hips");
        foreach (var side in HumanoidMap.Sides)
            foreach (var (joint, above, middle, end) in new[] { ("knee", "upperLeg", "lowerLeg", "foot"), ("elbow", "upperArm", "lowerArm", "hand") })
            {
                var (first, second) = (Vector3.Distance(body.Rest(HumanoidMap.Role(side, above)), body.Rest(HumanoidMap.Role(side, middle))),
                    Vector3.Distance(body.Rest(HumanoidMap.Role(side, middle)), body.Rest(HumanoidMap.Role(side, end))));
                var share = first / Math.Max(first + second, 1e-5f);
                if (share is < 0.36f or > 0.66f)
                    yield return new("watch", $"The {side} {joint} is not near the middle of its limb.", $"{side} {joint}", Amount: Round(share * 100), Unit: "% of the way down");
            }
    }

    /// <summary>
    /// The rig bent: every test pose, and where each one pulled the surface to
    /// more than twice its rest length. That is what a badly weighted armpit or
    /// a shirt stuck to an arm looks like in numbers.
    /// </summary>
    public static List<CharacterFinding> Bending(CharacterBody body)
    {
        body.Reset();
        var rest = body.Skin();
        var findings = new List<CharacterFinding>();
        var places = Places(body);
        foreach (var entry in CharacterMotions.All.Where(entry => entry.Kind == CharacterMotions.PoseKind))
        {
            body.Take(body.Resolve(entry.Script.Keys[0].Pose));
            var now = body.Skin();
            var torn = new Dictionary<string, (int Count, float Worst)>(StringComparer.Ordinal);
            var faces = 0;
            for (var which = 0; which < now.Length; which++)
            {
                var part = body.Model.Parts[which];
                faces += part.Indices.Length / 3;
                for (var i = 0; i + 2 < part.Indices.Length; i += 3)
                {
                    var (a, b, c) = (part.Indices[i], part.Indices[i + 1], part.Indices[i + 2]);
                    var stretch = CharacterPicture.Stretch(rest[which], now[which], a, b, c, body.Height);
                    if (stretch <= 2) continue;
                    var place = places[body.Holder(part, a)];
                    var seen = torn.GetValueOrDefault(place);
                    torn[place] = (seen.Count + 1, Math.Max(seen.Worst, stretch));
                }
            }
            foreach (var (place, found) in torn.OrderByDescending(pair => pair.Value.Count).Take(3))
            {
                var share = found.Count / (double)Math.Max(faces, 1);
                findings.Add(new(share > 0.004 && found.Worst > 4 ? "problem" : "watch",
                    $"{entry.Name}: {found.Count} faces stretched, the worst to {found.Worst.ToString("0.#", CultureInfo.InvariantCulture)} times its rest length.", place, Amount: found.Count, Unit: "faces"));
            }
        }
        body.Reset();
        return findings;
    }

    private static readonly string[] Stepping = ["hips", "leftFoot", "rightFoot"];

    public static List<CharacterFinding> Motion(CharacterBody body, BakedMotion motion)
    {
        var findings = new List<CharacterFinding>();
        var (h, count, rate) = (body.Height, motion.Frames.Length, motion.FramesPerSecond);
        var soles = HumanoidMap.Sides.Select(side => Sole(body, side)).ToArray();
        string[] watched = ["hips", "head", "leftHand", "rightHand", "leftFoot", "rightFoot"];
        // Each foot is held to its own rest, so one leg longer than the other is a fault of the rig and not of every motion.
        var floors = soles.Select(sole => sole.Length == 0 ? body.FloorY : sole.Min(point => point.At.Y)).ToArray();
        var paths = watched.ToDictionary(role => role, _ => new Vector3[count]);
        var placed = soles.Select(sole => sole.Select(_ => new Vector3[count]).ToArray()).ToArray();
        var knees = new Dictionary<string, (double Worst, double At)>(StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            body.Show(motion.Frames[index]);
            foreach (var role in watched) paths[role][index] = body.At(role);
            for (var foot = 0; foot < soles.Length; foot++)
                for (var k = 0; k < soles[foot].Length; k++) placed[foot][k][index] = body.SkinOne(soles[foot][k].Part, soles[foot][k].Vertex);
            foreach (var side in HumanoidMap.Sides)
            {
                // A knee may only fold the foot back.
                var (hip, knee, ankle) = (body.At(HumanoidMap.Role(side, "upperLeg")), body.At(HumanoidMap.Role(side, "lowerLeg")), body.At(HumanoidMap.Role(side, "foot")));
                var line = CharacterBody.Unit(ankle - hip, -Vector3.UnitY);
                var aside = knee - hip - line * Vector3.Dot(knee - hip, line);
                var ahead = Vector3.Transform(body.Forward, HipsTurn(body));
                var backwards = -Vector3.Dot(aside, ahead) / h;
                if (backwards > 0.02f && Math.Abs(line.Y) > 0.5f && backwards > knees.GetValueOrDefault(side).Worst) knees[side] = (backwards, index / rate);
            }
        }
        body.Reset();
        foreach (var (side, found) in knees) findings.Add(new("problem", $"The {side} knee bends backwards.", $"{side} knee", found.At, found.At));

        // How fast the ground would have to pass under a walk that stays where
        // it is. Both feet agreeing on one speed is a treadmill, not a slide.
        var passing = Passing(placed, floors, h, rate);
        if (passing.Length() > 0.08f * h)
            findings.Add(new("info", "The feet travel together while they are down, so this moves on the spot. Slides are measured against that speed.", "feet", Amount: Round(passing.Length()), Unit: "m/s"));

        for (var foot = 0; foot < soles.Length; foot++)
        {
            var name = $"{HumanoidMap.Sides[foot]} foot";
            if (soles[foot].Length == 0) continue;
            var lowest = Enumerable.Range(0, count).Select(index => placed[foot].Min(path => path[index].Y) - floors[foot]).ToArray();
            foreach (var (from, to) in Runs(count, index => lowest[index] < -0.006f * h))
                findings.Add(new(lowest[from..(to + 1)].Min() < -0.02f * h ? "problem" : "watch", $"The {name} goes below the floor.", name, Round(from / rate), Round(to / rate), Round(-lowest[from..(to + 1)].Min() * 100), "cm"));

            var slid = new float[count];
            for (var index = 1; index < count; index++)
            {
                // The least any sole point moved: a foot rolling over its ball still has one point at rest.
                var least = float.MaxValue;
                foreach (var path in placed[foot])
                {
                    if (path[index].Y - floors[foot] > 0.008f * h || path[index - 1].Y - floors[foot] > 0.008f * h) continue;
                    var step = path[index] - path[index - 1] - passing / (float)rate;
                    step.Y = 0;
                    least = Math.Min(least, step.Length());
                }
                slid[index] = least == float.MaxValue ? 0 : least;
            }
            foreach (var (from, to) in Runs(count, index => slid[index] > 0.0006f * h * 30 / rate))
                if (slid[from..(to + 1)].Sum() is var total && total > 0.006f * h)
                    findings.Add(new(total > 0.03f * h ? "problem" : "watch", $"The {name} slides along the floor while it is down.", name, Round((from - 1) / rate), Round(to / rate), Round(total * 100), "cm"));
        }

        foreach (var role in watched)
        {
            var steps = Enumerable.Range(0, count).Select(index => index == 0 ? 0 : Vector3.Distance(paths[role][index], paths[role][index - 1])).ToArray();
            for (var index = 1; index < count; index++)
            {
                var beside = Math.Max(steps[Math.Max(1, index - 1)] * (index > 1 ? 1 : 0), index + 1 < count ? steps[index + 1] : 0);
                if (steps[index] > 0.05f * h && steps[index] > 4 * beside)
                    findings.Add(new("problem", $"The {HumanoidMap.Words(role)} jumps in a single frame.", HumanoidMap.Words(role), Round((index - 1) / rate), Round(index / rate), Round(steps[index] * 100), "cm"));
            }
        }
        // Going somewhere is not a loop left open. How far is the middle of what the hips and the feet say,
        // so a part that did not come along is the one named and not all the others.
        var gone = Vector3.Zero;
        if (motion.Journey(body) is { } journey)
        {
            float Middle(Func<Vector3, float> axis) => Stepping.Select(role => axis(paths[role][^1] - paths[role][0])).Order().ElementAt(1);
            var far = new Vector3(Middle(place => place.X), 0, Middle(place => place.Z));
            if (far.Length() >= body.LegLength) gone = far;
            var round = motion.Loop && gone != Vector3.Zero;
            findings.Add(new("info", round ? "It covers this much ground each time round." : "It covers this much ground.", "hips",
                Amount: Round(round ? gone.Length() : journey.Max(place => place.Length())), Unit: "m"));
        }
        if (motion.Loop && count > 2)
            foreach (var role in watched)
                if (Vector3.Distance(paths[role][0] + gone, paths[role][^1]) is var gap && gap > 0.01f * h)
                    findings.Add(new("problem", $"The loop does not close: the {HumanoidMap.Words(role)} ends away from where it starts.", HumanoidMap.Words(role), 0, Round(motion.Duration), Round(gap * 100), "cm"));
        findings.AddRange(motion.Notes.Select(note => new CharacterFinding(note.Time is null ? "info" : "watch", note.Text, note.Time is null ? "clip" : "reach", note.Time, note.Time)));
        return [.. findings.OrderBy(finding => finding.Level switch { "problem" => 0, "watch" => 1, _ => 2 }).ThenBy(finding => finding.From ?? 0).Take(40)];
    }

    /// <summary>Which way the hips turned, from where the two hip joints went.</summary>
    private static Quaternion HipsTurn(CharacterBody body)
    {
        var hips = Vector3.Normalize(body.At("leftUpperLeg") - body.At("rightUpperLeg"));
        var rest = Vector3.Normalize(body.Rest("leftUpperLeg") - body.Rest("rightUpperLeg"));
        return CharacterBody.Between(rest, hips);
    }

    private static Vector3 Passing(Vector3[][][] placed, float[] floors, float h, double rate)
    {
        var means = new List<Vector3>();
        foreach (var (foot, floor) in placed.Zip(floors))
        {
            var steps = new List<Vector3>();
            foreach (var path in foot)
                for (var index = 1; index < path.Length; index++)
                    if (path[index].Y - floor < 0.004f * h && path[index - 1].Y - floor < 0.004f * h) steps.Add((path[index] - path[index - 1]) with { Y = 0 });
            if (steps.Count < 4) return Vector3.Zero;
            means.Add(new Vector3(Middle(steps.Select(step => step.X)), 0, Middle(steps.Select(step => step.Z))) * (float)rate);
        }
        var mean = (means[0] + means[1]) / 2;
        return mean.Length() > 0.08f * h && Vector3.Distance(means[0], means[1]) < 0.25f * mean.Length() ? mean : Vector3.Zero;
    }

    private static float Middle(IEnumerable<float> values) { var sorted = values.Order().ToArray(); return sorted[sorted.Length / 2]; }

    /// <summary>A handful of points spread over a sole from heel to toe.</summary>
    private static (int Part, int Vertex, Vector3 At)[] Sole(CharacterBody body, string side)
    {
        body.Reset();
        var touching = body.SoleOf(side, body.Skin()).OrderBy(point => Vector3.Dot(point.At, body.Forward)).ToArray();
        var kept = Math.Min(24, touching.Length);
        return [.. Enumerable.Range(0, kept).Select(k => touching[k * (touching.Length - 1) / Math.Max(1, kept - 1)]).Distinct()];
    }

    /// <summary>For every node, the nearest part of the body an artist has a name for.</summary>
    private static string[] Places(CharacterBody body)
    {
        var names = new string[body.Model.Nodes.Length];
        var roles = body.Map.Roles.ToLookup(pair => pair.Value, pair => pair.Key);
        // The back between the hips and the chest has no role of its own, and an armpit is not the hips.
        var back = body.Map.Spine.ToHashSet();
        foreach (var index in body.Model.Order)
            names[index] = roles[index].FirstOrDefault() is { } role ? HumanoidMap.Words(role) : back.Contains(index) ? "back" : body.Model.Nodes[index].Parent is var parent && parent >= 0 ? names[parent] : "body";
        return names;
    }

    private static IEnumerable<(int From, int To)> Runs(int count, Func<int, bool> holds)
    {
        var start = -1;
        for (var index = 0; index <= count; index++)
        {
            var now = index < count && holds(index);
            if (now && start < 0) start = index;
            if (!now && start >= 0) { yield return (start, index - 1); start = -1; }
        }
    }

    private static double Round(double value) => Math.Round(value, 3);
}
