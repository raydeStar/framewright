using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// A stored model as something that can be bent: its nodes, its skin and its
/// triangles, read once from the file's own bytes and never changed.
///
/// The whole node tree is kept rather than only the joints, because an armature
/// node above the root joint can carry a turn or a scale that the skin follows.
/// Matrices use System.Numerics' row vectors; glTF stores column vectors column
/// by column, so its sixteen numbers read in order are already transposed.
/// </summary>
internal sealed class SkinnedModel
{
    private const int MaxVertices = 2_000_000;
    private const int MaxIndices = 12_000_000;

    internal sealed record Node(int Index, string Name, int Parent, Vector3 Translation, Quaternion Rotation, Vector3 Scale);

    /// <summary>One drawn piece. With no influences it moves with its node, like a buckle parented to a bone.</summary>
    internal sealed record Part(int NodeIndex, Vector3[] Positions, int[] Indices, int Influences, ushort[] Joints, float[] Weights);

    public required Node[] Nodes { get; init; }
    /// <summary>Every node, parents before their children.</summary>
    public required int[] Order { get; init; }
    public required int[] Joints { get; init; }
    public required Matrix4x4[] InverseBind { get; init; }
    public required Part[] Parts { get; init; }

    public static (SkinnedModel? Model, string? Error) Read(byte[] file)
    {
        try { return ReadChecked(file); }
        catch (Exception reason) when (reason is JsonException or InvalidDataException or ArgumentException or OverflowException or InvalidOperationException or FormatException
            or IndexOutOfRangeException or KeyNotFoundException)
        {
            return (null, reason is InvalidDataException ? reason.Message : "This model's skin could not be read.");
        }
    }

    /// <summary>The two chunks of a GLB, or null when the bytes are not one.</summary>
    internal static (ReadOnlyMemory<byte> Json, ReadOnlyMemory<byte> Binary)? Chunks(ReadOnlyMemory<byte> file)
    {
        var span = file.Span;
        if (span.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(span) != 0x46546C67) return null;
        ReadOnlyMemory<byte> json = default, binary = default;
        long at = 12;
        while (at + 8 <= span.Length)
        {
            long length = BinaryPrimitives.ReadUInt32LittleEndian(span[(int)at..]);
            var kind = BinaryPrimitives.ReadUInt32LittleEndian(span[(int)(at + 4)..]);
            if (at + 8 + length > span.Length) return null;
            if (kind == 0x4E4F534A && json.IsEmpty) json = file.Slice((int)at + 8, (int)length);
            else if (kind == 0x004E4942 && binary.IsEmpty) binary = file.Slice((int)at + 8, (int)length);
            at += 8 + length;
        }
        return json.IsEmpty ? null : (json, binary);
    }

    private static (SkinnedModel?, string?) ReadChecked(byte[] file)
    {
        if (Chunks(file) is not { } chunks) return (null, "This file is not a GLB.");
        using var document = JsonDocument.Parse(chunks.Json);
        var root = document.RootElement;
        var reader = new Accessors(root, chunks.Binary);
        var nodes = ReadNodes(root);
        var order = ParentsFirst(nodes);

        var skins = Items(root, "skins");
        if (skins.Length == 0) return (null, "This model has no skeleton yet.");
        var skin = skins[0];
        var joints = Items(skin, "joints").Select(x => x.GetInt32()).ToArray();
        if (joints.Length == 0 || joints.Length > ushort.MaxValue || joints.Any(x => x < 0 || x >= nodes.Length))
            return (null, "This skin names joints that are not in the file.");

        var inverse = new Matrix4x4[joints.Length];
        System.Array.Fill(inverse, Matrix4x4.Identity);
        if (skin.TryGetProperty("inverseBindMatrices", out var bind))
        {
            var values = reader.Floats(bind.GetInt32(), 16);
            if (!values.All(float.IsFinite)) return (null, "This skin's bind matrices are not numbers.");
            if (values.Length < joints.Length * 16) return (null, "This skin has fewer bind matrices than joints.");
            for (var joint = 0; joint < joints.Length; joint++) inverse[joint] = Matrix(values.AsSpan(joint * 16, 16));
        }

        var meshes = Items(root, "meshes");
        var parts = new List<Part>();
        long vertices = 0, indexTotal = 0;
        foreach (var index in order)
        {
            var node = Items(root, "nodes")[index];
            if (!node.TryGetProperty("mesh", out var meshIndex)) continue;
            // Only the first skin is posed, which is also all the inspector vouches for.
            var skinned = node.TryGetProperty("skin", out var which) && which.GetInt32() == 0;
            if (meshIndex.GetInt32() is var shape && (shape < 0 || shape >= meshes.Length)) throw new InvalidDataException("This model names a mesh it does not have.");
            foreach (var primitive in Items(meshes[shape], "primitives"))
            {
                if (primitive.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4) continue;
                if (!primitive.TryGetProperty("attributes", out var attributes) || !attributes.TryGetProperty("POSITION", out var position)) continue;
                var flat = reader.Floats(position.GetInt32(), 3);
                if (!flat.All(float.IsFinite)) throw new InvalidDataException("This model has vertices that are nowhere.");
                var count = flat.Length / 3;
                vertices += count;
                if (vertices > MaxVertices) throw new InvalidDataException("This model has too many vertices to pose here.");
                var positions = new Vector3[count];
                for (var i = 0; i < count; i++) positions[i] = new Vector3(flat[i * 3], flat[i * 3 + 1], flat[i * 3 + 2]);

                var indices = primitive.TryGetProperty("indices", out var indexAccessor)
                    ? reader.Integers(indexAccessor.GetInt32(), 1)
                    : [.. Enumerable.Range(0, count)];
                indexTotal += indices.Length;
                if (indexTotal > MaxIndices) throw new InvalidDataException("This model has too many triangles to pose here.");
                if (indices.Any(x => x < 0 || x >= count)) throw new InvalidDataException("This model's triangles name vertices it does not have.");

                var sets = 0;
                if (skinned)
                    while (sets < 4 && attributes.TryGetProperty($"JOINTS_{sets}", out _) && attributes.TryGetProperty($"WEIGHTS_{sets}", out _)) sets++;
                var influences = sets * 4;
                var boundTo = new ushort[count * influences];
                var weights = new float[count * influences];
                for (var set = 0; set < sets; set++)
                {
                    var names = reader.Integers(attributes.GetProperty($"JOINTS_{set}").GetInt32(), 4);
                    var amounts = reader.Floats(attributes.GetProperty($"WEIGHTS_{set}").GetInt32(), 4);
                    if (names.Length < count * 4 || amounts.Length < count * 4) throw new InvalidDataException("This model's skin weights do not cover every vertex.");
                    for (var vertex = 0; vertex < count; vertex++)
                        for (var part = 0; part < 4; part++)
                        {
                            var joint = names[vertex * 4 + part];
                            var weight = amounts[vertex * 4 + part];
                            if (joint < 0 || joint >= joints.Length || !float.IsFinite(weight) || weight <= 0) continue;
                            boundTo[vertex * influences + set * 4 + part] = (ushort)joint;
                            weights[vertex * influences + set * 4 + part] = weight;
                        }
                }
                parts.Add(new Part(index, positions, indices, influences, boundTo, weights));
            }
        }
        if (parts.Count == 0) return (null, "This model has nothing to draw.");
        return (new SkinnedModel { Nodes = nodes, Order = order, Joints = joints, InverseBind = inverse, Parts = [.. parts] }, null);
    }

    private static Node[] ReadNodes(JsonElement root)
    {
        var items = Items(root, "nodes");
        var parents = new int[items.Length];
        System.Array.Fill(parents, -1);
        for (var index = 0; index < items.Length; index++)
            foreach (var child in Items(items[index], "children"))
                if (child.GetInt32() is var known && known >= 0 && known < items.Length && known != index) parents[known] = index;

        var nodes = new Node[items.Length];
        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var (translation, rotation, scale) = (Vector3.Zero, Quaternion.Identity, Vector3.One);
            if (item.TryGetProperty("matrix", out var matrix))
            {
                if (!Matrix4x4.Decompose(Matrix(Numbers(matrix, 16)), out scale, out rotation, out translation))
                    throw new InvalidDataException("A node in this model has a transform that cannot be taken apart.");
            }
            else
            {
                if (item.TryGetProperty("translation", out var t)) { var v = Numbers(t, 3); translation = new Vector3(v[0], v[1], v[2]); }
                if (item.TryGetProperty("rotation", out var r)) { var v = Numbers(r, 4); rotation = Quaternion.Normalize(new Quaternion(v[0], v[1], v[2], v[3])); }
                if (item.TryGetProperty("scale", out var s)) { var v = Numbers(s, 3); scale = new Vector3(v[0], v[1], v[2]); }
            }
            if (!float.IsFinite(translation.LengthSquared()) || !float.IsFinite(rotation.LengthSquared()) || !float.IsFinite(scale.LengthSquared()))
                throw new InvalidDataException("A node in this model has a transform that is not a number.");
            var name = item.TryGetProperty("name", out var text) && text.GetString() is { Length: > 0 } known ? known : $"Node {index}";
            nodes[index] = new Node(index, name, parents[index], translation, rotation, scale);
        }
        return nodes;
    }

    private static int[] ParentsFirst(Node[] nodes)
    {
        var children = nodes.ToLookup(node => node.Parent, node => node.Index);
        var order = new List<int>(nodes.Length);
        var waiting = new Queue<int>(children[-1]);
        while (waiting.TryDequeue(out var next))
        {
            order.Add(next);
            foreach (var child in children[next]) waiting.Enqueue(child);
        }
        // A node left out has itself among its own ancestors.
        if (order.Count != nodes.Length) throw new InvalidDataException("This model's nodes form a loop.");
        return [.. order];
    }

    private static Matrix4x4 Matrix(ReadOnlySpan<float> v) => new(
        v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15]);

    private static float[] Numbers(JsonElement list, int count)
    {
        var values = list.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        return values.Length == count && values.All(float.IsFinite) ? values : throw new InvalidDataException("A node in this model has a transform that cannot be read.");
    }

    internal static JsonElement[] Items(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];

    /// <summary>Reads typed values out of the binary chunk, refusing anything that would step outside it.</summary>
    private sealed class Accessors(JsonElement root, ReadOnlyMemory<byte> binary)
    {
        private readonly JsonElement[] accessors = Items(root, "accessors");
        private readonly JsonElement[] views = Items(root, "bufferViews");

        public float[] Floats(int index, int width)
        {
            var (at, stride, count, kind, normalized) = Locate(index, width);
            var span = binary.Span;
            var values = new float[count * width];
            for (var item = 0; item < count; item++)
                for (var part = 0; part < width; part++)
                {
                    var from = span[(at + item * stride + part * Size(kind))..];
                    values[item * width + part] = kind switch
                    {
                        5126 => BinaryPrimitives.ReadSingleLittleEndian(from),
                        5120 => normalized ? Math.Max((sbyte)from[0] / 127f, -1) : (sbyte)from[0],
                        5121 => normalized ? from[0] / 255f : from[0],
                        5122 => normalized ? Math.Max(BinaryPrimitives.ReadInt16LittleEndian(from) / 32767f, -1) : BinaryPrimitives.ReadInt16LittleEndian(from),
                        5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(from) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(from),
                        _ => BinaryPrimitives.ReadUInt32LittleEndian(from),
                    };
                }
            return values;
        }

        public int[] Integers(int index, int width)
        {
            var (at, stride, count, kind, _) = Locate(index, width);
            var span = binary.Span;
            var values = new int[count * width];
            for (var item = 0; item < count; item++)
                for (var part = 0; part < width; part++)
                {
                    var from = span[(at + item * stride + part * Size(kind))..];
                    values[item * width + part] = kind switch
                    {
                        5121 => from[0],
                        5123 => BinaryPrimitives.ReadUInt16LittleEndian(from),
                        5125 => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(from)),
                        _ => throw new InvalidDataException("This model indexes its mesh with a type that is not a whole number."),
                    };
                }
            return values;
        }

        private (int At, int Stride, int Count, int Kind, bool Normalized) Locate(int index, int width)
        {
            if (index < 0 || index >= accessors.Length) throw new InvalidDataException("This model names data it does not have.");
            var accessor = accessors[index];
            if (accessor.TryGetProperty("sparse", out _)) throw new InvalidDataException("This model stores its mesh sparsely, which is not read here.");
            if (!accessor.TryGetProperty("bufferView", out var viewIndex) || viewIndex.GetInt32() is var which && (which < 0 || which >= views.Length))
                throw new InvalidDataException("This model's mesh is compressed, so it cannot be posed here.");
            var expected = width switch { 1 => "SCALAR", 3 => "VEC3", 4 => "VEC4", _ => "MAT4" };
            if (accessor.GetProperty("type").GetString() != expected) throw new InvalidDataException("This model's mesh data has an unexpected shape.");
            var view = views[viewIndex.GetInt32()];
            var kind = accessor.GetProperty("componentType").GetInt32();
            var count = accessor.GetProperty("count").GetInt32();
            long tight = Size(kind) * width;
            long stride = view.TryGetProperty("byteStride", out var declared) ? declared.GetInt32() : tight;
            long start = view.TryGetProperty("byteOffset", out var viewOffset) ? viewOffset.GetInt64() : 0;
            long length = view.GetProperty("byteLength").GetInt64();
            long offset = accessor.TryGetProperty("byteOffset", out var own) ? own.GetInt64() : 0;
            if (count < 0 || stride < tight || start < 0 || offset < 0 || length < 0 || start + length > binary.Length
                || (count > 0 && offset + (count - 1) * stride + tight > length))
                throw new InvalidDataException("This model's mesh data runs past the end of its file.");
            var normalized = accessor.TryGetProperty("normalized", out var flag) && flag.GetBoolean();
            return ((int)(start + offset), (int)stride, count, kind, normalized);
        }

        private static int Size(int kind) => kind switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            5125 or 5126 => 4,
            _ => throw new InvalidDataException("This model's mesh data has an unknown number type."),
        };
    }
}
