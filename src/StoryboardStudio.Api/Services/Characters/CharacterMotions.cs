using System.Numerics;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// The poses and motions this studio carries. They are written here, in the
/// pose vocabulary, so they fit any humanoid skeleton and need no compiler.
/// Test poses and test motions are for finding faults in a rig, not for a film.
/// Stock motions (<see cref="CharacterGaits"/>) are for scenes, though nobody
/// performed them.
/// </summary>
internal static class CharacterMotions
{
    public const string PoseKind = "Test pose";
    public const string MotionKind = "Test motion";
    public const string StockKind = "Stock motion";
    public const double MaxSeconds = 30;
    /// <summary>How far the hips or a foot may be from where they stand, in leg lengths: half a minute at a run.</summary>
    public const double Farthest = 120;
    public const int MaxKeys = 240;
    private static readonly string[] Eases = ["smooth", "linear", "in", "out", "hold"];

    internal sealed record Entry(string Id, string Name, string Kind, string Description, CharacterMotionScript Script);

    private static readonly CharacterArmPose Hanging = new([0.16, -1, 0], [0.08, -1, 0.16]);
    private static CharacterPose Arms(CharacterArmPose arm) => new(LeftArm: arm, RightArm: arm);
    private static CharacterPose Standing(CharacterPose pose) => pose with { LeftArm = pose.LeftArm ?? Hanging, RightArm = pose.RightArm ?? Hanging };

    private static readonly (string Id, string Name, string Description, CharacterPose Pose)[] Poses =
    [
        ("arms-out", "Arms out", "Both arms straight out to the sides. Shows the armpits and the tops of the shoulders.", Arms(new([1, 0, 0], [1, 0, 0]))),
        ("arms-forward", "Arms forward", "Both arms reaching straight ahead. Shows the chest and the backs of the shoulders.", Arms(new([0.05, 0, 1], [0, 0, 1]))),
        ("arms-overhead", "Arms overhead", "Both arms straight up: the hardest thing a shoulder does.", Arms(new([0.18, 1, 0], [0.06, 1, 0]))),
        ("elbows-bent", "Elbows bent", "Hands up in front with closed fists. Shows the elbows and the fingers.", Arms(new([0.25, -1, 0.05], [0.05, 0.75, 0.7], Curl: 1))),
        ("squat", "Squat", "Hips down between planted feet. Shows the knees, the groin and the seat.",
            new([0, -0.45, -0.2], [28, 0, 0], [12, 0, 0], [-25, 0, 0], new([0.1, 0.35, 1], [0, 0.35, 1]), new([0.1, 0.35, 1], [0, 0.35, 1]), new(KneeOut: 18), new(KneeOut: 18))),
        ("lunge", "Lunge", "One foot well forward, the other on its toes. Shows the hips, one leg against the other.",
            Standing(new([0, -0.3, 0.44], LeftLeg: new([0, 0, 0.92]), RightLeg: new(Pitch: -45)))),
        ("knee-up", "Knee up", "Standing on one leg with the other knee raised.", Standing(new(LeftLeg: new(Thigh: [0.05, 0.1, 1], Shin: [0, -1, -0.1])))),
        ("twist", "Twist", "Shoulders and head turned against the hips. Shows the waist.", Standing(new(Spine: [0, 45, 0], Head: [0, 35, 0]))),
        ("side-bend", "Side bend", "Leaning over to one side. Shows the ribs and the hip.", Standing(new(Spine: [0, 0, 32], Head: [0, 0, 12]))),
        ("bend-down", "Bend down", "Folding forward at the hips and back.",
            new([0, -0.08, -0.14], [48, 0, 0], [38, 0, 0], [10, 0, 0], new([0.12, 0, 1], [0.05, 0, 1]), new([0.12, 0, 1], [0.05, 0, 1]))),
    ];

    public static readonly Entry[] All = Build();

    public static Entry? Find(string? id) => All.FirstOrDefault(entry => string.Equals(entry.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static Entry[] Build()
    {
        var entries = Poses.Select(pose => new Entry(pose.Id, pose.Name, PoseKind, pose.Description,
            new CharacterMotionScript(pose.Name, 0, false, [new CharacterMotionKey(0, pose.Pose)]))).ToList();

        var stand = Standing(new CharacterPose());
        var range = new List<CharacterMotionKey> { new(0, stand) };
        var at = 0d;
        // A lunge is stepped into. Without the foot leaving the floor it would drag.
        CharacterPose Step(double along) => Standing(new([0, -0.3 * along, 0.44 * along],
            LeftLeg: new([0, 0.05 + 0.1 * Math.Sin(Math.PI * along), 0.92 * along]), RightLeg: new(Pitch: -45 * along)));
        (double At, double Along)[] stride = [(0.12, 0.01), (0.32, 0.5), (0.52, 0.99)];
        foreach (var pose in Poses)
        {
            var steps = pose.Id == "lunge";
            if (steps) range.AddRange(stride.Select(foot => new CharacterMotionKey(at + foot.At, Step(foot.Along), "linear")));
            range.Add(new(at + 0.6, pose.Pose, "hold"));
            range.Add(new(at + 0.9, pose.Pose));
            if (steps) range.AddRange(stride.Select(foot => new CharacterMotionKey(at + 0.86 + foot.At, Step(1 - foot.Along), "linear")));
            at += 1.5;
            range.Add(new(at, stand));
        }
        entries.AddRange(
        [
            new("walking", "Walk", StockKind, "An easy walk that moves forward, over and over.", CharacterGaits.Walk()),
            new("jogging", "Jog", StockKind, "A jog that moves forward, with both feet off the ground twice in every stride.", CharacterGaits.Jog()),
            new("start-walking", "Start walking", StockKind, "From standing still into the walk, right foot first.", CharacterGaits.Start()),
            new("stop-walking", "Stop walking", StockKind, "From the walk to standing still, feet together.", CharacterGaits.Stop()),
            new("walk-to-jog", "Walk to jog", StockKind, "A walk that speeds up into the jog.", CharacterGaits.WalkToJog()),
            new("jog-to-walk", "Jog to walk", StockKind, "A jog that slows down into the walk.", CharacterGaits.JogToWalk()),
        ]);
        entries.Add(new("range-of-motion", "Range of motion", MotionKind, "Every test pose in turn, back to standing between them. Watch it once from the front and once from the side.",
            new("Range of motion", at, true, [.. range])));
        entries.Add(new("walk", "Walk on the spot", MotionKind, "A plain walk that stays where it is. Shows the hips, knees and ankles working together.", Walk()));
        entries.Add(new("breathe", "Stand and breathe", MotionKind, "Nearly still. Shows a rest pose that is not at rest, and feet that will not stay put.",
            new("Stand and breathe", 4, true,
            [
                new(0, stand), new(2, stand with { Hips = [0.006, -0.012, 0], Spine = [-2.5, 0, 0], Head = [1.5, 3, 0] }), new(4, stand),
            ])));
        entries.Add(new("wave", "Wave", MotionKind, "One hand up and waving. Shows a shoulder and an elbow on one side only.",
            new("Wave", 3.2, true,
            [
                new(0, stand),
                .. Enumerable.Range(0, 5).Select(beat => new CharacterMotionKey(0.7 + beat * 0.36,
                    stand with { RightArm = new([0.75, 0.3, 0.25], beat % 2 == 0 ? [0.55, 1, 0.2] : [-0.35, 1, 0.2]), Head = [0, -8, 0] })),
                new(3.2, stand),
            ])));
        return [.. entries];
    }

    /// <summary>
    /// Thirty-two frames at thirty a second. The foot on the floor travels back
    /// at one steady speed, as it would on a treadmill, so a slide that is not
    /// steady belongs to the rig.
    /// </summary>
    private static CharacterMotionScript Walk()
    {
        const int Steps = 16;
        // Lift-off falls on a key, so no key-to-key blend drags a planted foot into its swing.
        const double Stance = 0.625, Reach = 0.26;
        var keys = new List<CharacterMotionKey>();
        for (var step = 0; step <= Steps; step++)
        {
            var phase = step / (double)Steps;
            CharacterLegPose Leg(double p)
            {
                p -= Math.Floor(p);
                if (p <= Stance)
                {
                    var back = p / Stance;
                    var pitch = back < 0.15 ? 14 * (1 - back / 0.15) : back > 0.7 ? -26 * (back - 0.7) / 0.3 : 0;
                    return new([0, 0, Reach - 2 * Reach * back], Pitch: pitch);
                }
                var swing = (p - Stance) / (1 - Stance);
                var smooth = swing * swing * (3 - 2 * swing);
                return new([0, 0.13 * Math.Sin(Math.PI * Math.Pow(swing, 0.7)), -Reach + 2 * Reach * smooth], Pitch: -26 + 40 * smooth);
            }
            var swingArm = Math.Cos(2 * Math.PI * phase);
            keys.Add(new(phase * 32 / 30, new CharacterPose(
                Hips: [-0.018 * Math.Sin(2 * Math.PI * phase - 0.6), -0.024 - 0.018 * Math.Cos(4 * Math.PI * phase - 0.5), 0],
                HipsTurn: [3, -5 * swingArm, 0], Spine: [1, 9 * swingArm, 0], Head: [0, -4 * swingArm, 0],
                LeftArm: new([0.16, -1, -0.38 * swingArm], [0.05, -1, 0.3 - 0.36 * swingArm]),
                RightArm: new([0.16, -1, 0.38 * swingArm], [0.05, -1, 0.3 + 0.36 * swingArm]),
                LeftLeg: Leg(phase), RightLeg: Leg(phase + 0.5)), "linear"));
        }
        return new("Walk on the spot", 32 / 30d, true, [.. keys]);
    }

    // ---- checking what a caller wrote ----

    public static string? Problem(CharacterMotionScript script)
    {
        if (script.Keys is not { Length: > 0 }) return "A motion needs at least one key pose.";
        if (script.Keys.Length > MaxKeys) return $"A motion holds at most {MaxKeys} key poses.";
        if (!double.IsFinite(script.Duration) || script.Duration < 0 || script.Duration > MaxSeconds) return $"A motion lasts between 0 and {MaxSeconds} seconds.";
        if ((script.Name ?? "").Length > 120) return "A motion's name is at most 120 characters.";
        for (var index = 0; index < script.Keys.Length; index++)
        {
            var key = script.Keys[index];
            if (key?.Pose is null) return $"Key {index + 1} has no pose.";
            if (!double.IsFinite(key.Time) || key.Time < 0 || key.Time > script.Duration + 1e-6) return $"Key {index + 1} is outside the motion's {script.Duration} seconds.";
            if (index > 0 && key.Time <= script.Keys[index - 1].Time) return $"Key {index + 1} must come after the key before it.";
            if (key.Ease is not null && !Eases.Contains(key.Ease)) return $"Key {index + 1} eases \"{key.Ease}\". Choose {string.Join(", ", Eases)}.";
            if (Problem(key.Pose) is { } wrong) return $"Key {index + 1}: {wrong}";
        }
        return null;
    }

    public static string? Problem(CharacterPose pose)
    {
        static string? Triple(double[]? value, string name, double most) =>
            value is null ? null
            : value.Length != 3 ? $"{name} takes three numbers."
            : value.Any(part => !double.IsFinite(part) || Math.Abs(part) > most) ? $"{name}'s numbers must be between -{most} and {most}." : null;
        static string? One(double? value, string name, double least, double most) =>
            value is { } part && (!double.IsFinite(part) || part < least || part > most) ? $"{name} must be between {least} and {most}." : null;
        static string? Aim(double[]? value, string name) =>
            Triple(value, name, 10) ?? (value is not null && value.Sum(part => part * part) < 1e-8 ? $"{name} is a direction, so it cannot be all zeros." : null);
        static string? Arm(CharacterArmPose? arm, string side) => arm is null ? null
            : arm.Hand is not null && (arm.Upper is not null || arm.Fore is not null) ? $"The {side} arm has a hand to place and directions to point; give one or the other."
            : Aim(arm.Upper, $"{side} upper arm") ?? Aim(arm.Fore, $"{side} forearm") ?? Triple(arm.Hand, $"{side} hand", 3) ?? One(arm.Curl, $"{side} hand curl", -0.3, 1.2);
        static string? Leg(CharacterLegPose? leg, string side) => leg is null ? null
            : leg.Foot is not null && (leg.Thigh is not null || leg.Shin is not null) ? $"The {side} leg has a foot to place and directions to point; give one or the other."
            : Triple(leg.Foot, $"{side} foot", Farthest) ?? Aim(leg.Thigh, $"{side} thigh") ?? Aim(leg.Shin, $"{side} shin")
                ?? One(leg.Pitch, $"{side} foot pitch", -90, 60) ?? One(leg.KneeOut, $"{side} knee", -60, 90);
        return Triple(pose.Hips, "Hips", Farthest) ?? Triple(pose.HipsTurn, "Hips turn", 360) ?? Triple(pose.Spine, "Spine", 120) ?? Triple(pose.Head, "Head", 120)
            ?? Arm(pose.LeftArm, "left") ?? Arm(pose.RightArm, "right") ?? Leg(pose.LeftLeg, "left") ?? Leg(pose.RightLeg, "right");
    }

    public static float Eased(string? ease, float t) => ease switch
    {
        "linear" => t,
        "in" => t * t,
        "out" => 1 - (1 - t) * (1 - t),
        "hold" => t >= 1 ? 1 : 0,
        _ => t * t * (3 - 2 * t),
    };
}

/// <summary>A motion worked out frame by frame, ready to draw, measure or play.</summary>
/// <summary>Something a pose could not do, and the moment it fell shortest; with no moment, a remark about the whole motion.</summary>
internal readonly record struct TimedNote(double? Time, string Text);

internal sealed record BakedMotion(string Name, double FramesPerSecond, double Duration, bool Loop, BodyFrame[] Frames, TimedNote[] Notes)
{
    public int FrameAt(double seconds) => Math.Clamp((int)Math.Round(seconds * FramesPerSecond, MidpointRounding.AwayFromZero), 0, Frames.Length - 1);

    public const double Rate = 30;
    private const int MaxFrames = 1200;

    public static BakedMotion Of(CharacterBody body, CharacterMotionScript script)
    {
        var notes = new List<TimedNote>();
        var said = new List<string>();
        void Note(double time) { notes.AddRange(said.Select(text => new TimedNote(time, text))); said.Clear(); }
        var keys = script.Keys.Select(key =>
        {
            var made = new Key(key.Time, key.Ease, body.Resolve(key.Pose, said));
            Note(key.Time);
            return made;
        }).ToArray();
        var count = Math.Max(1, (int)Math.Round(script.Duration * Rate) + 1);
        var frames = new BodyFrame[count];
        for (var index = 0; index < count; index++)
        {
            body.Take(At(keys, index / Rate), said);
            Note(index / Rate);
            frames[index] = body.Capture();
        }
        return new BakedMotion(script.Name is { Length: > 0 } name ? name : "Motion", Rate, (count - 1) / Rate, script.Loop, frames, Few(notes));
    }

    /// <summary>
    /// Where the character has got to on the ground at each frame, along the way
    /// it goes; or nothing, for a motion that stays about where it stands. A
    /// lunge is not a journey, so less than a leg's length does not count.
    /// </summary>
    public Vector3[]? Journey(CharacterBody body)
    {
        var hips = body.Map["hips"];
        var rest = body.Rest(hips);
        var path = Frames.Select(frame => { body.Show(frame); return (body.At(hips) - rest) with { Y = 0 }; }).ToArray();
        body.Reset();
        var farthest = path.MaxBy(place => place.Length());
        if (farthest.Length() < body.LegLength) return null;
        var way = Vector3.Normalize(farthest);
        return [.. path.Select(place => way * Vector3.Dot(place, way))];
    }

    private readonly record struct Key(double Time, string? Ease, ResolvedPose Pose);

    private static Key[] Keys(CharacterBody body, CharacterMotionScript script) =>
        [.. script.Keys.Select(key => new Key(key.Time, key.Ease, body.Resolve(key.Pose)))];

    private static ResolvedPose At(Key[] keys, double time)
    {
        var next = Array.FindIndex(keys, key => key.Time > time + 1e-6);
        if (next == 0) return keys[0].Pose;
        if (next < 0) return keys[^1].Pose;
        var (before, after) = (keys[next - 1], keys[next]);
        return CharacterBody.Blend(before.Pose, after.Pose, CharacterMotions.Eased(before.Ease, (float)((time - before.Time) / (after.Time - before.Time))));
    }

    /// <summary>A script's pose at one moment, in words that can be changed. On a key it is that key, exactly as it was written.</summary>
    public static CharacterPose Words(CharacterBody body, CharacterMotionScript script, double time) =>
        script.Keys.FirstOrDefault(key => Math.Abs(key.Time - time) < 0.5 / Rate)?.Pose ?? body.Words(At(Keys(body, script), time));

    /// <summary>A clip from the model's own file, sampled by the same rules the scene plays it with.</summary>
    public static BakedMotion Of(SkinnedModel model, GlbClipSummary clip)
    {
        var rate = Math.Min(Rate, (MaxFrames - 1) / Math.Max(clip.Duration, 1e-6));
        var count = Math.Max(1, (int)Math.Round(clip.Duration * rate) + 1);
        // A mesh may carry a bone's name, and the clip means the bone.
        var bones = model.Joints.ToHashSet();
        var named = model.Nodes.GroupBy(node => node.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(node => bones.Contains(node.Index)).First().Index, StringComparer.Ordinal);
        var channels = clip.Channels.Where(channel => named.ContainsKey(channel.Bone)).Select(channel => (Node: named[channel.Bone], Channel: channel)).ToArray();
        var frames = new BodyFrame[count];
        Parallel.For(0, count, index =>
        {
            var frame = new BodyFrame([.. model.Nodes.Select(x => x.Translation)], [.. model.Nodes.Select(x => x.Rotation)], [.. model.Nodes.Select(x => x.Scale)]);
            foreach (var (node, channel) in channels)
            {
                if (ClipSampler.ValueAt(channel, Math.Min(index / rate, clip.Duration)) is not { } value) continue;
                if (channel.Path == "rotation") frame.Rotations[node] = Quaternion.Normalize(new Quaternion((float)value[0], (float)value[1], (float)value[2], (float)value[3]));
                else if (channel.Path == "translation") frame.Translations[node] = new Vector3((float)value[0], (float)value[1], (float)value[2]);
                else frame.Scales[node] = new Vector3((float)value[0], (float)value[1], (float)value[2]);
            }
            frames[index] = frame;
        });
        TimedNote[] notes = rate < Rate ? [new(null, $"This clip is long, so it is looked at {rate:0.#} times a second rather than 30.")] : [];
        return new BakedMotion(clip.Name, rate, clip.Duration, false, frames, notes);
    }

    /// <summary>The same complaint on every frame is one complaint; the numbers in it differ, so the worst is kept.</summary>
    private static TimedNote[] Few(List<TimedNote> notes) =>
        [.. notes.GroupBy(note => new string([.. note.Text.Where(letter => !char.IsAsciiDigit(letter) && letter != '.')])).Select(group => group.OrderByDescending(note => note.Text.Length).ThenByDescending(note => note.Text, StringComparer.Ordinal).First()).Take(8)];
}
