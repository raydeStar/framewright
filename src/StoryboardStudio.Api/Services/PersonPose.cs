using System.Globalization;
using System.Text.Json;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// The person stand-in's joints, as the viewport draws them (<c>scenePoses.ts</c>
/// and <c>sceneMannequin.ts</c>). A preset pose is stored as its name. A custom
/// pose stores a turn for every joint, kept beside the preset it started from.
/// <c>fixtures/scene-blocking/projection.json</c> holds both sides to the same
/// preset turns, posed bounds, and pose words: <c>unit/sceneBlocking.test.ts</c>
/// checks it against three.js, and <c>SceneBlockingTests</c> checks this class.
/// </summary>
internal static class PersonPose
{
    /// <summary>Every joint, in the order a custom pose is stored.</summary>
    internal static readonly string[] Joints =
        ["body", "spine", "neck", "leftShoulder", "leftElbow", "rightShoulder", "rightElbow", "leftHip", "leftKnee", "rightHip", "rightKnee"];

    /// <summary>A turn smaller than this from the nearest preset leaves that joint unchanged in words (about six degrees).</summary>
    internal const double ChangedTurn = 0.1;

    /// <summary>
    /// How much more the whole body's lean counts than any one limb when finding
    /// the nearest preset, so standing or lying is settled first: a standing
    /// figure with an arm overhead is not "close to prone".
    /// </summary>
    internal const double BodyWeight = 10;

    private const double Quarter = Math.PI / 2;

    /// <summary>Each preset's XYZ Euler turns in radians; a joint not listed stays at rest.</summary>
    internal static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, double[]>> Presets =
        new Dictionary<string, IReadOnlyDictionary<string, double[]>>(StringComparer.Ordinal)
        {
            ["Neutral"] = Turns(("leftShoulder", [0, 0, 0.12]), ("rightShoulder", [0, 0, -0.12]), ("leftElbow", [-0.1, 0, 0]), ("rightElbow", [-0.1, 0, 0])),
            ["Walking"] = Turns(
                ("leftHip", [-0.4, 0, 0]), ("leftKnee", [0.15, 0, 0]), ("rightHip", [0.3, 0, 0]), ("rightKnee", [0.35, 0, 0]),
                ("rightShoulder", [-0.35, 0, -0.08]), ("rightElbow", [-0.3, 0, 0]), ("leftShoulder", [0.3, 0, 0.08]), ("leftElbow", [-0.2, 0, 0])),
            ["Running"] = Turns(
                ("spine", [0.2, 0, 0]),
                ("leftHip", [-0.9, 0, 0]), ("leftKnee", [0.5, 0, 0]), ("rightHip", [0.5, 0, 0]), ("rightKnee", [1.3, 0, 0]),
                ("rightShoulder", [-0.7, 0, -0.1]), ("rightElbow", [-1.4, 0, 0]), ("leftShoulder", [0.6, 0, 0.1]), ("leftElbow", [-1.2, 0, 0])),
            ["Seated"] = Turns(
                ("leftHip", [-Quarter, 0, 0.05]), ("rightHip", [-Quarter, 0, -0.05]), ("leftKnee", [Quarter, 0, 0]), ("rightKnee", [Quarter, 0, 0]),
                ("leftShoulder", [-0.25, 0, 0.1]), ("rightShoulder", [-0.25, 0, -0.1]), ("leftElbow", [-0.9, 0, 0]), ("rightElbow", [-0.9, 0, 0])),
            ["Kneeling"] = Turns(
                ("spine", [0.05, 0, 0]),
                ("leftHip", [-1.4, 0, 0]), ("leftKnee", [1.45, 0, 0]), ("rightHip", [0.1, 0, 0]), ("rightKnee", [Quarter, 0, 0]),
                ("leftShoulder", [0, 0, 0.12]), ("rightShoulder", [0, 0, -0.12])),
            ["Pointing"] = Turns(("rightShoulder", [-1.5, 0, 0]), ("leftShoulder", [0, 0, 0.12]), ("neck", [0, -0.15, 0])),
            ["Reaching"] = Turns(("spine", [-0.05, 0, 0]), ("rightShoulder", [-2.9, 0, -0.1]), ("leftShoulder", [0, 0, 0.12])),
            ["Conversation"] = Turns(
                ("neck", [0, 0.2, 0]),
                ("rightShoulder", [-0.35, 0, -0.15]), ("rightElbow", [-1.3, 0, 0]), ("leftShoulder", [-0.15, 0, 0.12]), ("leftElbow", [-0.6, 0, 0])),
            ["Prone"] = Turns(("body", [Quarter, 0, 0]), ("leftShoulder", [-2.9, 0, 0.15]), ("rightShoulder", [-2.9, 0, -0.15])),
        };

    private static Dictionary<string, double[]> Turns(params (string Joint, double[] Turn)[] turns) =>
        turns.ToDictionary(x => x.Joint, x => x.Turn, StringComparer.Ordinal);

    /// <summary>A preset the studio knows, or Neutral for anything else, as the viewport draws it.</summary>
    internal static string KnownPreset(string? pose) => pose is not null && Presets.ContainsKey(pose) ? pose : "Neutral";

    /// <summary>A preset's turn at one joint, rest when the preset does not list it.</summary>
    internal static double[] PresetTurn(string pose, string joint) =>
        Presets[KnownPreset(pose)].TryGetValue(joint, out var turn) ? turn : [0, 0, 0];

    /// <summary>Why these joint turns cannot be stored, or null when they can.</summary>
    internal static string? Validate(IReadOnlyDictionary<string, double[]>? joints)
    {
        if (joints is null) return null;
        if (joints.Keys.Any(key => !Joints.Contains(key, StringComparer.Ordinal)))
            return "A custom pose names only the stand-in's joints: " + string.Join(", ", Joints) + ".";
        if (Joints.Any(joint => !joints.ContainsKey(joint)))
            return "A custom pose turns every joint, so it means the same thing wherever it is drawn.";
        if (joints.Values.Any(turn => turn is not { Length: 3 } || turn.Any(value => !double.IsFinite(value) || Math.Abs(value) > Math.PI + 1e-6)))
            return "Each joint turn is three finite angles between -π and π radians.";
        return null;
    }

    /// <summary>
    /// The joint turns as they are stored: every joint in order, rounded to a
    /// ten-thousandth of a radian, or null when they are the preset's own turns,
    /// so a preset stays a name.
    /// </summary>
    internal static IReadOnlyDictionary<string, double[]>? Normalize(string? pose, IReadOnlyDictionary<string, double[]>? joints)
    {
        if (joints is null) return null;
        var preset = KnownPreset(pose);
        var rounded = Joints.ToDictionary(joint => joint, joint => joints[joint].Select(value => Math.Round(value, 4, MidpointRounding.AwayFromZero) + 0.0).ToArray(), StringComparer.Ordinal);
        var same = Joints.All(joint => rounded[joint].Zip(PresetTurn(preset, joint)).All(pair => Math.Abs(pair.First - pair.Second) < 1e-4));
        return same ? null : rounded;
    }

    internal static string? ToJson(IReadOnlyDictionary<string, double[]>? joints)
    {
        if (joints is null) return null;
        var builder = new System.Text.StringBuilder("{");
        for (var index = 0; index < Joints.Length; index++)
        {
            if (index > 0) builder.Append(',');
            var turn = joints[Joints[index]];
            builder.Append('"').Append(Joints[index]).Append("\":[")
                .Append(string.Join(",", turn.Select(value => value.ToString("R", CultureInfo.InvariantCulture)))).Append(']');
        }
        return builder.Append('}').ToString();
    }

    internal static IReadOnlyDictionary<string, double[]>? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var parsed = JsonSerializer.Deserialize<Dictionary<string, double[]>>(json);
        return parsed is null ? null : new Dictionary<string, double[]>(parsed, StringComparer.Ordinal);
    }

    /// <summary>
    /// The preset a custom pose is closest to, and the limbs that differ from it,
    /// in the order a person reads a figure: whole body, torso, head, arms, legs.
    /// </summary>
    internal static (string Preset, string[] Changed) Describe(IReadOnlyDictionary<string, double[]> joints)
    {
        var nearest = Presets.Keys
            .Select(preset => (Preset: preset, Distance: Joints.Sum(joint => (joint == "body" ? BodyWeight : 1)
                * joints[joint].Zip(PresetTurn(preset, joint)).Sum(pair => Math.Pow(Wrap(pair.First - pair.Second), 2)))))
            .OrderBy(x => x.Distance).ThenBy(x => Array.IndexOf(SceneService.SupportedPoses, x.Preset)).First().Preset;
        var moved = Joints.Where(joint => joints[joint].Zip(PresetTurn(nearest, joint)).Any(pair => Math.Abs(Wrap(pair.First - pair.Second)) > ChangedTurn)).ToHashSet(StringComparer.Ordinal);
        string[] order = ["whole body", "torso", "head", "left arm", "right arm", "left leg", "right leg"];
        return (nearest, order.Where(limb => LimbJoints(limb).Any(moved.Contains)).ToArray());
    }

    private static string[] LimbJoints(string limb) => limb switch
    {
        "whole body" => ["body"],
        "torso" => ["spine"],
        "head" => ["neck"],
        "left arm" => ["leftShoulder", "leftElbow"],
        "right arm" => ["rightShoulder", "rightElbow"],
        "left leg" => ["leftHip", "leftKnee"],
        _ => ["rightHip", "rightKnee"],
    };

    private static double Wrap(double angle) => Math.IEEERemainder(angle, 2 * Math.PI);

    // The figure as sceneMannequin.ts builds it, measured from the pelvis at the
    // 1.75 m model height: each joint's parent and offset, and each part's
    // joint, offset, and the bounding box of its three.js geometry. three.js
    // measures a figure by turning each part's box, not its vertices.
    private static readonly (string Joint, string? Parent, double X, double Y)[] Skeleton =
    [
        ("body", null, 0, 0.95), ("spine", "body", 0, 0.06), ("neck", "spine", 0, 0.44),
        ("leftShoulder", "spine", 0.19, 0.48), ("leftElbow", "leftShoulder", 0, -0.3),
        ("rightShoulder", "spine", -0.19, 0.48), ("rightElbow", "rightShoulder", 0, -0.3),
        ("leftHip", "body", 0.09, -0.05), ("leftKnee", "leftHip", 0, -0.45),
        ("rightHip", "body", -0.09, -0.05), ("rightKnee", "rightHip", 0, -0.45),
    ];

    private static readonly double[] UpperArm = [-0.045000002, -0.150000006, -0.042797543, 0.045000002, 0.150000006, 0.042797543];
    private static readonly double[] ForeArm = [-0.039999999, -0.135000005, -0.038042262, 0.039999999, 0.135000005, 0.038042262];
    private static readonly double[] Hand = [-0.048, -0.048, -0.048, 0.048, 0.048, 0.048];
    private static readonly double[] Thigh = [-0.064999998, -0.224999994, -0.064999998, 0.064999998, 0.224999994, 0.064999998];
    private static readonly double[] Shin = [-0.050000001, -0.215000004, -0.047552824, 0.050000001, 0.215000004, 0.047552824];
    private static readonly double[] Foot = [-0.045000002, -0.029999999, -0.119999997, 0.045000002, 0.029999999, 0.119999997];

    private static readonly (string Joint, double X, double Y, double Z, double[] Box)[] Parts =
    [
        ("body", 0, 0, 0, [-0.159999996, -0.079999998, -0.100000001, 0.159999996, 0.079999998, 0.100000001]),
        ("spine", 0, 0.22, 0, [-0.150000006, -0.270000011, -0.146239191, 0.150000006, 0.270000011, 0.146239191]),
        ("neck", 0, 0.03, 0, [-0.045000002, -0.07, -0.045000002, 0.045000002, 0.07, 0.045000002]),
        ("neck", 0, 0.17, 0.01, [-0.109999999, -0.109999999, -0.108328857, 0.109999999, 0.109999999, 0.108328857]),
        ("leftShoulder", 0, -0.15, 0, UpperArm), ("leftElbow", 0, -0.13, 0, ForeArm), ("leftElbow", 0, -0.29, 0, Hand),
        ("rightShoulder", 0, -0.15, 0, UpperArm), ("rightElbow", 0, -0.13, 0, ForeArm), ("rightElbow", 0, -0.29, 0, Hand),
        ("leftHip", 0, -0.22, 0, Thigh), ("leftKnee", 0, -0.21, 0, Shin), ("leftKnee", 0, -0.44, 0.05, Foot),
        ("rightHip", 0, -0.22, 0, Thigh), ("rightKnee", 0, -0.21, 0, Shin), ("rightKnee", 0, -0.44, 0.05, Foot),
    ];

    /// <summary>The model height the figure is built at; a stand-in's height scales it uniformly.</summary>
    internal const double ModelHeight = 1.75;

    /// <summary>
    /// A posed figure's bounds at height 1 around its origin, as min X, Y, Z then
    /// max X, Y, Z. The lowest point rests half the height below the origin. A
    /// preset is centred over the origin; a custom pose keeps its preset's
    /// centre, so turning one limb does not slide the body.
    /// </summary>
    internal static double[] Extents(string? pose, IReadOnlyDictionary<string, double[]>? joints)
    {
        var preset = KnownPreset(pose);
        var (presetMin, presetMax) = Bounds(joint => PresetTurn(preset, joint));
        var (min, max) = joints is null ? (presetMin, presetMax) : Bounds(joint => joints[joint]);
        var centreX = (presetMin[0] + presetMax[0]) / 2;
        var centreZ = (presetMin[2] + presetMax[2]) / 2;
        var scale = 1 / ModelHeight;
        return
        [
            (min[0] - centreX) * scale, -0.5, (min[2] - centreZ) * scale,
            (max[0] - centreX) * scale, (max[1] - min[1]) * scale - 0.5, (max[2] - centreZ) * scale,
        ];
    }

    private static (double[] Min, double[] Max) Bounds(Func<string, double[]> turnOf)
    {
        var world = new Dictionary<string, double[,]>(StringComparer.Ordinal);
        foreach (var (joint, parent, x, y) in Skeleton)
        {
            var local = Matrix(x, y, 0, turnOf(joint));
            world[joint] = parent is null ? local : Multiply(world[parent], local);
        }
        var min = new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity };
        var max = new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        foreach (var (joint, x, y, z, box) in Parts)
        {
            var matrix = Multiply(world[joint], Matrix(x, y, z, [0, 0, 0]));
            foreach (var cx in new[] { box[0], box[3] })
            foreach (var cy in new[] { box[1], box[4] })
            foreach (var cz in new[] { box[2], box[5] })
            {
                for (var axis = 0; axis < 3; axis++)
                {
                    var value = matrix[axis, 0] * cx + matrix[axis, 1] * cy + matrix[axis, 2] * cz + matrix[axis, 3];
                    min[axis] = Math.Min(min[axis], value);
                    max[axis] = Math.Max(max[axis], value);
                }
            }
        }
        return (min, max);
    }

    /// <summary>A translation then an XYZ Euler turn, as three.js composes an object's matrix.</summary>
    private static double[,] Matrix(double x, double y, double z, double[] turn)
    {
        var (a, b) = (Math.Cos(turn[0]), Math.Sin(turn[0]));
        var (c, d) = (Math.Cos(turn[1]), Math.Sin(turn[1]));
        var (e, f) = (Math.Cos(turn[2]), Math.Sin(turn[2]));
        return new double[,]
        {
            { c * e, -c * f, d, x },
            { a * f + b * e * d, a * e - b * f * d, -b * c, y },
            { b * f - a * e * d, b * e + a * f * d, a * c, z },
            { 0, 0, 0, 1 },
        };
    }

    private static double[,] Multiply(double[,] left, double[,] right)
    {
        var result = new double[4, 4];
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 4; column++)
        {
            double sum = 0;
            for (var k = 0; k < 4; k++) sum += left[row, k] * right[k, column];
            result[row, column] = sum;
        }
        return result;
    }
}
