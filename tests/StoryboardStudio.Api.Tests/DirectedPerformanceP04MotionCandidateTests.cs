using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P04 · motion candidates: a cleared library of nine actions, a checked plan
/// of spans around one held contact, and one owned compiler attempt per
/// request, validated, imported once, reviewed once and put in the
/// performance only when the artist says so. The compiler is a controlled
/// double that answers the two stages the way the real one's contract says;
/// the opt-in real-compiler check lives in DirectedPerformanceP04RealCompilerTests.
/// </summary>
public sealed class DirectedPerformanceP04MotionCandidateTests
{
    private static readonly MotionPlanSpanRequest[] TwoSpans = [new("approach", 0, 30), new("reach", 27, 75)];
    private static readonly string[] MotionCandidateSchema =
        ["IX_MotionCandidates_ProjectId_IdempotencyKey", "IX_MotionCandidates_SceneId_InstanceId_Number", "IX_MotionCandidates_State", "MotionCandidates"];

    [Fact]
    public async Task TheLibraryShowsWhatEachActionCoversAndWhyTheOthersAreUnavailable()
    {
        using var bench = await Bench.CreateAsync();
        var overview = await bench.OverviewAsync();
        Assert.True(overview.Compiler.Available, overview.Compiler.Unavailable);
        Assert.Equal(["idle", "approach", "stop", "look", "reach", "grip", "release", "step-back", "pivot"], overview.Actions.Select(x => x.Id));
        var pivot = overview.Actions.Single(x => x.Id == "pivot");
        Assert.False(pivot.Available);
        Assert.Equal("No cleared library covers Pivot.", pivot.Unavailable);
        var reach = overview.Actions.Single(x => x.Id == "reach");
        Assert.Equal(("Anchor", true), (reach.TargetKind, reach.Available));
        var source = Assert.Single(reach.Sources);
        Assert.Equal(("fixture", "Arm raise", 0d, 2d, "both", "both"), (source.LibraryId, source.Clip, source.SourceIn, source.SourceOut, source.EntryFoot, source.ExitFoot));
        Assert.Equal(["grip", "knock", "release"], source.DeclaredEvents.Select(x => x.Name));
        var approach = overview.Actions.Single(x => x.Id == "approach").Sources.Single();
        Assert.Equal(("right", "left", 80d), (approach.EntryFoot, approach.ExitFoot, approach.DeclaredSpeedCmPerSecond));
        var library = Assert.Single(overview.Libraries);
        Assert.Equal(("Fixture motions", "CC0-1.0", 30, true), (library.Name, library.LicenseId, library.SampleRate, library.Available));
        Assert.Equal(12, overview.MaxOverlapFrames);
        // Nothing the browser is told carries a path.
        var json = JsonSerializer.Serialize(overview);
        Assert.DoesNotContain(bench.LibraryDirectory.Replace("\\", "\\\\"), json);
        Assert.DoesNotContain(".glb", json);
        Assert.DoesNotContain("LICENSE", json);

        // A library whose bytes are not the ones cleared is not offered.
        using (var changed = await Bench.CreateAsync(librarySha: new string('0', 64)))
        {
            var view = await changed.OverviewAsync();
            Assert.False(view.Libraries.Single().Available);
            Assert.Contains("has changed since it was cleared", view.Libraries.Single().Problems.Single());
            var unavailable = view.Actions.Single(x => x.Id == "reach");
            Assert.False(unavailable.Available);
            Assert.StartsWith("Every library that covers Reach is unavailable", unavailable.Unavailable);
            using var refused = await changed.TryCreateAsync(TwoSpans);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("has changed since it was cleared", await refused.Content.ReadAsStringAsync());
            Assert.Equal(0, await changed.AttemptRowsAsync());
        }
        // So is one whose licence evidence changed or went missing.
        using (var unlicensed = await Bench.CreateAsync(licenseSha: new string('1', 64)))
            Assert.Contains("licence evidence has changed", (await unlicensed.OverviewAsync()).Libraries.Single().Problems.Single());

        // A compiler without the stages, or one that cannot read the request, is unavailable, and nothing is queued.
        var missingStage = new MotionCompiler { Capabilities = MotionCompiler.Ready() with { Stages = [MotionCompiler.Stage("animation-recipe", MotionCompiler.RecipeSchema)] } };
        using (var old = await Bench.CreateAsync(compiler: missingStage))
        {
            var view = await old.OverviewAsync();
            Assert.Equal((false, "This compiler has no interaction-candidate stage. Update it to make motion candidates."), (view.Compiler.Available, view.Compiler.Unavailable));
            using var refused = await old.TryCreateAsync(TwoSpans);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
            Assert.Contains("no interaction-candidate stage", await refused.Content.ReadAsStringAsync());
            Assert.Equal(0, await old.AttemptRowsAsync());
            Assert.Empty(missingStage.Calls);
            Assert.False(Directory.Exists(Path.Combine(old.DataRoot, "motion-candidates")) && Directory.EnumerateFileSystemEntries(Path.Combine(old.DataRoot, "motion-candidates")).Any());
        }
        var unreadable = new MotionCompiler { Capabilities = MotionCompiler.Ready() with
        {
            Stages = [MotionCompiler.Stage("animation-recipe", MotionCompiler.RecipeSchema), MotionCompiler.Stage("interaction-candidate", "reference-asset-compiler.interaction-request.v2")],
        } };
        using (var newer = await Bench.CreateAsync(compiler: unreadable))
            Assert.Contains("does not read reference-asset-compiler.interaction-request.v1", (await newer.OverviewAsync()).Compiler.Unavailable);
        var uncommissioned = new MotionCompiler { Capabilities = MotionCompiler.Ready() with { Commissioned = false } };
        using (var off = await Bench.CreateAsync(compiler: uncommissioned))
            Assert.Contains("not commissioned", (await off.OverviewAsync()).Compiler.Unavailable);
        using (var none = await Bench.CreateAsync(configureLibrary: false))
        {
            var view = await none.OverviewAsync();
            Assert.Equal("No cleared motion library is configured on this workstation.", view.Compiler.Unavailable);
            Assert.Empty(view.Libraries);
            Assert.All(view.Actions, action => Assert.False(action.Available));
        }
    }

    [Fact]
    public async Task APlanIsRefusedByThePairThatBreaksItAndAGoodOneSaysHowItHandsOver()
    {
        using var bench = await Bench.CreateAsync();
        var good = await bench.CheckAsync(TwoSpans);
        Assert.True(good.Ok, string.Join(" ", good.Problems));
        Assert.Equal(2, good.ContactSpan);
        var transition = Assert.Single(good.Transitions);
        Assert.Equal((1, 2, 3, true), (transition.From, transition.To, transition.OverlapFrames, transition.Ok));
        Assert.Equal("Approach hands over to Reach over 3 frames, on the left foot (declared, not measured).", transition.Verdict);
        Assert.Equal([false, true], good.Spans.Select(x => x.Compiled));
        Assert.Contains(MotionCandidateCatalog.AssemblyNote, good.Notes);
        Assert.Contains("Rear foot plant at frame 82 is outside the plan.", good.Notes);

        // The feet do not meet: Approach leaves on the left, Step back starts on the right.
        await bench.RefusedAsync([new("approach", 0, 30), new("step-back", 27, 75)],
            "Spans 1 and 2 (Approach → Step back): Approach ends on the left foot but Step back starts on the right.");
        // A gap, a touch with nothing to blend, and an overlap too long to be a transition.
        await bench.RefusedAsync([new("approach", 0, 24), new("reach", 27, 75)],
            "Spans 1 and 2 (Approach → Reach): Frames 24–27 have no motion between Approach and Reach.");
        await bench.RefusedAsync([new("approach", 0, 27), new("reach", 27, 75)], "ends exactly where Reach starts");
        await bench.RefusedAsync([new("approach", 0, 45), new("reach", 27, 75)], "overlap by 18 frames; a transition blends at most 12");
        // A held hand is never blended across a transition.
        await bench.RefusedAsync([new("approach", 0, 44), new("reach", 40, 88)],
            "The right hand's hold on Door (frames 42–60) crosses the blend between Approach and Reach (frames 40–44).");
        await bench.RefusedAsync([new("reach", 0, 48), new("release", 45, 93)],
            "The right hand's hold on Door (frames 42–60) crosses the blend between Reach and Release.");
        // The contact must sit in a span that aims at an anchor, and inside the source.
        await bench.RefusedAsync([new("approach", 30, 78)], "Approach does not aim at an anchor.");
        await bench.RefusedAsync([new("reach", 27, 120)], "covers 2 s of it");
        // An action no library covers, and a span list out of order.
        await bench.RefusedAsync([new("pivot", 0, 30), new("reach", 27, 75)], "Pivot has no source in Fixture motions.");
        await bench.RefusedAsync([new("reach", 27, 75), new("approach", 0, 30)], "Spans must be listed in the order they start.");
        await bench.RefusedAsync([], "A plan has one to 4 spans.");

        // Events keep their order: a knock before the grip is the other order from the clip's.
        var performance = await bench.PerformanceAsync();
        await bench.SavePerformanceAsync(performance.Payload with
        {
            Events = [.. performance.Payload.Events.Select(x => x.Id == "knock" ? x with { Frame = 40 } : x)],
        }, performance.Revision);
        await bench.RefusedAsync(TwoSpans, "Reach: Knock comes before Grip in the performance, but after it in Arm raise.");

        // Asking for an attempt with a refused plan writes nothing and runs nothing.
        using (var refused = await bench.TryCreateAsync(TwoSpans))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("Knock comes before Grip", await refused.Content.ReadAsStringAsync());
        }
        Assert.Equal(0, await bench.AttemptRowsAsync());
        Assert.Empty(bench.Compiler.Calls);
    }

    [Fact]
    public async Task AnAttemptIsBuiltFromIdsAndItsAnchorMatchesP03sHall010()
    {
        // HALL-010 as P03 measured it, moved and turned: the actor at (1, 0, 2)
        // facing +X, the door turned with it. Converted once, the handle is
        // P03's (14.2, 54.3, 127.59) cm and the door faces the actor, (0, -1, 0).
        using var bench = await Bench.CreateAsync(layout: Layout.P03, rig: "ual1-rigify");
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.Equal("Completed", attempt.State);

        var recipe = bench.Compiler.Requests.Single(x => x.Stage == "animation-recipe").Request;
        Assert.Equal(MotionCandidateRequests.RecipeRequestSchema, (string?)recipe["schema"]);
        Assert.Equal(bench.LibraryPath, (string?)recipe["library"]!["path"]);
        Assert.Equal(bench.LibrarySha, (string?)recipe["library"]!["sha256"]);
        Assert.Equal(("CC0-1.0", bench.LicensePath, bench.LicenseSha),
            ((string?)recipe["license"]!["id"], (string?)recipe["license"]!["evidence"]!["path"], (string?)recipe["license"]!["evidence"]!["sha256"]));
        Assert.Equal("""["Arm raise"]""", recipe["clips"]!.ToJsonString());
        Assert.Equal("""{"numerator":30,"denominator":1}""", recipe["rate"]!.ToJsonString());
        Assert.Equal("""{"Arm raise":[{"name":"grip","source_s":0.625},{"name":"knock","source_s":0.875},{"name":"release","source_s":1.375}]}""",
            recipe["events"]!.ToJsonString());

        var request = bench.Compiler.Requests.Single(x => x.Stage == "interaction-candidate").Request;
        Assert.Equal(["schema", "request_id", "recipe", "clip", "effector", "anchor", "contact", "events", "placement", "tolerances"],
            request.Select(x => x.Key));
        Assert.Equal(MotionCandidateRequests.InteractionRequestSchema, (string?)request["schema"]);
        Assert.Equal("""{"name":"left_palm","chain":["DEF-upper_arm.L","DEF-forearm.L","DEF-hand.L"],"offset_cm":[-0.02,-6.08,0.26]}""",
            request["effector"]!.ToJsonString());
        Assert.Equal("""{"id":"door.handle","surface_normal":[0,-1,0],"calibration":{"method":"explicit","position_cm":[14.2,54.3,127.59]}}""",
            request["anchor"]!.ToJsonString());
        Assert.Equal("""{"opens":"grip","closes":"release","blend_s":0.1}""", request["contact"]!.ToJsonString());
        Assert.Equal("""[{"name":"grip","source_s":0.625},{"name":"knock","source_s":0.875},{"name":"release","source_s":1.375}]""",
            request["events"]!.ToJsonString());
        Assert.Equal("""{"rate":{"numerator":24,"denominator":1},"clip_start_frame":27}""", request["placement"]!.ToJsonString());
        Assert.Equal("""{"drift_mm":10,"penetration_mm":5}""", request["tolerances"]!.ToJsonString());
        // The recipe it is bound to is the one the first stage wrote, by hash.
        var recipeFile = (string)request["recipe"]!["path"]!;
        Assert.Equal(Sha(File.ReadAllBytes(recipeFile)), (string?)request["recipe"]!["sha256"]);
        Assert.StartsWith(Path.Combine(bench.DataRoot, "motion-candidates", attempt.Id.ToString("N")), recipeFile);

        Assert.Equal([14.2, 54.3, 127.59], attempt.Inputs.AnchorCm);
        Assert.Equal([0d, -1, 0], attempt.Inputs.SurfaceNormal);
        Assert.Equal(("LeftHand", "left_palm", 27, 24, 30), (attempt.Inputs.Effector, attempt.Inputs.EffectorName, attempt.Inputs.ClipStartFrame, attempt.Inputs.FramesPerSecond, attempt.Inputs.SampleRate));
        // Every beat is accounted for: three placed on their own frames, the plant held by no compiled span.
        Assert.Equal(new (int, double?, bool)[] { (42, 42, true), (48, 48, true), (60, 60, true), (82, null, false) },
            attempt.Events.Select(x => (x.Frame, x.OutputFrame, x.Covered)));
        Assert.Contains("this build does not assemble spans", attempt.Events.Last().Note);

        // The browser is told ids and numbers, never a path.
        foreach (var body in new[]
                 {
                     await bench.Client.GetStringAsync($"/api/motion-candidates/{attempt.Id}"),
                     await bench.Client.GetStringAsync($"/api/scenes/{bench.SceneId}/instances/{bench.Actor}/motion-candidates"),
                     await bench.Client.GetStringAsync("/api/motion-library"),
                 })
        {
            Assert.DoesNotContain(bench.DataRoot.Replace("\\", "\\\\"), body);
            Assert.DoesNotContain(bench.LibraryDirectory.Replace("\\", "\\\\"), body);
            Assert.DoesNotContain("recipe-request.json", body);
            Assert.DoesNotContain(":\\\\", body);
        }
    }

    [Fact]
    public async Task TheAttemptIsOwnedBeforeTheCompilerStartsAndOneKeyIsOneAttempt()
    {
        using var bench = await Bench.CreateAsync();
        var seen = new List<(string Stage, string State, string RequestId, string? Stored)>();
        bench.Compiler.BeforeRun = async (stage, request) =>
        {
            // Read in a fresh unit of work, as a restart would: the attempt, its
            // request id and its state are already on disk when a stage starts.
            using var scope = bench.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var id = (string)request["request_id"]!;
            var row = await db.MotionCandidates.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(x => x.RecipeRequestId == id || x.InteractionRequestId == id);
            seen.Add((stage, row.State, id, stage == "animation-recipe" ? row.RecipeRequestId : row.InteractionRequestId));
        };
        var key = Guid.NewGuid().ToString("N");
        var first = await bench.CreateAsync(TwoSpans, key);
        Assert.Equal(1, first.Number);
        var done = await bench.WaitAsync(first.Id);
        Assert.Equal("Completed", done.State);
        Assert.Equal(2, seen.Count);
        Assert.All(seen, x => Assert.Equal(("Running", x.RequestId), (x.State, x.Stored)));

        // The same key is the same attempt, run once.
        var again = await bench.CreateAsync(TwoSpans, key);
        Assert.Equal((first.Id, 1), (again.Id, again.Number));
        Assert.Equal(1, await bench.AttemptRowsAsync());
        Assert.Equal(2, bench.Compiler.Calls.Count);
        // The same key for another request is refused.
        using (var other = await bench.TryCreateAsync([new("approach", 0, 31), new("reach", 27, 75)], key))
        {
            Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
            Assert.Contains("already belongs to a different motion candidate", await other.Content.ReadAsStringAsync());
        }
        Assert.Equal(1, await bench.AttemptRowsAsync());
    }

    [Fact]
    public async Task AStaleViewIsRefusedAndAStaleResultIsKeptButNeverUsed()
    {
        using var bench = await Bench.CreateAsync();
        var scene = await bench.SceneAsync();
        using (var oldScene = await bench.TryCreateAsync(TwoSpans, expectedSceneVersion: scene.Version - 1))
        {
            Assert.Equal(HttpStatusCode.Conflict, oldScene.StatusCode);
            Assert.Contains($"This scene is now version {scene.Version}", await oldScene.Content.ReadAsStringAsync());
        }
        using (var oldPerformance = await bench.TryCreateAsync(TwoSpans, expectedRevision: 0))
        {
            Assert.Equal(HttpStatusCode.Conflict, oldPerformance.StatusCode);
            Assert.Contains("This performance is now revision 1", await oldPerformance.Content.ReadAsStringAsync());
        }
        Assert.Equal(0, await bench.AttemptRowsAsync());
        Assert.Empty(bench.Compiler.Calls);

        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.False(attempt.Stale);
        await bench.DecideAsync(attempt.Id, "Approved", "Clean hold.");
        // A note in the performance does not stale it; moving the door does.
        var performance = await bench.PerformanceAsync();
        await bench.SavePerformanceAsync(performance.Payload with { Rationale = "Same beats, a new note." }, performance.Revision);
        Assert.False((await bench.GetAsync(attempt.Id)).Stale);
        await bench.MoveDoorAsync(0.1);
        var stale = await bench.GetAsync(attempt.Id);
        Assert.True(stale.Stale);
        Assert.Equal("since it was made, the object it holds moved or changed.", stale.StaleReason);
        Assert.Equal(("Completed", "Approved"), (stale.State, stale.Decision));
        using (var use = await bench.TryUseAsync(attempt.Id))
        {
            Assert.Equal(HttpStatusCode.Conflict, use.StatusCode);
            Assert.Contains("is stale: since it was made, the object it holds moved or changed.", await use.Content.ReadAsStringAsync());
        }
        Assert.Null((await bench.GetAsync(attempt.Id)).UsedInRevision);
        Assert.Equal(2, (await bench.PerformanceAsync()).Revision);
    }

    public static TheoryData<string, string> Tampered => new()
    {
        { "request id", "it answers request someone-else" },
        { "output hash", "its output hash does not match the candidate file" },
        { "model", "it changed the model, not only the motion" },
        { "bones", "it changed bones outside the effector's chain" },
        { "approved", "it claims a human approved it" },
        { "rate", "it placed grip at another rate than the performance's 24 fps" },
        { "frame", "it put knock on frame 49, not the performance's frame 48" },
        { "skeleton", "it names 16 skeleton bones, not the recipe's 17" },
        { "units", "its units are not UE-local centimetres" },
        { "recipe request id", "The compiler's recipe receipt failed a check: it answers request someone-else" },
        { "recipe rate", "it sampled Arm raise at another rate than the library's 30 fps" },
    };

    [Theory]
    [MemberData(nameof(Tampered))]
    public async Task AReceiptThatDoesNotProveTheRequestIsRefusedAndNothingIsImported(string tamper, string because)
    {
        using var bench = await Bench.CreateAsync();
        var assetsBefore = await bench.AssetCountAsync();
        Action<JsonObject> change = tamper switch
        {
            "request id" => r => r["request_id"] = "someone-else",
            "output hash" => r => r["output"]!["sha256"] = new string('0', 64),
            "model" => r => r["model_comparison"]!["model_preserved"] = false,
            "bones" => r => { r["untouched_bones"]!["only_chain_changed"] = false; r["untouched_bones"]!["other_bones_changed"] = new JsonArray("Head"); },
            "approved" => r => r["human_approved"] = true,
            "rate" => r => { foreach (var e in r["events"]!.AsArray()) e!["output_s"] = (double)e["output_frame"]! / 30; },
            "frame" => r => { r["events"]![1]!["output_frame"] = 49.0; r["events"]![1]!["output_s"] = 49.0 / 24; },
            "skeleton" => r => r["skeleton_bones"] = 16,
            "units" => r => r["units"]!["packet"] = "UE-local metres, Y up",
            _ => _ => { },
        };
        if (tamper.StartsWith("recipe", StringComparison.Ordinal))
            bench.Compiler.TamperRecipe = tamper == "recipe rate"
                ? r => r["clips"]!["Arm raise"]!["rate"]!["numerator"] = 24
                : r => r["request_id"] = "someone-else";
        else bench.Compiler.TamperReceipt = change;

        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.Equal("Failed", attempt.State);
        Assert.Contains(because, attempt.Failure);
        Assert.Null(attempt.ClipAssetId);
        Assert.Null(attempt.Candidate);
        Assert.Equal(assetsBefore, await bench.AssetCountAsync());
        // A failed attempt is not something to approve.
        using var decide = await bench.TryDecideAsync(attempt.Id, "Approved", null);
        Assert.Equal(HttpStatusCode.Conflict, decide.StatusCode);
    }

    [Fact]
    public async Task ARefusalIsKeptInTheCompilersWordsAndACorrectionAnswersIt()
    {
        using var bench = await Bench.CreateAsync();
        // The anchor is nudged out of reach: the compiler refuses, in its own words.
        var first = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        await bench.DecideAsync(first.Id, "Rejected", "The palm lands short of the handle.");
        var far = await bench.WaitAsync((await bench.CorrectAsync(first.Id, [0, 150, 0])).Id);
        Assert.Equal(("Refused", (Guid?)first.Id, 2), (far.State, far.CorrectionOf, far.Number));
        Assert.Equal("anchor door.handle is out of reach of right_hand: unreachable contact at 0.625s; adjust pelvis/target first. "
            + "The shoulder end of the chain is 160.0-170.0 cm from the anchor during the contact; the limb reaches 60.0 cm. "
            + "Move the anchor, the actor or the pose first.", far.Refusal);
        Assert.Null(far.ClipAssetId);
        using (var approve = await bench.TryDecideAsync(far.Id, "Approved", null))
            Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);

        // A refused attempt is corrected too; the correction sends the nudged anchor.
        var near = await bench.WaitAsync((await bench.CorrectAsync(far.Id, [0, 0, -2])).Id);
        Assert.Equal(("Completed", (Guid?)far.Id, 3), (near.State, near.CorrectionOf, near.Number));
        Assert.Equal([0d, 0, -2], near.Inputs.AdjustCm);
        var sent = bench.Compiler.Requests.Where(x => x.Stage == "interaction-candidate").Select(x => x.Request["anchor"]!["calibration"]!["position_cm"]!.ToJsonString()).ToArray();
        Assert.Equal(["[25,83,100]", "[25,233,100]", "[25,83,98]"], sent);
    }

    [Fact]
    public async Task ACorrectionChangesOneLocalThingOnARejectedAttemptOnce()
    {
        using var bench = await Bench.CreateAsync();
        var first = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        // Only a rejected or refused attempt is corrected.
        using (var pending = await bench.TryCorrectAsync(first.Id, [0, 0, -2]))
        {
            Assert.Equal(HttpStatusCode.Conflict, pending.StatusCode);
            Assert.Contains("Attempt 1 is waiting for a decision", await pending.Content.ReadAsStringAsync());
        }
        using (var noNote = await bench.TryDecideAsync(first.Id, "Rejected", " "))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
            Assert.Contains("Say what is wrong when rejecting", await noNote.Content.ReadAsStringAsync());
        }
        var rejected = await bench.DecideAsync(first.Id, "Rejected", "The wrist breaks at the knock.");
        Assert.Equal(("Rejected", "The wrist breaks at the knock."), (rejected.Decision, rejected.DecisionNote));

        using (var nothing = await bench.TryCorrectAsync(first.Id, [0, 0, 0]))
            Assert.Contains("this one changes neither", await nothing.Content.ReadAsStringAsync());
        using (var far = await bench.TryCorrectAsync(first.Id, [0, 0, 250]))
            Assert.Contains("each within 200", await far.Content.ReadAsStringAsync());
        using (var otherPlan = await bench.TryCreateAsync([new("approach", 0, 29), new("reach", 27, 75)], correctionOf: first.Id, adjust: [0, 0, -2]))
            Assert.Contains("A correction keeps attempt 1's contact, library and plan", await otherPlan.Content.ReadAsStringAsync());
        using (var loose = await bench.TryCreateAsync(TwoSpans, adjust: [0, 0, -2]))
            Assert.Contains("belongs to a correction of an earlier attempt", await loose.Content.ReadAsStringAsync());

        var tolerance = await bench.WaitAsync((await bench.CreateAsync(TwoSpans, correctionOf: first.Id, tolerance: 4)).Id);
        Assert.Equal(((Guid?)first.Id, 4d), (tolerance.CorrectionOf, tolerance.Inputs.DriftToleranceMm));
        Assert.Equal("""{"drift_mm":4,"penetration_mm":5}""", bench.Compiler.Requests.Last().Request["tolerances"]!.ToJsonString());
        using (var twice = await bench.TryCorrectAsync(first.Id, [1, 0, 0]))
        {
            Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
            Assert.Contains("Attempt 1 was already corrected by attempt 2", await twice.Content.ReadAsStringAsync());
        }
        Assert.Equal(2, await bench.AttemptRowsAsync());
    }

    [Fact]
    public async Task ADecisionIsFinalAndAnApprovedClipAndReceiptNeverChange()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid attemptId;
            string clipHash, receiptHash;
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot))
            {
                var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
                Assert.Equal(("Completed", "Pending", false), (attempt.State, attempt.Decision, attempt.Adopted));
                Assert.Equal((311.4761408418291, false), (attempt.Baseline!.TangentialDriftMm, attempt.Baseline.Passed));
                Assert.Equal((0.03903417006424723, true), (attempt.Candidate!.TangentialDriftMm, attempt.Candidate.Passed));
                Assert.Equal((true, true, 17), (attempt.OnlyChainChanged, attempt.ModelPreserved, attempt.SkeletonBones));
                Assert.Equal("Arm raise", attempt.ClipName);
                // Approving binds nothing: the scene and the performance are as they were.
                var sceneVersion = (await bench.SceneAsync()).Version;
                var approved = await bench.DecideAsync(attempt.Id, "Approved", "The palm sits on the handle.");
                Assert.Equal(("Approved", "The palm sits on the handle."), (approved.Decision, approved.DecisionNote));
                Assert.Equal(sceneVersion, (await bench.SceneAsync()).Version);
                Assert.Equal(1, (await bench.PerformanceAsync()).Revision);
                Assert.NotEqual(attempt.ClipAssetId, (await bench.SceneAsync()).Instances.Single(x => x.Id == bench.Actor).Clip!.ClipAssetId);

                foreach (var (decision, note) in new[] { ("Approved", "Again."), ("Rejected", "Changed my mind.") })
                {
                    using var change = await bench.TryDecideAsync(attempt.Id, decision, note);
                    Assert.Equal(HttpStatusCode.Conflict, change.StatusCode);
                    Assert.Contains("Attempt 1 was already approved. A decision is final", await change.Content.ReadAsStringAsync());
                }
                // No route rewrites or removes an attempt.
                foreach (var method in new[] { HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
                {
                    using var call = await bench.Client.SendAsync(new HttpRequestMessage(method, $"/api/motion-candidates/{attempt.Id}")
                    {
                        Content = JsonContent.Create(new { decision = "Rejected" }),
                    });
                    Assert.False(call.IsSuccessStatusCode, $"{method} answered {call.StatusCode}");
                }
                (attemptId, clipHash, receiptHash) = (attempt.Id, attempt.ClipContentHash!, attempt.ReceiptSha256!);
                Assert.Equal(clipHash, Sha(await bench.StoredClipAsync(attempt.ClipAssetId!.Value)));
                Assert.Equal(receiptHash, Sha(Encoding.UTF8.GetBytes(await bench.StoredReceiptAsync(attempt.Id))));
            }
            using (var reopened = await Bench.OpenAsync(dataRoot))
            {
                var attempt = await reopened.GetAsync(attemptId);
                Assert.Equal(("Approved", "The palm sits on the handle.", clipHash, receiptHash), (attempt.Decision, attempt.DecisionNote, attempt.ClipContentHash, attempt.ReceiptSha256));
                Assert.Equal(clipHash, Sha(await reopened.StoredClipAsync(attempt.ClipAssetId!.Value)));
                Assert.Equal(receiptHash, Sha(Encoding.UTF8.GetBytes(await reopened.StoredReceiptAsync(attempt.Id))));
                using var change = await reopened.TryDecideAsync(attempt.Id, "Rejected", "After a restart.");
                Assert.Equal(HttpStatusCode.Conflict, change.StatusCode);
                Assert.Empty(reopened.Compiler.Calls);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task ADuplicateDeliveryImportsNothingTwice()
    {
        using var bench = await Bench.CreateAsync();
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        var assets = await bench.AssetCountAsync();
        var row = await bench.RowAsync(attempt.Id);

        // The same delivery again, and the same attempt queued again: nothing changes.
        using (var scope = bench.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IProjectScope>().Bind(row.ProjectId);
            var service = scope.ServiceProvider.GetRequiredService<MotionCandidateService>();
            await service.DeliverAsync(attempt.Id, adopted: false, null, CancellationToken.None);
            await service.RunAsync(attempt.Id, CancellationToken.None);
            await service.ReconcileAsync(attempt.Id, CancellationToken.None);
        }
        bench.Services.GetRequiredService<MotionCandidateSignal>().Enqueue(row.ProjectId, attempt.Id);
        await Task.Delay(300);
        var after = await bench.RowAsync(attempt.Id);
        Assert.Equal((row.Version, row.State, row.ClipAssetId, row.ResultJson, row.ReceiptSha256), (after.Version, after.State, after.ClipAssetId, after.ResultJson, after.ReceiptSha256));
        Assert.Equal(assets, await bench.AssetCountAsync());
        Assert.Equal(2, bench.Compiler.Calls.Count);

        // A second attempt that delivers the very same bytes is the same asset.
        bench.Compiler.CandidateBytes = _ => File.ReadAllBytes(bench.StoredClipPath(attempt.ClipAssetId!.Value));
        await bench.DecideAsync(attempt.Id, "Rejected", "Try the same again.");
        var same = await bench.WaitAsync((await bench.CorrectAsync(attempt.Id, [0, 0, 1])).Id);
        Assert.Equal(("Completed", attempt.ClipAssetId), (same.State, same.ClipAssetId));
        Assert.Equal(assets, await bench.AssetCountAsync());
    }

    [Fact]
    public async Task ARestartAdoptsAFinishedCandidateOnceAndInterruptsTheRestWithoutResubmitting()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid silent;
            // 1 · The compiler is still binding the library when Framewright stops.
            var hanging = new MotionCompiler { HoldBeforeRecipe = new TaskCompletionSource() };
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot, compiler: hanging))
            {
                silent = (await bench.CreateAsync(TwoSpans)).Id;
                await bench.WaitForStateAsync(silent, "Running");
            }
            Guid finished, queued;
            int assetsBefore;
            // 2 · It is interrupted, not resubmitted. Then a second attempt's
            //     compiler finishes its files but Framewright stops before
            //     reading them, with a third attempt still queued behind it.
            var dying = new MotionCompiler { HoldAfterOutputs = new TaskCompletionSource() };
            using (var bench = await Bench.OpenAsync(dataRoot, dying))
            {
                var interrupted = await bench.WaitAsync(silent);
                Assert.Equal("Interrupted", interrupted.State);
                Assert.Contains("no finished candidate was found. Nothing was resubmitted", interrupted.Failure);
                Assert.Empty(dying.Calls);
                assetsBefore = await bench.AssetCountAsync();
                finished = (await bench.CreateAsync(TwoSpans)).Id;
                await Bench.WaitForCallsAsync(dying, 2);
                await bench.WaitForStateAsync(finished, "Running");
                queued = (await bench.CreateAsync(TwoSpans)).Id;
                Assert.Equal("Queued", (await bench.GetAsync(queued)).State);
            }
            // 3 · The finished candidate is adopted by its own request id; the
            //     queued one never reached the compiler and is interrupted.
            var watching = new MotionCompiler();
            using (var bench = await Bench.OpenAsync(dataRoot, watching))
            {
                var adopted = await bench.WaitAsync(finished);
                Assert.Equal(("Completed", true), (adopted.State, adopted.Adopted));
                Assert.Equal("Finished; adopted after a restart.", adopted.Progress);
                Assert.Equal(0.03903417006424723, adopted.Candidate!.TangentialDriftMm);
                var never = await bench.WaitAsync(queued);
                Assert.Equal("Interrupted", never.State);
                Assert.Contains("before the compiler was started. Nothing was sent", never.Failure);
                Assert.Equal(assetsBefore + 1, await bench.AssetCountAsync());
                Assert.Empty(watching.Calls);
            }
            // 4 · Once: another restart changes nothing.
            using (var bench = await Bench.OpenAsync(dataRoot, watching))
            {
                await Task.Delay(300);
                var again = await bench.GetAsync(finished);
                Assert.Equal(("Completed", true), (again.State, again.Adopted));
                Assert.Equal(assetsBefore + 1, await bench.AssetCountAsync());
                Assert.Equal(["Interrupted", "Completed", "Interrupted"], (await bench.ListAsync()).OrderBy(x => x.Number).Select(x => x.State));
                Assert.Empty(watching.Calls);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task AReceiptForAnotherRequestFoundAfterARestartIsNotAdopted()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid attempt;
            var dying = new MotionCompiler
            {
                HoldAfterOutputs = new TaskCompletionSource(),
                TamperReceipt = r => r["request_id"] = "framewright-someone-else-interaction",
            };
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot, compiler: dying))
            {
                attempt = (await bench.CreateAsync(TwoSpans)).Id;
                await Bench.WaitForCallsAsync(dying, 2);
            }
            var watching = new MotionCompiler();
            using (var bench = await Bench.OpenAsync(dataRoot, watching))
            {
                var found = await bench.WaitAsync(attempt);
                Assert.Equal(("Interrupted", false, (Guid?)null), (found.State, found.Adopted, found.ClipAssetId));
                Assert.Contains("it answers another request, so it was not adopted and nothing was resubmitted", found.Failure);
                Assert.Empty(watching.Calls);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task UsingAnApprovedCandidateWritesARevisionThatPlaysItAndItSurvivesARestart()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid attemptId, clipAsset;
            string clipHash;
            int revision;
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot))
            {
                var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
                using (var early = await bench.TryUseAsync(attempt.Id))
                {
                    Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
                    Assert.Contains("is not approved", await early.Content.ReadAsStringAsync());
                }
                await bench.DecideAsync(attempt.Id, "Approved", "Good.");
                var scene = await bench.SceneAsync();
                using (var stale = await bench.TryUseAsync(attempt.Id, expectedRevision: 0))
                {
                    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
                    Assert.Contains("This performance is now revision 1", await stale.Content.ReadAsStringAsync());
                }
                // Timing locked in the performance: the clip binding stays, and nothing is written.
                var performance = await bench.PerformanceAsync();
                var locked = await bench.SavePerformanceAsync(performance.Payload with { Locks = performance.Payload.Locks with { Timing = true } }, 1);
                using (var refused = await bench.TryUseAsync(attempt.Id))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                    Assert.Contains("locks its timing", await refused.Content.ReadAsStringAsync());
                }
                Assert.Equal((scene.Version, 2), ((await bench.SceneAsync()).Version, (await bench.PerformanceAsync()).Revision));
                await bench.SavePerformanceAsync(locked.Payload with { Locks = locked.Payload.Locks with { Timing = false } }, 2);

                var sampleBefore = await bench.Client.GetStringAsync($"/api/scenes/{bench.SceneId}/instances/{bench.Actor}/motion-sample?time=1");
                var key = Guid.NewGuid().ToString("N");
                var used = await bench.UseAsync(attempt.Id, key);
                Assert.Equal(4, used.Performance.Revision);
                Assert.Equal(4, used.Attempt.UsedInRevision);
                var span = Assert.Single(used.Performance.Payload.Spans);
                Assert.Equal((attempt.ClipAssetId!.Value, "Arm raise", 0d, 2d, 0, 120), (span.ClipAssetId, span.ClipName, span.SourceIn, span.SourceOut, span.StartFrame, span.EndFrame));
                Assert.Equal("Motion candidate 1", used.Performance.History[0].Origin);
                Assert.Equal(JsonSerializer.Serialize(performance.Payload.Events), JsonSerializer.Serialize(used.Performance.Payload.Events));
                Assert.Equal(JsonSerializer.Serialize(performance.Payload.Contacts), JsonSerializer.Serialize(used.Performance.Payload.Contacts));
                Assert.Empty(used.Performance.Findings);
                var actor = used.Scene.Instances.Single(x => x.Id == bench.Actor);
                Assert.Equal((attempt.ClipAssetId.Value, "Arm raise", 2d, (int?)2), (actor.Clip!.ClipAssetId, actor.Clip.ClipName, actor.Clip.End, actor.Clip.MotionVersion));
                Assert.Equal(scene.Version + 1, used.Scene.Version);
                // The actor now moves as the approved clip does, not as the step it played before.
                var sampleAfter = await bench.Client.GetStringAsync($"/api/scenes/{bench.SceneId}/instances/{bench.Actor}/motion-sample?time=1");
                Assert.NotEqual(sampleBefore, sampleAfter);

                // The same key is the same use; another use is refused.
                Assert.Equal(4, (await bench.UseAsync(attempt.Id, key)).Performance.Revision);
                using (var twice = await bench.TryUseAsync(attempt.Id))
                {
                    Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
                    Assert.Contains("is already in performance revision 4", await twice.Content.ReadAsStringAsync());
                }
                (attemptId, clipAsset, clipHash, revision) = (attempt.Id, attempt.ClipAssetId.Value, attempt.ClipContentHash!, used.Performance.Revision);
            }
            using (var bench = await Bench.OpenAsync(dataRoot))
            {
                var attempt = await bench.GetAsync(attemptId);
                Assert.Equal(("Approved", (int?)revision, clipHash, false), (attempt.Decision, attempt.UsedInRevision, attempt.ClipContentHash, attempt.Stale));
                var performance = await bench.PerformanceAsync();
                Assert.Equal((revision, clipAsset), (performance.Revision, performance.Payload.Spans[0].ClipAssetId));
                Assert.Equal(clipAsset, (await bench.SceneAsync()).Instances.Single(x => x.Id == bench.Actor).Clip!.ClipAssetId);
                Assert.Equal(clipHash, Sha(await bench.StoredClipAsync(clipAsset)));
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task ADatabaseFromBeforeMotionCandidatesUpgradesWithABackup()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            string performanceHash;
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot))
                performanceHash = (await bench.PerformanceAsync()).PayloadHash!;

            // The database as it was before v36: no table, and the migration not yet run.
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-motion-candidates-v36';
                    DROP TABLE "MotionCandidates";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var bench = await Bench.OpenAsync(dataRoot))
            {
                var backups = Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-motion-candidates-v36-*.db");
                Assert.Single(backups);
                Assert.True(File.Exists(backups[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={backups[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var tables = copy.CreateCommand();
                    tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'MotionCandidates'""";
                    Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                    await using var rows = copy.CreateCommand();
                    rows.CommandText = """SELECT COUNT(*) FROM "ScenePerformanceRevisions" """;
                    Assert.Equal(1L, (long)(await rows.ExecuteScalarAsync() ?? 0L));
                }
                await using (var migrated = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
                {
                    await migrated.OpenAsync();
                    await using var ledger = migrated.CreateCommand();
                    ledger.CommandText = """SELECT COUNT(*) FROM "SchemaMigrations" WHERE "Id" = '20261217-motion-candidates-v36'""";
                    Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
                    // Recording the migration is not the same as running it: the table and its indexes are there.
                    await using var schema = migrated.CreateCommand();
                    schema.CommandText = """SELECT name FROM sqlite_master WHERE tbl_name = 'MotionCandidates' AND name NOT LIKE 'sqlite%'""";
                    var names = new List<string>();
                    await using (var reader = await schema.ExecuteReaderAsync())
                        while (await reader.ReadAsync()) names.Add(reader.GetString(0));
                    Assert.Equal(MotionCandidateSchema, names.Order(StringComparer.Ordinal));
                }
                // The performance is as it was, and a candidate can be made from it.
                Assert.Equal(performanceHash, (await bench.PerformanceAsync()).PayloadHash);
                Assert.Empty(await bench.ListAsync());
                Assert.Equal("Completed", (await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id)).State);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task AttemptsBelongToTheirProject()
    {
        using var bench = await Bench.CreateAsync();
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        var home = (await bench.RowAsync(attempt.Id)).ProjectId;
        var elsewhere = await bench.NewProjectAsync("Elsewhere");
        using (var read = await bench.Client.GetAsync($"/api/motion-candidates/{attempt.Id}"))
            Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        using (var list = await bench.Client.GetAsync($"/api/scenes/{bench.SceneId}/instances/{bench.Actor}/motion-candidates"))
            Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        using (var decide = await bench.TryDecideAsync(attempt.Id, "Approved", null))
            Assert.Equal(HttpStatusCode.NotFound, decide.StatusCode);
        using (var use = await bench.Client.PostAsJsonAsync($"/api/motion-candidates/{attempt.Id}/use", new UseMotionCandidateRequest(1, 1, Guid.NewGuid().ToString("N"))))
            Assert.Equal(HttpStatusCode.NotFound, use.StatusCode);
        using (var create = await bench.TryCreateAsync(TwoSpans, expectedSceneVersion: 1, expectedRevision: 1))
            Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
        using (var scope = bench.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IProjectScope>().Bind(elsewhere);
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            Assert.Equal((0, 1), (await db.MotionCandidates.CountAsync(), await db.MotionCandidates.IgnoreQueryFilters().CountAsync()));
        }
        (await bench.Client.PostAsync($"/api/projects/{home}/activate", null)).EnsureSuccessStatusCode();
        Assert.Equal("Pending", (await bench.GetAsync(attempt.Id)).Decision);

        // Deleting the project removes its attempts with it.
        (await bench.Client.PostAsync($"/api/projects/{elsewhere}/activate", null)).EnsureSuccessStatusCode();
        using (var delete = await bench.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/projects/{home}?acceptRatifiedLoss=true")))
            Assert.True(delete.IsSuccessStatusCode, await delete.Content.ReadAsStringAsync());
        Assert.Equal(0, await bench.AttemptRowsAsync());
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    internal enum Layout { Hall, P03 }

    /// <summary>
    /// HALL-010 for P04: the P02 actor and door with a saved performance
    /// holding the handle, a cleared fixture library, and the compiler double.
    /// </summary>
    internal sealed class Bench : IDisposable
    {
        private readonly StudioApiFactory factory;
        private readonly bool ownsLibrary;
        public HttpClient Client { get; }
        public IServiceProvider Services => factory.Services;
        public MotionCompiler Compiler { get; }
        public string DataRoot => factory.DataRoot;
        public string LibraryDirectory { get; }
        public string LibraryPath => Path.Combine(LibraryDirectory, "fixture-motions.glb");
        public string LicensePath => Path.Combine(LibraryDirectory, "LICENSE.txt");
        public string LibrarySha => Sha(File.ReadAllBytes(LibraryPath));
        public string LicenseSha => Sha(File.ReadAllBytes(LicensePath));
        public Guid SceneId { get; private set; }
        public Guid Actor { get; private set; }
        public Guid Door { get; private set; }

        private Bench(string? dataRoot, MotionCompiler compiler, string libraryDirectory, bool ownsLibrary, IReadOnlyDictionary<string, string?> settings)
        {
            Compiler = compiler;
            LibraryDirectory = libraryDirectory;
            this.ownsLibrary = ownsLibrary;
            factory = new StudioApiFactory(dataRoot ?? NewDataRoot(), deleteDataRoot: dataRoot is null,
                configureServices: services =>
                {
                    services.RemoveAll<ICompilerGateway>();
                    services.AddSingleton<ICompilerGateway>(compiler);
                },
                settings: settings);
            Client = factory.CreateClient();
        }

        public static string NewDataRoot() => Path.Combine(Path.GetTempPath(), "framewright-p04", Guid.NewGuid().ToString("N"));

        public static void Delete(string dataRoot)
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
            var library = Path.Combine(dataRoot + "-library");
            if (Directory.Exists(library)) Directory.Delete(library, recursive: true);
        }

        private static string LibraryFor(string? dataRoot)
        {
            var directory = dataRoot is null
                ? Path.Combine(Path.GetTempPath(), "framewright-p04-library", Guid.NewGuid().ToString("N"))
                : dataRoot + "-library";
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "fixture-motions.glb"), ModelFixtures.ClipArmRaise());
            File.WriteAllText(Path.Combine(directory, "LICENSE.txt"), "Framewright test fixture motions: generated by the repository's own scripts.\n");
            return directory;
        }

        private static Dictionary<string, string?> Settings(string directory, string? librarySha, string? licenseSha, string rig, bool configure)
        {
            var settings = new Dictionary<string, string?>();
            if (!configure) return settings;
            const string p = "Integrations:ReferenceAssetCompiler:MotionLibraries:0:";
            settings[p + "Id"] = "fixture";
            settings[p + "Name"] = "Fixture motions";
            settings[p + "Asset"] = "Framewright test figure";
            settings[p + "Path"] = Path.Combine(directory, "fixture-motions.glb");
            settings[p + "Sha256"] = librarySha ?? Sha(File.ReadAllBytes(Path.Combine(directory, "fixture-motions.glb")));
            settings[p + "LicenseId"] = "CC0-1.0";
            settings[p + "LicenseEvidencePath"] = Path.Combine(directory, "LICENSE.txt");
            settings[p + "LicenseEvidenceSha256"] = licenseSha ?? Sha(File.ReadAllBytes(Path.Combine(directory, "LICENSE.txt")));
            settings[p + "SampleRate"] = "30";
            settings[p + "Rig"] = rig;
            void Action(string id, string clip, double sourceIn, double sourceOut, string entry, string exit, double speed = 0, bool loop = false)
            {
                var a = $"{p}Actions:{id}:";
                settings[a + "Clip"] = clip;
                settings[a + "SourceIn"] = sourceIn.ToString(System.Globalization.CultureInfo.InvariantCulture);
                settings[a + "SourceOut"] = sourceOut.ToString(System.Globalization.CultureInfo.InvariantCulture);
                settings[a + "EntryFoot"] = entry;
                settings[a + "ExitFoot"] = exit;
                settings[a + "SpeedCmPerSecond"] = speed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                settings[a + "Loop"] = loop ? "true" : "false";
            }
            Action("idle", "Arm raise", 0, 0.5, "both", "both", loop: true);
            Action("approach", "Step forward", 0, 2, "right", "left", 80);
            Action("stop", "Step forward", 1.5, 2, "left", "both");
            Action("look", "Arm raise", 0, 1, "both", "both");
            Action("reach", "Arm raise", 0, 2, "both", "both");
            settings[p + "Actions:reach:Events:0:Name"] = "grip";
            settings[p + "Actions:reach:Events:0:SourceSeconds"] = "0.625";
            settings[p + "Actions:reach:Events:1:Name"] = "knock";
            settings[p + "Actions:reach:Events:1:SourceSeconds"] = "0.875";
            settings[p + "Actions:reach:Events:2:Name"] = "release";
            settings[p + "Actions:reach:Events:2:SourceSeconds"] = "1.375";
            Action("grip", "Arm raise", 0.5, 1.5, "both", "both");
            Action("release", "Arm raise", 0, 2, "both", "both");
            Action("step-back", "Step forward", 0, 2, "right", "right", 60);
            return settings;
        }

        public static async Task<Bench> CreateAsync(
            string? dataRoot = null, MotionCompiler? compiler = null, Layout layout = Layout.Hall, string rig = "framewright-figure",
            string? librarySha = null, string? licenseSha = null, bool configureLibrary = true)
        {
            var library = LibraryFor(dataRoot);
            var bench = new Bench(dataRoot, compiler ?? new MotionCompiler(), library, dataRoot is null,
                Settings(library, librarySha, licenseSha, rig, configureLibrary));
            var figure = await bench.ImportModelAsync(ModelFixtures.RiggedFigure(), "rigged-figure.glb");
            var clips = await bench.ImportModelAsync(ModelFixtures.ClipArmRaise(), "clip-arm-raise.glb");
            using var created = await bench.Client.PostAsJsonAsync("/api/scenes", new { name = "HALL-010" });
            created.EnsureSuccessStatusCode();
            bench.SceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
            bench.Actor = Guid.NewGuid();
            bench.Door = Guid.NewGuid();
            var p03 = layout == Layout.P03;
            await bench.SaveSceneAsync([
                new SaveSceneInstanceRequest(bench.Actor, figure, "Hall actor", p03 ? [1, 0, 2] : [0, 0, 0], p03 ? [0, Math.PI / 2, 0] : [0, 0, 0], [1, 1, 1],
                    Clip: new SceneClipBindingSummary(clips, "Step forward", null, 0, 2, 1, 0, false, "Hold")),
                new SaveSceneInstanceRequest(bench.Door, null, "Door", p03 ? [1.5, 0, 1.9] : [0.6, 0, 0.8], p03 ? [0, Math.PI / 2, 0] : [0, 0, 0], [1, 1, 1],
                    Placeholder: new ScenePlaceholderSummary("Box", [0.9, 2.0, 0.05])),
            ]);
            var projection = await bench.PerformanceAsync();
            await bench.SavePerformanceAsync(projection.Payload with
            {
                DurationFrames = 120,
                Spans = [projection.Payload.Spans[0] with { EndFrame = 120 }],
                Events = p03
                    ? [new("grip", "Grip", 42), new("knock", "Knock", 48), new("release", "Release", 60), new("rearFootPlant", "Rear foot plant", 82)]
                    : [new("grip", "Grip", 42), new("knock", "Knock", 48), new("release", "Release", 60), new("plant", "Rear foot plant", 82)],
                Contacts = [p03
                    ? new PerformanceContactV1("handle", "LeftHand", bench.Door, null, [0.042, 1.2759, 0.043], 42, 60, 10)
                    : new PerformanceContactV1("handle", "RightHand", bench.Door, null, [-0.35, 1.0, 0.03], 42, 60, 10)],
                Rationale = "The hand closes on the handle, the knock lands, the hand lets go, one step back.",
            }, 0);
            return bench;
        }

        public static async Task<Bench> OpenAsync(string dataRoot, MotionCompiler? compiler = null)
        {
            var library = dataRoot + "-library";
            var bench = new Bench(dataRoot, compiler ?? new MotionCompiler(), library, false, Settings(library, null, null, "framewright-figure", true));
            var scene = (await bench.Client.GetFromJsonAsync<SceneListItem[]>("/api/scenes"))!.Single(x => x.Name == "HALL-010");
            bench.SceneId = scene.Id;
            var full = await bench.SceneAsync();
            bench.Actor = full.Instances.Single(x => x.Name == "Hall actor").Id;
            bench.Door = full.Instances.Single(x => x.Name == "Door").Id;
            return bench;
        }

        public async Task<MotionLibraryOverview> OverviewAsync() => (await Client.GetFromJsonAsync<MotionLibraryOverview>("/api/motion-library"))!;

        public async Task<MotionPlanVerdict> CheckAsync(MotionPlanSpanRequest[] spans)
        {
            using var response = await Client.PostAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/motion-plan/check",
                new CheckMotionPlanRequest("fixture", "handle", spans));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionPlanVerdict>())!;
        }

        public async Task RefusedAsync(MotionPlanSpanRequest[] spans, string because)
        {
            var verdict = await CheckAsync(spans);
            Assert.False(verdict.Ok);
            Assert.Contains(verdict.Problems, problem => problem.Contains(because, StringComparison.Ordinal));
        }

        public async Task<HttpResponseMessage> TryCreateAsync(
            MotionPlanSpanRequest[] spans, string? key = null, int? expectedSceneVersion = null, int? expectedRevision = null,
            Guid? correctionOf = null, double[]? adjust = null, double? tolerance = null)
        {
            var sceneVersion = expectedSceneVersion ?? (await SceneAsync()).Version;
            var revision = expectedRevision ?? (await PerformanceAsync()).Revision;
            return await Client.PostAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/motion-candidates",
                new CreateMotionCandidateRequest(sceneVersion, revision, "handle", "fixture", spans, key ?? Guid.NewGuid().ToString("N"),
                    correctionOf, adjust, tolerance));
        }

        public async Task<MotionCandidateSummary> CreateAsync(
            MotionPlanSpanRequest[] spans, string? key = null, Guid? correctionOf = null, double[]? adjust = null, double? tolerance = null)
        {
            using var response = await TryCreateAsync(spans, key, correctionOf: correctionOf, adjust: adjust, tolerance: tolerance);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionCandidateSummary>())!;
        }

        public Task<HttpResponseMessage> TryCorrectAsync(Guid attempt, double[] adjust) => TryCreateAsync(TwoSpans, correctionOf: attempt, adjust: adjust);

        public Task<MotionCandidateSummary> CorrectAsync(Guid attempt, double[] adjust) => CreateAsync(TwoSpans, correctionOf: attempt, adjust: adjust);

        public async Task<MotionCandidateSummary> GetAsync(Guid attempt)
        {
            using var response = await Client.GetAsync($"/api/motion-candidates/{attempt}");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionCandidateSummary>())!;
        }

        public async Task<MotionCandidateSummary[]> ListAsync() =>
            (await Client.GetFromJsonAsync<MotionCandidateSummary[]>($"/api/scenes/{SceneId}/instances/{Actor}/motion-candidates"))!;

        /// <summary>Waits until the runner has finished with an attempt, one way or another.</summary>
        public async Task<MotionCandidateSummary> WaitAsync(Guid attempt)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (true)
            {
                var summary = await GetAsync(attempt);
                if (summary.State is not ("Queued" or "Running")) return summary;
                // A minute is far longer than any stand-in stage takes: an attempt still waiting then is a failed expectation.
                if (DateTime.UtcNow > deadline) Assert.Fail($"Attempt {summary.Number} is still {summary.State}: {summary.Progress}");
                await Task.Delay(40);
            }
        }

        public async Task WaitForStateAsync(Guid attempt, string state)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while ((await GetAsync(attempt)).State != state)
            {
                if (DateTime.UtcNow > deadline) Assert.Fail($"Attempt never reached {state}.");
                await Task.Delay(40);
            }
        }

        public static async Task WaitForCallsAsync(MotionCompiler compiler, int calls)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (compiler.Finished < calls)
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException($"The compiler finished {compiler.Finished} stages, not {calls}.");
                await Task.Delay(40);
            }
        }

        public async Task<HttpResponseMessage> TryDecideAsync(Guid attempt, string decision, string? note) =>
            await Client.PostAsJsonAsync($"/api/motion-candidates/{attempt}/decision", new DecideMotionCandidateRequest(decision, note));

        public async Task<MotionCandidateSummary> DecideAsync(Guid attempt, string decision, string? note)
        {
            using var response = await TryDecideAsync(attempt, decision, note);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionCandidateSummary>())!;
        }

        public async Task<HttpResponseMessage> TryUseAsync(Guid attempt, string? key = null, int? expectedRevision = null) =>
            await Client.PostAsJsonAsync($"/api/motion-candidates/{attempt}/use", new UseMotionCandidateRequest(
                (await SceneAsync()).Version, expectedRevision ?? (await PerformanceAsync()).Revision, key ?? Guid.NewGuid().ToString("N")));

        public async Task<UsedMotionCandidateSummary> UseAsync(Guid attempt, string key)
        {
            using var response = await TryUseAsync(attempt, key);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<UsedMotionCandidateSummary>())!;
        }

        public async Task<SceneSummary> SceneAsync() => (await Client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{SceneId}"))!;

        public async Task<ScenePerformanceSummary> PerformanceAsync()
        {
            using var response = await Client.GetAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task<ScenePerformanceSummary> SavePerformanceAsync(ScenePerformancePayloadV1 payload, int expectedRevision)
        {
            using var response = await Client.PutAsJsonAsync($"/api/scenes/{SceneId}/instances/{Actor}/performance",
                new SaveScenePerformanceRequest((await SceneAsync()).Version, expectedRevision, Guid.NewGuid().ToString("N"), payload));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ScenePerformanceSummary>())!;
        }

        public async Task MoveDoorAsync(double dx)
        {
            var scene = await SceneAsync();
            await SaveSceneAsync([.. scene.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name,
                x.Id == Door ? [x.Position[0] + dx, x.Position[1], x.Position[2]] : x.Position, x.Rotation, x.Scale, x.Placeholder, x.Clip, x.Motion))]);
        }

        private async Task SaveSceneAsync(SaveSceneInstanceRequest[] instances)
        {
            var version = (await SceneAsync()).Version;
            using var response = await Client.PutAsJsonAsync($"/api/scenes/{SceneId}", new
            {
                expectedVersion = version, name = "HALL-010",
                camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d },
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances,
            });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        public async Task<Guid> NewProjectAsync(string name)
        {
            using var created = await Client.PostAsJsonAsync("/api/projects", new
            {
                name, production = "Test", sequenceCode = "ELS-01", sequenceName = name,
                framesPerSecond = 24, aspectRatio = "16:9", deliveryWidth = 1920, deliveryHeight = 1080,
            });
            created.EnsureSuccessStatusCode();
            using var project = (await created.Content.ReadFromJsonAsync<JsonDocument>())!;
            var id = project.RootElement.GetProperty("id").GetGuid();
            (await Client.PostAsync($"/api/projects/{id}/activate", null)).EnsureSuccessStatusCode();
            return id;
        }

        public async Task<int> AttemptRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().MotionCandidates.IgnoreQueryFilters().CountAsync();
        }

        public async Task<int> AssetCountAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.IgnoreQueryFilters().CountAsync();
        }

        public async Task<MotionCandidateRecord> RowAsync(Guid attempt)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().MotionCandidates.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == attempt);
        }

        public async Task<string> StoredReceiptAsync(Guid attempt) => (await RowAsync(attempt)).ReceiptJson!;

        public string StoredClipPath(Guid asset)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var record = db.Assets.IgnoreQueryFilters().AsNoTracking().Single(x => x.Id == asset);
            return scope.ServiceProvider.GetRequiredService<AssetStore>().StoredFilePath(record.StoragePath)!;
        }

        public async Task<byte[]> StoredClipAsync(Guid asset) => await File.ReadAllBytesAsync(StoredClipPath(asset));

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
            return (await response.Content.ReadFromJsonAsync<AssetSummary>())!.Id;
        }

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
            if (ownsLibrary && Directory.Exists(LibraryDirectory)) Directory.Delete(LibraryDirectory, recursive: true);
        }
    }

    /// <summary>
    /// The compiler, as its stages' contract describes it, answering from the
    /// request it is given: a recipe that binds the library, an assembled clip
    /// from a whole plan (when it offers animation-sequence), then a candidate
    /// whose receipt places every event where the request asked and reports
    /// P03's baseline and candidate contact. Each part can be made to lie, hang
    /// or refuse, one at a time.
    /// </summary>
    internal sealed class MotionCompiler : ICompilerGateway
    {
        public const string RecipeSchema = MotionCandidateRequests.RecipeRequestSchema;
        public const string InteractionSchema = MotionCandidateRequests.InteractionRequestSchema;
        public const string SequenceSchema = MotionCandidateRequests.SequenceRequestSchema;
        public CompilerCapabilities Capabilities { get; set; } = Ready();
        public Action<JsonObject>? TamperSequence { get; set; }
        /// <summary>When set, animation-sequence refuses with these words, as the real stage refuses a transition beyond tolerance.</summary>
        public string? RefuseSequence { get; set; }
        public TaskCompletionSource? HoldAfterSequence { get; set; }
        public List<(string Stage, string Source)> Calls { get; } = [];
        public List<(string Stage, JsonObject Request)> Requests { get; } = [];
        public int Finished;
        public Func<string, JsonObject, Task>? BeforeRun { get; set; }
        public Action<JsonObject>? TamperRecipe { get; set; }
        public Action<JsonObject>? TamperReceipt { get; set; }
        public Func<string, byte[]>? CandidateBytes { get; set; }
        public TaskCompletionSource? HoldBeforeRecipe { get; set; }
        public TaskCompletionSource? HoldAfterOutputs { get; set; }
        public double ReachCm { get; set; } = 150;

        public static CompilerStage Stage(string name, string accepts) =>
            new(name, "python", $"The {name} stage.", name switch
                {
                    "animation-recipe" => "reference-asset-compiler.animation-recipe-receipt.v1",
                    "animation-sequence" => MotionCandidateRequests.SequenceReceiptSchema,
                    _ => "reference-asset-compiler.interaction-receipt.v1",
                },
                true, [], OutputSuffix: name is "animation-recipe" or "animation-sequence" ? ".json" : ".glb", Options: [], Accepts: [accepts]);

        /// <summary>A compiler with the two stages every candidate needs, and animation-sequence when <paramref name="assembles"/>.</summary>
        public static CompilerCapabilities Ready(bool assembles = false) => new(
            Installed: true, Commissioned: true, Version: "reference-asset-compiler 0.1.3",
            Checkout: "C:/checkout", Blender: "C:/blender.exe",
            Stages: [Stage("geometry", "reference-asset-compiler.geometry-request.v1"),
                     Stage("animation-recipe", RecipeSchema), .. assembles ? [Stage("animation-sequence", SequenceSchema)] : Array.Empty<CompilerStage>(),
                     Stage("interaction-candidate", InteractionSchema)]);

        public Task<CompilerCapabilities> DescribeAsync(CancellationToken cancellationToken) => Task.FromResult(Capabilities);

        public Task<CompilerAnimationExport> ExportAnimationsAsync(string sourcePath, IReadOnlyList<string> clips, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Motion candidates never export animations.");

        public Task<CompilerBudgetSuggestion> SuggestTriangleBudgetAsync(string name, IReadOnlyList<double> dimensions, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Motion candidates never ask for a budget.");

        public async Task<CompilerStageRun> RunStageAsync(string stage, string sourcePath, string outputPath, string reportPath,
            CancellationToken cancellationToken, IEnumerable<KeyValuePair<string, string>>? options = null)
        {
            lock (Calls) Calls.Add((stage, sourcePath));
            var request = JsonNode.Parse(await File.ReadAllTextAsync(sourcePath, cancellationToken))!.AsObject();
            lock (Requests) Requests.Add((stage, (JsonObject)request.DeepClone()));
            if (BeforeRun is not null) await BeforeRun(stage, request);
            var id = (string)request["request_id"]!;
            JsonObject receipt;
            if (stage == "animation-recipe")
            {
                if (HoldBeforeRecipe is { } hold) await hold.Task.WaitAsync(cancellationToken);
                var clip = (string)request["clips"]![0]!;
                var clips = request["clips"]!.AsArray().Select(x => (string)x!).ToArray();
                await File.WriteAllTextAsync(outputPath, new JsonObject
                {
                    ["clip"] = clip, ["request_id"] = id, ["rate"] = (int)request["rate"]!["numerator"]!, ["duration_s"] = 2.0,
                }.ToJsonString(), cancellationToken);
                receipt = new JsonObject
                {
                    ["schema"] = "reference-asset-compiler.animation-recipe-receipt.v1",
                    ["operation"] = "animation-recipe",
                    ["contract_version"] = 1,
                    ["request_id"] = id,
                    ["request"] = new JsonObject { ["path"] = sourcePath, ["sha256"] = Sha(await File.ReadAllBytesAsync(sourcePath, cancellationToken)) },
                    ["inputs"] = new JsonObject { ["library"] = request["library"]!.DeepClone(), ["license"] = request["license"]!.DeepClone() },
                    ["recipe"] = new JsonObject { ["path"] = "recipe.json", ["sha256"] = Sha(await File.ReadAllBytesAsync(outputPath, cancellationToken)) },
                    ["clips"] = new JsonObject(clips.Select(name => KeyValuePair.Create<string, JsonNode?>(name, new JsonObject
                    {
                        ["duration_s"] = 2.0, ["frame_count"] = 2 * (int)request["rate"]!["numerator"]! + 1, ["rate"] = request["rate"]!.DeepClone(),
                        ["root_motion"] = false, ["in_place"] = true, ["loop"] = false,
                        ["events"] = request["events"]?[name]?.DeepClone() ?? new JsonArray(),
                    }))),
                    ["skeleton"] = new JsonObject
                    {
                        ["bone_count"] = 17,
                        ["bones"] = new JsonArray([.. Enumerable.Range(0, 17).Select(i => (JsonNode)$"bone{i}")]),
                        ["parents"] = new JsonArray([.. Enumerable.Range(-1, 17).Select(i => (JsonNode)i)]),
                        ["units"] = "cm", ["up_axis"] = "Z", ["rotation"] = "xyzw",
                        ["coordinates"] = new JsonObject { ["units"] = "cm", ["up"] = "Z", ["rotation"] = "xyzw", ["space"] = "UE-local" },
                    },
                    ["human_approved"] = false,
                    ["production_ready"] = false,
                };
                TamperRecipe?.Invoke(receipt);
            }
            else if (stage == "animation-sequence")
            {
                if (RefuseSequence is { } words)
                {
                    Interlocked.Increment(ref Finished);
                    return new CompilerStageRun(false, stage, 1, 0.1, null, null, words, []);
                }
                receipt = await SequenceAsync(request, sourcePath, outputPath, cancellationToken);
                TamperSequence?.Invoke(receipt);
            }
            else
            {
                var anchor = request["anchor"]!;
                var position = anchor["calibration"]!["position_cm"]!.AsArray().Select(x => (double)x!).ToArray();
                var effector = (string)request["effector"]!["name"]!;
                if (position.Any(x => Math.Abs(x) > ReachCm))
                {
                    Interlocked.Increment(ref Finished);
                    return new CompilerStageRun(false, stage, 1, 0.2, null, null,
                        $"anchor {(string)anchor["id"]!} is out of reach of {effector}: unreachable contact at 0.625s; adjust pelvis/target first. "
                        + "The shoulder end of the chain is 160.0-170.0 cm from the anchor during the contact; the limb reaches 60.0 cm. "
                        + "Move the anchor, the actor or the pose first.", []);
                }
                // The recipe this request names says the rate its clip was sampled at and how long it is.
                var held = JsonNode.Parse(await File.ReadAllTextAsync((string)request["recipe"]!["path"]!, cancellationToken))!;
                var sourceFps = (int?)held["rate"] ?? 30;
                var length = (double?)held["duration_s"] ?? 2.0;
                var clipName = (string)request["clip"]!;
                var bytes = CandidateBytes?.Invoke(id)
                    ?? ModelFixtures.Mutate(ModelFixtures.ClipArmRaise(), document =>
                    {
                        document["scenes"]![0]!["name"] = $"Candidate {id}";
                        // An assembled clip is its own animation in the candidate file.
                        if (clipName is not ("Arm raise" or "Step forward")) document["animations"]![0]!["name"] = clipName;
                    });
                await File.WriteAllBytesAsync(outputPath, bytes, cancellationToken);
                var rate = (int)request["placement"]!["rate"]!["numerator"]!;
                var start = (int)request["placement"]!["clip_start_frame"]!;
                var placed = new JsonArray();
                var beyond = new JsonArray();
                foreach (var e in request["events"]!.AsArray())
                {
                    var source = (double)e!["source_s"]!;
                    var frame = start + source * rate;
                    if (source > length + 1e-9) beyond.Add(new JsonObject { ["name"] = (string)e["name"]!, ["source_s"] = source, ["output_frame"] = frame, ["reason"] = $"after the {length:0.0000} s clip ends; another candidate covers it" });
                    else placed.Add(new JsonObject { ["name"] = (string)e["name"]!, ["source_s"] = source, ["output_s"] = frame / rate, ["output_frame"] = frame, ["on_frame"] = Math.Abs(frame - Math.Round(frame)) < 1e-9 });
                }
                var opens = (string)request["contact"]!["opens"]!;
                var closes = (string)request["contact"]!["closes"]!;
                var interval = new JsonArray(Source(request, opens), Source(request, closes));
                JsonObject Measure(double drift, double depth, bool passed) => new()
                {
                    ["interval_s"] = interval.DeepClone(), ["samples"] = 46, ["tangential_drift_mm"] = drift, ["worst_drift_at_s"] = 1.375,
                    ["penetration_mm"] = depth, ["separation_mm"] = depth, ["passed"] = passed,
                    ["tolerances"] = request["tolerances"]!.DeepClone(),
                };
                receipt = new JsonObject
                {
                    ["schema"] = "reference-asset-compiler.interaction-receipt.v1",
                    ["operation"] = new JsonObject { ["op"] = "solve_contact", ["clip"] = request["clip"]!.DeepClone() },
                    ["contract_version"] = 1,
                    ["request_id"] = id,
                    ["request"] = new JsonObject { ["path"] = sourcePath, ["sha256"] = Sha(await File.ReadAllBytesAsync(sourcePath, cancellationToken)) },
                    ["recipe"] = request["recipe"]!.DeepClone(),
                    ["skeleton_bones"] = 17,
                    ["units"] = new JsonObject
                    {
                        ["packet"] = "UE-local centimetres, Z up, quaternions xyzw",
                        ["glb"] = "glTF: metres, +Y up; converted once by the export route",
                        ["fbx"] = "Blender FBX export, -Z forward, Y up, scale applied",
                    },
                    ["motion"] = new JsonObject { ["clip"] = request["clip"]!.DeepClone(), ["source_fps"] = sourceFps, ["frames"] = (int)Math.Round(length * sourceFps) + 1, ["retimed"] = false },
                    ["anchor"] = anchor.DeepClone(),
                    ["effector"] = request["effector"]!.DeepClone(),
                    ["contact"] = new JsonObject { ["opens"] = opens, ["closes"] = closes, ["interval_s"] = interval.DeepClone(), ["blend_s"] = request["contact"]!["blend_s"]!.DeepClone() },
                    ["events"] = placed,
                    ["events_not_covered"] = beyond,
                    ["baseline_contact"] = Measure(311.4761408418291, 19.46897059854372, false),
                    ["candidate_contact"] = Measure(0.03903417006424723, 0.04174833382620591, true),
                    ["untouched_bones"] = new JsonObject { ["only_chain_changed"] = true, ["other_bones_changed"] = new JsonArray() },
                    ["retimed"] = false,
                    ["model_comparison"] = new JsonObject { ["model_preserved"] = true },
                    ["output"] = new JsonObject { ["path"] = outputPath, ["sha256"] = Sha(bytes) },
                    ["contact_passed"] = true,
                    ["human_approved"] = false,
                    ["production_ready"] = false,
                };
                TamperReceipt?.Invoke(receipt);
            }
            var json = receipt.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(reportPath, json, cancellationToken);
            Interlocked.Increment(ref Finished);
            if (stage == "interaction-candidate" && HoldAfterOutputs is { } dying) await dying.Task.WaitAsync(cancellationToken);
            if (stage == "animation-sequence" && HoldAfterSequence is { } stopping) await stopping.Task.WaitAsync(cancellationToken);
            return new CompilerStageRun(true, stage, 0, 0.2, outputPath, json, null, []);
        }

        private static double Source(JsonObject request, string name) =>
            (double)request["events"]!.AsArray().Single(x => (string)x!["name"]! == name)!["source_s"]!;

        /// <summary>
        /// animation-sequence as its contract says: the spans placed as asked from
        /// frame 0, every event on its output frame, the library skeleton kept, and
        /// each hand-over measured (fixed plausible numbers, not a blend).
        /// </summary>
        private async Task<JsonObject> SequenceAsync(JsonObject request, string sourcePath, string outputPath, CancellationToken cancellationToken)
        {
            var fps = (int)request["rate"]!["numerator"]!;
            var spans = request["spans"]!.AsArray().Select(x => x!.AsObject()).ToArray();
            int End(JsonObject span) => (int)span["start_frame"]! + (int)span["source_out_frame"]! - (int)span["source_in_frame"]!;
            var total = spans.Max(End) + 1;
            var clip = (string)request["clip"]!;
            await File.WriteAllTextAsync(outputPath, new JsonObject
            {
                ["clip"] = clip, ["request_id"] = (string)request["request_id"]!, ["rate"] = fps, ["duration_s"] = (total - 1) / (double)fps,
            }.ToJsonString(), cancellationToken);
            var recipeSha = Sha(await File.ReadAllBytesAsync(outputPath, cancellationToken));
            var events = new JsonArray();
            foreach (var (spanId, list) in request["events"]!.AsObject())
            {
                var span = spans.Single(x => (string)x["id"]! == spanId);
                foreach (var e in list!.AsArray())
                {
                    var frame = (int)span["start_frame"]! + (double)e!["source_s"]! * fps - (int)span["source_in_frame"]!;
                    events.Add(new JsonObject { ["name"] = (string)e["name"]!, ["span"] = spanId, ["source_s"] = (double)e["source_s"]!, ["output_frame"] = Math.Round(frame, 9), ["output_s"] = frame / fps });
                }
            }
            var feet = request["feet"]!.AsArray();
            JsonObject Transition(int index) => new()
            {
                ["from"] = (string)spans[index]["id"]!, ["to"] = (string)spans[index + 1]["id"]!, ["pair"] = new JsonArray(index + 1, index + 2),
                ["window"] = new JsonArray((int)spans[index + 1]["start_frame"]!, End(spans[index])), ["blend_frames"] = (int)spans[index + 1]["blend_in_frames"]!,
                ["seam_cm"] = new JsonObject { ["start_cm"] = 0.0, ["end_cm"] = 0.0 },
                ["pose_gap_cm"] = new JsonObject { ["start"] = 6.466796347457342, ["start_joint"] = "LeftHand", ["end"] = 9.963771906696772, ["end_joint"] = "LeftHand" },
                ["velocity_jump_cm_s"] = new JsonObject { ["worst"] = 61.47422481500924, ["joint"] = "LeftHand", ["frame"] = (int)spans[index + 1]["start_frame"]! + 1, ["sources_worst"] = 37.47954613177639, ["allowed"] = 150.0 },
                ["foot_slide"] = new JsonArray([.. feet.Select(f => (JsonNode)new JsonObject
                {
                    ["foot"] = (string)f!["name"]!, ["bone"] = (string)f["bone"]!, ["planted_in_both"] = true, ["slide_cm"] = 0.00017, ["source_slide_cm"] = 0.00019, ["measured"] = true,
                })]),
                ["root"] = new JsonObject
                {
                    ["bone"] = "Hips", ["position_gap_cm"] = new JsonObject { ["start"] = 0.0, ["end"] = 0.0 },
                    ["heading_gap_deg"] = new JsonObject { ["start"] = 0.0, ["end"] = 0.0 }, ["velocity_jump_cm_s"] = 0.0,
                },
                ["passed"] = true, ["problems"] = new JsonArray(),
            };
            var output = new JsonObject { ["path"] = outputPath, ["sha256"] = recipeSha };
            return new JsonObject
            {
                ["schema"] = MotionCandidateRequests.SequenceReceiptSchema,
                ["operation"] = "animation-sequence",
                ["contract_version"] = 1,
                ["request_id"] = (string)request["request_id"]!,
                ["request"] = new JsonObject { ["path"] = sourcePath, ["sha256"] = Sha(await File.ReadAllBytesAsync(sourcePath, cancellationToken)) },
                ["inputs"] = new JsonObject { ["recipe"] = request["recipe"]!.DeepClone() },
                ["recipe"] = new JsonObject { ["path"] = "recipe.json", ["sha256"] = recipeSha },
                ["outputs"] = new JsonObject { ["recipe"] = output },
                ["clip"] = clip, ["rate"] = request["rate"]!.DeepClone(), ["total_frames"] = total, ["duration_s"] = (total - 1) / (double)fps,
                ["start_frame"] = 0, ["root"] = request["root"]!.DeepClone(), ["root_motion"] = false, ["retimed"] = false,
                ["spans"] = new JsonArray([.. spans.Select(x => (JsonNode)new JsonObject
                {
                    ["id"] = (string)x["id"]!, ["clip"] = (string)x["clip"]!, ["start_frame"] = (int)x["start_frame"]!, ["end_frame"] = End(x),
                })]),
                ["events"] = events,
                ["transitions"] = new JsonArray([.. Enumerable.Range(0, spans.Length - 1).Select(i => (JsonNode)Transition(i))]),
                ["passed"] = true,
                ["export"] = new JsonObject
                {
                    ["glb_roundtrip"] = new JsonObject { ["position_error_cm"] = 0.0002, ["passed"] = true },
                    ["fbx_roundtrip"] = new JsonObject { ["position_error_cm"] = 0.0002, ["passed"] = true },
                },
                ["skeleton_identity"] = new JsonObject { ["equal"] = true, ["joints"] = 17, ["animated_non_joints"] = new JsonArray() },
                ["human_approved"] = false, ["production_ready"] = false,
            };
        }
    }
}
