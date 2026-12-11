namespace StoryboardStudio.Api.Services;

/// <summary>
/// A door on its hinge, a lantern on its hook: one rigid part turning about a
/// declared pivot, with no skeleton anywhere near it.
///
/// The pivot and the axis are the object's own: the pivot is a point in its
/// local space, before its scale, and the axis is one of its own X, Y, or Z.
/// So a door hinged at its own edge stays hinged there however it was placed,
/// turned, or scaled, and that edge stays put while the rest swings around it.
/// Like every other sampler here, this is pure arithmetic: it stores nothing,
/// and a static prop with no declared motion is never touched by it.
///
/// The viewport's rigidMotion.ts is the same arithmetic, step for step, and
/// fixtures/rigid-motion/cases.json holds both sides to the same numbers.
/// </summary>
public static class RigidMotionSampler
{
    public const double MaxSeconds = 600;
    public static readonly string[] Axes = ["X", "Y", "Z"];

    public sealed record Motion(double[] Pivot, string Axis, double FromRadians, double ToRadians, double Seconds, bool PingPong);

    public sealed record SampleResult(bool Ok, string? Error, double[] Position, double[] Rotation, double Angle);

    /// <summary>
    /// Where the part sits at one time, given where the artist placed it.
    /// The declared pivot is the one point the motion leaves exactly where it is.
    /// </summary>
    public static SampleResult Sample(Motion motion, double[] position, double[] rotation, double[] scale, double time)
    {
        if (Validate(motion) is { } error) return new SampleResult(false, error, [], [], 0);
        if (!double.IsFinite(time) || time < 0 || time > motion.Seconds)
            return new SampleResult(false, $"A sample time must be between 0 and {motion.Seconds} seconds.", [], [], 0);
        if (position is not { Length: 3 } || rotation is not { Length: 3 } || scale is not { Length: 3 })
            return new SampleResult(false, "This object has no three-axis placement to move from.", [], [], 0);

        var ratio = time / motion.Seconds;
        // Ping-pong runs out and back inside the same duration, so a lantern
        // swings rather than snapping back to where it started.
        if (motion.PingPong) ratio = ratio <= 0.5 ? ratio * 2 : (1 - ratio) * 2;
        var angle = motion.FromRadians + (motion.ToRadians - motion.FromRadians) * ratio;
        var index = motion.Axis switch { "X" => 0, "Y" => 1, _ => 2 };

        var placed = EulerMatrix(rotation);
        var swing = AxisTurn(index, angle);
        // The hinge as the object holds it: scaled, not yet turned.
        double[] hinge = [motion.Pivot[0] * scale[0], motion.Pivot[1] * scale[1], motion.Pivot[2] * scale[2]];
        // Turning about the hinge is a turn about the object's origin plus the
        // offset that puts the hinge back where it was, carried into the scene
        // by the object's own turn.
        var swungHinge = Apply(swing, hinge);
        var offset = Apply(placed, [hinge[0] - swungHinge[0], hinge[1] - swungHinge[1], hinge[2] - swungHinge[2]]);
        double[] moved = [position[0] + offset[0], position[1] + offset[1], position[2] + offset[2]];
        if (moved.Any(value => !double.IsFinite(value)))
            return new SampleResult(false, "This motion puts the object somewhere that is not a finite position.", [], [], 0);

        double[] naive = [rotation[0], rotation[1], rotation[2]];
        naive[index] += angle;
        var turned = NearestEuler(Multiply(placed, swing), naive);

        return new SampleResult(true, null, Round(moved), Round(turned), Math.Round(angle, 4));
    }

    public static string? Validate(Motion motion)
    {
        if (motion.Pivot is not { Length: 3 } || motion.Pivot.Any(value => !double.IsFinite(value) || Math.Abs(value) > 10_000))
            return "A pivot must be three finite coordinates inside the supported working volume.";
        if (!Axes.Contains(motion.Axis))
            return "A rigid part turns about X, Y, or Z.";
        foreach (var angle in (double[])[motion.FromRadians, motion.ToRadians])
            if (!double.IsFinite(angle) || Math.Abs(angle) > 6.2832)
                return "A rigid part's angles must be finite and within one full turn.";
        if (motion.FromRadians == motion.ToRadians)
            return "A rigid part that ends where it started is not motion. Leave it static instead.";
        if (!double.IsFinite(motion.Seconds) || motion.Seconds is <= 0 or > MaxSeconds)
            return $"A rigid part's duration must be greater than zero and no more than {MaxSeconds:N0} seconds.";
        return null;
    }

    // `+ 0` turns a rounded -0 into 0.
    private static double[] Round(double[] values) => [.. values.Select(value => Math.Round(value, 4) + 0)];

    /// <summary>three.js's default XYZ Euler order: the matrix Rx·Ry·Rz, row-major.</summary>
    private static double[] EulerMatrix(double[] rotation)
    {
        double a = Math.Cos(rotation[0]), b = Math.Sin(rotation[0]);
        double c = Math.Cos(rotation[1]), d = Math.Sin(rotation[1]);
        double e = Math.Cos(rotation[2]), f = Math.Sin(rotation[2]);
        double ae = a * e, af = a * f, be = b * e, bf = b * f;
        return
        [
            c * e, -c * f, d,
            af + be * d, ae - bf * d, -b * c,
            bf - ae * d, be + af * d, a * c,
        ];
    }

    private static double[] AxisTurn(int index, double angle)
    {
        double c = Math.Cos(angle), s = Math.Sin(angle);
        return index switch
        {
            0 => [1, 0, 0, 0, c, -s, 0, s, c],
            1 => [c, 0, s, 0, 1, 0, -s, 0, c],
            _ => [c, -s, 0, s, c, 0, 0, 0, 1],
        };
    }

    private static double[] Multiply(double[] m, double[] n)
    {
        var product = new double[9];
        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
                product[row * 3 + column] = m[row * 3] * n[column] + m[row * 3 + 1] * n[3 + column] + m[row * 3 + 2] * n[6 + column];
        return product;
    }

    private static double[] Apply(double[] m, double[] v) =>
    [
        m[0] * v[0] + m[1] * v[1] + m[2] * v[2],
        m[3] * v[0] + m[4] * v[1] + m[5] * v[2],
        m[6] * v[0] + m[7] * v[1] + m[8] * v[2],
    ];

    /// <summary>
    /// The XYZ Euler turns of a rotation, written as close as they can be to
    /// the saved turns plus the swing. Every rotation has two such readings
    /// (and a whole family at ±90° about Y); picking the one nearest the
    /// obvious answer keeps a door turned about its own Y reading as one
    /// number going up, not as a half turn about the other two axes.
    /// </summary>
    private static double[] NearestEuler(double[] m, double[] naive)
    {
        var y = Math.Asin(Math.Clamp(m[2], -1, 1));
        var (x, z) = Math.Abs(m[2]) < 0.999999999999
            ? (Math.Atan2(-m[5], m[8]), Math.Atan2(-m[1], m[0]))
            : (Math.Atan2(m[7], m[4]), 0d);
        double[][] readings = [[x, y, z], [x + Math.PI, Math.PI - y, z + Math.PI]];
        foreach (var reading in readings)
            for (var axis = 0; axis < 3; axis++)
                reading[axis] += 2 * Math.PI * Math.Floor((naive[axis] - reading[axis]) / (2 * Math.PI) + 0.5);
        double Distance(double[] reading) => Math.Abs(reading[0] - naive[0]) + Math.Abs(reading[1] - naive[1]) + Math.Abs(reading[2] - naive[2]);
        return Distance(readings[1]) < Distance(readings[0]) ? readings[1] : readings[0];
    }
}
