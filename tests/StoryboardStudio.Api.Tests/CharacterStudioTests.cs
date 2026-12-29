using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Numerics;
using System.Text.Json;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Api.Services.Characters;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// Rig &amp; Animate. The figure these run on has one arm and one leg longer than
/// the other on purpose, so a mix-up between left and right cannot pass.
/// </summary>
public sealed class CharacterStudioTests
{
    private const double Millimetre = 0.001;
    private static readonly string[] FrontOnly = ["front"];
    private static readonly int[] Nodding = [20, 0, 0];
    private static byte[] Fixture(string name) => File.ReadAllBytes(ModelFixtures.Path(name));

    private static CharacterBody Figure()
    {
        var (model, error) = SkinnedModel.Read(Fixture("rigged-figure.glb"));
        Assert.Null(error);
        var (map, problem) = HumanoidMap.Find(model!);
        Assert.Null(problem);
        return new CharacterBody(model!, map!);
    }

    private static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);
    private static void Near(Vector3 expected, Vector3 actual, double within = Millimetre) =>
        Assert.True(Vector3.Distance(expected, actual) <= within, $"Expected {expected}, got {actual}.");

    [Theory]
    [InlineData("upperarm_l", "left", "upperArm")]
    [InlineData("calf_r", "right", "lowerLeg")]
    [InlineData("ball_l", "left", "toe")]
    [InlineData("index_02_r", "right", "index")]
    [InlineData("mixamorig:LeftForeArm", "left", "lowerArm")]
    [InlineData("mixamorigRightUpLeg", "right", "upperLeg")]
    [InlineData("LeftLeg", "left", "lowerLeg")]
    [InlineData("DEF-upper_arm.L", "left", "upperArm")]
    [InlineData("DEF-shin.R.001", "right", "lowerLeg")]
    [InlineData("RightHand", "right", "hand")]
    [InlineData("J_Bip_L_UpperLeg", "left", "upperLeg")]
    [InlineData("Pelvis", null, "hips")]
    public void BonesAreRecognisedUnderTheNamesOtherToolsGiveThem(string bone, string? side, string part) =>
        Assert.Equal((side, part), HumanoidMap.Read(bone));

    [Theory]
    [InlineData("ik_foot_l")]
    [InlineData("upperarm_twist_01_l")]
    [InlineData("hand_r_socket")]
    [InlineData("center_of_mass")]
    [InlineData("spine_03")]
    public void HelpersAreNotMistakenForTheBodyPartTheyAreNamedAfter(string bone) => Assert.Null(HumanoidMap.Read(bone).Part);

    [Fact]
    public void AnEmptyPoseLeavesTheCharacterWhereTheFileRestsIt()
    {
        var body = Figure();
        body.Take(body.Resolve(new CharacterPose()));
        // This figure's knees are built bent slightly backwards, which no pose here will do to a person.
        foreach (var role in body.Map.Roles.Keys.Where(role => !role.EndsWith("LowerLeg", StringComparison.Ordinal))) Near(body.Rest(role), body.At(role));
    }

    [Fact]
    public void OutMeansAwayFromTheBodyOnBothSides()
    {
        var body = Figure();
        body.Take(body.Resolve(CharacterMotions.Find("arms-out")!.Script.Keys[0].Pose));
        // The character faces +Z, so its left is +X.
        Near(body.At("leftUpperArm") + V(body.Length("left", "upperArm", "lowerArm", "hand"), 0, 0), body.At("leftHand"));
        Near(body.At("rightUpperArm") - V(body.Length("right", "upperArm", "lowerArm", "hand"), 0, 0), body.At("rightHand"));
    }

    [Fact]
    public void KneesBendForwardAndElbowsBendBack()
    {
        var body = Figure();
        body.Take(body.Resolve(new CharacterPose(Hips: [0, -0.4, 0])));
        foreach (var side in HumanoidMap.Sides)
        {
            Near(body.Rest(HumanoidMap.Role(side, "foot")), body.At(HumanoidMap.Role(side, "foot")));
            Assert.True(body.At(HumanoidMap.Role(side, "lowerLeg")).Z > body.At(HumanoidMap.Role(side, "foot")).Z + 0.1f);
        }
        body.Take(body.Resolve(new CharacterPose(LeftArm: new(Hand: [0, 0, 0.6]))));
        Assert.True(body.At("leftLowerArm").Y < body.At("leftUpperArm").Y);
    }

    [Theory]
    [InlineData("leftHand", 0.35, 1.2, 0.3)]
    [InlineData("rightHand", -0.1, 1.0, 0.35)]
    [InlineData("leftFoot", 0.25, 0.4, 0.3)]
    [InlineData("rightFoot", -0.2, 0.3, -0.2)]
    public void ADraggedHandOrFootArrivesEvenWhenTheBodyIsBent(string part, double x, double y, double z)
    {
        var body = Figure();
        var start = new CharacterPose(Hips: [0.05, -0.2, 0], HipsTurn: [5, 20, 0], Spine: [15, -10, 5]);
        var pose = body.Dragged(start, part, V(x, y, z));
        body.Take(body.Resolve(pose));
        Near(V(x, y, z), body.At(part));
        // Only the dragged limb was reworded.
        Assert.Equal(start.Spine, pose.Spine);
        (string Part, bool Said)[] limbs = [("leftHand", pose.LeftArm is not null), ("rightHand", pose.RightArm is not null), ("leftFoot", pose.LeftLeg is not null), ("rightFoot", pose.RightLeg is not null)];
        Assert.All(limbs, limb => Assert.Equal(limb.Part == part, limb.Said));
    }

    [Fact]
    public void AReachThatIsTooFarSaysHowFarItFellShort()
    {
        var body = Figure();
        var notes = new List<string>();
        body.Take(body.Resolve(new CharacterPose(Hips: [0, 0.3, 0], LeftArm: new(Hand: [0, 0, 1.5])), notes), notes);
        Assert.Contains(notes, note => note.StartsWith("The left hand cannot reach that far", StringComparison.Ordinal));
        Assert.Contains(notes, note => note.StartsWith("The left foot cannot stay there", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, note => note.Contains("right hand", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryBuiltInMotionMeasuresCleanSoAFaultItFindsIsTheRigs()
    {
        var body = Figure();
        foreach (var entry in CharacterMotions.All)
        {
            Assert.Null(CharacterMotions.Problem(entry.Script));
            var findings = CharacterChecks.Motion(body, BakedMotion.Of(body, entry.Script));
            Assert.True(findings.All(finding => finding.Level == "info"), $"{entry.Id}: {string.Join("; ", findings.Select(finding => finding.What))}");
        }
    }

    [Theory]
    [InlineData("slides along the floor", "left foot")]
    [InlineData("goes below the floor", "right foot")]
    [InlineData("jumps in a single frame", "right hand")]
    [InlineData("loop does not close", "hips")]
    public void EachFaultIsFoundWhereItIs(string what, string where)
    {
        var body = Figure();
        CharacterPose from = new(), to = what[..4] switch
        {
            "slid" => new(LeftLeg: new([0, 0, 0.2])),
            "goes" => new(Hips: [0, -0.1, 0], RightLeg: new([0, -0.05, 0])),
            "jump" => new(RightArm: new([0, 1, 0])),
            _ => new(Hips: [0, -0.1, 0]),
        };
        var loop = what[..4] == "loop";
        CharacterMotionKey[] keys = loop ? [new(0, from), new(1, to)] : [new(0, from, what[..4] == "jump" ? "hold" : null), new(0.5, to), new(1, from)];
        var findings = CharacterChecks.Motion(body, BakedMotion.Of(body, new("Fault", 1, loop, keys)));
        Assert.Contains(findings, finding => finding.Level is "problem" or "watch" && finding.Where == where && finding.What.Contains(what, StringComparison.Ordinal));
        Assert.DoesNotContain(findings, finding => finding.Where == (where.StartsWith("left", StringComparison.Ordinal) ? "right foot" : "left foot"));
    }

    [Fact]
    public void AReachThatFallsShortIsPlacedAtTheMomentItFallsShortest()
    {
        var body = Figure();
        var far = new CharacterPose(LeftArm: new(Hand: [0, 0, 1.4]));
        var report = CharacterChecks.Motion(body, BakedMotion.Of(body, new("Far", 1, false, [new(0, new()), new(0.7, far), new(1, new())])));
        var found = Assert.Single(report, finding => finding.Where == "reach");
        Assert.Equal(0.7, found.From!.Value, 3);
    }

    [Fact]
    public void ASavedMotionIsTheSameMotionOnTheSameSkeletonToTheScenesOwnSampler()
    {
        var source = Fixture("rigged-figure.glb");
        var body = Figure();
        var script = CharacterMotions.Find("walk")!.Script with { Name = "Kept walk" };
        var motion = BakedMotion.Of(body, script);
        var clip = MotionClipWriter.Write(source, body, motion, script);

        var before = GlbModelInspector.Inspect(source).Profile!.Rig;
        var read = GlbModelInspector.Inspect(clip);
        Assert.True(read.Ok, read.Error);
        Assert.Equal(before.Fingerprint, read.Profile!.Rig.Fingerprint);
        Assert.True(read.Profile.Rig.BindPoseValid && read.Profile.Rig.SkinWeightsValid);
        var kept = Assert.Single(read.Profile.Clips);
        Assert.True(kept.Supported, string.Join(" ", kept.Findings));

        // The scene plays it by its own arithmetic, onto the original character's rig.
        foreach (var index in new[] { 0, 7, 19, motion.Frames.Length - 1 })
        {
            body.Show(motion.Frames[index]);
            // The scene decides where the root goes; here it is let follow the clip.
            var hips = motion.Frames[index].Translations[body.Map["hips"]];
            var played = ClipSampler.Sample(before, kept, index / motion.FramesPerSecond, [hips.X, hips.Y, hips.Z]);
            Assert.True(played.Ok, played.Error);
            foreach (var role in new[] { "leftHand", "rightHand", "leftFoot", "rightFoot", "head" })
            {
                var joint = played.Joints.Single(joint => joint.Bone == body.Model.Nodes[body.Map[role]].Name);
                Near(body.At(role), V(joint.Position[0], joint.Position[1], joint.Position[2]));
            }
        }
        using var document = JsonDocument.Parse(SkinnedModel.Chunks(clip)!.Value.Json);
        var opened = MotionClipWriter.ScriptIn(document.RootElement)!;
        Assert.Equal(script.Keys.Length, opened.Keys.Length);
        Assert.Equal(script.Keys[3].Pose.LeftLeg!.Foot, opened.Keys[3].Pose.LeftLeg!.Foot);
    }

    [Theory]
    [InlineData("walk", 0.21)]
    [InlineData("range-of-motion", 8.13)]
    [InlineData("range-of-motion", 9.41)]
    [InlineData("range-of-motion", 14.2)]
    [InlineData("wave", 0.41)]
    public void AMomentBetweenKeysCanBeSaidAsAPoseThatLooksTheSame(string motion, double time)
    {
        var body = Figure();
        var script = CharacterMotions.Find(motion)!.Script;
        time = Math.Round(time * BakedMotion.Rate) / BakedMotion.Rate;
        body.Show(BakedMotion.Of(body, script).Frames[(int)Math.Round(time * BakedMotion.Rate)]);
        var before = body.Map.Roles.Keys.ToDictionary(role => role, body.At);
        var words = BakedMotion.Words(body, script, time);
        Assert.Null(CharacterMotions.Problem(words));
        body.Take(body.Resolve(words));
        foreach (var (role, place) in before) Near(place, body.At(role), 0.004);
    }

    [Fact]
    public void AModelWhoseSkinRunsPastItsOwnFileIsRefusedInWords()
    {
        var file = Fixture("rigged-figure.glb");
        var length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12));
        var text = System.Text.Encoding.UTF8.GetString(file, 20, length);
        var broken = System.Text.RegularExpressions.Regex.Replace(text, "\"count\": ?(\\d)(\\d*)", match => match.Value.Replace(match.Groups[1].Value + match.Groups[2].Value, "9" + new string('9', match.Groups[2].Length), StringComparison.Ordinal));
        Assert.NotEqual(text, broken);
        System.Text.Encoding.UTF8.GetBytes(broken).CopyTo(file, 20);
        var (model, error) = SkinnedModel.Read(file);
        Assert.Null(model);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public async Task APageCanListPoseMeasureAndPictureACharacter()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        var prop = await ImportAsync(client, "asymmetric-block.glb");

        var list = await client.GetFromJsonAsync<CharacterListItem[]>("/api/characters");
        Assert.True(list!.Single(item => item.AssetId == figure).HasSkeleton);
        Assert.False(list!.Single(item => item.AssetId == prop).HasSkeleton);

        var detail = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}");
        Assert.True(detail!.Humanoid);
        Assert.Equal("LeftHand", detail.Bones["leftHand"]);
        Assert.Contains(detail.Checks, check => check.What == "The left arm is longer than the other.");
        var still = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{prop}");
        Assert.False(still!.Humanoid);
        Assert.Equal("This model has no skeleton yet.", still.NotHumanoid);

        var posed = await (await client.PostAsJsonAsync($"/api/characters/{figure}/pose",
            new CharacterPoseRequest(null, new CharacterDrag("leftHand", [0.4, 1.3, 0.3])))).Content.ReadFromJsonAsync<CharacterPoseResult>();
        Near(V(0.4, 1.3, 0.3), V(posed!.Handles.Single(handle => handle.Part == "leftHand").Position[0], posed.Handles.Single(handle => handle.Part == "leftHand").Position[1], posed.Handles.Single(handle => handle.Part == "leftHand").Position[2]));

        var frames = await (await client.PostAsJsonAsync($"/api/characters/{figure}/frames", new CharacterMotionSource(Motion: "walk"))).Content.ReadFromJsonAsync<CharacterMotionFrames>();
        Assert.Equal(33, frames!.FrameCount);
        Assert.All(frames.Tracks, track => Assert.Equal(33 * 4, track.Rotations.Length));

        using var picture = await client.PostAsJsonAsync($"/api/characters/{figure}/picture",
            new CharacterPictureRequest(new CharacterMotionSource(Motion: "wave"), [0, 1], ["front", "left", "top"], 200));
        Assert.Equal("image/png", picture.Content.Headers.ContentType!.MediaType);
        Assert.Equal(600, BinaryPrimitives.ReadInt32BigEndian((await picture.Content.ReadAsByteArrayAsync()).AsSpan(20)));
    }

    [Theory]
    [InlineData("""{}""", "exactly one")]
    [InlineData("""{"motion":"walk","pose":{}}""", "exactly one")]
    [InlineData("""{"motion":"moonwalk"}""", "There is no \"moonwalk\"")]
    [InlineData("""{"pose":{"leftArm":{"upper":[0,0,0]}}}""", "direction")]
    [InlineData("""{"pose":{"leftArm":{"upper":[1,0]}}}""", "three numbers")]
    [InlineData("""{"pose":{"leftLeg":{"foot":[0,0,0],"thigh":[0,-1,0]}}}""", "one or the other")]
    [InlineData("""{"script":{"name":"x","duration":1,"loop":false,"keys":[]}}""", "at least one key")]
    [InlineData("""{"script":{"name":"x","duration":1,"loop":false,"keys":[{"time":0.5,"pose":{}},{"time":0.5,"pose":{}}]}}""", "must come after")]
    [InlineData("""{"script":{"name":"x","duration":900,"loop":false,"keys":[{"time":0,"pose":{}}]}}""", "between 0 and 30")]
    [InlineData("""{"script":{"name":"x","duration":1,"loop":false,"keys":[{"time":0}]}}""", "has no pose")]
    [InlineData("""{"clip":"Nothing"}""", "no clip called")]
    public async Task AMotionThatCannotBePlayedIsRefusedInWords(string body, string says)
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        using var response = await client.PostAsync($"/api/characters/{figure}/frames", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(says, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedMotionSurvivesARestartCanBeChangedAndLeavesTheCharacterAlone()
    {
        var root = Path.Combine(Path.GetTempPath(), "storyboard-studio-tests", Guid.NewGuid().ToString("N"));
        var script = new CharacterMotionScript("ignored", 1, false, [new(0, new()), new(1, new(Spine: [30, 0, 0]))]);
        Guid figure, saved;
        string hash;
        using (var factory = new StudioApiFactory(root, deleteDataRoot: false))
        {
            using var client = factory.CreateClient();
            figure = await ImportAsync(client, "rigged-figure.glb");
            hash = (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}"))!.ContentHash;
            var kept = await (await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest("Bow", script))).Content.ReadFromJsonAsync<JsonElement>();
            saved = kept.GetProperty("id").GetGuid();
            Assert.Equal("Bow", kept.GetProperty("displayName").GetString());
            Assert.Equal("Pending", kept.GetProperty("reviewDecision").GetString());
        }
        using (var factory = new StudioApiFactory(root, deleteDataRoot: true))
        {
            using var client = factory.CreateClient();
            var detail = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}");
            Assert.Equal(hash, detail!.ContentHash);
            var clip = Assert.Single(detail.Clips);
            Assert.Equal((saved, "Bow", CharacterStudio.MadeHere), (clip.AssetId, clip.Name, clip.MadeBy));
            Assert.Equal([30, 0, 0], clip.Script!.Keys[1].Pose.Spine!);
            // A kept motion is not a character.
            Assert.DoesNotContain((await client.GetFromJsonAsync<CharacterListItem[]>("/api/characters"))!, item => item.AssetId == saved);

            var changed = clip.Script with { Keys = [clip.Script.Keys[0], new(1, new(Spine: [45, 0, 0]))] };
            using var again = await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest("Deeper bow", changed, saved));
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            var latest = Assert.Single((await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}"))!.Clips);
            Assert.Equal("Deeper bow", latest.Name);
            Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement[]>($"/api/assets/{saved}/revisions"))!.Length);

            // The character itself is not a motion, so it cannot be saved over.
            using var refused = await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest("Bow", script, figure));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
    }

    [Fact]
    public async Task AHandPulledPastItsReachStopsThereAndThePoseKeptIsOneTheArmCanDo()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        using var pulled = await client.PostAsJsonAsync($"/api/characters/{figure}/pose", new CharacterPoseRequest(new(), new("rightHand", [-4, 1.5, 0.5])));
        var there = (await pulled.Content.ReadFromJsonAsync<CharacterPoseResult>())!;
        Assert.StartsWith("The right hand stopped", Assert.Single(there.Notes), StringComparison.Ordinal);
        using var kept = await client.PostAsJsonAsync($"/api/characters/{figure}/pose", new CharacterPoseRequest(there.Pose));
        Assert.Empty((await kept.Content.ReadFromJsonAsync<CharacterPoseResult>())!.Notes);
    }

    [Fact]
    public async Task ASavedMotionPlaysInASceneWithEveryJointWhereItWasMade()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        var down = new CharacterPose(Hips: [0.1, -0.3, 0.1], HipsTurn: [0, 25, 0], Spine: [20, 0, 0], RightArm: new(Upper: [0.2, 0, 1]));
        var script = new CharacterMotionScript("Duck", 1, false, [new(0, new()), new(1, down)]);
        var kept = await (await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest("Duck", script))).Content.ReadFromJsonAsync<JsonElement>();
        var scene = (await (await client.PostAsJsonAsync("/api/scenes", new { name = "Duck" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var actor = Guid.NewGuid();
        using var saved = await client.PutAsJsonAsync($"/api/scenes/{scene}", new
        {
            expectedVersion = 1, name = "Duck",
            camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d },
            environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
            instances = new[] { new { id = actor, assetId = figure, name = "Actor", position = (double[])[0d, 0d, 0d], rotation = (double[])[0d, 0d, 0d], scale = (double[])[1d, 1d, 1d],
                clip = new { clipAssetId = kept.GetProperty("id").GetGuid(), clipName = "Duck", start = 0d, end = 1d, speed = 1d, time = 0d, loop = false, rootMotion = "Offset" } } },
        });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var sample = await client.GetFromJsonAsync<JsonElement>($"/api/scenes/{scene}/instances/{actor}/motion-sample?time=1");
        var body = Figure();
        body.Take(body.Resolve(down));
        foreach (var joint in sample.GetProperty("joints").EnumerateArray())
        {
            var place = joint.GetProperty("worldPosition").EnumerateArray().Select(value => value.GetDouble()).ToArray();
            var node = Array.FindIndex([.. body.Model.Nodes], candidate => candidate.Name == joint.GetProperty("bone").GetString());
            Near(body.At(node), V(place[0], place[1], place[2]));
        }
    }

    [Fact]
    public async Task GoingBackToAnOlderVersionKeepsItAndAStaleEditReplacesNothing()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        CharacterMotionScript Bow(double by) => new(null, 1, true, [new(0, new()), new(0.5, new(Spine: [by, 0, 0])), new(1, new())]);
        async Task<(HttpStatusCode Status, Guid Id, string Name)> Save(double by, string name, Guid? replaces)
        {
            using var answer = await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest(name, Bow(by), replaces));
            if (!answer.IsSuccessStatusCode) return (answer.StatusCode, Guid.Empty, await answer.Content.ReadAsStringAsync());
            var asset = await answer.Content.ReadFromJsonAsync<JsonElement>();
            return (answer.StatusCode, asset.GetProperty("id").GetGuid(), asset.GetProperty("displayName").GetString()!);
        }
        async Task<CharacterClipSummary> Listed() => Assert.Single((await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}"))!.Clips);

        // A slash is part of the name, not a folder.
        var first = await Save(20, "Idle/bow", null);
        Assert.Equal("Idle/bow", first.Name);
        Assert.Equal("Idle/bow", (await Listed()).Name);
        // The same motion saved twice is one motion.
        Assert.Equal(first.Id, (await Save(20, "Idle/bow", null)).Id);

        var second = await Save(40, "Idle/bow", first.Id);
        Assert.Equal(second.Id, (await Listed()).AssetId);
        // Someone still holding the first version is told, and the second stays in use.
        var stale = await Save(60, "Idle/bow", first.Id);
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Contains("newer version", stale.Name, StringComparison.Ordinal);
        Assert.Equal(second.Id, (await Listed()).AssetId);

        // Undone back to the first version and saved, that is the version in use.
        var back = await Save(20, "Idle/bow", second.Id);
        Assert.Equal(HttpStatusCode.OK, back.Status);
        Assert.NotEqual(first.Id, back.Id);
        var kept = await Listed();
        Assert.Equal((back.Id, 20d), (kept.AssetId, kept.Script!.Keys[1].Pose.Spine![0]));

        // A saved loop is still a loop when it is played from its file.
        var frames = await (await client.PostAsJsonAsync($"/api/characters/{figure}/frames", new CharacterMotionSource(Clip: "Idle/bow", ClipAssetId: back.Id))).Content.ReadFromJsonAsync<CharacterMotionFrames>();
        Assert.True(frames!.Loop);
    }

    [Theory]
    [InlineData(200, 400, "sheet holds")]
    [InlineData(1, 900, "")]
    public async Task ASheetIsBoundedHoweverItIsAskedFor(int copies, int height, string says)
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        string[] every = ["front", "left", "right", "back", "three-quarter", "top"];
        var views = copies == 1 ? FrontOnly : [.. Enumerable.Repeat(every, copies).SelectMany(view => view)];
        // The same view asked for many times is one view, and a motion with no times named is held to the same size.
        using var answer = await client.PostAsJsonAsync($"/api/characters/{figure}/picture",
            new CharacterPictureRequest(copies == 1 ? new(Pose: new()) : new(Motion: "walk"), null, views, copies == 1 ? height : 900));
        if (says.Length == 0) { Assert.Equal(HttpStatusCode.OK, answer.StatusCode); return; }
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Contains(says, await answer.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mesh")]
    [InlineData("accessor")]
    public void ABrokenFileIsRefusedInWordsAndNeverThrows(string what)
    {
        var bytes = Fixture("rigged-figure.glb");
        var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        var root = System.Text.Json.Nodes.JsonNode.Parse(bytes.AsSpan(20, length))!.AsObject();
        if (what == "mesh") { foreach (var node in root["nodes"]!.AsArray()) if (node!["mesh"] is not null) node["mesh"] = 99; }
        else foreach (var accessor in root["accessors"]!.AsArray()) accessor!.AsObject().Remove("componentType");
        var json = System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()).ToList();
        while (json.Count % 4 != 0) json.Add(0x20);
        byte[] broken = [.. bytes[..12], .. BitConverter.GetBytes(json.Count), .. bytes[16..20], .. json, .. bytes[(20 + length)..]];
        BinaryPrimitives.WriteInt32LittleEndian(broken.AsSpan(8), broken.Length);
        var (model, error) = SkinnedModel.Read(broken);
        Assert.Null(model);
        Assert.NotEmpty(error!);
    }

    [Theory]
    [InlineData(JobState.Running, true)]
    [InlineData(JobState.Cancelled, false)]
    public async Task ARigBeingMadeIsFoundAgainByTheModelItIsFor(JobState state, bool found)
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var (statue, other) = (await ImportAsync(client, "asymmetric-post.glb"), await ImportAsync(client, "asymmetric-block.glb"));
        var job = new JobRecord
        {
            Id = Guid.NewGuid(), ShotCode = "Statue", Kind = "Rig", State = state.ToString(), Phase = "Finding the joints", Backend = "Reference Asset Compiler",
            WorkType = "Model", RequestJson = $$"""{"sourceAssetId":"{{statue}}"}""", CreatedAt = DateTimeOffset.UtcNow,
            // Held by someone else for now, so nothing here picks it up.
            LeaseOwner = "test", LeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
        };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            db.Jobs.Add(job);
            await db.SaveChangesAsync();
        }
        Assert.Equal(found ? job.Id : null, (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{statue}"))!.RigJobId);
        Assert.Null((await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{other}"))!.RigJobId);
    }

    [Fact]
    public async Task AClipForAnotherSkeletonIsNotOfferedAndNotPlayed()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        var clips = await ImportAsync(client, "clip-arm-raise.glb");
        var other = await ImportAsync(client, "clip-other-proportions.glb");
        var detail = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{figure}");
        Assert.Contains(detail!.Clips, clip => clip.AssetId == clips && clip.Name == "Arm raise" && !clip.InThisModel);
        using var played = await client.PostAsJsonAsync($"/api/characters/{figure}/measure", new CharacterMotionSource(Clip: "Arm raise", ClipAssetId: clips));
        Assert.Equal(HttpStatusCode.OK, played.StatusCode);
        using var refused = await client.PostAsJsonAsync($"/api/characters/{figure}/measure", new CharacterMotionSource(Clip: "Arm raise", ClipAssetId: other));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("different skeleton", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAssistantCanPoseLookMeasureAndKeepButNotRigOrApprove()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        await ImportAsync(client, "rigged-figure.glb");
        var tools = (await McpAsync(client, "tools/list", new { })).GetProperty("tools").EnumerateArray()
            .Where(tool => tool.GetProperty("name").GetString()!.Contains("character", StringComparison.Ordinal))
            .ToDictionary(tool => tool.GetProperty("name").GetString()!, tool => tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        string[] names = ["check_character_rig", "get_character", "get_character_motion", "list_character_notes", "list_characters", "look_at_character", "measure_character_motion", "pose_character", "preview_character_joints", "save_character_motion", "suggest_character_joints"];
        Assert.Equal(names, tools.Keys.Order(StringComparer.Ordinal));
        Assert.All(tools, tool => Assert.Equal(tool.Key is not ("save_character_motion" or "suggest_character_joints"), tool.Value));

        var look = await ToolAsync(client, "look_at_character", new { character = "rigged-figure", source = new { motion = "squat" }, views = FrontOnly, cellHeight = 200 });
        var image = look.GetProperty("content")[0];
        Assert.Equal("image", image.GetProperty("type").GetString());
        Assert.Equal(200, BinaryPrimitives.ReadInt32BigEndian(image.GetProperty("data").GetBytesFromBase64().AsSpan(20)));

        var script = new { duration = 1, loop = false, keys = new object[] { new { time = 0, pose = new { } }, new { time = 1, pose = new { head = Nodding } } } };
        var kept = await ToolAsync(client, "save_character_motion", new { character = "rigged-figure", name = "Nod", script });
        Assert.Contains("Pending", kept.GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);

        // A refusal has to reach the assistant in words it can act on.
        var wrong = await ToolAsync(client, "measure_character_motion", new { character = "rigged-figure", source = new { motion = "moonwalk" } });
        Assert.True(wrong.GetProperty("isError").GetBoolean());
        Assert.Contains("moonwalk", wrong.GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-0.25f, true)]
    [InlineData(-0.08f, false)]
    public void AHipBuiltPartwayDownTheThighIsCalledWhatItLooksLike(float lower, bool found)
    {
        // The rest of the figure is as it was: only where the leg is hung, and how long its thigh is, change.
        var body = Rewired((name, at) => name is "LeftUpperLeg" or "RightUpperLeg" ? at with { Y = at.Y + lower } : name is "LeftLowerLeg" or "RightLowerLeg" ? at with { Y = at.Y - lower } : at);
        var hips = CharacterChecks.Rig(body).Where(finding => finding.What.Contains("second knee", StringComparison.Ordinal)).ToArray();
        Assert.Equal(found, hips.Length == 1);
        if (found) Assert.Equal(("problem", 31.0), (hips[0].Level, Math.Round(hips[0].Amount!.Value)));
    }

    [Fact]
    public void AKneeNearTheAnkleIsWorthALook()
    {
        var body = Rewired((name, at) => name switch { "LeftLowerLeg" => at with { Y = at.Y - 0.15f }, "LeftFoot" => at with { Y = at.Y + 0.15f }, _ => at });
        var found = Assert.Single(CharacterChecks.Rig(body), finding => finding.What.Contains("middle of its limb", StringComparison.Ordinal));
        Assert.Equal(("watch", "left knee"), (found.Level, found.Where));
        Assert.DoesNotContain(CharacterChecks.Rig(Figure()), finding => finding.What.Contains("middle of its limb", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANoteKeepsWhatWasOnScreenAndIsReadByTheAssistantAcrossVersions()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var (first, second) = (await ImportAsync(client, "rigged-figure.glb"), await ImportAsync(client, "mannequin.glb", ModelFixtures.CompilerNamed()));
        using (var stacked = await client.PostAsJsonAsync($"/api/assets/{first}/revisions", new AddAssetRevisionRequest(second))) Assert.True(stacked.IsSuccessStatusCode, await stacked.Content.ReadAsStringAsync());

        using var kept = await client.PostAsJsonAsync($"/api/characters/{first}/notes",
            new CharacterNoteRequest("The knee bends too low.", "leftLowerLeg", new CharacterMotionSource(Motion: "squat"), 0.5, 1.2, 0.1));
        Assert.True(kept.IsSuccessStatusCode, await kept.Content.ReadAsStringAsync());
        // Read from the other version, by a page and by an assistant alike.
        var note = Assert.Single((await client.GetFromJsonAsync<CharacterNote[]>($"/api/characters/{second}/notes"))!);
        Assert.Equal((first, "Open", "leftLowerLeg", "squat", 0.5, 1.2, false), (note.AssetId, note.State, note.Context.Part, note.Context.Source!.Motion, note.Context.Time, note.ViewYaw, note.Context.ByAssistant));
        var read = await ToolAsync(client, "list_character_notes", new { character = second });
        Assert.Contains("The knee bends too low.", read.GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        // It is an ordinary review note in Assets as well.
        Assert.Equal(note.Id, Assert.Single((await client.GetFromJsonAsync<AssetReviewNoteSummary[]>($"/api/assets/{first}/review-notes"))!).Id);

        // A suggestion is a note too, and moves nothing.
        double[] knee = [0.12, 0.55, 0.01], tail = [0, 1, 0];
        var joints = new { leftLowerLeg = knee };
        var preview = await ToolAsync(client, "preview_character_joints", new { character = second, joints });
        Assert.Equal("image", preview.GetProperty("content")[0].GetProperty("type").GetString());
        var before = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{second}");
        var suggested = await ToolAsync(client, "suggest_character_joints", new { character = second, joints, why = "It sits in the shin." });
        Assert.False(suggested.TryGetProperty("isError", out var wrong) && wrong.GetBoolean(), suggested.ToString());
        var idea = (await client.GetFromJsonAsync<CharacterNote[]>($"/api/characters/{second}/notes"))![0];
        Assert.True(idea.Context.ByAssistant);
        Assert.Equal(knee, idea.Context.Joints!["leftLowerLeg"]);
        Assert.Equal(before!.ContentHash, (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{second}"))!.ContentHash);
        var refused = await ToolAsync(client, "suggest_character_joints", new { character = second, joints = new { tail }, why = "Because." });
        Assert.True(refused.GetProperty("isError").GetBoolean());
        Assert.Contains("tail", refused.GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);

        // Dealt with by a person: gone from what an assistant is asked to look at, still there to be read.
        using (var done = await client.PostAsync($"/api/asset-review-notes/{note.Id}/resolve", null)) Assert.True(done.IsSuccessStatusCode);
        Assert.DoesNotContain("too low", (await ToolAsync(client, "list_character_notes", new { character = second })).ToString(), StringComparison.Ordinal);
        Assert.Contains("too low", (await ToolAsync(client, "list_character_notes", new { character = second, resolved = true })).ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"body":"  "}""", "note")]
    [InlineData("""{"body":"x","part":"leftTail"}""", "leftTail")]
    [InlineData("""{"body":"x","time":-1}""", "seconds")]
    [InlineData("""{"body":"x","source":{"motion":"walk","pose":{}}}""", "one motion")]
    public async Task ANoteThatSaysNothingUsefulIsRefused(string body, string says)
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        using var refused = await client.PostAsync($"/api/characters/{figure}/notes", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(says, await refused.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AProjectBroughtInAgainKeepsItsNotesOnItsOwnCopyOfTheClip()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var figure = await ImportAsync(client, "rigged-figure.glb");
        var script = new CharacterMotionScript("Bow", 1, false, [new(0, new()), new(1, new(Spine: [30, 0, 0]))]);
        var clip = (await (await client.PostAsJsonAsync($"/api/characters/{figure}/motions", new SaveCharacterMotionRequest("Bow", script))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using (var kept = await client.PostAsJsonAsync($"/api/characters/{figure}/notes", new CharacterNoteRequest("The bow is stiff.", "hips", new CharacterMotionSource(Clip: "Bow", ClipAssetId: clip), 0.5)))
            Assert.True(kept.IsSuccessStatusCode, await kept.Content.ReadAsStringAsync());
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(await client.GetByteArrayAsync("/api/export/working-package")) { Headers = { ContentType = new MediaTypeHeaderValue("application/zip") } }, "file", "notes.zip");
        using var imported = await client.PostAsync("/api/projects/import", content);
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
        var copy = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!.ProjectId;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var note = await db.AssetReviewNotes.IgnoreQueryFilters().SingleAsync(row => row.ProjectId == copy);
        var context = JsonSerializer.Deserialize<CharacterNoteContext>(note.Context!, JsonSerializerOptions.Web)!;
        Assert.Equal(("hips", 0.5, "Bow"), (context.Part, context.Time, context.Source!.Clip));
        Assert.NotEqual(clip, context.Source.ClipAssetId);
        Assert.Equal(copy, (await db.Assets.IgnoreQueryFilters().SingleAsync(asset => asset.Id == context.Source.ClipAssetId)).ProjectId);
    }

    [Fact]
    public void ANoteCopiedWithItsProjectPointsAtTheCopiedClip()
    {
        var (old, now) = (Guid.NewGuid(), Guid.NewGuid());
        var stored = JsonSerializer.Serialize(new CharacterNoteContext("hips", new CharacterMotionSource(Clip: "Wave", ClipAssetId: old), 1), JsonSerializerOptions.Web);
        Assert.Contains(now.ToString(), CharacterStudio.Moved(stored, new Dictionary<Guid, Guid> { [old] = now }), StringComparison.Ordinal);
        var lost = CharacterStudio.Moved(stored, new Dictionary<Guid, Guid>())!;
        Assert.DoesNotContain(old.ToString(), lost, StringComparison.Ordinal);
        Assert.Contains("hips", lost, StringComparison.Ordinal);
        Assert.Null(CharacterStudio.Moved(null, new Dictionary<Guid, Guid>()));
    }

    /// <summary>The figure with its joints hung somewhere else.</summary>
    private static CharacterBody Rewired(Func<string, Vector3, Vector3> hang)
    {
        var (model, _) = SkinnedModel.Read(Fixture("rigged-figure.glb"));
        var moved = new SkinnedModel
        {
            Nodes = [.. model!.Nodes.Select(node => node with { Translation = hang(node.Name, node.Translation) })],
            Order = model.Order, Joints = model.Joints, InverseBind = model.InverseBind, Parts = model.Parts,
        };
        return new CharacterBody(moved, HumanoidMap.Find(moved).Map!);
    }

    private static Task<JsonElement> ToolAsync(HttpClient client, string name, object arguments) => McpAsync(client, "tools/call", new { name, arguments });

    private static async Task<JsonElement> McpAsync(HttpClient client, string method, object parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }) };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        var json = body.TrimStart().StartsWith('{') ? body
            : string.Concat(body.Split('\n').Where(line => line.StartsWith("data:", StringComparison.Ordinal)).Select(line => line[5..].Trim()));
        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.TryGetProperty("error", out var error), error.ToString());
        return document.RootElement.GetProperty("result").Clone();
    }

    private static async Task<Guid> ImportAsync(HttpClient client, string fixture, byte[]? bytes = null)
    {
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(bytes ?? Fixture(fixture));
        content.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
        form.Add(content, "file", fixture);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = form };
        request.Headers.Add("X-Storyboard-Studio", "1");
        using var response = await client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
