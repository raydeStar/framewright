using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P05 · a context-bound performance proposal for one actor and one frame range
/// (docs/goals/directed-performance.md, sections 5 and 7).
///
/// HALL-010 at 24 fps over 120 frames: grip 42, knock 48, release 60, rear foot
/// plant 82, the right hand on the door handle from 42 to 60. A proposal is
/// bound to the scene version, revision and payload hash it read, changes
/// nothing outside its range, can lock or unlock nothing, and writes no
/// revision until the artist applies it; applying writes the one revision a
/// manual save of the same payload would. The MCP tool can stage but never
/// apply. Proposals survive a restart, an upgrade and a working package.
/// </summary>
public sealed class DirectedPerformanceP05ProposalTests(ITestOutputHelper output)
{
    private static readonly double[] Handle = [-0.35, 1.0, 0.03];
    private static readonly string[] KnockMoved = ["Knock: frame 48 → 50."];
    private static readonly string[] CameraAndCasting = ["camera", "casting"];
    private static readonly string[] ApplyAudits = ["ScenePerformanceProposalApplied", "ScenePerformanceSaved"];
    private static readonly string[] PendingAndRejected = ["Pending", "Rejected"];
    private static readonly string[] WritingCharacterTools = ["save_character_motion", "suggest_character_joints"];
    private static readonly string[] McpTools =
    [
        "check_character_rig", "get_authority", "get_character", "get_character_motion", "get_image_generation_packet",
        "get_performance_context", "get_revision_packet", "get_shot", "import_codex_candidate", "list_authorities",
        "list_character_notes", "list_characters", "list_open_notes", "list_shots", "look_at_character", "measure_character_motion", "pose_character",
        "preview_character_joints", "propose_performance_change", "save_character_motion", "suggest_character_joints",
    ];

    [Fact]
    public async Task AProposalStagesWithItsDiffAndPreservedLocksAndWritesNoRevision()
    {
        using var hall = await Hall.CreateAsync();
        var locked = hall.HallPayload(await hall.PerformanceAsync()) with { Locks = new PerformanceLocksV1(false, false, true, false, true) };
        var first = await hall.SaveAsync(locked, 0);
        var before = await hall.EvaluationsAsync();

        var proposal = await hall.StageAsync(Move(first.Payload, "Knock", 50), 40, 64, "The knock should land a beat later.");
        Assert.Equal(("Pending", "manual", 1, first.PayloadHash, first.SceneVersion), (proposal.State, proposal.Origin, proposal.BaseRevision, proposal.BasePayloadHash, proposal.BaseSceneVersion));
        Assert.Equal((40, 64, "The knock should land a beat later."), (proposal.RangeStart, proposal.RangeEnd, proposal.Rationale));
        Assert.Null(proposal.AppliedRevision);
        // The camera it was staged under, read by the service.
        Assert.Equal(0.9, proposal.Camera!.Yaw);

        var diff = proposal.Diff;
        Assert.Equal(KnockMoved, diff.Changes);
        var knock = Assert.Single(diff.Events);
        Assert.Equal(("knock", "Knock", "Changed", "Knock · frame 48", "Knock · frame 50"), (knock.Id, knock.Label, knock.Change, knock.Before, knock.After));
        Assert.Empty(diff.Contacts);
        Assert.Empty(diff.Spans);
        Assert.Equal(CameraAndCasting, diff.PreservedLocks);
        Assert.True(diff.UnchangedOutsideRange);
        output.WriteLine(JsonSerializer.Serialize(diff));

        // Staging wrote no revision and moved nothing.
        Assert.Equal(1, await hall.RevisionRowsAsync());
        var after = await hall.PerformanceAsync();
        Assert.Equal((1, first.PayloadHash), (after.Revision, after.PayloadHash));
        Assert.Equal(before, await hall.EvaluationsAsync());
        var listed = await hall.ProposalsAsync();
        Assert.Equal(proposal.Id, Assert.Single(listed).Id);
        Assert.Equal("Pending", listed[0].State);

        // A contact moved inside the range reads before and after, the locks still preserved.
        var anchor = await hall.StageAsync(first.Payload with { Contacts = [first.Payload.Contacts[0] with { LocalTarget = [-0.3, 1.0, 0.03], EndFrame = 58 }] }, 40, 64);
        var held = Assert.Single(anchor.Diff.Contacts);
        Assert.Equal(("Right hand on Door", "Changed"), (held.Label, held.Change));
        Assert.Equal("Right hand on Door · frames 42–60 · at -0.35, 1, 0.03 m · 10 mm", held.Before);
        Assert.Equal("Right hand on Door · frames 42–58 · at -0.3, 1, 0.03 m · 10 mm", held.After);
        Assert.Equal(CameraAndCasting, anchor.Diff.PreservedLocks);
        Assert.Equal(1, await hall.RevisionRowsAsync());

        // Retrying the same stage returns the same proposal; the same key on another change is refused.
        var key = Guid.NewGuid().ToString("N");
        var once = await hall.StageAsync(Move(first.Payload, "Grip", 41), 40, 64, key: key);
        Assert.Equal(once.Id, (await hall.StageAsync(Move(first.Payload, "Grip", 41), 40, 64, key: key)).Id);
        using (var reused = await hall.TryStageAsync(Move(first.Payload, "Grip", 43), 40, 64, key: key))
        {
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
            Assert.Contains("already belongs to a different proposal", await reused.Content.ReadAsStringAsync());
        }
        Assert.Equal(3, await hall.ProposalRowsAsync());
    }

    [Fact]
    public async Task AChangeOutsideTheRangeOrToALockOrOnAStaleBaseIsRefusedByNameAndNothingIsStaged()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var payload = first.Payload;

        // Outside frames 40–64, by name.
        await hall.StageRefusedAsync(Move(payload, "Rear foot plant", 90), 40, 64, "Rear foot plant (frame 82 → 90)");
        await hall.StageRefusedAsync(Move(payload, "Knock", 30), 40, 64, "Knock (frame 48 → 30)");
        await hall.StageRefusedAsync(payload with { Events = [.. payload.Events, new PerformanceEventV1("look", "Look back", 100)] }, 40, 64, "Look back (added at frame 100)");
        await hall.StageRefusedAsync(payload with { Events = [.. payload.Events.Where(x => x.Name != "Rear foot plant")] }, 40, 64, "Rear foot plant (removed from frame 82)");
        await hall.StageRefusedAsync(payload with { Contacts = [payload.Contacts[0] with { EndFrame = 70 }] }, 40, 64, "Right hand on Door (frames 42–60 → 42–70)");
        // A changed grip touches its whole window, so a range that cuts the window refuses it.
        await hall.StageRefusedAsync(payload with { Contacts = [payload.Contacts[0] with { ToleranceMm = 5 }] }, 44, 64, "Right hand on Door (frames 42–60 → 42–60)");
        // Two at once are both named.
        var both = await hall.StageRefusedAsync(Move(Move(payload, "Rear foot plant", 90), "Grip", 30), 40, 64, "Grip (frame 42 → 30)");
        Assert.Contains("Rear foot plant (frame 82 → 90)", both);
        // The length and the note belong to every frame.
        await hall.StageRefusedAsync(payload with { Rationale = "Another note." }, 40, 64, "the performance note, which touches every frame from 0 to 120");
        await hall.StageRefusedAsync(payload with { DurationFrames = 110, Spans = [payload.Spans[0] with { EndFrame = 110 }] }, 40, 64, "the length (120 → 110 frames)");

        // Locks: a lock cannot be put on or taken off by a proposal, and a locked value cannot change.
        await hall.StageRefusedAsync(payload with { Locks = payload.Locks with { Camera = true } }, 0, 120, "cannot lock or unlock anything");
        var timingLocked = await hall.SaveAsync(payload with { Locks = payload.Locks with { Timing = true } }, 1);
        await hall.StageRefusedAsync(Move(timingLocked.Payload, "Knock", 50), 40, 64, "Timing is locked");
        await hall.StageRefusedAsync(Move(timingLocked.Payload, "Knock", 50) with { Locks = timingLocked.Payload.Locks with { Timing = false } }, 40, 64, "Timing is locked");
        // The same rule a save makes about the scene.
        await hall.StageRefusedAsync(timingLocked.Payload with { Contacts = [timingLocked.Payload.Contacts[0] with { PropInstanceId = hall.Actor }] }, 0, 120, "must hold another object");

        // Nothing, a bad range, an overlong rationale.
        await hall.StageRefusedAsync(timingLocked.Payload, 40, 64, "changes nothing");
        var unlocked = await hall.SaveAsync(timingLocked.Payload with { Locks = timingLocked.Payload.Locks with { Timing = false } }, 2);
        await hall.StageRefusedAsync(Move(unlocked.Payload, "Knock", 50), 64, 40, "first frame first");
        await hall.StageRefusedAsync(Move(unlocked.Payload, "Knock", 50), 40, 121, "frames 0 to 120");
        await hall.StageRefusedAsync(Move(unlocked.Payload, "Knock", 50), 40, 64, "600 characters or fewer", rationale: new string('x', 601));

        // A stale revision, state token or scene version is refused as a conflict.
        // (Revision 3 holds revision 1's content again, so revision 2's hash is the stale token.)
        var current = await hall.PerformanceAsync();
        Assert.Equal(first.PayloadHash, current.PayloadHash);
        foreach (var (stale, because) in new (ScenePerformanceSummary, string)[]
        {
            (current with { Revision = 2 }, "now revision 3"),
            (current with { PayloadHash = timingLocked.PayloadHash }, "changed since that context was read"),
            (current with { SceneVersion = current.SceneVersion - 1 }, $"now version {current.SceneVersion}"),
        })
        {
            using var refused = await hall.TryStageAsync(Move(unlocked.Payload, "Knock", 50), 40, 64, basedOn: stale);
            var body = await refused.Content.ReadAsStringAsync();
            Assert.True(refused.StatusCode == HttpStatusCode.Conflict, $"{refused.StatusCode}: {body}");
            Assert.Contains(because, body);
        }

        Assert.Equal(0, await hall.ProposalRowsAsync());
        Assert.Equal(3, await hall.RevisionRowsAsync());
        // The same refusals come back to an agent as envelopes with a code it can act on.
        var outside = await hall.ProposeAsync(new PerformanceBeatChangeV1("plant", Frame: 90), range: (40, 64));
        Assert.Equal((false, "out_of_range"), (outside.GetProperty("ok").GetBoolean(), outside.GetProperty("code").GetString()));
        var stale2 = await hall.ProposeAsync(new PerformanceBeatChangeV1("knock", Frame: 50), range: (40, 64), basedOn: current with { Revision = 2 });
        Assert.Equal(("conflict", "stale_context", true), (stale2.GetProperty("status").GetString(), stale2.GetProperty("code").GetString(), stale2.GetProperty("retryable").GetBoolean()));
        Assert.Equal(0, await hall.ProposalRowsAsync());
    }

    [Fact]
    public async Task ApplyingWritesTheOneRevisionAManualSaveWouldAndApplyingAgainIsThatSameRevision()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var sceneVersion = (await hall.SceneAsync()).Version;
        var playback = await hall.EvaluationsAsync();
        var proposal = await hall.StageAsync(Move(first.Payload, "Knock", 50), 40, 64, "Later knock.");
        var jobs = await hall.JobRowsAsync();
        var studio = await hall.WorkAsync();
        var audits = await hall.AuditTypesAsync();

        var applied = await hall.ApplyAsync(proposal.Id);
        Assert.Equal(("Applied", 2), (applied.State, applied.AppliedRevision));
        Assert.Equal(2, await hall.RevisionRowsAsync());
        var head = await hall.PerformanceAsync();
        Assert.Equal((2, applied.PayloadHash), (head.Revision, head.PayloadHash));
        Assert.Equal(("Save", "Proposal (manual)"), (head.History[0].Kind, head.History[0].Origin));
        Assert.Equal(KnockMoved, head.History[0].Changes);
        // It wrote the revision and nothing else: no job, no approval, no render, the scene as it was.
        Assert.Equal(jobs, await hall.JobRowsAsync());
        Assert.Equal(studio, await hall.WorkAsync());
        Assert.Equal(ApplyAudits, (await hall.AuditTypesAsync()).Skip(audits.Length).Order());
        Assert.Equal(sceneVersion, (await hall.SceneAsync()).Version);
        Assert.Equal(playback, await hall.EvaluationsAsync());

        // Applying again is the same revision, not a second one.
        var again = await hall.ApplyAsync(proposal.Id);
        Assert.Equal(("Applied", 2), (again.State, again.AppliedRevision));
        Assert.Equal(2, await hall.RevisionRowsAsync());
        // So is applying after the decision was lost: the revision the proposal owns is the outcome.
        await hall.ForgetDecisionAsync(proposal.Id);
        Assert.Equal("Pending", await hall.StoredStateAsync(proposal.Id));
        var recovered = await hall.ApplyAsync(proposal.Id);
        Assert.Equal(("Applied", 2), (recovered.State, recovered.AppliedRevision));
        Assert.Equal(2, await hall.RevisionRowsAsync());
        Assert.Equal("Applied", await hall.StoredStateAsync(proposal.Id));

        // A manual save of the very same payload stores the very same content.
        await hall.UndoAsync(2);
        var manual = await hall.SaveAsync(proposal.Payload, 3);
        Assert.Equal(applied.PayloadHash, manual.PayloadHash);
        Assert.Equal(JsonSerializer.Serialize(head.Payload), JsonSerializer.Serialize(manual.Payload));
        Assert.Equal(head.History[0].Changes, manual.History[0].Changes);
        Assert.Equal("Manual", manual.History[0].Origin);

        // A proposal on a performance with no revision yet writes revision 1 from the clip.
        using var fresh = await Hall.CreateAsync();
        var projection = await fresh.PerformanceAsync();
        var start = await fresh.StageAsync(projection.Payload with { Events = [new PerformanceEventV1("look", "Look", 24)] }, 0, 48);
        Assert.Equal((0, projection.PayloadHash), (start.BaseRevision, start.BasePayloadHash));
        Assert.Equal(1, (await fresh.ApplyAsync(start.Id)).AppliedRevision);
        Assert.Equal("First revision, made from the clip binding.", Assert.Single((await fresh.PerformanceAsync()).History[0].Changes));
    }

    [Fact]
    public async Task AStaleProposalIsRefusedAndMarkedStaleAndARejectionWritesNothing()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var knock = await hall.StageAsync(Move(first.Payload, "Knock", 50), 40, 64);
        var release = await hall.StageAsync(Move(first.Payload, "Release", 62), 40, 64);

        await hall.ApplyAsync(knock.Id);
        // Reading shows the other as stale, and writes nothing to say so.
        var listed = (await hall.ProposalsAsync()).Single(x => x.Id == release.Id);
        Assert.Equal("Stale", listed.State);
        Assert.Contains("now revision 2; this was proposed on revision 1", listed.StaleReason);
        Assert.Equal("Pending", await hall.StoredStateAsync(release.Id));

        // Applying it is refused as a conflict, writes no revision, and marks it stale.
        using (var refused = await hall.TryApplyAsync(release.Id))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("now revision 2", await refused.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, await hall.RevisionRowsAsync());
        Assert.Equal("Stale", await hall.StoredStateAsync(release.Id));
        Assert.Equal(50, (await hall.PerformanceAsync()).Payload.Events.Single(x => x.Name == "Knock").Frame);
        using (var still = await hall.TryApplyAsync(release.Id)) Assert.Equal(HttpStatusCode.Conflict, still.StatusCode);

        // A newer scene version makes a pending proposal stale too.
        var plant = await hall.StageAsync(Move((await hall.PerformanceAsync()).Payload, "Rear foot plant", 84), 80, 90);
        await hall.SaveSceneAsync(Hall.With(await hall.SceneAsync(), hall.Door, door => door with { Position = [0.7, 0, 0.8] }), null);
        Assert.Equal("Stale", (await hall.ProposalsAsync()).Single(x => x.Id == plant.Id).State);
        using (var refused = await hall.TryApplyAsync(plant.Id))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("The scene is now version", await refused.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, await hall.RevisionRowsAsync());

        // Rejecting writes nothing but the decision, and a rejected proposal cannot be applied.
        var current = await hall.PerformanceAsync();
        var grip = await hall.StageAsync(Move(current.Payload, "Grip", 44), 40, 64);
        var rejected = await hall.RejectAsync(grip.Id);
        Assert.Equal("Rejected", rejected.State);
        Assert.NotNull(rejected.DecidedAt);
        Assert.Equal(2, await hall.RevisionRowsAsync());
        Assert.Equal(current.PayloadHash, (await hall.PerformanceAsync()).PayloadHash);
        using (var refused = await hall.TryApplyAsync(grip.Id))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("was rejected", await refused.Content.ReadAsStringAsync());
        }
        // An applied proposal is not rejected after the fact; its revision is undone instead.
        using (var late = await hall.TryRejectAsync(knock.Id))
        {
            Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
            Assert.Contains("already applied as revision 2", await late.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, await hall.RevisionRowsAsync());
        Assert.Equal("Applied", await hall.StoredStateAsync(knock.Id));
    }

    [Fact]
    public async Task AnotherProjectCanNeitherReadNorStageNorApplyNorRejectAProposal()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
        var proposal = await hall.StageAsync(Move(first.Payload, "Knock", 50), 40, 64);
        var other = await hall.Client.PostAsJsonAsync("/api/projects", new
        {
            name = "Elsewhere", production = "Test", sequenceCode = "ELS-01", sequenceName = "Elsewhere",
            framesPerSecond = 24, aspectRatio = "16:9", deliveryWidth = 1920, deliveryHeight = 1080,
        });
        other.EnsureSuccessStatusCode();
        using var otherProject = (await other.Content.ReadFromJsonAsync<JsonDocument>())!;
        (await hall.Client.PostAsync($"/api/projects/{otherProject.RootElement.GetProperty("id").GetGuid()}/activate", null)).EnsureSuccessStatusCode();

        using (var list = await hall.Client.GetAsync($"/api/scenes/{hall.SceneId}/instances/{hall.Actor}/performance/proposals"))
            Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        using (var apply = await hall.TryApplyAsync(proposal.Id)) Assert.Equal(HttpStatusCode.NotFound, apply.StatusCode);
        using (var reject = await hall.TryRejectAsync(proposal.Id)) Assert.Equal(HttpStatusCode.NotFound, reject.StatusCode);
        using (var stage = await hall.TryStageAsync(Move(first.Payload, "Grip", 44), 40, 64, basedOn: first))
            Assert.Equal(HttpStatusCode.NotFound, stage.StatusCode);
        var context = await hall.Client.GetFromJsonAsync<JsonElement>(
            $"/api/webmcp/director/performance-context?sceneId={hall.SceneId}&instanceId={hall.Actor}");
        Assert.Equal("scene_not_found", context.GetProperty("code").GetString());
        var proposed = await hall.ProposeAsync(new PerformanceBeatChangeV1("knock", Frame: 50), range: (40, 64), basedOn: first);
        Assert.Equal("scene_not_found", proposed.GetProperty("code").GetString());

        Assert.Equal(1, await hall.RevisionRowsAsync());
        Assert.Equal("Pending", await hall.StoredStateAsync(proposal.Id));
        using var scope = hall.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        Assert.Equal((0, 1), (await db.ScenePerformanceProposals.CountAsync(), await db.ScenePerformanceProposals.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    public async Task ProposalsSurviveARestartAndAWorkingPackageAndStillApplyThere()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p05-restart", Guid.NewGuid().ToString("N"));
        try
        {
            Guid sceneId, pendingId, rejectedId;
            ScenePerformanceProposalSummary staged;
            using (var hall = await Hall.CreateAsync(dataRoot))
            {
                sceneId = hall.SceneId;
                var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
                staged = await hall.StageAsync(Move(first.Payload, "Knock", 50) with
                {
                    Contacts = [first.Payload.Contacts[0] with { StartFrame = 44 }],
                }, 40, 64, "Wait for the knock.");
                pendingId = staged.Id;
                rejectedId = (await hall.RejectAsync((await hall.StageAsync(Move(first.Payload, "Grip", 41), 40, 64)).Id)).Id;
            }

            // A new host over the same data root reads the same proposals.
            using (var hall = await Hall.OpenAsync(dataRoot, sceneId))
            {
                var listed = await hall.ProposalsAsync();
                var pending = listed.Single(x => x.Id == pendingId);
                Assert.Equal(("Pending", staged.PayloadHash, "Wait for the knock."), (pending.State, pending.PayloadHash, pending.Rationale));
                Assert.Equal(JsonSerializer.Serialize(staged.Diff), JsonSerializer.Serialize(pending.Diff));
                Assert.Equal("Rejected", listed.Single(x => x.Id == rejectedId).State);

                // The working package carries both, rewritten to the copy's own ids.
                var package = await hall.Client.GetByteArrayAsync("/api/export/working-package");
                var copyScene = await hall.ImportAndActivateAsync(package, "hall-010-proposals.zip");
                var scene = (await hall.Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{copyScene}"))!;
                var actor = scene.Instances.Single(x => x.Name == "Hall actor");
                var door = scene.Instances.Single(x => x.Name == "Door");
                var copies = (await hall.Client.GetFromJsonAsync<ScenePerformanceProposalSummary[]>(
                    $"/api/scenes/{copyScene}/instances/{actor.Id}/performance/proposals"))!;
                Assert.Equal(PendingAndRejected, copies.Select(x => x.State).Order());
                var copy = copies.Single(x => x.State == "Pending");
                Assert.NotEqual(pendingId, copy.Id);
                Assert.Equal(door.Id, copy.Payload.Contacts[0].PropInstanceId);
                Assert.Equal(actor.Clip!.ClipAssetId, copy.Payload.Spans[0].ClipAssetId);
                Assert.Equal(staged.Diff.Changes, copy.Diff.Changes);
                // Its base is the imported head, so it is still current there and applies.
                var copyHead = (await hall.Client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{copyScene}/instances/{actor.Id}/performance"))!;
                Assert.Equal(copyHead.PayloadHash, copy.BasePayloadHash);
                using (var apply = await hall.Client.PostAsync($"/api/performance-proposals/{copy.Id}/apply", null))
                {
                    Assert.True(apply.IsSuccessStatusCode, await apply.Content.ReadAsStringAsync());
                    Assert.Equal(2, (await apply.Content.ReadFromJsonAsync<ScenePerformanceProposalSummary>())!.AppliedRevision);
                }
                var copied = (await hall.Client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{copyScene}/instances/{actor.Id}/performance"))!;
                Assert.Equal((2, 44), (copied.Revision, copied.Payload.Contacts[0].StartFrame));

                // A package from before proposals imports with none.
                var legacy = DirectedPerformanceP01PlaybackTests.RewriteManifest(package, manifest => Assert.True(manifest.Remove("scenePerformanceProposals")));
                var legacyScene = await hall.ImportAndActivateAsync(legacy, "hall-010-before-p05.zip");
                var legacyActor = (await hall.Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{legacyScene}"))!.Instances.Single(x => x.Name == "Hall actor");
                Assert.Empty((await hall.Client.GetFromJsonAsync<ScenePerformanceProposalSummary[]>(
                    $"/api/scenes/{legacyScene}/instances/{legacyActor.Id}/performance/proposals"))!);
                Assert.Equal(1, (await hall.Client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{legacyScene}/instances/{legacyActor.Id}/performance"))!.Revision);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task AnOldDatabaseUpgradesWithABackupAndKeepsItsPerformances()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p05-upgrade", Guid.NewGuid().ToString("N"));
        try
        {
            Guid sceneId;
            string savedHash;
            using (var hall = await Hall.CreateAsync(dataRoot))
            {
                sceneId = hall.SceneId;
                var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);
                savedHash = (await hall.SaveAsync(Move(first.Payload, "Knock", 50), 1)).PayloadHash!;
            }

            // The database as it was before proposals: no table, and the migration not yet run.
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-performance-proposals-v37';
                    DROP TABLE "ScenePerformanceProposals";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var hall = await Hall.OpenAsync(dataRoot, sceneId))
            {
                var backups = Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-performance-proposals-v37-*.db");
                Assert.Single(backups);
                Assert.True(File.Exists(backups[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={backups[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var tables = copy.CreateCommand();
                    tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ScenePerformanceProposals'""";
                    Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                    await using var revisions = copy.CreateCommand();
                    revisions.CommandText = """SELECT COUNT(*) FROM "ScenePerformanceRevisions" """;
                    Assert.Equal(2L, (long)(await revisions.ExecuteScalarAsync() ?? 0L));
                }

                // The performance is as it was, and proposals work on it.
                var reopened = await hall.PerformanceAsync();
                Assert.Equal((2, savedHash), (reopened.Revision, reopened.PayloadHash));
                Assert.Empty(await hall.ProposalsAsync());
                var staged = await hall.StageAsync(Move(reopened.Payload, "Release", 62), 40, 64);
                Assert.Equal(3, (await hall.ApplyAsync(staged.Id)).AppliedRevision);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public async Task TheMcpServerReadsAndStagesButCannotApply()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()) with { Locks = new PerformanceLocksV1(false, true, false, false, false) }, 0);

        // Exactly one read and one stage for performances, and nothing that applies or rejects.
        var tools = (await hall.McpAsync("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        Assert.Equal(McpTools, tools.Select(x => x.GetProperty("name").GetString()).Order());
        // Of the character tools only two write: a motion waiting for review, and a suggestion waiting to be tried.
        Assert.Equal(WritingCharacterTools, tools.Where(x => x.GetProperty("name").GetString()!.Contains("character", StringComparison.Ordinal)
            && !x.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()).Select(x => x.GetProperty("name").GetString()).Order());
        var read = tools.Single(x => x.GetProperty("name").GetString() == "get_performance_context").GetProperty("annotations");
        Assert.True(read.GetProperty("readOnlyHint").GetBoolean());
        var propose = tools.Single(x => x.GetProperty("name").GetString() == "propose_performance_change");
        var hints = propose.GetProperty("annotations");
        Assert.Equal((false, false, false), (hints.GetProperty("readOnlyHint").GetBoolean(), hints.GetProperty("destructiveHint").GetBoolean(), hints.GetProperty("idempotentHint").GetBoolean()));
        output.WriteLine(propose.GetProperty("inputSchema").GetRawText());

        var context = await hall.McpCallAsync("get_performance_context", new { sceneId = hall.SceneId, instanceId = hall.Actor, rangeStart = 40, rangeEnd = 64 });
        Assert.True(context.GetProperty("ok").GetBoolean(), context.GetRawText());
        var data = context.GetProperty("data");
        Assert.Equal(first.PayloadHash, data.GetProperty("stateToken").GetString());
        Assert.Equal(1, data.GetProperty("performance").GetProperty("revision").GetInt32());
        Assert.Equal("prop anchors", Assert.Single(data.GetProperty("performance").GetProperty("lockedNames").EnumerateArray()).GetString());
        Assert.Equal(40, data.GetProperty("range").GetProperty("start").GetInt32());
        Assert.Equal("Door", data.GetProperty("performance").GetProperty("contacts")[0].GetProperty("propName").GetString());

        var staged = await hall.McpCallAsync("propose_performance_change", new
        {
            sceneId = hall.SceneId, instanceId = hall.Actor, expectedSceneVersion = first.SceneVersion, expectedRevision = 1,
            observedStateToken = data.GetProperty("stateToken").GetString(), rangeStart = 40, rangeEnd = 64,
            rationale = "Let the knock land two frames later.", idempotencyKey = Guid.NewGuid().ToString("N"),
            beats = new[] { new { id = "knock", frame = 50 } },
        });
        Assert.True(staged.GetProperty("ok").GetBoolean(), staged.GetRawText());
        Assert.Equal("performance_proposal_staged", staged.GetProperty("code").GetString());
        var proposal = staged.GetProperty("data");
        Assert.Equal(("mcp", "Pending"), (proposal.GetProperty("origin").GetString(), proposal.GetProperty("state").GetString()));
        Assert.Equal("prop anchors", Assert.Single(proposal.GetProperty("diff").GetProperty("preservedLocks").EnumerateArray()).GetString());
        // Staging through MCP wrote no revision; the artist's apply does.
        Assert.Equal(1, await hall.RevisionRowsAsync());
        Assert.Equal(1, (await hall.PerformanceAsync()).Revision);
        var listed = Assert.Single(await hall.ProposalsAsync());
        Assert.Equal(("mcp", "Pending"), (listed.Origin, listed.State));

        // The locked anchor cannot move, and the read is refused once it is stale.
        var anchored = await hall.McpCallAsync("propose_performance_change", new
        {
            sceneId = hall.SceneId, instanceId = hall.Actor, expectedSceneVersion = first.SceneVersion, expectedRevision = 1,
            observedStateToken = first.PayloadHash, rangeStart = 40, rangeEnd = 64, rationale = "", idempotencyKey = Guid.NewGuid().ToString("N"),
            contacts = new[] { new { id = "handle", localTarget = new[] { -0.3, 1.0, 0.03 } } },
        });
        Assert.Equal(("locked", false), (anchored.GetProperty("code").GetString(), anchored.GetProperty("ok").GetBoolean()));
        await hall.ApplyAsync(listed.Id);
        var stale = await hall.McpCallAsync("propose_performance_change", new
        {
            sceneId = hall.SceneId, instanceId = hall.Actor, expectedSceneVersion = first.SceneVersion, expectedRevision = 1,
            observedStateToken = first.PayloadHash, rangeStart = 40, rangeEnd = 64, rationale = "", idempotencyKey = Guid.NewGuid().ToString("N"),
            beats = new[] { new { id = "release", frame = 62 } },
        });
        Assert.Equal(("stale_context", true), (stale.GetProperty("code").GetString(), stale.GetProperty("retryable").GetBoolean()));
        Assert.Equal(2, await hall.RevisionRowsAsync());
        Assert.Single(await hall.ProposalsAsync());
    }

    [Fact]
    public async Task TheBrowserRouteStagesABoundedChangeSetAndRefusesAnythingElse()
    {
        using var hall = await Hall.CreateAsync();
        var first = await hall.SaveAsync(hall.HallPayload(await hall.PerformanceAsync()), 0);

        var context = await hall.Client.GetFromJsonAsync<JsonElement>(
            $"/api/webmcp/director/performance-context?sceneId={hall.SceneId}&instanceId={hall.Actor}&rangeStart=40&rangeEnd=64&time=2");
        Assert.True(context.GetProperty("ok").GetBoolean(), context.GetRawText());
        Assert.Equal(2, context.GetProperty("data").GetProperty("view").GetProperty("time").GetDouble());
        var badRange = await hall.Client.GetFromJsonAsync<JsonElement>(
            $"/api/webmcp/director/performance-context?sceneId={hall.SceneId}&instanceId={hall.Actor}&rangeStart=40&rangeEnd=121");
        Assert.Equal("invalid_range", badRange.GetProperty("code").GetString());
        var notAnActor = await hall.Client.GetFromJsonAsync<JsonElement>(
            $"/api/webmcp/director/performance-context?sceneId={hall.SceneId}&instanceId={hall.Door}");
        Assert.Equal("needs_clip", notAnActor.GetProperty("code").GetString());

        // A left hand on the door, added inside the range, holds the revision the scene holds.
        var added = await hall.ProposeAsync(null, range: (40, 64), contacts: [new PerformanceContactChangeV1("steady", "LeftHand", hall.Door, [0.3, 1.1, 0.03], 50, 58, 12)]);
        Assert.True(added.GetProperty("ok").GetBoolean(), added.GetRawText());
        var proposal = added.GetProperty("data");
        Assert.Equal("webmcp", proposal.GetProperty("origin").GetString());
        var contact = proposal.GetProperty("payload").GetProperty("contacts").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "steady");
        Assert.Equal(JsonValueKind.Null, contact.GetProperty("propAssetId").ValueKind);
        Assert.Equal("Added", Assert.Single(proposal.GetProperty("diff").GetProperty("contacts").EnumerateArray()).GetProperty("change").GetString());

        // A field outside the closed schema is refused before anything is read.
        using (var unknown = await hall.Client.PostAsJsonAsync("/api/webmcp/performance-proposals", new
        {
            sceneId = hall.SceneId, instanceId = hall.Actor, expectedSceneVersion = first.SceneVersion, expectedRevision = 1,
            observedStateToken = first.PayloadHash, rangeStart = 40, rangeEnd = 64, rationale = "", idempotencyKey = Guid.NewGuid().ToString("N"),
            beats = new[] { new { id = "knock", frame = 50 } }, locks = new { timing = true },
        }))
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        // Nothing named, an unknown beat, a beat named twice.
        Assert.Equal("invalid_proposal", (await hall.ProposeAsync(null, range: (40, 64))).GetProperty("code").GetString());
        Assert.Equal("invalid_proposal", (await hall.ProposeAsync(new PerformanceBeatChangeV1("nope", Remove: true), range: (40, 64))).GetProperty("code").GetString());
        Assert.Equal("invalid_proposal", (await hall.ProposeAsync(null, range: (40, 64), beats: [new("knock", Frame: 50), new("knock", Frame: 51)])).GetProperty("code").GetString());
        Assert.Single(await hall.ProposalsAsync());
        Assert.Equal(1, await hall.RevisionRowsAsync());
    }

    private static ScenePerformancePayloadV1 Move(ScenePerformancePayloadV1 payload, string beat, int frame) =>
        payload with { Events = [.. payload.Events.Select(x => x.Name == beat ? x with { Frame = frame } : x)] };

    private sealed class Hall : IDisposable
    {
        private readonly StudioApiFactory factory;
        private static readonly string[] StudioSections = ["shots", "references", "comments", "jobs"];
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

        public async Task<SceneSummary> SceneAsync() => (await Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{SceneId}"))!;

        public async Task<ScenePerformanceSummary> PerformanceAsync()
        {
            using var response = await Client.GetAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task<ScenePerformanceSummary> SaveAsync(ScenePerformancePayloadV1 payload, int expectedRevision, int? expectedSceneVersion = null)
        {
            using var response = await Client.PutAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance", new SaveScenePerformanceRequest(
                expectedSceneVersion ?? (await SceneAsync()).Version, expectedRevision, Guid.NewGuid().ToString("N"), payload));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task<ScenePerformanceSummary> UndoAsync(int expectedRevision)
        {
            using var response = await Client.PostAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance/undo",
                new UndoScenePerformanceRequest((await SceneAsync()).Version, expectedRevision, Guid.NewGuid().ToString("N")));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        /// <summary>Stages by hand, bound to the performance as it reads now unless told otherwise.</summary>
        public async Task<HttpResponseMessage> TryStageAsync(ScenePerformancePayloadV1 payload, int start, int end,
            string rationale = "Tighten the knock.", ScenePerformanceSummary? basedOn = null, string? key = null)
        {
            var current = basedOn ?? await PerformanceAsync();
            return await Client.PostAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance/proposals",
                new StagePerformanceProposalRequest(current.SceneVersion, current.Revision, current.PayloadHash!, start, end, rationale,
                    key ?? Guid.NewGuid().ToString("N"), payload));
        }

        public async Task<ScenePerformanceProposalSummary> StageAsync(ScenePerformancePayloadV1 payload, int start, int end,
            string rationale = "Tighten the knock.", string? key = null)
        {
            using var response = await TryStageAsync(payload, start, end, rationale, key: key);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceProposalSummary>())!;
        }

        public async Task<string> StageRefusedAsync(ScenePerformancePayloadV1 payload, int start, int end, string because, string rationale = "")
        {
            using var response = await TryStageAsync(payload, start, end, rationale);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
            Assert.Contains(because, body);
            return body;
        }

        /// <summary>Stages an agent's change set through the browser route, bound to the performance as it reads now unless told otherwise.</summary>
        public async Task<JsonElement> ProposeAsync(PerformanceBeatChangeV1? beat, (int Start, int End) range,
            ScenePerformanceSummary? basedOn = null, PerformanceBeatChangeV1[]? beats = null, PerformanceContactChangeV1[]? contacts = null)
        {
            var current = basedOn ?? await PerformanceAsync();
            using var response = await Client.PostAsJsonAsync("/api/webmcp/performance-proposals", new ProposePerformanceChangeRequest(
                SceneId, Actor, current.SceneVersion, current.Revision, current.PayloadHash!, range.Start, range.End, "An agent's idea.",
                Guid.NewGuid().ToString("N"), beats ?? (beat is null ? null : [beat]), contacts));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>())!;
        }

        public async Task<ScenePerformanceProposalSummary[]> ProposalsAsync() =>
            (await Client.GetFromJsonAsync<ScenePerformanceProposalSummary[]>($"/api/scenes/{SceneId}/instances/{Actor}/performance/proposals"))!;

        public Task<HttpResponseMessage> TryApplyAsync(Guid proposalId) => Client.PostAsync($"/api/performance-proposals/{proposalId}/apply", null);

        public async Task<ScenePerformanceProposalSummary> ApplyAsync(Guid proposalId)
        {
            using var response = await TryApplyAsync(proposalId);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceProposalSummary>())!;
        }

        public Task<HttpResponseMessage> TryRejectAsync(Guid proposalId) => Client.PostAsync($"/api/performance-proposals/{proposalId}/reject", null);

        public async Task<ScenePerformanceProposalSummary> RejectAsync(Guid proposalId)
        {
            using var response = await TryRejectAsync(proposalId);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceProposalSummary>())!;
        }

        public static SaveSceneInstanceRequest[] With(SceneSummary scene, Guid id, Func<SaveSceneInstanceRequest, SaveSceneInstanceRequest> change) =>
            [.. scene.Instances.Select(x => x.Id == id ? change(Request(x)) : Request(x))];

        public async Task<SceneSummary> SaveSceneAsync(SaveSceneInstanceRequest[] instances, object? camera)
        {
            var version = (await SceneAsync()).Version;
            using var response = await Client.PutAsJsonAsync($"/api/scenes/{SceneId}", new
            {
                expectedVersion = version, name = "HALL-010", camera = camera ?? DefaultCamera,
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances,
            });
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

        /// <summary>
        /// One JSON-RPC call to the server MCP endpoint, as a host would make it
        /// over streamable HTTP. A test client, not an actual host.
        /// </summary>
        public async Task<JsonElement> McpAsync(string method, object parameters)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }),
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            using var response = await Client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
            var json = body.TrimStart().StartsWith('{')
                ? body
                : string.Concat(body.Split('\n').Where(line => line.StartsWith("data:", StringComparison.Ordinal)).Select(line => line[5..].Trim()));
            using var document = JsonDocument.Parse(json);
            Assert.False(document.RootElement.TryGetProperty("error", out var error), error.ToString());
            return document.RootElement.GetProperty("result").Clone();
        }

        /// <summary>Calls one MCP tool and returns the envelope it answered with.</summary>
        public async Task<JsonElement> McpCallAsync(string tool, object arguments)
        {
            var result = await McpAsync("tools/call", new { name = tool, arguments });
            if (result.TryGetProperty("structuredContent", out var structured) && structured.ValueKind == JsonValueKind.Object)
                return structured.Clone();
            using var text = JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!);
            return text.RootElement.Clone();
        }

        /// <summary>Every shot, its approvals and takes, the references, notes and jobs, without the server clock.</summary>
        public async Task<string> WorkAsync()
        {
            var studio = await Client.GetFromJsonAsync<JsonElement>("/api/studio");
            return string.Join("\n", StudioSections.Select(name => studio.GetProperty(name).GetRawText()));
        }

        public async Task<int> RevisionRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().ScenePerformanceRevisions.IgnoreQueryFilters().CountAsync();
        }

        public async Task<int> ProposalRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().ScenePerformanceProposals.IgnoreQueryFilters().CountAsync();
        }

        public async Task<string> StoredStateAsync(Guid proposalId)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().ScenePerformanceProposals.IgnoreQueryFilters()
                .Where(x => x.Id == proposalId).Select(x => x.State).SingleAsync();
        }

        /// <summary>Puts an applied proposal back to pending, as if its apply wrote the revision but the answer was lost.</summary>
        public async Task ForgetDecisionAsync(Guid proposalId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var row = await db.ScenePerformanceProposals.IgnoreQueryFilters().SingleAsync(x => x.Id == proposalId);
            (row.State, row.AppliedRevision, row.DecidedAt) = ("Pending", null, null);
            await db.SaveChangesAsync();
        }

        public async Task<int> JobRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().CountAsync();
        }

        /// <summary>Every audit event type in the order written.</summary>
        public async Task<string[]> AuditTypesAsync()
        {
            using var scope = Services.CreateScope();
            var rows = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().AuditEvents.AsNoTracking()
                .Select(x => new { x.Type, x.CreatedAt, x.Id }).ToArrayAsync();
            return [.. rows.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => x.Type)];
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
