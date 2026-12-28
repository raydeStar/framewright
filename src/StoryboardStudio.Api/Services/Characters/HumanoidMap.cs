using System.Numerics;
using System.Text;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// Which of a skeleton's bones are a person's hips, spine, arms and legs.
///
/// Names give the first guess (Unreal's Manny, Mixamo, Rigify, VRM and this
/// studio's own figure) and the hierarchy has the last word: a forearm has to
/// hang from its upper arm. It is a map for posing and nothing more. Whether a
/// rig is animation-ready stays with the compiler's skeleton profiles.
/// </summary>
internal sealed class HumanoidMap
{
    public static readonly string[] Sides = ["left", "right"];
    private static readonly string[] FingerNames = ["thumb", "index", "middle", "ring", "pinky"];
    private static readonly HashSet<string> Helpers = new(StringComparer.Ordinal)
    {
        "ik", "twist", "roll", "pole", "target", "ctrl", "control", "mch", "org", "nub", "end", "tip", "weapon", "gun",
        "socket", "corrective", "helper", "interaction", "metacarpal", "palm", "breast", "eye", "jaw", "top",
    };

    /// <summary>Role to node index: hips, chest, head, and for each side clavicle, upperArm, lowerArm, hand, upperLeg, lowerLeg, foot and toe.</summary>
    public required IReadOnlyDictionary<string, int> Roles { get; init; }
    /// <summary>From just above the hips to the chest.</summary>
    public required int[] Spine { get; init; }
    /// <summary>From just above the chest to the head, the head last.</summary>
    public required int[] Neck { get; init; }
    /// <summary>Finger bones per side, each a chain from the knuckle out.</summary>
    public required IReadOnlyDictionary<string, int[][]> Fingers { get; init; }

    public int this[string role] => Roles[role];
    public bool Has(string role) => Roles.ContainsKey(role);

    public static (HumanoidMap? Map, string? Problem) Find(SkinnedModel model)
    {
        var joints = model.Joints.ToHashSet();
        var depth = new int[model.Nodes.Length];
        foreach (var index in model.Order) depth[index] = model.Nodes[index].Parent is var parent && parent >= 0 ? depth[parent] + 1 : 0;

        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        var fingers = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var index in model.Joints.OrderBy(joint => depth[joint]))
        {
            var (side, part) = Read(model.Nodes[index].Name);
            if (part is null) continue;
            if (FingerNames.Contains(part))
            {
                if (side is null) continue;
                var key = $"{side}:{part}";
                if (!fingers.TryGetValue(key, out var chain)) fingers[key] = chain = [];
                chain.Add(index);
                continue;
            }
            var central = part is "hips" or "head";
            if (!central && side is null) continue;
            var role = central ? part : Role(side!, part);
            // Rigify cuts a limb into several bones with one name; the topmost is the joint.
            found.TryAdd(role, index);
        }

        bool Under(int child, int ancestor)
        {
            for (var at = model.Nodes[child].Parent; at >= 0; at = model.Nodes[at].Parent) if (at == ancestor) return true;
            return false;
        }

        var needed = new List<string> { "hips", "head" };
        foreach (var side in Sides) needed.AddRange([Role(side, "upperArm"), Role(side, "lowerArm"), Role(side, "hand"), Role(side, "upperLeg"), Role(side, "lowerLeg"), Role(side, "foot")]);
        var missing = needed.Where(role => !found.ContainsKey(role)).ToArray();
        if (missing.Length > 0) return (null, $"No {Words(missing[0])} was found by name{(missing.Length > 1 ? $", nor {missing.Length - 1} other part{(missing.Length > 2 ? "s" : "")} of a body" : "")}.");
        foreach (var side in Sides)
            foreach (var (child, parent) in new[] { ("lowerArm", "upperArm"), ("hand", "lowerArm"), ("lowerLeg", "upperLeg"), ("foot", "lowerLeg") })
                if (!Under(found[Role(side, child)], found[Role(side, parent)]))
                    return (null, $"The {Words(Role(side, child))} does not hang from the {Words(Role(side, parent))}.");
        foreach (var role in needed.Where(role => role != "hips"))
            if (!Under(found[role], found["hips"])) return (null, $"The {Words(role)} does not hang from the hips.");

        // The chest is wherever the two arms and the head part ways, whatever it is called.
        var above = new HashSet<int>();
        for (var at = model.Nodes[found["leftUpperArm"]].Parent; at >= 0; at = model.Nodes[at].Parent) above.Add(at);
        var chest = model.Nodes[found["rightUpperArm"]].Parent;
        while (chest >= 0 && !(above.Contains(chest) && Under(found["head"], chest))) chest = model.Nodes[chest].Parent;
        if (chest < 0) return (null, "The arms and the head share no chest.");
        // Only the skin's own bones can be kept in a clip, so nothing else may bend.
        var bones = model.Joints.ToHashSet();
        if (!bones.Contains(chest)) return (null, "The arms and the head meet at something that is not a bone of this skin.");
        found["chest"] = chest;

        int[] Between(int top, int bottom)
        {
            var path = new List<int>();
            for (var at = bottom; at >= 0 && at != top; at = model.Nodes[at].Parent) path.Add(at);
            path.Reverse();
            return [.. path.Where(bones.Contains)];
        }

        foreach (var side in Sides)
        {
            if (found.TryGetValue(Role(side, "clavicle"), out var clavicle) && !Under(found[Role(side, "upperArm")], clavicle)) found.Remove(Role(side, "clavicle"));
            if (found.TryGetValue(Role(side, "toe"), out var toe) && !Under(toe, found[Role(side, "foot")])) found.Remove(Role(side, "toe"));
        }
        return (new HumanoidMap
        {
            Roles = found,
            Spine = chest == found["hips"] ? [] : Between(found["hips"], chest),
            Neck = Between(chest, found["head"]),
            Fingers = Sides.ToDictionary(side => side, side => FingerNames
                .Where(finger => fingers.ContainsKey($"{side}:{finger}"))
                .Select(finger => fingers[$"{side}:{finger}"].Where(bone => Under(bone, found[Role(side, "hand")])).Take(3).ToArray())
                .Where(chain => chain.Length > 0).ToArray(), StringComparer.Ordinal),
        }, null);
    }

    public static string Role(string side, string part) => side + char.ToUpperInvariant(part[0]) + part[1..];

    /// <summary>"leftUpperArm" as an artist says it: left upper arm.</summary>
    public static string Words(string role)
    {
        var text = new StringBuilder(role.Length + 4);
        foreach (var letter in role)
        {
            if (char.IsUpper(letter)) text.Append(' ');
            text.Append(char.ToLowerInvariant(letter));
        }
        return text.ToString();
    }

    internal static (string? Side, string? Part) Read(string name)
    {
        var colon = name.LastIndexOf(':');
        var words = Split(colon >= 0 ? name[(colon + 1)..] : name);
        if (words.Any(Helpers.Contains)) return (null, null);
        var side = words.Any(word => word is "l" or "left") ? "left" : words.Any(word => word is "r" or "right") ? "right" : null;
        var text = string.Concat(words.Where(word => word is not ("l" or "left" or "r" or "right" or "def" or "j" or "bip" or "bone" or "f") && !char.IsAsciiDigit(word[0])));
        if (text.StartsWith("mixamorig", StringComparison.Ordinal)) text = text["mixamorig".Length..];
        foreach (var finger in FingerNames)
            if (text == finger || text == "hand" + finger) return (side, finger);
        if (text is "little" or "handlittle") return (side, "pinky");
        return (side, text switch
        {
            "pelvis" or "hips" or "hip" => "hips",
            "head" => "head",
            "clavicle" or "shoulder" or "collar" => "clavicle",
            "upperarm" or "arm" or "uparm" => "upperArm",
            "lowerarm" or "forearm" => "lowerArm",
            "hand" or "wrist" => "hand",
            "thigh" or "upperleg" or "upleg" => "upperLeg",
            "calf" or "shin" or "lowerleg" or "leg" => "lowerLeg",
            "foot" or "ankle" => "foot",
            "ball" or "toe" or "toes" or "toebase" => "toe",
            _ => null,
        });
    }

    private static List<string> Split(string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        void End() { if (word.Length > 0) words.Add(word.ToString()); word.Clear(); }
        for (var i = 0; i < name.Length; i++)
        {
            var letter = name[i];
            if (!char.IsAsciiLetterOrDigit(letter)) { End(); continue; }
            if (word.Length > 0 && (char.IsUpper(letter) && char.IsLower(name[i - 1]) || char.IsAsciiDigit(letter) != char.IsAsciiDigit(name[i - 1]))) End();
            word.Append(char.ToLowerInvariant(letter));
        }
        End();
        return words;
    }
}
