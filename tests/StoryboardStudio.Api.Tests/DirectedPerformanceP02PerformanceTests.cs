using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
/// P02 · a performance in the scene (docs/goals/directed-performance.md, sections 5 and 7).
///
/// HALL-010 at 24 fps over 120 frames: the right hand closes on the door
/// handle at 42, the knock lands at 48, the hand lets go at 60 and the rear
/// foot plants at 82. The actor is the rigged fixture figure playing "Step
/// forward"; the door is a stand-in box. Exit evidence: change one beat, undo,
/// refuse a stale write and restore from a working package.
/// </summary>
public sealed class DirectedPerformanceP02PerformanceTests(ITestOutputHelper output)
{
    private static readonly double[] Handle = [-0.35, 1.0, 0.03];
    private static readonly string[] HallBeats = ["Grip", "Knock", "Release", "Rear foot plant"];
    private static readonly int[] HallFrames = [42, 48, 60, 82];
    private static readonly string[] UndoneKnock = ["Undid revision 2, restoring revision 1.", "Knock: frame 50 → 48."];
    private static readonly int[] NewestFirst = [2, 1];

    [Fact]
    public async Task AnActorsClipOpensAsAReadOnlyProjectionAndAPerformanceSavesWithoutChangingHowItPlays()
    {
        using var hall = await Hall.CreateAsync();

        // Before a performance exists the clip reads as one span, and reading writes nothing.
        var projection = await hall.PerformanceAsync();
        Assert.Equal(("Clip binding", true, 0, (Guid?)null), (projection.Source, projection.ReadOnly, projection.Revision, projection.Id));
        var span = Assert.Single(projection.Payload.Spans);
        Assert.Equal((hall.Clips, "Step forward", 0d, 2d, 1d, false, "Hold", 2, 0, 48),
            (span.ClipAssetId, span.ClipName, span.SourceIn, span.SourceOut, span.Speed, span.Loop, span.RootMotion, span.MotionVersion, span.StartFrame, span.EndFrame));
        Assert.Equal((24, 48), (projection.Payload.FramesPerSecond, projection.Payload.DurationFrames));
        Assert.Empty(projection.Payload.Events);
        Assert.Equal(0, await hall.RevisionRowsAsync());
        // The door has no clip, so it is not an actor.
        var listed = await hall.Client.GetFromJsonAsync<ScenePerformanceSummary[]>($"/api/scenes/{hall.SceneId}/performances");
        Assert.Equal(hall.Actor, Assert.Single(listed!).InstanceId);
        using (var doorRead = await hall.Client.GetAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Door}/performance"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, doorRead.StatusCode);
            Assert.Contains("Bind a clip to Door", await doorRead.Content.ReadAsStringAsync());
        }

        var before = await hall.EvaluationsAsync();
        var sceneVersion = (await hall.SceneAsync()).Version;

        var saved = await hall.SaveAsync(hall.HallPayload(projection), 0);
        Assert.Equal(("Performance", false, 1), (saved.Source, saved.ReadOnly, saved.Revision));
        Assert.Equal(HallBeats, saved.Payload.Events.Select(x => x.Name));
        Assert.Equal(HallFrames, saved.Payload.Events.Select(x => x.Frame));
        var contact = Assert.Single(saved.Payload.Contacts);
        Assert.Equal(("RightHand", hall.Door, (Guid?)null, 42, 60), (contact.Effector, contact.PropInstanceId, contact.PropAssetId, contact.StartFrame, contact.EndFrame));
        Assert.Equal(Handle, contact.LocalTarget);
        Assert.Empty(saved.Findings);
        Assert.Equal("First revision, made from the clip binding.", Assert.Single(Assert.Single(saved.History).Changes));

        // The clip binding is still the one thing that moves the actor: the scene
        // plays to the byte as it did, and its version did not move.
        Assert.Equal(before, await hall.EvaluationsAsync());
        Assert.Equal(sceneVersion, (await hall.SceneAsync()).Version);
        output.WriteLine(JsonSerializer.Serialize(new { probe = "playback unchanged", saved.PayloadHash, sceneVersion }));

        // Two simultaneous saves on the same revision: one is written, the other is refused.
        var raced = await Task.WhenAll(
            hall.TrySaveAsync(saved.Payload with { Rationale = "First take of the knock." }, 1),
            hall.TrySaveAsync(saved.Payload with { Rationale = "Second take of the knock." }, 1));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, raced.Select(x => x.StatusCode).OrderBy(x => x));
        foreach (var response in raced) response.Dispose();
        Assert.Equal(2, await hall.RevisionRowsAsync());
    }

    [Fact]
    public async Task ChangingOneBeatAndUndoingItAreNewRevisionsAndAStaleWriteIsRefused()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);

        // Change one beat: the knock lands two frames later.
        var later = await hall.SaveAsync(Move(first.Payload, "Knock", 50), 1);
        Assert.Equal(2, later.Revision);
        Assert.Equal(50, later.Payload.Events.Single(x => x.Name == "Knock").Frame);
        Assert.Equal("Knock: frame 48 → 50.", Assert.Single(later.History[0].Changes));

        // A save built on revision 1 is refused and writes nothing.
        using (var stale = await hall.TrySaveAsync(Move(first.Payload, "Release", 62), 1))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Contains("now revision 2", await stale.Content.ReadAsStringAsync());
        }
        // So is one built on an older scene.
        using (var staleScene = await hall.TrySaveAsync(Move(later.Payload, "Release", 62), 2, expectedSceneVersion: later.SceneVersion - 1))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleScene.StatusCode);
            Assert.Contains($"now version {later.SceneVersion}", await staleScene.Content.ReadAsStringAsync());
        }
        // A save that changes nothing writes nothing.
        using (var unchanged = await hall.TrySaveAsync(later.Payload, 2))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unchanged.StatusCode);
            Assert.Contains("Nothing has changed since revision 2", await unchanged.Content.ReadAsStringAsync());
        }
        // An undo built on revision 1, or on an older scene, is refused the same way.
        using (var staleUndo = await hall.TryUndoAsync(1))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleUndo.StatusCode);
            Assert.Contains("now revision 2", await staleUndo.Content.ReadAsStringAsync());
        }
        using (var staleSceneUndo = await hall.TryUndoAsync(2, expectedSceneVersion: later.SceneVersion - 1))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleSceneUndo.StatusCode);
            Assert.Contains($"now version {later.SceneVersion}", await staleSceneUndo.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, await hall.RevisionRowsAsync());
        var written = await hall.StoredRevisionsAsync();

        // Undo restores revision 1's content as revision 3. History is not rewritten.
        using (var undone = await hall.TryUndoAsync(2, "undo-knock"))
        {
            Assert.True(undone.IsSuccessStatusCode, await undone.Content.ReadAsStringAsync());
            var restored = (await undone.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
            Assert.Equal(3, restored.Revision);
            Assert.Equal(48, restored.Payload.Events.Single(x => x.Name == "Knock").Frame);
            Assert.Equal(first.PayloadHash, restored.PayloadHash);
            var record = restored.History[0];
            Assert.Equal(("Undo", "Manual", (int?)1), (record.Kind, record.Origin, record.RestoresRevision));
            Assert.Equal(UndoneKnock, record.Changes);
        }
        Assert.Equal(written, (await hall.StoredRevisionsAsync()).Take(2));

        // The same undo sent again is the same undo, not a second one.
        using (var replayed = await hall.TryUndoAsync(3, "undo-knock"))
        {
            Assert.True(replayed.IsSuccessStatusCode, await replayed.Content.ReadAsStringAsync());
            Assert.Equal(3, (await replayed.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!.Revision);
        }
        // Revision 1 is where it starts, so there is nothing further back.
        using (var further = await hall.TryUndoAsync(3))
        {
            Assert.Equal(HttpStatusCode.BadRequest, further.StatusCode);
            Assert.Contains("nothing to undo", await further.Content.ReadAsStringAsync());
        }
        // A key already used for another change is refused.
        using (var reused = await hall.TrySaveAsync(Move(first.Payload, "Grip", 40), 3, key: "undo-knock"))
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
        Assert.Equal(3, await hall.RevisionRowsAsync());

        // A retried save returns what the first one wrote.
        var retryKey = Guid.NewGuid().ToString("N");
        var once = await hall.SaveAsync(Move(first.Payload, "Grip", 40), 3, retryKey);
        using (var again = await hall.TrySaveAsync(Move(first.Payload, "Grip", 40), 3, key: retryKey))
        {
            Assert.True(again.IsSuccessStatusCode, await again.Content.ReadAsStringAsync());
            Assert.Equal(once.Revision, (await again.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!.Revision);
        }
        // The same key on a save with different content is not that save.
        using (var different = await hall.TrySaveAsync(Move(first.Payload, "Grip", 41), 4, key: retryKey))
        {
            Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);
            Assert.Contains("already belongs to a different performance change", await different.Content.ReadAsStringAsync());
        }
        Assert.Equal(4, await hall.RevisionRowsAsync());
    }

    [Fact]
    public async Task ALockedValueChangesOnlyAfterItIsUnlockedInARevisionOfItsOwn()
    {
        using var hall = await Hall.CreateAsync();
        var payload = hall.HallPayload(await hall.PerformanceAsync()) with { Locks = new PerformanceLocksV1(true, true, true, true, true) };
        var locked = await hall.SaveAsync(payload, 0);

        // Inside the performance.
        await hall.RefusedAsync(Move(locked.Payload, "Knock", 50), 1, "Timing is locked");
        await hall.RefusedAsync(locked.Payload with { DurationFrames = 96, Spans = [locked.Payload.Spans[0] with { EndFrame = 96 }] }, 1, "Timing is locked");
        await hall.RefusedAsync(locked.Payload with { Contacts = [locked.Payload.Contacts[0] with { EndFrame = 62 }] }, 1, "Contact windows are locked");
        await hall.RefusedAsync(locked.Payload with { Contacts = [locked.Payload.Contacts[0] with { LocalTarget = [-0.3, 1.0, 0.03] }] }, 1, "Prop anchors are locked");
        await hall.RefusedAsync(locked.Payload with { Cast = new PerformanceCastV1("Anonymous", null, null) }, 1, "Casting is locked");
        // Taking a lock off and changing its value in the same save is refused too.
        await hall.RefusedAsync(Move(locked.Payload, "Knock", 50) with { Locks = locked.Payload.Locks with { Timing = false } }, 1, "Timing is locked");

        // In the scene.
        var scene = await hall.SceneAsync();
        await hall.SceneRefusedAsync(scene, Hall.Camera(yaw: 1.2), "locks the camera");
        await hall.SceneRefusedAsync(Hall.With(scene, hall.Actor, actor => actor with { Clip = actor.Clip! with { End = 1.5 } }), null, "locks its timing");
        await hall.SceneRefusedAsync(Hall.With(scene, hall.Actor, actor => actor with { Clip = actor.Clip! with { MotionVersion = 2, Loop = true } }), null, "locks its timing");
        await hall.SceneRefusedAsync(Hall.Without(scene, hall.Actor), null, "cannot be removed");
        await hall.SceneRefusedAsync(Hall.Without(scene, hall.Door), null, "cannot be removed");
        await hall.SceneRefusedAsync(Hall.With(scene, hall.Door, door => door with { AssetId = hall.Figure, Placeholder = null }), null, "cannot be pinned to another model");
        Assert.Equal(scene.Version, (await hall.SceneAsync()).Version);
        Assert.Equal(1, await hall.RevisionRowsAsync());

        // Unlock timing on its own, then the beat can move.
        var unlocked = await hall.SaveAsync(locked.Payload with { Locks = locked.Payload.Locks with { Timing = false } }, 1);
        Assert.Equal("Unlocked timing.", Assert.Single(unlocked.History[0].Changes));
        var moved = await hall.SaveAsync(Move(unlocked.Payload, "Knock", 50), 2);
        Assert.Equal(50, moved.Payload.Events.Single(x => x.Name == "Knock").Frame);
        // Undoing the unlock restores the lock: the beat change is undone first.
        await hall.UndoAsync(3);
        var relocked = await hall.UndoAsync(4);
        Assert.True(relocked.Payload.Locks.Timing);

        // With every lock off the scene saves again, and a re-pinned prop is reported, not followed.
        var free = await hall.SaveAsync(relocked.Payload with { Locks = new PerformanceLocksV1(false, false, false, false, false) }, 5);
        var repinned = await hall.SaveSceneAsync(Hall.With(await hall.SceneAsync(), hall.Door, door => door with { AssetId = hall.Figure, Placeholder = null }), Hall.Camera(yaw: 1.2));
        var stale = await hall.PerformanceAsync();
        Assert.Equal(free.PayloadHash, stale.PayloadHash);
        Assert.Contains(stale.Findings, finding => finding.Contains("anchor was chosen on another revision of Door"));
        await hall.RefusedAsync(Move(stale.Payload, "Knock", 52), 6, "anchor was chosen on another revision of Door", repinned.Version);
        var rechosen = await hall.SaveAsync(stale.Payload with { Contacts = [stale.Payload.Contacts[0] with { PropAssetId = hall.Figure }] }, 6, expectedSceneVersion: repinned.Version);
        Assert.Empty(rechosen.Findings);
    }

    [Fact]
    public async Task APerformanceThatContradictsTheSceneOrItselfIsRefusedAndNothingIsWritten()
    {
        using var hall = await Hall.CreateAsync();
        var good = hall.HallPayload(await hall.PerformanceAsync());
        var span = good.Spans[0];
        var contact = good.Contacts[0];
        var character = await hall.ReferenceAsync("HALL lead", "Character");
        var jacket = await hall.ReferenceAsync("HALL coat", "Wardrobe");

        await hall.RefusedAsync(good with { Spans = [span with { SourceOut = 1.5 }] }, 0, "must be Hall actor's clip binding");
        await hall.RefusedAsync(good with { Spans = [span with { RootMotion = "Offset" }] }, 0, "root motion is Hold");
        await hall.RefusedAsync(good with { Spans = [span, span with { Id = "second" }] }, 0, "exactly one clip span");
        await hall.RefusedAsync(good with { Spans = [span with { EndFrame = 100 }] }, 0, "covers the whole performance");
        await hall.RefusedAsync(good with { Schema = "framewright.performance/2" }, 0, "Only a framewright.performance/1");
        await hall.RefusedAsync(good with { Events = [.. good.Events, new PerformanceEventV1("late", "Look", 121)] }, 0, "outside the performance");
        await hall.RefusedAsync(good with { Events = [.. good.Events, new PerformanceEventV1("again", "knock", 70)] }, 0, "share one name");
        await hall.RefusedAsync(good with { Contacts = [contact with { PropInstanceId = hall.Actor }] }, 0, "must hold another object");
        await hall.RefusedAsync(good with { Contacts = [contact with { PropInstanceId = Guid.NewGuid() }] }, 0, "not in this scene");
        await hall.RefusedAsync(good with { Contacts = [contact with { PropAssetId = hall.Figure }] }, 0, "another revision of Door");
        await hall.RefusedAsync(good with { Contacts = [contact, contact with { Id = "second-grip", StartFrame = 55, EndFrame = 70 }] }, 0, "two contacts at once");
        await hall.RefusedAsync(good with { Contacts = [contact with { Effector = "Tail" }] }, 0, "held by one of");
        await hall.RefusedAsync(good with { Contacts = [contact with { StartFrame = 70, EndFrame = 60 }] }, 0, "start first");
        await hall.RefusedAsync(good with { Contacts = [contact with { LocalTarget = [0, double.MaxValue, 0] }] }, 0, "three finite values");
        await hall.RefusedAsync(good with { Cast = new PerformanceCastV1("Exact character", null, null) }, 0, "requires a character authority");
        await hall.RefusedAsync(good with { Cast = new PerformanceCastV1("Exact character", "not-a-reference", null) }, 0, "does not hold: not-a-reference");
        await hall.RefusedAsync(good with { Cast = new PerformanceCastV1("Exact character", jacket, null) }, 0, "cast as a character authority");
        using (var door = await hall.Client.PutAsJsonAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Door}/performance",
            new SaveScenePerformanceRequest((await hall.SceneAsync()).Version, 0, Guid.NewGuid().ToString("N"), good)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, door.StatusCode);
            Assert.Contains("Bind a clip to Door", await door.Content.ReadAsStringAsync());
        }
        Assert.Equal(0, await hall.RevisionRowsAsync());

        // A cast the project holds saves, and the stand-in model can change under it.
        var cast = await hall.SaveAsync(good with { Cast = new PerformanceCastV1("Exact character", character, jacket) }, 0);
        Assert.Equal(new PerformanceCastV1("Exact character", character, jacket), cast.Payload.Cast);

        // Another project cannot read or write it.
        var other = await hall.Client.PostAsJsonAsync("/api/projects", new
        {
            name = "Elsewhere", production = "Test", sequenceCode = "ELS-01", sequenceName = "Elsewhere",
            framesPerSecond = 24, aspectRatio = "16:9", deliveryWidth = 1920, deliveryHeight = 1080,
        });
        other.EnsureSuccessStatusCode();
        using var otherProject = (await other.Content.ReadFromJsonAsync<JsonDocument>())!;
        (await hall.Client.PostAsync($"/api/projects/{otherProject.RootElement.GetProperty("id").GetGuid()}/activate", null)).EnsureSuccessStatusCode();
        using (var read = await hall.Client.GetAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Actor}/performance"))
            Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        using (var write = await hall.Client.PutAsJsonAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Actor}/performance",
            new SaveScenePerformanceRequest(cast.SceneVersion, 1, Guid.NewGuid().ToString("N"), Move(cast.Payload, "Knock", 50))))
            Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
        Assert.Equal(1, await hall.RevisionRowsAsync());
        // Both tables are scoped to the active project, not only reached through its scenes.
        using (var scope = hall.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            Assert.Equal((0, 0), (await db.ScenePerformances.CountAsync(), await db.ScenePerformanceRevisions.CountAsync()));
            Assert.Equal((1, 1), (await db.ScenePerformances.IgnoreQueryFilters().CountAsync(), await db.ScenePerformanceRevisions.IgnoreQueryFilters().CountAsync()));
        }
    }

    [Fact]
    public async Task ASceneFromBeforePerformancesUpgradesWithABackupAndAPerformanceSurvivesARestart()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p02-upgrade", Guid.NewGuid().ToString("N"));
        try
        {
            Guid sceneId;
            string before;
            using (var hall = await Hall.CreateAsync(dataRoot))
            {
                sceneId = hall.SceneId;
                before = await hall.EvaluationsAsync();
            }

            // The database as it was before performances: no tables, and the migration not yet run.
            // (Nor P05's proposals, which came later and depend on performances.)
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" IN ('20261217-scene-performance-v33', '20261217-performance-proposals-v37');
                    DROP TABLE "ScenePerformanceProposals";
                    DROP TABLE "ScenePerformanceRevisions";
                    DROP TABLE "ScenePerformances";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            string savedHash;
            using (var hall = await Hall.OpenAsync(dataRoot, sceneId))
            {
                var backups = Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-scene-performance-v33-*.db");
                Assert.Single(backups);
                Assert.True(File.Exists(backups[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={backups[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var tables = copy.CreateCommand();
                    tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name LIKE 'ScenePerformance%'""";
                    Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                    await using var rows = copy.CreateCommand();
                    rows.CommandText = """SELECT COUNT(*) FROM "SceneInstances" WHERE "ClipName" = 'Step forward'""";
                    Assert.Equal(1L, (long)(await rows.ExecuteScalarAsync() ?? 0L));
                }

                // The old scene opens as it was and plays as it did.
                var projection = await hall.PerformanceAsync();
                Assert.Equal(("Clip binding", 0), (projection.Source, projection.Revision));
                Assert.Equal(before, await hall.EvaluationsAsync());
                var first = await hall.SaveAsync(hall.HallPayload(projection), 0);
                savedHash = (await hall.SaveAsync(Move(first.Payload, "Knock", 50), 1)).PayloadHash!;
            }

            using (var hall = await Hall.OpenAsync(dataRoot, sceneId))
            {
                var reopened = await hall.PerformanceAsync();
                Assert.Equal((2, savedHash), (reopened.Revision, reopened.PayloadHash));
                Assert.Equal(NewestFirst, reopened.History.Select(x => x.Revision));
                Assert.Equal(before, await hall.EvaluationsAsync());
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task AWorkingPackageRestoresThePerformanceWithItsHistoryOnTheImportedActorAndProp()
    {
        using var hall = await Hall.CreateAsync();
        using var projects = (await hall.Client.GetFromJsonAsync<JsonDocument>("/api/projects"))!;
        var home = projects.RootElement.EnumerateArray().Single(x => x.GetProperty("isActive").GetBoolean()).GetProperty("id").GetGuid();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var moved = await hall.SaveAsync(Move(first.Payload, "Knock", 50), 1);
        var undone = await hall.UndoAsync(2);

        // Every asset any revision was made against counts as used.
        var usage = (await hall.Client.GetFromJsonAsync<AssetUsageSummary[]>("/api/assets/usage"))!;
        Assert.Equal(1, usage.Single(x => x.AssetId == hall.Clips).Performances);
        Assert.Equal(1, usage.Single(x => x.AssetId == hall.Figure).Performances);

        var package = await hall.Client.GetByteArrayAsync("/api/export/working-package");
        var imported = await hall.ImportAndActivateAsync(package, "hall-010.zip");
        var scene = (await hall.Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{imported}"))!;
        var actor = scene.Instances.Single(x => x.Name == "Hall actor");
        var door = scene.Instances.Single(x => x.Name == "Door");
        Assert.NotEqual(hall.Actor, actor.Id);
        var copy = (await hall.Client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{scene.Id}/instances/{actor.Id}/performance"))!;

        Assert.Equal((3, "Performance"), (copy.Revision, copy.Source));
        Assert.Equal(undone.History.Select(x => (x.Revision, x.Kind, x.RestoresRevision, string.Join("|", x.Changes))),
            copy.History.Select(x => (x.Revision, x.Kind, x.RestoresRevision, string.Join("|", x.Changes))));
        Assert.Equal(undone.Payload.Events, copy.Payload.Events);
        Assert.Equal(door.Id, copy.Payload.Contacts[0].PropInstanceId);
        Assert.Equal(actor.Clip!.ClipAssetId, copy.Payload.Spans[0].ClipAssetId);
        Assert.NotEqual(undone.PayloadHash, copy.PayloadHash);
        Assert.Empty(copy.Findings);
        // The hash each revision had where it was made is kept as provenance.
        using (var scope = hall.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var sources = await db.ScenePerformanceRevisions.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.SourcePayloadHash != null).OrderBy(x => x.Revision).Select(x => x.SourcePayloadHash).ToArrayAsync();
            Assert.Equal(new[] { first.PayloadHash, moved.PayloadHash, undone.PayloadHash }, sources);
        }

        // It keeps working there: one beat changes and undoes again.
        using (var change = await hall.Client.PutAsJsonAsync($"/api/scenes/{scene.Id}/instances/{actor.Id}/performance",
            new SaveScenePerformanceRequest(scene.Version, 3, Guid.NewGuid().ToString("N"), Move(copy.Payload, "Release", 62))))
            Assert.True(change.IsSuccessStatusCode, await change.Content.ReadAsStringAsync());
        using (var undo = await hall.Client.PostAsJsonAsync($"/api/scenes/{scene.Id}/instances/{actor.Id}/performance/undo",
            new UndoScenePerformanceRequest(scene.Version, 4, Guid.NewGuid().ToString("N"))))
        {
            Assert.True(undo.IsSuccessStatusCode, await undo.Content.ReadAsStringAsync());
            Assert.Equal(60, (await undo.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!.Payload.Events.Single(x => x.Name == "Release").Frame);
        }

        // A package from before performances imports with none, and its clip is a projection again.
        var legacy = DirectedPerformanceP01PlaybackTests.RewriteManifest(package, manifest =>
        {
            Assert.True(manifest.Remove("scenePerformances"));
            Assert.True(manifest.Remove("scenePerformanceRevisions"));
        });
        var legacyScene = await hall.ImportAndActivateAsync(legacy, "hall-010-before-p02.zip");
        var legacyActor = (await hall.Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{legacyScene}"))!.Instances.Single(x => x.Name == "Hall actor");
        Assert.Equal("Clip binding", (await hall.Client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{legacyScene}/instances/{legacyActor.Id}/performance"))!.Source);

        // A package whose performance does not point at its own head, or carries an unknown payload, is refused whole.
        foreach (var (name, tamper, reason) in new (string, Action<JsonObject>, string)[]
        {
            ("orphan head", manifest => manifest["scenePerformances"]![0]!["headRevisionId"] = Guid.NewGuid().ToString(),
                "missing performance head revision"),
            // Revision 1 exists, but the performance says its head is revision 3.
            ("stale head", manifest => manifest["scenePerformances"]![0]!["headRevisionId"] = manifest["scenePerformanceRevisions"]![0]!["id"]!.GetValue<string>(),
                "does not point at its own head revision"),
            ("foreign schema", manifest =>
            {
                var revision = manifest["scenePerformanceRevisions"]![0]!;
                revision["payloadJson"] = revision["payloadJson"]!.GetValue<string>().Replace("framewright.performance/1", "framewright.performance/9");
            }, "Only a framewright.performance/1 performance"),
        })
        {
            using var refused = await hall.ImportAsync(DirectedPerformanceP01PlaybackTests.RewriteManifest(package, tamper), $"{name}.zip");
            var body = await refused.Content.ReadAsStringAsync();
            output.WriteLine($"{name}: {body}");
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains(reason, body);
        }

        // Deleting the copies deletes their performances and revisions with them, and nothing of the original.
        (await hall.Client.PostAsync($"/api/projects/{home}/activate", null)).EnsureSuccessStatusCode();
        using (var listed = (await hall.Client.GetFromJsonAsync<JsonDocument>("/api/projects"))!)
            foreach (var project in listed.RootElement.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).Where(x => x != home))
                using (var deleted = await hall.Client.DeleteAsync($"/api/projects/{project}?acceptRatifiedLoss=true"))
                    Assert.True(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        using (var scope = hall.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            Assert.Equal([home], await db.ScenePerformances.IgnoreQueryFilters().Select(x => x.ProjectId).Distinct().ToArrayAsync());
            Assert.Equal([home], await db.ScenePerformanceRevisions.IgnoreQueryFilters().Select(x => x.ProjectId).Distinct().ToArrayAsync());
            Assert.Equal(3, await db.ScenePerformanceRevisions.IgnoreQueryFilters().CountAsync());
        }
    }

    [Fact]
    public async Task ARemovedPropOrActorKeepsItsHistoryReleasesNothingSilentlyAndTheProjectStillRestores()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var cameraLocked = await hall.SaveAsync(first.Payload with { Locks = first.Payload.Locks with { Camera = true } }, 1);

        // The door's anchor is not locked, so the door can go; the performance says what it lost.
        var withoutDoor = await hall.SaveSceneAsync(Hall.Without(await hall.SceneAsync(), hall.Door), null);
        Assert.Contains((await hall.PerformanceAsync()).Findings, x => x.Contains("no longer in the scene"));

        // A camera lock alone keeps the actor in the scene: removing it would release the lock
        // with no revision to say so, and leave a locked camera no panel could unlock.
        await hall.SceneRefusedAsync(Hall.Without(withoutDoor, hall.Actor), null, "locks its camera, so Hall actor cannot be removed");
        // Unlock the camera and let go of the handle in one revision; then the actor can go.
        var released = await hall.SaveAsync(cameraLocked.Payload with { Contacts = [], Locks = cameraLocked.Payload.Locks with { Camera = false } }, 2);
        Assert.Equal(3, released.Revision);
        Assert.Empty((await hall.SaveSceneAsync(Hall.Without(await hall.SceneAsync(), hall.Actor), null)).Instances);
        using (var gone = await hall.Client.GetAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Actor}/performance"))
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        // Its history is kept and holds nothing still: the camera moves freely.
        Assert.Equal(3, await hall.RevisionRowsAsync());
        await hall.SaveSceneAsync([], Hall.Camera(yaw: 1.4));

        // The package still restores, with the history whose actor and door are gone.
        var package = await hall.Client.GetByteArrayAsync("/api/export/working-package");
        var copyScene = await hall.ImportAndActivateAsync(package, "hall-010-emptied.zip");
        using var scope = hall.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var copy = await db.ScenePerformances.AsNoTracking().SingleAsync();
        var revisions = await db.ScenePerformanceRevisions.AsNoTracking().OrderBy(x => x.Revision).ToArrayAsync();
        Assert.Equal(copyScene, copy.SceneId);
        Assert.Equal("1 2 3", string.Join(" ", revisions.Select(x => x.Revision)));
        Assert.Equal(first.PayloadHash, revisions[0].SourcePayloadHash);
        static Guid HeldBy(ScenePerformanceRevisionRecord revision)
        {
            using var payload = JsonDocument.Parse(revision.PayloadJson);
            return payload.RootElement.GetProperty("contacts")[0].GetProperty("propInstanceId").GetGuid();
        }
        // Both revisions that held the door name one door, missing here too, on an id of this project's own.
        var door = HeldBy(revisions[0]);
        Assert.Equal(door, HeldBy(revisions[1]));
        Assert.NotEqual(hall.Door, door);
        Assert.NotEqual(hall.Actor, copy.InstanceId);
        Assert.Empty(await db.SceneInstances.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == door || x.Id == copy.InstanceId).ToArrayAsync());
    }

    private static ScenePerformancePayloadV1 Move(ScenePerformancePayloadV1 payload, string beat, int frame) =>
        payload with { Events = [.. payload.Events.Select(x => x.Name == beat ? x with { Frame = frame } : x)] };

    private sealed class Hall : IDisposable
    {
        private readonly StudioApiFactory factory;
        private static readonly object DefaultCamera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d };
        public HttpClient Client { get; }
        public IServiceProvider Services => factory.Services;
        public Guid SceneId { get; private set; }
        public Guid Figure { get; private set; }
        public Guid Clips { get; private set; }
        public Guid Actor { get; private set; }
        public Guid Door { get; private set; }

        private Hall(string? dataRoot)
        {
            factory = dataRoot is null ? new StudioApiFactory() : new StudioApiFactory(dataRoot, deleteDataRoot: false);
            Client = factory.CreateClient();
        }

        public static async Task<Hall> CreateAsync(string? dataRoot = null)
        {
            var hall = new Hall(dataRoot);
            hall.Figure = await hall.ImportModelAsync(ModelFixtures.RiggedFigure(), "rigged-figure.glb");
            hall.Clips = await hall.ImportModelAsync(ModelFixtures.ClipArmRaise(), "clip-arm-raise.glb");
            using var created = await hall.Client.PostAsJsonAsync("/api/scenes", new { name = "HALL-010" });
            created.EnsureSuccessStatusCode();
            hall.SceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
            hall.Actor = Guid.NewGuid();
            hall.Door = Guid.NewGuid();
            await hall.SaveSceneAsync([
                new SaveSceneInstanceRequest(hall.Actor, hall.Figure, "Hall actor", [0, 0, 0], [0, 0, 0], [1, 1, 1],
                    Clip: new SceneClipBindingSummary(hall.Clips, "Step forward", null, 0, 2, 1, 0, false, "Hold")),
                new SaveSceneInstanceRequest(hall.Door, null, "Door", [0.6, 0, 0.8], [0, 0, 0], [1, 1, 1],
                    Placeholder: new ScenePlaceholderSummary("Box", [0.9, 2.0, 0.05])),
            ], null);
            return hall;
        }

        public static async Task<Hall> OpenAsync(string dataRoot, Guid sceneId)
        {
            var hall = new Hall(dataRoot) { SceneId = sceneId };
            var scene = await hall.SceneAsync();
            var actor = scene.Instances.Single(x => x.Name == "Hall actor");
            (hall.Actor, hall.Figure, hall.Clips) = (actor.Id, actor.AssetId!.Value, actor.Clip!.ClipAssetId);
            hall.Door = scene.Instances.Single(x => x.Name == "Door").Id;
            return hall;
        }

        /// <summary>HALL-010's beats and grip, on the clip span the scene holds.</summary>
        public ScenePerformancePayloadV1 HallPayload(ScenePerformanceSummary projection) => projection.Payload with
        {
            DurationFrames = 120,
            Spans = [projection.Payload.Spans[0] with { EndFrame = 120 }],
            Events =
            [
                new PerformanceEventV1("grip", "Grip", 42),
                new PerformanceEventV1("knock", "Knock", 48),
                new PerformanceEventV1("release", "Release", 60),
                new PerformanceEventV1("plant", "Rear foot plant", 82),
            ],
            Contacts = [new PerformanceContactV1("handle", "RightHand", Door, null, Handle, 42, 60, 10)],
            Rationale = "The hand closes on the handle, the knock lands, the hand lets go, one step back.",
        };

        public static object Camera(double yaw) => new { yaw, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d };

        public async Task<SceneSummary> SceneAsync() => (await Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{SceneId}"))!;

        public async Task<ScenePerformanceSummary> PerformanceAsync()
        {
            using var response = await Client.GetAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task<HttpResponseMessage> TrySaveAsync(ScenePerformancePayloadV1 payload, int expectedRevision,
            string? key = null, int? expectedSceneVersion = null) =>
            await Client.PutAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance", new SaveScenePerformanceRequest(
                expectedSceneVersion ?? (await SceneAsync()).Version, expectedRevision, key ?? Guid.NewGuid().ToString("N"), payload));

        public async Task<ScenePerformanceSummary> SaveAsync(ScenePerformancePayloadV1 payload, int expectedRevision,
            string? key = null, int? expectedSceneVersion = null)
        {
            using var response = await TrySaveAsync(payload, expectedRevision, key, expectedSceneVersion);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task RefusedAsync(ScenePerformancePayloadV1 payload, int expectedRevision, string because, int? expectedSceneVersion = null)
        {
            using var response = await TrySaveAsync(payload, expectedRevision, expectedSceneVersion: expectedSceneVersion);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
            Assert.Contains(because, body);
        }

        public async Task<HttpResponseMessage> TryUndoAsync(int expectedRevision, string? key = null, int? expectedSceneVersion = null) =>
            await Client.PostAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance/undo",
                new UndoScenePerformanceRequest(expectedSceneVersion ?? (await SceneAsync()).Version, expectedRevision, key ?? Guid.NewGuid().ToString("N")));

        public async Task<ScenePerformanceSummary> UndoAsync(int expectedRevision)
        {
            using var response = await TryUndoAsync(expectedRevision);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public static SaveSceneInstanceRequest[] With(SceneSummary scene, Guid id, Func<SaveSceneInstanceRequest, SaveSceneInstanceRequest> change) =>
            [.. scene.Instances.Select(x => x.Id == id ? change(Request(x)) : Request(x))];

        public static SaveSceneInstanceRequest[] Without(SceneSummary scene, Guid id) =>
            [.. scene.Instances.Where(x => x.Id != id).Select(Request)];

        public async Task SceneRefusedAsync(SceneSummary scene, object? camera, string because) =>
            await SceneRefusedAsync([.. scene.Instances.Select(Request)], camera, because);

        public async Task SceneRefusedAsync(SaveSceneInstanceRequest[] instances, object? camera, string because)
        {
            using var response = await TrySaveSceneAsync(instances, camera);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
            Assert.Contains(because, body);
        }

        public async Task<HttpResponseMessage> TrySaveSceneAsync(SaveSceneInstanceRequest[] instances, object? camera)
        {
            var version = (await SceneAsync()).Version;
            return await Client.PutAsJsonAsync($"/api/scenes/{SceneId}", new
            {
                expectedVersion = version, name = "HALL-010", camera = camera ?? DefaultCamera,
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances,
            });
        }

        public async Task<SceneSummary> SaveSceneAsync(SaveSceneInstanceRequest[] instances, object? camera)
        {
            using var response = await TrySaveSceneAsync(instances, camera);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<SceneSummary>())!;
        }

        /// <summary>The whole scene, as every evaluator plays it, at 0, 1 and 2 s and past the clip's end.</summary>
        public async Task<string> EvaluationsAsync()
        {
            var bodies = new List<string>();
            foreach (var time in new[] { "0", "1", "2", "4.5" })
                bodies.Add(await Client.GetStringAsync($"/api/scenes/{SceneId}/motion-evaluation?time={time}"));
            return string.Join("\n", bodies);
        }

        public async Task<int> RevisionRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().ScenePerformanceRevisions.IgnoreQueryFilters().CountAsync();
        }

        /// <summary>Every stored revision exactly as written, to show none is ever rewritten.</summary>
        public async Task<string[]> StoredRevisionsAsync()
        {
            using var scope = Services.CreateScope();
            var rows = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().ScenePerformanceRevisions
                .IgnoreQueryFilters().AsNoTracking().OrderBy(x => x.Revision).ToArrayAsync();
            return [.. rows.Select(x => string.Join("|", x.Id, x.Revision, x.Kind, x.PayloadHash, x.PayloadJson, x.ChangesJson, x.CreatedAt.ToString("O")))];
        }

        public async Task<string> ReferenceAsync(string name, string category)
        {
            using var created = await Client.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
                name, category, $"{name} for HALL-010.", "Stays as described.", "#8ea6cc"));
            Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
            return (await created.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
        }

        public async Task<HttpResponseMessage> ImportAsync(byte[] package, string fileName)
        {
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(package);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            content.Add(file, "file", fileName);
            return await Client.PostAsync("/api/projects/import", content);
        }

        /// <summary>Imports a package, switches to it and returns its HALL-010 scene.</summary>
        public async Task<Guid> ImportAndActivateAsync(byte[] package, string fileName)
        {
            using var imported = await ImportAsync(package, fileName);
            Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
            var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
            (await Client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
            return (await Client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!.Single(x => x.Name == "HALL-010").Id;
        }

        private async Task<Guid> ImportModelAsync(byte[] bytes, string fileName)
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

        private static SaveSceneInstanceRequest Request(SceneInstanceSummary instance) =>
            new(instance.Id, instance.AssetId, instance.Name, instance.Position, instance.Rotation, instance.Scale,
                instance.Placeholder, instance.Clip, instance.Motion);

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
        }
    }
}
