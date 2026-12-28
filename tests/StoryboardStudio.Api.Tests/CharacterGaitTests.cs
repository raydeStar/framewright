using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Api.Services.Characters;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// The stock walk and jog, and everything that has to cope with a character
/// that goes somewhere: the checks, the pictures, the page and a scene.
/// </summary>
public sealed class CharacterGaitTests
{
    private static readonly string[] Side = ["left"];
    private static readonly double[] Ends = [0, 3.3];
    private static readonly double[] Nowhere = [0, 0, 0], Whole = [1, 1, 1], Middle = [0, 1, 0];
    private static byte[] Figure => File.ReadAllBytes(ModelFixtures.Path("rigged-figure.glb"));
    private static CharacterMotionScript Stock(string id) => CharacterMotions.Find(id)!.Script;
    public static TheoryData<string> Gaits => [.. CharacterMotions.All.Where(entry => entry.Kind == CharacterMotions.StockKind).Select(entry => entry.Id)];

    private static CharacterBody Body(byte[] file)
    {
        var (model, error) = SkinnedModel.Read(file);
        Assert.Null(error);
        var (map, problem) = HumanoidMap.Find(model!);
        Assert.Null(problem);
        return new CharacterBody(model!, map!);
    }

    private static CharacterLegPose Leg(CharacterMotionKey key, bool left) => (left ? key.Pose.LeftLeg : key.Pose.RightLeg) ?? new();
    private static bool Down(CharacterMotionKey key, bool left) => Leg(key, left).Foot is not { } foot || foot[1] == 0;

    [Theory, MemberData(nameof(Gaits))]
    public void AFootThatIsDownStaysExactlyWhereItLanded(string id)
    {
        var keys = Stock(id).Keys;
        foreach (var left in new[] { true, false })
        {
            var steps = 0;
            foreach (var (before, after) in keys.Zip(keys.Skip(1)))
            {
                if (Down(before, left) && Down(after, left)) Assert.Equal(Leg(before, left).Foot!, Leg(after, left).Foot!);
                else if (Down(after, left)) steps++;
            }
            Assert.True(steps >= 1, $"{id} never puts a foot down.");
        }
        // It always goes forward, and never for a moment back.
        Assert.All(keys.Zip(keys.Skip(1)), pair => Assert.True(pair.Second.Pose.Hips![2] >= pair.First.Pose.Hips![2]));
    }

    [Fact]
    public void AJogLeavesTheGroundAndAWalkNeverDoes()
    {
        static int Flights(CharacterMotionScript script)
        {
            var air = script.Keys.Select(key => !Down(key, true) && !Down(key, false)).ToArray();
            return Enumerable.Range(1, air.Length - 1).Count(index => air[index] && !air[index - 1]);
        }
        Assert.Equal(2, Flights(Stock("jogging")));
        foreach (var id in new[] { "walking", "start-walking", "stop-walking" }) Assert.Equal(0, Flights(Stock(id)));
        // The first and last of a change of pace belong to different gaits.
        Assert.All(Stock("walk-to-jog").Keys.Where(key => key.Time < 1.3), key => Assert.True(Down(key, true) || Down(key, false)));
        Assert.All(Stock("jog-to-walk").Keys.Where(key => key.Time > 1.9), key => Assert.True(Down(key, true) || Down(key, false)));
        Assert.True(Flights(Stock("walk-to-jog")) >= 2 && Flights(Stock("jog-to-walk")) >= 2);
    }

    [Theory]
    [InlineData("walking", true, "walking", false)]
    [InlineData("jogging", true, "jogging", false)]
    [InlineData("start-walking", true, "walking", false)]
    [InlineData("stop-walking", false, "walking", false)]
    [InlineData("walk-to-jog", false, "walking", false)]
    [InlineData("walk-to-jog", true, "jogging", false)]
    [InlineData("jog-to-walk", false, "jogging", false)]
    [InlineData("jog-to-walk", true, "walking", false)]
    [InlineData("start-walking", false, "breathe", false)]
    [InlineData("stop-walking", true, "breathe", false)]
    public void EachMotionEndsInThePoseTheNextBeginsIn(string one, bool oneEnd, string other, bool otherEnd)
    {
        var body = Body(Figure);
        Dictionary<string, Vector3> At(string id, bool end)
        {
            var frames = BakedMotion.Of(body, Stock(id)).Frames;
            body.Show(end ? frames[^1] : frames[0]);
            var hips = body.At("hips") with { Y = 0 };
            return body.Map.Roles.Keys.ToDictionary(role => role, role => body.At(role) - hips);
        }
        var (first, second) = (At(one, oneEnd), At(other, otherEnd));
        foreach (var (role, place) in first)
            Assert.True(Vector3.Distance(place, second[role]) < 0.012, $"{one} and {other} disagree about the {role} by {Vector3.Distance(place, second[role]) * 100:0.0} cm.");
    }

    [Theory]
    [InlineData("walking", true, 0.9, 1.4)]
    [InlineData("jogging", true, 2.2, 3)]
    [InlineData("walk", false, 0, 0)]
    public void AMotionThatGoesSomewhereSaysHowFarAndIsNotALoopLeftOpen(string id, bool goes, double slowest, double fastest)
    {
        var body = Body(Figure);
        var motion = BakedMotion.Of(body, Stock(id));
        var findings = CharacterChecks.Motion(body, motion);
        Assert.All(findings, finding => Assert.Equal("info", finding.Level));
        var far = findings.SingleOrDefault(finding => finding.Unit == "m");
        Assert.Equal(goes, far is not null);
        Assert.Equal(goes, motion.Journey(body) is not null);
        if (goes) Assert.InRange(far!.Amount!.Value / motion.Duration, slowest, fastest);
    }

    [Fact]
    public void ALoopWhoseFeetDoNotComeAlongIsStillLeftOpen()
    {
        var body = Body(Figure);
        var walk = Stock("walking");
        var last = walk.Keys[^1];
        var behind = last with { Pose = last.Pose with { LeftLeg = last.Pose.LeftLeg! with { Foot = [0, 0, last.Pose.LeftLeg.Foot![2] - 0.1] } } };
        var findings = CharacterChecks.Motion(body, BakedMotion.Of(body, walk with { Keys = [.. walk.Keys[..^1], behind] }));
        // Only the foot that is out of place is named, and it is still a walk.
        var open = Assert.Single(findings, finding => finding.What.StartsWith("The loop does not close", StringComparison.Ordinal));
        Assert.Equal("left foot", open.Where);
        Assert.InRange(findings.Single(finding => finding.Unit == "m").Amount!.Value, 1, 1.4);
    }

    [Theory]
    [InlineData(0.06)]
    [InlineData(2)]
    public void ALoopThatDriftsWithoutWalkingAwayIsStillLeftOpen(double reach)
    {
        var body = Body(Figure);
        // Gone out and nearly back again is no more a walk than a drift is.
        static CharacterPose At(double z) => new(Hips: [0, 0, z], LeftLeg: new([0, 0, z]), RightLeg: new([0, 0, z]));
        var findings = CharacterChecks.Motion(body, BakedMotion.Of(body, new("Drift", 2, true, [new(0, At(0)), new(1, At(reach)), new(2, At(0.12))])));
        Assert.Equal(6, findings.Count(finding => finding.What.StartsWith("The loop does not close", StringComparison.Ordinal)));
    }

    [Fact]
    public void AFootCanBeDraggedHoweverFarTheCharacterHasWalked()
    {
        var body = Body(Figure);
        var end = Stock("walk-to-jog").Keys[^1].Pose;
        Assert.True(end.Hips![2] > 4);
        body.Take(body.Resolve(end));
        var to = body.At("leftFoot") + new Vector3(0.03f, 0.08f, 0.02f);
        body.Take(body.Resolve(body.Dragged(end, "leftFoot", to)));
        Assert.True(Vector3.Distance(to, body.At("leftFoot")) < 0.002);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(0.3, false)]
    public void ToesLieFlatOnTheFloorAndStraightenInTheAir(double lift, bool flat)
    {
        var body = Body(WithToes(Figure));
        body.Take(body.Resolve(new CharacterPose(LeftLeg: new([0, lift, -0.2], Pitch: -50))));
        var up = Vector3.TransformNormal(Vector3.UnitY, body.World(body.Map["leftToe"]));
        Assert.Equal(flat ? 0 : 50, Math.Acos(Math.Clamp(Vector3.Normalize(up).Y, -1, 1)) * 180 / Math.PI, 0);
    }

    /// <summary>
    /// The skeletons in use have a bone ahead of the hips that hangs from nothing,
    /// and others hang the hips from one. A scene must be able to hold or carry either.
    /// </summary>
    [Theory]
    [InlineData("alone")]
    [InlineData("beside")]
    [InlineData("above")]
    public void AScenePlaysASavedWalkOnItsMarkOrAcrossTheGround(string root)
    {
        var source = root == "alone" ? Figure : WithRoot(Figure, root == "above");
        var body = Body(source);
        var script = Stock("walking");
        var motion = BakedMotion.Of(body, script);
        var read = GlbModelInspector.Inspect(MotionClipWriter.Write(source, body, motion, script));
        Assert.True(read.Ok, read.Error);
        var clip = Assert.Single(read.Profile!.Clips);
        Assert.True(clip.Supported, string.Join(" ", clip.Findings));
        Assert.Equal(root == "beside", clip.SharedTravel);
        var version = clip.SharedTravel ? SceneMotion.SharedTravelVersion : SceneMotion.CurrentVersion;
        var rig = GlbModelInspector.Inspect(source).Profile!.Rig;

        var stride = motion.Journey(body)![^1].Z;
        Assert.True(stride > 1);
        foreach (var time in new[] { 0, 0.4, clip.Duration + 0.4 })
        {
            SceneMotion.Evaluation Play(bool advancing) => SceneMotion.Evaluate(rig, clip, new SceneMotion.Binding(0, clip.Duration, 1, true, advancing, version),
                [0, 0, 0], [0, 0, 0], [1, 1, 1], time, SceneMotion.Mode.Scene);
            var (held, carried) = (Play(false), Play(true));
            Assert.True(held.Ok && carried.Ok, held.Error ?? carried.Error);
            var hips = Array.FindIndex(held.Joints, joint => joint.Bone == "Hips");
            var foot = Array.FindIndex(held.Joints, joint => joint.Bone == body.Model.Nodes[body.Map["leftFoot"]].Name);
            Assert.InRange(Math.Abs(held.WorldJoints[hips][2]), 0, 0.001);
            // Where the page shows it, one stride further on for the second time round.
            var lap = time > clip.Duration ? 1 : 0;
            body.Show(motion.Frames[(int)Math.Round((time - lap * clip.Duration) * 30)]);
            Assert.Equal(body.At("hips").Z + lap * stride, carried.WorldJoints[hips][2], 0.002);
            Assert.Equal(body.At("leftFoot").Z + lap * stride, carried.WorldJoints[foot][2], 0.002);
            Assert.Equal(body.At("leftFoot").Y, carried.WorldJoints[foot][1], 0.002);
        }
    }

    /// <summary>An assistant or a motion candidate binds a clip without saying which travel rules it needs.</summary>
    [Fact]
    public async Task ANewBindingThatNamesNoRulesStillTakesTheTravelOffEveryBone()
    {
        var profiles = Path.Combine(Path.GetTempPath(), "framewright-profiles", Guid.NewGuid().ToString("N"));
        try
        {
            var file = Path.Combine(TestRigProfiles.WriteTo(profiles), "humanoid-a.json");
            var profile = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            (profile["root_bone"], profile["optional_bones"], profile["exact_bone_count"]) = ("root", new JsonArray("root"), 18);
            File.WriteAllText(file, profile.ToJsonString());
            using var factory = new StudioApiFactory(Path.Combine(Path.GetTempPath(), "framewright-gaits", Guid.NewGuid().ToString("N")), deleteDataRoot: true, settings: new Dictionary<string, string?> { ["Integrations:ReferenceAssetCompiler:SkeletonProfilePath"] = profiles });
            using var client = factory.CreateClient();
            var source = WithRoot(Figure, above: false);
            var (body, script) = (Body(source), Stock("walking"));
            var walker = await ImportAsync(client, source, "walker.glb");
            var clip = await ImportAsync(client, MotionClipWriter.Write(source, body, BakedMotion.Of(body, script), script), "walk.glb");
            var name = (await client.GetFromJsonAsync<JsonElement>($"/api/assets/{clip}/model-profile")).GetProperty("clips")[0].GetProperty("name").GetString();
            var scene = (await (await client.PostAsJsonAsync("/api/scenes", new { name = "Walk" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var actor = Guid.NewGuid();
            using var saved = await client.PutAsJsonAsync($"/api/scenes/{scene}", new
            {
                expectedVersion = 1, name = "Walk",
                camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = Middle, fieldOfView = 38d },
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances = new[] { new { id = actor, assetId = walker, name = "Walker", position = Nowhere, rotation = Nowhere, scale = Whole,
                    clip = new { clipAssetId = clip, clipName = name, start = 0, end = script.Duration, speed = 1, time = 0, loop = true, rootMotion = "Hold" } } },
            });
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            var sample = await client.GetFromJsonAsync<JsonElement>($"/api/scenes/{scene}/instances/{actor}/motion-sample?time=1");
            Assert.Equal(SceneMotion.SharedTravelVersion, sample.GetProperty("motionVersion").GetInt32());
            var hips = sample.GetProperty("joints").EnumerateArray().Single(joint => joint.GetProperty("bone").GetString() == "Hips");
            Assert.InRange(Math.Abs(hips.GetProperty("worldPosition")[2].GetDouble()), 0, 0.001);
        }
        finally { Directory.Delete(profiles, recursive: true); }
    }

    private static async Task<Guid> ImportAsync(HttpClient client, byte[] bytes, string name)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
        form.Add(file, "file", name);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = form };
        request.Headers.Add("X-Storyboard-Studio", "1");
        using var imported = await client.SendAsync(request);
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
        return (await imported.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task ThePageIsToldTheWayAndAPictureFollowsIt()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var id = await ImportAsync(client, Figure, "rigged-figure.glb");

        async Task<CharacterMotionFrames> Frames(string motion) => (await (await client.PostAsJsonAsync($"/api/characters/{id}/frames", new CharacterMotionSource(Motion: motion))).Content.ReadFromJsonAsync<CharacterMotionFrames>())!;
        var walking = await Frames("walking");
        Assert.Equal(walking.FrameCount, walking.Journey!.Length);
        Assert.InRange(walking.Journey[^1][1], 1, 1.4);
        Assert.Null((await Frames("walk")).Journey);

        // Six metres apart, and no wider a sheet than a jog where it stands.
        async Task<int> Width(string motion)
        {
            using var picture = await client.PostAsJsonAsync($"/api/characters/{id}/picture", new CharacterPictureRequest(new CharacterMotionSource(Motion: motion), Ends, Side, 300));
            picture.EnsureSuccessStatusCode();
            return BinaryPrimitives.ReadInt32BigEndian((await picture.Content.ReadAsByteArrayAsync()).AsSpan(16));
        }
        Assert.InRange(await Width("walk-to-jog"), 100, 1.2 * await Width("jogging"));
    }

    // ---- figures with more bones than the plain one ----

    private static byte[] WithRoot(byte[] file, bool above) => WithBone(file, "root", above ? "Hips" : null, first: true);
    private static byte[] WithToes(byte[] file)
    {
        file = WithBone(file, "LeftToeBase", null, first: false, under: "LeftFoot", at: [0, -0.04, 0.1]);
        return WithBone(file, "RightToeBase", null, first: false, under: "RightFoot", at: [0, -0.04, 0.1]);
    }

    /// <summary>The figure with one more joint that holds no surface: over a bone, under one, or hanging from nothing.</summary>
    private static byte[] WithBone(byte[] file, string name, string? over, bool first, string? under = null, double[]? at = null)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12));
        var root = JsonNode.Parse(file.AsSpan(20, length))!.AsObject();
        var binary = file[(28 + length)..].ToList();
        while (binary.Count % 4 != 0) binary.Add(0);
        var nodes = root["nodes"]!.AsArray();
        int Named(string wanted) => nodes.Select((node, index) => (node, index)).Single(pair => (string?)pair.node!["name"] == wanted).index;
        var made = nodes.Count;
        var bone = new JsonObject { ["name"] = name, ["translation"] = new JsonArray([.. (at ?? [0, 0, 0]).Select(value => (JsonNode)value)]) };
        nodes.Add(bone);
        var tops = root["scenes"]![0]!["nodes"]!.AsArray();
        if (over is not null)
        {
            bone["children"] = new JsonArray(Named(over));
            tops.Remove(tops.Single(node => (int)node! == Named(over)));
        }
        if (under is null) tops.Add(made);
        else
        {
            var parent = nodes[Named(under)]!.AsObject();
            if (parent["children"] is not JsonArray children) parent["children"] = children = [];
            children.Add(made);
        }

        var skin = root["skins"]![0]!.AsObject();
        skin.Remove("skeleton");
        skin["joints"]!.AsArray().Insert(first ? 0 : skin["joints"]!.AsArray().Count, made);
        var (accessors, views) = (root["accessors"]!.AsArray(), root["bufferViews"]!.AsArray());
        int Offset(int accessor) => (int)views[(int)accessors[accessor]!["bufferView"]!]!["byteOffset"]!;
        // Its bind matrix goes in beside the others; nothing hangs on it, so where it stands does not matter.
        var bind = (int)skin["inverseBindMatrices"]!;
        var count = (int)accessors[bind]!["count"]!;
        var matrices = binary.GetRange(Offset(bind), count * 64);
        var own = new[] { 1f, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }.SelectMany(BitConverter.GetBytes);
        matrices.InsertRange(first ? 0 : matrices.Count, own);
        views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = matrices.Count });
        binary.AddRange(matrices);
        accessors.Add(new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = 5126, ["count"] = count + 1, ["type"] = "MAT4" });
        skin["inverseBindMatrices"] = accessors.Count - 1;
        var bytes = binary.ToArray();
        if (first)
        {
            var joints = (int)root["meshes"]![0]!["primitives"]![0]!["attributes"]!["JOINTS_0"]!;
            for (var index = 0; index < (int)accessors[joints]!["count"]! * 4; index++)
            {
                var place = bytes.AsSpan(Offset(joints) + index * 2);
                BinaryPrimitives.WriteUInt16LittleEndian(place, (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(place) + 1));
            }
        }
        root["buffers"]![0]!["byteLength"] = bytes.Length;

        var text = Encoding.UTF8.GetBytes(root.ToJsonString());
        text = [.. text, .. Enumerable.Repeat((byte)' ', (4 - text.Length % 4) % 4)];
        var packed = new List<byte>();
        void Word(int value) => packed.AddRange(BitConverter.GetBytes(value));
        Word(0x46546C67); Word(2); Word(28 + text.Length + bytes.Length);
        Word(text.Length); Word(0x4E4F534A); packed.AddRange(text);
        Word(bytes.Length); Word(0x004E4942); packed.AddRange(bytes);
        return [.. packed];
    }
}
