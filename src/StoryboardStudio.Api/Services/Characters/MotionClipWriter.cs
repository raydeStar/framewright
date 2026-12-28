using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// Writes a motion made here as an ordinary clip file: the character's own
/// skeleton, unchanged, with the motion on it and a stick figure for a body so
/// the library has something to show.
///
/// No modelling happens here. The character's mesh, skin and textures stay in
/// their own file, and because the skeleton is copied node for node the clip's
/// fingerprint is the character's, which is what lets a scene bind it. The key
/// poses travel inside the file so the motion can be opened and changed later.
///
/// A motion that covers ground carries it on every topmost bone of the skeleton,
/// because a scene reads travel from the first of them. Were it on the hips
/// alone, a character whose hips are not that bone would walk off its own object.
/// </summary>
internal static class MotionClipWriter
{
    public const string ScriptField = "framewrightMotion";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public static byte[] Write(byte[] source, CharacterBody body, BakedMotion motion, CharacterMotionScript script, Guid? copy = null)
    {
        motion = Carried(body, motion);
        var from = JsonNode.Parse(SkinnedModel.Chunks(source)!.Value.Json.Span)!.AsObject();
        var model = body.Model;
        var nodes = new JsonArray();
        foreach (var node in from["nodes"]!.AsArray())
        {
            var kept = new JsonObject();
            foreach (var field in new[] { "name", "children", "translation", "rotation", "scale", "matrix" })
                if (node![field] is { } value) kept[field] = value.DeepClone();
            // An animated node may not carry a matrix, so every node says its parts.
            nodes.Add(kept);
        }
        foreach (var node in model.Nodes)
            if (nodes[node.Index]!.AsObject().Remove("matrix"))
            {
                nodes[node.Index]!["translation"] = Numbers(node.Translation);
                nodes[node.Index]!["rotation"] = new JsonArray(node.Rotation.X, node.Rotation.Y, node.Rotation.Z, node.Rotation.W);
                nodes[node.Index]!["scale"] = Numbers(node.Scale);
            }
        var figure = nodes.Count;
        nodes.Add(new JsonObject { ["name"] = "Stick figure", ["mesh"] = 0, ["skin"] = 0 });

        using var binary = new MemoryStream();
        var (views, accessors) = (new JsonArray(), new JsonArray());
        int Add(byte[] content, int component, int count, string type, Action<JsonObject>? more = null)
        {
            while (binary.Length % 4 != 0) binary.WriteByte(0);
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = binary.Length, ["byteLength"] = content.Length });
            binary.Write(content);
            var accessor = new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = component, ["count"] = count, ["type"] = type };
            more?.Invoke(accessor);
            accessors.Add(accessor);
            return accessors.Count - 1;
        }

        var (points, holders, faces) = StickFigure(body);
        var positions = Add(Floats(points.SelectMany(point => new[] { point.X, point.Y, point.Z })), 5126, points.Count, "VEC3", accessor =>
        {
            accessor["min"] = new JsonArray(points.Min(point => point.X), points.Min(point => point.Y), points.Min(point => point.Z));
            accessor["max"] = new JsonArray(points.Max(point => point.X), points.Max(point => point.Y), points.Max(point => point.Z));
        });
        var joints = Add([.. holders.SelectMany(joint => new ushort[] { joint, 0, 0, 0 }).SelectMany(BitConverter.GetBytes)], 5123, points.Count, "VEC4");
        var weights = Add(Floats(holders.SelectMany(_ => new[] { 1f, 0, 0, 0 })), 5126, points.Count, "VEC4");
        var indices = Add([.. faces.SelectMany(BitConverter.GetBytes)], 5123, faces.Count, "SCALAR");
        var bind = Add(Floats(model.InverseBind.SelectMany(Entries)), 5126, model.InverseBind.Length, "MAT4");

        var times = Add(Floats(Enumerable.Range(0, motion.Frames.Length).Select(index => (float)(index / motion.FramesPerSecond))), 5126, motion.Frames.Length, "SCALAR", accessor =>
        {
            accessor["min"] = new JsonArray(0f);
            accessor["max"] = new JsonArray((float)((motion.Frames.Length - 1) / motion.FramesPerSecond));
        });
        var (samplers, channels) = (new JsonArray(), new JsonArray());
        void Channel(int node, string path, byte[] values, string type)
        {
            samplers.Add(new JsonObject { ["input"] = times, ["output"] = Add(values, 5126, motion.Frames.Length, type), ["interpolation"] = "LINEAR" });
            channels.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = node, ["path"] = path } });
        }
        foreach (var node in model.Joints)
        {
            if (Moves(motion, frame => Quaternion.Dot(frame.Rotations[node], model.Nodes[node].Rotation) is var dot && Math.Abs(dot) < 0.9999999f))
                Channel(node, "rotation", Floats(Continuous(motion.Frames.Select(frame => frame.Rotations[node])).SelectMany(q => new[] { q.X, q.Y, q.Z, q.W })), "VEC4");
            if (Moves(motion, frame => Vector3.Distance(frame.Translations[node], model.Nodes[node].Translation) > 1e-6f))
                Channel(node, "translation", Floats(motion.Frames.SelectMany(frame => new[] { frame.Translations[node].X, frame.Translations[node].Y, frame.Translations[node].Z })), "VEC3");
        }

        var skin = new JsonObject { ["joints"] = new JsonArray([.. model.Joints.Select(joint => (JsonNode)joint)]), ["inverseBindMatrices"] = bind };
        if (from["skins"]![0]!["skeleton"] is { } top) skin["skeleton"] = top.DeepClone();
        var roots = new JsonArray([.. model.Nodes.Where(node => node.Parent < 0).Select(node => (JsonNode)node.Index), figure]);
        var name = script.Name ?? motion.Name;
        while (binary.Length % 4 != 0) binary.WriteByte(0);
        var extras = new JsonObject { [ScriptField] = JsonSerializer.SerializeToNode(script with { Name = name }, Web) };
        // A copy of a motion the library already holds, told apart so it can be kept in its own right.
        if (copy is { } apart) extras["framewrightCopy"] = apart.ToString();
        var document = new JsonObject
        {
            ["asset"] = new JsonObject
            {
                ["version"] = "2.0", ["generator"] = "Framewright",
                ["extras"] = extras,
            },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = roots }),
            ["nodes"] = nodes,
            ["skins"] = new JsonArray(skin),
            ["materials"] = new JsonArray(new JsonObject
            {
                ["name"] = "Stick figure",
                ["pbrMetallicRoughness"] = new JsonObject { ["baseColorFactor"] = new JsonArray(0.85, 0.68, 0.32, 1), ["metallicFactor"] = 0, ["roughnessFactor"] = 0.8 },
            }),
            ["meshes"] = new JsonArray(new JsonObject
            {
                ["name"] = "Stick figure",
                ["primitives"] = new JsonArray(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = positions, ["JOINTS_0"] = joints, ["WEIGHTS_0"] = weights },
                    ["indices"] = indices, ["material"] = 0,
                }),
            }),
            ["animations"] = new JsonArray(new JsonObject { ["name"] = name, ["samplers"] = samplers, ["channels"] = channels }),
            ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = binary.Length }),
        };
        return Pack(Encoding.UTF8.GetBytes(document.ToJsonString()), binary.ToArray());
    }

    /// <summary>The same motion to look at, with the ground it covers carried by every bone that hangs from no other.</summary>
    private static BakedMotion Carried(CharacterBody body, BakedMotion motion)
    {
        if (motion.Journey(body) is null) return motion;
        var model = body.Model;
        var hips = body.Map["hips"];
        var bones = model.Joints.ToHashSet();
        bool Hangs(int node)
        {
            for (var above = model.Nodes[node].Parent; above >= 0; above = model.Nodes[above].Parent) if (bones.Contains(above)) return true;
            return false;
        }
        var tops = model.Joints.Where(joint => joint != hips && !Hangs(joint)).ToArray();
        // Hips that hang from a bone are carried by it, and must not go twice as far.
        var hung = Hangs(hips);
        var rest = body.Rest(hips);
        // A distance on the ground, said in the axes and size of the node a bone hangs from.
        Vector3 Within(int node, Vector3 distance) => model.Nodes[node].Parent is >= 0 and var parent && Matrix4x4.Invert(body.World(parent), out var back)
            ? Vector3.TransformNormal(distance, back) : distance;
        var frames = motion.Frames.Select(frame =>
        {
            body.Show(frame);
            var gone = (body.At(hips) - rest) with { Y = 0 };
            Vector3[] moved = [.. frame.Translations];
            foreach (var top in tops) moved[top] += Within(top, gone);
            if (hung) moved[hips] -= Within(hips, gone);
            return frame with { Translations = moved };
        }).ToArray();
        body.Reset();
        return motion with { Frames = frames };
    }

    /// <summary>The key poses inside a clip made here, or null for any other file.</summary>
    public static CharacterMotionScript? ScriptIn(JsonElement root)
    {
        if (!root.TryGetProperty("asset", out var asset) || asset.ValueKind != JsonValueKind.Object
            || !asset.TryGetProperty("extras", out var extras) || extras.ValueKind != JsonValueKind.Object
            || !extras.TryGetProperty(ScriptField, out var script)) return null;
        try
        {
            // The file came from the library, which anyone can import into, so it is checked like any request.
            var read = script.Deserialize<CharacterMotionScript>(Web);
            return read is not null && CharacterMotions.Problem(read) is null ? read : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>One thin eight-sided bar from every joint to each joint below it.</summary>
    private static (List<Vector3> Points, List<ushort> Holders, List<ushort> Faces) StickFigure(CharacterBody body)
    {
        var model = body.Model;
        body.Reset();
        var (points, holders, faces) = (new List<Vector3>(), new List<ushort>(), new List<ushort>());
        var which = model.Joints.Select((node, index) => (node, index)).ToDictionary(pair => pair.node, pair => pair.index);
        var roles = body.Map.Roles.Values.Concat(body.Map.Spine).Concat(body.Map.Neck).ToHashSet();
        foreach (var node in model.Joints)
        {
            var parent = model.Nodes[node].Parent;
            // Only the body itself: helper bones would draw lines to the floor.
            if (!roles.Contains(node) || node == body.Map["hips"]) continue;
            while (parent >= 0 && !(which.ContainsKey(parent) && roles.Contains(parent))) parent = model.Nodes[parent].Parent;
            if (parent < 0) continue;
            var (start, end) = (body.At(parent), body.At(node));
            var line = end - start;
            if (line.Length() < 0.004f * body.Height || !Matrix4x4.Invert(model.InverseBind[which[parent]] * body.World(parent), out var back)) continue;
            var across = Vector3.Normalize(Vector3.Cross(line, Math.Abs(Vector3.Normalize(line).Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var beside = Vector3.Normalize(Vector3.Cross(line, across));
            var (thick, at) = (0.011f * body.Height, start + line * 0.18f);
            var first = (ushort)points.Count;
            foreach (var point in new[] { start, at + across * thick, at + beside * thick, at - across * thick, at - beside * thick, end })
            {
                points.Add(Vector3.Transform(point, back));
                holders.Add((ushort)which[parent]);
            }
            for (ushort k = 0; k < 4; k++)
            {
                var (a, b) = ((ushort)(first + 1 + k), (ushort)(first + 1 + (k + 1) % 4));
                faces.AddRange([first, b, a, (ushort)(first + 5), a, b]);
            }
        }
        return (points, holders, faces);
    }

    private static bool Moves(BakedMotion motion, Func<BodyFrame, bool> moved) => motion.Frames.Any(moved);

    internal static IEnumerable<Quaternion> Continuous(IEnumerable<Quaternion> turns)
    {
        // A turn and its negative are the same turn, but halfway between them is not.
        Quaternion? before = null;
        foreach (var turn in turns)
        {
            var next = before is { } last && Quaternion.Dot(last, turn) < 0 ? Quaternion.Negate(turn) : turn;
            before = next;
            yield return next;
        }
    }

    private static JsonArray Numbers(Vector3 value) => new(value.X, value.Y, value.Z);
    private static byte[] Floats(IEnumerable<float> values) => [.. values.SelectMany(BitConverter.GetBytes)];
    private static float[] Entries(Matrix4x4 m) => [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];

    private static byte[] Pack(byte[] json, byte[] binary)
    {
        var padded = (json.Length + 3) / 4 * 4;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + padded + 8 + binary.Length));
        writer.Write((uint)padded); writer.Write(0x4E4F534Au); writer.Write(json);
        for (var at = json.Length; at < padded; at++) writer.Write((byte)' ');
        writer.Write((uint)binary.Length); writer.Write(0x004E4942u); writer.Write(binary);
        writer.Flush();
        return output.ToArray();
    }
}
