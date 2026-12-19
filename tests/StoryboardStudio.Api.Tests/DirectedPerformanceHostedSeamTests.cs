using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using static StoryboardStudio.Api.Tests.DirectedPerformanceP00VideoTests;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// The hosted video seam. A second destination, registered only here, goes
/// through V01b's whole route: plan, prepare, consent, approve, submit, a
/// restart mid-follow, reconnect without resubmitting, and a muted,
/// unpromoted import. Meta is not registered in these runs at all, so none of
/// its code can take part; the destination differs from it in every way the
/// contract allows (size, upload order, roles, tags, words, ids).
/// </summary>
public sealed partial class DirectedPerformanceHostedSeamTests
{
    private const string Direction = "Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock the eyes react first, then one step back. Hold the final look.";

    [Fact]
    public async Task ASecondHostedDestinationIsPreparedApprovedSentFollowedAcrossARestartAndImportedWithNoMetaCodeInvolved()
    {
        var run = new SeamRun();
        try
        {
            Hall hall;
            int shotVersion;
            Guid jobId, manifestId, startAssetId;
            using (var factory = run.Factory())
            using (var client = factory.CreateClient())
            {
                // Only the fixture is a hosted destination in this build: Meta's adapter and profile are gone.
                var adapters = (await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!;
                Assert.DoesNotContain(adapters, item => item.Id == MuseVideo2Profile.Id);
                var engine = Assert.Single(adapters, item => item.Hosted);
                Assert.Equal((FixtureDestination.Id, "Hosted service", HostedVideoAdapter.PlanningOnly, false), (engine.Id, engine.Kind, engine.State, engine.CanDispatch));

                hall = await SetUpHallAsync(client);
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                (shotVersion, startAssetId) = (shot.Version, shot.CurrentAssetId!.Value);
                var plans = await PlansAsync(client, hall);
                Assert.DoesNotContain(plans.Plans, plan => plan.ProfileId == MuseVideo2Profile.Id);

                // Off: it plans in its own words and prepares nothing.
                var off = plans.Plans.Single(plan => plan.ProfileId == FixtureDestination.Id);
                Assert.False(off.CanPrepare);
                Assert.StartsWith("Planning only: Test hosted video is off.", off.PrepareNote);
                await RefusedAsync(await PrepareAsync(client, hall, shot.Version, off.PlanDigest), HttpStatusCode.Conflict, "Planning only");
                // V01b's Meta route is an alias for Meta only: it reaches no other destination.
                await RefusedAsync(await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/muse-video", new PrepareHostedVideoRequest(shot.Version, Direction, hall.StartCandidateId, hall.TakeJobId, off.PlanDigest)),
                    HttpStatusCode.ServiceUnavailable, "cannot be sent from this build");

                run.Provider.On = true;
                run.Provider.KeySaved = true;
                var plan = (await PlansAsync(client, hall)).Plans.Single(item => item.ProfileId == FixtureDestination.Id);
                Assert.True(plan.CanPrepare, plan.PrepareNote ?? plan.Remedy);
                Assert.Equal((960, 540, 24), (plan.NativeWidth, plan.NativeHeight, plan.FramesPerSecond));
                Assert.Equal(["start", "cast", "guide"], plan.Sends.Select(media => media.Role));
                Assert.Equal(15, plan.EstimatedUsdCents);
                await RefusedAsync(await PrepareAsync(client, hall, shot.Version, null), HttpStatusCode.BadRequest, "Review the Fixture plan first");
                await RefusedAsync(await PrepareAsync(client, hall, shot.Version, new string('0', 64)), HttpStatusCode.Conflict, "The Fixture plan changed");
                await RefusedAsync(await PrepareAsync(client, hall, shot.Version, plan.PlanDigest, "Move [still 2] to the door."), HttpStatusCode.BadRequest, "plain words");

                // Prepare: a frozen packet at the fixture's size and order, with its own tags, and nothing sent.
                using var prepared = await PrepareAsync(client, hall, shot.Version, plan.PlanDigest);
                Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
                var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
                manifestId = manifest.Id;
                Assert.Equal(1, run.Tools.Conforms);
                var json = await ManifestJsonAsync(factory, manifest.Id);
                var root = JsonNode.Parse(json)!.AsObject();
                Assert.False(root.ContainsKey("videoSeed"));
                Assert.False(root.ContainsKey("followBlockout"));
                Assert.False(root.ContainsKey("museVideo"));
                var packet = root[HostedVideoPackets.Section]!.AsObject();
                Assert.Equal((FixtureDestination.Id, FixtureDestination.Id, "fixture-video-1", 5, "16:9", "540p", 960, 540, 24, 120, true),
                    ((string)packet["adapterId"]!, (string)packet["profileId"]!, (string)packet["model"]!, (int)packet["duration"]!, (string)packet["ratio"]!, (string)packet["resolution"]!,
                     (int)packet["width"]!, (int)packet["height"]!, (int)packet["framesPerSecond"]!, (int)packet["outputFrames"]!, (bool)packet["conformed"]!));
                var uploads = packet["uploads"]!.AsArray();
                Assert.Equal(["start", "cast", "guide"], uploads.Select(item => (string)item!["role"]!));
                Assert.Equal(["[still 1]", "[still 2]", "[clip 1]"], uploads.Select(item => (string)item!["tag"]!));
                var prompt = (string)packet["prompt"]!;
                Assert.StartsWith("Follow [clip 1] for camera and timing only.", prompt);
                Assert.Matches(@"\[still 2\] [^\n]*Actor", prompt);
                Assert.Contains("DIRECTION: " + Direction, prompt);
                Assert.Contains("FIXTURE HOSTED VIDEO:", manifest.CreativeBrief);
                // A packet frozen under V01b's own section is read the same way, so an old Muse packet stays hosted.
                var legacy = HostedVideoPackets.Read(json.Replace($"\"{HostedVideoPackets.Section}\"", "\"museVideo\"", StringComparison.Ordinal));
                Assert.Equal((FixtureDestination.Id, prompt, 3), (legacy!.AdapterId, legacy.Prompt, legacy.Uploads.Length));
                Assert.Null(HostedVideoPackets.Read(json.Replace($"\"{HostedVideoPackets.Section}\"", "\"somethingElse\"", StringComparison.Ordinal)));

                // The packet has exactly one engine, and that engine sends only what was approved.
                await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, ComfyUiVideoGenerationAdapter.AdapterId)),
                    HttpStatusCode.BadRequest, "This video was prepared for Test hosted video. Only that route can make it.");
                await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, FixtureDestination.Id)),
                    HttpStatusCode.Conflict, "Nothing was uploaded: Test hosted video needs your approval");
                // And the hosted engine makes nothing it was not prepared for: an ordinary video packet of this shot is refused.
                using (var ordinary = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/video-manifests/prepare", new PrepareVideoManifestRequest(shot.Version, "An ordinary push in.")))
                {
                    Assert.True(ordinary.IsSuccessStatusCode, await ordinary.Content.ReadAsStringAsync());
                    var packet2 = (await ordinary.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
                    Assert.Null(HostedVideoPackets.Read(await ManifestJsonAsync(factory, packet2.Id)));
                    await RefusedAsync(await client.PostAsJsonAsync($"/api/manifests/{packet2.Id}/dispatch", new DispatchManifestRequest(packet2.ManifestHash, FixtureDestination.Id)),
                        HttpStatusCode.BadRequest, "Test hosted video makes only videos prepared for it.");
                }

                // The consent, in the fixture's words, and nothing has reached it.
                var consent = (await client.GetFromJsonAsync<HostedVideoConsentSummary>($"/api/manifests/{manifest.Id}/hosted-consent", RenderFromBlockoutTests.WebJson))!;
                Assert.True(consent.CanGenerate, consent.Blocked);
                Assert.Equal(("Test provider", "fixture-video-1", "fixture.invalid", 15), (consent.Provider, consent.Model, consent.EndpointHost, consent.EstimatedUsdCents));
                Assert.Equal(["start.png", "cast.png", "guide.mp4"], consent.Files.Select(file => file.SentAs));
                Assert.Equal(uploads.Select(item => (string)item!["asset"]!["contentHash"]!), consent.Files.Select(file => file.Sha256));
                Assert.Contains("Files are sent to Test provider under role names (start.png, cast.png, guide.mp4), not their library names.", consent.Notices);
                Assert.Contains(FixtureDestination.Notice, consent.Notices);
                Assert.Equal(0, run.Provider.Calls);
                await RefusedAsync(await GenerateAsync(client, manifest.Id, manifest.ManifestHash, new string('a', 64)), HttpStatusCode.Conflict, "changed since you reviewed them");
                using (var noHeader = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/hosted-generate", new HostedVideoGenerateRequest(manifest.ManifestHash, consent.ConsentDigest)))
                    Assert.Equal(HttpStatusCode.Forbidden, noHeader.StatusCode);
                Assert.Equal(0, run.Provider.Calls);

                // Approve, then the process stops while the fixture is still working on the video.
                using var approved = await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest);
                Assert.True(approved.StatusCode == HttpStatusCode.Accepted, await approved.Content.ReadAsStringAsync());
                jobId = (await approved.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id;
                using var crash = new CancellationTokenSource();
                run.Provider.PollBehavior = poll =>
                {
                    if (poll == 2) crash.Cancel();
                    return HostedPollResult.Reported(HostedRemoteState.Working, "rendering", 30);
                };
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunJobAsync(factory, jobId, crash.Token));
                var stopped = await JobAsync(factory, jobId);
                Assert.Equal(("Running", FixtureProvider.VideoId), (stopped.State, stopped.ProviderRequestId));
                Assert.Equal((3, 1, 0), (run.Provider.Uploads.Count, run.Provider.Submits, run.Provider.Fetches));
                Assert.Equal(["start.png", "cast.png", "guide.mp4"], run.Provider.Uploads.Select(item => item.SentAs));
                Assert.Equal(consent.Files.Select(file => file.Sha256), run.Provider.Uploads.Select(item => item.Sha256));
                Assert.Equal(prompt, run.Provider.SubmittedPrompt);
            }

            // After a restart the job is recovered by the id it owns, followed, and never sent again.
            run.Provider.PollBehavior = null;
            run.Provider.Polls = 0;
            using (var factory = run.Factory())
            using (var client = factory.CreateClient())
            {
                IReadOnlyList<Guid> recovered;
                await using (var scope = factory.Services.CreateAsyncScope())
                    recovered = await scope.ServiceProvider.GetRequiredService<GenerationOrchestrator>().RecoverableJobsAsync(CancellationToken.None);
                Assert.Contains(jobId, recovered);
                await RunJobAsync(factory, jobId);

                var done = await JobAsync(factory, jobId);
                Assert.Equal(("Completed", FixtureProvider.VideoId, "Fixture take ready for review · not current"), (done.State, done.ProviderRequestId, done.Phase));
                Assert.Equal((3, 1, 1), (run.Provider.Uploads.Count, run.Provider.Submits, run.Provider.Fetches));
                Assert.True(run.Provider.Polls >= 2);

                // The take: muted for editing, the original archived with its sound, beside the shot and not current.
                var take = Assert.Single((await TakesAsync(client, hall.ShotId)).Takes);
                Assert.Equal((jobId, manifestId, "Completed", FixtureProvider.VideoId, "done", false), (take.JobId, take.ManifestId, take.State, take.RemoteVideoId, take.RemoteStatus, take.Stale));
                Assert.Equal((FixtureDestination.Id, "Test hosted video", "Test provider", 15), (take.ProfileId, take.Destination, take.Provider, take.EstimatedUsdCents));
                Assert.Contains("\"seconds\":5", take.ActualUsage);
                Assert.Contains("Made by Test hosted video", take.Origin);
                Assert.NotEqual(take.OriginalAssetId, take.EditingAssetId);
                var editing = Encoding.ASCII.GetString(await client.GetByteArrayAsync(take.EditingUrl));
                var original = Encoding.ASCII.GetString(await client.GetByteArrayAsync(take.OriginalUrl));
                Assert.DoesNotContain("+audio", editing, StringComparison.Ordinal);
                Assert.Contains("+audio", original, StringComparison.Ordinal);
                Assert.Equal((done.OutputAssetId, "hall-010-fixture-fxvideo0001.mp4"), (take.EditingAssetId, await FileNameAsync(factory, take.EditingAssetId!.Value)));
                Assert.Equal("hall-010-fixture-fxvideo0001-original.mp4", await FileNameAsync(factory, take.OriginalAssetId!.Value));
                // The Meta alias lists Meta's takes only.
                Assert.Empty((await client.GetFromJsonAsync<ShotHostedVideoTakesSummary>($"/api/shots/{hall.ShotId}/muse-takes", RenderFromBlockoutTests.WebJson))!.Takes);

                // The shot is untouched, and the take is not promoted to Max from here.
                var after = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                Assert.Equal((shotVersion, startAssetId), (after.Version, after.CurrentAssetId));
                await RefusedAsync(await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/video-jobs/{jobId}/promote", new { expectedShotVersion = after.Version, adapterId = ComfyUiVideoGenerationAdapter.AdapterId }),
                    HttpStatusCode.BadRequest, "not promoted");

                // Nothing but the fixture was asked anything, and its session was opened with its own slot.
                Assert.Equal(0, run.Attempts.Count);
                Assert.All(run.Provider.Uploads, item => Assert.Equal(FixtureProvider.Slot, item.Slot));
                await using var scope2 = factory.Services.CreateAsyncScope();
                var db = scope2.ServiceProvider.GetRequiredService<StudioDbContext>();
                Assert.Equal(["Test provider"], await db.HostedVideoRuns.IgnoreQueryFilters().Select(x => x.Provider).Distinct().ToListAsync());
                Assert.Equal(3, await db.HostedProviderFiles.IgnoreQueryFilters().CountAsync(x => x.Provider == "Test provider" && x.CredentialSlotId == FixtureProvider.Slot));
            }
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task AJobWhoseApprovalIsGoneSendsNothingWhenItRuns()
    {
        var run = new SeamRun();
        try
        {
            using var factory = run.Factory();
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            (run.Provider.On, run.Provider.KeySaved) = (true, true);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plan = (await PlansAsync(client, hall)).Plans.Single(item => item.ProfileId == FixtureDestination.Id);
            using var prepared = await PrepareAsync(client, hall, shot.Version, plan.PlanDigest);
            Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
            var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
            var consent = (await client.GetFromJsonAsync<HostedVideoConsentSummary>($"/api/manifests/{manifest.Id}/hosted-consent", RenderFromBlockoutTests.WebJson))!;
            using var approved = await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest);
            Assert.True(approved.StatusCode == HttpStatusCode.Accepted, await approved.Content.ReadAsStringAsync());
            var jobId = (await approved.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id;

            // The job exists but its approval does not: however that came about, the runner itself sends nothing.
            await using (var scope = factory.Services.CreateAsyncScope())
                Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<StudioDbContext>().HostedVideoApprovals.IgnoreQueryFilters().Where(x => x.JobId == jobId).ExecuteDeleteAsync());
            await RunJobAsync(factory, jobId);
            var failed = await JobAsync(factory, jobId);
            Assert.Equal("Failed", failed.State);
            Assert.Contains("this job has no upload approval", failed.Error, StringComparison.Ordinal);
            Assert.Equal((0, 0), (run.Provider.Calls, run.Attempts.Count));
        }
        finally { run.Dispose(); }
    }

    [Fact]
    public async Task ADestinationsFileIsCutOffAtTheLimitHoweverItIsWritten()
    {
        // Any destination writes its returned file through this stream; past the limit nothing more reaches the disk.
        using var inner = new MemoryStream();
        await using var bounded = new BoundedWriteStream(inner, 8, () => new GenerationDispatchException("larger than Framewright accepts", true));
        await bounded.WriteAsync(new byte[5]);
        await Assert.ThrowsAsync<GenerationDispatchException>(() => bounded.WriteAsync(new byte[4]).AsTask());
        Assert.Throws<GenerationDispatchException>(() => bounded.Write(new byte[4], 0, 4));
        await Assert.ThrowsAsync<GenerationDispatchException>(() => new MemoryStream(new byte[16]).CopyToAsync(new BoundedWriteStream(new MemoryStream(), 8, () => new GenerationDispatchException("larger", true))));
        Assert.Equal(5, inner.Length);
    }

    [Fact]
    public void AHostedDestinationWithoutAFixedSizeOrItsOwnAdapterIdIsRefusedWhenItIsRegistered()
    {
        var tools = new DirectedPerformanceV01bMuseTests.FakeTools();
        var probe = new AcceptingTestVideoMediaProbe();
        var sized = new HostedVideoAdapter<FixtureDestination>(new FixtureDestination(new FixtureProvider()), tools, probe);
        Assert.Equal(FixtureDestination.Id, sized.Describe().Id);
        Assert.True(sized.Describe().Hosted);
        foreach (var profile in new[] { FixtureDestination.Profile with { NativeWidth = null }, FixtureDestination.Profile with { AdapterId = "another" }, FixtureDestination.Profile with { Locality = VideoProfileV1.Local } })
            Assert.Throws<InvalidOperationException>(() => new HostedVideoAdapter<FixtureDestination>(new FixtureDestination(new FixtureProvider { Profile = profile }), tools, probe));
    }

    // ---------------------------------------------------------------------

    /// <summary>One isolated run: its own data root, the fixture provider, fake media tools, and every HTTP client refused and counted.</summary>
    internal sealed class SeamRun : IDisposable
    {
        public string DataRoot { get; } = Path.Combine(Path.GetTempPath(), "framewright-hosted-seam", Guid.NewGuid().ToString("N"));
        public ProviderAttempts Attempts { get; } = new();
        public FixtureProvider Provider { get; } = new();
        public DirectedPerformanceV01bMuseTests.FakeTools Tools { get; } = new();

        public StudioApiFactory Factory() =>
            new(DataRoot, deleteDataRoot: false, startGenerationWorker: false, configureServices: services =>
            {
                services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => new RefuseAndCount(Attempts)));
                services.RemoveAll<ISceneVideoEncoder>();
                services.AddSingleton<ISceneVideoEncoder>(new SyntheticTakeEncoder());
                services.RemoveAll<IHostedVideoTools>();
                services.AddSingleton<IHostedVideoTools>(Tools);
                // Meta is not part of this build: neither its destination nor its adapter is registered.
                services.RemoveAll<MetaMuseVideoDestination>();
                foreach (var meta in services.Where(item => item.ImplementationType == typeof(HostedVideoAdapter<MetaMuseVideoDestination>)).ToList()) services.Remove(meta);
                services.AddSingleton(Provider);
                services.AddHostedVideoDestination<FixtureDestination>();
            });

        public void Dispose()
        {
            try { if (Directory.Exists(DataRoot)) Directory.Delete(DataRoot, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The fixture's remote side: what it was sent and how it answers. It outlives a restart, as a provider would.</summary>
    internal sealed class FixtureProvider
    {
        public const string VideoId = "fx-video-0001";
        public const string Slot = "fixture-slot-1";
        private int calls;
        public VideoProfileV1 Profile { get; init; } = FixtureDestination.Profile;
        public bool On { get; set; }
        public bool KeySaved { get; set; }
        public ConcurrentQueue<(string SentAs, string Sha256, string Slot)> Uploads { get; } = new();
        public int Submits { get; private set; }
        public int Polls { get; set; }
        public int Fetches { get; private set; }
        public string? SubmittedPrompt { get; private set; }
        public Func<int, HostedPollResult>? PollBehavior { get; set; }
        public int Calls => calls;

        public string Upload(HostedVideoUpload upload, string slot)
        {
            Interlocked.Increment(ref calls);
            Uploads.Enqueue((HostedVideoPackets.UploadName(upload.Role, upload.Kind, upload.Asset.OriginalFileName), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(upload.Path))).ToLowerInvariant(), slot));
            return $"fx-file-{Uploads.Count}";
        }

        public HostedSubmitResult Submit(HostedVideoInput input)
        {
            Interlocked.Increment(ref calls);
            Submits++;
            SubmittedPrompt = input.Prompt;
            return HostedSubmitResult.Accepted(VideoId);
        }

        public HostedPollResult Poll()
        {
            Interlocked.Increment(ref calls);
            Polls++;
            return PollBehavior?.Invoke(Polls) ?? (Polls == 1
                ? HostedPollResult.Reported(HostedRemoteState.Working, "rendering", 50)
                : HostedPollResult.Reported(HostedRemoteState.Completed, "done", 100, usage: "{\"seconds\":5}"));
        }

        public async Task FetchAsync(Stream target, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            Fetches++;
            const string marker = "fixture-take+audio";
            var bytes = new byte[16 + marker.Length];
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0, 4), 16);
            Encoding.ASCII.GetBytes("ftypisom").CopyTo(bytes, 4);
            Encoding.ASCII.GetBytes(marker).CopyTo(bytes, 16);
            await target.WriteAsync(bytes, cancellationToken);
        }
    }

    /// <summary>
    /// A hosted destination that exists only in tests. Its figures are
    /// fixtures, not a provider's: 960 × 540 at 24 fps, pictures before the
    /// guide, a start picture and one cast picture, bracketed tags.
    /// </summary>
    internal sealed partial class FixtureDestination(FixtureProvider provider) : IHostedVideoDestination
    {
        public const string Id = "test-hosted-video";
        public const string Notice = "The test provider is a fixture: nothing leaves the test process.";

        public static VideoProfileV1 Profile { get; } = new(
            Id, "Test hosted video · edit this performance", "Test hosted", "Test hosted video (fixture)", AdapterId: Id, Provider: "Test provider",
            FollowsPerformance: true, VideoProfileV1.Remote,
            MaxPictures: 2, FirstPictureRole: "start", Tagged: false, GuideFirst: false,
            NativeWidth: 960, NativeHeight: 540, AspectRatio: "16:9", FramesPerSecond: 24,
            MinGuideSeconds: 2, MaxGuideSeconds: 20, MinOutputSeconds: 2, MaxOutputSeconds: 20, GuideGridStep: 1, GuideGridOffset: 0,
            Seed: false, GuideUsdCentsPerSecond: 1, OutputUsdCentsPerSecond: 2, PricingDate: "2026-12-18",
            Retention: "A fixture: nothing is kept anywhere.", Unsupported: ["No seed."]);

        VideoProfileV1 IHostedVideoDestination.Profile => provider.Profile;

        public HostedVideoTerms Terms { get; } = new("Test hosted video", "Fixture", "Test provider", "fixture-video-1", "16:9", "540p", "fixture", [Notice]);

        [GeneratedRegex(@"\[(?:clip|still) [0-9]+\]", RegexOptions.CultureInvariant)]
        private static partial Regex FixtureTag();

        public HostedVideoReadiness Readiness() => new(provider.On, provider.KeySaved, "fixture.invalid", null);

        public string? CheckPlainWords(string direction) => FixtureTag().IsMatch(direction) ? "Write the direction in plain words; the fixture adds its own tags." : null;

        public string Tag(string kind, int number) => kind == "video" ? $"[clip {number}]" : $"[still {number}]";

        public string Prompt(HostedPromptInput input)
        {
            var guide = input.Uploads.Single(item => item.Kind == "video").Tag;
            var text = new StringBuilder().Append("Follow ").Append(guide).Append(" for camera and timing only.\n");
            foreach (var picture in input.Uploads.Where(item => item.Kind == "image"))
                text.Append(picture.Tag).Append(picture.Line is null ? " is the first frame." : $" {picture.Line}").Append('\n');
            text.Append("DIRECTION: ").Append(input.Direction.Trim());
            if (input.WordsOnly.Count > 0) text.Append("\nWORDS ONLY: ").AppendJoin("; ", input.WordsOnly);
            return text.ToString();
        }

        public string? CheckTags(string prompt, IReadOnlyList<string> uploadTags)
        {
            var named = FixtureTag().Matches(prompt).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
            return named.Length == uploadTags.Count && uploadTags.All(tag => named.Contains(tag, StringComparer.Ordinal)) ? null : "The fixture prompt does not name each upload once.";
        }

        public string Contract(int guideFrames, bool conformed) => $"FIXTURE HOSTED VIDEO: {guideFrames} guide frames{(conformed ? ", conformed" : "")}.";

        public bool CanResume(string remoteId) => remoteId.StartsWith("fx-", StringComparison.Ordinal);

        public IHostedVideoSession Open()
            => provider.KeySaved ? new Session(provider) : throw new GenerationDispatchException("No fixture key is saved. Nothing was uploaded.");

        private sealed class Session(FixtureProvider provider) : IHostedVideoSession
        {
            public string CredentialSlotId => FixtureProvider.Slot;
            public TimeSpan PollInterval => TimeSpan.FromMilliseconds(10);
            public TimeSpan MaxWait => TimeSpan.FromMinutes(2);
            public Task<string> UploadAsync(HostedVideoUpload upload, CancellationToken cancellationToken) => Task.FromResult(provider.Upload(upload, CredentialSlotId));
            public Task<HostedSubmitResult> SubmitAsync(HostedVideoInput input, IReadOnlyList<HostedUploadedFile> files, CancellationToken cancellationToken) => Task.FromResult(provider.Submit(input));
            public Task<HostedPollResult> PollAsync(string remoteId, CancellationToken cancellationToken) => Task.FromResult(provider.Poll());
            public Task FetchAsync(string remoteId, Stream target, CancellationToken cancellationToken) => provider.FetchAsync(target, cancellationToken);
        }
    }

    // ---------------------------------------------------------------------

    /// <summary>
    /// A finished fixture take beside the hall shot, made through the whole
    /// hosted route (prepare, consent, approve, run, muted import) with
    /// nothing leaving the process. Returns its completed job.
    /// </summary>
    internal static async Task<JobRecord> HostedTakeAsync(StudioApiFactory factory, HttpClient client, SeamRun run, Hall hall)
    {
        (run.Provider.On, run.Provider.KeySaved) = (true, true);
        var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
        var plan = (await PlansAsync(client, hall)).Plans.Single(item => item.ProfileId == FixtureDestination.Id);
        using var prepared = await PrepareAsync(client, hall, shot.Version, plan.PlanDigest);
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        var consent = (await client.GetFromJsonAsync<HostedVideoConsentSummary>($"/api/manifests/{manifest.Id}/hosted-consent", RenderFromBlockoutTests.WebJson))!;
        using var approved = await GenerateAsync(client, manifest.Id, manifest.ManifestHash, consent.ConsentDigest);
        Assert.True(approved.StatusCode == HttpStatusCode.Accepted, await approved.Content.ReadAsStringAsync());
        var jobId = (await approved.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id;
        await RunJobAsync(factory, jobId);
        var done = await JobAsync(factory, jobId);
        Assert.True(done.State == nameof(JobState.Completed), done.Error);
        Assert.Equal(0, run.Attempts.Count);
        return done;
    }

    private static async Task<ShotVideoPlansSummary> PlansAsync(HttpClient client, Hall hall)
    {
        var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
        return (await client.GetFromJsonAsync<ShotVideoPlansSummary>($"/api/shots/{hall.ShotId}/video-plans?expectedShotVersion={shot.Version}&renderJobId={hall.TakeJobId}&startCandidateId={hall.StartCandidateId}", RenderFromBlockoutTests.WebJson))!;
    }

    private static Task<HttpResponseMessage> PrepareAsync(HttpClient client, Hall hall, int version, string? planDigest, string brief = Direction)
        => client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/hosted-video/{FixtureDestination.Id}", new PrepareHostedVideoRequest(version, brief, hall.StartCandidateId, hall.TakeJobId, planDigest));

    private static async Task<HttpResponseMessage> GenerateAsync(HttpClient client, Guid manifestId, string manifestHash, string consentDigest)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/manifests/{manifestId}/hosted-generate") { Content = JsonContent.Create(new HostedVideoGenerateRequest(manifestHash, consentDigest)) };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    private static async Task<ShotHostedVideoTakesSummary> TakesAsync(HttpClient client, Guid shotId)
        => (await client.GetFromJsonAsync<ShotHostedVideoTakesSummary>($"/api/shots/{shotId}/hosted-takes?profileId={FixtureDestination.Id}", RenderFromBlockoutTests.WebJson))!;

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

    private static async Task<string> FileNameAsync(StudioApiFactory factory, Guid assetId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == assetId)).OriginalFileName;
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
}
