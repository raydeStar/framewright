using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P01 · one character moves the same way everywhere (docs/goals/directed-performance.md,
/// section 4, "Preview", and section 7).
///
/// The fixture figure's hips rest at (0, 0.95, 0); its left hand at
/// (0.71, 1.49, 0) and left foot at (0.10, 0.07, 0.06). "Step forward" keys the
/// hips 0, 0.30 and 0.60 m along +Z at 0, 1 and 2 s and moves nothing else, so
/// every scene position below is worked out by hand from those numbers. New
/// bindings play under scene motion (version 2); a binding saved before it is
/// version 1 and keeps playing as it was drawn.
/// </summary>
public sealed class DirectedPerformanceP01PlaybackTests(ITestOutputHelper output)
{
    private const double Millimetre = 0.001;
    private static readonly double[] HipsRest = [0, 0.95, 0];
    private static readonly double[] HandRest = [0.71, 1.49, 0];
    private static readonly double[] FootRest = [0.10, 0.07, 0.06];
    private static readonly double[] DoubledScale = [2, 2, 2];

    [Fact]
    public async Task HoldAndOffsetSideBySideAgreeEverywhereAndHoldTheirEndPastIt()
    {
        using var studio = await Studio.CreateAsync();
        Guid hold = Guid.NewGuid(), offset = Guid.NewGuid();
        await studio.SaveAsync([
            Instance(hold, studio.Figure, "Hold", [-1, 0, 0], Clip(studio.Clips, "Step forward", "Hold")),
            Instance(offset, studio.Figure, "Offset", [1, 0, 0], Clip(studio.Clips, "Step forward", "Offset")),
        ]);

        foreach (var time in new[] { 0, 0.5, 1, 1.5, 2, 2.5 })
        {
            var scene = await studio.EvaluateAsync(time);
            var (held, moved) = (scene.Object("Hold"), scene.Object("Offset"));
            var travel = 0.30 * Math.Min(time, 2);
            Log(time, held, moved);

            // Hold leaves the object fixed; Offset moves it 0.30 m a second.
            Near([-1, 0, 0], held.Position, $"Hold object at {time} s");
            Near([1, 0, travel], moved.Position, $"Offset object at {time} s");
            // Both roots stay at rest relative to their own object.
            Near(HipsRest, held.Joint("Hips"), $"Hold root at {time} s");
            Near(HipsRest, moved.Joint("Hips"), $"Offset root at {time} s");
            // World foot, hand and pelvis plus the object, not one track.
            foreach (var (bone, rest) in new[] { ("Hips", HipsRest), ("LeftHand", HandRest), ("LeftFoot", FootRest) })
            {
                Near(Add([-1, 0, 0], rest), held.World(bone), $"Hold {bone} at {time} s");
                Near(Add([1, 0, travel], rest), moved.World(bone), $"Offset {bone} at {time} s");
            }

            if (time <= 2)
            {
                // The strict single-object sample says exactly the same.
                var strict = await studio.SampleAsync(offset, time);
                Near(moved.Position, strict.Position, $"strict Offset object at {time} s");
                foreach (var bone in new[] { "Hips", "LeftHand", "LeftFoot" })
                    Near(moved.World(bone), strict.World(bone), $"strict Offset {bone} at {time} s");
                Assert.Equal("Playing", moved.Phase);
            }
            else
            {
                // Past the end the scene holds the end; the raw API keeps refusing.
                Assert.Equal(("Holding", 2d), (moved.Phase, moved.ClipTime));
                using var late = await studio.Client.GetAsync(studio.SampleUrl(offset, time));
                Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
                Assert.Contains("runs for 2 seconds", await late.Content.ReadAsStringAsync());
            }
        }
    }

    [Fact]
    public async Task ATurnedAndDoubledObjectAdvancesAlongItsOwnFacingAndATrimStartsOnItsMark()
    {
        using var studio = await Studio.CreateAsync();
        Guid turned = Guid.NewGuid(), trimmed = Guid.NewGuid();
        await studio.SaveAsync([
            Instance(turned, studio.Figure, "Turned", [2, 0, 0], Clip(studio.Clips, "Step forward", "Offset"), rotation: [0, Math.PI / 2, 0], scale: [2, 2, 2]),
            Instance(trimmed, studio.Figure, "Trimmed", [-2, 0, 0], Clip(studio.Clips, "Step forward", "Offset", start: 0.5)),
        ]);

        var atOne = await studio.EvaluateAsync(1);
        var turn = atOne.Object("Turned");
        Log(1, turn, atOne.Object("Trimmed"));
        // Turned a quarter about Y, local +Z is scene +X, and every length doubles:
        // 0.30 m of travel moves the object 0.60 m along +X.
        Near([2.6, 0, 0], turn.Position, "turned object");
        Near([2.6, 1.9, 0], turn.World("Hips"), "turned pelvis");
        Near([2.6, 2.98, -1.42], turn.World("LeftHand"), "turned hand");
        Near([2.72, 0.14, -0.2], turn.World("LeftFoot"), "turned foot");
        Assert.Equal(DoubledScale, turn.Scale);

        // A trim at 0.5 s starts on the mark with no travel, and measures travel from the trim.
        var atZero = (await studio.EvaluateAsync(0)).Object("Trimmed");
        Assert.Equal(0.5, atZero.ClipTime, 6);
        Near([-2, 0, 0], atZero.Position, "trimmed object at 0 s");
        Near(Add([-2, 0, 0], HipsRest), atZero.World("Hips"), "trimmed pelvis at 0 s");
        var trimmedAtOne = atOne.Object("Trimmed");
        Assert.Equal(1.5, trimmedAtOne.ClipTime, 6);
        Near([-2, 0, 0.3], trimmedAtOne.Position, "trimmed object at 1 s");
    }

    [Fact]
    public async Task AShortenedClipInsideALongerShotHoldsItsEndThroughTheGap()
    {
        using var studio = await Studio.CreateAsync();
        Guid shortened = Guid.NewGuid();
        await studio.SaveAsync([Instance(shortened, studio.Figure, "Shortened", [0, 0, 0], Clip(studio.Clips, "Step forward", "Offset", end: 1))]);

        foreach (var time in new[] { 1d, 1.5, 3 })
        {
            var held = (await studio.EvaluateAsync(time)).Object("Shortened");
            Near([0, 0, 0.3], held.Position, $"shortened object at {time} s");
            Assert.Equal(1, held.ClipTime, 6);
            Assert.Equal(time > 1 ? "Holding" : "Playing", held.Phase);
        }
        using var refused = await studio.Client.GetAsync(studio.SampleUrl(shortened, 1.5));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await studio.Client.GetAsync(
            $"/api/scenes/{studio.SceneId}/motion-evaluation?time=-1")).StatusCode);
    }

    [Fact]
    public async Task ABlockingStillPlacesAnAdvancingCharacterWhereItsClipHasWalkedIt()
    {
        using var studio = await Studio.CreateAsync();
        Guid walker = Guid.NewGuid(), stander = Guid.NewGuid();
        // Turned a quarter, the walker's 0.60 m of travel is 0.60 m to scene +X.
        var camera = new { yaw = 0d, pitch = 0.1, distance = 7d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d };
        var scene = await studio.SaveAsync([
            Instance(walker, studio.Figure, "Walker", [-1, 0, 0], Clip(studio.Clips, "Step forward", "Offset"), rotation: [0, Math.PI / 2, 0]),
            Instance(stander, studio.Figure, "Stander", [1.5, 0, 0], Clip(studio.Clips, "Step forward", "Hold")),
        ], camera);
        var shotId = (await studio.Client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots[0].Id;

        var start = await studio.BlockingAtAsync(scene.Version, shotId, 0);
        var end = await studio.BlockingAtAsync(scene.Version, shotId, 2);
        var (from, to) = (start.Objects.Single(x => x.Name == "Walker"), end.Objects.Single(x => x.Name == "Walker"));
        output.WriteLine(JsonSerializer.Serialize(new { probe = "blocking", from.CentreAcross, toCentreAcross = to.CentreAcross, from.PlacedAt, toPlacedAt = to.PlacedAt }));
        Assert.Equal((0d, 2d), (from.PlacedAt, to.PlacedAt));
        Assert.True(to.CentreAcross > from.CentreAcross + 0.02, $"The walker should have walked right: {from.CentreAcross} to {to.CentreAcross}.");
        Assert.Contains("this is where it is at 2 s, the moment the composition shows.", end.Contract);
        // A character playing in place never leaves its mark, so it keeps its saved placement.
        Assert.Null(end.Objects.Single(x => x.Name == "Stander").PlacedAt);

        // It is exactly where the same figure stands when saved there, playing in place.
        var placedThere = await studio.SaveAsync([
            Instance(walker, studio.Figure, "Walker", [-0.4, 0, 0], Clip(studio.Clips, "Step forward", "Hold"), rotation: [0, Math.PI / 2, 0]),
            Instance(stander, studio.Figure, "Stander", [1.5, 0, 0], Clip(studio.Clips, "Step forward", "Hold")),
        ], camera);
        var there = (await studio.BlockingAtAsync(placedThere.Version, shotId, 0)).Objects.Single(x => x.Name == "Walker");
        Assert.Equal((there.CentreAcross, there.CentreDown, there.Width, there.Height), (to.CentreAcross, to.CentreDown, to.Width, to.Height));
    }

    [Fact]
    public async Task ASceneSavedBeforeSceneMotionReopensAfterTheUpgradeAndPlaysAsItWasDrawn()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p01-legacy", Guid.NewGuid().ToString("N"));
        Guid hold = Guid.NewGuid(), offset = Guid.NewGuid(), loop = Guid.NewGuid(), trimmed = Guid.NewGuid();
        try
        {
            Guid sceneId;
            using (var studio = await Studio.CreateAsync(dataRoot))
            {
                await studio.SaveAsync([
                    Instance(hold, studio.Figure, "Hold", [-1, 0, 0], Clip(studio.Clips, "Step forward", "Hold")),
                    Instance(offset, studio.Figure, "Offset", [1, 0, 0], Clip(studio.Clips, "Step forward", "Offset")),
                    Instance(loop, studio.Figure, "Loop", [3, 0, 0], Clip(studio.Clips, "Step forward", "Offset", loop: true)),
                    Instance(trimmed, studio.Figure, "Trimmed", [5, 0, 0], Clip(studio.Clips, "Step forward", "Hold", start: 0.5)),
                ]);
                sceneId = studio.SceneId;
            }

            // The database as it was before scene motion: no version column, and
            // the migration that adds it not yet run.
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-scene-motion-version-v31';
                    ALTER TABLE "SceneInstances" DROP COLUMN "ClipMotionVersion";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var studio = await Studio.OpenAsync(dataRoot, sceneId))
            {
                var reopened = await studio.SceneAsync();
                Assert.All(reopened.Instances, instance => Assert.Equal(1, instance.Clip!.MotionVersion));

                // The upgrade kept a copy of the database exactly as it was before it.
                var safetyCopies = Directory.GetFiles(
                    Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-scene-motion-version-v31-*.db");
                Assert.Single(safetyCopies);
                Assert.True(File.Exists(safetyCopies[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={safetyCopies[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var columns = copy.CreateCommand();
                    columns.CommandText = """SELECT COUNT(*) FROM pragma_table_info('SceneInstances') WHERE name = 'ClipMotionVersion'""";
                    Assert.Equal(0L, (long)(await columns.ExecuteScalarAsync() ?? -1L));
                    await using var rows = copy.CreateCommand();
                    rows.CommandText = """SELECT COUNT(*) FROM "SceneInstances" WHERE "ClipName" = 'Step forward'""";
                    Assert.Equal(4L, (long)(await rows.ExecuteScalarAsync() ?? 0L));
                }

                // As it was drawn: the root's travel stays inside the pose and every
                // object stays where it was saved, Hold and Offset alike.
                var atOne = await studio.EvaluateAsync(1);
                Log(1, atOne.Object("Hold"), atOne.Object("Offset"));
                foreach (var (name, at) in new[] { ("Hold", -1d), ("Offset", 1d) })
                {
                    var drawn = atOne.Object(name);
                    Assert.Equal(1, drawn.MotionVersion);
                    Near([at, 0, 0], drawn.Position, $"legacy {name} object");
                    Near([0, 0.95, 0.3], drawn.Joint("Hips"), $"legacy {name} root inside the pose");
                    Near([at, 0.95, 0.3], drawn.World("Hips"), $"legacy {name} pelvis");
                    Near([at + 0.71, 1.49, 0.3], drawn.World("LeftHand"), $"legacy {name} hand");
                }
                // Its loop wraps to the clip's start, root and all; its trim keeps the clip's own root position.
                var seam = (await studio.EvaluateAsync(2)).Object("Loop");
                Assert.Equal((0d, 1L), (seam.ClipTime, seam.Cycle));
                Near([3, 0.95, 0], seam.World("Hips"), "legacy loop pelvis on the seam");
                Near([0, 0.95, 0.15], (await studio.EvaluateAsync(0)).Object("Trimmed").Joint("Hips"), "legacy trimmed root");

                // Saving it again, even with a changed trim, never re-reads it.
                var round = reopened.Instances.Select(instance => instance.Name == "Hold"
                    ? Request(instance) with { Clip = instance.Clip! with { End = 1.5 } }
                    : Request(instance)).ToArray();
                var resaved = await studio.SaveAsync(round);
                Assert.All(resaved.Instances, instance => Assert.Equal(1, instance.Clip!.MotionVersion));

                // Moving one over is the artist's explicit choice.
                var moved = await studio.SaveAsync([.. resaved.Instances.Select(instance => instance.Name == "Offset"
                    ? Request(instance) with { Clip = instance.Clip! with { MotionVersion = 2 } }
                    : Request(instance))]);
                Assert.Equal(2, moved.Instances.Single(x => x.Name == "Offset").Clip!.MotionVersion);
                Near([1, 0, 0.3], (await studio.EvaluateAsync(1)).Object("Offset").Position, "Offset once moved to scene motion");

                // Nothing new is ever bound under the legacy rules.
                using var refused = await studio.TrySaveAsync([
                    .. moved.Instances.Select(instance => Request(instance)),
                    new SaveSceneInstanceRequest(Guid.NewGuid(), studio.Figure, "Newcomer", [7, 0, 0], [0, 0, 0], [1, 1, 1],
                        Clip: new SceneClipBindingSummary(studio.Clips, "Step forward", null, 0, 2, 1, 0, false, "Hold", MotionVersion: 1)),
                ]);
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Contains("legacy motion rules", await refused.Content.ReadAsStringAsync());
            }

            using (var studio = await Studio.OpenAsync(dataRoot, sceneId))
            {
                var restarted = await studio.SceneAsync();
                Assert.Equal(
                    new[] { ("Hold", 1), ("Loop", 1), ("Offset", 2), ("Trimmed", 1) },
                    restarted.Instances.Select(x => (x.Name, x.Clip!.MotionVersion!.Value)).OrderBy(x => x.Name).ToArray());
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task AProjectPackageFromBeforeSceneMotionImportsWithItsBindingsStillLegacy()
    {
        using var studio = await Studio.CreateAsync();
        await studio.SaveAsync([
            Instance(Guid.NewGuid(), studio.Figure, "Offset", [1, 0, 0], Clip(studio.Clips, "Step forward", "Offset")),
        ]);
        var package = await studio.Client.GetByteArrayAsync("/api/export/working-package");

        // A package written before scene motion has no version on its scene objects.
        var stripped = 0;
        var legacyPackage = RewriteManifest(package, manifest =>
        {
            foreach (var row in manifest["sceneInstances"]!.AsArray().Select(node => node!.AsObject()))
                if (row.Remove("clipMotionVersion")) stripped++;
        });
        Assert.Equal(1, stripped);

        foreach (var (bytes, expected) in new[] { (legacyPackage, 1), (package, 2) })
        {
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            content.Add(file, "file", $"motion-v{expected}.zip");
            using var imported = await studio.Client.PostAsync("/api/projects/import", content);
            Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
            var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
            (await studio.Client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
            var listed = (await studio.Client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!;
            var scene = (await studio.Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{listed.Single(x => x.Name == "P01 playback").Id}"))!;
            var offset = scene.Instances.Single(x => x.Name == "Offset");
            Assert.Equal(expected, offset.Clip!.MotionVersion);
            var evaluated = await studio.Client.GetFromJsonAsync<JsonDocument>($"/api/scenes/{scene.Id}/motion-evaluation?time=1");
            var position = evaluated!.RootElement.GetProperty("instances")[0].GetProperty("position").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            Near(expected == 1 ? [1, 0, 0] : [1, 0, 0.3], position, $"imported version {expected} object at 1 s");
        }
    }

    [Fact]
    public async Task ANewBindingFromAnotherModelNeedsTheClipsOwnSkeletonNotJustItsBoneNames()
    {
        using var studio = await Studio.CreateAsync();
        var otherProportions = await studio.ImportAsync(File.ReadAllBytes(ModelFixtures.Path("clip-other-proportions.glb")), "clip-other-proportions.glb");
        Guid actor = Guid.NewGuid();

        // Same seventeen bone names, a longer left upper arm: refused, and nothing is written.
        using var refused = await studio.TrySaveAsync([
            Request(Instance(actor, studio.Figure, "Actor", [0, 0, 0], Clip(otherProportions, "Arm raise", "Hold")))]);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("made for a different skeleton", await refused.Content.ReadAsStringAsync());
        Assert.Empty((await studio.SceneAsync()).Instances);

        // The clip made for this skeleton binds.
        var bound = await studio.SaveAsync([Instance(actor, studio.Figure, "Actor", [0, 0, 0], Clip(studio.Clips, "Arm raise", "Hold"))]);
        Assert.Single(bound.Instances);

        // A binding the scene already holds keeps its verdict, as readiness does:
        // an older scene is never stranded by a check it predates.
        using (var scope = studio.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var row = await db.SceneInstances.SingleAsync(x => x.Id == actor);
            row.ClipAssetId = otherProportions;
            await db.SaveChangesAsync();
        }
        var held = await studio.SceneAsync();
        var kept = await studio.SaveAsync([.. held.Instances.Select(instance => Request(instance))]);
        Assert.Equal(otherProportions, kept.Instances.Single().Clip!.ClipAssetId);
    }

    // ---------------------------------------------------------------------

    private void Log(double time, params Evaluated[] objects) =>
        output.WriteLine(JsonSerializer.Serialize(objects.Select(item => new
        {
            time, item.Name, item.Position, item.ClipTime, item.Cycle, item.Phase,
            hips = item.World("Hips"), hand = item.World("LeftHand"), foot = item.World("LeftFoot"),
        })));

    private static void Near(double[] expected, double[] actual, string what)
    {
        for (var axis = 0; axis < 3; axis++)
            Assert.True(Math.Abs(expected[axis] - actual[axis]) <= Millimetre,
                $"{what}: axis {"XYZ"[axis]} expected {expected[axis]:0.####} m, observed {actual[axis]:0.####} m, delta {(actual[axis] - expected[axis]) * 1000:0.#} mm.");
    }

    private static double[] Add(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];

    private static SceneClipBindingSummary Clip(Guid clipAssetId, string clipName, string rootMotion,
        double start = 0, double end = 2, bool loop = false) =>
        new(clipAssetId, clipName, null, start, end, 1, start, loop, rootMotion);

    private static SaveSceneInstanceRequest Instance(Guid id, Guid assetId, string name, double[] position, SceneClipBindingSummary clip,
        double[]? rotation = null, double[]? scale = null) =>
        new(id, assetId, name, position, rotation ?? [0, 0, 0], scale ?? [1, 1, 1], Clip: clip);

    private static SaveSceneInstanceRequest Request(SaveSceneInstanceRequest instance) => instance;

    private static SaveSceneInstanceRequest Request(SceneInstanceSummary instance) =>
        new(instance.Id, instance.AssetId, instance.Name, instance.Position, instance.Rotation, instance.Scale,
            instance.Placeholder, instance.Clip, instance.Motion);

    internal static byte[] RewriteManifest(byte[] package, Action<JsonObject> change)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var source = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            foreach (var entry in source.Entries)
            {
                using var input = entry.Open();
                using var buffer = new MemoryStream();
                input.CopyTo(buffer);
                files.Add(entry.FullName, buffer.ToArray());
            }
        }
        var manifest = JsonNode.Parse(files["production-manifest.json"])!.AsObject();
        change(manifest);
        files["production-manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest);
        files.Remove("package-inventory.json");
        files["package-inventory.json"] = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            generatedAt = DateTimeOffset.UtcNow,
            entries = files.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new
            {
                path = pair.Key,
                bytes = pair.Value.LongLength,
                sha256 = Convert.ToHexString(SHA256.HashData(pair.Value)).ToLowerInvariant(),
            }).ToArray(),
        });
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        }
        return output.ToArray();
    }

    private sealed record Evaluated(
        string Name, double[] Position, double[] Scale, double ClipTime, long Cycle, string Phase, int MotionVersion,
        Dictionary<string, (double[] Local, double[] World)> Joints)
    {
        public double[] Joint(string bone) => Joints[bone].Local;
        public double[] World(string bone) => Joints[bone].World;

        public static Evaluated From(JsonElement sample)
        {
            static double[] Numbers(JsonElement element) => [.. element.EnumerateArray().Select(value => value.GetDouble())];
            return new Evaluated(
                sample.GetProperty("instanceName").GetString()!,
                Numbers(sample.GetProperty("position")), Numbers(sample.GetProperty("scale")),
                sample.GetProperty("clipTime").GetDouble(), sample.GetProperty("cycle").GetInt64(),
                sample.GetProperty("phase").GetString()!, sample.GetProperty("motionVersion").GetInt32(),
                sample.GetProperty("joints").EnumerateArray().ToDictionary(
                    joint => joint.GetProperty("bone").GetString()!,
                    joint => (Numbers(joint.GetProperty("position")), Numbers(joint.GetProperty("worldPosition")))));
        }
    }

    private sealed record SceneAtTime(Evaluated[] Objects)
    {
        public Evaluated Object(string name) => Objects.Single(item => item.Name == name);
    }

    private sealed class Studio : IDisposable
    {
        private readonly StudioApiFactory factory;
        private int version = 1;
        private object camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d };
        public HttpClient Client { get; }
        public IServiceProvider Services => factory.Services;
        public Guid SceneId { get; private set; }
        public Guid Figure { get; private set; }
        public Guid Clips { get; private set; }

        private Studio(string? dataRoot)
        {
            factory = dataRoot is null ? new StudioApiFactory() : new StudioApiFactory(dataRoot, deleteDataRoot: false);
            Client = factory.CreateClient();
        }

        public static async Task<Studio> CreateAsync(string? dataRoot = null)
        {
            var studio = new Studio(dataRoot);
            studio.Figure = await studio.ImportAsync(ModelFixtures.RiggedFigure(), "rigged-figure.glb");
            studio.Clips = await studio.ImportAsync(ModelFixtures.ClipArmRaise(), "clip-arm-raise.glb");
            using var created = await studio.Client.PostAsJsonAsync("/api/scenes", new { name = "P01 playback" });
            created.EnsureSuccessStatusCode();
            studio.SceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
            return studio;
        }

        public static async Task<Studio> OpenAsync(string dataRoot, Guid sceneId)
        {
            var studio = new Studio(dataRoot) { SceneId = sceneId };
            var scene = await studio.SceneAsync();
            studio.version = scene.Version;
            studio.Figure = scene.Instances[0].AssetId!.Value;
            studio.Clips = scene.Instances[0].Clip!.ClipAssetId;
            return studio;
        }

        public async Task<SceneSummary> SceneAsync() => (await Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{SceneId}"))!;

        public async Task<HttpResponseMessage> TrySaveAsync(SaveSceneInstanceRequest[] instances, object? withCamera = null) =>
            await Client.PutAsJsonAsync($"/api/scenes/{SceneId}", new
            {
                expectedVersion = version, name = "P01 playback",
                camera = withCamera ?? camera,
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances,
            });

        public async Task<SceneSummary> SaveAsync(SaveSceneInstanceRequest[] instances, object? withCamera = null)
        {
            if (withCamera is not null) camera = withCamera;
            using var saved = await TrySaveAsync(instances, withCamera);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
            version = scene.Version;
            return scene;
        }

        public string SampleUrl(Guid instanceId, double time) =>
            $"/api/scenes/{SceneId}/instances/{instanceId}/motion-sample?time={time.ToString("R", CultureInfo.InvariantCulture)}";

        public async Task<Evaluated> SampleAsync(Guid instanceId, double time)
        {
            using var response = await Client.GetAsync(SampleUrl(instanceId, time));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var document = (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
            return Evaluated.From(document.RootElement);
        }

        public async Task<SceneAtTime> EvaluateAsync(double time)
        {
            using var response = await Client.GetAsync($"/api/scenes/{SceneId}/motion-evaluation?time={time.ToString("R", CultureInfo.InvariantCulture)}");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var document = (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
            return new SceneAtTime([.. document.RootElement.GetProperty("instances").EnumerateArray().Select(Evaluated.From)]);
        }

        public async Task<SceneBlockingContractSummary> BlockingAtAsync(int sceneVersion, Guid shotId, double time)
        {
            var studio = (await Client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
            var shot = studio.Shots.Single(x => x.Id == shotId);
            var shotCamera = new SceneCameraSummary(0, 0.1, 7, [0, 1, 0], 38);
            using var still = await SceneBlockingTests.RenderStillAsync(Client, SceneId, shotId, sceneVersion, shot.Version, shotCamera, 4,
                SceneBlockingTests.PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight), time);
            Assert.True(still.IsSuccessStatusCode, await still.Content.ReadAsStringAsync());
            var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
            return (await Client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{binding.Id}/blocking"))!;
        }

        public async Task<Guid> ImportAsync(byte[] bytes, string fileName)
        {
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
            content.Add(file, "file", fileName);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = content };
            request.Headers.Add("X-Storyboard-Studio", "1");
            using var response = await Client.SendAsync(request);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var asset = (await response.Content.ReadFromJsonAsync<JsonDocument>())!;
            return asset.RootElement.GetProperty("id").GetGuid();
        }

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
        }
    }
}
