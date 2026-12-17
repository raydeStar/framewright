using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P00 · Video (docs/goals/directed-performance.md, section 7).
///
/// Two kinds of evidence, kept apart:
///
/// CURRENT BEHAVIOR runs the production follow-motion path offline: HALL-010
/// is frozen once at 120 frames and 24 fps, a newer decoy take appears, the
/// frozen packet goes through preflight and the image-only guard, and the
/// studio restarts. Every HTTP client the application builds goes through a
/// handler that counts the attempt and refuses it, so provider calls are
/// measured, not assumed: planning, freezing and refusal attempt none, while
/// each H3 preflight asks the configured ComfyUI 19 read-only questions. The
/// take, start draft and cast pictures are
/// synthetic bytes; nothing here validates real media.
///
/// PROPOSED FIXTURE is a test-only stand-in for the plan's VideoIntentV1,
/// VideoProfileV1 and VideoPlanV1 (section 5). It is not production code and
/// proves only that the plan's own rules are consistent: H3 reads 107 of 120
/// guide frames and 124 of a padded guide, Muse Video 2 costs an estimated 80
/// cents for one 5 s take at the plan's dated rates, and an image-only
/// profile refuses to follow a performance.
/// </summary>
public sealed class DirectedPerformanceP00VideoTests(ITestOutputHelper output)
{
    private const string Motion = ComfyUiBlockoutMotionAdapter.AdapterId;
    private const string ImageOnlyEngine = "openai-gpt-image";
    private const string Direction = "Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock two seconds in, the eyes react first. The shoulders tense as the character stops leaning forward. Release at 2.5 seconds, take one step back and plant the rear foot at frame 82. Allow a natural elbow arc, breath and settling motion. Hold the final look.";
    private static readonly string[] ProfileOnlyWords = ["museVideo2", "estimatedUsdCents", "profileExpectations", "replayProbe", "sampleRateHz", "imageOnly", "paddedRead", "$0.80"];

    // ---------------------------------------------------------------------
    // CURRENT BEHAVIOR

    [Fact]
    public async Task CurrentHallTenFreezesOnceWithoutAProviderCallKeepsItsTakeThroughADecoyAndARestartButH3PreflightQueriesComfyUi()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p00-video", Guid.NewGuid().ToString("N"));
        var attempts = new ProviderAttempts();
        try
        {
            Guid manifestId;
            JsonNode frozen;
            string frozenHash;
            Guid decoyJobId;
            using (var factory = Factory(dataRoot, attempts))
            using (var client = factory.CreateClient())
            {
                var hall = await SetUpHallAsync(client);
                Evidence("setup", new { hall.ShotId, hall.DurationFrames, hall.FramesPerSecond, takeJob = hall.TakeJobId, startDraft = hall.StartCandidateId, attempts = attempts.Count });
                Assert.Equal((120, 24), (hall.DurationFrames, hall.FramesPerSecond));
                Assert.Equal(0, attempts.Count);

                await TurnOnAsync(client);
                var plan = await PlanAsync(client, hall.ShotId, hall.StartCandidateId);
                Assert.Null(plan.Refusal);
                Assert.Equal(hall.TakeJobId, plan.Take!.JobId);
                Assert.False(plan.Reencode);
                Assert.Equal(120, plan.ReferenceFrames);
                // H3 reads the guide on its 17k+5 grid: 17 x 6 + 5 = 107 of 120.
                Assert.Equal(107, plan.FramesRead);
                Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>"], plan.Pictures.Select(item => item.Tag));
                Assert.Equal(["Start frame", "Actor", "Coat"], plan.Pictures.Select(item => item.Name));

                // Freeze HALL-010 once.
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                using (var prepared = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/blockout-motion",
                    new PrepareBlockoutMotionRequest(shot.Version, Direction, FirstFrameCandidateId: hall.StartCandidateId, TakeId: "hall-010"), RenderFromBlockoutTests.WebJson))
                {
                    Assert.True(prepared.StatusCode == HttpStatusCode.OK, await prepared.Content.ReadAsStringAsync());
                    var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
                    Assert.False(manifest.ProviderCallMade);
                    manifestId = manifest.Id;
                    frozenHash = manifest.ManifestHash;
                }
                frozen = await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifestId);
                var follow = frozen["followBlockout"]!;
                Evidence("frozen", new
                {
                    manifestId, frozenHash, takeJob = follow["take"]!["jobId"]!.GetValue<Guid>(), takeAsset = follow["take"]!["assetId"]!.GetValue<Guid>(),
                    takeHash = follow["take"]!["contentHash"]!.GetValue<string>(), binding = follow["take"]!["bindingId"]!.GetValue<Guid>(),
                    referenceFrames = follow["referenceVideo"]!["frameCount"]!.GetValue<int>(), framesRead = follow["framesRead"]!.GetValue<int>(),
                    pictures = follow["pictures"]!.AsArray().Select(item => $"{item!["tag"]} {item["role"]}").ToArray(),
                    topLevelKeys = frozen.AsObject().Select(pair => pair.Key).ToArray(), attempts = attempts.Count,
                });
                Assert.Equal(hall.TakeJobId, follow["take"]!["jobId"]!.GetValue<Guid>());
                Assert.Equal(120, follow["referenceVideo"]!["frameCount"]!.GetValue<int>());
                Assert.Equal(107, follow["framesRead"]!.GetValue<int>());
                // The creative brief carries direction, never a destination's settings.
                var frozenText = frozen.ToJsonString();
                Assert.Contains("The right hand closes at 1.75 seconds", frozenText);
                foreach (var word in ProfileOnlyWords) Assert.DoesNotContain(word, frozenText);
                // Planning and freezing attempt no provider call and no upload.
                Assert.Equal(0, attempts.Count);

                // Preflight of the frozen packet on its own engine, then on an image-only engine.
                var motionCheck = await PreflightAsync(client, manifestId, Motion);
                var afterMotionPreflight = attempts.Requests;
                var imageCheck = await PreflightAsync(client, manifestId, ImageOnlyEngine);
                Evidence("preflight-motion", new { motionCheck.Ready, checks = motionCheck.Checks.Select(check => $"{check.State}: {check.Title} — {check.Detail}"), attempts = attempts.Count, requests = attempts.Requests });
                Evidence("preflight-image-only", new { imageCheck.Ready, checks = imageCheck.Checks.Select(check => $"{check.State}: {check.Title} — {check.Detail}"), attempts = attempts.Count });
                Assert.Contains(motionCheck.Checks, check => check.Title == "Prepared for this engine" && check.State == "Pass");
                Assert.Contains(motionCheck.Checks, check => check.Title == "Blockout take is the one it was prepared with" && check.State == "Pass"
                    && check.Detail.Contains("H3 reads the first 107", StringComparison.Ordinal));
                Assert.False(imageCheck.Ready);
                Assert.Contains(imageCheck.Checks, check => check.Title == "Prepared for this engine" && check.State != "Pass");
                // Not provider-silent: H3 preflight asks the configured ComfyUI,
                // read-only, whether each node class exists and how much GPU
                // memory is free. Here that is the dead test endpoint and every
                // attempt is refused in-process. The image-only preflight asks nothing.
                Assert.Equal(19, afterMotionPreflight.Length);
                Assert.All(afterMotionPreflight, request => Assert.Matches(@"^GET http://127\.0\.0\.1:1/(object_info/\w+|system_stats)$", request));
                Assert.Equal(18, afterMotionPreflight.Count(request => request.Contains("/object_info/", StringComparison.Ordinal)));
                Assert.Equal(afterMotionPreflight.Length, attempts.Count);
                // Unanswered, those checks are "Review", not "Block", so the packet still reads Ready.
                Assert.True(motionCheck.Ready);
                Assert.Contains(motionCheck.Checks, check => check.Title == "ComfyUI has this workflow's nodes and models" && check.State == "Review");

                // The image-only engine is refused at dispatch, before anything queues.
                var (jobsBefore, manifestsBefore, _) = await RenderFromBlockoutTests.CountWorkAsync(factory);
                using (var refused = await client.PostAsJsonAsync($"/api/manifests/{manifestId}/dispatch", new DispatchManifestRequest(frozenHash, ImageOnlyEngine)))
                {
                    var body = await refused.Content.ReadAsStringAsync();
                    Evidence("dispatch-image-only", new { status = (int)refused.StatusCode, body, attempts = attempts.Count });
                    Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                    Assert.Contains("follows the blockout take", body);
                }
                var afterRefusal = await RenderFromBlockoutTests.CountWorkAsync(factory);
                Assert.Equal((jobsBefore, manifestsBefore), (afterRefusal.Jobs, afterRefusal.Manifests));
                Assert.Equal(afterMotionPreflight.Length, attempts.Count);

                // The decoy: the artist renders the blockout still and its take
                // again, so a newer completed take of HALL-010 exists.
                var shotNow = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var sceneNow = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{hall.SceneId}", RenderFromBlockoutTests.WebJson))!;
                var decoy = await RenderTakeAsync(client, hall.SceneId, sceneNow.Version, shotNow.Id);
                decoyJobId = decoy.TakeJobId;
                var after = await PlanAsync(client, hall.ShotId, hall.StartCandidateId);
                Evidence("decoy", new { decoyJobId, decoyBinding = decoy.BindingId, currentSelectorPicks = after.Take?.JobId, refusal = after.Refusal, frozenTake = hall.TakeJobId, attempts = attempts.Count });
                // Today's selector takes the newest finished take, so a fresh
                // preparation would follow the decoy. The plan wants the
                // reviewed source pinned instead (V01).
                Assert.Equal(decoyJobId, after.Take!.JobId);
                Assert.NotEqual(hall.TakeJobId, after.Take.JobId);
                // The packet already frozen keeps the take it was prepared with.
                var reread = await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifestId);
                Assert.Equal(frozen.ToJsonString(), reread.ToJsonString());
                Assert.Equal(afterMotionPreflight.Length, attempts.Count);
                var afterDecoy = await PreflightAsync(client, manifestId, Motion);
                Evidence("preflight-motion-after-decoy", new { afterDecoy.Ready, checks = afterDecoy.Checks.Select(check => $"{check.State}: {check.Title} — {check.Detail}"), attempts = attempts.Count });
                Assert.Contains(afterDecoy.Checks, check => check.Title == "Blockout take is the one it was prepared with" && check.State == "Pass");
                // Nothing in preflight names the newer take.
                Assert.DoesNotContain(afterDecoy.Checks, check => check.Detail.Contains(decoyJobId.ToString(), StringComparison.OrdinalIgnoreCase));
            }

            // Close the studio and open it again on the same data root.
            using (var reopened = Factory(dataRoot, attempts))
            using (var client = reopened.CreateClient())
            {
                var reread = await RenderFromBlockoutTests.ManifestJsonAsync(reopened, manifestId);
                Assert.Equal(frozen.ToJsonString(), reread.ToJsonString());
                var summary = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio", RenderFromBlockoutTests.WebJson))!;
                Assert.Contains(summary.Jobs, job => job.Id == decoyJobId);
            }

            Evidence("attempts", new { total = attempts.Count, requests = attempts.Requests });
            // Two H3 preflights, 19 read-only questions each; the restart added none.
            // No request was a submission, an upload, a queue read or an interrupt.
            Assert.Equal(38, attempts.Count);
            Assert.All(attempts.Requests, request => Assert.StartsWith("GET http://127.0.0.1:1/", request));
            Assert.DoesNotContain(attempts.Requests, request => request.Contains("/prompt") || request.Contains("/upload") || request.Contains("/queue") || request.Contains("/interrupt") || request.Contains("/history"));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public void CurrentH3RulesReadOneHundredSevenOfOneHundredTwentyAndTheGraphTrimsBackToTheShotLength()
    {
        // The production frame rules, at HALL-010's length.
        Assert.Equal(124, BlockoutMotion.AlignedLength(120));
        Assert.Equal(107, BlockoutMotion.FramesRead(120, 120));
        Assert.Equal(124, BlockoutMotion.FramesRead(124, 120));
        Assert.Equal(120, BlockoutMotion.ReferenceFrames(120, 24));
        Assert.Null(BlockoutMotion.CheckLength(120, 24));
        Assert.Null(BlockoutMotion.CheckLength(124, 24));

        // The checked-in graph: a declaration, not the resolved job or the loaded weights.
        var graph = File.ReadAllText(WorkflowPath("h3-video-reference.json"));
        Assert.Contains("\"minimax_h3_fl2va_pruned_int8_convrot.safetensors\"", graph);
        Assert.DoesNotContain("ref2va", graph);
        Assert.Contains("\"class_type\": \"MiniMaxH3ReferenceToVideo\"", graph);
        Assert.Contains("\"length\": {{VIDEO_LENGTH}}", graph);
        // H3 renders its aligned length; ImageFromBatch trims back to the frozen shot length.
        Assert.Contains("\"class_type\": \"ImageFromBatch\"", graph);
        Assert.Contains("\"image\": [\"17\", 0], \"batch_index\": 0, \"length\": {{VIDEO_LENGTH}}", graph);
        Assert.Contains("Silent by design", graph);
        Evidence("graph", new { file = "workflows/h3-video-reference.json", sha256 = Hash(Encoding.UTF8.GetBytes(graph.ReplaceLineEndings("\n"))), weights = "minimax_h3_fl2va_pruned_int8_convrot.safetensors", node = "MiniMaxH3ReferenceToVideo" });
    }

    // ---------------------------------------------------------------------
    // PROPOSED FIXTURE (test-only; not production behavior)

    [Fact]
    public void ProposedFixtureThreeDestinationsPlanTheSameSourceAndOnlyTheirDestinationPartsDiffer()
    {
        var vector = Vector();
        var source = new PinnedSource(Guid.Parse("10101010-0000-4000-8000-000000000010"), Guid.Parse("10101010-0000-4000-8000-000000000011"),
            Guid.Parse("10101010-0000-4000-8000-000000000012"), SyntheticGuideHash(SyntheticGuide()), 0, 120);
        var intent = NeutralIntent.From(vector, Direction, source);
        var intentJson = intent.Serialize();

        // Profile expectations and the replay probe never reach the creative input.
        foreach (var word in ProfileOnlyWords) Assert.DoesNotContain(word, intentJson);
        var cheaper = Profiles.Muse with { InputUsdCentsPerSecond = 1, OutputUsdCentsPerSecond = 1 };
        Assert.Equal(intent.Digest, NeutralIntent.From(vector, Direction, source).Digest);
        Assert.NotEqual(Planner.Plan(intent, Profiles.Muse).EstimatedUsdCents, Planner.Plan(intent, cheaper).EstimatedUsdCents);
        var otherReplay = JsonNode.Parse(vector.ToJsonString())!;
        otherReplay["replayProbe"]!["sampleRateHz"] = 30;
        otherReplay["profileExpectations"]!["museVideo2"]!["estimatedUsdCents"] = 1;
        var replayed = NeutralIntent.From(otherReplay, Direction, source);
        Assert.Equal(intentJson, replayed.Serialize());
        Assert.Equal(intent.Digest, replayed.Digest);

        var h3 = Planner.Plan(intent, Profiles.H3);
        var padded = Planner.Plan(intent, Profiles.H3, holdTailFrames: 4);
        var muse = Planner.Plan(intent, Profiles.Muse);
        var imageOnly = Planner.Plan(intent, Profiles.ImageOnly);
        foreach (var plan in new[] { h3, padded, muse, imageOnly })
        {
            Evidence($"plan-{plan.Profile}{(plan == padded ? "-padded" : "")}", plan);
            Assert.Equal(intent.Digest, plan.IntentDigest);
            Assert.Equal(source, plan.Source);
            Assert.Equal(0, plan.SpentUsdCents);
            Assert.DoesNotContain(plan.Sends, media => media.Kind == "audio" || media.HasAudio);
        }
        var expected = vector["profileExpectations"]!;

        // H3: 107 of 120 guide frames reach the model; frames 107-119 have no direct guidance.
        Assert.Equal("Ready", h3.Status);
        Assert.Equal(expected["h3"]!["rawRead"]!.GetValue<int>(), h3.GuideFramesRead);
        Assert.Equal((107, 120), h3.UnguidedFrames);
        Assert.Equal(expected["h3"]!["deliveryFrames"]!.GetValue<int>(), h3.DeliveryFrames);
        // Holding the final image four more frames on a derivative exposes all 124; delivery stays [0, 120).
        Assert.Equal(expected["h3"]!["paddedRead"]!.GetValue<int>(), padded.GuideFramesRead);
        Assert.Null(padded.UnguidedFrames);
        Assert.Equal(120, padded.DeliveryFrames);
        Assert.NotEqual(h3.Sends.Single(media => media.Role == "guide").ContentHash, padded.Sends.Single(media => media.Role == "guide").ContentHash);

        // Muse Video 2: one silent 5 s guide plus one 5 s output at 8 cents a second each.
        var museExpected = expected["museVideo2"]!;
        Assert.Equal("Ready", muse.Status);
        Assert.Equal(museExpected["estimatedUsdCents"]!.GetValue<int>(), muse.EstimatedUsdCents);
        Assert.Equal(240, 3 * muse.EstimatedUsdCents!.Value);
        Assert.Equal((museExpected["width"]!.GetValue<int>(), museExpected["height"]!.GetValue<int>(), museExpected["fps"]!.GetValue<int>(), museExpected["duration"]!.GetValue<int>()),
            (muse.Width, muse.Height, muse.FramesPerSecond, muse.Seconds));
        Assert.Equal(["guide", "look", "cast"], muse.Sends.Select(media => media.Role));
        Assert.True(muse.Sends.Single(media => media.Role == "guide").Silent);
        Assert.Null(muse.Seed);
        Assert.Contains("no selectable seed", muse.Omissions);

        // Image-only: an explicit refusal, nothing sent, no still fallback.
        Assert.Equal("Unavailable", imageOnly.Status);
        Assert.Equal(expected["imageOnly"]!["followMotion"]!.GetValue<string>(), imageOnly.FollowMotion);
        Assert.Contains("cannot follow a performance", imageOnly.Reason);
        Assert.Empty(imageOnly.Sends);
        Assert.Null(imageOnly.EstimatedUsdCents);

        // The destinations differ only in their own plans: no two share a plan digest.
        Assert.Equal(4, new[] { h3, padded, muse, imageOnly }.Select(plan => plan.Digest).Distinct().Count());
    }

    [Fact]
    public void ProposedFixtureHoldingTheFinalImageFourFramesLeavesTheOriginalGuideUntouched()
    {
        var original = SyntheticGuide();
        var before = SyntheticGuideHash(original);
        var derivative = Planner.HoldFinalFrame(original, 4);
        Assert.Equal(120, original.Count);
        Assert.Equal(before, SyntheticGuideHash(original));
        Assert.Equal(124, derivative.Count);
        Assert.Equal(original, derivative.Take(120));
        Assert.All(derivative.Skip(120), frame => Assert.Equal(original[119], frame));
        Assert.NotEqual(before, SyntheticGuideHash(derivative));
        // The frames H3 reads, by index: raw stops before 107; padded reaches the last original frame and its held copies.
        Assert.Equal(106, BlockoutMotion.FramesRead(original.Count, 120) - 1);
        Assert.Equal(123, BlockoutMotion.FramesRead(derivative.Count, 120) - 1);
        Evidence("derivative", new { originalFrames = original.Count, originalHash = before, derivativeFrames = derivative.Count, derivativeHash = SyntheticGuideHash(derivative), label = "synthetic frames, not decoded media" });
    }

    // ---------------------------------------------------------------------
    // Proposed fixture types. They model section 5's objects only as far as
    // P00 needs, and they live in the tests on purpose.

    private sealed record PinnedSource(Guid RenderJobId, Guid AssetId, Guid BindingId, string ContentHash, int FromFrame, int ToFrame);

    private sealed record NeutralIntent(string Case, int RateNumerator, int RateDenominator, int[] Frames, JsonNode Beats, JsonNode Events,
        JsonNode Contacts, string[] Locked, string[] Flexible, string Direction, PinnedSource Source)
    {
        public static NeutralIntent From(JsonNode vector, string direction, PinnedSource source) => new(
            vector["case"]!.GetValue<string>(), vector["rate"]!["numerator"]!.GetValue<int>(), vector["rate"]!["denominator"]!.GetValue<int>(),
            [.. vector["frames"]!.AsArray().Select(item => item!.GetValue<int>())],
            vector["beats"]!.DeepClone(), vector["events"]!.DeepClone(), vector["contacts"]!.DeepClone(),
            [.. vector["locked"]!.AsArray().Select(item => item!.GetValue<string>())],
            [.. vector["flexible"]!.AsArray().Select(item => item!.GetValue<string>())], direction, source);

        public string Serialize() => JsonSerializer.Serialize(this);
        [System.Text.Json.Serialization.JsonIgnore] public string Digest => Hash(Encoding.UTF8.GetBytes(Serialize()));
        public int FrameCount => Frames[1] - Frames[0];
        public int Seconds => FrameCount * RateDenominator / RateNumerator;
    }

    private sealed record Profile(string Id, string Locality, bool FollowsGuideVideo, int? Width, int? Height, int FramesPerSecond,
        int MinGuideSeconds, int MaxSeconds, int? InputUsdCentsPerSecond, int? OutputUsdCentsPerSecond, string? PricingDate, bool Seed);

    private static class Profiles
    {
        // Local ComfyUI H3: frames are read on the 17k+5 grid by the production rule.
        public static readonly Profile H3 = new("h3", "local", true, null, null, 24, 2, 15, 0, 0, null, true);
        // Meta Muse Video 2 at the plan's snapshot of the rate card, dated 17 December 2026.
        public static readonly Profile Muse = new("museVideo2", "cloud", true, 1280, 720, 24, 4, 30, 8, 8, "2026-12-17", false);
        // A fictional destination that accepts still images only.
        public static readonly Profile ImageOnly = new("imageOnly", "cloud", false, 1024, 1024, 0, 0, 0, null, null, null, false);
    }

    private sealed record PlannedMedia(string Role, string Kind, string ContentHash, bool Silent, bool HasAudio);

    private sealed record VideoPlan(string Profile, string Status, string IntentDigest, PinnedSource Source, PlannedMedia[] Sends,
        int GuideFramesRead, (int From, int To)? UnguidedFrames, int DeliveryFrames, int? Width, int? Height, int FramesPerSecond, int Seconds,
        int? EstimatedUsdCents, int SpentUsdCents, long? Seed, string FollowMotion, string? Reason, string[] Omissions)
    {
        [System.Text.Json.Serialization.JsonIgnore] public string Digest => Hash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this)));
    }

    private static class Planner
    {
        public static List<string> HoldFinalFrame(IReadOnlyList<string> frames, int count) => [.. frames, .. Enumerable.Repeat(frames[^1], count)];

        public static VideoPlan Plan(NeutralIntent intent, Profile profile, int holdTailFrames = 0)
        {
            if (!profile.FollowsGuideVideo)
                return new(profile.Id, "Unavailable", intent.Digest, intent.Source, [], 0, null, 0, profile.Width, profile.Height, 0, 0, null, 0, null,
                    "unavailable", "This destination accepts still images only, so it cannot follow a performance. Explore from a still is a separate action with its own brief.", []);

            var guide = SyntheticGuide();
            var sentGuide = holdTailFrames > 0 ? HoldFinalFrame(guide, holdTailFrames) : guide;
            var guideHash = holdTailFrames > 0 ? SyntheticGuideHash(sentGuide) : intent.Source.ContentHash;
            if (profile.Id == "h3")
            {
                var read = BlockoutMotion.FramesRead(sentGuide.Count, intent.FrameCount);
                (int, int)? unguided = read < intent.FrameCount ? (read, intent.FrameCount) : null;
                return new(profile.Id, "Ready", intent.Digest, intent.Source,
                    [new("guide", "video", guideHash, true, false), new("start", "image", "start-draft", false, false), new("cast", "image", "cast-1", false, false)],
                    read, unguided, intent.FrameCount, null, null, profile.FramesPerSecond, intent.Seconds, 0, 0, 1, "guidance", null,
                    unguided is null ? [] : [$"frames {read}-{intent.FrameCount - 1} have no direct guidance"]);
            }

            var seconds = intent.Seconds;
            var cents = profile.InputUsdCentsPerSecond!.Value * seconds + profile.OutputUsdCentsPerSecond!.Value * seconds;
            var derivedGuide = Hash(Encoding.UTF8.GetBytes($"{guideHash}:{profile.Width}x{profile.Height}@{profile.FramesPerSecond}:silent"));
            return new(profile.Id, "Ready", intent.Digest, intent.Source,
                [new("guide", "video", derivedGuide, true, false), new("look", "image", "look-1", false, false), new("cast", "image", "cast-1", false, false)],
                intent.FrameCount, null, intent.FrameCount, profile.Width, profile.Height, profile.FramesPerSecond, seconds, cents, 0, null, "guidance", null,
                ["no selectable seed", "returned audio is archived and muted on the editing copy"]);
        }
    }

    private static List<string> SyntheticGuide() => [.. Enumerable.Range(0, 120).Select(index => Hash(Encoding.UTF8.GetBytes($"HALL-010 synthetic guide frame {index}")))];
    private static string SyntheticGuideHash(IReadOnlyList<string> frames) => Hash(Encoding.UTF8.GetBytes(string.Join("\n", frames)));

    private static JsonNode Vector()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "fixtures", "performance", "hall-010.performance-test.json");
            if (File.Exists(candidate)) return JsonNode.Parse(File.ReadAllText(candidate))!;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("fixtures/performance/hall-010.performance-test.json was not found above the test output directory.");
    }

    private static string WorkflowPath(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "workflows", fileName);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"workflows/{fileName} was not found above the test output directory.");
    }

    // ---------------------------------------------------------------------
    // HALL-010 through the production path, with no generator involved.

    internal sealed record Hall(Guid ShotId, int DurationFrames, int FramesPerSecond, Guid SceneId, Guid BindingId, Guid TakeJobId, Guid StartCandidateId);

    internal static async Task<Hall> SetUpHallAsync(HttpClient client)
    {
        var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
        Assert.Equal(24, project.FramesPerSecond);
        var look = await RenderFromBlockoutTests.AuthorityAsync(client, "Hall look", "Style");
        var actor = await RenderFromBlockoutTests.AuthorityAsync(client, "Actor", "Character");
        var coat = await RenderFromBlockoutTests.AuthorityAsync(client, "Coat", "Wardrobe");
        // The finished start draft is an imported picture attached when the shot is made: no generation.
        var draft = await AssetUploads.ImageAsync(client, "hall-010-start-draft.png");
        using var created = await client.PostAsJsonAsync("/api/shots", new CreateShotRequest(
            "HALL-010", "A noise behind the door", "The character means to enter. A knock changes their mind.", 120,
            "Locked three-quarter shot", "Reach, pause at the knock, withdraw.", [look], ["The door stays closed."], draft.Id));
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var shot = (await created.Content.ReadFromJsonAsync<ShotSummary>())!;
        var candidates = (await client.GetFromJsonAsync<CandidateVersionSummary[]>($"/api/shots/{shot.Id}/candidates", RenderFromBlockoutTests.WebJson))!;
        var start = candidates.Single(item => item.AssetId == draft.Id);

        using var sceneCreated = await client.PostAsJsonAsync("/api/scenes", new { name = "Hall" });
        sceneCreated.EnsureSuccessStatusCode();
        var sceneId = (await sceneCreated.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
        // A synthetic take needs something that moves; the door stays shut, so a knocker swings.
        using var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Hall",
            new SceneCameraSummary(0.6, 0.15, 5, [0, 1, 0], 40), new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4),
            [
                SceneBlockingTests.Instance("Actor", [0, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking",
                    IdentityMode: "Exact character", CharacterReferenceId: actor, WardrobeReferenceId: coat)),
                SceneBlockingTests.Instance("Door", [0.9, 1, -0.4], [0, 0, 0], new ScenePlaceholderSummary("Box", [0.9, 2, 0.08])),
                SceneBlockingTests.Instance("Knocker", [0.9, 1.5, -0.3], [0, 0, 0], new ScenePlaceholderSummary("Box", [0.05, 0.12, 0.03]))
                    with { Motion = new SceneRigidMotionSummary([0.9, 1.56, -0.3], "X", 0, 0.4, 2, true) },
            ]));
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;

        var take = await RenderTakeAsync(client, sceneId, scene.Version, shot.Id);
        return new(shot.Id, shot.DurationFrames, project.FramesPerSecond, sceneId, take.BindingId, take.TakeJobId, start.Id);
    }

    /// <summary>The artist renders the shot's blockout still, approves it, then renders its animated take frame by frame.</summary>
    internal static async Task<(Guid BindingId, Guid TakeJobId)> RenderTakeAsync(HttpClient client, Guid sceneId, int sceneVersion, Guid shotId)
    {
        var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
        var shot = await RenderFromBlockoutTests.ShotAsync(client, shotId);
        using var still = await SceneBlockingTests.RenderStillAsync(client, sceneId, shot.Id, sceneVersion, shot.Version,
            new SceneCameraSummary(0.6, 0.15, 5, [0, 1, 0], 40), shot.DurationFrames / (double)project.FramesPerSecond,
            SceneBlockingTests.PngHeader(project.DeliveryWidth, project.DeliveryHeight));
        Assert.True(still.IsSuccessStatusCode, await still.Content.ReadAsStringAsync());
        var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
        using (var ratified = await client.PostAsJsonAsync($"/api/shots/{shot.Id}/ratify", new RatifyRequest(binding.ShotVersion, "The blockout still is the approved staging.")))
            Assert.True(ratified.IsSuccessStatusCode, await ratified.Content.ReadAsStringAsync());
        using var prepare = await client.PostAsJsonAsync($"/api/scenes/{sceneId}/shot-renders", new PrepareSceneRenderRequest(binding.Id));
        Assert.True(prepare.IsSuccessStatusCode, await prepare.Content.ReadAsStringAsync());
        var render = (await prepare.Content.ReadFromJsonAsync<SceneRenderSummary>())!;
        Assert.Equal(shot.DurationFrames, render.FrameCount);
        Assert.Equal(24, render.FramesPerSecond);
        for (var index = 0; index < render.FrameCount; index++)
        {
            var png = SceneBlockingTests.PngHeader(render.Width, render.Height);
            png[^1] = (byte)index;
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(png);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            content.Add(file, "file", $"frame-{index:000000}.png");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scene-renders/{render.JobId}/frames/{index}") { Content = content };
            request.Headers.Add("X-Storyboard-Studio", "1");
            using var uploaded = await client.SendAsync(request);
            Assert.True(uploaded.IsSuccessStatusCode, await uploaded.Content.ReadAsStringAsync());
        }
        using var complete = await client.PostAsync($"/api/scene-renders/{render.JobId}/complete", null);
        Assert.True(complete.IsSuccessStatusCode, await complete.Content.ReadAsStringAsync());
        var completed = (await complete.Content.ReadFromJsonAsync<SceneRenderSummary>())!;
        Assert.Equal(JobState.Completed, completed.State);
        return (binding.Id, completed.JobId);
    }

    internal static async Task TurnOnAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/setup/generation")
        {
            Content = JsonContent.Create(new GenerationSetupChange("http://127.0.0.1:1/", false, false, false, ComfyUiBlockoutMotionEnabled: true)),
        };
        request.Headers.Add("X-Storyboard-Studio", "1");
        using var saved = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    private static async Task<BlockoutMotionPlanSummary> PlanAsync(HttpClient client, Guid shotId, Guid startCandidateId)
        => (await client.GetFromJsonAsync<BlockoutMotionPlanSummary>($"/api/shots/{shotId}/blockout-motion?startCandidateId={startCandidateId}", RenderFromBlockoutTests.WebJson))!;

    private static async Task<GenerationPreflightSummary> PreflightAsync(HttpClient client, Guid manifestId, string adapterId)
        => (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{manifestId}/preflight?adapterId={adapterId}", RenderFromBlockoutTests.WebJson))!;

    internal static StudioApiFactory Factory(string dataRoot, ProviderAttempts attempts, Action<IServiceCollection>? more = null) =>
        new(dataRoot, deleteDataRoot: false, startGenerationWorker: false, configureServices: services =>
        {
            // Every HTTP client the application builds counts the attempt and is refused.
            services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => new RefuseAndCount(attempts)));
            services.RemoveAll<ISceneVideoEncoder>();
            services.AddSingleton<ISceneVideoEncoder>(new SyntheticTakeEncoder());
            more?.Invoke(services);
        });

    private void Evidence(string step, object value) =>
        output.WriteLine(JsonSerializer.Serialize(new { p00 = "video", step, value }));

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    internal sealed class ProviderAttempts
    {
        private readonly ConcurrentQueue<string> requests = new();
        public int Count => requests.Count;
        public string[] Requests => [.. requests];
        public void Add(HttpRequestMessage request) => requests.Enqueue($"{request.Method} {request.RequestUri}");
    }

    internal sealed class RefuseAndCount(ProviderAttempts attempts) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            attempts.Add(request);
            throw new HttpRequestException("P00 runs offline: every provider and network call is refused.");
        }
    }

    /// <summary>Stands in for FFmpeg's scene encoder: one small, distinct movie per take.</summary>
    internal sealed class SyntheticTakeEncoder : ISceneVideoEncoder
    {
        private int takes;

        public Task<SceneVideoEncoderReadiness> InspectAsync(CancellationToken cancellationToken)
            => Task.FromResult(new SceneVideoEncoderReadiness(true, "test-ffmpeg 1", "Test encoder ready."));

        public async Task<SceneVideoEncodeResult> EncodeAsync(SceneVideoEncodeRequest request, CancellationToken cancellationToken)
        {
            Assert.Equal(request.FrameCount, Directory.GetFiles(request.FramesDirectory, "frame-*.png").Length);
            var marker = $"hall-010-take-{request.FrameCount}-{Interlocked.Increment(ref takes)}";
            var bytes = new byte[16 + marker.Length];
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0, 4), 16);
            Encoding.ASCII.GetBytes("ftypisom").CopyTo(bytes, 4);
            Encoding.ASCII.GetBytes(marker).CopyTo(bytes, 16);
            await File.WriteAllBytesAsync(request.OutputPath, bytes, cancellationToken);
            return new(true, "test-ffmpeg 1", "Test movie encoded.");
        }
    }
}
