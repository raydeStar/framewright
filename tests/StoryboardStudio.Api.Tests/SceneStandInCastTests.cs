using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// A person stand-in can be cast the way a Sketch blocker is: an exact
/// character, an anonymous figure, or a unique person, with an optional
/// appearance or role authority. A card is either a background plate the
/// finished frame keeps or a stand-in it replaces. The cast survives restarts
/// and working packages, names only this project's authorities, and an uncast
/// person or default card stores and describes exactly as before casting.
/// </summary>
public sealed class SceneStandInCastTests
{
    private static readonly SceneCameraSummary Camera = new(0.9, 0.42, 6, [0, 0.5, 0], 38);
    private static readonly SceneEnvironmentSummary Lighting = new(2.2, 0.8, 0.9, 1.4);
    private static readonly double[] PersonSize = [0.5, 1.75, 0.3];

    // The exact JSON keys each stand-in describes itself with. An uncast person,
    // a default card, and a box keep the keys they had before casting existed.
    private static readonly string[] UncastPersonKeys = ["shape", "size", "pose"];
    private static readonly string[] BoxKeys = ["shape", "size"];
    private static readonly string[] PlateCardKeys = ["shape", "size", "imageAssetId", "imageUrl", "imageContentHash"];
    private static readonly string[] AnonymousPersonKeys = ["shape", "size", "pose", "identityMode", "wardrobeReferenceId"];

    [Fact]
    public async Task ACastPersonAndAReplacedCardSurviveARestartAndAWorkingPackage()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-stand-in-cast", Guid.NewGuid().ToString("N"));
        Guid sceneId;
        string characterId, wardrobeId;
        var hero = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var extra = Guid.NewGuid();
        var replacedCard = Guid.NewGuid();
        var plateCard = Guid.NewGuid();
        var crate = Guid.NewGuid();
        try
        {
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                characterId = await CreateAuthorityAsync(client, "Harbour pilot", "Character");
                wardrobeId = await CreateAuthorityAsync(client, "Flight jacket", "Wardrobe");
                var picture = await AssetUploads.ImageAsync(client, "cutout-of-a-guard.png");
                sceneId = await CreateSceneAsync(client, "Cast");
                var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Cast", Camera, Lighting,
                [
                    Person(hero, "Hero", new ScenePlaceholderSummary("Person", PersonSize, "Pointing",
                        IdentityMode: "Exact character", CharacterReferenceId: characterId, WardrobeReferenceId: wardrobeId)),
                    // A character id on a figure that is not an exact character is
                    // a face it no longer carries, so it is not stored.
                    Person(stranger, "Stranger", new ScenePlaceholderSummary("Person", PersonSize, "Neutral",
                        IdentityMode: "Anonymous", CharacterReferenceId: characterId, WardrobeReferenceId: wardrobeId)),
                    Person(extra, "Extra", new ScenePlaceholderSummary("Person", PersonSize, "Walking")),
                    Card(replacedCard, "Guard cutout", new ScenePlaceholderSummary("Card", [1, 2, 0.01], ImageAssetId: picture.Id, CardRole: "Replace")),
                    // "Plate" is the default, stored as nothing.
                    Card(plateCard, "Backdrop", new ScenePlaceholderSummary("Card", [4, 2, 0.01], ImageAssetId: picture.Id, CardRole: "Plate")),
                    new SaveSceneInstanceRequest(crate, null, "Crate", [2, 0.5, 0], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Box", [1, 1, 1])),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            }

            using (var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = restarted.CreateClient())
            {
                var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                AssertCast(scene, characterId, wardrobeId);

                // An uncast person, a default card, and every other stand-in
                // describe exactly as they did before casting existed.
                using var raw = JsonDocument.Parse(await client.GetStringAsync($"/api/scenes/{sceneId}"));
                foreach (var instance in raw.RootElement.GetProperty("instances").EnumerateArray())
                {
                    var name = instance.GetProperty("name").GetString();
                    var placeholder = instance.GetProperty("placeholder");
                    var keys = placeholder.EnumerateObject().Select(x => x.Name).ToArray();
                    switch (name)
                    {
                        case "Extra": Assert.Equal(UncastPersonKeys, keys); break;
                        case "Crate": Assert.Equal(BoxKeys, keys); break;
                        case "Backdrop": Assert.Equal(PlateCardKeys, keys); break;
                        case "Stranger": Assert.Equal(AnonymousPersonKeys, keys); break;
                    }
                }

                // A working package carries the cast into a new project, whose
                // authorities keep their ids.
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                var content = new MultipartFormDataContent();
                var file = new ByteArrayContent(package);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                content.Add(file, "file", "cast.zip");
                var imported = await client.PostAsync("/api/projects/import", content);
                Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
                var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
                (await client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
                var scenes = (await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!;
                var copy = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{Assert.Single(scenes, x => x.Name == "Cast").Id}"))!;
                AssertCast(copy, characterId, wardrobeId);
                var references = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.References;
                var held = string.Join(", ", references.Select(x => $"{x.Id} ({x.Category})"));
                Assert.True(references.Any(x => x.Id == characterId && x.Category == "Character"), $"The new project holds: {held}.");
                Assert.True(references.Any(x => x.Id == wardrobeId && x.Category == "Wardrobe"), $"The new project holds: {held}.");

                // The copy saves as it stands: its cast names this project's own authorities.
                var resaved = await client.PutAsJsonAsync($"/api/scenes/{copy.Id}", new SaveSceneRequest(copy.Version, copy.Name, Camera, Lighting,
                    copy.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale, x.Placeholder)).ToArray()));
                Assert.Equal(HttpStatusCode.OK, resaved.StatusCode);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }

        void AssertCast(SceneSummary scene, string character, string wardrobe)
        {
            var heroCast = Assert.Single(scene.Instances, x => x.Name == "Hero").Placeholder!;
            Assert.Equal("Pointing", heroCast.Pose);
            Assert.Equal("Exact character", heroCast.IdentityMode);
            Assert.Equal(character, heroCast.CharacterReferenceId);
            Assert.Equal(wardrobe, heroCast.WardrobeReferenceId);

            var strangerCast = Assert.Single(scene.Instances, x => x.Name == "Stranger").Placeholder!;
            Assert.Equal("Anonymous", strangerCast.IdentityMode);
            Assert.Null(strangerCast.CharacterReferenceId);
            Assert.Equal(wardrobe, strangerCast.WardrobeReferenceId);

            var extraCast = Assert.Single(scene.Instances, x => x.Name == "Extra").Placeholder!;
            Assert.Null(extraCast.IdentityMode);
            Assert.Null(extraCast.CharacterReferenceId);
            Assert.Null(extraCast.WardrobeReferenceId);

            Assert.Equal("Replace", Assert.Single(scene.Instances, x => x.Name == "Guard cutout").Placeholder!.CardRole);
            Assert.Null(Assert.Single(scene.Instances, x => x.Name == "Backdrop").Placeholder!.CardRole);
        }
    }

    [Fact]
    public async Task EveryCastRefusalLeavesTheSceneAsItWas()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var characterId = await CreateAuthorityAsync(client, "Dock warden", "Character");
        var picture = await AssetUploads.ImageAsync(client, "plate.png");
        var sceneId = await CreateSceneAsync(client, "Refusals");
        var person = Guid.NewGuid();
        var cast = new ScenePlaceholderSummary("Person", PersonSize, "Neutral", IdentityMode: "Exact character", CharacterReferenceId: characterId);
        (await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Refusals", Camera, Lighting,
            [Person(person, "Remora", cast)]))).EnsureSuccessStatusCode();

        // Another project's character is not this project's to cast.
        var original = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project.Id;
        var other = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest(
            "Other production", "Isolation", "OT-01", "Other sequence", 24, "2.39:1", 2304, 960));
        other.EnsureSuccessStatusCode();
        var otherId = (await other.Content.ReadFromJsonAsync<ProjectSummary>())!.Id;
        (await client.PostAsync($"/api/projects/{otherId}/activate", null)).EnsureSuccessStatusCode();
        var foreignCharacter = await CreateAuthorityAsync(client, "Someone else", "Character");
        (await client.PostAsync($"/api/projects/{original}/activate", null)).EnsureSuccessStatusCode();

        var refusals = new (string Why, SaveSceneInstanceRequest Instance)[]
        {
            ("exact character with no character", Person(person, "Remora", new ScenePlaceholderSummary("Person", PersonSize, "Neutral", IdentityMode: "Exact character"))),
            ("unknown identity mode", Person(person, "Remora", new ScenePlaceholderSummary("Person", PersonSize, "Neutral", IdentityMode: "Hero"))),
            ("unknown character id", Person(person, "Remora", cast with { CharacterReferenceId = "no-such-authority" })),
            ("another project's character", Person(person, "Remora", cast with { CharacterReferenceId = foreignCharacter })),
            ("unknown appearance id", Person(person, "Remora", cast with { WardrobeReferenceId = "no-such-wardrobe" })),
            ("an overlong id", Person(person, "Remora", cast with { CharacterReferenceId = new string('x', 101) })),
            ("cast on a box", Person(person, "Remora", new ScenePlaceholderSummary("Box", [1, 1, 1], IdentityMode: "Anonymous"))),
            ("appearance on a card", Card(person, "Remora", new ScenePlaceholderSummary("Card", [1, 2, 0.01], ImageAssetId: picture.Id, WardrobeReferenceId: characterId))),
            ("card role on a person", Person(person, "Remora", cast with { CardRole = "Replace" })),
            ("unknown card role", Card(person, "Remora", new ScenePlaceholderSummary("Card", [1, 2, 0.01], ImageAssetId: picture.Id, CardRole: "Hidden"))),
        };
        foreach (var (why, instance) in refusals)
        {
            var refused = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(2, "Refusals", Camera, Lighting, [instance]));
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, $"Expected {why} to be refused, got {refused.StatusCode}.");
        }

        var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
        Assert.Equal(2, scene.Version);
        var kept = Assert.Single(scene.Instances).Placeholder!;
        Assert.Equal("Exact character", kept.IdentityMode);
        Assert.Equal(characterId, kept.CharacterReferenceId);
    }

    private static SaveSceneInstanceRequest Person(Guid id, string name, ScenePlaceholderSummary placeholder) =>
        new(id, null, name, [0, 0.875, 0], [0, 0, 0], [1, 1, 1], placeholder);

    private static SaveSceneInstanceRequest Card(Guid id, string name, ScenePlaceholderSummary placeholder) =>
        new(id, null, name, [0, 1, -2], [0, 0, 0], [1, 1, 1], placeholder);

    private static async Task<string> CreateAuthorityAsync(HttpClient client, string name, string category)
    {
        var response = await client.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
            name, category, $"{name}, as approved.", "Keep it consistent.", "#8ea6cc"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
    }

    private static async Task<Guid> CreateSceneAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/scenes", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
    }
}
