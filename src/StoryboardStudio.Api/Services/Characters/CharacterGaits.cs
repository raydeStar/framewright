using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// A walk, a jog, and getting into and out of them, for any humanoid.
///
/// They cover ground: a foot that is down stays exactly where it landed while
/// the body passes over it, so nothing slides at any speed. A scene's Root
/// motion setting then decides whether the character travels or stays on its mark.
///
/// The curves are adapted from Gait Motion (MIT, see THIRD_PARTY_NOTICES.md):
/// its joint angles were restated as where a foot goes in leg lengths, so they
/// fit any proportions. Its jog did not keep a planted foot at one speed; here
/// every step is placed on the floor first and the leg is solved to reach it.
/// The start and the stop are Framewright's own.
/// </summary>
internal static class CharacterGaits
{
    private const double Rate = 30;
    /// <summary>Frames in one cycle, left foot to left foot. The left foot lands on a whole number of cycles, the right on a half.</summary>
    private const int WalkFrames = 32, JogFrames = 20;
    /// <summary>How far one cycle carries the body, in leg lengths.</summary>
    private const double WalkStride = 1.46, JogStride = 2.1;
    /// <summary>How much of a cycle each foot is down. A jog leaves the ground twice in every one.</summary>
    private const double WalkStance = 19 / 32d, JogStance = 7 / 20d;
    /// <summary>How far ahead of the hips a foot lands, as a share of the stride.</summary>
    private const double WalkAhead = 0.25, JogAhead = 0.128;
    /// <summary>How far behind the hips a foot may be when it leaves the floor, in leg lengths.</summary>
    private const double MostBehind = 0.53;
    /// <summary>Halfway through a step the body is over its foot, which is where standing still joins a walk.</summary>
    private const double Passing = 0.25;

    // A foot from landing to leaving, by share of that time: toes up (+) or heel up (-) in degrees.
    private static readonly Curve WalkLanding = new((0, 17), (0.168, 0)), JogLanding = new((0, 6), (0.229, 0));
    private static readonly Curve WalkPush = new((0.45, 0), (0.79, -9), (0.842, -14), (1, -44)), JogPush = new((0.35, 0), (0.686, -16), (1, -44));
    // A foot from leaving to landing: how far along it is, how high, and its pitch.
    private static readonly Curve WalkAlong = new((0, 0), (0.237, 0.187), (0.458, 0.473), (0.705, 0.84), (0.902, 0.985), (1, 1));
    private static readonly Curve WalkLift = new(true, (0, 0), (0.08, 0.036), (0.237, 0.068), (0.458, 0.054), (0.705, 0.047), (0.902, 0.041), (1, 0));
    private static readonly Curve WalkPitch = new((0, -44), (0.237, -42), (0.458, -22), (0.705, 10), (0.902, 19), (1, 17));
    private static readonly Curve JogAlong = new((0, 0), (0.123, 0.01), (0.231, 0.096), (0.462, 0.355), (0.615, 0.623), (0.785, 0.894), (0.908, 0.966), (1, 1));
    private static readonly Curve JogLift = new(true, (0, 0), (0.123, 0.14), (0.231, 0.217), (0.462, 0.209), (0.615, 0.115), (0.785, 0.092), (0.908, 0.045), (1, 0));
    private static readonly Curve JogPitch = new((0, -44), (0.123, -58), (0.462, -62), (0.615, -32), (0.785, 5), (0.908, 10), (1, 6));
    /// <summary>The hips over one step of a jog: lowest as the foot takes the weight, highest in the air.</summary>
    private static readonly Curve JogHips = new((0, -0.05), (0.1, -0.056), (0.2, -0.072), (0.3, -0.078), (0.4, -0.066), (0.5, -0.048), (0.6, -0.026), (0.7, -0.008), (0.8, 0.002), (0.9, -0.017), (1, -0.05));

    /// <summary>One foot on the floor: when it lands and leaves, where, and how much of a jog that step is.</summary>
    private sealed record Contact(int Down, int Up, double At, double Jog);

    /// <summary>What a whole motion is made of, by frame or by phase in cycles.</summary>
    private sealed record Course(int Frames, Func<double, double> Phase)
    {
        public Func<double, double> Stride { get; init; } = _ => WalkStride;
        /// <summary>How much of a jog the arms and chest are in, and the legs and hips: the arms change first.</summary>
        public Func<double, double> Upper { get; init; } = _ => 0;
        public Func<double, double> Lower { get; init; } = _ => 0;
        /// <summary>From standing still (0) to walking (1), by frame.</summary>
        public Func<double, double> Moving { get; init; } = _ => 1;
        /// <summary>Weight over the standing foot, by frame.</summary>
        public Func<double, double> Sway { get; init; } = _ => 1;
        /// <summary>Extra lean in degrees, by frame: forward to speed up, back to slow down.</summary>
        public Func<double, double> Lean { get; init; } = _ => 0;
    }

    public static CharacterMotionScript Walk() => Steady("Walk", WalkFrames, 0);
    public static CharacterMotionScript Jog() => Steady("Jog", JogFrames, 1);

    private static CharacterMotionScript Steady(string name, int frames, double jog)
    {
        var course = new Course(frames, frame => frame / frames) { Stride = _ => jog > 0 ? JogStride : WalkStride, Upper = _ => jog, Lower = _ => jog };
        return Script(name, true, course, Steps(course, 0, -2, 2), Steps(course, 0.5, -2, 2));
    }

    /// <summary>Weight onto the left foot, the right foot first, and one whole cycle at a full walk.</summary>
    public static CharacterMotionScript Start()
    {
        const int Shift = 8, Gather = 24;
        const double Gained = Gather / 2d / WalkFrames;
        var full = Shift + Gather + (int)Math.Round((1 - Passing - Gained) * WalkFrames);
        var course = new Course(full + WalkFrames, frame => frame <= Shift ? Passing
            : frame < Shift + Gather ? Passing + 2 * Gained * Gathered((frame - Shift) / Gather)
            : 1 + (frame - full) / WalkFrames)
        {
            // The first step is a short one.
            Stride = phase => WalkStride * Mix(0.7, 1, Smooth(phase, Passing, 0.75)),
            Moving = frame => Smooth(frame, 1, Shift + 14),
            Sway = frame => Smooth(frame, 0, Shift + 5),
            Lean = frame => 3 * Bump(frame, Shift - 4, Shift + Gather),
        };
        Contact[] left = [new(-1000, FrameAt(course, WalkStance), 0, 0), .. Steps(course, 0, 1, 3)];
        Contact[] right = [new(-1000, Shift + 6, 0, 0), .. Steps(course, 0.5, 0, 3)];
        return Script("Start walking", false, course, left, right);
    }

    /// <summary>A whole cycle at a full walk, one step that slows, and the right foot brought up beside the left.</summary>
    public static CharacterMotionScript Stop()
    {
        const int Gather = 26, Settle = 14, Last = 2;
        const double Gained = Gather / 2d / WalkFrames;
        var slowing = (int)Math.Round((Last + Passing - Gained) * WalkFrames);
        var still = slowing + Gather;
        var course = new Course(still + Settle, frame => frame <= slowing ? frame / WalkFrames
            : frame < still ? Last + Passing - 2 * Gained * Gathered((still - frame) / Gather)
            : Last + Passing)
        {
            Stride = phase => WalkStride * Mix(1, 0.85, Smooth(phase, Last - 0.5, Last)),
            Moving = frame => 1 - Smooth(frame, slowing + 4, still + Settle - 2),
            Sway = frame => 1 - Smooth(frame, still - 4, still + Settle),
            Lean = frame => -2.5 * Bump(frame, slowing - 2, still + 4),
        };
        var stood = Distance(course, still);
        Contact[] left = [.. Steps(course, 0, -2, Last - 1), new(FrameAt(course, Last), 1000, stood, 0)];
        Contact[] right = [.. Steps(course, 0.5, -2, Last - 1), new(still + 2, 1000, stood, 0)];
        return Script("Stop walking", false, course, left, right);
    }

    public static CharacterMotionScript WalkToJog() => Change("Walk to jog", true);
    public static CharacterMotionScript JogToWalk() => Change("Jog to walk", false);

    /// <summary>One gait, one cycle in which the pace, the arms and then the legs change over, and the other gait. Both ends join the loops.</summary>
    private static CharacterMotionScript Change(string name, bool faster)
    {
        const double From = 1.25;
        const int Cycles = 4;
        var (before, after) = faster ? (WalkFrames, JogFrames) : (JogFrames, WalkFrames);
        double Time(double phase) => phase <= From ? phase * before
            : phase < From + 1 ? From * before + before * (phase - From) + (after - before) * Gathered(phase - From)
            : (From + (before + after) / 2d / before) * before + (phase - From - 1) * after;
        double Weight(double phase, double start, double end) => Smooth(phase, start, end) is var done && faster ? done : 1 - done;
        var frames = (int)Math.Round(Time(Cycles));
        var course = new Course(frames, frame => Inverse(Time, frame, -3, Cycles + 3))
        {
            Stride = phase => Mix(WalkStride, JogStride, Weight(phase, From, From + 1)),
            Upper = phase => Weight(phase, From + 0.04, From + 0.73),
            Lower = phase => Weight(phase, From + 0.34, From + 0.598),
            Lean = frame => (faster ? 3 : -2.5) * Bump(frame, Time(From) - 4, Time(From + 1) + 4),
        };
        return Script(name, false, course, Steps(course, 0, -2, Cycles + 1), Steps(course, 0.5, -2, Cycles + 1));
    }

    /// <summary>Where one foot lands, cycle after cycle.</summary>
    private static Contact[] Steps(Course course, double offset, int first, int last) => [.. Enumerable.Range(first, last - first + 1).Select(cycle =>
    {
        var phase = cycle + offset;
        // A step that lands walking and leaves jogging is the push the jog starts from.
        // One that lands jogging is pushed off as a jog, whatever comes after it.
        var landing = course.Lower(phase);
        var leaving = Math.Max(landing, course.Lower(phase + 0.25));
        var down = FrameAt(course, phase);
        // However fast it is going, a walking foot reaches no further forward than a walk does.
        var ahead = Mix(WalkAhead * Math.Min(course.Stride(phase), WalkStride), JogAhead * course.Stride(phase), (landing + leaving) / 2);
        var at = Distance(course, down) + ahead;
        var up = FrameAt(course, phase + Mix(WalkStance, JogStance, leaving));
        // Speeding up mid-step would leave the foot further behind than the leg is long.
        while (up > down + 2 && Distance(course, up) - at > MostBehind) up--;
        return new Contact(down, up, at, leaving);
    })];

    private static CharacterMotionScript Script(string name, bool loop, Course course, Contact[] left, Contact[] right)
    {
        // A foot lands and leaves on a key, so no blend between keys drags it while it is down.
        var marks = left.Concat(right).SelectMany(contact => new[] { contact.Down, contact.Up })
            .Where(frame => frame > 0 && frame < course.Frames).Append(0).Append(course.Frames).Distinct().Order().ToArray();
        var frames = marks.Zip(marks.Skip(1)).SelectMany(pair =>
        {
            var parts = (pair.Second - pair.First + 1) / 2;
            return Enumerable.Range(0, parts).Select(part => pair.First + (int)Math.Round((pair.Second - pair.First) * part / (double)parts));
        }).Append(course.Frames);
        return new(name, course.Frames / Rate, loop, [.. frames.Select(frame => new CharacterMotionKey(frame / Rate, Pose(course, frame, left, right), "linear"))]);
    }

    private static CharacterPose Pose(Course course, int frame, Contact[] left, Contact[] right)
    {
        var phase = course.Phase(frame);
        var (upper, lower, moving) = (course.Upper(phase), course.Lower(phase), course.Moving(frame));
        var turn = 2 * Math.PI * phase;
        var step = phase * 2 - Math.Floor(phase * 2);
        var height = Mix(-0.038 - 0.015 * Math.Cos(2 * turn - 0.13), JogHips.At(step), lower);
        var hipsTurn = -Mix(4.8, 6.3, lower) * Math.Cos(turn + 0.2);
        var chestTurn = Mix(4.3, 7.2, upper) * Math.Cos(turn - 0.25);
        // The side whose foot is in the air hangs a little lower, and the back takes that out again.
        var tilt = -3.2 * Math.Sin(turn + 0.45);
        var lean = Mix(3, 7.5, upper) * moving + course.Lean(frame);

        CharacterArmPose Arm(double own)
        {
            var back = Math.Cos(2 * Math.PI * own - 0.19);
            var swing = Mix(5 + 16 * back, 13 + 31 * back, upper) * moving;
            var bend = Mix(20 - 10 * Math.Cos(2 * Math.PI * own - 0.52), 82 - 16 * Math.Cos(2 * Math.PI * own - 0.61), upper);
            bend = Mix(9, bend, moving);
            // A jogging fist comes in towards the middle rather than straight ahead.
            return new(Along(-swing, Mix(9, 11, moving)), Along(bend - swing, Mix(4.6, Mix(6, -14, upper), moving)), Curl: Round(Mix(0.15, Mix(0.25, 0.6, upper), moving)));
        }
        return new CharacterPose(
            Hips: [Round(0.03 * course.Sway(frame) * Mix(1, 0.55, lower) * Math.Sin(turn + 0.35)), Round(height * moving), Round(Distance(course, frame))],
            HipsTurn: [Round(0.4 * lean), Round(hipsTurn * moving), Round(tilt * moving)],
            Spine: [Round(0.6 * lean), Round((chestTurn - hipsTurn) * moving), Round(-tilt * moving)],
            Head: [Round(-0.7 * lean), Round(-0.86 * chestTurn * moving), 0],
            LeftArm: Arm(phase), RightArm: Arm(phase + 0.5),
            LeftLeg: Foot(frame, left), RightLeg: Foot(frame, right));
    }

    private static CharacterLegPose Foot(int frame, Contact[] contacts)
    {
        var on = Array.FindLastIndex(contacts, contact => contact.Down <= frame);
        var here = contacts[on];
        var next = on + 1 < contacts.Length ? contacts[on + 1] : null;
        // A shorter step lifts and tips the foot less.
        double Size(int from) => from < 0 || from + 1 >= contacts.Length ? 0
            : Math.Sqrt(Math.Clamp((contacts[from + 1].At - contacts[from].At) / Mix(WalkStride, JogStride, contacts[from + 1].Jog), 0, 1));
        double Out(double jog) => -Mix(0.015, 0.045, jog);
        if (frame <= here.Up || next is null)
        {
            var usual = Mix(WalkStance * WalkFrames, JogStance * JogFrames, here.Jog);
            // A foot that has been standing, or stays, takes the usual time over its landing and its push.
            var length = Math.Min(here.Up - here.Down, usual);
            var landing = Mix(WalkLanding.At((frame - here.Down) / length), JogLanding.At((frame - here.Down) / length), here.Jog) * Size(on - 1);
            var push = next is null ? 0 : Mix(WalkPush.At(1 - (here.Up - frame) / length), JogPush.At(1 - (here.Up - frame) / length), here.Jog) * Size(on);
            // Standing feet are where the character stands; walking feet land a little nearer the middle.
            var still = here.Down < -500 || here.Up > 500;
            return new([still ? 0 : Out(here.Jog), 0, Round(here.At)], Pitch: Round(landing + push));
        }
        var along = (frame - here.Up) / (double)(next.Down - here.Up);
        var (jog, size) = (Mix(here.Jog, next.Jog, along), Size(on));
        double From(Curve walk, Curve jogging) => Mix(walk.At(along), jogging.At(along), jog);
        var (left, lands) = (here.Down < -500 ? 0 : Out(here.Jog), next.Up > 500 ? 0 : Out(next.Jog));
        var done = From(WalkAlong, JogAlong);
        return new([Round(Mix(left, lands, done)), Round(From(WalkLift, JogLift) * Math.Sqrt(size)), Round(Mix(here.At, next.At, done))], Pitch: Round(From(WalkPitch, JogPitch) * size));
    }

    // ---- arithmetic ----

    /// <summary>How far the body has gone by a frame: every bit of a cycle carries it that much of the stride it has there.</summary>
    private static double Distance(Course course, double frame)
    {
        const int Parts = 400;
        var (from, to) = (course.Phase(0), course.Phase(frame));
        var sum = 0d;
        for (var part = 0; part < Parts; part++) sum += course.Stride(from + (to - from) * (part + 0.5) / Parts);
        return sum / Parts * (to - from);
    }

    private static int FrameAt(Course course, double phase) => (int)Math.Round(Inverse(course.Phase, phase, -200, course.Frames + 200), MidpointRounding.AwayFromZero);

    /// <summary>Where a rising function reaches a value.</summary>
    private static double Inverse(Func<double, double> rising, double value, double low, double high)
    {
        for (var pass = 0; pass < 60; pass++)
        {
            var middle = (low + high) / 2;
            if (rising(middle) < value) low = middle; else high = middle;
        }
        return (low + high) / 2;
    }

    /// <summary>What a speed that rises smoothly from nothing to one has covered: a half, by the end.</summary>
    private static double Gathered(double x) => x * x * x - 0.5 * x * x * x * x;
    private static double Mix(double a, double b, double share) => a + (b - a) * share;
    private static double Smooth(double value, double from, double to) => Math.Clamp((value - from) / (to - from), 0, 1) is var x ? x * x * (3 - 2 * x) : 0;
    private static double Bump(double value, double from, double to) => Math.Sin(Math.PI * Math.Clamp((value - from) / (to - from), 0, 1)) is var x ? x * x : 0;
    private static double Round(double value) => Math.Round(value, 4);

    /// <summary>A limb hanging down, swung forward and out by degrees.</summary>
    private static double[] Along(double forward, double outward)
    {
        var (f, o) = (forward * Math.PI / 180, outward * Math.PI / 180);
        return [Round(Math.Sin(o)), Round(-Math.Cos(o) * Math.Cos(f)), Round(Math.Cos(o) * Math.Sin(f))];
    }

    /// <summary>A smooth line through points that never overshoots them: flat where it turns, and flat past either end.</summary>
    private sealed class Curve
    {
        private readonly (double X, double Y)[] points;
        private readonly double[] slopes;

        public Curve(params (double X, double Y)[] points) : this(false, points) { }

        /// <param name="clears">Goes straight up from its first point and straight down onto its last, rather than skimming at either end.</param>
        public Curve(bool clears, params (double X, double Y)[] points)
        {
            this.points = points;
            slopes = new double[points.Length];
            double Rise(int k) => (points[k + 1].Y - points[k].Y) / (points[k + 1].X - points[k].X);
            for (var k = 1; k + 1 < points.Length; k++)
            {
                var (before, after) = (Rise(k - 1), Rise(k));
                if (before * after > 0) slopes[k] = 2 * before * after / (before + after);
            }
            if (clears) (slopes[0], slopes[^1]) = (Rise(0), Rise(points.Length - 2));
        }

        public double At(double x)
        {
            if (x <= points[0].X) return points[0].Y;
            if (x >= points[^1].X) return points[^1].Y;
            var k = Array.FindLastIndex(points, point => point.X <= x);
            var width = points[k + 1].X - points[k].X;
            var t = (x - points[k].X) / width;
            var (t2, t3) = (t * t, t * t * t);
            return (2 * t3 - 3 * t2 + 1) * points[k].Y + (t3 - 2 * t2 + t) * width * slopes[k]
                + (3 * t2 - 2 * t3) * points[k + 1].Y + (t3 - t2) * width * slopes[k + 1];
        }
    }
}
