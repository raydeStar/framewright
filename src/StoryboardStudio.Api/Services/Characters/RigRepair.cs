using System.Globalization;
using System.Numerics;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>What the compiler is asked for when a rig is made again: from which unrigged model, and which joints a person placed.</summary>
/// <param name="Base">Where every joint of the rig being corrected is, by the compiler's names, so only what was dragged moves.</param>
/// <param name="Moved">The joints a person placed. Empty when every joint is to be found again.</param>
/// <param name="Summary">The same in words, for the new version's history.</param>
public sealed record RigRepairPlan(
    Guid UnriggedAssetId, Guid FromAssetId, int FromRevision, string FromContentHash,
    IReadOnlyDictionary<string, double[]> Base, IReadOnlyDictionary<string, double[]> Moved, string Summary);

/// <summary>
/// The joints a person may drag, and what is said about them.
///
/// Framewright only says where a joint belongs. The compiler builds the
/// skeleton, binds the skin and bends the result; its request format is
/// reference-asset-compiler.placed-joints.v1, in the space a GLB stores.
/// </summary>
internal static class RigRepair
{
    public const string Schema = "reference-asset-compiler.placed-joints.v1";
    /// <summary>Less than this is a hand that shook, not a correction.</summary>
    private const float LeastMove = 0.0005f;

    private static readonly (string Part, string Bone, string Words)[] Sided =
    [
        ("clavicle", "clavicle", "collarbone"), ("upperArm", "upperarm", "shoulder"), ("lowerArm", "lowerarm", "elbow"), ("hand", "hand", "wrist"),
        ("upperLeg", "thigh", "hip"), ("lowerLeg", "calf", "knee"), ("foot", "foot", "ankle"), ("toe", "ball", "ball of the foot"),
    ];

    /// <summary>Role, the compiler's name for the joint, and what a person calls it, from the head down.</summary>
    public static readonly (string Role, string Bone, string Words)[] Joints =
    [
        ("head", "head", "head"), ("chest", "spine_05", "chest"), ("hips", "pelvis", "hips"),
        .. HumanoidMap.Sides.SelectMany(side => Sided.Select(joint => (HumanoidMap.Role(side, joint.Part), $"{joint.Bone}_{side[0]}", $"{side} {joint.Words}"))),
    ];

    public static string Words(string role) => Joints.FirstOrDefault(joint => joint.Role == role).Words ?? HumanoidMap.Words(role);

    /// <summary>The joints of this rig that can be placed: the ones the compiler builds under the same name.</summary>
    public static CharacterPlacedJoint[] Of(CharacterBody body) => [.. Joints
        .Where(joint => body.Map.Has(joint.Role) && body.Model.Nodes[body.Map[joint.Role]].Name == joint.Bone)
        .Select(joint => new CharacterPlacedJoint(joint.Role, joint.Words, body.Map[joint.Role], Numbers(body.Rest(joint.Role)), Followers(body, joint.Role)))];

    private static readonly string[] Needed = ["hips", "head", .. HumanoidMap.Sides.SelectMany(side =>
        new[] { "upperArm", "lowerArm", "hand", "upperLeg", "lowerLeg", "foot" }.Select(part => HumanoidMap.Role(side, part)))];

    /// <summary>True when this skeleton is the kind the compiler builds, so the rest of it can be kept while one joint moves.</summary>
    public static bool Fits(CharacterBody body) => Of(body) is var known
        && Needed.All(role => known.Any(joint => joint.Role == role));

    /// <summary>The joints that really moved, or why they cannot be there. The compiler has the last word on both.</summary>
    public static (Dictionary<string, Vector3>? Moved, string? Problem) Read(CharacterBody body, IReadOnlyDictionary<string, double[]> asked)
    {
        var known = Of(body).ToDictionary(joint => joint.Role, StringComparer.Ordinal);
        var moved = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var (role, value) in asked)
        {
            if (!known.ContainsKey(role)) return (null, $"There is no \"{role}\" joint to place here. Choose from {string.Join(", ", known.Keys)}.");
            if (value is not { Length: 3 } || value.Any(part => !double.IsFinite(part))) return (null, $"The {Words(role)} needs three numbers, in metres.");
            var place = new Vector3((float)value[0], (float)value[1], (float)value[2]);
            var aside = place - body.Rest("hips");
            if (place.Y < body.FloorY - 0.02f * body.Height || place.Y > body.FloorY + 1.02f * body.Height || Math.Abs(aside.X) > body.Height || Math.Abs(aside.Z) > body.Height)
                return (null, $"The {Words(role)} was placed outside the character.");
            if (Vector3.Distance(place, body.Rest(role)) >= LeastMove) moved[role] = place;
        }
        Vector3 At(string role) => moved.TryGetValue(role, out var placed) ? placed : body.Rest(role);
        foreach (var side in HumanoidMap.Sides)
            foreach (var (above, below) in new[] { ("upperLeg", "lowerLeg"), ("lowerLeg", "foot") })
            {
                var (upper, lower) = (HumanoidMap.Role(side, above), HumanoidMap.Role(side, below));
                if ((moved.ContainsKey(upper) || moved.ContainsKey(lower)) && At(upper).Y <= At(lower).Y) return (null, $"The {Words(upper)} is not above the {Words(lower)}.");
            }
        foreach (var side in HumanoidMap.Sides)
            foreach (var (one, next) in new[] { ("clavicle", "upperArm"), ("upperArm", "lowerArm"), ("lowerArm", "hand"), ("foot", "toe") })
            {
                var (near, far) = (HumanoidMap.Role(side, one), HumanoidMap.Role(side, next));
                if ((moved.ContainsKey(near) || moved.ContainsKey(far)) && known.ContainsKey(near) && known.ContainsKey(far) && Vector3.Distance(At(near), At(far)) < 0.002f * body.Height)
                    return (null, $"The {Words(near)} is on top of the {Words(far)}.");
            }
        return (moved, null);
    }

    /// <summary>Why a delivered rig is not the one asked for, read from its own skeleton. Nothing when every placed joint is where it was put.</summary>
    public static string? Missed(byte[] rigged, RigRepairPlan plan)
    {
        if (plan.Moved.Count == 0) return null;
        var (model, error) = SkinnedModel.Read(rigged);
        var (map, problem) = model is null ? (null, error) : HumanoidMap.Find(model);
        if (map is null) return $"The rig came back with a skeleton Framewright cannot check. {problem}";
        var body = new CharacterBody(model!, map);
        foreach (var (bone, place) in plan.Moved)
        {
            var joint = Joints.First(entry => entry.Bone == bone);
            var node = model!.Joints.FirstOrDefault(index => model.Nodes[index].Name == bone, -1);
            var off = node < 0 ? float.PositiveInfinity : Vector3.Distance(body.Rest(node), new Vector3((float)place[0], (float)place[1], (float)place[2]));
            if (off > 0.005f * body.Height)
                return node < 0 ? $"The rig came back without a {joint.Words}, so it was not kept."
                    : string.Create(CultureInfo.InvariantCulture, $"The rig came back with the {joint.Words} {off * 100:0.#} cm from where it was placed, so it was not kept.");
        }
        return null;
    }

    /// <summary>Every joint of the rig as it is, by name, in the space the file stores.</summary>
    public static Dictionary<string, double[]> Base(CharacterBody body)
    {
        var places = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var joint in body.Model.Joints) places.TryAdd(body.Model.Nodes[joint].Name, Numbers(body.Rest(joint)));
        return places;
    }

    public static Dictionary<string, double[]> Named(IReadOnlyDictionary<string, Vector3> moved) =>
        moved.ToDictionary(pair => Joints.First(joint => joint.Role == pair.Key).Bone, pair => Numbers(pair.Value), StringComparer.Ordinal);

    public static string Said(CharacterBody body, IReadOnlyDictionary<string, Vector3> moved)
    {
        if (moved.Count == 0) return "every joint found again from the mesh";
        var said = moved.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{Words(pair.Key)} {Vector3.Distance(pair.Value, body.Rest(pair.Key)) * 100:0.#} cm")).ToArray();
        return $"joints placed by hand: {string.Join(", ", said.Take(8))}{(said.Length > 8 ? $" and {said.Length - 8} more" : "")}";
    }

    /// <summary>The joints of the back and neck between two that can be placed, and how much of each one's move they share.</summary>
    private static CharacterFollower[] Followers(CharacterBody body, string role)
    {
        CharacterFollower[] Between(int top, int bottom, IEnumerable<int> inner, bool fromTop)
        {
            var (from, line) = (body.Rest(top), body.Rest(bottom) - body.Rest(top));
            return [.. inner.Where(node => node != top && node != bottom).Select(node =>
            {
                var share = line.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(body.Rest(node) - from, line) / line.LengthSquared(), 0, 1) : 0.5f;
                return new CharacterFollower(node, Numbers(body.Rest(node)), Math.Round(fromTop ? 1 - share : share, 4));
            })];
        }
        return role switch
        {
            "hips" or "chest" => Between(body.Map["hips"], body.Map["chest"], body.Map.Spine, role == "hips"),
            "head" when body.Map.Neck.Length > 1 => Between(body.Map.Neck[0], body.Map["head"], body.Map.Neck, false),
            _ => [],
        };
    }

    /// <summary>Where each drawn joint would be, with the back and neck carried between the ones that were placed.</summary>
    public static Dictionary<int, Vector3> Places(CharacterBody body, IReadOnlyDictionary<string, Vector3> moved)
    {
        var places = new Dictionary<int, Vector3>();
        foreach (var (role, place) in moved)
        {
            places[body.Map[role]] = place;
            foreach (var follower in Followers(body, role))
                places[follower.Node] = places.GetValueOrDefault(follower.Node, body.Rest(follower.Node)) + (place - body.Rest(role)) * (float)follower.Share;
        }
        return places;
    }

    private static double[] Numbers(Vector3 value) => [Math.Round(value.X, 5), Math.Round(value.Y, 5), Math.Round(value.Z, 5)];
}
