using System.Numerics;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services.Characters;

/// <summary>Where every node of a model is at one moment, as local transforms.</summary>
internal sealed record BodyFrame(Vector3[] Translations, Quaternion[] Rotations, Vector3[] Scales);

/// <summary>
/// A pose with every default filled in, in terms that can be blended: a pose
/// that points a leg and one that plants a foot meet halfway without a jump.
/// Directions are in the body's own axes (left, up, forward).
/// </summary>
internal sealed record ResolvedPose(
    Vector3 Hips, Quaternion HipsTurn, Quaternion Spine, Quaternion Head, ResolvedArm Left, ResolvedArm Right, ResolvedLeg LeftLeg, ResolvedLeg RightLeg);
internal sealed record ResolvedArm(Vector3 Upper, Vector3 Fore, float Curl);
internal sealed record ResolvedLeg(Vector3 Foot, Quaternion FootTurn, float Pitch, Vector3 Knee);

/// <summary>
/// Bends one humanoid. A pose is stated in directions and distances of the body,
/// never in bone axes, so it means the same thing on a skeleton built with its
/// arms out as on one built with them down, and on a tall figure as on a goblin.
///
/// Two-bone limbs are solved exactly, with the elbow or knee held to the side it
/// naturally bends towards. Nothing here is stored; the same model and the same
/// pose give the same numbers every time.
/// </summary>
internal sealed class CharacterBody
{
    private const float StraightEnough = 0.05f;
    private readonly SkinnedModel model;
    private readonly Vector3[] translations;
    private readonly Quaternion[] rotations;
    private readonly Vector3[] scales;
    private readonly Matrix4x4[] world;
    private readonly Quaternion[] turned;
    private readonly Matrix4x4[] restWorld;
    private readonly Quaternion[] restTurned;
    private readonly Quaternion frame;

    public HumanoidMap Map { get; }
    public SkinnedModel Model => model;
    public Vector3 Left { get; }
    public Vector3 Forward { get; }
    public float FloorY { get; }
    public float Height { get; }
    public float LegLength { get; }
    public float ArmLength { get; }
    /// <summary>False when the toes point away from the way the hips say is forward: left and right are swapped.</summary>
    public bool FacesItsToes { get; }
    /// <summary>The back of each heel at rest, which is what a foot rocks on when its toes lift.</summary>
    private readonly Dictionary<string, Vector3> heels = new(StringComparer.Ordinal);

    public CharacterBody(SkinnedModel model, HumanoidMap map)
    {
        this.model = model;
        Map = map;
        var count = model.Nodes.Length;
        translations = new Vector3[count]; rotations = new Quaternion[count]; scales = new Vector3[count];
        world = new Matrix4x4[count]; turned = new Quaternion[count];
        Reset();
        restWorld = [.. world];
        restTurned = [.. turned];

        var across = Rest("leftUpperLeg") - Rest("rightUpperLeg");
        across.Y = 0;
        Left = across.LengthSquared() < 1e-12f ? Vector3.UnitX : Vector3.Normalize(across);
        Forward = Vector3.Cross(Left, Vector3.UnitY);
        frame = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            Left.X, Left.Y, Left.Z, 0, 0, 1, 0, 0, Forward.X, Forward.Y, Forward.Z, 0, 0, 0, 0, 1)));

        var skinned = Skin();
        var low = float.MaxValue; var high = float.MinValue;
        foreach (var part in skinned)
            foreach (var point in part) { low = Math.Min(low, point.Y); high = Math.Max(high, point.Y); }
        FloorY = low; Height = Math.Max(high - low, 1e-4f);
        foreach (var side in HumanoidMap.Sides)
        {
            var sole = SoleOf(side, skinned);
            if (sole.Length > 0) heels[side] = sole.MinBy(point => Vector3.Dot(point.At, Forward)).At;
        }
        LegLength = (Length("left", "upperLeg", "lowerLeg", "foot") + Length("right", "upperLeg", "lowerLeg", "foot")) / 2;
        ArmLength = (Length("left", "upperArm", "lowerArm", "hand") + Length("right", "upperArm", "lowerArm", "hand")) / 2;
        FacesItsToes = !HumanoidMap.Sides.All(side => Map.Has(HumanoidMap.Role(side, "toe")))
            || HumanoidMap.Sides.Sum(side => Vector3.Dot(Rest(HumanoidMap.Role(side, "toe")) - Rest(HumanoidMap.Role(side, "foot")), Forward)) > 0;
    }

    /// <summary>The points of one foot that rest lowest: its sole.</summary>
    public (int Part, int Vertex, Vector3 At)[] SoleOf(string side, Vector3[][] rest)
    {
        var foot = Map[HumanoidMap.Role(side, "foot")];
        var under = new bool[model.Nodes.Length];
        foreach (var index in model.Order) under[index] = index == foot || model.Nodes[index].Parent is var parent && parent >= 0 && under[parent];
        var found = new List<(int Part, int Vertex, Vector3 At)>();
        for (var which = 0; which < rest.Length; which++)
            for (var vertex = 0; vertex < rest[which].Length; vertex++)
                if (under[Holder(model.Parts[which], vertex)]) found.Add((which, vertex, rest[which][vertex]));
        if (found.Count == 0) return [];
        var low = found.Min(point => point.At.Y);
        return [.. found.Where(point => point.At.Y <= low + 0.006f * Height)];
    }

    /// <summary>The node that holds a vertex most.</summary>
    public int Holder(SkinnedModel.Part part, int vertex)
    {
        var (best, most) = (part.NodeIndex, 0f);
        for (var k = 0; k < part.Influences; k++)
            if (part.Weights[vertex * part.Influences + k] is var weight && weight > most) (best, most) = (model.Joints[part.Joints[vertex * part.Influences + k]], weight);
        return best;
    }

    public Vector3 Rest(string role) => restWorld[Map[role]].Translation;
    public Vector3 Rest(int node) => restWorld[node].Translation;
    public Vector3 At(string role) => world[Map[role]].Translation;
    public Vector3 At(int node) => world[node].Translation;
    public Matrix4x4 World(int node) => world[node];

    public float Length(string side, string a, string b, string c) =>
        Vector3.Distance(Rest(HumanoidMap.Role(side, a)), Rest(HumanoidMap.Role(side, b)))
        + Vector3.Distance(Rest(HumanoidMap.Role(side, b)), Rest(HumanoidMap.Role(side, c)));

    /// <summary>From the scene into the body's own left, up and forward.</summary>
    public Vector3 ToBody(Vector3 direction) => Vector3.Transform(direction, Quaternion.Inverse(frame));
    public Vector3 FromBody(Vector3 direction) => Vector3.Transform(direction, frame);

    public void Reset()
    {
        foreach (var node in model.Nodes) (translations[node.Index], rotations[node.Index], scales[node.Index]) = (node.Translation, node.Rotation, node.Scale);
        Place();
    }

    public void Show(BodyFrame shown)
    {
        shown.Translations.CopyTo(translations, 0); shown.Rotations.CopyTo(rotations, 0); shown.Scales.CopyTo(scales, 0);
        Place();
    }

    public BodyFrame Capture() => new([.. translations], [.. rotations], [.. scales]);

    private void Place()
    {
        foreach (var index in model.Order)
        {
            var local = Matrix4x4.CreateScale(scales[index]) * Matrix4x4.CreateFromQuaternion(rotations[index]) * Matrix4x4.CreateTranslation(translations[index]);
            var parent = model.Nodes[index].Parent;
            world[index] = parent < 0 ? local : local * world[parent];
            turned[index] = parent < 0 ? rotations[index] : Quaternion.Normalize(turned[parent] * rotations[index]);
        }
    }

    /// <summary>The drawn surface as it is now, one list of points per part.</summary>
    public Vector3[][] Skin()
    {
        var bones = new Matrix4x4[model.Joints.Length];
        for (var joint = 0; joint < bones.Length; joint++) bones[joint] = model.InverseBind[joint] * world[model.Joints[joint]];
        var result = new Vector3[model.Parts.Length][];
        for (var which = 0; which < result.Length; which++)
        {
            var part = model.Parts[which];
            var points = new Vector3[part.Positions.Length];
            Parallel.For(0, (points.Length + 4095) / 4096, block =>
            {
                for (var i = block * 4096; i < Math.Min(points.Length, (block + 1) * 4096); i++) points[i] = SkinPoint(part, i, bones);
            });
            result[which] = points;
        }
        return result;
    }

    /// <summary>Only the named vertices, for following a sole through a whole motion.</summary>
    public Vector3 SkinOne(int part, int vertex)
    {
        var from = model.Parts[part];
        var sum = Vector3.Zero; var total = 0f;
        for (var k = 0; k < from.Influences; k++)
        {
            var weight = from.Weights[vertex * from.Influences + k];
            if (weight <= 0) continue;
            var joint = from.Joints[vertex * from.Influences + k];
            sum += Vector3.Transform(from.Positions[vertex], model.InverseBind[joint] * world[model.Joints[joint]]) * weight;
            total += weight;
        }
        return total > 0 ? sum / total : Vector3.Transform(from.Positions[vertex], world[from.NodeIndex]);
    }

    private Vector3 SkinPoint(SkinnedModel.Part part, int vertex, Matrix4x4[] bones)
    {
        if (part.Influences == 0) return Vector3.Transform(part.Positions[vertex], world[part.NodeIndex]);
        var sum = Vector3.Zero; var total = 0f;
        for (var k = 0; k < part.Influences; k++)
        {
            var weight = part.Weights[vertex * part.Influences + k];
            if (weight <= 0) continue;
            sum += Vector3.Transform(part.Positions[vertex], bones[part.Joints[vertex * part.Influences + k]]) * weight;
            total += weight;
        }
        return total > 0 ? sum / total : Vector3.Transform(part.Positions[vertex], world[part.NodeIndex]);
    }

    // ---- saying a pose ----

    private static Vector3 Vector(double[]? value, Vector3 otherwise) => value is null ? otherwise : new((float)value[0], (float)value[1], (float)value[2]);
    private static float Degrees(double value) => (float)(value * Math.PI / 180);
    private static Quaternion Turn(double[]? value) => value is null ? Quaternion.Identity : Quaternion.Normalize(
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, Degrees(value[1]))
        * Quaternion.CreateFromAxisAngle(Vector3.UnitX, Degrees(value[0]))
        * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Degrees(value[2])));
    private static Vector3 Sided(string side, Vector3 value) => side == "left" ? value : value with { X = -value.X };

    public ResolvedPose Resolve(CharacterPose pose, List<string>? notes = null)
    {
        var hips = Vector(pose.Hips, Vector3.Zero) * LegLength;
        var turn = Turn(pose.HipsTurn);
        return new ResolvedPose(hips, turn, Turn(pose.Spine), Turn(pose.Head),
            Arm("left", pose.LeftArm, notes), Arm("right", pose.RightArm, notes),
            Leg("left", pose.LeftLeg, hips, turn), Leg("right", pose.RightLeg, hips, turn));
    }

    private ResolvedArm Arm(string side, CharacterArmPose? pose, List<string>? notes)
    {
        var shoulder = Rest(HumanoidMap.Role(side, "upperArm"));
        var elbow = Rest(HumanoidMap.Role(side, "lowerArm"));
        var wrist = Rest(HumanoidMap.Role(side, "hand"));
        var restUpper = Unit(ToBody(elbow - shoulder), -Vector3.UnitY);
        var restFore = Unit(ToBody(wrist - elbow), restUpper);
        var curl = (float)(pose?.Curl ?? 0);
        if (pose?.Hand is { } hand)
        {
            // The shoulder itself rises as the arm goes up, so where the elbow
            // belongs is found by asking again from where the shoulder got to.
            var (upper, lower) = (Vector3.Distance(shoulder, elbow), Vector3.Distance(elbow, wrist));
            var target = Sided(side, Vector(hand, Vector3.Zero)) * (upper + lower);
            var direction = Unit(target, restUpper);
            var fore = direction;
            for (var pass = 0; pass < 4; pass++)
            {
                var risen = ShoulderShift(side, direction);
                var solved = Limb(risen, target, upper, lower, Sided(side, new Vector3(0.25f, -1, -0.35f)));
                direction = Unit(solved.Middle - risen, direction);
                fore = Unit(solved.End - solved.Middle, direction);
                if (pass == 3 && !solved.Reached) notes?.Add($"The {side} hand cannot reach that far: the arm is straight and still {Centimetres(solved.Short)} short.");
            }
            return new ResolvedArm(direction, fore, curl);
        }
        var given = pose?.Upper is null ? restUpper : Unit(Sided(side, Vector(pose.Upper, Vector3.Zero)), restUpper);
        return new ResolvedArm(given,
            pose?.Fore is null ? (pose?.Upper is null ? restFore : given) : Unit(Sided(side, Vector(pose.Fore, Vector3.Zero)), given), curl);
    }

    /// <summary>How far a raised arm lifts its own shoulder, in the chest's axes.</summary>
    private Vector3 ShoulderShift(string side, Vector3 upper)
    {
        if (!Map.Has(HumanoidMap.Role(side, "clavicle"))) return Vector3.Zero;
        var reach = ToBody(Rest(HumanoidMap.Role(side, "upperArm")) - Rest(HumanoidMap.Role(side, "clavicle")));
        return Vector3.Transform(reach, ClavicleTurn(side, upper)) - reach;
    }

    private static Quaternion ClavicleTurn(string side, Vector3 upper) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Math.Max(0, upper.Y) * Degrees(side == "left" ? 22 : -22));

    private ResolvedLeg Leg(string side, CharacterLegPose? pose, Vector3 hips, Quaternion turn)
    {
        var ahead = Vector3.Transform(Vector3.UnitZ, turn);
        ahead.Y = 0;
        ahead = Unit(ahead, Vector3.UnitZ);
        var outward = Vector3.Cross(Vector3.UnitY, ahead) * (side == "left" ? 1 : -1);
        var spread = Degrees(pose?.KneeOut ?? 0);
        // A little up as well as forward, so a leg held straight out still knows which way its knee is.
        var knee = ahead * MathF.Cos(spread) + outward * MathF.Sin(spread) + Vector3.UnitY * 0.35f;
        // A rig that already stands with its knees bent forward bends them the way it was built,
        // so a character asked for nothing stays exactly as it rests.
        if (pose?.KneeOut is null)
        {
            var (from, to) = (Rest(HumanoidMap.Role(side, "upperLeg")), Rest(HumanoidMap.Role(side, "foot")));
            var line = Unit(to - from, -Vector3.UnitY);
            var bent = Rest(HumanoidMap.Role(side, "lowerLeg")) - from;
            bent = ToBody(bent - line * Vector3.Dot(bent, line));
            var own = Math.Clamp((bent.Length() / LegLength - 0.004f) / 0.01f, 0, 1);
            if (bent.Z > 0 && own > 0) knee = Vector3.Lerp(Vector3.Normalize(knee), Vector3.Transform(Vector3.Normalize(bent), Between(Vector3.UnitZ, ahead)), own);
        }
        var pitch = Degrees(pose?.Pitch ?? 0);
        if (pose?.Thigh is null && pose?.Shin is null)
            return new ResolvedLeg(Sided(side, Vector(pose?.Foot, Vector3.Zero)) * LegLength, Quaternion.Identity, pitch, knee);

        var (top, middle, end) = (Rest(HumanoidMap.Role(side, "upperLeg")), Rest(HumanoidMap.Role(side, "lowerLeg")), Rest(HumanoidMap.Role(side, "foot")));
        var yaw = Quaternion.Normalize(Between(Vector3.UnitZ, ahead));
        var thigh = Vector3.Transform(Unit(Sided(side, Vector(pose.Thigh, -Vector3.UnitY)), -Vector3.UnitY), yaw);
        var shin = pose.Shin is null ? thigh : Vector3.Transform(Unit(Sided(side, Vector(pose.Shin, -Vector3.UnitY)), thigh), yaw);
        var root = Rest("hips");
        var joint = ToBody(root) + hips + Vector3.Transform(ToBody(top - root), turn);
        var kneeAt = joint + thigh * Vector3.Distance(top, middle);
        var ankle = kneeAt + shin * Vector3.Distance(middle, end);
        var bend = kneeAt - (joint + ankle) / 2;
        return new ResolvedLeg(ankle - ToBody(end), Between(Unit(ToBody(end - middle), -Vector3.UnitY), shin), pitch,
            bend.Length() > 0.02f * LegLength ? bend : knee);
    }

    public static ResolvedPose Blend(ResolvedPose a, ResolvedPose b, float t)
    {
        ResolvedArm Arm(ResolvedArm x, ResolvedArm y) => new(Swing(x.Upper, y.Upper, t), Swing(x.Fore, y.Fore, t), x.Curl + (y.Curl - x.Curl) * t);
        ResolvedLeg Leg(ResolvedLeg x, ResolvedLeg y) => new(Vector3.Lerp(x.Foot, y.Foot, t), Quaternion.Slerp(x.FootTurn, y.FootTurn, t),
            x.Pitch + (y.Pitch - x.Pitch) * t, Swing(Unit(x.Knee, Vector3.UnitZ), Unit(y.Knee, Vector3.UnitZ), t));
        return new ResolvedPose(Vector3.Lerp(a.Hips, b.Hips, t), Quaternion.Slerp(a.HipsTurn, b.HipsTurn, t), Quaternion.Slerp(a.Spine, b.Spine, t),
            Quaternion.Slerp(a.Head, b.Head, t), Arm(a.Left, b.Left), Arm(a.Right, b.Right), Leg(a.LeftLeg, b.LeftLeg), Leg(a.RightLeg, b.RightLeg));
    }

    /// <summary>A worked-out pose said again in the words an artist or a script uses.</summary>
    public CharacterPose Words(ResolvedPose pose)
    {
        static double[] Three(Vector3 value) => [Math.Round(value.X, 4), Math.Round(value.Y, 4), Math.Round(value.Z, 4)];
        static double[]? Turned(Quaternion q)
        {
            // The same order Turn builds them in: about up, then across, then along.
            var ahead = Vector3.Transform(Vector3.UnitZ, q);
            var lean = MathF.Asin(Math.Clamp(-ahead.Y, -1, 1));
            var turn = MathF.Atan2(ahead.X, ahead.Z);
            var rest = Quaternion.Inverse(Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean)) * q;
            var tilt = -2 * MathF.Atan2(rest.Z, rest.W);
            tilt -= MathF.Round(tilt / MathF.Tau) * MathF.Tau;
            double[] degrees = [.. new[] { lean, turn, tilt }.Select(angle => Math.Round(angle * 180 / Math.PI, 2))];
            return degrees.All(angle => angle == 0) ? null : degrees;
        }
        CharacterArmPose Arm(string side, ResolvedArm arm) => new(Three(Sided(side, arm.Upper)), Three(Sided(side, arm.Fore)), Curl: arm.Curl == 0 ? null : Math.Round(arm.Curl, 3));
        CharacterLegPose Leg(string side, ResolvedLeg leg)
        {
            // A foot that turned with its shin is said as a lift of the toes or heel, and the ankle stays where it was.
            var ahead = Vector3.Transform(Vector3.UnitZ, leg.FootTurn);
            var pitch = Math.Clamp(leg.Pitch + MathF.Atan2(ahead.Y, new Vector2(ahead.X, ahead.Z).Length()), Degrees(-90), Degrees(60));
            var foot = leg.Foot + Rolled(side, leg.Pitch, leg.FootTurn) - Rolled(side, pitch, Quaternion.Identity);
            var forward = Vector3.Transform(Vector3.UnitZ, pose.HipsTurn) with { Y = 0 };
            forward = Unit(forward, Vector3.UnitZ);
            var outward = Vector3.Cross(Vector3.UnitY, forward) * (side == "left" ? 1 : -1);
            var open = MathF.Atan2(Vector3.Dot(leg.Knee, outward), Vector3.Dot(leg.Knee, forward)) * 180 / MathF.PI;
            return new(Three(Sided(side, foot) / LegLength), Pitch: MathF.Abs(pitch) < 1e-4f ? null : Math.Round(pitch * 180 / Math.PI, 2),
                KneeOut: open is < -60 or > 90 ? null : Math.Round(open, 2));
        }
        return new CharacterPose(Three(pose.Hips / LegLength), Turned(pose.HipsTurn), Turned(pose.Spine), Turned(pose.Head),
            Arm("left", pose.Left), Arm("right", pose.Right), Leg("left", pose.LeftLeg), Leg("right", pose.RightLeg));
    }

    // ---- taking it ----

    public void Take(ResolvedPose pose, List<string>? notes = null)
    {
        Reset();
        var hips = Map["hips"];
        var parent = model.Nodes[hips].Parent;
        var place = world[hips].Translation + FromBody(pose.Hips);
        if (parent >= 0 && Matrix4x4.Invert(world[parent], out var back)) place = Vector3.Transform(place, back);
        translations[hips] = place;
        Place();
        TurnIn(hips, frame, pose.HipsTurn);
        Spread(Map.Spine, hips, pose.Spine);
        Spread(Map.Neck, Map["chest"], pose.Head);
        TakeArm("left", pose.Left);
        TakeArm("right", pose.Right);
        TakeLeg("left", pose.LeftLeg, notes);
        TakeLeg("right", pose.RightLeg, notes);
    }

    /// <summary>How far a node has turned since rest, carried into the body's axes.</summary>
    private Quaternion Carried(int node) => Quaternion.Normalize(turned[node] * Quaternion.Inverse(restTurned[node]) * frame);

    private void Spread(int[] chain, int from, Quaternion total)
    {
        if (chain.Length == 0 || total.IsIdentity) return;
        var share = Quaternion.Slerp(Quaternion.Identity, total, 1f / chain.Length);
        var before = from;
        foreach (var bone in chain) { TurnIn(bone, Carried(before), share); before = bone; }
    }

    private void TurnIn(int node, Quaternion axes, Quaternion turn) => TurnBy(node, axes * turn * Quaternion.Inverse(axes));

    private void TurnBy(int node, Quaternion by)
    {
        var parent = model.Nodes[node].Parent;
        var next = Quaternion.Normalize(by * turned[node]);
        rotations[node] = parent < 0 ? next : Quaternion.Normalize(Quaternion.Inverse(turned[parent]) * next);
        Place();
    }

    private void TakeArm(string side, ResolvedArm arm)
    {
        var (upper, lower, hand) = (Map[HumanoidMap.Role(side, "upperArm")], Map[HumanoidMap.Role(side, "lowerArm")], Map[HumanoidMap.Role(side, "hand")]);
        var chest = Carried(Map["chest"]);
        if (Map.Has(HumanoidMap.Role(side, "clavicle"))) TurnIn(Map[HumanoidMap.Role(side, "clavicle")], chest, ClavicleTurn(side, arm.Upper));
        var (along, on) = (Vector3.Transform(arm.Upper, chest), Vector3.Transform(arm.Fore, chest));
        // An elbow folds the hand forward, so that is the hinge a straight arm has.
        Aim(upper, lower, along, RestHinge(upper, lower, hand, Forward), Vector3.Cross(along, on), MathF.PI * 0.6f);
        Aim(lower, hand, on, null, default, 0);
        if (arm.Curl != 0) Curl(side, hand, arm.Curl);
    }

    private void Curl(string side, int hand, float amount)
    {
        var fingers = Map.Fingers[side].Where(chain => chain.Length > 1).ToArray();
        var straight = fingers.Where(chain => !HumanoidMap.Read(model.Nodes[chain[0]].Name).Part!.Equals("thumb", StringComparison.Ordinal)).ToArray();
        if (straight.Length < 2) return;
        // The palm is the side the fingers close towards: along the hand, and
        // across it from the little finger to the first.
        var along = Rest(straight[straight.Length / 2][0]) - Rest(hand);
        var across = Rest(straight[0][0]) - Rest(straight[^1][0]);
        var palm = Unit(Vector3.Cross(along, across) * (side == "left" ? 1 : -1), -Vector3.UnitY);
        foreach (var chain in Map.Fingers[side])
        {
            var thumb = !straight.Contains(chain);
            for (var k = 0; k < chain.Length; k++)
            {
                var direction = k + 1 < chain.Length ? Rest(chain[k + 1]) - Rest(chain[k]) : k > 0 ? Rest(chain[k]) - Rest(chain[k - 1]) : along;
                var axis = Vector3.Cross(direction, palm);
                if (axis.LengthSquared() < 1e-14f) continue;
                var since = Quaternion.Normalize(turned[chain[k]] * Quaternion.Inverse(restTurned[chain[k]]));
                TurnBy(chain[k], Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Transform(axis, since)), amount * Degrees(thumb ? 28 : 72)));
            }
        }
    }

    private void TakeLeg(string side, ResolvedLeg leg, List<string>? notes)
    {
        var (upper, lower, foot) = (Map[HumanoidMap.Role(side, "upperLeg")], Map[HumanoidMap.Role(side, "lowerLeg")], Map[HumanoidMap.Role(side, "foot")]);
        var toe = Map.Has(HumanoidMap.Role(side, "toe")) ? Map[HumanoidMap.Role(side, "toe")] : -1;
        var ankle = Rest(foot);
        var pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -leg.Pitch);
        var target = ankle + FromBody(leg.Foot + Rolled(side, leg.Pitch, leg.FootTurn));

        var (a, b) = (Vector3.Distance(Rest(upper), Rest(lower)), Vector3.Distance(Rest(lower), Rest(foot)));
        var solved = Limb(At(upper), target, a, b, FromBody(leg.Knee));
        if (!solved.Reached && solved.Short > 0.004f * Height)
            notes?.Add($"The {side} foot cannot stay there: the leg is straight and still {Centimetres(solved.Short)} short. Lower the hips.");
        var (thigh, shin) = (Unit(solved.Middle - At(upper), -Vector3.UnitY), Unit(solved.End - solved.Middle, -Vector3.UnitY));
        var hinge = Vector3.Cross(thigh, shin);
        if (hinge.Length() < 0.02f) hinge = Vector3.Cross(thigh, -FromBody(leg.Knee));
        // A knee folds the foot back.
        Aim(upper, lower, thigh, RestHinge(upper, lower, foot, -Forward), Unit(hinge, Left), MathF.PI);
        Aim(lower, foot, shin, null, default, 0);
        var level = Quaternion.Normalize(frame * leg.FootTurn * pitch * Quaternion.Inverse(frame));
        TurnBy(foot, Quaternion.Normalize(level * restTurned[foot] * Quaternion.Inverse(turned[foot])));
        if (toe < 0 || leg.Pitch >= 0) return;
        // Toes lie flat on a floor the heel has left, and straighten once the foot is well clear of it.
        var clear = Math.Clamp((leg.Foot.Y / LegLength - 0.06f) / 0.1f, 0, 1);
        var flat = Quaternion.Normalize(frame * leg.FootTurn * Quaternion.Inverse(frame) * restTurned[toe] * Quaternion.Inverse(turned[toe]));
        TurnBy(toe, Quaternion.Slerp(flat, Quaternion.Identity, clear * clear * (3 - 2 * clear)));
    }

    /// <summary>
    /// How far a pitched foot carries its ankle. Lifting the heel turns the foot
    /// about its ball, and lifting the toes turns it about its heel, so what is
    /// on the floor stays there.
    /// </summary>
    private Vector3 Rolled(string side, float pitch, Quaternion turn)
    {
        var ankle = Rest(HumanoidMap.Role(side, "foot"));
        if (pitch == 0) return Vector3.Zero;
        var pivot = pitch > 0 ? heels.GetValueOrDefault(side, ankle) : Map.Has(HumanoidMap.Role(side, "toe")) ? Rest(HumanoidMap.Role(side, "toe")) : ankle + Forward * (0.16f * LegLength);
        pivot.Y = heels.TryGetValue(side, out var heel) ? heel.Y : FloorY;
        var arm = ToBody(ankle - pivot);
        return Vector3.Transform(Vector3.Transform(arm, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch)) - arm, turn);
    }

    public static readonly string[] Handles = ["hips", "leftHand", "rightHand", "leftFoot", "rightFoot"];

    /// <summary>
    /// The pose that puts one hand, foot or the hips at a place in the scene and
    /// leaves the rest as it was: a drag turned back into words that can be kept.
    /// </summary>
    public CharacterPose Dragged(CharacterPose pose, string part, Vector3 to)
    {
        static double[] Numbers(Vector3 value, float unit, double most) =>
            [.. new[] { value.X, value.Y, value.Z }.Select(number => Math.Round(Math.Clamp(number / Math.Max(unit, 1e-6f), -most, most), 4))];
        if (part == "hips") return pose with { Hips = Numbers(ToBody(to - Rest("hips")), LegLength, CharacterMotions.Farthest) };
        var side = part.StartsWith("left", StringComparison.Ordinal) ? "left" : "right";
        if (part.EndsWith("Foot", StringComparison.Ordinal))
        {
            var leg = side == "left" ? pose.LeftLeg : pose.RightLeg;
            var foot = Sided(side, ToBody(to - Rest(part)) - Rolled(side, Degrees(leg?.Pitch ?? 0), Quaternion.Identity));
            var moved = new CharacterLegPose(Numbers(foot, LegLength, CharacterMotions.Farthest), Pitch: leg?.Pitch, KneeOut: leg?.KneeOut);
            return side == "left" ? pose with { LeftLeg = moved } : pose with { RightLeg = moved };
        }
        Take(Resolve(pose));
        // Where the shoulder would be with its collarbone at rest, which is what a hand is measured from.
        var chest = Map["chest"];
        var carried = Quaternion.Normalize(turned[chest] * Quaternion.Inverse(restTurned[chest]));
        var shoulder = HumanoidMap.Role(side, "upperArm");
        var from = At(chest) + Vector3.Transform(Rest(shoulder) - Rest(chest), carried);
        var reach = Sided(side, Vector3.Transform(to - from, Quaternion.Inverse(Carried(chest))));
        var arm = new CharacterArmPose(Hand: Numbers(reach, Length(side, "upperArm", "lowerArm", "hand"), 3), Curl: (side == "left" ? pose.LeftArm : pose.RightArm)?.Curl);
        return side == "left" ? pose with { LeftArm = arm } : pose with { RightArm = arm };
    }

    /// <summary>The axis a joint bends about at rest: its own bend when it has one, else the way it would fold.</summary>
    private Vector3 RestHinge(int upper, int middle, int end, Vector3 folds)
    {
        var a = Unit(Rest(middle) - Rest(upper), -Vector3.UnitY);
        var b = Unit(Rest(end) - Rest(middle), a);
        var hinge = Vector3.Cross(a, b);
        var natural = Vector3.Cross(a, folds);
        // A slight bend the wrong way at rest is modelling noise, not an elbow that folds backwards.
        return hinge.Length() > StraightEnough && Vector3.Dot(hinge, natural) > 0 ? Vector3.Normalize(hinge) : Unit(natural, Vector3.UnitX);
    }

    /// <summary>
    /// Points a bone at a direction by the shortest swing, then rolls it so its
    /// hinge faces the way the next bone has to fold. A nearly straight limb
    /// has no fold to face, so the roll fades out rather than flipping.
    /// </summary>
    private void Aim(int bone, int child, Vector3 direction, Vector3? restHinge, Vector3 hinge, float most)
    {
        var now = At(child) - At(bone);
        if (now.LengthSquared() < 1e-14f) return;
        TurnBy(bone, Between(Vector3.Normalize(now), direction));
        if (restHinge is not { } rest) return;
        var strength = Math.Clamp((hinge.Length() - 0.05f) / 0.3f, 0, 1);
        strength = strength * strength * (3 - 2 * strength);
        if (strength <= 0) return;
        var from = Vector3.Transform(rest, Quaternion.Normalize(turned[bone] * Quaternion.Inverse(restTurned[bone])));
        from -= direction * Vector3.Dot(from, direction);
        var to = hinge - direction * Vector3.Dot(hinge, direction);
        if (from.LengthSquared() < 1e-10f || to.LengthSquared() < 1e-10f) return;
        (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
        var angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(from, to), direction), Vector3.Dot(from, to));
        TurnBy(bone, Quaternion.CreateFromAxisAngle(direction, Math.Clamp(angle, -most, most) * strength));
    }

    internal readonly record struct LimbSolve(Vector3 Middle, Vector3 End, bool Reached, float Short);

    /// <summary>
    /// Where the elbow or knee goes so the end of a two-bone limb lands on its
    /// target: the triangle whose three sides are known, turned towards
    /// <paramref name="hint"/>. Out of reach, the limb points straight at it.
    /// </summary>
    internal static LimbSolve Limb(Vector3 start, Vector3 target, float upper, float lower, Vector3 hint)
    {
        var line = target - start;
        var wanted = line.Length();
        var whole = upper + lower;
        var aim = wanted < whole * 1e-5f ? Unit(-hint, -Vector3.UnitY) : line / wanted;
        var distance = Math.Clamp(wanted, Math.Abs(upper - lower) + whole * 1e-4f, whole * 0.9999f);
        var side = hint - aim * Vector3.Dot(hint, aim);
        if (side.LengthSquared() < 1e-10f)
        {
            var other = Math.Abs(aim.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ;
            side = other - aim * Vector3.Dot(other, aim);
        }
        side = Vector3.Normalize(side);
        var cos = Math.Clamp((upper * upper + distance * distance - lower * lower) / (2 * upper * distance), -1, 1);
        return new LimbSolve(start + aim * (upper * cos) + side * (upper * MathF.Sqrt(1 - cos * cos)), start + aim * distance,
            wanted <= whole * 1.0005f, Math.Max(0, wanted - whole));
    }

    internal static Vector3 Unit(Vector3 value, Vector3 otherwise) => value.LengthSquared() < 1e-12f ? otherwise : Vector3.Normalize(value);

    internal static Quaternion Between(Vector3 from, Vector3 to)
    {
        var dot = Vector3.Dot(from, to);
        if (dot < -0.99999f)
        {
            var axis = Vector3.Cross(from, Math.Abs(from.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
        }
        var cross = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(cross, 1 + dot));
    }

    private static Vector3 Swing(Vector3 from, Vector3 to, float t) =>
        Vector3.Normalize(Vector3.Transform(from, Quaternion.Slerp(Quaternion.Identity, Between(from, to), t)));

    private static string Centimetres(float metres) => $"{(metres * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} cm";
}
