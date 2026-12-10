using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// An agent's blockout plan can cast the people it proposes, by the same rule
/// the artist's own casting follows. Staging builds nothing, the plan review
/// shows the cast, and Build makes the cast the artist would have placed by
/// hand, through a restart and a working package. The director context then
/// names each stand-in's cast.
/// </summary>
public sealed class SceneBlockoutCastTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SceneCameraSummary Camera = new(0.9, 0.42, 6, [0, 0.5, 0], 38);
    private static readonly SceneEnvironmentSummary Lighting = new(2.2, 0.8, 0.9, 1.4);
    private static readonly string[] CastCategories = ["Character", "Wardrobe", "Role"];

    [Fact]
    public async Task APlannedCastBuildsLikeTheSameCastPlacedByHandThroughARestartAndAPackage()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-cast", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        try
        {
            Guid builtId, handId, planId;
            string pilot, jacket;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                pilot = await CreateAuthorityAsync(client, "Pilot", "Character");
                jacket = await CreateAuthorityAsync(client, "Flight jacket", "Wardrobe");
                var reference = await AssetUploads.ImageAsync(client, "hangar-reference.png");
                var poster = await AssetUploads.ImageAsync(client, "hangar-poster.png");

                var staged = await ProposeAsync(client, Plan(reference, "hangar-cast",
                    new { role = "Pilot", shape = "Person", size = (double[])[0.5, 1.75, 0.3], pose = "Pointing", position = (double[])[0.4, 0.875, 0d],
                        identityMode = "Exact character", characterReferenceId = pilot, wardrobeReferenceId = jacket },
                    new { role = "Stranger", shape = "Person", size = (double[])[0.5, 1.75, 0.3], position = (double[])[-1d, 0.875, -1d],
                        identityMode = "Anonymous", wardrobeReferenceId = jacket },
                    // An anonymous figure carries no face, so a character sent
                    // with it is dropped, as the scene's own save drops it.
                    new { role = "Mechanic", shape = "Person", size = (double[])[0.5, 1.75, 0.3], position = (double[])[1.5d, 0.875, -1d],
                        identityMode = "Anonymous", characterReferenceId = pilot },
                    new { role = "Passer-by", shape = "Person", size = (double[])[0.5, 1.8, 0.3], position = (double[])[-2d, 0.9, -2d] },
                    new { role = "Poster", shape = "Card", size = (double[])[2d, 3d, 0.01], imageAssetId = poster.Id, position = (double[])[0d, 1.5, -3d] },
                    new { role = "Crate", shape = "Box", size = (double[])[1d, 1d, 1d], position = (double[])[2d, 0.5, 0d] }));
                planId = staged.Id;

                // Review shows the cast exactly as Build will make it.
                var plannedPilot = staged.Items.Single(x => x.Role == "Pilot").Placeholder!;
                Assert.Equal(("Exact character", pilot, jacket), (plannedPilot.IdentityMode, plannedPilot.CharacterReferenceId, plannedPilot.WardrobeReferenceId));
                var plannedStranger = staged.Items.Single(x => x.Role == "Stranger").Placeholder!;
                Assert.Equal(("Anonymous", (string?)null, jacket), (plannedStranger.IdentityMode, plannedStranger.CharacterReferenceId, plannedStranger.WardrobeReferenceId));
                Assert.Null(staged.Items.Single(x => x.Role == "Mechanic").Placeholder!.CharacterReferenceId);
                var plannedPasserBy = staged.Items.Single(x => x.Role == "Passer-by").Placeholder!;
                Assert.Equal(((string?)null, (string?)null, (string?)null), (plannedPasserBy.IdentityMode, plannedPasserBy.CharacterReferenceId, plannedPasserBy.WardrobeReferenceId));

                // Staging built nothing and dispatched nothing.
                Assert.Empty((await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!);
                using (var probe = factory.Services.CreateScope())
                {
                    var db = probe.ServiceProvider.GetRequiredService<StudioDbContext>();
                    Assert.Equal(0, await db.SceneInstances.IgnoreQueryFilters().CountAsync());
                    Assert.Equal(0, await db.Jobs.IgnoreQueryFilters().CountAsync());
                }

                var applied = await client.PostAsJsonAsync($"/api/scene-blockouts/{planId}/apply", new { sceneName = "Hangar from plan" });
                Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
                builtId = (await applied.Content.ReadFromJsonAsync<SceneSummary>())!.Id;

                // The same cast placed by hand, saved through the ordinary save.
                var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Hangar by hand" });
                created.EnsureSuccessStatusCode();
                handId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                (await client.PutAsJsonAsync($"/api/scenes/{handId}", new SaveSceneRequest(1, "Hangar by hand", Camera, Lighting,
                [
                    new(Guid.NewGuid(), null, "Pilot", [0.4, 0.875, 0], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Pointing", IdentityMode: "Exact character", CharacterReferenceId: pilot, WardrobeReferenceId: jacket)),
                    new(Guid.NewGuid(), null, "Stranger", [-1, 0.875, -1], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], IdentityMode: "Anonymous", WardrobeReferenceId: jacket)),
                    new(Guid.NewGuid(), null, "Mechanic", [1.5, 0.875, -1], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], IdentityMode: "Anonymous", CharacterReferenceId: pilot)),
                    new(Guid.NewGuid(), null, "Passer-by", [-2, 0.9, -2], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Person", [0.5, 1.8, 0.3])),
                    new(Guid.NewGuid(), null, "Poster", [0, 1.5, -3], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Card", [2, 3, 0.01], ImageAssetId: poster.Id)),
                    new(Guid.NewGuid(), null, "Crate", [2, 0.5, 0], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Box", [1, 1, 1])),
                ]))).EnsureSuccessStatusCode();
            }

            using (var reopened = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = reopened.CreateClient())
            {
                var built = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{builtId}"))!;
                var hand = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{handId}"))!;
                Assert.Equal(6, built.Instances.Length);
                foreach (var planned in built.Instances)
                {
                    var placed = Assert.Single(hand.Instances, x => x.Name == planned.Name);
                    // Byte for byte the same stand-in, cast included.
                    Assert.Equal(JsonSerializer.Serialize(placed.Placeholder, Web), JsonSerializer.Serialize(planned.Placeholder, Web));
                    Assert.Equal(planId, planned.PlanId);
                }

                // The applied plan still says whom it cast.
                var plan = (await client.GetFromJsonAsync<SceneBlockoutPlanSummary>($"/api/scenes/{builtId}/blockout", Web))!;
                Assert.Equal(pilot, plan.Items.Single(x => x.Role == "Pilot").Placeholder!.CharacterReferenceId);

                // The director context names each stand-in's cast.
                using (var context = await client.GetFromJsonAsync<JsonDocument>($"/api/webmcp/director/scene-context?sceneId={builtId}&directorMode=true&time=0")
                    ?? throw new InvalidOperationException())
                {
                    var objects = context.RootElement.GetProperty("data").GetProperty("objects").EnumerateArray()
                        .ToDictionary(x => x.GetProperty("name").GetString()!, x => x.GetProperty("cast"));
                    var pilotCast = objects["Pilot"];
                    Assert.Equal(("Exact character", pilot, "Pilot", jacket, "Flight jacket"),
                        (pilotCast.GetProperty("identityMode").GetString(), pilotCast.GetProperty("characterReferenceId").GetString(),
                         pilotCast.GetProperty("characterName").GetString(), pilotCast.GetProperty("wardrobeReferenceId").GetString(),
                         pilotCast.GetProperty("wardrobeName").GetString()));
                    Assert.Equal("Anonymous", objects["Stranger"].GetProperty("identityMode").GetString());
                    Assert.Equal(JsonValueKind.Null, objects["Stranger"].GetProperty("characterName").ValueKind);
                    Assert.Equal("Flight jacket", objects["Stranger"].GetProperty("wardrobeName").GetString());
                    Assert.Equal("Unique person", objects["Passer-by"].GetProperty("identityMode").GetString());
                    Assert.Equal(JsonValueKind.Null, objects["Passer-by"].GetProperty("wardrobeReferenceId").ValueKind);
                    Assert.Equal("Plate", objects["Poster"].GetProperty("cardRole").GetString());
                    Assert.Equal(JsonValueKind.Null, objects["Crate"].ValueKind);
                    // And it offers the project's characters and appearances to cast from, and nothing else.
                    var offered = context.RootElement.GetProperty("data").GetProperty("castAuthorities").EnumerateArray()
                        .Select(x => (x.GetProperty("id").GetString(), x.GetProperty("name").GetString(), x.GetProperty("category").GetString())).ToArray();
                    Assert.Contains((pilot, "Pilot", "Character"), offered);
                    Assert.Contains((jacket, "Flight jacket", "Wardrobe"), offered);
                    Assert.All(offered, x => Assert.Contains(x.Item3, CastCategories));

                    var selected = built.Instances.Single(x => x.Name == "Pilot").Id;
                    using var selectedContext = await client.GetFromJsonAsync<JsonDocument>(
                        $"/api/webmcp/director/scene-context?sceneId={builtId}&instanceId={selected}&directorMode=true&time=0") ?? throw new InvalidOperationException();
                    Assert.Equal("Pilot", selectedContext.RootElement.GetProperty("data").GetProperty("selectedObject").GetProperty("cast").GetProperty("characterName").GetString());
                }

                // A working package carries the plan's cast and the built cast,
                // with the authorities they name.
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                var content = new MultipartFormDataContent();
                var file = new ByteArrayContent(package);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                content.Add(file, "file", "hangar.zip");
                var imported = await client.PostAsync("/api/projects/import", content);
                Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
                var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
                (await client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
                var scenes = (await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!;
                var copyId = Assert.Single(scenes, x => x.Name == "Hangar from plan").Id;
                var copy = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{copyId}"))!;
                var copiedPilot = copy.Instances.Single(x => x.Name == "Pilot").Placeholder!;
                Assert.Equal(("Exact character", pilot, jacket), (copiedPilot.IdentityMode, copiedPilot.CharacterReferenceId, copiedPilot.WardrobeReferenceId));
                var copiedPlan = (await client.GetFromJsonAsync<SceneBlockoutPlanSummary>($"/api/scenes/{copyId}/blockout", Web))!;
                var copiedPlannedPilot = copiedPlan.Items.Single(x => x.Role == "Pilot").Placeholder!;
                Assert.Equal(JsonSerializer.Serialize(copiedPilot, Web), JsonSerializer.Serialize(copiedPlannedPilot, Web));
                var references = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.References;
                Assert.Contains(references, x => x.Id == pilot && x.Category == "Character");
                Assert.Contains(references, x => x.Id == jacket && x.Category == "Wardrobe");
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task APlannedCastFollowsTheScenesOwnRuleAndARefusalStagesNothing()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var pilot = await CreateAuthorityAsync(client, "Refusal pilot", "Character");
        var jacket = await CreateAuthorityAsync(client, "Refusal jacket", "Wardrobe");
        var reference = await AssetUploads.ImageAsync(client, "cast-refusals-reference.png");
        var image = await AssetUploads.ImageAsync(client, "cast-refusals-picture.png");
        var model = await AssetUploads.ModelAsync(client, ModelFixtures.AsymmetricBlock(), "cast-refusals-model.glb");

        var original = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project.Id;
        var otherProject = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest(
            "Other production", "Isolation", "OT-04", "Other sequence", 24, "2.39:1", 2304, 960));
        otherProject.EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/projects/{(await otherProject.Content.ReadFromJsonAsync<ProjectSummary>())!.Id}/activate", null)).EnsureSuccessStatusCode();
        var foreign = await CreateAuthorityAsync(client, "Foreign pilot", "Character");
        (await client.PostAsync($"/api/projects/{original}/activate", null)).EnsureSuccessStatusCode();

        // Each refusal sits behind a valid cast person, so a partial write
        // would show up as a staged plan or a staged item.
        var valid = new { role = "Lead", shape = "Person", size = (double[])[0.5, 1.75, 0.3], identityMode = "Exact character", characterReferenceId = pilot, wardrobeReferenceId = jacket };
        double[] person = [0.5, 1.75, 0.3];
        var refusals = new (string Code, object Item)[]
        {
            ("invalid_placeholder", new { role = "Faceless", shape = "Person", size = person, identityMode = "Exact character" }),
            ("invalid_placeholder", new { role = "Twin", shape = "Person", size = person, identityMode = "Twin of the lead" }),
            ("invalid_placeholder", new { role = "Long id", shape = "Person", size = person, identityMode = "Exact character", characterReferenceId = new string('x', 101) }),
            ("cast_not_found", new { role = "Invented", shape = "Person", size = person, identityMode = "Exact character", characterReferenceId = "no-such-character" }),
            ("cast_not_found", new { role = "Borrowed", shape = "Person", size = person, identityMode = "Exact character", characterReferenceId = foreign }),
            ("cast_not_found", new { role = "Costumed", shape = "Person", size = person, wardrobeReferenceId = "no-such-costume" }),
            ("invalid_placeholder", new { role = "Cast box", shape = "Box", size = (double[])[1d, 1d, 1d], identityMode = "Exact character", characterReferenceId = pilot }),
            ("invalid_placeholder", new { role = "Dressed card", shape = "Card", size = (double[])[2d, 3d, 0.01], imageAssetId = image.Id, wardrobeReferenceId = jacket }),
            ("invalid_placeholder", new { role = "Cast model", matchAssetId = model.Id, identityMode = "Exact character", characterReferenceId = pilot }),
            ("invalid_placeholder", new { role = "Shapeless cast", identityMode = "Anonymous" }),
        };
        foreach (var (code, item) in refusals)
            Assert.Equal(code, await RefusedAsync(client, Plan(reference, $"refused-{Guid.NewGuid():N}", valid, item)));

        Assert.Empty((await client.GetFromJsonAsync<SceneBlockoutPlanSummary[]>("/api/scene-blockouts", Web))!);
        using var probe = factory.Services.CreateScope();
        var db = probe.ServiceProvider.GetRequiredService<StudioDbContext>();
        Assert.Equal(0, await db.SceneBlockoutItems.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.SceneBlockoutPlans.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task APlanWhoseCastHasLeftTheProjectBuildsNothing()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var pilot = await CreateAuthorityAsync(client, "Vanishing pilot", "Character");
        var reference = await AssetUploads.ImageAsync(client, "vanish-cast-reference.png");
        var staged = await ProposeAsync(client, Plan(reference, "vanishing-cast",
            new { role = "Pilot", shape = "Person", size = (double[])[0.5, 1.75, 0.3], identityMode = "Exact character", characterReferenceId = pilot },
            new { role = "Crate", shape = "Box", size = (double[])[1d, 1d, 1d] }));

        // Nothing here deletes an authority, so the row is taken away underneath
        // the plan, as a damaged or hand-edited database would.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            Assert.Equal(1, await db.References.IgnoreQueryFilters().Where(x => x.Id == pilot).ExecuteDeleteAsync());
        }

        var refused = await client.PostAsJsonAsync($"/api/scene-blockouts/{staged.Id}/apply", new { sceneName = "Never built" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!);
        var plan = (await client.GetFromJsonAsync<SceneBlockoutPlanSummary>($"/api/scene-blockouts/{staged.Id}", Web))!;
        Assert.Equal("Pending", plan.State);
        Assert.All(plan.Items, item => Assert.Null(item.InstanceId));
        // The plan still says whom it wanted.
        Assert.Equal(pilot, plan.Items.Single(x => x.Role == "Pilot").Placeholder!.CharacterReferenceId);
    }

    private static object Plan(AssetSummary reference, string key, params object[] items) => new
    {
        referenceAssetId = reference.Id, observedReferenceHash = reference.ContentHash,
        title = "Hangar blockout", summary = "The crew read off the hangar reference.",
        items, idempotencyKey = key,
    };

    private static async Task<string> CreateAuthorityAsync(HttpClient client, string name, string category)
    {
        var response = await client.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
            name, category, $"{name}, as approved.", "Keep it consistent.", "#8ea6cc"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
    }

    private static async Task<SceneBlockoutPlanSummary> ProposeAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/webmcp/scene-blockouts", body);
        response.EnsureSuccessStatusCode();
        using var envelope = (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
        Assert.True(envelope.RootElement.GetProperty("ok").GetBoolean(), envelope.RootElement.GetProperty("message").GetString());
        return envelope.RootElement.GetProperty("data").Deserialize<SceneBlockoutPlanSummary>(Web)!;
    }

    private static async Task<string?> RefusedAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/webmcp/scene-blockouts", body);
        response.EnsureSuccessStatusCode();
        using var envelope = (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
        Assert.False(envelope.RootElement.GetProperty("ok").GetBoolean());
        return envelope.RootElement.GetProperty("code").GetString();
    }
}
