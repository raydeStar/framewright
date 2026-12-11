using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// B09: Follow blockout motion sends the shot's animated blockout take to H3's
/// reference-to-video node as &lt;Video 1&gt;, the finished start draft as
/// &lt;Picture 1&gt;, and the cast's pictures after it, in tag order. The take
/// is checked for length and re-encoded to 24 fps when it is not, the packet
/// freezes all of it, only the follow-motion engine can make it, and nothing is
/// sent before the artist's Generate. B10: a reviewed take promotes to Max on
/// that engine with the same frozen inputs. Every ComfyUI here is a stand-in on
/// a loopback port.
/// </summary>
public sealed class BlockoutMotionTests
{
    private const string Gpt = "openai-gpt-image";
    private const string Motion = ComfyUiBlockoutMotionAdapter.AdapterId;
    private const string H3 = ComfyUiVideoGenerationAdapter.AdapterId;
    private const string Brief = "The pilot turns to look at the harbour as the camera pushes in.";
    private static readonly string[] PictureSlots = ["ref_images.ref_image_0", "ref_images.ref_image_1", "ref_images.ref_image_2"];
    private static readonly bool[] Animated = [true];

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(6, 22)]
    [InlineData(22, 22)]
    [InlineData(48, 56)]
    [InlineData(60, 73)]
    [InlineData(124, 124)]
    public void H3RendersAtLeastFiveFramesOnItsGridOfSeventeen(int length, int aligned) => Assert.Equal(aligned, BlockoutMotion.AlignedLength(length));

    [Theory]
    [InlineData(48, 48, 39)]
    [InlineData(124, 124, 124)]
    [InlineData(200, 48, 56)]
    [InlineData(360, 360, 345)]
    [InlineData(4, 48, 0)]
    [InlineData(48, 4, 5)]
    public void H3ReadsNoMoreOfTheTakeThanItRendersRoundedDownToItsGrid(int referenceFrames, int length, int read)
        => Assert.Equal(read, BlockoutMotion.FramesRead(referenceFrames, length));

    [Theory]
    [InlineData(48, 24, 48)]
    [InlineData(60, 30, 48)]
    [InlineData(50, 25, 48)]
    [InlineData(25, 30, 20)]
    public void AnotherRateIsCountedAgainAtTwentyFourFramesASecond(int frames, int rate, int at24)
        => Assert.Equal(at24, BlockoutMotion.ReferenceFrames(frames, rate));

    [Theory]
    [InlineData(48, 24, null)]
    [InlineData(360, 24, null)]
    [InlineData(60, 30, null)]
    [InlineData(47, 24, "runs 1.96 seconds")]
    [InlineData(361, 24, "runs 15.04 seconds")]
    [InlineData(0, 24, "no readable length")]
    public void ATakeOutsideTwoToFifteenSecondsIsRefusedWithItsLength(int frames, int rate, string? refusal)
    {
        var reason = BlockoutMotion.CheckLength(frames, rate);
        if (refusal is null) Assert.Null(reason);
        else Assert.Contains(refusal, reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePromptNamesEveryInputByItsTagAndKeepsNoSound()
    {
        var prompt = BlockoutMotion.Prompt("  Turn to the harbour.  ", "A pilot on the quay.", ["is Pilot, the figure in the middle at the start.", "is what the figure in the middle wears: Flight jacket."]);
        Assert.StartsWith("Follow the camera move, timing, and blocking of <Video 1>.", prompt, StringComparison.Ordinal);
        Assert.Contains("never its look, colours, or shapes", prompt, StringComparison.Ordinal);
        Assert.Contains("\n<Picture 1> is the first frame", prompt, StringComparison.Ordinal);
        Assert.Contains("\n<Picture 2> is Pilot, the figure in the middle at the start.\n<Picture 3> is what the figure in the middle wears: Flight jacket.\n", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("<Picture 4>", prompt, StringComparison.Ordinal);
        Assert.Contains("\nMOTION: Turn to the harbour.\nSHOT: A pilot on the quay.", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("IN WORDS ONLY", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("SHOT CONSTRAINTS", prompt, StringComparison.Ordinal);
        Assert.EndsWith("Picture only: no dialogue, voices, music, or sound.", prompt, StringComparison.Ordinal);
        // An authority with no picture slot, and the shot's constraints, go as words.
        var worded = BlockoutMotion.Prompt("Turn.", "", [], ["Painterly look (Style) v1: Soft light. LOCKED: Keep it soft."], ["No smoke."]);
        Assert.Contains("\nMOTION: Turn.\n\nIN WORDS ONLY (no picture is sent for these; keep them):\n- Painterly look (Style) v1: Soft light. LOCKED: Keep it soft.\n\nSHOT CONSTRAINTS:\n- No smoke.\n\nPicture only:", worded, StringComparison.Ordinal);
        Assert.Equal(("on the left", "in the middle", "on the right"), (BlockoutMotion.Placement(0.2), BlockoutMotion.Placement(0.5), BlockoutMotion.Placement(0.8)));
    }

    [Fact]
    public void TheReEncodeDropsFramesEvenlyAndKeepsNoSoundOrMetadata()
    {
        var arguments = FfmpegVideoFrameRateConverter.BuildArguments("take.mp4", 24, 48, "out.mp4");
        Assert.Equal("fps=24", arguments[arguments.ToList().IndexOf("-vf") + 1]);
        Assert.Equal("48", arguments[arguments.ToList().IndexOf("-frames:v") + 1]);
        Assert.Contains("-an", arguments);
        Assert.Equal("-1", arguments[arguments.ToList().IndexOf("-map_metadata") + 1]);
        Assert.Contains("+bitexact", arguments);
        Assert.Equal(("take.mp4", "out.mp4"), (arguments[arguments.ToList().IndexOf("-i") + 1], arguments[^1]));
    }

    [Fact]
    public async Task AFollowMotionVideoSendsTheTakeAsVideoOneTheDraftAsPictureOneAndTheCastAfterAndReconnectsAfterARestart()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion", Guid.NewGuid().ToString("N"));
        var provider = new RenderFromBlockoutTests.StandInProviders();
        var encoder = new TakeEncoder();
        var converter = new RecordingConverter();
        await using var comfy = await MotionComfy.StartAsync();
        try
        {
            Setup setup;
            Guid jobId;
            string promptId;
            string framePrompt;
            using (var factory = Factory(dataRoot, provider, encoder, converter))
            using (var client = factory.CreateClient())
            {
                setup = await SetUpAsync(client, factory, framesPerSecond: null);
                Assert.Equal(24, setup.FramesPerSecond);

                // A shot with no take is told how to get one.
                var bare = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots[0];
                Assert.Contains("has no animated blockout take yet", (await PlanAsync(client, bare.Id)).Refusal, StringComparison.Ordinal);

                // Off by default: the plan reads, nothing prepares, and the engine is protected.
                var off = await PlanAsync(client, setup.ShotId);
                Assert.False(off.Enabled);
                Assert.Null(off.Refusal);
                var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
                using (var refused = await PrepareAsync(client, setup.ShotId, new(shot.Version, Brief)))
                {
                    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
                    Assert.Contains("turned off", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                Assert.Equal("Protected", (await EngineAsync(client)).State);

                // The grey still is never Picture 1.
                // (Both the approved still and the take's revision show it.)
                var stillCandidate = (await RenderFromBlockoutTests.CandidatesAsync(factory, setup.ShotId)).First(x => x.AssetId == setup.Binding.StillAssetId);
                Assert.Contains("grey blockout still", (await PlanAsync(client, setup.ShotId, stillCandidate.Id)).Refusal, StringComparison.Ordinal);

                await TurnOnAsync(client, comfy.Endpoint);
                Assert.Equal("Ready", (await EngineAsync(client)).State);

                // What it would send, read without saving anything.
                var work = await RenderFromBlockoutTests.CountWorkAsync(factory);
                var plan = await PlanAsync(client, setup.ShotId);
                Assert.Equal(work, await RenderFromBlockoutTests.CountWorkAsync(factory));
                Assert.True(plan.Enabled);
                Assert.Null(plan.Refusal);
                Assert.Equal((setup.TakeJobId, setup.TakeAssetId, setup.Binding.Id, 24, 48, 2.0),
                    (plan.Take!.JobId, plan.Take.AssetId, plan.Take.BindingId, plan.Take.FramesPerSecond, plan.Take.FrameCount, plan.Take.Seconds));
                Assert.False(plan.Reencode);
                Assert.Equal((48, 39), (plan.ReferenceFrames, plan.FramesRead));
                Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>"], plan.Pictures.Select(x => x.Tag));
                Assert.Equal([null, setup.Pilot, setup.Jacket], plan.Pictures.Select(x => x.ReferenceId));
                Assert.Equal(setup.DraftAssetId, plan.Pictures[0].AssetId);
                Assert.Equal(["Painterly look"], plan.TextOnly);

                // A changed shot, an empty brief, and Max are refused, and create nothing.
                Assert.Equal(HttpStatusCode.Conflict, (await PrepareAsync(client, setup.ShotId, new(shot.Version - 1, Brief))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, setup.ShotId, new(shot.Version, "  "))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, setup.ShotId, new(shot.Version, Brief, VideoQuality.Max))).StatusCode);
                Assert.Equal(work, await RenderFromBlockoutTests.CountWorkAsync(factory));

                // One frozen packet; the same take asked again finds it; nothing is sent.
                var manifest = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "first"));
                Assert.Equal(manifest.Id, (await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "first"))).Id);
                Assert.Equal(GenerationPurpose.Video, manifest.Purpose);
                Assert.Equal([setup.Pilot, setup.Jacket, setup.Look], manifest.Authorities.Select(x => x.Id));
                Assert.Contains("FOLLOW BLOCKOUT MOTION: the shot's animated blockout take is <Video 1> for H3's reference node, at 24 fps: 48 frames, of which H3 reads the first 39.",
                    manifest.CreativeBrief, StringComparison.Ordinal);
                Assert.Empty(comfy.Uploads);
                Assert.Empty(comfy.Prompts);
                Assert.Empty(converter.Calls);

                var take = await AssetAsync(factory, setup.TakeAssetId);
                var draft = await AssetAsync(factory, setup.DraftAssetId);
                var follow = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id))["followBlockout"]!;
                Assert.Equal(Motion, follow["adapterId"]!.GetValue<string>());
                Assert.Equal((setup.TakeJobId, setup.TakeAssetId, take.ContentHash, setup.Binding.Id, 24, 48),
                    (follow["take"]!["jobId"]!.GetValue<Guid>(), follow["take"]!["assetId"]!.GetValue<Guid>(), follow["take"]!["contentHash"]!.GetValue<string>(),
                     follow["take"]!["bindingId"]!.GetValue<Guid>(), follow["take"]!["framesPerSecond"]!.GetValue<int>(), follow["take"]!["frameCount"]!.GetValue<int>()));
                Assert.Equal((setup.TakeAssetId, take.ContentHash, 24, 48),
                    (follow["referenceVideo"]!["asset"]!["id"]!.GetValue<Guid>(), follow["referenceVideo"]!["asset"]!["contentHash"]!.GetValue<string>(),
                     follow["referenceVideo"]!["framesPerSecond"]!.GetValue<int>(), follow["referenceVideo"]!["frameCount"]!.GetValue<int>()));
                Assert.False(follow["reencoded"]!.GetValue<bool>());
                Assert.Equal(39, follow["framesRead"]!.GetValue<int>());
                var pictures = follow["pictures"]!.AsArray();
                Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>"], pictures.Select(x => x!["tag"]!.GetValue<string>()));
                Assert.Equal([null, setup.Pilot, setup.Jacket], pictures.Select(x => x!["referenceId"]?.GetValue<string>()));
                Assert.Equal((draft.Id, draft.ContentHash), (pictures[0]!["assetId"]!.GetValue<Guid>(), pictures[0]!["contentHash"]!.GetValue<string>()));
                framePrompt = follow["prompt"]!.GetValue<string>();
                Assert.StartsWith("Follow the camera move, timing, and blocking of <Video 1>.", framePrompt, StringComparison.Ordinal);
                Assert.Matches(@"\n<Picture 2> is Pilot, the figure (on the left|in the middle|on the right) at the start\.\n", framePrompt);
                Assert.Matches(@"\n<Picture 3> is what the figure (on the left|in the middle|on the right) wears: Flight jacket\.\n", framePrompt);
                Assert.Contains("\nMOTION: " + Brief + "\nSHOT: " + setup.Description, framePrompt, StringComparison.Ordinal);
                // The look has no picture slot, so it travels as words, as the dialog says.
                Assert.Contains("\nIN WORDS ONLY (no picture is sent for these; keep them):\n- Painterly look (Style) v1: Painterly look, as approved. LOCKED: Keep Painterly look consistent.", framePrompt, StringComparison.Ordinal);
                Assert.DoesNotContain("<Picture 4>", framePrompt, StringComparison.Ordinal);
                Assert.DoesNotContain("- Pilot (", framePrompt, StringComparison.Ordinal);
                Assert.Contains("\n\nSHOT CONSTRAINTS:\n- No smoke on the quay.\n\nPicture only:", framePrompt, StringComparison.Ordinal);

                // Preflight says which pictures go and which travel as text.
                var proof = await PreflightAsync(client, manifest.Id, Motion);
                Assert.True(proof.Ready, string.Join(" ", proof.Checks.Where(check => check.State != "Pass").Select(check => check.Title + ": " + check.Detail)));
                Assert.Contains(proof.Checks, check => check.Title == "Prepared for this engine" && check.State == "Pass");
                Assert.Contains(proof.Checks, check => check.Title == "Blockout take is the one it was prepared with" && check.State == "Pass"
                    && check.Detail.Contains("H3 reads the first 39", StringComparison.Ordinal));
                Assert.Contains(proof.Checks, check => check.Title == "ComfyUI has this workflow's nodes and models" && check.State == "Pass");
                Assert.Contains(proof.Checks, check => check.Title == "ComfyUI keeps GPU memory free for H3" && check.State == "Pass"
                    && check.Detail.Contains("--reserve-vram 4", StringComparison.Ordinal));
                Assert.Equal(("Sent as <Picture 2>.", "Sent as <Picture 3>.", "Travels as text only."),
                    (proof.References.Single(x => x.Id == setup.Pilot).Detail, proof.References.Single(x => x.Id == setup.Jacket).Detail, proof.References.Single(x => x.Id == setup.Look).Detail));
                Assert.Equal([setup.Pilot, setup.Jacket], proof.References.Where(x => x.WillBindVisually).Select(x => x.Id));
                var elsewhere = await PreflightAsync(client, manifest.Id, H3);
                Assert.False(elsewhere.Ready);
                Assert.Contains(elsewhere.Checks, check => check.Title == "Prepared for this engine" && check.State != "Pass");

                // Only the follow-motion engine makes it, and it makes nothing else.
                using (var wrongEngine = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, H3)))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, wrongEngine.StatusCode);
                    Assert.Contains("Only ComfyUI H3 · follow blockout motion can make it", await wrongEngine.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                using var ordinaryResponse = await client.PostAsJsonAsync($"/api/shots/{setup.ShotId}/video-manifests/prepare", new PrepareVideoManifestRequest(shot.Version, "An ordinary push in."));
                Assert.Equal(HttpStatusCode.OK, ordinaryResponse.StatusCode);
                var ordinary = (await ordinaryResponse.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
                Assert.Null(BlockoutMotion.Read(await ManifestTextAsync(factory, ordinary.Id)));
                using (var wrongPacket = await client.PostAsJsonAsync($"/api/manifests/{ordinary.Id}/dispatch", new DispatchManifestRequest(ordinary.ManifestHash, Motion)))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, wrongPacket.StatusCode);
                    Assert.Contains("makes only videos prepared with Follow blockout motion", await wrongPacket.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                Assert.Empty(comfy.Prompts);

                // Generate: ComfyUI holds the prompt while Framewright goes away.
                comfy.Hold = true;
                using var dispatched = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, Motion));
                Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
                var job = (await dispatched.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
                Assert.Equal(Motion, job.AdapterId);
                jobId = job.Id;
                promptId = await RecordedPromptAsync(factory, jobId);

                // The start draft, the cast in tag order, then the take: each its own bytes.
                Assert.Equal(4, comfy.Uploads.Count);
                Assert.Equal([draft.ContentHash, take.ContentHash], new[] { comfy.Uploads[0], comfy.Uploads[3] }.Select(x => Hash(x.Bytes)));
                Assert.Equal(["Pilot.png", "Flight jacket.png"], comfy.Uploads.Skip(1).Take(2).Select(x => x.FileName));
                var graph = JsonNode.Parse(Assert.Single(comfy.Prompts))!["prompt"]!.AsObject();
                Assert.Equal(comfy.Uploads.Select(x => x.StoredName), new[] { graph["5"]!, graph["6"]!, graph["7"]! }.Select(x => x["inputs"]!["image"]!.GetValue<string>()).Append(graph["9"]!["inputs"]!["file"]!.GetValue<string>()));
                // A shot with two cast pictures drops the third slot and its link.
                Assert.False(graph.ContainsKey("8"));
                var reference = graph["11"]!["inputs"]!.AsObject();
                Assert.Equal("MiniMaxH3ReferenceToVideo", graph["11"]!["class_type"]!.GetValue<string>());
                Assert.Equal(["5", "6", "7"], PictureSlots.Select(key => reference[key]![0]!.GetValue<string>()));
                Assert.False(reference.ContainsKey("ref_images.ref_image_3"));
                // The take reaches H3 at the generation's canvas, never its delivery size:
                // the first live run sent 3840 x 1608, and the text encoder overflowed the card.
                Assert.Equal("23", reference["ref_videos.ref_video_0"]![0]!.GetValue<string>());
                var scaled = graph["23"]!;
                Assert.Equal("ImageScale", scaled["class_type"]!.GetValue<string>());
                Assert.Equal("10", scaled["inputs"]!["image"]![0]!.GetValue<string>());
                Assert.Equal((reference["width"]!.GetValue<int>(), reference["height"]!.GetValue<int>()), (scaled["inputs"]!["width"]!.GetValue<int>(), scaled["inputs"]!["height"]!.GetValue<int>()));
                Assert.Equal(("area", "center"), (scaled["inputs"]!["upscale_method"]!.GetValue<string>(), scaled["inputs"]!["crop"]!.GetValue<string>()));
                Assert.Equal("4", reference["vae"]![0]!.GetValue<string>());
                // The node requires an audio VAE although the take is silent.
                Assert.Equal("22", reference["audio_vae"]![0]!.GetValue<string>());
                Assert.Equal(MotionComfy.AudioVae, graph["22"]!["inputs"]!["vae_name"]!.GetValue<string>());
                Assert.Equal(framePrompt, reference["prompt"]!.GetValue<string>());
                Assert.Equal(48, reference["length"]!.GetValue<int>());
                Assert.Equal(24, graph["20"]!["inputs"]!["fps"]!.GetValue<int>());
                Assert.Equal("storyboard-studio/h3-follow-low", graph["21"]!["inputs"]!["filename_prefix"]!.GetValue<string>());
                Assert.DoesNotContain("{{", graph.ToJsonString(), StringComparison.Ordinal);
            }

            // Framewright went away mid-job: its lease is left behind, as a crash leaves it.
            using (var closed = Factory(dataRoot, provider, encoder, converter, startGenerationWorker: false))
            {
                using var scope = closed.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var record = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == jobId);
                Assert.Equal(JobState.Running.ToString(), record.State);
                record.LeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            }

            comfy.Hold = false;
            using (var factory = Factory(dataRoot, provider, encoder, converter))
            using (var client = factory.CreateClient())
            {
                var done = await RenderFromBlockoutTests.WaitAsync(client, jobId);
                Assert.True(done.State == JobState.Completed, done.Error);
                // The same prompt, collected: nothing was uploaded or sent twice.
                Assert.Single(comfy.Prompts);
                Assert.Equal(4, comfy.Uploads.Count);
                using (var scope = factory.Services.CreateScope())
                    Assert.Equal(promptId, (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == jobId)).ProviderRequestId);
                var output = await AssetAsync(factory, done.OutputAssetId!.Value);
                Assert.Equal(AssetKind.Video.ToString(), output.Kind);
                Assert.Equal(Hash(MotionComfy.Video), output.ContentHash);
                // The take and the draft are untouched.
                Assert.Equal((await AssetAsync(factory, setup.TakeAssetId)).ContentHash, Hash(comfy.Uploads[3].Bytes));

                var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);

                // A take whose bytes changed after preparing is never sent.
                var second = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "second"));
                var take = await AssetAsync(factory, setup.TakeAssetId);
                await SetHashAsync(factory, take.Id, new string('0', 64));
                try
                {
                    var tampered = await PreflightAsync(client, second.Id, Motion);
                    Assert.False(tampered.Ready);
                    Assert.Contains(tampered.Checks, check => check.Title == "Blockout take is the one it was prepared with" && check.State != "Pass");
                    using var refused = await client.PostAsJsonAsync($"/api/manifests/{second.Id}/dispatch", new DispatchManifestRequest(second.ManifestHash, Motion));
                    if (refused.StatusCode == HttpStatusCode.Accepted)
                    {
                        var failed = await RenderFromBlockoutTests.WaitAsync(client, (await refused.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
                        Assert.Equal(JobState.Failed, failed.State);
                        Assert.Contains("The provider was not called", failed.Error, StringComparison.Ordinal);
                    }
                    Assert.Single(comfy.Prompts);
                    Assert.Equal(4, comfy.Uploads.Count);
                }
                finally { await SetHashAsync(factory, take.Id, take.ContentHash); }
            }
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AReviewedFollowMotionTakePromotesToMaxOnItsOwnEngineWithItsFrozenTakeAndIsDeliveredInRec709()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion", Guid.NewGuid().ToString("N"));
        var provider = new RenderFromBlockoutTests.StandInProviders();
        var probe = new UntaggedOutputProbe();
        var delivery = new RecordingDelivery();
        await using var comfy = await MotionComfy.StartAsync();
        try
        {
            using var factory = Factory(dataRoot, provider, new TakeEncoder(), new RecordingConverter(), probe: probe, delivery: delivery);
            using var client = factory.CreateClient();
            var setup = await SetUpAsync(client, factory, framesPerSecond: null);
            await TurnOnAsync(client, comfy.Endpoint);

            // A second draft becomes the shot's picture, and the take starts on
            // the first one, chosen in Generate video: the shot's saved endpoints
            // never name it, as on LAB-015.
            var current = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            using (var redrafted = await RenderFromBlockoutTests.RenderAsync(client, setup.Binding.Id, current.Version, Gpt))
            {
                Assert.True(redrafted.IsSuccessStatusCode, await redrafted.Content.ReadAsStringAsync());
                var draft = (await redrafted.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
                using var sent = await client.PostAsJsonAsync($"/api/manifests/{draft.Id}/dispatch", new DispatchManifestRequest(draft.ManifestHash, Gpt));
                var job = await RenderFromBlockoutTests.WaitAsync(client, (await sent.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
                Assert.True(job.State == JobState.Completed, job.Error);
            }
            var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            Assert.NotEqual(setup.DraftAssetId, shot.CurrentAssetId);
            Assert.Null(shot.VideoFirstFrameCandidateId);
            var firstDraft = (await RenderFromBlockoutTests.CandidatesAsync(factory, setup.ShotId)).Single(x => x.AssetId == setup.DraftAssetId);

            var high = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, VideoQuality.High, FirstFrameCandidateId: firstDraft.Id));
            Assert.Equal(setup.DraftAssetId, high.CompositionAssetId);
            using var dispatched = await client.PostAsJsonAsync($"/api/manifests/{high.Id}/dispatch", new DispatchManifestRequest(high.ManifestHash, Motion));
            var take = await RenderFromBlockoutTests.WaitAsync(client, (await dispatched.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
            Assert.True(take.State == JobState.Completed, take.Error);
            var reviewed = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            Assert.Null(reviewed.ProductionVideoAssetId);
            var highGraph = JsonNode.Parse(Assert.Single(comfy.Prompts))!["prompt"]!.AsObject();
            var promote = $"/api/shots/{setup.ShotId}/video-jobs/{take.Id}/promote";

            // The ordinary H3 engine would ignore the take: refused, nothing sent.
            using (var ordinary = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version)))
            {
                var said = await ordinary.Content.ReadAsStringAsync();
                Assert.True(ordinary.StatusCode == HttpStatusCode.BadRequest, said);
                Assert.Contains("Only ComfyUI H3 · follow blockout motion can make it", said, StringComparison.Ordinal);
            }
            // Switched off, the engine says so, and nothing is sent either.
            await TurnOnAsync(client, comfy.Endpoint, on: false);
            using (var off = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version, Motion)))
            {
                Assert.Equal(HttpStatusCode.Conflict, off.StatusCode);
                Assert.Contains("Follow blockout motion is off", await off.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            Assert.Single(comfy.Prompts);
            Assert.Empty(delivery.SourceHashes);

            await TurnOnAsync(client, comfy.Endpoint);

            // The packet froze the cast its figures name, which the shot does not
            // list, with the shot's own look. Approving one of them again after the
            // review refuses the take, and so does a reference the shot gained or
            // dropped since.
            await EditAsync(factory, async db => (await db.References.IgnoreQueryFilters().SingleAsync(x => x.Id == setup.Pilot)).CurrentVersion += 1);
            using (var recast = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version, Motion)))
            {
                Assert.Equal(HttpStatusCode.Conflict, recast.StatusCode);
                Assert.Contains("approved reference set changed", await recast.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            await EditAsync(factory, async db => (await db.References.IgnoreQueryFilters().SingleAsync(x => x.Id == setup.Pilot)).CurrentVersion -= 1);
            var harbour = await RenderFromBlockoutTests.AuthorityAsync(client, "Harbour", "Location");
            string listed = "";
            await EditAsync(factory, async db =>
            {
                var row = await db.Shots.IgnoreQueryFilters().SingleAsync(x => x.Id == setup.ShotId);
                listed = row.ReferenceIdsJson;
                row.ReferenceIdsJson = JsonSerializer.Serialize((JsonSerializer.Deserialize<string[]>(listed) ?? []).Append(harbour));
            });
            using (var added = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version, Motion)))
            {
                Assert.Equal(HttpStatusCode.Conflict, added.StatusCode);
                Assert.Contains("approved reference set changed", await added.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            await EditAsync(factory, async db => (await db.Shots.IgnoreQueryFilters().SingleAsync(x => x.Id == setup.ShotId)).ReferenceIdsJson = "[]");
            using (var dropped = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version, Motion)))
            {
                Assert.Equal(HttpStatusCode.Conflict, dropped.StatusCode);
                Assert.Contains("approved reference set changed", await dropped.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            await EditAsync(factory, async db => (await db.Shots.IgnoreQueryFilters().SingleAsync(x => x.Id == setup.ShotId)).ReferenceIdsJson = listed);
            Assert.Equal([setup.Look], JsonSerializer.Deserialize<string[]>(listed)!);
            // Without the cast read again, a follow take is not promoted at all.
            using (var scope = factory.Services.CreateScope())
            {
                var unread = await scope.ServiceProvider.GetRequiredService<StudioRepository>()
                    .PrepareVideoPromotionManifestAsync(setup.ShotId, take.Id, reviewed.Version, CancellationToken.None);
                Assert.Equal(RepositoryResultKind.Invalid, unread.Kind);
            }
            Assert.Single(comfy.Prompts);

            // On its own engine it renders at Max.
            using var promoted = await client.PostAsJsonAsync(promote, new PromoteVideoTakeRequest(reviewed.Version, Motion));
            Assert.True(promoted.StatusCode == HttpStatusCode.Accepted, await promoted.Content.ReadAsStringAsync());
            var maxJob = (await promoted.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
            Assert.Equal(Motion, maxJob.AdapterId);
            var done = await RenderFromBlockoutTests.WaitAsync(client, maxJob.Id);
            Assert.True(done.State == JobState.Completed, done.Error);

            // The same frozen take, pictures and prompt; only the quality moved.
            var source = await RenderFromBlockoutTests.ManifestJsonAsync(factory, high.Id);
            var max = await RenderFromBlockoutTests.ManifestJsonAsync(factory, done.ManifestId!.Value);
            Assert.True(JsonNode.DeepEquals(source["followBlockout"], max["followBlockout"]), "The Max packet changed the frozen follow-motion inputs.");
            Assert.Equal(("High", "Max"), (source["videoQuality"]!.GetValue<string>(), max["videoQuality"]!.GetValue<string>()));
            Assert.Equal(take.Id, max["promotedFromJobId"]!.GetValue<Guid>());

            Assert.Equal(2, comfy.Prompts.Count);
            var graph = JsonNode.Parse(comfy.Prompts[1])!["prompt"]!.AsObject();
            Assert.Equal((24, 32), (highGraph["14"]!["inputs"]!["steps"]!.GetValue<int>(), graph["14"]!["inputs"]!["steps"]!.GetValue<int>()));
            Assert.Equal("storyboard-studio/h3-follow-max", graph["21"]!["inputs"]!["filename_prefix"]!.GetValue<string>());
            Assert.Equal(highGraph["15"]!["inputs"]!["noise_seed"]!.GetValue<long>(), graph["15"]!["inputs"]!["noise_seed"]!.GetValue<long>());
            Assert.Equal(highGraph["11"]!["inputs"]!["prompt"]!.GetValue<string>(), graph["11"]!["inputs"]!["prompt"]!.GetValue<string>());
            Assert.Equal((max["videoCanvas"]!["width"]!.GetValue<int>(), max["videoCanvas"]!["height"]!.GetValue<int>()),
                (graph["11"]!["inputs"]!["width"]!.GetValue<int>(), graph["11"]!["inputs"]!["height"]!.GetValue<int>()));
            var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
            Assert.Equal((project.DeliveryWidth, project.DeliveryHeight), (graph["19"]!["inputs"]!["width"]!.GetValue<int>(), graph["19"]!["inputs"]!["height"]!.GetValue<int>()));
            // The first draft, the cast, then the take again: the reviewed take's own bytes.
            Assert.Equal(8, comfy.Uploads.Count);
            Assert.Equal(comfy.Uploads.Take(4).Select(x => Hash(x.Bytes)), comfy.Uploads.Skip(4).Select(x => Hash(x.Bytes)));
            Assert.Equal([(await AssetAsync(factory, setup.DraftAssetId)).ContentHash, (await AssetAsync(factory, setup.TakeAssetId)).ContentHash],
                new[] { comfy.Uploads[4], comfy.Uploads[7] }.Select(x => Hash(x.Bytes)));

            // ComfyUI's untagged file is converted to Rec.709 once, and that copy is the production take.
            Assert.Equal([Hash(MotionComfy.Video)], delivery.SourceHashes);
            var mastered = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            Assert.Equal(done.Id, mastered.ProductionVideoJobId);
            Assert.Equal(Hash(RecordingDelivery.Output), (await AssetAsync(factory, mastered.ProductionVideoAssetId!.Value)).ContentHash);
            Assert.Contains(probe.Checks, check => check.ColorSpace == "Rec.709" && check.Width == project.DeliveryWidth && check.Height == project.DeliveryHeight);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ATakeAtAnotherRateIsReEncodedToTwentyFourFramesASecondAsANewVideoAndTheTakeIsKept()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion-30", Guid.NewGuid().ToString("N"));
        var provider = new RenderFromBlockoutTests.StandInProviders();
        var encoder = new TakeEncoder();
        var converter = new RecordingConverter();
        await using var comfy = await MotionComfy.StartAsync();
        try
        {
            using var factory = Factory(dataRoot, provider, encoder, converter);
            using var client = factory.CreateClient();
            var setup = await SetUpAsync(client, factory, framesPerSecond: 30);
            Assert.Equal(60, setup.DurationFrames);
            await TurnOnAsync(client, comfy.Endpoint);

            var plan = await PlanAsync(client, setup.ShotId);
            Assert.Null(plan.Refusal);
            Assert.Equal((30, 60, 2.0), (plan.Take!.FramesPerSecond, plan.Take.FrameCount, plan.Take.Seconds));
            Assert.True(plan.Reencode);
            Assert.Equal((48, 39), (plan.ReferenceFrames, plan.FramesRead));
            Assert.Empty(converter.Calls);

            // FFmpeg fails: nothing is prepared, and the artist is told why.
            var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            var work = await RenderFromBlockoutTests.CountWorkAsync(factory);
            converter.FailNext = true;
            using (var failed = await PrepareAsync(client, setup.ShotId, new(shot.Version, Brief)))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
                Assert.Contains("Deliberate re-encode failure", await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            Assert.Equal(work, await RenderFromBlockoutTests.CountWorkAsync(factory));

            var manifest = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "first"));
            var call = converter.Calls[^1];
            Assert.Equal((24, 48), (call.FramesPerSecond, call.FrameCount));
            var take = await AssetAsync(factory, setup.TakeAssetId);
            Assert.Equal(take.ContentHash, call.SourceHash);
            Assert.Contains("re-encoded from 30 to 24 fps: 48 frames, of which H3 reads the first 39", manifest.CreativeBrief, StringComparison.Ordinal);

            var follow = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id))["followBlockout"]!;
            Assert.True(follow["reencoded"]!.GetValue<bool>());
            Assert.Equal((setup.TakeAssetId, 30, 60), (follow["take"]!["assetId"]!.GetValue<Guid>(), follow["take"]!["framesPerSecond"]!.GetValue<int>(), follow["take"]!["frameCount"]!.GetValue<int>()));
            var copyId = follow["referenceVideo"]!["asset"]!["id"]!.GetValue<Guid>();
            Assert.NotEqual(setup.TakeAssetId, copyId);
            Assert.Equal((24, 48), (follow["referenceVideo"]!["framesPerSecond"]!.GetValue<int>(), follow["referenceVideo"]!["frameCount"]!.GetValue<int>()));
            var copy = await AssetAsync(factory, copyId);
            Assert.Equal((AssetKind.Video.ToString(), Hash(RecordingConverter.Output)), (copy.Kind, copy.ContentHash));
            // The take itself is unchanged.
            Assert.Equal(take.ContentHash, (await AssetAsync(factory, setup.TakeAssetId)).ContentHash);

            // A take is re-encoded once: preparing again finds the same copy and the same packet.
            Assert.Equal(manifest.Id, (await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "first"))).Id);
            var retake = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "second"));
            Assert.NotEqual(manifest.Id, retake.Id);
            Assert.Equal(copyId, (await RenderFromBlockoutTests.ManifestJsonAsync(factory, retake.Id))["followBlockout"]!["referenceVideo"]!["asset"]!["id"]!.GetValue<Guid>());
            Assert.Equal(2, converter.Calls.Count);
            using (var scope = factory.Services.CreateScope())
                Assert.Single(await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.AsNoTracking().Where(x => x.ContentHash == copy.ContentHash).ToListAsync());

            // ComfyUI gets the 24 fps copy, never the 30 fps take.
            using var dispatched = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, Motion));
            Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
            var done = await RenderFromBlockoutTests.WaitAsync(client, (await dispatched.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
            Assert.True(done.State == JobState.Completed, done.Error);
            Assert.Equal(Hash(RecordingConverter.Output), Hash(comfy.Uploads[^1].Bytes));
            Assert.DoesNotContain(comfy.Uploads, upload => Hash(upload.Bytes) == take.ContentHash);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TheConnectionTestListsTheRouteOnlyOnceItIsOnAndTheSwitchSurvivesASaveThatLeavesItOut()
    {
        await using var comfy = await MotionComfy.StartAsync();
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        Assert.False((await SetupAsync(client)).ComfyUi.BlockoutMotionEnabled);
        Assert.DoesNotContain((await ConnectionTestAsync(client, comfy.Endpoint)).Workflows!, item => item.Route == BlockoutMotion.RouteName);

        await TurnOnAsync(client, comfy.Endpoint);
        // A caller that predates the switch saves without it and leaves it on.
        using (var request = new HttpRequestMessage(HttpMethod.Put, "/api/setup/generation") { Content = JsonContent.Create(new GenerationSetupChange(comfy.Endpoint.ToString(), false, false, false)) })
        {
            request.Headers.Add("X-Storyboard-Studio", "1");
            using var saved = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }
        Assert.True((await SetupAsync(client)).ComfyUi.BlockoutMotionEnabled);
        var listed = Assert.Single((await ConnectionTestAsync(client, comfy.Endpoint)).Workflows!, item => item.Route == BlockoutMotion.RouteName);
        Assert.Equal("Ready", listed.State);
        // ComfyUI was only asked what it has.
        Assert.Empty(comfy.Uploads);
        Assert.Empty(comfy.Prompts);
    }

    [Fact]
    public async Task TheConnectionTestCatchesAWorkflowWithoutTheAudioVaeAndAComfyUiWithoutItsFile()
    {
        // The first live run sent a workflow without the audio VAE, and ComfyUI
        // refused it: "Required input is missing (audio_vae)". The test now says so first.
        var folder = Path.Combine(Path.GetTempPath(), "framewright-motion-mismatch", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            const string audioLink = "\"audio_vae\": [\"22\", 0],";
            var lines = await File.ReadAllLinesAsync(ShippedWorkflowPath());
            Assert.Single(lines, line => line.Trim() == audioLink);
            var stale = Path.Combine(folder, "h3-video-reference.json");
            await File.WriteAllLinesAsync(stale, lines.Where(line => line.Trim() != audioLink));

            await using (var comfy = await MotionComfy.StartAsync())
            {
                using var factory = new StudioApiFactory(Path.Combine(folder, "data"), deleteDataRoot: true, startGenerationWorker: false,
                    settings: new Dictionary<string, string?> { [BlockoutMotion.WorkflowKey] = stale });
                using var client = factory.CreateClient();
                await TurnOnAsync(client, comfy.Endpoint);
                var tested = await ConnectionTestAsync(client, comfy.Endpoint);
                var listed = Assert.Single(tested.Workflows!, item => item.Route == BlockoutMotion.RouteName);
                Assert.Equal("Mismatch", listed.State);
                Assert.Equal(["MiniMaxH3ReferenceToVideo.audio_vae"], listed.MissingInputs);
                Assert.Empty(listed.MissingNodes);
                Assert.Empty(listed.MissingModels);
                Assert.Contains("ComfyUI would refuse it", listed.Detail);
                Assert.Contains("1 of", tested.Detail);
                Assert.DoesNotContain("It has everything", tested.Detail);
                // Grouped inputs given as "name.part" keys are not mistaken for missing ones.
                Assert.DoesNotContain(listed.MissingInputs!, input => input.Contains("ref_images", StringComparison.Ordinal));
                Assert.Empty(comfy.Uploads);
                Assert.Empty(comfy.Prompts);
            }

            // The shipped workflow on a ComfyUI that lacks the audio VAE file names the file and its folder.
            await using (var comfy = await MotionComfy.StartAsync(vaeFiles: ["minimax_h3_video_vae_fp16.safetensors"]))
            {
                using var factory = new StudioApiFactory(Path.Combine(folder, "data-2"), deleteDataRoot: true, startGenerationWorker: false);
                using var client = factory.CreateClient();
                await TurnOnAsync(client, comfy.Endpoint);
                var listed = Assert.Single((await ConnectionTestAsync(client, comfy.Endpoint)).Workflows!, item => item.Route == BlockoutMotion.RouteName);
                Assert.Equal("Missing", listed.State);
                var missing = Assert.Single(listed.MissingModels);
                Assert.Equal((MotionComfy.AudioVae, "vae"), (missing.File, missing.Folder));
                Assert.Empty(comfy.Prompts);
            }
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static string ShippedWorkflowPath()
    {
        var probe = new DirectoryInfo(AppContext.BaseDirectory);
        while (probe is not null && !File.Exists(Path.Combine(probe.FullName, "workflows", "library.json"))) probe = probe.Parent;
        return Path.Combine(probe?.FullName ?? throw new InvalidOperationException("The repository workflows folder was not found."), "workflows", "h3-video-reference.json");
    }

    private static async Task<ComfyUiConnectionTest> ConnectionTestAsync(HttpClient client, Uri endpoint)
    {
        using var probe = new HttpRequestMessage(HttpMethod.Post, "/api/setup/comfyui/test") { Content = JsonContent.Create(new ComfyUiConnectionTestRequest(endpoint.ToString())) };
        probe.Headers.Add("X-Storyboard-Studio", "1");
        using var tested = await client.SendAsync(probe);
        return (await tested.Content.ReadFromJsonAsync<ComfyUiConnectionTest>())!;
    }

    [Fact]
    public async Task ARetakeIsTheTakeFollowedNotTheOneBeforeIt()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion-retake", Guid.NewGuid().ToString("N"));
        try
        {
            using var factory = Factory(dataRoot, new RenderFromBlockoutTests.StandInProviders(), new TakeEncoder(), new RecordingConverter());
            using var client = factory.CreateClient();
            var setup = await SetUpAsync(client, factory, framesPerSecond: null);
            Assert.Equal(setup.TakeJobId, (await PlanAsync(client, setup.ShotId)).Take!.JobId);
            await TurnOnAsync(client, new Uri("http://127.0.0.1:9/"));
            var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            var before = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "same"));

            // The artist renders the still again, approves it, and renders a new take.
            var (binding, retake) = await RenderTakeAsync(client, setup.Binding.SceneId, setup.Binding.SceneVersion, setup.ShotId);
            Assert.NotEqual(setup.TakeJobId, retake.JobId);
            // The new still is now the shot's frame; the draft from before still starts the video.
            var candidates = (await client.GetFromJsonAsync<CandidateVersionSummary[]>($"/api/shots/{setup.ShotId}/candidates", RenderFromBlockoutTests.WebJson))!;
            var draft = candidates.First(item => item.AssetId == setup.DraftAssetId);
            var plan = await PlanAsync(client, setup.ShotId, draft.Id);
            Assert.Null(plan.Refusal);
            Assert.Equal((retake.JobId, binding.Id), (plan.Take!.JobId, plan.Take.BindingId));
            Assert.NotEqual(setup.TakeAssetId, plan.Take.AssetId);

            // The same start, brief, and take id with the new take is a new packet with its own seed.
            shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            var after = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, FirstFrameCandidateId: draft.Id, TakeId: "same"));
            Assert.NotEqual(before.Id, after.Id);
            var (first, second) = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, before.Id), await RenderFromBlockoutTests.ManifestJsonAsync(factory, after.Id));
            Assert.Equal(setup.TakeAssetId, first["followBlockout"]!["take"]!["assetId"]!.GetValue<Guid>());
            Assert.Equal(plan.Take.AssetId, second["followBlockout"]!["take"]!["assetId"]!.GetValue<Guid>());
            Assert.NotEqual(first["videoSeed"]!.GetValue<long>(), second["videoSeed"]!.GetValue<long>());
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AtMostThreeCastPicturesAreSentAndTheRestTravelAsWords()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion-cast", Guid.NewGuid().ToString("N"));
        await using var comfy = await MotionComfy.StartAsync();
        try
        {
            using var factory = Factory(dataRoot, new RenderFromBlockoutTests.StandInProviders(), new TakeEncoder(), new RecordingConverter());
            using var client = factory.CreateClient();
            var setup = await SetUpAsync(client, factory, framesPerSecond: null);
            await TurnOnAsync(client, comfy.Endpoint);

            // Two more people on the shot: the take's cast fills two of H3's three
            // cast slots, so only the first of them goes as a picture.
            var navigator = await RenderFromBlockoutTests.AuthorityAsync(client, "Navigator", "Character");
            var mechanic = await RenderFromBlockoutTests.AuthorityAsync(client, "Mechanic", "Character");
            var shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            using (var attached = await client.PutAsJsonAsync($"/api/shots/{shot.Id}", new UpdateShotRequest(
                shot.UpdatedAt, shot.Title, shot.Description, shot.DurationFrames, shot.Camera, shot.Action,
                [.. shot.ReferenceIds, navigator, mechanic], shot.Constraints)))
                Assert.True(attached.IsSuccessStatusCode, await attached.Content.ReadAsStringAsync());

            var plan = await PlanAsync(client, setup.ShotId);
            Assert.Null(plan.Refusal);
            Assert.Equal(
                [("<Picture 1>", "Start frame"), ("<Picture 2>", "Pilot"), ("<Picture 3>", "Flight jacket"), ("<Picture 4>", "Navigator")],
                plan.Pictures.Select(item => (item.Tag, item.Name)).ToArray());
            Assert.Equal(["Painterly look", "Mechanic"], plan.TextOnly);

            shot = await RenderFromBlockoutTests.ShotAsync(client, setup.ShotId);
            var manifest = await ManifestAsync(client, setup.ShotId, new(shot.Version, Brief, TakeId: "cast"));
            var pictures = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id))["followBlockout"]!["pictures"]!.AsArray();
            Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>", "<Picture 4>"], pictures.Select(item => item!["tag"]!.GetValue<string>()).ToArray());
            Assert.Equal(navigator, pictures[3]!["referenceId"]!.GetValue<string>());
            var prompt = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id))["followBlockout"]!["prompt"]!.GetValue<string>();
            Assert.Contains("<Picture 4> is Navigator (character).", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("<Picture 5>", prompt, StringComparison.Ordinal);
            // The fourth person has no slot left, so Mechanic travels as words.
            Assert.Contains("\n- Mechanic (Character) v1: Mechanic, as approved. LOCKED: Keep Mechanic consistent.", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("- Navigator (", prompt, StringComparison.Ordinal);

            // A packet whose reference video is not at 24 fps, even one whose hash
            // agrees (as from another build), fails before anything is sent.
            string forgedHash;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var record = await db.GenerationManifests.SingleAsync(x => x.Id == manifest.Id);
                var forged = JsonNode.Parse(record.ManifestJson)!.AsObject();
                forged["followBlockout"]!["referenceVideo"]!["framesPerSecond"] = 30;
                record.ManifestJson = forged.ToJsonString();
                record.ManifestHash = forgedHash = Hash(Encoding.UTF8.GetBytes(record.ManifestJson));
                await db.SaveChangesAsync();
            }
            using var sent = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(forgedHash, Motion));
            Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
            var refused = await RenderFromBlockoutTests.WaitAsync(client, (await sent.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
            Assert.Equal(JobState.Failed, refused.State);
            Assert.Contains("not at 24 fps", refused.Error, StringComparison.Ordinal);
            Assert.Empty(comfy.Prompts);
            Assert.Empty(comfy.Uploads);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [FfmpegFact]
    public async Task FfmpegReEncodesAThirtyFrameTakeToExactlyFortyEightFramesAtTwentyFour()
    {
        var root = Path.Combine(Path.GetTempPath(), "framewright-blockout-reencode", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "take.mp4");
            RunFfmpeg($"-y -loglevel error -f lavfi -i testsrc2=size=320x180:rate=30 -frames:v 60 -pix_fmt yuv420p \"{source}\"");
            var configuration = new ConfigurationBuilder().Build();
            var converter = new FfmpegVideoFrameRateConverter(configuration);
            var first = Path.Combine(root, "first.mp4");
            var result = await converter.ConformAsync(source, 24, 48, first, CancellationToken.None);
            Assert.True(result.Success, result.Detail);
            var checkedMedia = await new FfprobeVideoMediaProbe(configuration).ValidateAsync(first, new VideoMediaExpectation(320, 180, 24, 48), CancellationToken.None);
            Assert.True(checkedMedia.IsValid, checkedMedia.Detail);
            // The same take comes out as the same bytes, so a second prepare finds the same copy.
            var second = Path.Combine(root, "second.mp4");
            Assert.True((await converter.ConformAsync(source, 24, 48, second, CancellationToken.None)).Success);
            Assert.Equal(Hash(await File.ReadAllBytesAsync(first)), Hash(await File.ReadAllBytesAsync(second)));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // ---------------------------------------------------------------------
    // The production path an artist takes: an approved scene still, its
    // animated take, then a finished start draft rendered from the blockout.

    private sealed record Setup(Guid ShotId, string Description, int FramesPerSecond, int DurationFrames, SceneShotBindingSummary Binding,
        Guid TakeJobId, Guid TakeAssetId, Guid DraftAssetId, string Pilot, string Jacket, string Look);

    private static async Task<Setup> SetUpAsync(HttpClient client, StudioApiFactory factory, int? framesPerSecond)
    {
        if (framesPerSecond is { } rate)
        {
            var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
            using var changed = await client.PutAsJsonAsync("/api/project", new UpdateProjectRequest(
                project.UpdatedAt, project.Name, project.Production, project.SequenceCode, project.SequenceName, rate, project.AspectRatio,
                project.DeliveryWidth, project.DeliveryHeight, project.VisualStyle, project.WorldCanon, project.PromptDirectives, project.NegativeDirectives,
                project.ColorSpace, project.AudioSampleRate));
            Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync());
        }
        var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
        var fps = studio.Project.FramesPerSecond;
        var look = await RenderFromBlockoutTests.AuthorityAsync(client, "Painterly look", "Style");
        var pilot = await RenderFromBlockoutTests.AuthorityAsync(client, "Pilot", "Character");
        var jacket = await RenderFromBlockoutTests.AuthorityAsync(client, "Flight jacket", "Wardrobe");
        const string description = "The pilot on the quay turns toward the harbour.";
        using var created = await client.PostAsJsonAsync("/api/shots", new CreateShotRequest(
            "SC-909", "Turn to the harbour", description, fps * 2, "Slow push in", "Turns toward the water.", [look], ["No smoke on the quay."]));
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var shot = (await created.Content.ReadFromJsonAsync<ShotSummary>())!;

        using var sceneCreated = await client.PostAsJsonAsync("/api/scenes", new { name = "Quay" });
        sceneCreated.EnsureSuccessStatusCode();
        var sceneId = (await sceneCreated.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
        using var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Quay",
            new SceneCameraSummary(0.4, 0.3, 8, [0, 1, 0], 38), new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4),
            [
                SceneBlockingTests.Instance("Hero", [0, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking",
                    IdentityMode: "Exact character", CharacterReferenceId: pilot, WardrobeReferenceId: jacket)),
                SceneBlockingTests.Instance("Crate", [-1.2, 0.4, 0.5], [0, 0.3, 0], new ScenePlaceholderSummary("Box", [0.8, 0.8, 0.8]))
                    with { Motion = new SceneRigidMotionSummary([-1.2, 0, 0.5], "Y", 0, 1.2, 2, false) },
            ]));
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
        var (binding, completed) = await RenderTakeAsync(client, sceneId, scene.Version, shot.Id);

        // A finished start draft rendered from the blockout still.
        var current = await RenderFromBlockoutTests.ShotAsync(client, shot.Id);
        using var drafted = await RenderFromBlockoutTests.RenderAsync(client, binding.Id, current.Version, Gpt);
        Assert.True(drafted.IsSuccessStatusCode, await drafted.Content.ReadAsStringAsync());
        var draftManifest = (await drafted.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        using var sent = await client.PostAsJsonAsync($"/api/manifests/{draftManifest.Id}/dispatch", new DispatchManifestRequest(draftManifest.ManifestHash, Gpt));
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        var draftJob = await RenderFromBlockoutTests.WaitAsync(client, (await sent.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id);
        Assert.True(draftJob.State == JobState.Completed, draftJob.Error);
        Assert.Equal(draftJob.OutputAssetId, (await RenderFromBlockoutTests.ShotAsync(client, shot.Id)).CurrentAssetId);
        _ = factory;
        return new(shot.Id, description, fps, shot.DurationFrames, binding, completed.JobId, completed.OutputAssetId!.Value, draftJob.OutputAssetId!.Value, pilot, jacket, look);
    }

    /// <summary>The artist renders the shot's blockout still, approves it, then renders its animated take frame by frame.</summary>
    private static async Task<(SceneShotBindingSummary Binding, SceneRenderSummary Take)> RenderTakeAsync(HttpClient client, Guid sceneId, int sceneVersion, Guid shotId)
    {
        var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
        var shot = await RenderFromBlockoutTests.ShotAsync(client, shotId);
        using var still = await SceneBlockingTests.RenderStillAsync(client, sceneId, shot.Id, sceneVersion, shot.Version,
            new SceneCameraSummary(0, 0.15, 6, [0, 0.9, 0], 40), shot.DurationFrames / (double)project.FramesPerSecond,
            SceneBlockingTests.PngHeader(project.DeliveryWidth, project.DeliveryHeight));
        Assert.True(still.IsSuccessStatusCode, await still.Content.ReadAsStringAsync());
        var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
        using (var ratified = await client.PostAsJsonAsync($"/api/shots/{shot.Id}/ratify", new RatifyRequest(binding.ShotVersion, "The blockout still is the approved staging.")))
            Assert.True(ratified.IsSuccessStatusCode, await ratified.Content.ReadAsStringAsync());
        using var prepare = await client.PostAsJsonAsync($"/api/scenes/{sceneId}/shot-renders", new PrepareSceneRenderRequest(binding.Id));
        Assert.True(prepare.IsSuccessStatusCode, await prepare.Content.ReadAsStringAsync());
        var render = (await prepare.Content.ReadFromJsonAsync<SceneRenderSummary>())!;
        Assert.Equal(shot.DurationFrames, render.FrameCount);
        for (var index = 0; index < render.FrameCount; index++)
        {
            var png = SceneBlockingTests.PngHeader(render.Width, render.Height);
            png[^1] = (byte)index;
            using var frame = await UploadFrameAsync(client, render.JobId, index, png);
            Assert.True(frame.IsSuccessStatusCode, await frame.Content.ReadAsStringAsync());
        }
        using var complete = await client.PostAsync($"/api/scene-renders/{render.JobId}/complete", null);
        Assert.True(complete.IsSuccessStatusCode, await complete.Content.ReadAsStringAsync());
        var completed = (await complete.Content.ReadFromJsonAsync<SceneRenderSummary>())!;
        Assert.Equal(JobState.Completed, completed.State);
        return (binding, completed);
    }

    private static StudioApiFactory Factory(string dataRoot, RenderFromBlockoutTests.StandInProviders provider, TakeEncoder encoder, RecordingConverter converter,
        bool startGenerationWorker = true, IVideoMediaProbe? probe = null, IVideoDeliveryConverter? delivery = null)
        => new(dataRoot, deleteDataRoot: false, startGenerationWorker: startGenerationWorker, videoMediaProbe: probe,
            configureServices: services =>
            {
                if (delivery is not null)
                {
                    services.RemoveAll<IVideoDeliveryConverter>();
                    services.AddSingleton(delivery);
                }
                services.RemoveAll<IProviderCredentialStore>();
                services.AddSingleton<IProviderCredentialStore>(new TestOnlyCredentials());
                services.AddHttpClient("openai-generation").ConfigurePrimaryHttpMessageHandler(() => new StandInHandler(provider.AnswerGptAsync));
                services.RemoveAll<ICodexRuntime>();
                services.AddSingleton<ICodexRuntime>(provider);
                services.RemoveAll<ISceneVideoEncoder>();
                services.AddSingleton<ISceneVideoEncoder>(encoder);
                services.RemoveAll<IVideoFrameRateConverter>();
                services.AddSingleton<IVideoFrameRateConverter>(converter);
            },
            settings: new Dictionary<string, string?>
            {
                ["Integrations:OpenAI:AllowCustomEndpoint"] = "true",
                ["Integrations:OpenAI:ImageEditEndpoint"] = "https://gpt-image.stand-in.test/v1/images/edits",
            });

    private static async Task TurnOnAsync(HttpClient client, Uri endpoint, bool on = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/setup/generation")
        {
            Content = JsonContent.Create(new GenerationSetupChange(endpoint.ToString(), false, false, false, ComfyUiBlockoutMotionEnabled: on)),
        };
        request.Headers.Add("X-Storyboard-Studio", "1");
        using var saved = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(on, (await saved.Content.ReadFromJsonAsync<GenerationSetupSummary>())!.ComfyUi.BlockoutMotionEnabled);
    }

    private static async Task<GenerationSetupSummary> SetupAsync(HttpClient client)
        => (await client.GetFromJsonAsync<GenerationSetupSummary>("/api/setup/generation", RenderFromBlockoutTests.WebJson))!;

    private static async Task<BlockoutMotionPlanSummary> PlanAsync(HttpClient client, Guid shotId, Guid? startCandidateId = null)
        => (await client.GetFromJsonAsync<BlockoutMotionPlanSummary>(
            $"/api/shots/{shotId}/blockout-motion{(startCandidateId is null ? "" : $"?startCandidateId={startCandidateId}")}", RenderFromBlockoutTests.WebJson))!;

    private static Task<HttpResponseMessage> PrepareAsync(HttpClient client, Guid shotId, PrepareBlockoutMotionRequest request)
        => client.PostAsJsonAsync($"/api/shots/{shotId}/blockout-motion", request, RenderFromBlockoutTests.WebJson);

    private static async Task<GenerationManifestSummary> ManifestAsync(HttpClient client, Guid shotId, PrepareBlockoutMotionRequest request)
    {
        using var response = await PrepareAsync(client, shotId, request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<GenerationPreflightSummary> PreflightAsync(HttpClient client, Guid manifestId, string adapterId)
        => (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{manifestId}/preflight?adapterId={adapterId}", RenderFromBlockoutTests.WebJson))!;

    private static async Task<GenerationAdapterSummary> EngineAsync(HttpClient client)
        => Assert.Single((await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!, item => item.Id == Motion);

    private static async Task<string> RecordedPromptAsync(StudioApiFactory factory, Guid jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            using var scope = factory.Services.CreateScope();
            var job = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == jobId);
            if (job.ProviderRequestId is { } recorded) return recorded;
            Assert.NotEqual(JobState.Failed.ToString(), job.State);
        }
        throw new Xunit.Sdk.XunitException("The prompt id was never recorded.");
    }

    private static async Task<AssetRecord> AssetAsync(StudioApiFactory factory, Guid assetId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == assetId);
    }

    private static async Task<string> ManifestTextAsync(StudioApiFactory factory, Guid manifestId)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().GenerationManifests.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == manifestId)).ManifestJson;
    }

    /// <summary>Changes the stored project directly, as another session or a later edit would.</summary>
    private static async Task EditAsync(StudioApiFactory factory, Func<StudioDbContext, Task> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        await change(db);
        await db.SaveChangesAsync();
    }

    private static async Task SetHashAsync(StudioApiFactory factory, Guid assetId, string contentHash)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var asset = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == assetId);
        asset.ContentHash = contentHash;
        await db.SaveChangesAsync();
    }

    private static async Task<HttpResponseMessage> UploadFrameAsync(HttpClient client, Guid jobId, int index, byte[] png)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", $"frame-{index:000000}.png");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scene-renders/{jobId}/frames/{index}") { Content = content };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void RunFfmpeg(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("ffmpeg", arguments) { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true })!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
    }

    private static byte[] Movie(string marker)
    {
        var bytes = new byte[16 + marker.Length];
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0, 4), 16);
        Encoding.ASCII.GetBytes("ftypisom").CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes(marker).CopyTo(bytes, 16);
        return bytes;
    }

    /// <summary>Stands in for FFmpeg's scene encoder: one small movie per take.</summary>
    private sealed class TakeEncoder : ISceneVideoEncoder
    {
        private int takes;

        public Task<SceneVideoEncoderReadiness> InspectAsync(CancellationToken cancellationToken)
            => Task.FromResult(new SceneVideoEncoderReadiness(true, "test-ffmpeg 1", "Test encoder ready."));

        public async Task<SceneVideoEncodeResult> EncodeAsync(SceneVideoEncodeRequest request, CancellationToken cancellationToken)
        {
            Assert.Equal(request.FrameCount, Directory.GetFiles(request.FramesDirectory, "frame-*.png").Length);
            await File.WriteAllBytesAsync(request.OutputPath, Movie($"take-{request.FrameCount}-{Interlocked.Increment(ref takes)}"), cancellationToken);
            return new(true, "test-ffmpeg 1", "Test movie encoded.");
        }
    }

    /// <summary>Stands in for FFmpeg's re-encode: records what it was asked and writes a fixed copy.</summary>
    private sealed class RecordingConverter : IVideoFrameRateConverter
    {
        public static readonly byte[] Output = Movie("reference-at-24fps");
        public List<(string SourceHash, int FramesPerSecond, int FrameCount)> Calls { get; } = [];
        public bool FailNext { get; set; }

        public async Task<VideoDeliveryConversion> ConformAsync(string sourcePath, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken)
        {
            Calls.Add((Hash(await File.ReadAllBytesAsync(sourcePath, cancellationToken)), framesPerSecond, frameCount));
            if (FailNext)
            {
                FailNext = false;
                return new(false, "Deliberate re-encode failure.");
            }
            await File.WriteAllBytesAsync(outputPath, Output, cancellationToken);
            return new(true, "Re-encoded.");
        }
    }

    /// <summary>Reads a render the way FFprobe would for this test: ComfyUI's
    /// own file has no BT.709 tags, and anything else matches what was asked.</summary>
    private sealed class UntaggedOutputProbe : IVideoMediaProbe
    {
        public List<VideoMediaExpectation> Checks { get; } = [];

        public async Task<VideoMediaValidation> ValidateAsync(string path, VideoMediaExpectation expectation, CancellationToken cancellationToken)
        {
            lock (Checks) Checks.Add(expectation);
            var metadata = new VideoMediaMetadata(expectation.Width, expectation.Height, expectation.FramesPerSecond, expectation.FrameCount,
                expectation.FrameCount / (double)expectation.FramesPerSecond);
            return expectation.ColorSpace is not null && (await File.ReadAllBytesAsync(path, cancellationToken)).AsSpan().SequenceEqual(MotionComfy.Video)
                ? new(false, "The stream carries no BT.709 tags.", metadata)
                : new(true, "Matches the requested stream.", metadata);
        }
    }

    /// <summary>Stands in for FFmpeg's Rec.709 conversion: records what it was given and writes a fixed copy.</summary>
    private sealed class RecordingDelivery : IVideoDeliveryConverter
    {
        public static readonly byte[] Output = Movie("h3-follow-max-rec709");
        public List<string> SourceHashes { get; } = [];

        public async Task<VideoDeliveryConversion> ConvertToRec709Async(string sourcePath, VideoMediaMetadata source, string outputPath, CancellationToken cancellationToken)
        {
            var hash = Hash(await File.ReadAllBytesAsync(sourcePath, cancellationToken));
            lock (SourceHashes) SourceHashes.Add(hash);
            await File.WriteAllBytesAsync(outputPath, Output, cancellationToken);
            return new(true, "Converted to tagged BT.709.");
        }
    }

    private sealed class StandInHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    private sealed class TestOnlyCredentials : IProviderCredentialStore
    {
        public string? GetOpenAiApiKey() => "sk-blockout-motion-test-only";
        public CredentialStatus GetOpenAiStatus() => new(true, "Test", false, "Test only");
        public void SaveOpenAiApiKey(string apiKey) { }
        public void DeleteOpenAiApiKey() { }
    }

    /// <summary>A loopback ComfyUI that knows the H3 reference graph and returns one video.</summary>
    private sealed class MotionComfy : IAsyncDisposable
    {
        // How the stand-in says it was started: with the margin H3 needs.
        private static readonly string[] StandInArgv = ["main.py", "--disable-smart-memory", "--reserve-vram", "4"];
        public static readonly byte[] Video = Movie("h3-follow-output");
        private WebApplication? app;
        private int uploads;
        public Uri Endpoint { get; private set; } = null!;
        public List<(string FileName, string StoredName, byte[] Bytes)> Uploads { get; } = [];
        public List<string> Prompts { get; } = [];
        // While held, a submitted prompt waits in the queue and never finishes.
        public const string AudioVae = "minimax_h3_audio_vae_fp32.safetensors";
        public volatile bool Hold;
        private readonly List<string> pending = [];

        /// <summary>A stand-in that describes its nodes as the installed ComfyUI
        /// does: the reference node lists <c>audio_vae</c> among its required
        /// inputs, and the VAE loader offers both H3 VAE files unless told otherwise.</summary>
        public static async Task<MotionComfy> StartAsync(string[]? vaeFiles = null)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var fake = new MotionComfy();
            var app = builder.Build();
            var models = new Dictionary<string, (string Field, string[] Files)>
            {
                ["UNETLoader"] = ("unet_name", ["minimax_h3_fl2va_pruned_int8_convrot.safetensors"]),
                ["CLIPLoader"] = ("clip_name", ["qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors"]),
                ["VAELoader"] = ("vae_name", vaeFiles ?? ["minimax_h3_video_vae_fp16.safetensors", AudioVae]),
            };
            // The installed node's required inputs; the reference lists are optional.
            var reference = new Dictionary<string, object>
            {
                ["clip"] = new object[] { "CLIP", new { } },
                ["vae"] = new object[] { "VAE", new { } },
                ["audio_vae"] = new object[] { "VAE", new { } },
                ["prompt"] = new object[] { "STRING", new { multiline = true } },
                ["width"] = new object[] { "INT", new { } },
                ["height"] = new object[] { "INT", new { } },
                ["length"] = new object[] { "INT", new { } },
                ["ref_image_size"] = new object[] { "COMBO", new { options = new[] { "match", "max" } } },
            };
            string[] known = ["MiniMaxH3SigmaShift", "LoadImage", "LoadVideo", "GetVideoComponents", "MiniMaxH3ReferenceToVideo", "BasicGuider",
                "KSamplerSelect", "BasicScheduler", "RandomNoise", "SamplerCustomAdvanced", "VAEDecode", "ImageFromBatch", "ImageScale", "CreateVideo", "SaveVideo"];
            app.MapGet("/queue", () =>
            {
                lock (fake.pending)
                    return Results.Json(new { queue_running = Array.Empty<object>(), queue_pending = fake.Hold ? fake.pending.Select(id => new object[] { 0, id }).ToArray() : [] });
            });
            app.MapGet("/object_info/{node}", (string node) => models.TryGetValue(node, out var model)
                ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = new Dictionary<string, object> { [model.Field] = new object[] { model.Files } } } } })
                : node == "MiniMaxH3ReferenceToVideo" ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = reference } } })
                : known.Contains(node) ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = new { } } } }) : Results.Json(new { }));
            // A 24 GB GPU, started with the margin H3 needs.
            app.MapGet("/system_stats", () => Results.Json(new
            {
                system = new { argv = StandInArgv },
                devices = new[] { new { name = "cuda:0 Test GPU", type = "cuda", vram_total = 24L * 1024 * 1024 * 1024 } },
            }));
            app.MapPost("/upload/image", async (HttpRequest request) =>
            {
                var form = await request.ReadFormAsync();
                var file = form.Files["image"]!;
                using var stream = new MemoryStream();
                await file.CopyToAsync(stream);
                var stored = string.Create(CultureInfo.InvariantCulture, $"fw-{Interlocked.Increment(ref fake.uploads)}-{file.FileName}");
                lock (fake.Uploads) fake.Uploads.Add((file.FileName, stored, stream.ToArray()));
                return Results.Json(new { name = stored, subfolder = "", type = "input" });
            });
            app.MapPost("/prompt", async (HttpRequest request) =>
            {
                using var reader = new StreamReader(request.Body);
                var body = await reader.ReadToEndAsync();
                lock (fake.Prompts) fake.Prompts.Add(body);
                var promptId = Guid.NewGuid().ToString();
                lock (fake.pending) fake.pending.Add(promptId);
                return Results.Json(new { prompt_id = promptId });
            });
            app.MapGet("/history/{id}", (string id) => fake.Hold ? Results.Json(new { }) : Results.Json(new Dictionary<string, object>
            {
                [id] = new
                {
                    status = new { status_str = "success", completed = true },
                    outputs = new Dictionary<string, object> { ["21"] = new { images = new[] { new { filename = "h3-follow-low_00001_.mp4", subfolder = "storyboard-studio", type = "output" } }, animated = Animated } },
                },
            }));
            app.MapGet("/view", () => Results.Bytes(Video, "video/mp4"));
            await app.StartAsync();
            fake.app = app;
            fake.Endpoint = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() + "/");
            return fake;
        }

        public async ValueTask DisposeAsync()
        {
            if (app is null) return;
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
