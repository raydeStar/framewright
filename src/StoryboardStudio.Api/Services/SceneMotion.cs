namespace StoryboardStudio.Api.Services;

/// <summary>
/// Where a clip puts a scene object at one scene time: the arithmetic that the
/// browser's <c>sceneMotion.ts</c> repeats line for line, and that
/// <c>fixtures/motion/scene-motion.golden.json</c> holds both of them to.
///
/// A binding carries the version of these rules it was saved under, so a scene
/// keeps playing the way it was drawn when it was approved:
///
/// <list type="bullet">
/// <item>Version 1 is every binding saved before scene motion existed. The
/// clip's root translation stays inside the pose exactly as the clip keys it,
/// and the object stays where it was saved, whether the binding says Hold or
/// Offset. That is how the viewport drew and captured those stills and takes.</item>
/// <item>Version 2 is scene motion. The root's ground-plane travel is measured
/// from the trim-in and taken out of the pose; its height stays in the pose. In
/// place (Hold) drops that travel, so the character stays on its mark.
/// Advancing (Offset) moves the object by it, turned and scaled by the object
/// once, and a moving loop adds one cycle's travel for every cycle played.</item>
/// </list>
///
/// The clock is the same for both versions. A loop's exact seam starts the next
/// cycle; a clip that does not loop answers its last instant and then either
/// holds its end (the scene's evaluation, which fills the gap when a shortened
/// clip sits inside a longer shot) or is refused (a strict sample, which keeps
/// the raw API's range error).
/// </summary>
public static class SceneMotion
{
    public const int LegacyVersion = 1;
    public const int CurrentVersion = 2;
    // Version 3 carries actor translation on every parentless joint of a skin.
    public const int SharedTravelVersion = 3;

    public const string Playing = "Playing";
    public const string Looping = "Looping";
    public const string Holding = "Holding";

    /// <summary>A strict sample refuses a time past a clip that does not loop; the scene's evaluation holds its end.</summary>
    public enum Mode { Strict, Scene }

    public sealed record Clock(bool Ok, string? Error, double ClipTime, long Cycle, string Phase);

    /// <summary>
    /// Where a binding is inside its clip at a scene time. The remainder is the
    /// truncating one (C# and JavaScript <c>%</c>, C's <c>fmod</c>) in both
    /// languages and the cycle is rounded from it, so the two never disagree
    /// about which side of a seam a time falls on.
    /// </summary>
    public static Clock ClockAt(double start, double end, double speed, bool loop, double time, Mode mode)
    {
        if (!double.IsFinite(time) || time < 0) return Refused("A sample time must be zero or more.");
        var span = end - start;
        if (!double.IsFinite(span) || span <= 0) return Refused("A clip trim must end after it starts.");
        var rate = double.IsFinite(speed) && speed > 0 ? speed : 1;
        var elapsed = time * rate;
        if (loop)
        {
            var within = elapsed % span;
            var cycle = (long)Math.Round((elapsed - within) / span);
            return new Clock(true, null, start + within, cycle, cycle == 0 ? Playing : Looping);
        }
        if (elapsed <= span) return new Clock(true, null, start + elapsed, 0, Playing);
        if (mode == Mode.Strict)
            return Refused($"This object's clip runs for {Math.Round(span / rate, 4)} seconds at its own speed.");
        return new Clock(true, null, end, 0, Holding);
    }

    /// <summary>
    /// The root bone's translation inside the pose, and the offset the object
    /// takes on, both in the skeleton's own space (Y up) before the object turns
    /// or scales them.
    /// </summary>
    public sealed record Root(double[] Pose, double[] Offset);

    public static Root RootAt(
        GlbClipChannel? translation, IReadOnlyList<double> rest,
        double start, double end, Clock clock, int motionVersion, bool advancing)
    {
        double[] At(double time) => translation is not null && ClipSampler.ValueAt(translation, time) is { Length: >= 3 } value
            ? value
            : [rest[0], rest[1], rest[2]];

        var now = At(clock.ClipTime);
        if (motionVersion < CurrentVersion) return new Root([now[0], now[1], now[2]], [0, 0, 0]);

        // The pelvis keeps its height and its rest ground position; its ground
        // travel never stays in the pose.
        double[] pose = [rest[0], now[1], rest[2]];
        if (!advancing) return new Root(pose, [0, 0, 0]);

        var origin = At(start);
        var finish = At(end);
        var cycleX = finish[0] - origin[0];
        var cycleZ = finish[2] - origin[2];
        return new Root(pose, [
            clock.Cycle * cycleX + (now[0] - origin[0]),
            0,
            clock.Cycle * cycleZ + (now[2] - origin[2])]);
    }

    /// <summary>
    /// A point in an object's own space, placed in the scene: scaled by the
    /// object, turned by its XYZ Euler rotation (three.js's default), then moved.
    /// </summary>
    public static double[] Place(IReadOnlyList<double> position, IReadOnlyList<double> rotation, IReadOnlyList<double> scale, IReadOnlyList<double> local)
    {
        var world = SceneFraming.ToWorld(new SceneFraming.Vector(local[0], local[1], local[2]), position, rotation, scale);
        return [world.X, world.Y, world.Z];
    }

    /// <summary>One clip binding's settings, as the evaluation needs them.</summary>
    public sealed record Binding(double Start, double End, double Speed, bool Loop, bool Advancing, int MotionVersion);

    public sealed record Evaluation(
        bool Ok, string? Error, Clock Clock,
        double[] ObjectPosition, double[] RootOffset,
        RigPoseCalculator.JointPlacement[] Joints, double[][] WorldJoints);

    /// <summary>
    /// A character's whole pose and place at one scene time: the clock, the root,
    /// every joint in the skeleton's own space, and the same joints in the scene.
    /// </summary>
    public static Evaluation Evaluate(
        GlbRigProfile rig, GlbClipSummary clip, Binding binding,
        IReadOnlyList<double> position, IReadOnlyList<double> rotation, IReadOnlyList<double> scale,
        double time, Mode mode)
    {
        var clock = ClockAt(binding.Start, binding.End, binding.Speed, binding.Loop, time, mode);
        if (!clock.Ok) return Failed(clock.Error!, clock);
        if (!rig.HasSkeleton || rig.Bones.Length == 0) return Failed("This model has no skeleton to animate.", clock);

        var root = rig.Bones.OrderBy(bone => bone.Depth).First();
        var channel = clip.Channels.FirstOrDefault(candidate => candidate.Bone == root.Name && candidate.Path == "translation");
        var placed = RootAt(channel, root.RestTranslation, binding.Start, binding.End, clock, binding.MotionVersion, binding.Advancing);

        // Remove the sampled ground displacement, never the accumulated loop
        // offset. A trim changes where the actor starts, not the shape of the pose.
        double[]? shared = null;
        if (binding.MotionVersion == SharedTravelVersion && channel is not null
            && ClipSampler.ValueAt(channel, clock.ClipTime) is { Length: >= 3 } now)
            shared = [now[0] - placed.Pose[0], 0, now[2] - placed.Pose[2]];
        var sampled = ClipSampler.Sample(rig, clip, clock.ClipTime, placed.Pose, shared);
        if (!sampled.Ok) return Failed(sampled.Error!, clock);

        var objectPosition = Place(position, rotation, scale, placed.Offset);
        double[] rootOffset = [
            Round(objectPosition[0] - position[0]), Round(objectPosition[1] - position[1]), Round(objectPosition[2] - position[2])];
        var world = sampled.Joints
            .Select(joint => Place(position, rotation, scale, [
                joint.Position[0] + placed.Offset[0], joint.Position[1] + placed.Offset[1], joint.Position[2] + placed.Offset[2]]))
            .Select(point => new[] { Round(point[0]), Round(point[1]), Round(point[2]) })
            .ToArray();
        return new Evaluation(true, null, clock,
            [Round(objectPosition[0]), Round(objectPosition[1]), Round(objectPosition[2])], rootOffset,
            sampled.Joints, world);
    }

    private static Evaluation Failed(string error, Clock clock) => new(false, error, clock, [0, 0, 0], [0, 0, 0], [], []);

    private static Clock Refused(string error) => new(false, error, 0, 0, Playing);

    private static double Round(double value) => Math.Round(value, 4);
}
