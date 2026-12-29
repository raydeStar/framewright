using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>
/// A plain clay picture of a posed character, drawn on the processor.
///
/// It exists so a pose can be looked at without opening an engine, a browser or
/// the graphics card: one sheet, a row for each side it is seen from and a column
/// for each moment. The character's left limbs are warm and its right limbs are
/// cool, so a swapped arm shows. Surface stretched to more than twice its rest
/// length can be drawn red.
/// </summary>
internal static class CharacterPicture
{
    public static readonly string[] Views = ["front", "left", "right", "back", "three-quarter", "top"];
    public const int MaxCells = 24;
    /// <summary>Cells times their height squared: a full sheet at an ordinary size, or a few large ones.</summary>
    public const long MaxArea = 5_000_000;
    private const int Over = 2;

    internal sealed record Shot(string Label, Vector3[][] Surface, (Vector3 From, Vector3 To)[] Bones);

    public static byte[] Sheet(CharacterBody body, IReadOnlyList<Shot> shots, IReadOnlyList<string> views, int cellHeight, bool showBones, bool showStretch)
    {
        var sides = SideOf(body);
        var restSurface = showStretch ? Rest(body) : null;
        var frames = views.Select(view => Camera(body, view)).ToArray();

        // One scale for the whole sheet, so a figure that grows or drifts is seen to.
        var windows = frames.Select(camera => Window(shots, camera, body)).ToArray();
        var scale = windows.Min(window => (cellHeight - 34) / window.Height);
        var width = (int)Math.Clamp(windows.Max(window => window.Width) * scale + 24, cellHeight * 0.45, cellHeight * 2);
        scale = Math.Min(scale, windows.Min(window => (width - 24) / window.Width));

        var (sheetWidth, sheetHeight) = (width * shots.Count, cellHeight * views.Count);
        var pixels = new byte[sheetWidth * sheetHeight * 3];
        // A cell is drawn at twice its size, so only a few are in hand at once.
        Parallel.For(0, shots.Count * views.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, cell =>
        {
            var (column, row) = (cell % shots.Count, cell / shots.Count);
            var picture = Draw(body, shots[column], frames[row], windows[row], scale, width, cellHeight, sides, restSurface, showBones, views[row] == "top");
            Text(picture, width, cellHeight, 8, 7, $"{views[row]} {shots[column].Label}".ToUpperInvariant());
            for (var y = 0; y < cellHeight; y++)
                Buffer.BlockCopy(picture, y * width * 3, pixels, ((row * cellHeight + y) * sheetWidth + column * width) * 3, width * 3);
        });
        return Png(pixels, sheetWidth, sheetHeight);
    }

    private readonly record struct Axes(Vector3 Right, Vector3 Up, Vector3 Towards);
    private readonly record struct Bounds(float Left, float Bottom, float Width, float Height);

    private static Axes Camera(CharacterBody body, string view)
    {
        var (left, up, forward) = (body.Left, Vector3.UnitY, body.Forward);
        var towards = view switch
        {
            "front" => forward,
            "back" => -forward,
            "left" => left,
            "right" => -left,
            "top" => up,
            _ => Vector3.Normalize(forward + left * 0.8f + up * 0.35f),
        };
        var right = view == "top" ? left : Vector3.Normalize(Vector3.Cross(up, towards));
        return new Axes(right, Vector3.Cross(towards, right), towards);
    }

    private static Bounds Window(IReadOnlyList<Shot> shots, Axes camera, CharacterBody body)
    {
        var (minX, minY, maxX, maxY) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        void See(Vector3 point)
        {
            var (x, y) = (Vector3.Dot(point, camera.Right), Vector3.Dot(point, camera.Up));
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }
        foreach (var shot in shots) foreach (var part in shot.Surface) foreach (var point in part) See(point);
        See(body.Rest("hips") with { Y = body.FloorY });
        var pad = 0.02f * body.Height;
        return new Bounds(minX - pad, minY - pad, Math.Max(maxX - minX + 2 * pad, 1e-4f), Math.Max(maxY - minY + 2 * pad, 1e-4f));
    }

    private static byte[] Draw(CharacterBody body, Shot shot, Axes camera, Bounds window, float scale, int width, int height, byte[][] sides,
        Vector3[][]? rest, bool showBones, bool fromAbove)
    {
        int wide = width * Over, high = height * Over;
        var colour = new Vector3[wide * high];
        var depth = new float[wide * high];
        Array.Fill(depth, float.MinValue);
        var size = scale * Over;
        var offsetX = (wide - window.Width * size) / 2 - window.Left * size;
        var bottom = high - 8 * Over + window.Bottom * size;
        Vector3 Place(Vector3 point) => new(Vector3.Dot(point, camera.Right) * size + offsetX, bottom - Vector3.Dot(point, camera.Up) * size, Vector3.Dot(point, camera.Towards));

        var floorRow = fromAbove ? int.MaxValue : (int)(bottom - body.FloorY * camera.Up.Y * size);
        for (var y = 0; y < high; y++)
            Array.Fill(colour, y > floorRow ? new Vector3(0.155f, 0.165f, 0.18f) : new Vector3(0.105f, 0.112f, 0.125f), y * wide, wide);
        if (floorRow >= 0 && floorRow < high) Array.Fill(colour, new Vector3(0.42f, 0.45f, 0.5f), floorRow * wide, wide);

        var light = Vector3.Normalize(camera.Towards + camera.Up * 0.7f - camera.Right * 0.55f);
        for (var which = 0; which < shot.Surface.Length; which++)
        {
            var points = shot.Surface[which];
            var indices = body.Model.Parts[which].Indices;
            var normals = new Vector3[points.Length];
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                var normal = Vector3.Cross(points[indices[i + 1]] - points[indices[i]], points[indices[i + 2]] - points[indices[i]]);
                normals[indices[i]] += normal; normals[indices[i + 1]] += normal; normals[indices[i + 2]] += normal;
            }
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                var (ia, ib, ic) = (indices[i], indices[i + 1], indices[i + 2]);
                var (a, b, c) = (Place(points[ia]), Place(points[ib]), Place(points[ic]));
                var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (Math.Abs(area) < 1e-6f || !float.IsFinite(area)) continue;
                var clay = rest is not null && Stretch(rest[which], points, ia, ib, ic, body.Height) > 2 ? new Vector3(0.95f, 0.22f, 0.18f)
                    : sides[which][ia] switch { 1 => new Vector3(0.86f, 0.66f, 0.5f), 2 => new Vector3(0.5f, 0.68f, 0.84f), _ => new Vector3(0.74f, 0.73f, 0.7f) };
                float Shade(int vertex)
                {
                    var normal = CharacterBody.Unit(normals[vertex], camera.Towards);
                    if (Vector3.Dot(normal, camera.Towards) < 0) normal = -normal;
                    return 0.28f + 0.72f * Math.Max(0, Vector3.Dot(normal, light));
                }
                var (sa, sb, sc) = (Shade(ia), Shade(ib), Shade(ic));
                var (x0, x1) = (Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), Math.Min(wide - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X)))));
                var (y0, y1) = (Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), Math.Min(high - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y)))));
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++)
                    {
                        var (px, py) = (x + 0.5f, y + 0.5f);
                        var wb = ((px - a.X) * (c.Y - a.Y) - (py - a.Y) * (c.X - a.X)) / area;
                        var wc = ((b.X - a.X) * (py - a.Y) - (b.Y - a.Y) * (px - a.X)) / area;
                        var wa = 1 - wb - wc;
                        if (wa < 0 || wb < 0 || wc < 0) continue;
                        var z = a.Z * wa + b.Z * wb + c.Z * wc;
                        var at = y * wide + x;
                        if (z <= depth[at]) continue;
                        depth[at] = z;
                        colour[at] = clay * (sa * wa + sb * wb + sc * wc);
                    }
            }
        }

        if (showBones)
            foreach (var (from, to) in shot.Bones)
            {
                var (a, b) = (Place(from), Place(to));
                var steps = (int)Math.Clamp(Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y)), 1, 8000);
                for (var step = 0; step <= steps; step++)
                {
                    var at = Vector3.Lerp(a, b, step / (float)steps);
                    var thick = step < 4 ? 3 : 1;
                    for (var dy = -thick; dy <= thick; dy++)
                        for (var dx = -thick; dx <= thick; dx++)
                            if ((int)at.X + dx is var x && (int)at.Y + dy is var y && x >= 0 && x < wide && y >= 0 && y < high) colour[y * wide + x] = new Vector3(0.98f, 0.86f, 0.25f);
                }
            }

        var result = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var sum = Vector3.Zero;
                for (var dy = 0; dy < Over; dy++) for (var dx = 0; dx < Over; dx++) sum += colour[(y * Over + dy) * wide + x * Over + dx];
                sum = Vector3.Clamp(sum / (Over * Over), Vector3.Zero, Vector3.One) * 255;
                var at = (y * width + x) * 3;
                if (x == 0 || y == 0) sum *= 0.5f;
                result[at] = (byte)sum.X; result[at + 1] = (byte)sum.Y; result[at + 2] = (byte)sum.Z;
            }
        return result;
    }

    /// <summary>The most one triangle's edges grew from rest. Edges too short to matter answer 1.</summary>
    internal static float Stretch(Vector3[] rest, Vector3[] now, int a, int b, int c, float height)
    {
        float Edge(int from, int to)
        {
            var (before, after) = (Vector3.Distance(rest[from], rest[to]), Vector3.Distance(now[from], now[to]));
            return after - before < 0.012f * height ? 1 : after / Math.Max(before, 0.002f * height);
        }
        return Math.Max(Edge(a, b), Math.Max(Edge(b, c), Edge(c, a)));
    }

    private static Vector3[][] Rest(CharacterBody body)
    {
        var held = body.Capture();
        body.Reset();
        var rest = body.Skin();
        body.Show(held);
        return rest;
    }

    /// <summary>For every vertex, 1 when the bone that holds it most is on the left, 2 on the right.</summary>
    private static byte[][] SideOf(CharacterBody body)
    {
        var nodes = new byte[body.Model.Nodes.Length];
        foreach (var index in body.Model.Order)
        {
            var parent = body.Model.Nodes[index].Parent;
            nodes[index] = parent >= 0 ? nodes[parent] : (byte)0;
            foreach (var part in new[] { "clavicle", "upperArm", "upperLeg" })
                foreach (var side in HumanoidMap.Sides)
                    if (body.Map.Roles.TryGetValue(HumanoidMap.Role(side, part), out var known) && known == index) nodes[index] = (byte)(side == "left" ? 1 : 2);
        }
        return [.. body.Model.Parts.Select(part =>
        {
            var sides = new byte[part.Positions.Length];
            for (var vertex = 0; vertex < sides.Length; vertex++) sides[vertex] = nodes[body.Holder(part, vertex)];
            return sides;
        })];
    }

    // ---- a very small typeface, three by five ----

    private const string Glyphs =
        "A:010101111101101 B:110101110101110 C:011100100100011 D:110101101101110 E:111100110100111 F:111100110100100 G:011100101101011 H:101101111101101 "
        + "I:111010010010111 J:001001001101010 K:101101110101101 L:100100100100111 M:101111111101101 N:110101101101101 O:010101101101010 P:110101110100100 "
        + "Q:010101101110011 R:110101110101101 S:011100010001110 T:111010010010010 U:101101101101111 V:101101101101010 W:101101111111101 X:101101010101101 "
        + "Y:101101010010010 Z:111001010100111 0:111101101101111 1:010110010010111 2:110001010100111 3:110001010001110 4:101101111001001 5:111100110001110 "
        + "6:011100111101111 7:111001010010010 8:111101111101111 9:111101111001110 .:000000000000010 -:000000111000000";

    private static readonly Dictionary<char, string> Face = Glyphs.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(entry => entry[0], entry => entry[2..]);

    private static void Text(byte[] picture, int width, int height, int left, int top, string text)
    {
        const int Size = 2;
        foreach (var letter in text)
        {
            if (left + 3 * Size >= width) return;
            if (Face.TryGetValue(letter, out var shape))
                for (var dot = 0; dot < 15 * Size * Size; dot++)
                {
                    var (x, y) = (dot % (3 * Size), dot / (3 * Size));
                    if (shape[y / Size * 3 + x / Size] != '1' || top + y >= height) continue;
                    var at = ((top + y) * width + left + x) * 3;
                    picture[at] = picture[at + 1] = picture[at + 2] = 235;
                }
            left += 4 * Size;
        }
    }

    // ---- a PNG, which needs nothing but a compressor and a checksum ----

    private static byte[] Png(byte[] rgb, int width, int height)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 2);
        Chunk(output, "IHDR"u8, header);
        using (var body = new MemoryStream())
        {
            using (var packed = new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true))
            {
                var line = new byte[1 + width * 3];
                line[0] = 1; // Each pixel as its difference from the one before it.
                for (var y = 0; y < height; y++)
                {
                    var from = y * width * 3;
                    for (var x = 0; x < width * 3; x++) line[x + 1] = (byte)(rgb[from + x] - (x >= 3 ? rgb[from + x - 3] : 0));
                    packed.Write(line);
                }
            }
            Chunk(output, "IDAT"u8, body.ToArray());
        }
        Chunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static void Chunk(Stream output, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> content)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
        output.Write(number); output.Write(kind); output.Write(content);
        var check = uint.MaxValue;
        foreach (var part in kind) check = Table[(byte)(check ^ part)] ^ check >> 8;
        foreach (var part in content) check = Table[(byte)(check ^ part)] ^ check >> 8;
        BinaryPrimitives.WriteUInt32BigEndian(number, ~check);
        output.Write(number);
    }

    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(value =>
    {
        var entry = (uint)value;
        for (var bit = 0; bit < 8; bit++) entry = (entry & 1) != 0 ? 0xEDB88320 ^ entry >> 1 : entry >> 1;
        return entry;
    })];
}
