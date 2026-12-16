using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Where an object sits in a scene still, worked out on the service from the
/// still's frozen snapshot. It mirrors how the viewport draws a still: the
/// orbit camera of <c>sceneFraming.ts</c>, three.js's XYZ Euler turns, and the
/// stand-in figure's posed bounds. <c>fixtures/scene-blocking/projection.json</c>
/// holds both sides to the same numbers: <c>unit/sceneBlocking.test.ts</c>
/// checks it against three.js, and <c>SceneBlockingTests</c> checks this class
/// against it.
/// </summary>
internal static class SceneFraming
{
    /// <summary>The still camera's near plane, as the viewport sets it.</summary>
    internal const double Near = 0.01;

    /// <summary>
    /// A posed stand-in figure's bounds at height 1, as min X, Y, Z then max X,
    /// Y, Z around its origin. Measured from the figure the viewport draws;
    /// a pose the studio does not know is drawn, and measured, as Neutral.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, double[]> PersonExtents = new Dictionary<string, double[]>(StringComparer.Ordinal)
    {
        ["Neutral"] = [-0.179659, -0.5, -0.090354, 0.179659, 0.5, 0.090354],
        ["Walking"] = [-0.16509, -0.5, -0.265537, 0.16509, 0.492539, 0.265537],
        ["Running"] = [-0.160735, -0.5, -0.401194, 0.160735, 0.400037, 0.401194],
        ["Seated"] = [-0.167108, -0.5, -0.219347, 0.167108, 0.242857, 0.219347],
        ["Kneeling"] = [-0.179446, -0.5, -0.320656, 0.179446, 0.305706, 0.320656],
        ["Pointing"] = [-0.157723, -0.5, -0.224582, 0.157723, 0.5, 0.224582],
        ["Reaching"] = [-0.175853, -0.5, -0.097299, 0.175853, 0.726538, 0.097299],
        ["Conversation"] = [-0.175121, -0.5, -0.16875, 0.175121, 0.5, 0.16875],
        ["Prone"] = [-0.190173, -0.5, -0.611704, 0.190173, -0.302578, 0.611704],
    };

    internal readonly record struct Vector(double X, double Y, double Z)
    {
        public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector operator *(Vector a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        public double Dot(Vector other) => X * other.X + Y * other.Y + Z * other.Z;
        public Vector Cross(Vector other) => new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
        public double Length => Math.Sqrt(Dot(this));
        public Vector Normalized => Length == 0 ? this : this * (1 / Length);
        public static Vector From(IReadOnlyList<double> values) => new(values[0], values[1], values[2]);
    }

    /// <summary>A camera's position and axes: right, up, and back (it looks down -back).</summary>
    internal sealed record Camera(Vector Position, Vector Right, Vector Up, Vector Back, double TanHalfFieldOfView, double Aspect);

    /// <summary>An orbit camera as the viewport places it, with three.js's lookAt and +Y up.</summary>
    internal static Camera CameraFor(SceneCameraSummary camera, double aspect)
    {
        var target = Vector.From(camera.Target);
        var position = new Vector(
            target.X + camera.Distance * Math.Cos(camera.Pitch) * Math.Sin(camera.Yaw),
            target.Y + camera.Distance * Math.Sin(camera.Pitch),
            target.Z + camera.Distance * Math.Cos(camera.Pitch) * Math.Cos(camera.Yaw));
        var up = new Vector(0, 1, 0);
        var back = (position - target).Normalized;
        if (back.Length == 0) back = new Vector(0, 0, 1);
        var right = up.Cross(back);
        // Looking straight up or down: three.js nudges the view a hair along Z.
        if (right.Dot(right) == 0)
        {
            back = new Vector(back.X, back.Y, back.Z + 0.0001).Normalized;
            right = up.Cross(back);
        }
        right = right.Normalized;
        return new Camera(position, right, back.Cross(right), back,
            Math.Tan(camera.FieldOfView * Math.PI / 360), aspect);
    }

    /// <summary>A point in the camera's space: X right, Y up, and negative Z in front.</summary>
    internal static Vector ToView(Camera camera, Vector world)
    {
        var offset = world - camera.Position;
        return new Vector(offset.Dot(camera.Right), offset.Dot(camera.Up), offset.Dot(camera.Back));
    }

    /// <summary>A point in front of the camera as a fraction of the frame: 0,0 top left, 1,1 bottom right.</summary>
    internal static (double Across, double Down) ToFrame(Camera camera, Vector view)
    {
        var depth = -view.Z;
        var ndcX = view.X / depth / (camera.TanHalfFieldOfView * camera.Aspect);
        var ndcY = view.Y / depth / camera.TanHalfFieldOfView;
        return ((ndcX + 1) / 2, (1 - ndcY) / 2);
    }

    /// <summary>
    /// An object's own point placed in the scene: scaled, turned by three.js's
    /// default XYZ Euler order (the matrix Rx·Ry·Rz), then moved.
    /// </summary>
    internal static Vector ToWorld(Vector local, IReadOnlyList<double> position, IReadOnlyList<double> rotation, IReadOnlyList<double> scale)
    {
        var scaled = new Vector(local.X * scale[0], local.Y * scale[1], local.Z * scale[2]);
        return Rotate(scaled, rotation) + Vector.From(position);
    }

    internal static Vector Rotate(Vector v, IReadOnlyList<double> rotation)
    {
        double a = Math.Cos(rotation[0]), b = Math.Sin(rotation[0]);
        double c = Math.Cos(rotation[1]), d = Math.Sin(rotation[1]);
        double e = Math.Cos(rotation[2]), f = Math.Sin(rotation[2]);
        double ae = a * e, af = a * f, be = b * e, bf = b * f;
        return new Vector(
            c * e * v.X - c * f * v.Y + d * v.Z,
            (af + be * d) * v.X + (ae - bf * d) * v.Y - b * c * v.Z,
            (bf - ae * d) * v.X + (be + af * d) * v.Y + a * c * v.Z);
    }

    /// <summary>A box's eight corners, in the order the fixture lists them (X, then Y, then Z, low before high).</summary>
    internal static Vector[] Corners(Vector min, Vector max)
    {
        var corners = new List<Vector>(8);
        foreach (var x in new[] { min.X, max.X })
            foreach (var y in new[] { min.Y, max.Y })
                foreach (var z in new[] { min.Z, max.Z })
                    corners.Add(new Vector(x, y, z));
        return [.. corners];
    }

    /// <summary>How much of an object the still shows.</summary>
    /// <param name="Left">Left edge of the visible part, as a fraction of frame width.</param>
    /// <param name="Cropped">Frame edges the object crosses, and "camera" when part of it is behind the lens.</param>
    internal sealed record Framed(double Left, double Top, double Right, double Bottom, IReadOnlyList<string> Cropped)
    {
        public double CentreAcross => (Left + Right) / 2;
        public double CentreDown => (Top + Bottom) / 2;
        public double Width => Right - Left;
        public double Height => Bottom - Top;
    }

    /// <summary>
    /// Where a box of world-space corners appears in the frame, or why it does
    /// not: "behind the camera" or "outside the frame". Edges that pass behind
    /// the lens are cut at the near plane, so a wall the camera stands beside
    /// is framed by the part in front of it, not by a corner projected through
    /// the lens.
    /// </summary>
    internal static (Framed? Framed, string? Missing) Frame(Camera camera, IReadOnlyList<Vector> worldCorners)
    {
        var view = worldCorners.Select(corner => ToView(camera, corner)).ToArray();
        bool InFront(Vector point) => point.Z < -Near;
        var points = view.Where(InFront).ToList();
        if (points.Count == 0) return (null, "behind the camera");
        var behind = points.Count < view.Length;
        if (behind)
        {
            for (var i = 0; i < 8; i++)
                for (var bit = 1; bit < 8; bit <<= 1)
                {
                    var j = i | bit;
                    if (j == i || InFront(view[i]) == InFront(view[j])) continue;
                    var t = (-Near - view[i].Z) / (view[j].Z - view[i].Z);
                    var cut = view[i] + (view[j] - view[i]) * t;
                    points.Add(new Vector(cut.X, cut.Y, -Near - 1e-9));
                }
        }
        var framed = points.Select(point => ToFrame(camera, point)).ToArray();
        double left = framed.Min(p => p.Across), right = framed.Max(p => p.Across);
        double top = framed.Min(p => p.Down), bottom = framed.Max(p => p.Down);
        if (right <= 0 || left >= 1 || bottom <= 0 || top >= 1) return (null, "outside the frame");
        var cropped = new List<string>();
        if (left < 0) cropped.Add("left");
        if (right > 1) cropped.Add("right");
        if (top < 0) cropped.Add("top");
        if (bottom > 1) cropped.Add("bottom");
        if (behind) cropped.Add("camera");
        return (new Framed(Math.Max(0, left), Math.Max(0, top), Math.Min(1, right), Math.Min(1, bottom), cropped), null);
    }

    /// <summary>The Sketch facings, as the viewer sees a figure: toward the camera, away, or turned to frame left or right.</summary>
    internal static readonly string[] Facings = ["Front", "Three-quarter left", "Three-quarter right", "Profile left", "Profile right", "Back"];

    /// <summary>
    /// Which way a figure faces as the still shows it, snapped to a Sketch
    /// facing. The figure faces its own +Z. Measured on the floor plane from
    /// the line toward the camera: within 25 degrees is Front, within 65 is a
    /// three-quarter turn, within 115 is profile, and beyond that is Back.
    /// Left and right are the viewer's: a figure looking toward frame right is
    /// "Profile right". A figure tipped so far that it faces up or down has no
    /// facing.
    /// </summary>
    internal static string? FacingFor(Camera camera, Vector centre, IReadOnlyList<double> rotation)
    {
        var forward = Rotate(new Vector(0, 0, 1), rotation);
        var flatForward = new Vector(forward.X, 0, forward.Z);
        if (flatForward.Length < 0.35) return null;
        var toCamera = camera.Position - centre;
        var flatToCamera = new Vector(toCamera.X, 0, toCamera.Z);
        if (flatToCamera.Length == 0) return null;
        flatToCamera = flatToCamera.Normalized;
        flatForward = flatForward.Normalized;
        var frameRight = new Vector(0, 1, 0).Cross(flatToCamera).Normalized;
        var degrees = Math.Atan2(flatForward.Dot(frameRight), flatForward.Dot(flatToCamera)) * 180 / Math.PI;
        var turn = Math.Abs(degrees);
        var side = degrees > 0 ? "right" : "left";
        return turn <= 25 ? "Front" : turn <= 65 ? $"Three-quarter {side}" : turn <= 115 ? $"Profile {side}" : "Back";
    }
}
