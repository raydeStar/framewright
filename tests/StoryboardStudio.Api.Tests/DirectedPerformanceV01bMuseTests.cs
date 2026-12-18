using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;
using static StoryboardStudio.Api.Tests.DirectedPerformanceP00VideoTests;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// V01b · Meta Muse Video 2 on a mocked protocol. HALL-010 is built through the
/// production path; Meta is a stand-in message handler that answers uploads,
/// creation, status, content and every failure the route must survive, and
/// counts each request. Every other HTTP client is refused and counted. The
/// Meta key is a generated test value in the test's own data root: no real
/// credential store is read and nothing leaves the process.
/// </summary>
public sealed class DirectedPerformanceV01bMuseTests(ITestOutputHelper output)
{
    private const string Muse = MuseVideo2Profile.Id;
    private const string Direction = "Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock the eyes react first, then one step back. Hold the final look.";
    private const string StandInEndpoint = "http://127.0.0.1:5185/";

    [Fact]
    public async Task MuseStaysPlanningOnlyUntilItIsSwitchedOnWithAKeyAndTheKeyHasItsOwnStatusOnlySlot()
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);

            // Off by default: planned with an honest remedy, never prepared.
            var plan = await MusePlanAsync(client, hall);
            Assert.Equal(("NeedsDecision", false), (plan.Status, plan.CanPrepare));
            Assert.StartsWith("Planning only", plan.Remedy);
            Assert.Contains("Production setup", plan.Remedy);
            Assert.Contains(plan.Approvals, item => item.Contains("$0.80", StringComparison.Ordinal));
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, plan.PlanDigest), HttpStatusCode.Conflict, "Planning only");
            var adapter = (await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!.Single(item => item.Id == Muse);
            Assert.Equal((MetaMuseVideoAdapter.PlanningOnly, false), (adapter.State, adapter.CanDispatch));

            // Switched on without a key: still planning only, and it says what is missing.
            await SwitchAsync(client, true);
            var setup = (await client.GetFromJsonAsync<GenerationSetupSummary>("/api/setup/generation", RenderFromBlockoutTests.WebJson))!;
            Assert.True(setup.Meta!.MuseVideoEnabled);
            plan = await MusePlanAsync(client, hall);
            Assert.False(plan.CanPrepare);
            Assert.Contains("save a Meta API key", plan.Remedy);

            // The slot: status only, writes only from the workstation with the header, validated.
            var status = (await client.GetFromJsonAsync<CredentialStatus>("/api/integrations/meta/credential", RenderFromBlockoutTests.WebJson))!;
            Assert.False(status.IsConfigured);
            using (var unheaded = await client.PutAsJsonAsync("/api/integrations/meta/credential", new SaveCredentialRequest(run.Key)))
                Assert.Equal(HttpStatusCode.Forbidden, unheaded.StatusCode);
            using (var shortKey = await SendAsync(client, HttpMethod.Put, "/api/integrations/meta/credential", new SaveCredentialRequest("too short")))
                Assert.Equal(HttpStatusCode.BadRequest, shortKey.StatusCode);
            status = await SaveKeyAsync(client, run.Key);
            Assert.True(status.IsConfigured);
            Assert.DoesNotContain(run.Key, File.ReadAllText(Path.Combine(factory.DataRoot, "credentials", "meta.dpapi"), Encoding.Latin1));
            // The OpenAI slot is its own and untouched.
            Assert.False((await client.GetFromJsonAsync<CredentialStatus>("/api/credentials/openai", RenderFromBlockoutTests.WebJson))!.IsConfigured);
            Assert.False(File.Exists(Path.Combine(factory.DataRoot, "credentials", "openai.dpapi")));

            plan = await MusePlanAsync(client, hall);
            Assert.Equal(("NeedsDecision", true, null), (plan.Status, plan.CanPrepare, plan.Remedy));
            adapter = (await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!.Single(item => item.Id == Muse);
            Assert.Equal(("Ready", true), (adapter.State, adapter.CanDispatch));

            using (var unheaded = await client.DeleteAsync("/api/integrations/meta/credential"))
                Assert.Equal(HttpStatusCode.Forbidden, unheaded.StatusCode);
            using (var deleted = await SendAsync(client, HttpMethod.Delete, "/api/integrations/meta/credential", null))
                Assert.False((await deleted.Content.ReadFromJsonAsync<CredentialStatus>(RenderFromBlockoutTests.WebJson))!.IsConfigured);
            Assert.False((await MusePlanAsync(client, hall)).CanPrepare);
            await SwitchAsync(client, false);
            Assert.StartsWith("Planning only: Meta Muse Video 2 is off", (await MusePlanAsync(client, hall)).Remedy);

            // A saved key does not switch it on: switched off stays planning only, key or not.
            await SaveKeyAsync(client, run.Key);
            var offWithKey = await MusePlanAsync(client, hall);
            Assert.False(offWithKey.CanPrepare);
            Assert.StartsWith("Planning only: Meta Muse Video 2 is off", offWithKey.Remedy);
            adapter = (await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!.Single(item => item.Id == Muse);
            Assert.Equal((MetaMuseVideoAdapter.PlanningOnly, false), (adapter.State, adapter.CanDispatch));
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, offWithKey.PlanDigest), HttpStatusCode.Conflict, "Planning only");
            using (var removed = await SendAsync(client, HttpMethod.Delete, "/api/integrations/meta/credential", null))
                Assert.True(removed.IsSuccessStatusCode);

            Assert.Equal(0, run.Meta.Count);
            Assert.Equal(0, run.Attempts.Count);
            run.AssertKeyNowhere(factory);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task PreparingFreezesATaggedMusePacketFromTheReviewedPlanAndNothingDispatchesItWithoutApproval()
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            await run.TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = await MusePlanAsync(client, hall);
            Assert.Contains("Scaled from", plan.Transformation);

            // Only the reviewed plan, only plain words.
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, null), HttpStatusCode.BadRequest, "Review the Muse plan first");
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, new string('0', 64)), HttpStatusCode.Conflict, "The Muse plan changed");
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, plan.PlanDigest, "Make @Image2 walk to the door."), HttpStatusCode.BadRequest, "plain words");
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, plan.PlanDigest, "Follow <Video 1> exactly."), HttpStatusCode.BadRequest, "plain words");
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version - 1, plan.PlanDigest), HttpStatusCode.Conflict, "The shot changed");

            // The same take id, plan and words freeze the same packet; the guide is conformed once.
            var manifest = await PreparedAsync(client, hall, shot.Version, plan.PlanDigest, takeId: "muse-1");
            var again = await PreparedAsync(client, hall, shot.Version, plan.PlanDigest, takeId: "muse-1");
            Assert.Equal((manifest.Id, manifest.ManifestHash), (again.Id, again.ManifestHash));
            var other = await PreparedAsync(client, hall, shot.Version, plan.PlanDigest, takeId: "muse-2");
            Assert.NotEqual(manifest.Id, other.Id);
            Assert.Equal(1, run.Tools.Conforms);

            var json = await ManifestJsonAsync(factory, manifest.Id);
            Evidence("packet", JsonNode.Parse(json)!["hostedVideo"]!);
            var root = JsonNode.Parse(json)!.AsObject();
            Assert.Equal(4, (int)root["schemaVersion"]!);
            Assert.False(root.ContainsKey("followBlockout"));
            Assert.False(root.ContainsKey("videoSeed"));
            Assert.False(root.ContainsKey("museVideo"));
            var muse = root["hostedVideo"]!.AsObject();
            Assert.Equal(("muse-video-2.0", 5, "16:9", "720p"), ((string)muse["model"]!, (int)muse["duration"]!, (string)muse["ratio"]!, (string)muse["resolution"]!));
            Assert.Equal((80, "2026-12-17", plan.PlanDigest, plan.IntentDigest), ((int)muse["estimatedUsdCents"]!, (string?)muse["pricingDate"], (string)muse["planDigest"]!, (string)muse["intentDigest"]!));
            var uploads = muse["uploads"]!.AsArray();
            Assert.Equal(["guide", "look", "cast"], uploads.Select(item => (string)item!["role"]!));
            Assert.Equal(["@Video1", "@Image1", "@Image2"], uploads.Select(item => (string)item!["tag"]!));
            Assert.Equal(["video", "image", "image"], uploads.Select(item => (string)item!["kind"]!));
            Assert.All(uploads, item => Assert.Matches("^[0-9a-f]{64}$", (string)item!["asset"]!["contentHash"]!));
            // The guide is a 1280 x 720 library copy of the pinned take; the take itself is unchanged.
            var takeHash = await TakeHashAsync(factory, hall.TakeJobId);
            Assert.True((bool)muse["conformed"]!);
            Assert.Equal(takeHash, (string)muse["take"]!["contentHash"]!);
            Assert.NotEqual(takeHash, (string)uploads[0]!["asset"]!["contentHash"]!);
            Assert.Equal(takeHash, await TakeHashAsync(factory, hall.TakeJobId));
            // The look is the start draft; the cast picture is the actor, exactly as planned.
            Assert.Equal(plan.Sends.Where(item => item.Kind == "image").Select(item => item.ContentHash), uploads.Skip(1).Select(item => (string?)item!["asset"]!["contentHash"]));
            var prompt = (string)muse["prompt"]!;
            Assert.StartsWith("Restyle @Video1 with the look of @Image1.", prompt);
            Assert.Contains("@Image2 is Actor", prompt);
            Assert.Contains("MOTION: " + Direction, prompt);
            Assert.Contains("Coat (Wardrobe)", prompt);
            Assert.DoesNotContain("<Picture", prompt);
            Assert.DoesNotContain("<Video", prompt);
            Assert.Null(MetaMuse.CheckTags(prompt, ["@Video1", "@Image1", "@Image2"]));
            // No local path or seed anywhere in the frozen packet.
            Assert.DoesNotContain(factory.DataRoot.Replace("\\", "\\\\"), json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("storagePath", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("seed", muse.ToJsonString(), StringComparison.OrdinalIgnoreCase);

            // Nothing dispatches it without the artist's upload approval, and no other engine makes it.
            await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, Muse)), HttpStatusCode.Conflict, "Nothing was uploaded");
            await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, ComfyUiBlockoutMotionAdapter.AdapterId)), HttpStatusCode.BadRequest, "makes only videos prepared with Follow blockout motion");
            await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, ComfyUiVideoGenerationAdapter.AdapterId)), HttpStatusCode.BadRequest, "prepared for Meta Muse Video 2");

            // The H3 packet from the same take keeps its own section and nothing of Muse.
            await TurnOnAsync(client);
            var h3Plan = (await PlansAsync(client, hall)).Plans.Single(item => item.ProfileId == ComfyUiBlockoutMotionAdapter.AdapterId);
            using (var h3 = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/blockout-motion", new PrepareBlockoutMotionRequest(shot.Version, Direction, VideoQuality.Low, hall.StartCandidateId, null, hall.TakeJobId, h3Plan.PlanDigest)))
            {
                Assert.True(h3.IsSuccessStatusCode, await h3.Content.ReadAsStringAsync());
                var h3Json = JsonNode.Parse(await ManifestJsonAsync(factory, (await h3.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!.Id))!.AsObject();
                Assert.True(h3Json.ContainsKey("followBlockout"));
                Assert.True(h3Json.ContainsKey("videoSeed"));
                Assert.False(h3Json.ContainsKey("hostedVideo"));
                Assert.False(h3Json.ContainsKey("museVideo"));
            }

            // A rotated guide is refused before anything is frozen.
            run.Tools.Rotation = 90;
            await RefusedAsync(await PrepareAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Slowly."), HttpStatusCode.Conflict, "90° rotation");
            Assert.Equal(0, run.Meta.Count);
            Assert.Equal(0, run.Attempts.Count);
            run.AssertKeyNowhere(factory);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task UploadAndGenerateNeedsTheExactConsentThenRunsTheWholeMockedProtocolToATakeThatIsNotCurrent()
    {
        var run = new Run();
        try
        {
            Hall hall;
            HostedVideoTakeSummary take;
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
            {
                hall = await SetUpHallAsync(client);
                await run.TurnOnAsync(client);
                var before = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var plan = await MusePlanAsync(client, hall);
                var manifest = await PreparedAsync(client, hall, before.Version, plan.PlanDigest);

                // The consent view: every file with role, name, size and hash; the estimate; Meta's terms.
                var consent = await ConsentAsync(client, manifest.Id);
                Evidence("consent", consent);
                Assert.True(consent.CanGenerate, consent.Blocked);
                Assert.Equal((manifest.ManifestHash, "Meta", "muse-video-2.0", "127.0.0.1", 80), (consent.ManifestHash, consent.Provider, consent.Model, consent.EndpointHost, consent.EstimatedUsdCents));
                Assert.Equal(["guide", "look", "cast"], consent.Files.Select(file => file.Role));
                Assert.Equal(["guide.mp4", "look.png", "cast.png"], consent.Files.Select(file => file.SentAs));
                Assert.All(consent.Files, file => Assert.True(file.Bytes > 0));
                Assert.Equal(consent.Files.Sum(file => file.Bytes), consent.TotalBytes);
                var packet = JsonNode.Parse(await ManifestJsonAsync(factory, manifest.Id))!["hostedVideo"]!;
                Assert.Equal(packet["uploads"]!.AsArray().Select(item => (string)item!["asset"]!["contentHash"]!), consent.Files.Select(file => file.Sha256));
                Assert.Contains(consent.Notices, notice => notice.Contains("30 days", StringComparison.Ordinal));
                Assert.Contains(consent.Notices, notice => notice.Contains("outside zero data retention", StringComparison.Ordinal));
                Assert.Contains(consent.Notices, notice => notice.Contains("Meta keeps the uploaded files", StringComparison.Ordinal));
                Assert.Equal((string)packet["prompt"]!, consent.Prompt);

                // No approval, a stale view or another packet's hash: refused, and nothing reaches Meta.
                using (var unheaded = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/hosted-generate", new HostedVideoGenerateRequest(manifest.ManifestHash, consent.ConsentDigest)))
                    Assert.Equal(HttpStatusCode.Forbidden, unheaded.StatusCode);
                await RefusedAsync(await GenerateAsync(client, manifest.Id, manifest.ManifestHash, new string('a', 64)), HttpStatusCode.Conflict, "changed since you reviewed them");
                await RefusedAsync(await GenerateAsync(client, manifest.Id, new string('b', 64), consent.ConsentDigest), HttpStatusCode.Conflict, "the packet changed");
                Assert.Equal(0, run.Meta.Count);

                var job = await AcceptedAsync(await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest));
                Assert.Equal((JobState.Queued, Muse, "Video"), (job.State, job.AdapterId, job.Kind));
                Assert.Equal(0, run.Meta.Count);
                await using (var scope = factory.Services.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                    var approval = await db.HostedVideoApprovals.IgnoreQueryFilters().SingleAsync();
                    Assert.Equal((job.Id, manifest.ManifestHash, consent.ConsentDigest, 80), (approval.JobId!.Value, approval.ManifestHash, approval.ConsentDigest, approval.EstimatedUsdCents));
                }
                // Approving the same view twice cannot start a second paid take.
                await RefusedAsync(await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest), HttpStatusCode.Conflict, "Nothing was uploaded");

                await RunJobAsync(factory, job.Id);
                var requests = run.Meta.Requests;
                Evidence("requests", requests.Select(item => $"{item.Method} {item.Path}"));
                Assert.Equal(
                    ["POST /v1/files", "POST /v1/files", "POST /v1/files", "POST /v1/videos", "GET /v1/videos/video-7f3a", "GET /v1/videos/video-7f3a", "GET /v1/videos/video-7f3a", "GET /v1/videos/video-7f3a/content"],
                    requests.Select(item => $"{item.Method} {item.Path}"));
                // Bearer from the slot, on every request, to the configured host only.
                Assert.All(requests, item => Assert.Equal($"Bearer {run.Key}", item.Authorization));
                Assert.All(requests, item => Assert.Equal("127.0.0.1:5185", item.Host));
                // Uploads in tag order, byte for byte the frozen files, under role names.
                Assert.Equal(consent.Files.Select(file => file.Sha256), requests.Take(3).Select(item => item.FileSha256));
                Assert.Equal(["guide.mp4", "look.png", "cast.png"], requests.Take(3).Select(item => item.FileName));
                Assert.Equal(["video_reference", "image_reference", "image_reference"], requests.Take(3).Select(item => item.Purpose));
                // The create body: Muse's own fields, references by Meta file id in tag order, no seed, no path.
                var body = JsonNode.Parse(requests[3].Body!)!.AsObject();
                Evidence("create-body", body);
                Assert.Equal(["model", "duration", "ratio", "resolution", "reference_videos", "reference_images", "prompt", "user"], body.Select(item => item.Key));
                Assert.Equal(("muse-video-2.0", 5, "16:9", "720p"), ((string)body["model"]!, (int)body["duration"]!, (string)body["ratio"]!, (string)body["resolution"]!));
                Assert.Equal(["file-1"], body["reference_videos"]!.AsArray().Select(item => (string)item!["file_id"]!));
                Assert.Equal(["file-2", "file-3"], body["reference_images"]!.AsArray().Select(item => (string)item!["file_id"]!));
                Assert.Equal(consent.Prompt, (string)body["prompt"]!);
                var user = (string)body["user"]!;
                Assert.Matches("^fw-[0-9a-f]{32}$", user);
                Assert.Equal(user, File.ReadAllText(Path.Combine(factory.DataRoot, "credentials", "meta-end-user.txt")).Trim());
                Assert.DoesNotContain("seed", requests[3].Body!, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(":\\\\", requests[3].Body!);
                Assert.DoesNotContain(factory.DataRoot.Replace("\\", "\\\\"), requests[3].Body!, StringComparison.OrdinalIgnoreCase);

                // The take: muted editing copy, original archived unchanged, not current, nothing about the shot moved.
                var after = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                Assert.Equal((before.Version, before.CurrentAssetId, before.Stage), (after.Version, after.CurrentAssetId, after.Stage));
                var takes = await TakesAsync(client, hall.ShotId);
                Evidence("takes", takes);
                take = Assert.Single(takes.Takes);
                Assert.Equal(("Completed", "video-7f3a", "completed", 80, false), (take.State, take.RemoteVideoId, take.RemoteStatus, take.EstimatedUsdCents, take.Stale));
                Assert.Contains("not current", take.Phase);
                Assert.Contains("\"seconds\":5", take.ActualUsage);
                Assert.Equal(run.Meta.TakeBytes, await client.GetByteArrayAsync(take.OriginalUrl));
                var editing = await client.GetByteArrayAsync(take.EditingUrl);
                Assert.Equal(Muted(run.Meta.TakeBytes), editing);
                Assert.DoesNotContain("+audio", Encoding.ASCII.GetString(editing));
                Assert.Contains("Not current and not approved", take.Origin);
                Assert.Equal((before.ProductionVideoAssetId, before.Approval), (after.ProductionVideoAssetId, after.Approval));
                Assert.False((await ConsentAsync(client, manifest.Id)).CanGenerate);

                // Duplicate delivery of the same job does nothing more.
                await RunJobAsync(factory, job.Id);
                Assert.Equal(8, run.Meta.Count);
                // A Muse take is not promoted to Max from here.
                await RefusedAsync(await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/video-jobs/{job.Id}/promote", new { expectedShotVersion = after.Version, adapterId = ComfyUiVideoGenerationAdapter.AdapterId }), HttpStatusCode.BadRequest, "not promoted");
                run.AssertKeyNowhere(factory);
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                Assert.DoesNotContain(run.Key, Encoding.Latin1.GetString(package));
            }

            // After a restart the attempt and its take reopen exactly.
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
            {
                var reopened = Assert.Single((await TakesAsync(client, hall.ShotId)).Takes);
                Assert.Equal(JsonSerializer.Serialize(take), JsonSerializer.Serialize(reopened));
                run.AssertKeyNowhere(factory);
            }
            Assert.Equal(8, run.Meta.Count);
            Assert.Equal(0, run.Attempts.Count);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task ARestartMidPollResumesTheOwnedVideoAndARestartMidSubmissionFailsWithoutSubmittingAgain()
    {
        var run = new Run();
        try
        {
            Hall hall;
            Guid polled, submitting;
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
            {
                hall = await SetUpHallAsync(client);
                await run.TurnOnAsync(client);
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var plan = await MusePlanAsync(client, hall);

                // The process stops while Meta is still working on the video.
                polled = (await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction)).Id;
                using var crash = new CancellationTokenSource();
                run.Meta.StatusBehavior = (poll, _) => { if (poll == 2) crash.Cancel(); return Task.FromResult(StandIn.Json(200, new { id = run.Meta.VideoId, status = "in_progress", progress = 20 })); };
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunJobAsync(factory, polled, crash.Token));
                var stopped = await JobAsync(factory, polled);
                Assert.Equal(("Running", "video-7f3a"), (stopped.State, stopped.ProviderRequestId));

                // The process stops after the create request left but before any id came back.
                submitting = (await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Twice.")).Id;
                using var lost = new CancellationTokenSource();
                run.Meta.CreateBehavior = async (_, token) => { lost.Cancel(); await Task.Delay(Timeout.Infinite, token); return StandIn.Json(500, new { }); };
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunJobAsync(factory, submitting, lost.Token));
                Assert.Null((await JobAsync(factory, submitting)).ProviderRequestId);
            }
            // The second attempt reused the first one's recent uploads: same project, same key, same bytes.
            Assert.Equal(2, run.Meta.Creates);
            Assert.Equal(3, run.Meta.Uploads);

            run.Meta.StatusBehavior = null;
            run.Meta.CreateBehavior = null;
            run.Meta.Polls = 0;
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
            {
                IReadOnlyList<Guid> recovered;
                await using (var scope = factory.Services.CreateAsyncScope())
                    recovered = await scope.ServiceProvider.GetRequiredService<GenerationOrchestrator>().RecoverableJobsAsync(CancellationToken.None);
                Assert.Contains(polled, recovered);
                Assert.Contains(submitting, recovered);
                await RunJobAsync(factory, polled);
                await RunJobAsync(factory, submitting);

                var resumed = await JobAsync(factory, polled);
                Assert.Equal(("Completed", "video-7f3a"), (resumed.State, resumed.ProviderRequestId));
                var ambiguous = await JobAsync(factory, submitting);
                Assert.Equal("Failed", ambiguous.State);
                Assert.Contains("may have received this request", ambiguous.Error);
                Assert.Contains("did not send it again", ambiguous.Error);
                var takes = (await TakesAsync(client, hall.ShotId)).Takes;
                Assert.Equal("Completed", takes.Single(item => item.JobId == polled).State);
                // Neither restart submitted or uploaded anything again: two creates, three uploads, ever.
                Assert.Equal(2, run.Meta.Creates);
                Assert.Equal(3, run.Meta.Uploads);
                // An ambiguous attempt is never retried by itself; another attempt needs a new approval.
                await RefusedAsync(await client.PostAsync($"/api/jobs/{submitting}/retry", null), HttpStatusCode.Conflict, "Nothing was uploaded");
                var consent = await ConsentAsync(client, ambiguous.ManifestId!.Value);
                Assert.True(consent.CanGenerate, consent.Blocked);
                Assert.Contains(consent.Notices, notice => notice.Contains("charged again", StringComparison.Ordinal));
                run.AssertKeyNowhere(factory);
            }
            Assert.Equal(0, run.Attempts.Count);
        }
        finally { run.Dispose(); }
    }

    public static TheoryData<string, string, int> Failures => new()
    {
        // mode, what the job reports, creates sent
        { "create-timeout-after-send", "may have received this request", 1 },
        { "create-5xx", "may have received this request", 1 },
        { "create-200-without-id", "may have received this request", 1 },
        { "create-401", "refused the saved API key (401). Nothing was created", 1 },
        { "create-429-always", "too many at once (429). Nothing was created", 4 },
        { "upload-401", "refused the saved API key (401) while uploading the guide", 0 },
        { "status-failed", "reports video video-7f3a failed: The guide could not be followed.", 1 },
        { "status-expired", "expired before Framewright downloaded it", 1 },
        { "status-401", "refused the saved key (401) while Framewright was following video video-7f3a", 1 },
        { "status-malformed", "could not be read 20 times in a row", 1 },
        { "content-not-mp4", "is not an MP4", 1 },
        { "content-vp9", "is vp9, not H.264", 1 },
        { "content-404", "could not be downloaded (404)", 1 },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task EveryRefusalAndProviderStatusIsReportedAsMetaGaveItAndNothingIsImportedOrResubmitted(string mode, string reported, int creates)
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            await run.TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = await MusePlanAsync(client, hall);
            var job = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction);
            run.Meta.Fail(mode);
            await RunJobAsync(factory, job.Id);

            var failed = await JobAsync(factory, job.Id);
            Evidence(mode, new { failed.State, failed.Error, failed.ProviderRequestId, requests = run.Meta.Requests.Select(item => $"{item.Method} {item.Path}") });
            Assert.Equal("Failed", failed.State);
            Assert.Contains(reported, failed.Error);
            Assert.Equal(creates, run.Meta.Creates);
            Assert.Null(failed.OutputAssetId);
            var take = Assert.Single((await TakesAsync(client, hall.ShotId)).Takes);
            Assert.Equal(("Failed", null), (take.State, take.EditingUrl));
            if (mode.StartsWith("status-", StringComparison.Ordinal) || mode.StartsWith("content-", StringComparison.Ordinal))
                Assert.Equal("video-7f3a", take.RemoteVideoId);
            if (mode is "status-failed" or "status-expired") Assert.Equal(mode["status-".Length..], take.RemoteStatus);
            // The shot is untouched and no other provider was asked anything.
            Assert.Equal(shot.Version, (await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId)).Version);
            Assert.Equal(0, run.Attempts.Count);
            run.AssertKeyNowhere(factory);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task ThrottlingAndPassingOutagesAreWaitedOutWithoutASecondTake()
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            await run.TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = await MusePlanAsync(client, hall);
            var job = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction);

            // Creation is refused twice as too many requests (nothing created), then accepted.
            run.Meta.CreateBehavior = (attempt, _) => Task.FromResult(attempt <= 2 ? StandIn.Throttled(TimeSpan.Zero) : StandIn.Json(200, new { id = run.Meta.VideoId, status = "queued" }));
            // Polling meets a 429 asking for a one-second wait, two 503s, a malformed answer, then the video.
            run.Meta.StatusBehavior = (poll, _) => Task.FromResult(poll switch
            {
                1 => StandIn.Throttled(TimeSpan.FromSeconds(1)),
                2 or 3 => StandIn.Json(503, new { error = new { message = "busy" } }),
                4 => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{not json", Encoding.UTF8, "application/json") },
                5 => StandIn.Json(200, new { id = run.Meta.VideoId, status = "in_progress", progress = 60 }),
                _ => StandIn.Json(200, new { id = run.Meta.VideoId, status = "completed", progress = 100, usage = new { seconds = 5 } }),
            });
            var clock = Stopwatch.StartNew();
            await RunJobAsync(factory, job.Id);
            Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(950), $"Retry-After was not honoured: {clock.Elapsed}.");
            var done = await JobAsync(factory, job.Id);
            Assert.Equal("Completed", done.State);
            Assert.Equal(3, run.Meta.Creates);
            Assert.Equal(6, run.Meta.Polls);
            Assert.Equal(1, run.Meta.Contents);
            Assert.Equal(0, run.Attempts.Count);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task DuplicateContentIsDeduplicatedAndAResultForAnOlderShotIsMarkedStaleWithoutReplacingNewerWork()
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            await run.TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = await MusePlanAsync(client, hall);

            var first = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction);
            await RunJobAsync(factory, first.Id);
            // A second take whose file arrives byte for byte the same.
            var second = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Slower.");
            await RunJobAsync(factory, second.Id);
            var takes = (await TakesAsync(client, hall.ShotId)).Takes;
            var a = takes.Single(item => item.JobId == first.Id);
            var b = takes.Single(item => item.JobId == second.Id);
            Assert.Equal((a.EditingAssetId, a.OriginalAssetId), (b.EditingAssetId, b.OriginalAssetId));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var hashes = await db.Assets.IgnoreQueryFilters().Where(x => x.Kind == "Video").Select(x => x.ContentHash).ToListAsync();
                Assert.Equal(hashes.Count, hashes.Distinct().Count());
            }
            // Both attempts uploaded under this project and key; the second reused the first one's recent uploads.
            Assert.Equal(3, run.Meta.Uploads);

            // A third is approved, then the shot changes before Meta delivers it.
            var third = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Faster.");
            run.Meta.TakeBytes = MuseMovie("hall-010-muse-take-3+audio");
            var current = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            using (var ratified = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/ratify", new RatifyRequest(current.Version, "Approved before a rewrite.")))
                Assert.True(ratified.IsSuccessStatusCode, await ratified.Content.ReadAsStringAsync());
            current = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            using (var edited = await client.PutAsJsonAsync($"/api/shots/{hall.ShotId}", new UpdateShotRequest(
                current.UpdatedAt, current.Title, current.Description + " Newer direction.", current.DurationFrames, current.Camera, current.Action, current.ReferenceIds, current.Constraints)))
                Assert.True(edited.IsSuccessStatusCode, await edited.Content.ReadAsStringAsync());
            var newer = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            Assert.True(newer.Version > shot.Version);
            await RunJobAsync(factory, third.Id);
            var stale = (await TakesAsync(client, hall.ShotId)).Takes.Single(item => item.JobId == third.Id);
            Assert.Equal(("Completed", true), (stale.State, stale.Stale));
            Assert.Contains("the shot changed", stale.Phase);
            var latest = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            Assert.Equal((newer.Version, newer.CurrentAssetId, newer.Description), (latest.Version, latest.CurrentAssetId, latest.Description));
            // A packet from before the change can no longer be approved.
            var old = await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Again.", expectPrepare: false);
            Assert.Null(old);
            Assert.Equal(0, run.Attempts.Count);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task UploadsAreNeverReusedAcrossProjectsOrKeys()
    {
        var run = new Run();
        try
        {
            using var factory = run.Factory();
            using var client = run.Client(factory);
            var hall = await SetUpHallAsync(client);
            await run.TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = await MusePlanAsync(client, hall);
            await RunJobAsync(factory, (await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction)).Id);
            Assert.Equal(3, run.Meta.Uploads);

            // A new key is a new slot: the same files are uploaded again under it.
            await SaveKeyAsync(client, run.Key.Replace("a", "b", StringComparison.Ordinal) + "2");
            await RunJobAsync(factory, (await ApprovedJobAsync(client, hall, shot.Version, plan.PlanDigest, Direction + " Second key.")).Id);
            Assert.Equal(6, run.Meta.Uploads);

            // A copy of the project in a working package uploads its own files.
            var package = await client.GetByteArrayAsync("/api/export/working-package");
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(package);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            content.Add(file, "file", "v01b.zip");
            using var imported = await client.PostAsync("/api/projects/import", content);
            Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
            var copy = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
            (await client.PostAsync($"/api/projects/{copy.ProjectId}/activate", null)).EnsureSuccessStatusCode();
            var copyShot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(item => item.Code == "HALL-010");
            // The copy carries the attempts as history, but not their provider records: those stay with the project that made them.
            Assert.All((await TakesAsync(client, copyShot.Id)).Takes, item => Assert.Equal((null, null), (item.OriginalAssetId, item.RemoteStatus)));
            Guid copyStart;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var startAsset = (await db.CandidateVersions.IgnoreQueryFilters().SingleAsync(x => x.Id == hall.StartCandidateId)).AssetId;
                var startHash = (await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == startAsset)).ContentHash;
                var copyAssets = await db.Assets.IgnoreQueryFilters().Where(x => x.ProjectId == copy.ProjectId && x.ContentHash == startHash).Select(x => x.Id).ToListAsync();
                copyStart = (await db.CandidateVersions.IgnoreQueryFilters().Where(x => x.ShotId == copyShot.Id && x.AssetId != null).ToListAsync()).First(x => copyAssets.Contains(x.AssetId!.Value)).Id;
            }
            var copyHall = hall with { ShotId = copyShot.Id, StartCandidateId = copyStart, TakeJobId = Guid.Empty };
            var copyPlan = (await client.GetFromJsonAsync<ShotVideoPlansSummary>($"/api/shots/{copyShot.Id}/video-plans?expectedShotVersion={copyShot.Version}&startCandidateId={copyHall.StartCandidateId}", RenderFromBlockoutTests.WebJson))!;
            var musePlan = copyPlan.Plans.Single(item => item.ProfileId == Muse);
            copyHall = copyHall with { TakeJobId = copyPlan.Guide!.RenderJobId };
            await RunJobAsync(factory, (await ApprovedJobAsync(client, copyHall, copyShot.Version, musePlan.PlanDigest, Direction)).Id);
            Assert.Equal(9, run.Meta.Uploads);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var files = await db.HostedProviderFiles.IgnoreQueryFilters().ToListAsync();
                Assert.Equal(9, files.Count);
                Assert.Equal(2, files.Select(x => x.ProjectId).Distinct().Count());
                Assert.Equal(9, files.Select(x => x.RemoteFileId).Distinct().Count());
            }
            Assert.Equal(0, run.Attempts.Count);
            run.AssertKeyNowhere(factory);
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task AnExistingDatabaseGainsTheHostedTablesAfterABackup()
    {
        var run = new Run();
        try
        {
            Guid shotId;
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
                shotId = (await SetUpHallAsync(client)).ShotId;

            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(run.DataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-hosted-video-jobs-v35';
                    DROP TABLE "HostedVideoApprovals";
                    DROP TABLE "HostedProviderFiles";
                    DROP TABLE "HostedVideoRuns";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }
            using (var factory = run.Factory())
            using (var client = run.Client(factory))
            {
                var copies = Directory.GetFiles(Path.Combine(run.DataRoot, "schema-backups"), "framewright-before-20261217-hosted-video-jobs-v35-*.db");
                Assert.Single(copies);
                Assert.True(File.Exists(copies[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={copies[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var tables = copy.CreateCommand();
                    tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('HostedVideoApprovals', 'HostedProviderFiles', 'HostedVideoRuns')""";
                    Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                }
                Assert.Empty((await TakesAsync(client, shotId)).Takes);
                await using var scope = factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                Assert.Equal(0, await db.HostedVideoRuns.IgnoreQueryFilters().CountAsync());
            }
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public void TheEndpointIsMetasOverHttpsOrAReviewedLoopbackStandInFromConfigurationOnly()
    {
        static Uri? Resolve(params (string Key, string Value)[] values)
            => MetaEndpointPolicy.Resolve(new ConfigurationBuilder().AddInMemoryCollection(values.Select(item => new KeyValuePair<string, string?>(item.Key, item.Value))).Build(), out _);

        Assert.Equal("https://api.meta.ai/", Resolve()!.ToString());
        Assert.Null(Resolve((MetaMuse.EndpointKey, "http://api.meta.ai/")));
        Assert.Null(Resolve((MetaMuse.EndpointKey, "https://meta.example.com/")));
        Assert.Null(Resolve((MetaMuse.EndpointKey, "http://127.0.0.1:5185/")));
        Assert.Null(Resolve((MetaMuse.EndpointKey, "http://192.168.1.10:5185/"), (MetaMuse.AllowCustomEndpointKey, "true")));
        Assert.Equal("http://127.0.0.1:5185/", Resolve((MetaMuse.EndpointKey, "http://127.0.0.1:5185"), (MetaMuse.AllowCustomEndpointKey, "true"))!.ToString());
        Assert.Equal("https://proxy.example.com/meta/", Resolve((MetaMuse.EndpointKey, "https://proxy.example.com/meta"), (MetaMuse.AllowCustomEndpointKey, "true"))!.ToString());
        // Tags are compiled from plain words and checked one to one.
        Assert.NotNull(MetaMuse.CheckPlainWords("Look at @image2."));
        Assert.NotNull(MetaMuse.CheckPlainWords("<Picture 2> waves."));
        Assert.Null(MetaMuse.CheckPlainWords("Email the actor at the door."));
        Assert.Contains("@Image3", MetaMuse.CheckTags("Use @Video1 @Image1 @Image3", ["@Video1", "@Image1"]));
        Assert.Contains("never names @Image2", MetaMuse.CheckTags("Use @Video1 @Image1", ["@Video1", "@Image1", "@Image2"]));
    }

    [Fact]
    public async Task FfmpegConformsTheGuideReadsRotationAndMutesTheEditingCopyWithoutTouchingThePicture()
    {
        if (MediaTools.FindOnPath("ffmpeg") is null || MediaTools.FindOnPath("ffprobe") is null)
        {
            output.WriteLine("SKIPPED: FFmpeg is not on PATH.");
            return;
        }
        var work = Path.Combine(Path.GetTempPath(), "framewright-v01b-ffmpeg", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var configuration = new ConfigurationBuilder().Build();
            var tools = new FfmpegHostedVideoTools(configuration);
            var probe = new FfprobeVideoMediaProbe(configuration);
            var source = Path.Combine(work, "source.mp4");
            Ffmpeg($"-y -loglevel error -f lavfi -i testsrc=size=320x180:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 5 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{source}\"");
            var facts = (await tools.InspectAsync(source, CancellationToken.None))!;
            Assert.Equal(("h264", 0, true), (facts.VideoCodec, facts.Rotation, facts.HasAudio));
            Assert.Contains("mp4", facts.Container);

            var guide = Path.Combine(work, "guide.mp4");
            Assert.True((await tools.ConformGuideAsync(source, 1280, 720, 24, 120, guide, CancellationToken.None)).Success);
            var conformed = await probe.ValidateAsync(guide, new VideoMediaExpectation(1280, 720, 24, 120), CancellationToken.None);
            Assert.True(conformed.IsValid, conformed.Detail);
            Assert.False((await tools.InspectAsync(guide, CancellationToken.None))!.HasAudio);

            var rotated = Path.Combine(work, "rotated.mp4");
            Ffmpeg($"-y -loglevel error -display_rotation 90 -i \"{guide}\" -c copy \"{rotated}\"");
            Assert.NotEqual(0, (await tools.InspectAsync(rotated, CancellationToken.None))!.Rotation);

            var muted = Path.Combine(work, "muted.mp4");
            Assert.True((await tools.StripAudioAsync(source, muted, CancellationToken.None)).Success);
            var mutedFacts = (await tools.InspectAsync(muted, CancellationToken.None))!;
            Assert.Equal(("h264", false), (mutedFacts.VideoCodec, mutedFacts.HasAudio));
            Assert.True((await probe.ValidateAsync(muted, new VideoMediaExpectation(320, 180, 30, 150), CancellationToken.None)).IsValid);
            // The picture is copied, not re-encoded: the same video packets come out.
            Assert.Equal(VideoPackets(source), VideoPackets(muted));
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { }
        }
    }

    // ---------------------------------------------------------------------

    /// <summary>One isolated run: its own data root, generated test key, stand-in Meta, fake media tools and response log.</summary>
    private sealed class Run : IDisposable
    {
        public string DataRoot { get; } = Path.Combine(Path.GetTempPath(), "framewright-v01b-muse", Guid.NewGuid().ToString("N"));
        public string Key { get; } = "fw-test-meta-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        public ProviderAttempts Attempts { get; } = new();
        public StandIn Meta { get; } = new();
        public FakeTools Tools { get; } = new();
        public ConcurrentQueue<string> Responses { get; } = new();

        public StudioApiFactory Factory() =>
            new(DataRoot, deleteDataRoot: false, startGenerationWorker: false, configureServices: services =>
            {
                services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => new RefuseAndCount(Attempts)));
                services.AddHttpClient(MetaMuseVideoAdapter.ClientName).ConfigurePrimaryHttpMessageHandler(() => new StandInHandler(Meta));
                services.RemoveAll<ISceneVideoEncoder>();
                services.AddSingleton<ISceneVideoEncoder>(new SyntheticTakeEncoder());
                services.RemoveAll<IHostedVideoTools>();
                services.AddSingleton<IHostedVideoTools>(Tools);
            }, settings: new Dictionary<string, string?>
            {
                [MetaMuse.EndpointKey] = StandInEndpoint,
                [MetaMuse.AllowCustomEndpointKey] = "true",
                [MetaMuse.PollIntervalKey] = "20",
            });

        public HttpClient Client(StudioApiFactory factory) => factory.CreateDefaultClient(new Recorder(Responses));

        public async Task TurnOnAsync(HttpClient client)
        {
            await SwitchAsync(client, true);
            await SaveKeyAsync(client, Key);
        }

        /// <summary>The key appears in no API response, frozen packet, audit event, job or hosted record.</summary>
        public void AssertKeyNowhere(StudioApiFactory factory)
        {
            Assert.NotEmpty(Responses);
            Assert.All(Responses, body => Assert.DoesNotContain(Key, body, StringComparison.Ordinal));
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            Assert.All(db.GenerationManifests.IgnoreQueryFilters().Select(x => x.ManifestJson).ToList(), json => Assert.DoesNotContain(Key, json, StringComparison.Ordinal));
            Assert.All(db.AuditEvents.IgnoreQueryFilters().Select(x => x.PayloadJson).ToList(), json => Assert.DoesNotContain(Key, json, StringComparison.Ordinal));
            Assert.All(db.Jobs.IgnoreQueryFilters().ToList(), job => Assert.DoesNotContain(Key, $"{job.Phase}|{job.Error}|{job.Warning}|{job.RequestJson}|{job.ProviderRequestId}", StringComparison.Ordinal));
            Assert.All(db.HostedVideoApprovals.IgnoreQueryFilters().Select(x => x.FilesJson + x.ConsentDigest).ToList(), text => Assert.DoesNotContain(Key, text, StringComparison.Ordinal));
            Assert.All(db.HostedProviderFiles.IgnoreQueryFilters().Select(x => x.CredentialSlotId + x.RemoteFileId).ToList(), text => Assert.DoesNotContain(Key, text, StringComparison.Ordinal));
            Assert.All(db.HostedVideoRuns.IgnoreQueryFilters().Select(x => x.ActualUsageJson + x.RemoteStatus).ToList(), text => Assert.DoesNotContain(Key ?? "", text ?? "", StringComparison.Ordinal));
        }

        public void Dispose()
        {
            try { if (Directory.Exists(DataRoot)) Directory.Delete(DataRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Keeps the body of every API response the test client receives, for the key search.</summary>
    private sealed class Recorder(ConcurrentQueue<string> responses) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            responses.Enqueue($"{request.Method} {request.RequestUri}\n{string.Join("\n", response.Headers.Select(item => $"{item.Key}: {string.Join(",", item.Value)}"))}\n{Encoding.Latin1.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken))}");
            return response;
        }
    }

    internal sealed record Captured(string Method, string Path, string? Authorization, string Host, string? Body, string? FileName, string? Purpose, string? FileSha256);

    /// <summary>
    /// Meta, as the planning assumptions describe it: files, videos, status and
    /// content. Each failure the route must survive can be switched on.
    /// </summary>
    internal sealed class StandIn
    {
        private readonly ConcurrentQueue<Captured> requests = new();
        public Captured[] Requests => [.. requests];
        public int Count => requests.Count;
        public int Uploads, Creates, Polls, Contents;
        public string VideoId { get; } = "video-7f3a";
        public byte[] TakeBytes { get; set; } = MuseMovie("hall-010-muse-take+audio");
        public Func<int, CancellationToken, Task<HttpResponseMessage>>? CreateBehavior { get; set; }
        public Func<int, CancellationToken, Task<HttpResponseMessage>>? StatusBehavior { get; set; }
        public Func<HttpResponseMessage>? ContentBehavior { get; set; }
        public Func<HttpResponseMessage>? UploadBehavior { get; set; }

        public void Add(Captured request) => requests.Enqueue(request);

        public async Task<HttpResponseMessage> RespondAsync(Captured request, CancellationToken cancellationToken)
        {
            if (request is { Method: "POST", Path: "/v1/files" })
            {
                var number = Interlocked.Increment(ref Uploads);
                return UploadBehavior?.Invoke() ?? Json(200, new { id = $"file-{number}", purpose = request.Purpose });
            }
            if (request is { Method: "POST", Path: "/v1/videos" })
            {
                var number = Interlocked.Increment(ref Creates);
                return CreateBehavior is null ? Json(200, new { id = VideoId, status = "queued" }) : await CreateBehavior(number, cancellationToken);
            }
            if (request.Method == "GET" && request.Path == $"/v1/videos/{VideoId}/content")
            {
                Interlocked.Increment(ref Contents);
                if (ContentBehavior is not null) return ContentBehavior();
                var content = new ByteArrayContent(TakeBytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }
            if (request.Method == "GET" && request.Path == $"/v1/videos/{VideoId}")
            {
                var poll = Interlocked.Increment(ref Polls);
                if (StatusBehavior is not null) return await StatusBehavior(poll, cancellationToken);
                return poll switch
                {
                    1 => Json(200, new { id = VideoId, status = "queued", progress = 0 }),
                    2 => Json(200, new { id = VideoId, status = "in_progress", progress = 40 }),
                    _ => Json(200, new { id = VideoId, status = "completed", progress = 100, usage = new { seconds = 5, video_seconds = 5 } }),
                };
            }
            return Json(404, new { error = new { message = "Unknown stand-in route." } });
        }

        public void Fail(string mode)
        {
            switch (mode)
            {
                case "create-timeout-after-send": CreateBehavior = (_, _) => throw new TaskCanceledException("The request timed out after it was sent."); break;
                case "create-5xx": CreateBehavior = (_, _) => Task.FromResult(Json(502, new { error = new { message = "bad gateway" } })); break;
                case "create-200-without-id": CreateBehavior = (_, _) => Task.FromResult(Json(200, new { status = "queued" })); break;
                case "create-401": CreateBehavior = (_, _) => Task.FromResult(Json(401, new { error = new { message = "invalid key" } })); break;
                case "create-429-always": CreateBehavior = (_, _) => Task.FromResult(Throttled(TimeSpan.Zero)); break;
                case "upload-401": UploadBehavior = () => Json(401, new { error = new { message = "invalid key" } }); break;
                case "status-failed": StatusBehavior = (_, _) => Task.FromResult(Json(200, new { id = VideoId, status = "failed", error = new { message = "The guide could not be followed." } })); break;
                case "status-expired": StatusBehavior = (_, _) => Task.FromResult(Json(200, new { id = VideoId, status = "expired" })); break;
                case "status-401": StatusBehavior = (_, _) => Task.FromResult(Json(401, new { error = new { message = "revoked" } })); break;
                case "status-malformed": StatusBehavior = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>gateway</html>") }); break;
                case "content-not-mp4": ContentBehavior = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes("<html>not a movie</html>")) }; break;
                case "content-vp9": TakeBytes = MuseMovie("hall-010-muse-take codec=vp9 +audio"); break;
                case "content-404": ContentBehavior = () => Json(404, new { error = new { message = "gone" } }); break;
                default: throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
            }
        }

        public static HttpResponseMessage Json(int status, object body)
            => new((HttpStatusCode)status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Throttled(TimeSpan wait)
        {
            var response = Json(429, new { error = new { message = "too many requests" } });
            response.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
            return response;
        }
    }

    private sealed class StandInHandler(StandIn meta) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string? body = null, fileName = null, purpose = null, fileHash = null;
            if (request.Content is MultipartFormDataContent form)
            {
                foreach (var part in form)
                {
                    var name = part.Headers.ContentDisposition?.Name?.Trim('"');
                    if (name == "file")
                    {
                        fileName = part.Headers.ContentDisposition?.FileName?.Trim('"');
                        fileHash = Hash(await part.ReadAsByteArrayAsync(cancellationToken));
                    }
                    else if (name == "purpose") purpose = await part.ReadAsStringAsync(cancellationToken);
                }
            }
            else if (request.Content is not null) body = await request.Content.ReadAsStringAsync(cancellationToken);
            var captured = new Captured(request.Method.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), request.RequestUri.Authority, body, fileName, purpose, fileHash);
            meta.Add(captured);
            return await meta.RespondAsync(captured, cancellationToken);
        }
    }

    /// <summary>FFmpeg's hosted work without FFmpeg: tiny marked movies whose markers say codec, rotation and sound.</summary>
    internal sealed class FakeTools : IHostedVideoTools
    {
        public int Conforms;
        public int Rotation { get; set; }

        public Task<HostedVideoFacts?> InspectAsync(string path, CancellationToken cancellationToken)
        {
            var text = Encoding.ASCII.GetString(File.ReadAllBytes(path));
            return Task.FromResult<HostedVideoFacts?>(new("mov,mp4,m4a,3gp,3g2,mj2", text.Contains("codec=vp9", StringComparison.Ordinal) ? "vp9" : "h264",
                text.Contains("rotate=90", StringComparison.Ordinal) ? 90 : Rotation, text.Contains("+audio", StringComparison.Ordinal)));
        }

        public async Task<VideoDeliveryConversion> ConformGuideAsync(string sourcePath, int width, int height, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Conforms);
            await File.WriteAllBytesAsync(outputPath, MuseMovie($"guide-{Hash(await File.ReadAllBytesAsync(sourcePath, cancellationToken))[..16]}-{width}x{height}-{framesPerSecond}-{frameCount}"), cancellationToken);
            return new(true, "Conformed by the test tools.");
        }

        public async Task<VideoDeliveryConversion> StripAudioAsync(string sourcePath, string outputPath, CancellationToken cancellationToken)
        {
            await File.WriteAllBytesAsync(outputPath, Muted(await File.ReadAllBytesAsync(sourcePath, cancellationToken)), cancellationToken);
            return new(true, "Muted by the test tools.");
        }
    }

    // ---------------------------------------------------------------------

    private static byte[] MuseMovie(string marker)
    {
        var bytes = new byte[16 + marker.Length];
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0, 4), 16);
        Encoding.ASCII.GetBytes("ftypisom").CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes(marker).CopyTo(bytes, 16);
        return bytes;
    }

    private static byte[] Muted(byte[] movie)
    {
        var text = Encoding.ASCII.GetString(movie);
        return Encoding.ASCII.GetBytes(text.Replace("+audio", "-muted", StringComparison.Ordinal));
    }

    private static async Task SwitchAsync(HttpClient client, bool on)
    {
        using var saved = await SendAsync(client, HttpMethod.Put, "/api/setup/generation", new GenerationSetupChange("http://127.0.0.1:1/", false, false, false, MetaMuseVideoEnabled: on));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    private static async Task<CredentialStatus> SaveKeyAsync(HttpClient client, string key)
    {
        using var saved = await SendAsync(client, HttpMethod.Put, "/api/integrations/meta/credential", new SaveCredentialRequest(key));
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        return (await saved.Content.ReadFromJsonAsync<CredentialStatus>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    private static async Task<ShotVideoPlansSummary> PlansAsync(HttpClient client, Hall hall)
    {
        var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
        return (await client.GetFromJsonAsync<ShotVideoPlansSummary>($"/api/shots/{hall.ShotId}/video-plans?expectedShotVersion={shot.Version}&renderJobId={hall.TakeJobId}&startCandidateId={hall.StartCandidateId}", RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<VideoPlanSummary> MusePlanAsync(HttpClient client, Hall hall)
        => (await PlansAsync(client, hall)).Plans.Single(plan => plan.ProfileId == Muse);

    private static Task<HttpResponseMessage> PrepareAsync(HttpClient client, Hall hall, int version, string? planDigest, string brief = Direction, string? takeId = null)
        => client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/muse-video", new PrepareHostedVideoRequest(version, brief, hall.StartCandidateId, hall.TakeJobId, planDigest, takeId));

    private static async Task<GenerationManifestSummary> PreparedAsync(HttpClient client, Hall hall, int version, string planDigest, string brief = Direction, string? takeId = null)
    {
        using var prepared = await PrepareAsync(client, hall, version, planDigest, brief, takeId);
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        return (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<HostedVideoConsentSummary> ConsentAsync(HttpClient client, Guid manifestId)
        => (await client.GetFromJsonAsync<HostedVideoConsentSummary>($"/api/manifests/{manifestId}/hosted-consent", RenderFromBlockoutTests.WebJson))!;

    private static Task<HttpResponseMessage> GenerateAsync(HttpClient client, Guid manifestId, string manifestHash, string consentDigest)
        => SendAsync(client, HttpMethod.Post, $"/api/manifests/{manifestId}/hosted-generate", new HostedVideoGenerateRequest(manifestHash, consentDigest));

    private static async Task<JobSummary> AcceptedAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
        }
    }

    /// <summary>Prepare, review the consent and approve it: the artist's whole path to a queued Muse job.</summary>
    private static async Task<JobSummary> ApprovedJobAsync(HttpClient client, Hall hall, int version, string planDigest, string brief)
        => (await ApprovedJobAsync(client, hall, version, planDigest, brief, expectPrepare: true))!;

    private static async Task<JobSummary?> ApprovedJobAsync(HttpClient client, Hall hall, int version, string planDigest, string brief, bool expectPrepare)
    {
        using var prepared = await PrepareAsync(client, hall, version, planDigest, brief);
        if (!expectPrepare)
        {
            Assert.Equal(HttpStatusCode.Conflict, prepared.StatusCode);
            return null;
        }
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        var consent = await ConsentAsync(client, manifest.Id);
        Assert.True(consent.CanGenerate, consent.Blocked);
        return await AcceptedAsync(await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest));
    }

    private static async Task<ShotHostedVideoTakesSummary> TakesAsync(HttpClient client, Guid shotId)
        => (await client.GetFromJsonAsync<ShotHostedVideoTakesSummary>($"/api/shots/{shotId}/muse-takes", RenderFromBlockoutTests.WebJson))!;

    private static async Task RunJobAsync(StudioApiFactory factory, Guid jobId, CancellationToken cancellationToken = default)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GenerationOrchestrator>().RunAsync(jobId, cancellationToken);
    }

    private static async Task<JobRecord> JobAsync(StudioApiFactory factory, Guid jobId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == jobId);
    }

    private static async Task<string> ManifestJsonAsync(StudioApiFactory factory, Guid manifestId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().GenerationManifests.IgnoreQueryFilters().SingleAsync(x => x.Id == manifestId)).ManifestJson;
    }

    private static async Task<string> TakeHashAsync(StudioApiFactory factory, Guid takeJobId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == takeJobId);
        var asset = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == job.OutputAssetId);
        var path = scope.ServiceProvider.GetRequiredService<AssetStore>().ResolveContentPath(asset);
        return Hash(await File.ReadAllBytesAsync(path));
    }

    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string because)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == status, $"{response.StatusCode}: {text}");
            Assert.Contains(because, text, StringComparison.Ordinal);
        }
    }

    private static void Ffmpeg(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("ffmpeg", arguments) { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true })!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
    }

    private static string VideoPackets(string path)
    {
        using var process = Process.Start(new ProcessStartInfo("ffprobe", $"-v error -select_streams v:0 -show_entries packet=size,flags -of csv=p=0 \"{path}\"") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private void Evidence(string step, object? value) =>
        output.WriteLine(JsonSerializer.Serialize(new { v01b = "muse", step, value }));
}
