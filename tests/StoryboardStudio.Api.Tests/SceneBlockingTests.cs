using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using static StoryboardStudio.Api.Services.SceneFraming;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// The blocking contract of a scene still: where each object sits in the
/// frame, derived on the service from the still's frozen snapshot. Its
/// geometry is held to fixtures/scene-blocking/projection.json, which
/// unit/sceneBlocking.test.ts holds to three.js and the figure the viewport
/// draws, so the service and the picture cannot drift apart.
/// </summary>
public sealed class SceneBlockingTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public void TheServicePosesMeasuresAndTellsEveryFixtureFigureAsTheViewportDoes()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        static void Close(double expected, double actual, string label) =>
            Assert.True(Math.Abs(expected - actual) < 1e-5, $"{label}: {actual} is not {expected}");

        // Every preset turns every joint as the viewport's table does.
        var turns = fixture.RootElement.GetProperty("poseTurns");
        Assert.Equal(SceneService.SupportedPoses, turns.EnumerateObject().Select(x => x.Name));
        foreach (var preset in turns.EnumerateObject())
        {
            Assert.Equal(PersonPose.Joints, preset.Value.EnumerateObject().Select(x => x.Name));
            foreach (var joint in preset.Value.EnumerateObject())
                Assert.Equal(joint.Value.EnumerateArray().Select(x => x.GetDouble()), PersonPose.PresetTurn(preset.Name, joint.Name));
        }

        // Measured from the parts, a preset has the bounds three.js gave it.
        foreach (var (pose, extents) in PersonExtents)
        {
            var measured = PersonPose.Extents(pose, null);
            for (var index = 0; index < 6; index++) Close(extents[index], measured[index], $"{pose} extent {index}");
        }

        var custom = fixture.RootElement.GetProperty("customPoses").EnumerateArray().ToArray();
        Assert.Equal(8, custom.Length);
        foreach (var item in custom)
        {
            var name = item.GetProperty("name").GetString()!;
            var joints = item.GetProperty("joints").EnumerateObject()
                .ToDictionary(x => x.Name, x => x.Value.EnumerateArray().Select(value => value.GetDouble()).ToArray(), StringComparer.Ordinal);
            Assert.Equal(PersonPose.Joints, joints.Keys);
            Assert.Null(PersonPose.Validate(joints));
            var pose = item.GetProperty("pose").GetString();
            var measured = PersonPose.Extents(pose, joints);
            var expected = item.GetProperty("extents").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            for (var index = 0; index < 6; index++) Close(expected[index], measured[index], $"{name} extent {index}");
            var (nearest, changed) = PersonPose.Describe(joints);
            Assert.Equal(item.GetProperty("nearest").GetString(), nearest);
            Assert.Equal(item.GetProperty("changed").EnumerateArray().Select(x => x.GetString()), changed);
        }
    }

    [Fact]
    public void TheServiceFramesEveryFixtureCornerWhereTheViewportDrawsIt()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        var extents = fixture.RootElement.GetProperty("personExtents");
        Assert.Equal(extents.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal), PersonExtents.Keys.Order(StringComparer.Ordinal));
        foreach (var pose in extents.EnumerateObject())
            Assert.Equal(pose.Value.EnumerateArray().Select(x => x.GetDouble()), PersonExtents[pose.Name]);

        var cases = fixture.RootElement.GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(7, cases.Length);
        foreach (var item in cases)
        {
            var name = item.GetProperty("name").GetString();
            var delivery = Doubles(item.GetProperty("delivery"));
            var camera = CameraFor(item.GetProperty("camera").Deserialize<SceneCameraSummary>(WebJson)!, delivery[0] / delivery[1]);
            var position = Doubles(item.GetProperty("position"));
            var rotation = Doubles(item.GetProperty("rotation"));
            var scale = Doubles(item.GetProperty("scale"));
            var index = 0;
            foreach (var corner in item.GetProperty("corners").EnumerateArray())
            {
                var view = ToView(camera, ToWorld(Vector.From(Doubles(corner.GetProperty("local"))), position, rotation, scale));
                var expectedView = Doubles(corner.GetProperty("view"));
                Close(expectedView[0], view.X, $"{name} corner {index} view x");
                Close(expectedView[1], view.Y, $"{name} corner {index} view y");
                Close(expectedView[2], view.Z, $"{name} corner {index} view z");
                if (corner.GetProperty("frame").ValueKind == JsonValueKind.Null)
                    Assert.True(view.Z >= -0.01, $"{name} corner {index} is behind the camera");
                else
                {
                    var frame = ToFrame(camera, view);
                    var expected = Doubles(corner.GetProperty("frame"));
                    Close(expected[0], frame.Across, $"{name} corner {index} across");
                    Close(expected[1], frame.Down, $"{name} corner {index} down");
                }
                index++;
            }
        }

        // The same cases, framed as whole objects.
        (Framed? Framed, string? Missing) FrameCase(string caseName)
        {
            var item = cases.Single(x => x.GetProperty("name").GetString() == caseName);
            var delivery = Doubles(item.GetProperty("delivery"));
            var camera = CameraFor(item.GetProperty("camera").Deserialize<SceneCameraSummary>(WebJson)!, delivery[0] / delivery[1]);
            var corners = item.GetProperty("corners").EnumerateArray()
                .Select(corner => ToWorld(Vector.From(Doubles(corner.GetProperty("local"))), Doubles(item.GetProperty("position")), Doubles(item.GetProperty("rotation")), Doubles(item.GetProperty("scale"))))
                .ToArray();
            return Frame(camera, corners);
        }
        Assert.Empty(FrameCase("person centred").Framed!.Cropped);
        Assert.Equal(["left"], FrameCase("box over the left edge").Framed!.Cropped);
        Assert.Contains("camera", FrameCase("box straddling the camera").Framed!.Cropped);
        Assert.Equal("behind the camera", FrameCase("box behind the camera").Missing);
    }

    [Theory]
    [InlineData(0, "Front")]
    [InlineData(20, "Front")]
    [InlineData(-24, "Front")]
    [InlineData(30, "Three-quarter right")]
    [InlineData(-50, "Three-quarter left")]
    [InlineData(70, "Profile right")]
    [InlineData(-90, "Profile left")]
    [InlineData(114, "Profile right")]
    [InlineData(120, "Back")]
    [InlineData(-180, "Back")]
    public void AFiguresFacingIsTheSketchFacingTheStillShows(double turnDegrees, string facing)
    {
        // The camera stands on +Z looking back at the figure, so a figure turned
        // toward +X looks toward frame right.
        var camera = CameraFor(new SceneCameraSummary(0, 0.2, 6, [0, 0.9, 0], 38), 16 / 9d);
        Assert.Equal(facing, FacingFor(camera, new Vector(0, 0.875, 0), [0, turnDegrees * Math.PI / 180, 0]));
    }

    [Fact]
    public void AFigureTippedToFaceUpOrDownHasNoFacing()
    {
        var camera = CameraFor(new SceneCameraSummary(0, 0.2, 6, [0, 0.9, 0], 38), 16 / 9d);
        Assert.Null(FacingFor(camera, new Vector(0, 0.2, 0), [-Math.PI / 2, 0, 0]));
        Assert.Null(FacingFor(camera, new Vector(0, 0.2, 0), [Math.PI / 2, 0, 0]));
        // Tipped about the world's X axis after a quarter turn, it still faces frame right.
        Assert.Equal("Profile right", FacingFor(camera, new Vector(0, 0.2, 0), [-Math.PI / 2, Math.PI / 2, 0]));
    }

    [Theory]
    [InlineData("left", -1, 0)]
    [InlineData("right", 1, 0)]
    [InlineData("top", 0, 1)]
    [InlineData("bottom", 0, -1)]
    public void AFigureAcrossEachFrameEdgeIsCutOffByThatEdgeOnly(string edge, int across, int up)
    {
        // Looking straight down +Z's opposite at a figure 6 m away: the frame
        // there is 2·6·tan(19°) high and 2.4 times as wide.
        var camera = CameraFor(new SceneCameraSummary(0, 0, 6, [0, 1, 0], 38), 2.4);
        var halfHeight = 6 * Math.Tan(19 * Math.PI / 180);
        var (min, max) = SceneBlockingService.LocalBox(new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Neutral"));
        double[] position = [across * halfHeight * 2.4, 1 + up * halfHeight, 0];
        var framed = Frame(camera, Corners(min, max).Select(c => ToWorld(c, position, [0, 0, 0], [1, 1, 1])).ToArray()).Framed!;
        Assert.Equal([edge], framed.Cropped);

        // The same figure at the centre is whole, and the edge keeps part of
        // it: about half its height at the top or bottom, and a little more
        // than half its width at a side, where its side face comes into view.
        var centred = Frame(camera, Corners(min, max).Select(c => ToWorld(c, [0, 1, 0], [0, 0, 0], [1, 1, 1])).ToArray()).Framed!;
        Assert.Empty(centred.Cropped);
        Assert.Equal(0.5, centred.CentreAcross, 6);
        var shown = across == 0 ? framed.Height / centred.Height : framed.Width / centred.Width;
        Assert.InRange(shown, 0.4, across == 0 ? 0.6 : 0.75);
    }

    [Fact]
    public void TheContractSaysWhatIsCutOffWhatMovesAndWhereAProneFiguresHeadIs()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { ["pilot"] = "Pilot" };
        SceneBlockingObjectSummary[] objects =
        [
            new(Guid.NewGuid(), "Sleeper", "Person", 0.2, 0.8, 0.3, 0.1, ["left", "bottom"], Pose: "Prone", Facing: "Three-quarter left", FullBody: false,
                IdentityMode: "Exact character", CharacterReferenceId: "pilot", MovesDuringShot: true),
            new(Guid.NewGuid(), "Wall", "Box", 0.9, 0.5, 0.2, 1, ["right", "top", "bottom", "camera"]),
            new(Guid.NewGuid(), "Ghost", "Person", 0.5, 0.5, 0.1, 0.4, [], Pose: "Neutral", Facing: null, FullBody: true,
                IdentityMode: "Exact character", CharacterReferenceId: "missing"),
        ];
        var text = SceneBlockingService.BuildContract(objects, [], names);
        Assert.Contains("- Human 1 'Sleeper': centered at 20% across and 80% down; occupies about 30% of frame width by 10% of frame height; cut off by the left and bottom frame edges; prone pose; lying face down with its head toward frame left; preserve the exact identity from Pilot; use wardrobe described by the shot; the figure is cropped by the frame only as the composition shows. Match the mannequin's silhouette and limb directions in the composition. It moves during the shot and this is its saved placement; where the composition shows it elsewhere, follow the composition.", text);
        Assert.Contains("- Object 2, Box 'Wall': centered at 90% across and 50% down; occupies about 20% of frame width by 100% of frame height; cut off by the right and top and bottom frame edges; partly behind the camera. Preserve", text);
        // An authority the project no longer names is never invented.
        Assert.Contains("- Human 3 'Ghost': centered at 50% across and 50% down; occupies about 10% of frame width by 40% of frame height; neutral pose; create a distinct original person;", text);
        Assert.DoesNotContain("background plate", text);
        Assert.Equal(string.Empty, SceneBlockingService.BuildContract([], ["Floor"], names));
    }

    [Fact]
    public void AWallRunningPastTheLensReachesTheFrameEdge()
    {
        // The camera stands at z 6 looking toward -Z; a thin wall a metre to
        // its right runs from 5 m in front of it to 5 m behind it. Only its far
        // end has corners in front of the lens, but the wall itself sweeps out
        // to the right edge of the frame and past the top and bottom.
        var camera = CameraFor(new SceneCameraSummary(0, 0, 6, [0, 1, 0], 38), 2.4);
        var wall = Corners(new Vector(-0.1, -1, -5), new Vector(0.1, 1, 5)).Select(c => c + new Vector(1, 1, 6)).ToArray();
        var framed = Frame(camera, wall).Framed!;
        Assert.Equal(["right", "top", "bottom", "camera"], framed.Cropped);
        Assert.Equal(1, framed.Right);
        Assert.InRange(framed.Left, 0.6, 0.63);
    }

    [Fact]
    public void AnObjectWhollyBesideTheFrameIsOutsideIt()
    {
        var camera = CameraFor(new SceneCameraSummary(0, 0, 6, [0, 1, 0], 38), 2.4);
        var box = Corners(new Vector(-0.5, -0.5, -0.5), new Vector(0.5, 0.5, 0.5)).Select(c => c + new Vector(30, 1, 0)).ToArray();
        Assert.Equal("outside the frame", Frame(camera, box).Missing);
    }

    [Fact]
    public async Task AStillsContractComesFromItsFrozenSnapshotStaysTheSameAndStartsNoWork()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-scene-blocking", Guid.NewGuid().ToString("N"));
        try
        {
            Guid bindingId, sceneId;
            string firstJson;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                var character = await AuthorityAsync(client, "Blocking pilot", "Character");
                var jacket = await AuthorityAsync(client, "Blocking jacket", "Wardrobe");
                var picture = await AssetUploads.ImageAsync(client, "blocking-guard.png");
                var model = await AssetUploads.ModelAsync(client, ModelFixtures.AsymmetricBlock(), "blocking-block.glb");
                var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Blocking" });
                created.EnsureSuccessStatusCode();
                sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                var person = new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Pointing",
                    IdentityMode: "Exact character", CharacterReferenceId: character, WardrobeReferenceId: jacket);
                var instances = new[]
                {
                    Instance("Hero", [0, 0.875, 0], [0, 0, 0], person),
                    Instance("Passer-by", [1.5, 0.875, 0], [0, Math.PI / 2, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking", IdentityMode: "Anonymous")),
                    Instance("Guard cutout", [-1.6, 1, -1], [0, 0, 0], new ScenePlaceholderSummary("Card", [1, 2, 0.01], ImageAssetId: picture.Id, CardRole: "Replace")),
                    Instance("Harbour", [0, 1.5, -4], [0, 0, 0], new ScenePlaceholderSummary("Card", [6, 3, 0.01], ImageAssetId: picture.Id)),
                    Instance("Crate behind", [0, 0.5, 9], [0, 0, 0], new ScenePlaceholderSummary("Box", [1, 1, 1])),
                    Instance("Floor 1", [0, 0.005, 0], [0, 0, 0], new ScenePlaceholderSummary("Plane", [10, 0.01, 10])),
                    new SaveSceneInstanceRequest(Guid.NewGuid(), model.Id, "Lantern", [1.2, 0, -1.5], [0, 0, 0], [1, 1, 1]),
                };
                var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Blocking",
                    new SceneCameraSummary(0.4, 0.3, 8, [0, 1, 0], 38), new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4), instances));
                saved.EnsureSuccessStatusCode();
                var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;

                var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
                var shot = studio.Shots[0];
                var shotCamera = new SceneCameraSummary(0, 0.15, 6, [0, 0.9, 0], 40);
                using var still = await RenderStillAsync(client, sceneId, shot.Id, scene.Version, shot.Version, shotCamera,
                    shot.DurationFrames / (double)studio.Project.FramesPerSecond,
                    PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight));
                Assert.Equal(HttpStatusCode.OK, still.StatusCode);
                var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
                bindingId = binding.Id;

                // The shot lists the stills rendered for it, newest first.
                var shotStills = (await client.GetFromJsonAsync<SceneShotBindingSummary[]>($"/api/shots/{shot.Id}/scene-stills"))!;
                Assert.Equal(binding.Id, Assert.Single(shotStills).Id);

                var work = await CountWorkAsync(factory);
                var response = await client.GetAsync($"/api/scene-stills/{bindingId}/blocking");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                firstJson = await response.Content.ReadAsStringAsync();
                Assert.Equal(work, await CountWorkAsync(factory));
                var contract = JsonSerializer.Deserialize<SceneBlockingContractSummary>(firstJson, WebJson)!;

                Assert.Equal(binding.SnapshotHash, contract.SnapshotHash);
                Assert.Equal(["Hero", "Passer-by", "Guard cutout", "Harbour", "Lantern"], contract.Objects.Select(x => x.Name));
                var hero = contract.Objects[0];
                Assert.Equal(("Person", "Pointing", "Front", true), (hero.Kind, hero.Pose, hero.Facing, hero.FullBody));
                Assert.InRange(hero.CentreAcross, 0.45, 0.55);
                Assert.Equal(character, hero.CharacterReferenceId);
                Assert.Equal("Profile right", contract.Objects[1].Facing);
                Assert.Equal("Replace", contract.Objects[2].CardRole);
                Assert.Equal("Plate", contract.Objects[3].CardRole);
                Assert.Equal("Model", contract.Objects[4].Kind);
                Assert.Equal("behind the camera", Assert.Single(contract.Omitted).Reason);
                Assert.Equal(["Floor 1"], contract.Grounds);

                var text = contract.Contract;
                Assert.StartsWith("BLOCKING OBJECT CONTRACT:\n- The attached composition is a 3D blocking render of this shot.", text);
                Assert.Contains("do not keep their colours, surfaces, or plain shapes. The one exception is a card kept below as the background plate: keep its picture. Convert every object", text);
                Assert.Contains("- Human 1 'Hero': centered at ", text);
                Assert.Contains("pointing pose; facing front (toward the camera); preserve the exact identity from Blocking pilot; use Blocking jacket for clothing, equipment, insignia, and demeanor only; REQUIRED: keep the entire figure visible from head to toe", text);
                Assert.Contains("- Human 2 'Passer-by': ", text);
                Assert.Contains("facing profile right (looking toward frame right); keep the face unreadable or anonymous; use wardrobe described by the shot", text);
                Assert.Contains("- Card 3 'Guard cutout': ", text);
                Assert.Contains("The flat picture stands in for a subject", text);
                Assert.Contains("- Card 4 'Harbour': ", text);
                Assert.Contains("This picture is the background plate", text);
                Assert.Contains("- Object 5, library model 'Lantern': ", text);
                Assert.Contains("- The floor stand-ins ('Floor 1') mark the ground", text);
                Assert.DoesNotContain("Crate behind", text);

                // The same still always gives the same words, and a later
                // scene edit never reaches it.
                Assert.Equal(firstJson, await client.GetStringAsync($"/api/scene-stills/{bindingId}/blocking"));
                var moved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, "Blocking",
                    scene.Camera, scene.Environment,
                    scene.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name,
                        x.Name == "Hero" ? [3, 0.875, 0] : x.Position, x.Rotation, x.Scale, x.Placeholder)).ToArray()));
                moved.EnsureSuccessStatusCode();
                Assert.Equal(firstJson, await client.GetStringAsync($"/api/scene-stills/{bindingId}/blocking"));

                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/scene-stills/{Guid.NewGuid()}/blocking")).StatusCode);
            }

            using (var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = restarted.CreateClient())
            {
                Assert.Equal(firstJson, await client.GetStringAsync($"/api/scene-stills/{bindingId}/blocking"));

                // Another project's still is not this project's to read.
                var other = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest(
                    "Other production", "Isolation", "OT-01", "Other sequence", 24, "2.39:1", 2304, 960));
                other.EnsureSuccessStatusCode();
                var otherId = (await other.Content.ReadFromJsonAsync<ProjectSummary>())!.Id;
                (await client.PostAsync($"/api/projects/{otherId}/activate", null)).EnsureSuccessStatusCode();
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/scene-stills/{bindingId}/blocking")).StatusCode);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task AStillPlacesAFigureTurningOnAPivotWhereItIsAtTheStillsTime()
    {
        // The first live run: a figure walking on a pivot was described at its
        // saved spot in a still taken after it had walked, and the generator
        // drew it where the words said, not where the still showed it.
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-scene-blocking-motion", Guid.NewGuid().ToString("N"));
        try
        {
            using var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false);
            using var client = factory.CreateClient();
            var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Walking in" });
            created.EnsureSuccessStatusCode();
            var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
            var motion = new SceneRigidMotionSummary([0, 0, 4], "Y", 0, 0.55, 2, false);
            var walking = new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking");
            var walker = Instance("Walker", [2.4, 0.875, -0.6], [0, -Math.PI / 2, 0], walking) with { Motion = motion };
            var crate = Instance("Crate", [-1.5, 0.4, -0.5], [0, 0, 0], new ScenePlaceholderSummary("Box", [0.8, 0.8, 0.8]));
            var camera = new SceneCameraSummary(0, 0.1, 7, [0.3, 1, -0.4], 38);
            var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Walking in",
                camera, new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4), [walker, crate]));
            saved.EnsureSuccessStatusCode();
            var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
            var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
            var shotId = studio.Shots[0].Id;
            var png = PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight);

            async Task<SceneBlockingContractSummary> ContractAtAsync(int sceneVersion, double time)
            {
                var shot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(x => x.Id == shotId);
                using var still = await RenderStillAsync(client, sceneId, shotId, sceneVersion, shot.Version, camera, 4, png, time);
                Assert.Equal(HttpStatusCode.OK, still.StatusCode);
                var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
                return (await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{binding.Id}/blocking"))!;
            }

            // Two stills of the one saved scene: at the start, and after the
            // motion has ended, when the figure holds its end pose.
            var start = await ContractAtAsync(scene.Version, 0);
            var end = await ContractAtAsync(scene.Version, 3);
            var (from, to) = (start.Objects.Single(x => x.Name == "Walker"), end.Objects.Single(x => x.Name == "Walker"));
            Assert.Equal((0d, 3d), (from.PlacedAt, to.PlacedAt));
            Assert.True(to.CentreAcross < from.CentreAcross - 0.1, $"The walker should have walked left: {from.CentreAcross} to {to.CentreAcross}.");
            Assert.Null(end.Objects.Single(x => x.Name == "Crate").PlacedAt);
            var (crateBefore, crateAfter) = (start.Objects.Single(x => x.Name == "Crate"), end.Objects.Single(x => x.Name == "Crate"));
            Assert.Equal((crateBefore.CentreAcross, crateBefore.CentreDown, crateBefore.Width, crateBefore.Height), (crateAfter.CentreAcross, crateAfter.CentreDown, crateAfter.Width, crateAfter.Height));
            Assert.Contains("It moves during the shot; this is where it is at 3 s, the moment the composition shows.", end.Contract);
            Assert.DoesNotContain("saved placement", end.Contract);

            // It is exactly where the same figure stands when saved there, still.
            var ended = RigidMotionSampler.Sample(new RigidMotionSampler.Motion(motion.Pivot, motion.Axis, motion.FromRadians, motion.ToRadians, motion.Seconds, motion.PingPong, RigidMotionSampler.LegacyVersion),
                walker.Position, walker.Rotation, walker.Scale, motion.Seconds);
            var placedThere = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, "Walking in", camera, scene.Environment,
                [walker with { Position = ended.Position, Rotation = ended.Rotation, Motion = null }, crate]));
            placedThere.EnsureSuccessStatusCode();
            var still = (await ContractAtAsync((await placedThere.Content.ReadFromJsonAsync<SceneSummary>())!.Version, 0)).Objects.Single(x => x.Name == "Walker");
            Assert.Equal(
                (still.CentreAcross, still.CentreDown, still.Width, still.Height, still.Facing),
                (to.CentreAcross, to.CentreDown, to.Width, to.Height, to.Facing));
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    internal static SaveSceneInstanceRequest Instance(string name, double[] position, double[] rotation, ScenePlaceholderSummary placeholder) =>
        new(Guid.NewGuid(), null, name, position, rotation, [1, 1, 1], placeholder);

    private static async Task<(int Jobs, int Manifests, int Candidates, int Bindings)> CountWorkAsync(StudioApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        return (await db.Jobs.IgnoreQueryFilters().CountAsync(), await db.GenerationManifests.IgnoreQueryFilters().CountAsync(),
            await db.CandidateVersions.IgnoreQueryFilters().CountAsync(), await db.SceneShotBindings.IgnoreQueryFilters().CountAsync());
    }

    private static async Task<string> AuthorityAsync(HttpClient client, string name, string category)
    {
        var response = await client.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
            name, category, $"{name}, as approved.", "Keep it consistent.", "#8ea6cc"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
    }

    internal static async Task<HttpResponseMessage> RenderStillAsync(HttpClient client, Guid sceneId, Guid shotId,
        int expectedSceneVersion, int expectedShotVersion, SceneCameraSummary camera, double endTime, byte[] png, double stillTime = 0)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "blocking-still.png");
        content.Add(new StringContent(shotId.ToString()), "shotId");
        content.Add(new StringContent(expectedSceneVersion.ToString(CultureInfo.InvariantCulture)), "expectedSceneVersion");
        content.Add(new StringContent(expectedShotVersion.ToString(CultureInfo.InvariantCulture)), "expectedShotVersion");
        content.Add(new StringContent("0"), "startTime");
        content.Add(new StringContent(endTime.ToString(CultureInfo.InvariantCulture)), "endTime");
        content.Add(new StringContent(stillTime.ToString(CultureInfo.InvariantCulture)), "stillTime");
        content.Add(new StringContent(JsonSerializer.Serialize(camera)), "camera");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scenes/{sceneId}/shot-stills") { Content = content };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    internal static byte[] PngHeader(int width, int height)
    {
        var bytes = new byte[25];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(bytes, 0);
        "IHDR"u8.CopyTo(bytes.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private static double[] Doubles(JsonElement array) => [.. array.EnumerateArray().Select(x => x.GetDouble())];

    // The fixture rounds to six decimals; a corner a few centimetres from the
    // lens magnifies that rounding, so the tolerance scales with the value.
    private static void Close(double expected, double actual, string label) =>
        Assert.True(Math.Abs(expected - actual) < 1e-5 * Math.Max(1, Math.Abs(expected)), $"{label}: {actual} is not {expected}");

    private static string FixturePath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "fixtures", "scene-blocking", "projection.json");
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("fixtures/scene-blocking/projection.json was not found above the test output directory.");
    }
}
