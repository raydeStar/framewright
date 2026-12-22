using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// Scenes, stills and project packages made before a rigid part's hinge was its
/// own play exactly as they did. Every number and word here marked as recorded
/// was written down from the build before the change, running this same scene.
/// </summary>
public sealed class RigidHingeUpgradeTests
{
    private const string Migration = "20261222-rigid-part-own-hinge-v39";
    private static readonly SceneCameraSummary Camera = new(0.2, 0.15, 9, [0, 1, 0], 45);
    private static readonly SceneEnvironmentSummary Lighting = new(2.2, 0.8, 0.9, 1.4);

    /// <summary>Recorded: where each object was, and how it was turned, at each scene time.</summary>
    private static readonly (double Time, string Name, double[] Position, double[] Rotation)[] Recorded =
    [
        (0, "Guard", [1.6, 0.875, -0.4], [0, -1.2, 0]), (0, "Gate", [-2, 1, -1], [0, 0, 0]), (0, "Hatch", [0.5, 0.4, 1], [0.5, 0.3, 0.2]),
        (0.5, "Guard", [1.1573, 0.875, -0.2916], [0, -1.05, 0]), (0.5, "Gate", [-2.0447, 1, -1.2955], [0, 0.3, 0]), (0.5, "Hatch", [0.5498, 0.1825, 1], [0.5, 0.3, 0.65]),
        (1, "Guard", [0.7358, 0.875, -0.1182], [0, -0.9, 0]), (1, "Gate", [-2.1747, 1, -1.5646], [0, 0.6, 0]), (1, "Hatch", [0.6892, 0.0083, 1], [0.5, 0.3, 1.1]),
        (1.3, "Guard", [0.497, 0.875, 0.0154], [0, -0.81, 0]), (1.3, "Gate", [-2.2891, 1, -1.7033], [0, 0.78, 0]), (1.3, "Hatch", [0.596, 0.1054, 1], [0.5, 0.3, 0.83]),
        (2, "Guard", [-0.0066, 0.875, 0.4063], [0, -0.6, 0]), (2, "Gate", [-2.6376, 1, -1.932], [0, 1.2, 0]), (2, "Hatch", [0.5, 0.4, 1], [0.5, 0.3, 0.2]),
        (5, "Guard", [-0.0066, 0.875, 0.4063], [0, -0.6, 0]), (5, "Gate", [-2.6376, 1, -1.932], [0, 1.2, 0]), (5, "Hatch", [0.5, 0.4, 1], [0.5, 0.3, 0.2]),
    ];

    /// <summary>Recorded: what a render from the still at 1.3 s was told about each object.</summary>
    private const string RecordedWords =
        "- Human 1 'Guard': centered at 53% across and 53% down; occupies about 7% of frame width by 26% of frame height; walking pose; facing three-quarter left (turned toward frame left); create a distinct original person; do not copy a face from wardrobe, role, pose, or style references; use wardrobe described by the shot; REQUIRED: keep the entire figure visible from head to toe with no cropped limbs. Match the mannequin's silhouette and limb directions in the composition. It moves during the shot; this is where it is at 1.3 s, the moment the composition shows.\n"
        + "- Object 2, Box 'Gate': centered at 41% across and 47% down; occupies about 9% of frame width by 23% of frame height. Preserve this object's placement, scale, and orientation. It moves during the shot; this is where it is at 1.3 s, the moment the composition shows.\n"
        + "- Object 3, Box 'Hatch': centered at 53% across and 66% down; occupies about 5% of frame width by 20% of frame height. Preserve this object's placement, scale, and orientation. It moves during the shot; this is where it is at 1.3 s, the moment the composition shows.";

    // A guard turned about the upright and stretched, a gate never turned, and a
    // hatch tilted off its swing axis, whose old swing no pivot reproduces.
    private static SaveSceneInstanceRequest[] OldScene() =>
    [
        SceneBlockingTests.Instance("Guard", [1.6, 0.875, -0.4], [0, -1.2, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking"))
            with { Scale = [1.5, 1, 1], Motion = new SceneRigidMotionSummary([0.5, 0, 3], "Y", 0, 0.6, 2, false, 1) },
        SceneBlockingTests.Instance("Gate", [-2, 1, -1], [0, 0, 0], new ScenePlaceholderSummary("Box", [2, 2, 0.1]))
            with { Motion = new SceneRigidMotionSummary([-1, 0, 0], "Y", 0, 1.2, 2, false, 1) },
        SceneBlockingTests.Instance("Hatch", [0.5, 0.4, 1], [0.5, 0.3, 0.2], new ScenePlaceholderSummary("Box", [1, 0.1, 1]))
            with { Motion = new SceneRigidMotionSummary([0.5, 0, 0], "Z", 0, 0.9, 2, true, 1) },
    ];

    [Fact]
    public async Task ASceneAndStillSavedBeforeTheChangeOpenAfterTheUpgradeJustAsTheyWere()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-own-hinge", Guid.NewGuid().ToString("N"));
        var databasePath = Path.Combine(dataRoot, "test.db");
        var elsewhere = Guid.NewGuid().ToString().ToUpperInvariant();
        try
        {
            Guid sceneId, bindingId;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
                (sceneId, bindingId) = await SaveOldSceneAsync(client);

            // The workspace as the earlier build left it: a still that names no
            // motion version, no version column, and the migration not yet run.
            // A second project, not the open one, holds a copy of the guard.
            string snapshot, snapshotHash;
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                snapshot = WithoutMotionVersions(await TextAsync(legacy, """SELECT "SnapshotJson" FROM "SceneShotBindings" """));
                snapshotHash = Hash(snapshot);
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = $"""
                    UPDATE "SceneShotBindings" SET "SnapshotJson" = $snapshot, "SnapshotHash" = $hash;
                    CREATE TEMP TABLE "Copied" AS SELECT * FROM "SceneInstances" WHERE "Name" = 'Guard';
                    UPDATE "Copied" SET "Id" = $id, "ProjectId" = $id, "SceneId" = $id, "Name" = 'Elsewhere';
                    INSERT INTO "SceneInstances" SELECT * FROM "Copied";
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '{Migration}';
                    ALTER TABLE "SceneInstances" DROP COLUMN "MotionVersion";
                    """;
                downgrade.Parameters.AddWithValue("$snapshot", snapshot);
                downgrade.Parameters.AddWithValue("$hash", snapshotHash);
                downgrade.Parameters.AddWithValue("$id", elsewhere);
                await downgrade.ExecuteNonQueryAsync();
            }

            // Opened twice: the second start must not carry a hinge over again.
            for (var start = 0; start < 2; start++)
            {
                using var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false);
                using var client = factory.CreateClient();
                var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                // An approved still is tied to its scene's version, so the upgrade leaves it alone.
                Assert.Equal(2, scene.Version);
                AssertCarriedOver(scene);
                await AssertPlaysAsRecordedAsync(client, sceneId);
                await AssertSaysAsRecordedAsync(client, bindingId);
            }

            await using (var upgraded = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False"))
            {
                await upgraded.OpenAsync();
                // The still's own frozen scene was read, never rewritten.
                Assert.Equal(snapshot, await TextAsync(upgraded, """SELECT "SnapshotJson" FROM "SceneShotBindings" """));
                Assert.Equal(snapshotHash, await TextAsync(upgraded, """SELECT "SnapshotHash" FROM "SceneShotBindings" """));
                Assert.Equal("2", await TextAsync(upgraded, """SELECT "MotionVersion" FROM "SceneInstances" WHERE "Name" = 'Elsewhere' """));
                Assert.Equal("1", await TextAsync(upgraded, $"""SELECT COUNT(*) FROM "SchemaMigrations" WHERE "Id" = '{Migration}' """));
            }

            // The safety copy is the workspace from before, old pivot and all.
            var safetyCopy = Assert.Single(Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), $"framewright-before-{Migration}-*.db"));
            Assert.True(File.Exists(safetyCopy + ".sha256"));
            await using var copy = new SqliteConnection($"Data Source={safetyCopy};Mode=ReadOnly;Pooling=False");
            await copy.OpenAsync();
            Assert.Equal("0", await TextAsync(copy, """SELECT COUNT(*) FROM pragma_table_info('SceneInstances') WHERE name = 'MotionVersion' """));
            Assert.Equal("0.5 3", await TextAsync(copy, """SELECT printf('%g %g', "MotionPivotX", "MotionPivotZ") FROM "SceneInstances" WHERE "Name" = 'Guard' """));
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task AProjectPackageMadeBeforeTheChangeImportsJustAsItWas()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        await SaveOldSceneAsync(client);
        var stripped = 0;
        var package = DirectedPerformanceP01PlaybackTests.RewriteManifest(await client.GetByteArrayAsync("/api/export/working-package"), manifest =>
        {
            foreach (var row in manifest["sceneInstances"]!.AsArray().Select(node => node!.AsObject()))
                if (row.Remove("motionVersion")) stripped++;
            var binding = manifest["sceneShotBindings"]!.AsArray().Single()!.AsObject();
            var snapshot = WithoutMotionVersions(binding["snapshotJson"]!.GetValue<string>());
            (binding["snapshotJson"], binding["snapshotHash"]) = (snapshot, Hash(snapshot));
        });
        Assert.Equal(3, stripped);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(package);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        content.Add(file, "file", "before-own-hinge.zip");
        using var imported = await client.PostAsync("/api/projects/import", content);
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
        var project = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
        (await client.PostAsync($"/api/projects/{project.ProjectId}/activate", null)).EnsureSuccessStatusCode();

        var listed = (await client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!;
        var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{listed.Single(x => x.Name == "Gatehouse").Id}"))!;
        AssertCarriedOver(scene);
        await AssertPlaysAsRecordedAsync(client, scene.Id);
        var stills = (await client.GetFromJsonAsync<SceneShotBindingSummary[]>($"/api/scenes/{scene.Id}/shot-stills"))!;
        await AssertSaysAsRecordedAsync(client, Assert.Single(stills).Id);
    }

    [Fact]
    public async Task ASwingKeepsTheRulesItWasSavedUnderUntilTheArtistChangesThem()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var (sceneId, _) = await SaveOldSceneAsync(client);
        var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
        SaveSceneInstanceRequest[] Edited(string name, Func<SceneRigidMotionSummary, SceneRigidMotionSummary> change) =>
            [.. scene.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale, x.Placeholder,
                Motion: x.Name == name ? change(x.Motion!) : x.Motion))];
        async Task<HttpResponseMessage> SaveAsync(SaveSceneInstanceRequest[] instances) =>
            await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, scene.Name, Camera, Lighting, instances));
        async Task KeepAsync(SaveSceneInstanceRequest[] instances)
        {
            using var saved = await SaveAsync(instances);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
        }
        int? VersionOf(string name) => scene.Instances.Single(x => x.Name == name).Motion!.MotionVersion;

        // Editing an old swing never re-reads it.
        await KeepAsync(Edited("Hatch", motion => motion with { Pivot = [0.4, 0, 0] }));
        Assert.Equal(1, VersionOf("Hatch"));

        // A copy of an old swing plays like the one it was copied from.
        var hatch = scene.Instances.Single(x => x.Name == "Hatch");
        await KeepAsync([.. Edited("Hatch", motion => motion), new SaveSceneInstanceRequest(Guid.NewGuid(), null, "Hatch copy",
            hatch.Position, hatch.Rotation, hatch.Scale, hatch.Placeholder, Motion: hatch.Motion)]);
        Assert.Equal(1, VersionOf("Hatch copy"));

        // Moving one over is the artist's choice, and only that one moves.
        await KeepAsync([.. Edited("Hatch", motion => motion with { MotionVersion = 2 }),
            SceneBlockingTests.Instance("Lid", [0, 1, 0], [0.2, 0, 0], new ScenePlaceholderSummary("Box", [1, 0.1, 1]))
                with { Motion = new SceneRigidMotionSummary([0, 0, -0.5], "X", 0, -1, 1, false, 2) }]);
        Assert.Equal((2, 2, 1), (VersionOf("Hatch"), VersionOf("Lid"), VersionOf("Guard")));

        using var unknown = await SaveAsync(Edited("Hatch", motion => motion with { MotionVersion = 3 }));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    /// <summary>
    /// A page opened before the upgrade names no version and draws every swing by
    /// the first rules: ones the upgrade has since moved to their own hinge, ones
    /// it turns afterwards, copies, and new ones. Each is kept as that page drew it.
    /// </summary>
    [Fact]
    public async Task APageLeftOpenAcrossTheUpgradeSavesEverySwingAsItDrewIt()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Left open" });
        created.EnsureSuccessStatusCode();
        var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
        var post = new ScenePlaceholderSummary("Box", [1, 2, 0.1]);
        // As the upgrade leaves a guard turned a quarter, whose pivot was (0, 0, 4)
        // along the scene's axes, and an unturned gate.
        var guard = SceneBlockingTests.Instance("Guard", [1, 1, 0], [0, -Math.PI / 2, 0], post)
            with { Motion = new SceneRigidMotionSummary([4, 0, 0], "Y", 0, 0.5, 2, false, 2) };
        var gate = SceneBlockingTests.Instance("Gate", [-2, 1, -1], [0, 0, 0], post)
            with { Motion = new SceneRigidMotionSummary([-1, 0, 0], "Y", 0, 1.2, 2, false, 2) };
        await KeepAsync(1, guard, gate);

        // The old page still has the guard's old pivot, turns the gate, copies the
        // guard and swings a turned lid of its own.
        guard = guard with { Motion = new SceneRigidMotionSummary([0, 0, 4], "Y", 0, 0.5, 2, false) };
        gate = gate with { Rotation = [0, Math.PI / 2, 0], Motion = gate.Motion! with { MotionVersion = null } };
        var copy = guard with { Id = Guid.NewGuid(), Name = "Guard copy", Position = [2, 1, 0] };
        var lid = SceneBlockingTests.Instance("Lid", [0, 1, 3], [0, Math.PI / 2, 0], post)
            with { Motion = new SceneRigidMotionSummary([1, 0, 0], "Y", 0, Math.PI / 2, 2, false) };
        var kept = await KeepAsync(2, guard, gate, copy, lid);
        Assert.All(kept.Instances, x => Assert.Equal(1, x.Motion!.MotionVersion));

        // By the first rules an object ends at its place + pivot - the pivot swung
        // about the scene's axis, however it is turned.
        await EndsAtAsync(guard, [1 - 4 * Math.Sin(0.5), 1, 4 - 4 * Math.Cos(0.5)]);
        await EndsAtAsync(copy, [2 - 4 * Math.Sin(0.5), 1, 4 - 4 * Math.Cos(0.5)]);
        await EndsAtAsync(gate, [-3 + Math.Cos(1.2), 1, -1 - Math.Sin(1.2)]);
        await EndsAtAsync(lid, [1, 1, 4]);

        async Task<SceneSummary> KeepAsync(int version, params SaveSceneInstanceRequest[] instances)
        {
            using var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(version, "Left open", Camera, Lighting, instances));
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            return (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
        }
        async Task EndsAtAsync(SaveSceneInstanceRequest instance, double[] expected)
        {
            using var sample = JsonDocument.Parse(await client.GetStringAsync($"/api/scenes/{sceneId}/instances/{instance.Id}/motion-sample?time=2"));
            var actual = sample.RootElement.GetProperty("position").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            for (var axis = 0; axis < 3; axis++) Assert.True(Math.Abs(expected[axis] - actual[axis]) < 0.0002,
                $"{instance.Name} ends at [{string.Join(", ", actual)}], the old page drew [{string.Join(", ", expected.Select(x => Math.Round(x, 4)))}]");
        }
    }

    [Fact]
    public async Task AStillPlacesATurnedAndStretchedDoorOnItsOwnHinge()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Doorway" });
        created.EnsureSuccessStatusCode();
        var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
        // Turned a quarter and stretched to twice its width, hinged on its own left
        // edge: that edge is two metres out, at scene x 1, z 1. A quarter swing
        // later the door faces the other way, two metres to the side of it.
        var door = SceneBlockingTests.Instance("Door", [1, 1, -1], [0, Math.PI / 2, 0], new ScenePlaceholderSummary("Box", [2, 2, 0.1]))
            with { Scale = [2, 1, 1], Motion = new SceneRigidMotionSummary([-1, 0, 0], "Y", 0, Math.PI / 2, 2, false, 2) };
        var opened = door with { Position = [-1, 1, 1], Rotation = [0, Math.PI, 0], Motion = null };

        var swung = await StillOfAsync(door, 1);
        var placed = await StillOfAsync(opened, 2);
        Assert.Equal((placed.CentreAcross, placed.CentreDown, placed.Width, placed.Height), (swung.CentreAcross, swung.CentreDown, swung.Width, swung.Height));
        Assert.Equal(2, swung.PlacedAt);

        async Task<SceneBlockingObjectSummary> StillOfAsync(SaveSceneInstanceRequest instance, int version)
        {
            (await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(version, "Doorway", Camera, Lighting, [instance]))).EnsureSuccessStatusCode();
            var binding = await StillAsync(client, sceneId, version + 1, 2);
            return Assert.Single((await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{binding}/blocking"))!.Objects);
        }
    }

    private static async Task<(Guid SceneId, Guid BindingId)> SaveOldSceneAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Gatehouse" });
        created.EnsureSuccessStatusCode();
        var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
        using var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Gatehouse", Camera, Lighting, OldScene()));
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        return (sceneId, await StillAsync(client, sceneId, 2, 1.3));
    }

    private static async Task<Guid> StillAsync(HttpClient client, Guid sceneId, int sceneVersion, double time)
    {
        var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
        using var still = await SceneBlockingTests.RenderStillAsync(client, sceneId, studio.Shots[0].Id, sceneVersion, studio.Shots[0].Version, Camera, 4,
            SceneBlockingTests.PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight), time);
        Assert.True(still.IsSuccessStatusCode, await still.Content.ReadAsStringAsync());
        return (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!.Id;
    }

    /// <summary>The guard's hinge is its own now, the gate's never needed changing, and the hatch keeps the old rules.</summary>
    private static void AssertCarriedOver(SceneSummary scene)
    {
        SceneRigidMotionSummary Motion(string name) => scene.Instances.Single(x => x.Name == name).Motion!;
        // By hand: the offset (0.5, 0, 3) turned back by the guard's -1.2 about Y, then its 1.5 stretch along X undone.
        var guard = Motion("Guard");
        Assert.Equal(2, guard.MotionVersion);
        Assert.Equal((0.5 * Math.Cos(1.2) + 3 * Math.Sin(1.2)) / 1.5, guard.Pivot[0], 5);
        Assert.Equal(0, guard.Pivot[1]);
        Assert.Equal(-0.5 * Math.Sin(1.2) + 3 * Math.Cos(1.2), guard.Pivot[2], 5);
        Assert.Equal(2, Motion("Gate").MotionVersion);
        Assert.Equal([-1, 0, 0], Motion("Gate").Pivot);
        Assert.Equal(1, Motion("Hatch").MotionVersion);
        Assert.Equal([0.5, 0, 0], Motion("Hatch").Pivot);
    }

    private static async Task AssertPlaysAsRecordedAsync(HttpClient client, Guid sceneId)
    {
        foreach (var moment in Recorded.GroupBy(x => x.Time))
        {
            var evaluated = (await client.GetFromJsonAsync<SceneMotionEvaluationSummary>(
                FormattableString.Invariant($"/api/scenes/{sceneId}/motion-evaluation?time={moment.Key}")))!;
            foreach (var (time, name, position, rotation) in moment)
            {
                var now = evaluated.Instances.Single(x => x.InstanceName == name);
                for (var axis = 0; axis < 3; axis++)
                {
                    Assert.True(Math.Abs(position[axis] - now.Position[axis]) < 0.00015, $"{name} at {time} s is at [{string.Join(", ", now.Position)}], was [{string.Join(", ", position)}]");
                    Assert.True(Math.Abs(rotation[axis] - now.Rotation[axis]) < 0.00015, $"{name} at {time} s is turned [{string.Join(", ", now.Rotation)}], was [{string.Join(", ", rotation)}]");
                }
            }
        }
    }

    private static async Task AssertSaysAsRecordedAsync(HttpClient client, Guid bindingId)
    {
        var words = (await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{bindingId}/blocking"))!.Contract;
        Assert.Equal(RecordedWords, words[words.IndexOf("- Human 1", StringComparison.Ordinal)..]);
    }

    /// <summary>A frozen scene as the earlier build wrote it: the same text, with no motion version on any of its three swings.</summary>
    private static string WithoutMotionVersions(string snapshotJson)
    {
        const string field = ",\"motionVersion\":1";
        Assert.Equal(3, snapshotJson.Split(field).Length - 1);
        var stripped = snapshotJson.Replace(field, "", StringComparison.Ordinal);
        Assert.NotNull(JsonNode.Parse(stripped));
        return stripped;
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static async Task<string> TextAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture)!;
    }
}
