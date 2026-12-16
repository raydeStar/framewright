using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// A person stand-in can hold a custom pose: a turn at every joint, kept beside
/// the preset it started from. It survives restarts and working packages, a
/// preset stays a bare name, only well-formed turns are stored, and a still of
/// a custom pose is measured as drawn and told as its nearest preset plus the
/// limbs that moved.
/// </summary>
public sealed class StandInJointPoseTests
{
    private static readonly SceneCameraSummary Camera = new(0.9, 0.42, 6, [0, 0.5, 0], 38);
    private static readonly SceneEnvironmentSummary Lighting = new(2.2, 0.8, 0.9, 1.4);
    private static readonly double[] PersonSize = [0.5, 1.75, 0.3];
    private static readonly string[] PresetPersonKeys = ["shape", "size", "pose"];
    private static readonly string[] CustomPersonKeys = ["shape", "size", "pose", "joints"];
    private static readonly string[] LeftArm = ["left arm"];

    [Fact]
    public async Task ACustomPoseSurvivesARestartAndAWorkingPackageAndAPresetStaysAName()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-stand-in-joints", Guid.NewGuid().ToString("N"));
        Guid sceneId;
        var raised = Guid.NewGuid();
        var returned = Guid.NewGuid();
        var plain = Guid.NewGuid();
        try
        {
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                sceneId = await CreateSceneAsync(client, "Joints");
                var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Joints", Camera, Lighting,
                [
                    // Sent unrounded, as a handle drag leaves it.
                    Person(raised, "Raised", new ScenePlaceholderSummary("Person", PersonSize, "Pointing",
                        Joints: Turns("Pointing", ("leftShoulder", [-1.20000004, 0, 0.29999996])))),
                    // Turned back to the preset's own turns, it stores nothing more than the name.
                    Person(returned, "Returned", new ScenePlaceholderSummary("Person", PersonSize, "Seated", Joints: Turns("Seated"))),
                    Person(plain, "Plain", new ScenePlaceholderSummary("Person", PersonSize, "Walking")),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                AssertPosed((await saved.Content.ReadFromJsonAsync<SceneSummary>())!);
            }

            using (var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = restarted.CreateClient())
            {
                var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                AssertPosed(scene);

                // A preset person describes exactly as it did before joints existed.
                using (var raw = JsonDocument.Parse(await client.GetStringAsync($"/api/scenes/{sceneId}")))
                {
                    foreach (var instance in raw.RootElement.GetProperty("instances").EnumerateArray())
                    {
                        var keys = instance.GetProperty("placeholder").EnumerateObject().Select(x => x.Name).ToArray();
                        Assert.Equal(instance.GetProperty("name").GetString() == "Raised" ? CustomPersonKeys : PresetPersonKeys, keys);
                    }
                }

                // A working package carries the pose into a new project.
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                var content = new MultipartFormDataContent();
                var file = new ByteArrayContent(package);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                content.Add(file, "file", "joints.zip");
                var imported = await client.PostAsync("/api/projects/import", content);
                Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
                var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
                (await client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
                var scenes = (await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!;
                var copy = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{Assert.Single(scenes, x => x.Name == "Joints").Id}"))!;
                AssertPosed(copy);

                // The copy saves as it stands, and choosing a preset again drops the turns.
                var resaved = await client.PutAsJsonAsync($"/api/scenes/{copy.Id}", new SaveSceneRequest(copy.Version, copy.Name, Camera, Lighting,
                    copy.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale, x.Placeholder)).ToArray()));
                Assert.Equal(HttpStatusCode.OK, resaved.StatusCode);
                var kept = (await resaved.Content.ReadFromJsonAsync<SceneSummary>())!;
                AssertPosed(kept);
                var reset = await client.PutAsJsonAsync($"/api/scenes/{copy.Id}", new SaveSceneRequest(kept.Version, copy.Name, Camera, Lighting,
                    kept.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale,
                        x.Name == "Raised" ? x.Placeholder! with { Pose = "Kneeling", Joints = null } : x.Placeholder)).ToArray()));
                Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
                var kneeling = Assert.Single((await reset.Content.ReadFromJsonAsync<SceneSummary>())!.Instances, x => x.Name == "Raised").Placeholder!;
                Assert.Equal("Kneeling", kneeling.Pose);
                Assert.Null(kneeling.Joints);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }

        static void AssertPosed(SceneSummary scene)
        {
            var custom = Assert.Single(scene.Instances, x => x.Name == "Raised").Placeholder!;
            Assert.Equal("Pointing", custom.Pose);
            var joints = Assert.IsAssignableFrom<IReadOnlyDictionary<string, double[]>>(custom.Joints);
            Assert.Equal(PersonPose.Joints, joints.Keys.ToArray());
            Assert.Equal([-1.2, 0, 0.3], joints["leftShoulder"]);
            Assert.Equal([-1.5, 0, 0], joints["rightShoulder"]);
            Assert.Equal([0, -0.15, 0], joints["neck"]);

            var returnedPose = Assert.Single(scene.Instances, x => x.Name == "Returned").Placeholder!;
            Assert.Equal("Seated", returnedPose.Pose);
            Assert.Null(returnedPose.Joints);
            Assert.Null(Assert.Single(scene.Instances, x => x.Name == "Plain").Placeholder!.Joints);
        }
    }

    [Fact]
    public async Task EveryJointRefusalLeavesTheSceneAsItWas()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var sceneId = await CreateSceneAsync(client, "Joint refusals");
        var person = Guid.NewGuid();
        var posed = new ScenePlaceholderSummary("Person", PersonSize, "Neutral", Joints: Turns("Neutral", ("neck", [0, 0.5, 0])));
        (await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Joint refusals", Camera, Lighting,
            [Person(person, "Mara", posed)]))).EnsureSuccessStatusCode();

        var missing = Turns("Neutral").Where(x => x.Key != "rightKnee").ToDictionary(x => x.Key, x => x.Value);
        var unknown = new Dictionary<string, double[]>(Turns("Neutral")) { ["tail"] = [0, 0, 0] };
        var refusals = new (string Why, ScenePlaceholderSummary Placeholder)[]
        {
            ("joints on a box", new ScenePlaceholderSummary("Box", [1, 1, 1], Joints: Turns("Neutral"))),
            ("a missing joint", posed with { Joints = missing }),
            ("an unknown joint", posed with { Joints = unknown }),
            ("a turn past half a revolution", posed with { Joints = Turns("Neutral", ("leftElbow", [4, 0, 0])) }),
            ("a turn with two angles", posed with { Joints = Turns("Neutral", ("leftElbow", [0.2, 0])) }),
        };
        foreach (var (why, placeholder) in refusals)
        {
            var refused = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(2, "Joint refusals", Camera, Lighting, [Person(person, "Mara", placeholder)]));
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, $"Expected {why} to be refused, got {refused.StatusCode}.");
        }

        var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
        Assert.Equal(2, scene.Version);
        Assert.Equal([0, 0.5, 0], Assert.Single(scene.Instances).Placeholder!.Joints!["neck"]);
    }

    [Fact]
    public async Task AStillOfACustomPoseIsMeasuredAsDrawnAndToldAsItsNearestPresetAndTheLimbsThatMoved()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var sceneId = await CreateSceneAsync(client, "Posed still");
        var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Posed still", Camera, Lighting,
        [
            SceneBlockingTests.Instance("Hero", [-0.8, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", PersonSize, "Pointing",
                Joints: Turns("Pointing", ("leftShoulder", [-1.2, 0, 0.3])))),
            SceneBlockingTests.Instance("Twin", [0.8, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", PersonSize, "Pointing")),
            // Started walking and turned all the way into another preset: told as that preset.
            SceneBlockingTests.Instance("Kneeler", [0, 0.875, -2], [0, 0, 0], new ScenePlaceholderSummary("Person", PersonSize, "Walking",
                Joints: PersonPose.Joints.ToDictionary(x => x, x => PersonPose.PresetTurn("Kneeling", x)))),
        ]));
        saved.EnsureSuccessStatusCode();
        var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;

        var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
        var shot = studio.Shots[0];
        using var still = await SceneBlockingTests.RenderStillAsync(client, sceneId, shot.Id, scene.Version, shot.Version,
            new SceneCameraSummary(0, 0.1, 7, [0, 0.9, 0], 40), shot.DurationFrames / (double)studio.Project.FramesPerSecond,
            SceneBlockingTests.PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight));
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
        var contract = (await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{binding.Id}/blocking"))!;

        var hero = Assert.Single(contract.Objects, x => x.Name == "Hero");
        var twin = Assert.Single(contract.Objects, x => x.Name == "Twin");
        var kneeler = Assert.Single(contract.Objects, x => x.Name == "Kneeler");
        Assert.Equal("Pointing", hero.Pose);
        Assert.Equal(LeftArm, hero.PoseChanges);
        Assert.Equal(("Pointing", (string[]?)null), (twin.Pose, twin.PoseChanges));
        Assert.Equal(("Kneeling", (string[]?)null), (kneeler.Pose, kneeler.PoseChanges));
        // The raised arm reaches out sideways, so the posed figure is measured wider than its twin.
        Assert.True(hero.Width > twin.Width * 1.1, $"The posed figure is {hero.Width} wide; its twin is {twin.Width}.");

        Assert.Contains("- Human 1 'Hero': ", contract.Contract);
        Assert.Contains("; a custom pose close to pointing, with the left arm moved; facing front", contract.Contract);
        Assert.Contains("- Human 2 'Twin': ", contract.Contract);
        Assert.Contains("; pointing pose; facing front", contract.Contract);
        Assert.Contains("; kneeling pose; facing front", contract.Contract);

        // An agent reading the selected figure is told the same: not a bare preset.
        var heroId = Assert.Single(scene.Instances, x => x.Name == "Hero").Id;
        using var context = (await client.GetFromJsonAsync<JsonDocument>(
            $"/api/webmcp/director/scene-context?sceneId={sceneId}&instanceId={heroId}&directorMode=true&time=0"))!;
        var placeholder = context.RootElement.GetProperty("data").GetProperty("selectedObject").GetProperty("placeholder");
        Assert.Equal("Pointing", placeholder.GetProperty("pose").GetString());
        Assert.Equal("Pointing", placeholder.GetProperty("customPose").GetProperty("closeTo").GetString());
        Assert.Equal(LeftArm, placeholder.GetProperty("customPose").GetProperty("moved").EnumerateArray().Select(x => x.GetString()));
        var twinId = Assert.Single(scene.Instances, x => x.Name == "Twin").Id;
        using var plain = (await client.GetFromJsonAsync<JsonDocument>(
            $"/api/webmcp/director/scene-context?sceneId={sceneId}&instanceId={twinId}&directorMode=true&time=0"))!;
        var preset = plain.RootElement.GetProperty("data").GetProperty("selectedObject").GetProperty("placeholder");
        Assert.True(!preset.TryGetProperty("customPose", out var none) || none.ValueKind == JsonValueKind.Null, "A preset figure has no custom pose.");
    }

    /// <summary>A preset's turns at every joint, with the named joints turned instead.</summary>
    private static Dictionary<string, double[]> Turns(string preset, params (string Joint, double[] Turn)[] changes)
    {
        var turns = PersonPose.Joints.ToDictionary(x => x, x => PersonPose.PresetTurn(preset, x).ToArray(), StringComparer.Ordinal);
        foreach (var (joint, turn) in changes) turns[joint] = turn;
        return turns;
    }

    private static SaveSceneInstanceRequest Person(Guid id, string name, ScenePlaceholderSummary placeholder) =>
        new(id, null, name, [0, 0.875, 0], [0, 0, 0], [1, 1, 1], placeholder);

    private static async Task<Guid> CreateSceneAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/scenes", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
    }
}
