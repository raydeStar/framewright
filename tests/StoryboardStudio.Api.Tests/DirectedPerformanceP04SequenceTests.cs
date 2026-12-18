using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Bench = StoryboardStudio.Api.Tests.DirectedPerformanceP04MotionCandidateTests.Bench;
using Layout = StoryboardStudio.Api.Tests.DirectedPerformanceP04MotionCandidateTests.Layout;
using MotionCompiler = StoryboardStudio.Api.Tests.DirectedPerformanceP04MotionCandidateTests.MotionCompiler;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P04 · continuous performance. When the compiler offers animation-sequence,
/// an attempt compiles the whole checked plan: the recipe binds every clip at the
/// performance's rate, the sequence assembles them into one clip from frame 0 and
/// measures each hand-over, and the contact is held on that clip, so using it puts
/// every beat on the performance's own frame. Without the stage, an attempt
/// compiles the span that holds the contact, as before, and says why. The
/// compiler is the controlled double; the real one is in
/// DirectedPerformanceP04RealCompilerTests.
/// </summary>
public sealed class DirectedPerformanceP04SequenceTests
{
    private static readonly MotionPlanSpanRequest[] TwoSpans = [new("approach", 0, 30), new("reach", 27, 75)];
    private static readonly string[] Ual1Feet = ["DEF-foot.L", "DEF-foot.R", "DEF-toe.L", "DEF-toe.R"];
    private static readonly string[] AllStages = ["animation-recipe", "animation-sequence", "interaction-candidate"];
    private static readonly string[] SequenceFields = ["schema", "request_id", "recipe", "rate", "clip", "root", "feet", "spans", "events"];

    private static MotionCompiler Assembling() => new() { Capabilities = MotionCompiler.Ready(assembles: true) };

    [Fact]
    public async Task ACompilerThatAssemblesCompilesTheWholePlanIntoOneClipFromFrameZero()
    {
        using var bench = await Bench.CreateAsync(compiler: Assembling(), layout: Layout.P03, rig: "ual1-rigify");
        var overview = await bench.OverviewAsync();
        Assert.Equal((true, true, (string?)null), (overview.Compiler.Available, overview.Compiler.Assembles, overview.Compiler.AssemblyUnavailable));
        Assert.Equal(MotionCandidateCatalog.SequenceNote, overview.AssemblyNote);

        var verdict = await bench.Client.PostAsJsonAsync($"/api/scenes/{bench.SceneId}/instances/{bench.Actor}/motion-plan/check",
            new CheckMotionPlanRequest("fixture", "handle", TwoSpans, Assemble: true));
        var plan = (await verdict.Content.ReadFromJsonAsync<MotionPlanVerdict>())!;
        Assert.True(plan.Ok, string.Join(" ", plan.Problems));
        Assert.Equal([true, true], plan.Spans.Select(x => x.Compiled));
        Assert.Equal([false, true], plan.Spans.Select(x => x.HoldsContact));
        Assert.Equal(MotionCandidateCatalog.SequenceNote, plan.AssemblyNote);
        Assert.Contains("After frame 75 the actor holds the plan's last pose.", plan.Notes);

        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.Equal("Completed", attempt.State);
        Assert.Equal(AllStages, bench.Compiler.Calls.Select(x => x.Stage));

        // The recipe binds every clip the plan plays, at the performance's rate; the events go to the sequence.
        var recipe = bench.Compiler.Requests.Single(x => x.Stage == "animation-recipe").Request;
        Assert.Equal("""["Step forward","Arm raise"]""", recipe["clips"]!.ToJsonString());
        Assert.Equal("""{"numerator":24,"denominator":1}""", recipe["rate"]!.ToJsonString());
        Assert.False(recipe.ContainsKey("events"));

        // The sequence: every span as source frames from frame 0, each later one blending over its overlap.
        var sequence = bench.Compiler.Requests.Single(x => x.Stage == "animation-sequence").Request;
        Assert.Equal(SequenceFields, sequence.Select(x => x.Key));
        Assert.Equal(MotionCandidateRequests.SequenceRequestSchema, (string?)sequence["schema"]);
        Assert.Equal(MotionCandidateRequests.SequenceRequestId(attempt.Id), (string?)sequence["request_id"]);
        Assert.Equal("""[{"id":"span-1-approach","action":"approach","clip":"Step forward","source_in_frame":0,"source_out_frame":30,"start_frame":0},"""
            + """{"id":"span-2-reach","action":"reach","clip":"Arm raise","source_in_frame":0,"source_out_frame":48,"start_frame":27,"blend_in_frames":3}]""",
            sequence["spans"]!.ToJsonString());
        // Approach declares travel, so the root is carried on; the beats are in the reach's own seconds.
        Assert.Equal(("root_driven", MotionCandidateRequests.AssembledClip), ((string?)sequence["root"], (string?)sequence["clip"]));
        Assert.Equal(Ual1Feet, sequence["feet"]!.AsArray().Select(x => (string)x!["bone"]!));
        Assert.Equal("""{"span-2-reach":[{"name":"grip","source_s":0.625},{"name":"knock","source_s":0.875},{"name":"release","source_s":1.375}]}""",
            sequence["events"]!.ToJsonString());
        var recipeFile = (string)sequence["recipe"]!["path"]!;
        Assert.Equal(Path.Combine(bench.DataRoot, "motion-candidates", attempt.Id.ToString("N"), "recipe", "recipe.json"), recipeFile);

        // The contact is held on the assembled clip, which starts on the performance's frame 0.
        var interaction = bench.Compiler.Requests.Single(x => x.Stage == "interaction-candidate").Request;
        Assert.Equal(MotionCandidateRequests.AssembledClip, (string?)interaction["clip"]);
        Assert.Equal("""[{"name":"grip","source_s":1.75},{"name":"knock","source_s":2},{"name":"release","source_s":2.5}]""", interaction["events"]!.ToJsonString());
        Assert.Equal("""{"rate":{"numerator":24,"denominator":1},"clip_start_frame":0}""", interaction["placement"]!.ToJsonString());
        Assert.Equal("""{"id":"door.handle","surface_normal":[0,-1,0],"calibration":{"method":"explicit","position_cm":[14.2,54.3,127.59]}}""",
            interaction["anchor"]!.ToJsonString());
        var held = (string)interaction["recipe"]!["path"]!;
        Assert.Equal(Path.Combine(bench.DataRoot, "motion-candidates", attempt.Id.ToString("N"), "sequence", "recipe.json"), held);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(held))).ToLowerInvariant(), (string?)interaction["recipe"]!["sha256"]);

        // What the artist reads: the whole plan, from frame 0, every hand-over measured.
        Assert.True(attempt.Assembled);
        Assert.Equal(MotionCandidateCatalog.SequenceNote, attempt.AssemblyNote);
        Assert.Equal((MotionCandidateRequests.AssembledClip, 0, 24, 24), (attempt.Inputs.Clip, attempt.Inputs.ClipStartFrame, attempt.Inputs.SampleRate, attempt.Inputs.FramesPerSecond));
        Assert.Equal(MotionCandidateRequests.AssembledClip, attempt.ClipName);
        Assert.Equal(new (int, double?, bool)[] { (42, 42, true), (48, 48, true), (60, 60, true), (82, null, false) },
            attempt.Events.Select(x => (x.Frame, x.OutputFrame, x.Covered)));
        Assert.StartsWith("Outside the plan", attempt.Events.Last().Note);
        var assembled = attempt.Sequence!;
        Assert.Equal((MotionCandidateRequests.AssembledClip, 76, "root_driven"), (assembled.Clip, assembled.TotalFrames, assembled.Root));
        var handOver = Assert.Single(assembled.Transitions);
        Assert.Equal((1, 2, "Approach → Reach", 27, 30, true), (handOver.From, handOver.To, handOver.Label, handOver.StartFrame, handOver.EndFrame, handOver.Passed));
        Assert.Equal((6.466796347457342, 9.963771906696772, 61.47422481500924, "LeftHand", 37.47954613177639, 150d),
            (handOver.PoseGapStartCm, handOver.PoseGapEndCm, handOver.VelocityJumpCmPerSecond, handOver.VelocityJumpJoint, handOver.SourcesVelocityJumpCmPerSecond, handOver.AllowedVelocityJumpCmPerSecond));
        Assert.Equal(Ual1Feet, handOver.Feet.Select(x => x.Bone));
        Assert.All(handOver.Feet, foot => Assert.Equal((true, 0.00017), (foot.Planted, foot.SlideCm)));
        var report = Path.Combine(bench.DataRoot, "motion-candidates", attempt.Id.ToString("N"), "sequence", "receipt.json");
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(report))).ToLowerInvariant(), assembled.ReceiptSha256);

        // The browser is told ids and numbers, never a path.
        var body = await bench.Client.GetStringAsync($"/api/motion-candidates/{attempt.Id}");
        Assert.DoesNotContain(bench.DataRoot.Replace("\\", "\\\\"), body);
        Assert.DoesNotContain("sequence-request.json", body);
        Assert.DoesNotContain(":\\\\", body);
    }

    [Fact]
    public async Task UsingAnAssembledCandidatePutsEveryBeatOnItsOwnFrameAndSurvivesARestart()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid attemptId, clipAsset;
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot, compiler: Assembling()))
            {
                var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
                await bench.DecideAsync(attempt.Id, "Approved", "The whole performance plays.");
                var before = await bench.PerformanceAsync();
                var key = Guid.NewGuid().ToString("N");
                var used = await bench.UseAsync(attempt.Id, key);
                var span = Assert.Single(used.Performance.Payload.Spans);
                // The assembled clip plays from the performance's frame 0, untrimmed: the compiler
                // placed grip, knock and release on frames 42, 48 and 60, and that is where they play.
                Assert.Equal((attempt.ClipAssetId!.Value, MotionCandidateRequests.AssembledClip, 0d, 0, 120),
                    (span.ClipAssetId, span.ClipName, span.SourceIn, span.StartFrame, span.EndFrame));
                Assert.Equal(0, attempt.Inputs.ClipStartFrame);
                Assert.Equal(before.Payload.Events.Where(x => x.Frame <= 75).Select(x => (double?)x.Frame),
                    attempt.Events.Where(x => x.Covered).Select(x => x.OutputFrame));
                var actor = used.Scene.Instances.Single(x => x.Id == bench.Actor);
                Assert.Equal((attempt.ClipAssetId.Value, MotionCandidateRequests.AssembledClip, 0d, 1d), (actor.Clip!.ClipAssetId, actor.Clip.ClipName, actor.Clip.Start, actor.Clip.Speed));
                Assert.Equal(JsonSerializer.Serialize(before.Payload.Events), JsonSerializer.Serialize(used.Performance.Payload.Events));
                // Idempotent: the same key is the same use; another is refused.
                Assert.Equal(used.Performance.Revision, (await bench.UseAsync(attempt.Id, key)).Performance.Revision);
                using (var twice = await bench.TryUseAsync(attempt.Id))
                    Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
                (attemptId, clipAsset) = (attempt.Id, attempt.ClipAssetId.Value);
            }
            using (var bench = await Bench.OpenAsync(dataRoot, Assembling()))
            {
                var attempt = await bench.GetAsync(attemptId);
                Assert.True(attempt.Assembled);
                Assert.Equal(76, attempt.Sequence!.TotalFrames);
                Assert.Equal((clipAsset, MotionCandidateRequests.AssembledClip), ((await bench.PerformanceAsync()).Payload.Spans[0].ClipAssetId, (await bench.PerformanceAsync()).Payload.Spans[0].ClipName));
                Assert.Empty(bench.Compiler.Calls);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task ASequenceRefusalIsKeptInTheCompilersWordsAndNothingIsHeld()
    {
        const string words = "transition 1->2 (span-1-approach -> span-2-reach, approach -> reach): worst joint velocity jump 1666.8 cm/s "
            + "(LeftHand, frame 29) exceeds the 150 cm/s limit and the 150.7 cm/s the clips reach themselves";
        var compiler = Assembling();
        compiler.RefuseSequence = words;
        using var bench = await Bench.CreateAsync(compiler: compiler);
        var assets = await bench.AssetCountAsync();
        var refused = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.Equal(("Refused", words, (Guid?)null), (refused.State, refused.Refusal, refused.ClipAssetId));
        Assert.Equal(["animation-recipe", "animation-sequence"], compiler.Calls.Select(x => x.Stage));
        Assert.Null(refused.Sequence);
        Assert.Equal(assets, await bench.AssetCountAsync());
        using (var approve = await bench.TryDecideAsync(refused.Id, "Approved", null))
            Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);

        // A refused attempt is corrected, and the correction is assembled the same way.
        compiler.RefuseSequence = null;
        var corrected = await bench.WaitAsync((await bench.CorrectAsync(refused.Id, [0, 0, 1])).Id);
        Assert.Equal(("Completed", true, (Guid?)refused.Id), (corrected.State, corrected.Assembled, corrected.CorrectionOf));
        Assert.Equal(AllStages, compiler.Calls.Skip(2).Select(x => x.Stage));
    }

    public static TheoryData<string, string> Tampered => new()
    {
        { "request id", "it answers request someone-else" },
        { "request hash", "it was made from another request file" },
        { "input recipe", "it assembled clips from another recipe" },
        { "output recipe", "its recipe hash does not match the recipe file it wrote" },
        { "clip", "it assembled Another clip, not Directed performance" },
        { "rate", "it assembled at another rate than the performance's 24 fps" },
        { "retimed", "it retimed the motion" },
        { "start", "its clip does not start on the performance's frame 0" },
        { "length", "its clip is 80 frames long, not the plan's 76" },
        { "span", "it placed span 2 (Reach) somewhere other than frames 27–75" },
        { "event", "it put knock on frame 49, not the performance's frame 48" },
        { "missing event", "it does not place release" },
        { "skeleton", "its clip does not keep the library's skeleton exactly" },
        { "moved node", "its clip does not keep the library's skeleton exactly" },
        { "export", "its clip did not reopen within tolerance after export" },
        { "transition", "its hand-over Approach → Reach is beyond the compiler's tolerances" },
        { "transitions", "it measured 0 hand-overs, not the plan's 1" },
        { "approved", "it claims a human approved it" },
    };

    [Theory]
    [MemberData(nameof(Tampered))]
    public async Task ASequenceReceiptThatDoesNotProveTheRequestStopsTheAttemptBeforeTheContact(string tamper, string because)
    {
        var compiler = Assembling();
        compiler.TamperSequence = tamper switch
        {
            "request id" => r => r["request_id"] = "someone-else",
            "request hash" => r => r["request"]!["sha256"] = new string('0', 64),
            "input recipe" => r => r["inputs"]!["recipe"]!["sha256"] = new string('1', 64),
            "output recipe" => r => r["recipe"]!["sha256"] = new string('2', 64),
            "clip" => r => r["clip"] = "Another clip",
            "rate" => r => r["rate"]!["numerator"] = 30,
            "retimed" => r => r["retimed"] = true,
            "start" => r => r["start_frame"] = 27,
            "length" => r => r["total_frames"] = 80,
            "span" => r => r["spans"]![1]!["start_frame"] = 26,
            "event" => r => r["events"]![1]!["output_frame"] = 49.0,
            "missing event" => r => r["events"]!.AsArray().RemoveAt(2),
            "skeleton" => r => r["skeleton_identity"]!["equal"] = false,
            "moved node" => r => r["skeleton_identity"]!["animated_non_joints"] = new JsonArray("Rig"),
            "export" => r => r["export"]!["fbx_roundtrip"]!["passed"] = false,
            "transition" => r => r["transitions"]![0]!["passed"] = false,
            "transitions" => r => r["transitions"] = new JsonArray(),
            "approved" => r => r["human_approved"] = true,
            _ => throw new ArgumentOutOfRangeException(nameof(tamper)),
        };
        using var bench = await Bench.CreateAsync(compiler: compiler);
        var assets = await bench.AssetCountAsync();
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        Assert.Equal("Failed", attempt.State);
        Assert.Contains("The compiler's sequence receipt failed a check: " + because, attempt.Failure);
        // Nothing was sent to hold a contact on an assembled clip that was not proved.
        Assert.Equal(["animation-recipe", "animation-sequence"], compiler.Calls.Select(x => x.Stage));
        Assert.Null(attempt.ClipAssetId);
        Assert.Equal(assets, await bench.AssetCountAsync());
    }

    [Fact]
    public async Task ABeatInASpanThatStartsIntoItsClipIsSentInThatClipsOwnSeconds()
    {
        using var bench = await Bench.CreateAsync(compiler: Assembling());
        // Grip's source starts 0.5 s (12 frames at 24 fps) into Arm raise; the hold sits inside it.
        MotionPlanSpanRequest[] plan = [new("idle", 0, 39), new("grip", 36, 61)];
        var attempt = await bench.WaitAsync((await bench.CreateAsync(plan)).Id);
        Assert.Equal("Completed", attempt.State);
        var sequence = bench.Compiler.Requests.Single(x => x.Stage == "animation-sequence").Request;
        Assert.Equal("""{"id":"span-2-grip","action":"grip","clip":"Arm raise","source_in_frame":12,"source_out_frame":37,"start_frame":36,"blend_in_frames":3}""",
            sequence["spans"]![1]!.ToJsonString());
        // Frame 42 is the span's sixth frame: 0.75 s into Arm raise, not 0.25 s.
        Assert.Equal("""{"span-2-grip":[{"name":"grip","source_s":0.75},{"name":"knock","source_s":1},{"name":"release","source_s":1.5}]}""",
            sequence["events"]!.ToJsonString());
        Assert.Equal(new double?[] { 42, 48, 60 }, attempt.Events.Where(x => x.Covered).Select(x => x.OutputFrame));
    }

    [Fact]
    public async Task AHandOverReportsTheWiderOfItsRootGaps()
    {
        var compiler = Assembling();
        compiler.TamperSequence = r =>
        {
            var root = r["transitions"]![0]!["root"]!;
            root["position_gap_cm"]!["end"] = 0.4;
            root["heading_gap_deg"]!["end"] = 1.5;
        };
        using var bench = await Bench.CreateAsync(compiler: compiler);
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        var handOver = Assert.Single(attempt.Sequence!.Transitions);
        Assert.Equal((0.4, 1.5), (handOver.RootGapCm, handOver.HeadingGapDegrees));
    }

    [Fact]
    public async Task ARestartReconcilesAnAssembledAttemptByItsOwnFilesWithoutResubmitting()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid assembledOnly, finished;
            // 1 · Framewright stops after the sequence answered, before the contact was asked for.
            var stopping = Assembling();
            stopping.HoldAfterSequence = new TaskCompletionSource();
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot, compiler: stopping))
            {
                assembledOnly = (await bench.CreateAsync(TwoSpans)).Id;
                await Bench.WaitForCallsAsync(stopping, 2);
            }
            // 2 · It is interrupted, not resubmitted. A second attempt's compiler finishes the
            //     candidate, but Framewright stops before reading it.
            var dying = Assembling();
            dying.HoldAfterOutputs = new TaskCompletionSource();
            using (var bench = await Bench.OpenAsync(dataRoot, dying))
            {
                var interrupted = await bench.WaitAsync(assembledOnly);
                Assert.Equal("Interrupted", interrupted.State);
                Assert.Contains("no finished candidate was found. Nothing was resubmitted", interrupted.Failure);
                Assert.Empty(dying.Calls);
                finished = (await bench.CreateAsync(TwoSpans)).Id;
                await Bench.WaitForCallsAsync(dying, 3);
            }
            // 3 · The finished candidate is adopted once, its sequence receipt read and checked from disk.
            var watching = Assembling();
            using (var bench = await Bench.OpenAsync(dataRoot, watching))
            {
                var adopted = await bench.WaitAsync(finished);
                Assert.Equal(("Completed", true, true), (adopted.State, adopted.Adopted, adopted.Assembled));
                Assert.Equal(76, adopted.Sequence!.TotalFrames);
                Assert.Equal(42d, adopted.Events.Single(x => x.Id == "grip").OutputFrame);
                Assert.Empty(watching.Calls);
            }
            using (var bench = await Bench.OpenAsync(dataRoot, watching))
            {
                await Task.Delay(300);
                Assert.Equal(["Interrupted", "Completed"], (await bench.ListAsync()).OrderBy(x => x.Number).Select(x => x.State));
                Assert.Empty(watching.Calls);
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task ADuplicateDeliveryOfAnAssembledCandidateImportsNothingTwice()
    {
        using var bench = await Bench.CreateAsync(compiler: Assembling());
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        var assets = await bench.AssetCountAsync();
        var row = await bench.RowAsync(attempt.Id);
        using (var scope = bench.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IProjectScope>().Bind(row.ProjectId);
            var service = scope.ServiceProvider.GetRequiredService<MotionCandidateService>();
            await service.DeliverAsync(attempt.Id, adopted: false, null, CancellationToken.None);
            await service.RunAsync(attempt.Id, CancellationToken.None);
            await service.ReconcileAsync(attempt.Id, CancellationToken.None);
        }
        var after = await bench.RowAsync(attempt.Id);
        Assert.Equal((row.Version, row.State, row.ClipAssetId, row.ResultJson, row.ReceiptSha256), (after.Version, after.State, after.ClipAssetId, after.ResultJson, after.ReceiptSha256));
        Assert.Equal(assets, await bench.AssetCountAsync());
        Assert.Equal(3, bench.Compiler.Calls.Count);
    }

    [Fact]
    public async Task WithoutAnimationSequenceAnAttemptCompilesTheSpanThatHoldsTheContactAndSaysWhy()
    {
        using (var bench = await Bench.CreateAsync())
        {
            var overview = await bench.OverviewAsync();
            Assert.True(overview.Compiler.Available);
            Assert.Equal((false, "This compiler has no animation-sequence stage, so it cannot assemble the whole plan."),
                (overview.Compiler.Assembles, overview.Compiler.AssemblyUnavailable));
            Assert.Equal($"{overview.Compiler.AssemblyUnavailable} {MotionCandidateCatalog.AssemblyNote}", overview.AssemblyNote);
            var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
            Assert.Equal(("Completed", false, 27, "Arm raise"), (attempt.State, attempt.Assembled, attempt.Inputs.ClipStartFrame, attempt.ClipName));
            Assert.Null(attempt.Sequence);
            Assert.Equal(MotionCandidateCatalog.AssemblyNote, attempt.AssemblyNote);
            Assert.Equal(["animation-recipe", "interaction-candidate"], bench.Compiler.Calls.Select(x => x.Stage));
            Assert.False(Directory.Exists(Path.Combine(bench.DataRoot, "motion-candidates", attempt.Id.ToString("N"), "sequence")));
        }

        // A stage that is listed but unavailable, or reads another version, is not used either.
        var unavailable = new MotionCompiler { Capabilities = MotionCompiler.Ready(assembles: true) };
        unavailable.Capabilities = unavailable.Capabilities with
        {
            Stages = [.. unavailable.Capabilities.Stages.Select(x => x.Stage == "animation-sequence" ? x with { Available = false, Missing = ["blender"] } : x)],
        };
        using (var bench = await Bench.CreateAsync(compiler: unavailable))
        {
            Assert.Equal("The compiler's animation-sequence stage is unavailable here (blender), so it cannot assemble the whole plan.",
                (await bench.OverviewAsync()).Compiler.AssemblyUnavailable);
            Assert.False((await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id)).Assembled);
        }
        var newer = new MotionCompiler { Capabilities = MotionCompiler.Ready(assembles: true) };
        newer.Capabilities = newer.Capabilities with
        {
            Stages = [.. newer.Capabilities.Stages.Select(x => x.Stage == "animation-sequence" ? x with { Accepts = ["reference-asset-compiler.animation-sequence-request.v2"] } : x)],
        };
        using (var bench = await Bench.CreateAsync(compiler: newer))
            Assert.Contains("does not read reference-asset-compiler.animation-sequence-request.v1", (await bench.OverviewAsync()).Compiler.AssemblyUnavailable);
    }

    [Fact]
    public async Task ACorrectionKeepsTheWayItsAttemptWasCompiled()
    {
        var dataRoot = Bench.NewDataRoot();
        try
        {
            Guid assembled, single;
            using (var bench = await Bench.CreateAsync(dataRoot: dataRoot, compiler: Assembling()))
            {
                assembled = (await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id)).Id;
                await bench.DecideAsync(assembled, "Rejected", "The palm is short.");
            }
            // The compiler loses animation-sequence: an assembled attempt cannot be corrected the same way, and nothing is sent.
            using (var bench = await Bench.OpenAsync(dataRoot, new MotionCompiler()))
            {
                using var refused = await bench.TryCorrectAsync(assembled, [0, 0, 1]);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
                var words = await refused.Content.ReadAsStringAsync();
                Assert.Contains("Attempt 1 was assembled from the whole plan, so its correction is assembled too, and the compiler cannot do that here. "
                    + "This compiler has no animation-sequence stage, so it cannot assemble the whole plan.", words);
                Assert.Empty(bench.Compiler.Calls);
                // A single-span attempt made here...
                single = (await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id)).Id;
                await bench.DecideAsync(single, "Rejected", "Still short.");
            }
            // ...is corrected as a single-span attempt when the compiler assembles again.
            var compiler = Assembling();
            using (var bench = await Bench.OpenAsync(dataRoot, compiler))
            {
                var corrected = await bench.WaitAsync((await bench.CorrectAsync(single, [0, 0, 1])).Id);
                Assert.Equal(("Completed", false, 27), (corrected.State, corrected.Assembled, corrected.Inputs.ClipStartFrame));
                Assert.Equal(["animation-recipe", "interaction-candidate"], compiler.Calls.Select(x => x.Stage));
                var again = await bench.WaitAsync((await bench.CorrectAsync(assembled, [0, 0, 1])).Id);
                Assert.Equal(("Completed", true), (again.State, again.Assembled));
            }
        }
        finally { Bench.Delete(dataRoot); }
    }

    [Fact]
    public async Task ASingleSpanAttemptRecordedBeforeAssemblyReadsAsItAlwaysDid()
    {
        using var bench = await Bench.CreateAsync();
        var attempt = await bench.WaitAsync((await bench.CreateAsync(TwoSpans)).Id);
        var before = await bench.Client.GetStringAsync($"/api/motion-candidates/{attempt.Id}");
        // The record as a build before animation-sequence wrote it: no sequence fields at all.
        using (var scope = bench.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var row = await db.MotionCandidates.IgnoreQueryFilters().SingleAsync(x => x.Id == attempt.Id);
            var frozen = JsonNode.Parse(row.FrozenJson)!.AsObject();
            foreach (var name in new[] { "sequence", "recipeClips", "recipeRate", "spans" })
                Assert.True(frozen.Remove(name), name);
            var result = JsonNode.Parse(row.ResultJson!)!.AsObject();
            Assert.True(result.Remove("sequence"));
            row.FrozenJson = frozen.ToJsonString();
            row.ResultJson = result.ToJsonString();
            await db.SaveChangesAsync();
        }
        Assert.Equal(before, await bench.Client.GetStringAsync($"/api/motion-candidates/{attempt.Id}"));
        // It is still used the way it always was.
        await bench.DecideAsync(attempt.Id, "Approved", "Good.");
        var used = await bench.UseAsync(attempt.Id, Guid.NewGuid().ToString("N"));
        Assert.Equal(("Arm raise", 27, false), (used.Performance.Payload.Spans[0].ClipName, used.Attempt.Inputs.ClipStartFrame, used.Attempt.Assembled));
    }

    [Fact]
    public void AnAssembledPlanStartsAtFrameZeroOnWholeSourceFramesAndNoFrameBlendsThreeActions()
    {
        var library = new MotionLibraryOptions
        {
            Id = "fixture", Name = "Fixture", Rig = "framewright-figure", SampleRate = 30,
            Actions = new(StringComparer.OrdinalIgnoreCase)
            {
                ["idle"] = new() { Clip = "Arm raise", SourceIn = 0, SourceOut = 0.5, Loop = true },
                ["reach"] = new() { Clip = "Arm raise", SourceIn = 0, SourceOut = 2 },
                ["look"] = new() { Clip = "Arm raise", SourceIn = 0.51, SourceOut = 2 },
                ["release"] = new() { Clip = "Arm raise", SourceIn = 0, SourceOut = 2 },
            },
        };
        var payload = new ScenePerformancePayloadV1("framewright.scene-performance.v1", 24, 120, [],
            [new("grip", "Grip", 42), new("release", "Release", 60)],
            [new PerformanceContactV1("handle", "LeftHand", Guid.NewGuid(), null, [0, 1, 0], 42, 60, 10)],
            new PerformanceCastV1("Placeholder", null, null), new PerformanceLocksV1(false, false, false, false, false), "");
        MotionPlanVerdict Check(bool assemble, params MotionPlanSpanRequest[] spans) =>
            MotionCandidatePlanner.Check(library, [], payload, "handle", spans, "Door", assemble).Verdict;

        Assert.True(Check(true, [new("idle", 0, 30), new("reach", 27, 75)]).Ok);
        // The assembled clip plays from frame 0, so the plan does.
        Assert.Contains(Check(true, [new("idle", 5, 30), new("reach", 27, 75)]).Problems, x => x.StartsWith("The plan starts at frame 5.", StringComparison.Ordinal));
        Assert.True(Check(false, [new("idle", 5, 30), new("reach", 27, 75)]).Ok);
        // Every span starts on a whole source frame: 0.51 s at 24 fps is not one.
        Assert.Contains(Check(true, [new("look", 0, 30), new("reach", 27, 75)]).Problems,
            x => x == "Look starts 0.51 s into Arm raise, which at 24 fps is between frames. Choose another source for it.");
        // No frame blends three actions, either way.
        foreach (var assemble in new[] { true, false })
            Assert.Contains(Check(assemble, [new("idle", 0, 30), new("reach", 25, 75), new("release", 28, 100)]).Problems,
                x => x.StartsWith("Spans 1 and 2 (Idle → Reach): Release starts at frame 28, inside the blend from Idle to Reach.", StringComparison.Ordinal));
    }
}
