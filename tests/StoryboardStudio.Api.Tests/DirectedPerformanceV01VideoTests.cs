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
using static StoryboardStudio.Api.Tests.DirectedPerformanceP00VideoTests;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// V01 · pick a pinned guide and see read-only plans for local H3, Meta Muse
/// Video 2 and an image-only destination in one place. HALL-010 is built
/// through the production path with no generator: its 120-frame take is
/// encoded by a stand-in for FFmpeg, and every HTTP client the application
/// makes counts the attempt and is refused, so a plan that asked a provider
/// anything would show up as an attempt.
/// </summary>
public sealed class DirectedPerformanceV01VideoTests(ITestOutputHelper output)
{
    private const string H3 = ComfyUiBlockoutMotionAdapter.AdapterId;
    private const string Stills = ComfyUiVideoGenerationAdapter.AdapterId;
    private const string Muse = MuseVideo2Profile.Id;
    private const string Direction = "Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock two seconds in, the eyes react first. Release at 2.5 seconds, take one step back and plant the rear foot at frame 82. Hold the final look.";

    [Fact]
    public async Task APinnedTakePlansH3MuseAndAnImageOnlyDestinationFromOneSourceAndKeepsItThroughADecoyARestartAndAPackage()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-v01-video", Guid.NewGuid().ToString("N"));
        var attempts = new ProviderAttempts();
        try
        {
            Hall hall;
            ShotVideoChoiceSummary saved;
            string intent;
            Guid decoyJobId;
            using (var factory = Factory(dataRoot, attempts))
            using (var client = factory.CreateClient())
            {
                hall = await SetUpHallAsync(client);
                await TurnOnAsync(client);
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var project = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project;
                var takeHash = await AssetHashAsync(factory, hall.TakeJobId);

                // Nothing is pinned yet: the plan follows the shot's only take and says it is not pinned.
                var first = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
                Evidence("plans-unpinned", first);
                Assert.Null(first.Refusal);
                Assert.Null(first.Choice);
                Assert.False(first.GuidePinned);
                Assert.Equal(hall.TakeJobId, first.Guide!.RenderJobId);
                Assert.Equal(takeHash, first.Guide.ContentHash);
                Assert.Equal((120, 24, hall.BindingId), (first.Guide.FrameCount, first.Guide.FramesPerSecond, first.Guide.BindingId));
                Assert.Equal([H3, Muse, Stills], first.Plans.Select(plan => plan.ProfileId));

                var h3 = first.Plans.Single(plan => plan.ProfileId == H3);
                var muse = first.Plans.Single(plan => plan.ProfileId == Muse);
                var stills = first.Plans.Single(plan => plan.ProfileId == Stills);
                // The same source, intent and creative inputs for both video profiles.
                Assert.All(first.Plans, plan => Assert.Equal(first.IntentDigest, plan.IntentDigest));
                Assert.Equal(takeHash, h3.GuideHash);
                Assert.Equal(takeHash, muse.GuideHash);
                Assert.Equal(3, first.Plans.Select(plan => plan.ProfileDigest).Distinct().Count());
                Assert.Equal(3, first.Plans.Select(plan => plan.PlanDigest).Distinct().Count());

                // H3, local: reads 107 of the 120 guide frames on its 17k+5 grid and renders 124 for a 120-frame shot.
                Assert.Equal(("Ready", true, "Local"), (h3.Status, h3.CanPrepare, h3.Locality));
                Assert.Equal((120, 107, 13, 124, 120), (h3.GuideFrames, h3.GuideFramesRead, h3.UnreadGuideFrames, h3.OutputFrames, h3.DeliveryFrames));
                Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>", "<Video 1>"], h3.Sends.Select(media => media.Tag));
                Assert.Equal(["Start frame", "Actor", "Coat"], h3.Sends.Where(media => media.Kind == "image").Select(media => media.Name));
                Assert.Equal(["Hall look"], h3.WordsOnly);
                Assert.True(h3.Sends.Single(media => media.Role == "guide").Silent);
                Assert.Equal(0, h3.EstimatedUsdCents);
                Assert.True(h3.Seed);
                Assert.Empty(h3.Approvals);
                Assert.Contains("Stays on this computer", h3.Exposure);
                var canvas = ProductionVideoContract.VideoCanvas(project.DeliveryWidth, project.DeliveryHeight, VideoQuality.Low);
                Assert.Equal(canvas, (h3.NativeWidth, h3.NativeHeight));
                Assert.Contains("The last 4 rendered frames are trimmed", h3.DeliveryConversion);

                // Muse Video 2, remote and planning only: 1280 x 720, one silent guide, a look and a cast picture, 80 cents.
                Assert.Equal(("NeedsDecision", false, "Remote"), (muse.Status, muse.CanPrepare, muse.Locality));
                Assert.Contains("Planning only", muse.Remedy);
                Assert.Equal((1280, 720, 24), (muse.NativeWidth, muse.NativeHeight, muse.FramesPerSecond));
                Assert.Equal((120, 120, 0, 120, 5d), (muse.GuideFrames, muse.GuideFramesRead, muse.UnreadGuideFrames, muse.OutputFrames, muse.OutputSeconds));
                Assert.Equal(["guide", "look", "cast"], muse.Sends.Select(media => media.Role));
                Assert.Equal(["Blockout take · 120 frames at 24 fps", "Start frame", "Actor"], muse.Sends.Select(media => media.Name));
                Assert.True(muse.Sends[0].Silent);
                Assert.Equal(["Coat", "Hall look"], muse.WordsOnly);
                Assert.Equal(80, muse.EstimatedUsdCents);
                Assert.Equal("2026-12-17", muse.PricingDate);
                Assert.False(muse.Seed);
                Assert.Contains("No selectable seed.", muse.Unsupported);
                Assert.Contains("Would upload media to Meta", muse.Exposure);
                Assert.Contains("30 days", muse.Exposure);
                Assert.Contains(muse.Approvals, approval => approval.StartsWith("Send the silent guide and 2 pictures to Meta", StringComparison.Ordinal));
                Assert.Contains(muse.Approvals, approval => approval.Contains("$0.80", StringComparison.Ordinal));
                // The start frame and cast pictures are the very same files H3 would get.
                Assert.Equal(h3.Sends.Where(media => media.Kind == "image").Take(2).Select(media => media.ContentHash), muse.Sends.Where(media => media.Kind == "image").Select(media => media.ContentHash));

                // H3 from stills is a video route, but it accepts images only.
                Assert.Equal(("Unavailable", false, false), (stills.Status, stills.FollowsPerformance, stills.CanPrepare));
                Assert.Equal(VideoProfiles.ImageOnlyRemedy, stills.Remedy);
                Assert.Empty(stills.Sends);
                Assert.Null(stills.EstimatedUsdCents);
                Assert.Equal(0, attempts.Count);

                // Pin the reviewed take for H3, then switch the destination to Muse.
                saved = await SaveAsync(client, hall.ShotId, new(0, hall.TakeJobId, takeHash, 0, 120, H3));
                Assert.Equal((1, H3, hall.TakeJobId, takeHash, hall.BindingId), (saved.Revision, saved.DestinationId, saved.RenderJobId, saved.ContentHash, saved.BindingId));
                saved = await SaveAsync(client, hall.ShotId, new(1, hall.TakeJobId, takeHash, 0, 120, Muse));
                Assert.Equal((2, Muse, 0, 120), (saved.Revision, saved.DestinationId, saved.FromFrame, saved.ToFrame));
                // Saving the same choice again writes nothing new.
                Assert.Equal(2, (await SaveAsync(client, hall.ShotId, new(2, hall.TakeJobId, takeHash, 0, 120, Muse))).Revision);
                var switched = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
                Assert.True(switched.GuidePinned);
                Assert.Equal(saved, switched.Choice);
                // Switching destinations changes no source, intent or plan.
                Assert.Equal(first.IntentDigest, switched.IntentDigest);
                Assert.Equal(first.Plans.Select(plan => plan.PlanDigest), switched.Plans.Select(plan => plan.PlanDigest));
                intent = first.IntentDigest;

                // Only a destination's own parts change between its quality passes.
                var high = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, quality: "High");
                Assert.Equal(intent, high.IntentDigest);
                Assert.NotEqual(h3.PlanDigest, high.Plans.Single(plan => plan.ProfileId == H3).PlanDigest);
                Assert.Equal(muse.PlanDigest, high.Plans.Single(plan => plan.ProfileId == Muse).PlanDigest);
                Assert.Contains("scaled to the", high.Plans.Single(plan => plan.ProfileId == H3).DeliveryConversion);

                // The direct API refuses what the panel never offers.
                await RefusedAsync(client, hall.ShotId, new(2, hall.TakeJobId, takeHash, 0, 120, Stills), HttpStatusCode.BadRequest, "cannot follow a performance");
                await RefusedAsync(client, hall.ShotId, new(2, hall.TakeJobId, takeHash, 0, 120, Muse, "ExploreFromStill"), HttpStatusCode.BadRequest, "Explore from a still is a separate action");
                await RefusedAsync(client, hall.ShotId, new(2, hall.TakeJobId, takeHash, 0, 120, "no-such-destination"), HttpStatusCode.BadRequest, "not registered");
                await RefusedAsync(client, hall.ShotId, new(1, hall.TakeJobId, takeHash, 0, 120, H3), HttpStatusCode.Conflict, "saved elsewhere");
                await RefusedAsync(client, hall.ShotId, new(2, hall.TakeJobId, new string('0', 64), 0, 120, H3), HttpStatusCode.Conflict, "not the one you reviewed");
                await RefusedAsync(client, hall.ShotId, new(2, hall.TakeJobId, takeHash, 0, 107, H3), HttpStatusCode.BadRequest, "follows its whole take");
                await RefusedAsync(client, hall.ShotId, new(2, Guid.NewGuid(), takeHash, 0, 120, H3), HttpStatusCode.BadRequest, "not a finished blockout take of this shot");
                using (var stale = await client.GetAsync($"/api/shots/{hall.ShotId}/video-plans?expectedShotVersion={shot.Version - 1}&startCandidateId={hall.StartCandidateId}"))
                    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
                using (var foreign = await client.GetAsync($"/api/shots/{hall.ShotId}/video-plans?expectedShotVersion={shot.Version}&renderJobId={Guid.NewGuid()}"))
                    Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
                Assert.Equal(2, (await ChoiceAsync(client, hall.ShotId))!.Revision);

                // The decoy: a newer finished take of the same shot.
                var sceneNow = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{hall.SceneId}", RenderFromBlockoutTests.WebJson))!;
                decoyJobId = (await RenderTakeAsync(client, hall.SceneId, sceneNow.Version, hall.ShotId)).TakeJobId;
                shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var afterDecoy = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
                Evidence("plans-after-decoy", new { afterDecoy.Guide, afterDecoy.GuidePinned, takes = afterDecoy.Takes });
                Assert.Equal(hall.TakeJobId, afterDecoy.Guide!.RenderJobId);
                Assert.True(afterDecoy.GuidePinned);
                Assert.Equal([decoyJobId, hall.TakeJobId], afterDecoy.Takes.Select(take => take.RenderJobId));
                Assert.Equal([(true, false), (false, true)], afterDecoy.Takes.Select(take => (take.Newest, take.Pinned)));
                Assert.Equal(takeHash, afterDecoy.Guide.ContentHash);
                // Rendering the decoy made a new shot version, which the intent names; the plans still follow the pinned take.
                intent = afterDecoy.IntentDigest;
                // B09's own plan follows the pin as well, and so does a packet prepared without naming a take.
                var b09 = (await client.GetFromJsonAsync<BlockoutMotionPlanSummary>($"/api/shots/{hall.ShotId}/blockout-motion?startCandidateId={hall.StartCandidateId}", RenderFromBlockoutTests.WebJson))!;
                Assert.Equal((hall.TakeJobId, true, takeHash), (b09.Take!.JobId, b09.Take.Pinned, b09.Take.ContentHash));
                var pinnedPacket = await PrepareAsync(client, factory, hall.ShotId, shot.Version, hall.StartCandidateId, null);
                Assert.Equal(hall.TakeJobId, pinnedPacket["followBlockout"]!["take"]!["jobId"]!.GetValue<Guid>());
                Assert.Equal(takeHash, pinnedPacket["followBlockout"]!["take"]!["contentHash"]!.GetValue<string>());
                // Naming the decoy is a deliberate choice, and the packet says so.
                var decoyPacket = await PrepareAsync(client, factory, hall.ShotId, shot.Version, hall.StartCandidateId, decoyJobId);
                Assert.Equal(decoyJobId, decoyPacket["followBlockout"]!["take"]!["jobId"]!.GetValue<Guid>());
                using (var foreignTake = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/blockout-motion",
                    new PrepareBlockoutMotionRequest(shot.Version, Direction, FirstFrameCandidateId: hall.StartCandidateId, GuideRenderJobId: Guid.NewGuid()), RenderFromBlockoutTests.WebJson))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, foreignTake.StatusCode);
                    Assert.Contains("not a finished blockout take of this shot", await foreignTake.Content.ReadAsStringAsync());
                }

                // A follow-motion packet is still refused by the image-only engines at dispatch.
                var manifestId = pinnedPacket["__id"]!.GetValue<Guid>();
                var manifestHash = pinnedPacket["__hash"]!.GetValue<string>();
                foreach (var engine in new[] { Stills, "openai-gpt-image" })
                {
                    using var refused = await client.PostAsJsonAsync($"/api/manifests/{manifestId}/dispatch", new DispatchManifestRequest(manifestHash, engine));
                    var body = await refused.Content.ReadAsStringAsync();
                    Evidence("dispatch-refused", new { engine, status = (int)refused.StatusCode, body });
                    Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                    Assert.Contains("follows the blockout take", body);
                }
                // Planning, saving, the decoy, preparing and both refusals asked no provider anything.
                Assert.Equal(0, attempts.Count);
            }

            // Close the studio and open it again on the same data root.
            using (var reopened = Factory(dataRoot, attempts))
            using (var client = reopened.CreateClient())
            {
                Assert.Equal(saved, await ChoiceAsync(client, hall.ShotId));
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var plans = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
                Assert.Equal((hall.TakeJobId, true, intent), (plans.Guide!.RenderJobId, plans.GuidePinned, plans.IntentDigest));

                // A working package carries the choice into a new project, re-identified with its take.
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                var imported = await ImportAsync(client, package, "v01-choice.zip");
                var copy = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(item => item.Code == "HALL-010");
                Assert.NotEqual(hall.ShotId, copy.Id);
                var carried = (await ChoiceAsync(client, copy.Id))!;
                Evidence("package-choice", new { imported, carried });
                Assert.Equal((saved.Revision, saved.Mode, saved.ContentHash, saved.DestinationId, saved.FromFrame, saved.ToFrame),
                    (carried.Revision, carried.Mode, carried.ContentHash, carried.DestinationId, carried.FromFrame, carried.ToFrame));
                Assert.NotEqual(saved.RenderJobId, carried.RenderJobId);
                Assert.NotEqual(saved.BindingId, carried.BindingId);
                var copyPlans = await PlansAsync(client, copy.Id, copy.Version, null);
                Assert.True(copyPlans.GuidePinned);
                Assert.Equal((carried.RenderJobId, saved.ContentHash), (copyPlans.Guide!.RenderJobId, copyPlans.Guide.ContentHash));
                Assert.Equal(2, copyPlans.Takes.Length);

                // A package written before V01 has no choice on its shots: it imports with none.
                var stripped = 0;
                var legacy = DirectedPerformanceP01PlaybackTests.RewriteManifest(package, manifest =>
                {
                    foreach (var row in manifest["shots"]!.AsArray().Select(node => node!.AsObject()))
                        foreach (var key in row.Select(pair => pair.Key).Where(key => key.StartsWith("videoGuide", StringComparison.Ordinal) || key.StartsWith("videoChoice", StringComparison.Ordinal) || key == "videoDestinationId").ToArray())
                            if (row.Remove(key)) stripped++;
                });
                Assert.True(stripped >= 10, $"stripped {stripped} fields");
                await ImportAsync(client, legacy, "v01-before.zip");
                var older = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(item => item.Code == "HALL-010");
                Assert.Null(await ChoiceAsync(client, older.Id));
                var olderPlans = await PlansAsync(client, older.Id, older.Version, null);
                Assert.False(olderPlans.GuidePinned);
                Assert.True(olderPlans.Takes.Single(take => take.RenderJobId == olderPlans.Guide!.RenderJobId).Newest);
            }
            Assert.Equal(0, attempts.Count);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AShotSavedBeforeV01OpensAfterTheUpgradeWithNoChoiceAndCanPinOne()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-v01-upgrade", Guid.NewGuid().ToString("N"));
        var attempts = new ProviderAttempts();
        try
        {
            Hall hall;
            using (var factory = Factory(dataRoot, attempts))
            using (var client = factory.CreateClient())
                hall = await SetUpHallAsync(client);

            // The database as it was before V01: no choice columns, and the migration not yet run.
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-shot-video-choice-v32';
                    ALTER TABLE "Shots" DROP COLUMN "VideoChoiceMode";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideJobId";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideAssetId";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideContentHash";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideBindingId";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideFromFrame";
                    ALTER TABLE "Shots" DROP COLUMN "VideoGuideToFrame";
                    ALTER TABLE "Shots" DROP COLUMN "VideoDestinationId";
                    ALTER TABLE "Shots" DROP COLUMN "VideoChoiceRevision";
                    ALTER TABLE "Shots" DROP COLUMN "VideoChoiceSavedAt";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var factory = Factory(dataRoot, attempts))
            using (var client = factory.CreateClient())
            {
                // The upgrade kept a copy of the database exactly as it was before it.
                var copies = Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-shot-video-choice-v32-*.db");
                Assert.Single(copies);
                Assert.True(File.Exists(copies[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={copies[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var columns = copy.CreateCommand();
                    columns.CommandText = """SELECT COUNT(*) FROM pragma_table_info('Shots') WHERE name LIKE 'Video%' AND name NOT IN ('VideoFirstFrameCandidateId', 'VideoLastFrameCandidateId')""";
                    Assert.Equal(0L, (long)(await columns.ExecuteScalarAsync() ?? -1L));
                    await using var rows = copy.CreateCommand();
                    rows.CommandText = """SELECT COUNT(*) FROM "Shots" WHERE "Code" = 'HALL-010'""";
                    Assert.Equal(1L, (long)(await rows.ExecuteScalarAsync() ?? 0L));
                }

                // No choice: the shot's video works as before, and a plan falls back to its newest take.
                Assert.Null(await ChoiceAsync(client, hall.ShotId));
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                var plans = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
                Assert.Equal((hall.TakeJobId, false), (plans.Guide!.RenderJobId, plans.GuidePinned));
                var saved = await SaveAsync(client, hall.ShotId, new(0, hall.TakeJobId, plans.Guide.ContentHash, 0, 120, H3));
                Assert.Equal(1, saved.Revision);
            }
            Assert.Equal(0, attempts.Count);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ADestinationRegisteredOnlyInATestAppearsInThePlansAndAnImageOnlyOneIsRefusedForFollowMotion()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-v01-registry", Guid.NewGuid().ToString("N"));
        var attempts = new ProviderAttempts();
        try
        {
            // The only changes: two registrations. No scene, shot or panel code knows them.
            using var factory = Factory(dataRoot, attempts, services =>
            {
                services.AddSingleton<IGenerationAdapter, FictionalStillsVideoAdapter>();
                services.AddSingleton<IVideoProfileSource, OddGridProfile>();
            });
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            await TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var plans = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            Evidence("plans-registry", plans.Plans.Select(plan => new { plan.ProfileId, plan.Status, plan.Remedy, plan.GuideFrames, plan.GuideFramesRead, plan.OutputFrames, plan.Transformation, plan.Seed }));
            Assert.Equal([H3, Muse, OddGridProfile.Id, Stills, FictionalStillsVideoAdapter.Id], plans.Plans.Select(plan => plan.ProfileId));
            Assert.All(plans.Plans, plan => Assert.Equal(plans.IntentDigest, plan.IntentDigest));

            // The fictional image-only destination explains the gap and plans nothing.
            var fictional = plans.Plans.Single(plan => plan.ProfileId == FictionalStillsVideoAdapter.Id);
            Assert.Equal(("Unavailable", false, false), (fictional.Status, fictional.FollowsPerformance, fictional.CanPrepare));
            Assert.Contains("cannot follow a performance", fictional.Remedy);
            Assert.Empty(fictional.Sends);

            // The odd-grid profile: 30 fps, frames read on 8k+1, whole seconds, no seed, planning only.
            var odd = plans.Plans.Single(plan => plan.ProfileId == OddGridProfile.Id);
            Assert.Equal((150, 145, 5, 150, false), (odd.GuideFrames, odd.GuideFramesRead, odd.UnreadGuideFrames, odd.OutputFrames, odd.Seed));
            Assert.Contains("Re-encoded from 24 to 30 fps", odd.Transformation);
            Assert.Contains("Converted from 30 to 24 fps", odd.DeliveryConversion);
            Assert.False(odd.CanPrepare);
            Assert.Equal(plans.Plans.Single(plan => plan.ProfileId == H3).GuideHash, odd.GuideHash);

            // The direct API refuses follow-motion for it, and its engine cannot make a follow-motion packet.
            await RefusedAsync(client, hall.ShotId, new(0, hall.TakeJobId, odd.GuideHash!, 0, 120, FictionalStillsVideoAdapter.Id), HttpStatusCode.BadRequest, "cannot follow a performance");
            var packet = await PrepareAsync(client, factory, hall.ShotId, shot.Version, hall.StartCandidateId, null);
            using (var refused = await client.PostAsJsonAsync($"/api/manifests/{packet["__id"]!.GetValue<Guid>()}/dispatch",
                new DispatchManifestRequest(packet["__hash"]!.GetValue<string>(), FictionalStillsVideoAdapter.Id)))
            {
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Contains("follows the blockout take", await refused.Content.ReadAsStringAsync());
            }
            // Choosing the odd-grid profile is a choice, not a submission: it saves, and it cannot be prepared.
            Assert.Equal(OddGridProfile.Id, (await SaveAsync(client, hall.ShotId, new(0, hall.TakeJobId, odd.GuideHash!, 0, 120, OddGridProfile.Id))).DestinationId);
            Assert.Equal(0, attempts.Count);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    // ---------------------------------------------------------------------

    /// <summary>A test-only video engine that accepts still images only. It is never approved for submission.</summary>
    private sealed class FictionalStillsVideoAdapter : IGenerationAdapter, IVideoProfileSource
    {
        public const string Id = "test-fictional-stills-video";

        public GenerationAdapterSummary Describe() => new(Id, "Fictional stills video", "Test only", "Protected",
            "A test destination. It is never approved for submission.", false, [GenerationRoute.FastDraft], [GenerationPurpose.Video]);

        public Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The fictional destination is never submitted to.");

        public VideoProfileV1 DestinationProfile { get; } = VideoProfiles.H3FromStills with
        {
            Id = Id, Name = "Fictional stills video", ShortName = "Fictional stills", Model = "Test only", AdapterId = Id,
        };
    }

    /// <summary>A fake video destination with another frame grid and rate, and no seed. It has no adapter.</summary>
    private sealed class OddGridProfile : IVideoProfileSource
    {
        public const string Id = "test-odd-grid-video";

        public VideoProfileV1 DestinationProfile { get; } = new(
            Id, "Fictional odd-grid video", "Odd grid", "Test only", null, "the fictional service",
            FollowsPerformance: true, VideoProfileV1.Local, MaxPictures: 1, FirstPictureRole: "look", Tagged: false, GuideFirst: true,
            NativeWidth: 640, NativeHeight: 360, AspectRatio: "16:9", FramesPerSecond: 30, MinGuideSeconds: 3, MaxGuideSeconds: 12,
            MinOutputSeconds: 3, MaxOutputSeconds: 12, GuideGridStep: 8, GuideGridOffset: 1, Seed: false,
            GuideUsdCentsPerSecond: null, OutputUsdCentsPerSecond: null, PricingDate: null, Retention: null, Unsupported: ["No seed."]);
    }

    [Fact]
    public async Task APinnedTakeWhoseVideoChangedOrThatIsGoneIsRefusedAndNeverSwappedForTheNewest()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-v01-pin", Guid.NewGuid().ToString("N"));
        var attempts = new ProviderAttempts();
        try
        {
            using var factory = Factory(dataRoot, attempts);
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            await TurnOnAsync(client);
            var takeHash = await AssetHashAsync(factory, hall.TakeJobId);
            await SaveAsync(client, hall.ShotId, new(0, hall.TakeJobId, takeHash, 0, 120, H3));
            // A newer finished take: the one a careless selector would fall back to.
            var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{hall.SceneId}", RenderFromBlockoutTests.WebJson))!;
            var decoyJobId = (await RenderTakeAsync(client, hall.SceneId, scene.Version, hall.ShotId)).TakeJobId;
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var pinned = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            Assert.Equal((hall.TakeJobId, true, (string?)null), (pinned.Guide!.RenderJobId, pinned.GuidePinned, pinned.Refusal));

            // The pinned take's video is no longer the one reviewed: refused, and the decoy is not taken instead.
            await TamperAsync(factory, hall.TakeJobId, (_, video) => video.ContentHash = new string('f', 64));
            var changed = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            Evidence("plans-pinned-video-changed", new { changed.Refusal, guide = changed.Guide?.RenderJobId, statuses = changed.Plans.Select(plan => plan.Status) });
            Assert.Contains("is not the one chosen for HALL-010", changed.Refusal);
            Assert.Equal(hall.TakeJobId, changed.Guide!.RenderJobId);
            Assert.All(changed.Plans, plan => Assert.Equal("Unavailable", plan.Status));
            Assert.All(changed.Plans, plan => Assert.Equal(0, plan.GuideFramesRead));
            await PrepareRefusedAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, "is not the one chosen for HALL-010");
            await TamperAsync(factory, hall.TakeJobId, (_, video) => video.ContentHash = takeHash);

            // The pinned take is no longer a finished take: refused with no guide, never the newest.
            await TamperAsync(factory, hall.TakeJobId, (job, _) => job.State = JobState.Failed.ToString());
            var gone = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            Evidence("plans-pinned-take-gone", new { gone.Refusal, guide = gone.Guide?.RenderJobId, takes = gone.Takes.Select(take => take.RenderJobId) });
            Assert.Contains("no longer a finished blockout take", gone.Refusal);
            Assert.Null(gone.Guide);
            Assert.Equal([decoyJobId], gone.Takes.Select(take => take.RenderJobId));
            Assert.All(gone.Plans, plan => Assert.Equal("Unavailable", plan.Status));
            await PrepareRefusedAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, "no longer a finished blockout take");
            // Choosing the newer take by name is still the artist's call, and it plans.
            var named = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, decoyJobId);
            Assert.Equal((decoyJobId, false, (string?)null), (named.Guide!.RenderJobId, named.GuidePinned, named.Refusal));

            await TamperAsync(factory, hall.TakeJobId, (job, _) => job.State = JobState.Completed.ToString());
            var restored = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            Assert.Equal((hall.TakeJobId, true, (string?)null), (restored.Guide!.RenderJobId, restored.GuidePinned, restored.Refusal));
            Assert.Equal(0, attempts.Count);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    private static async Task TamperAsync(StudioApiFactory factory, Guid jobId, Action<JobRecord, AssetRecord> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == jobId);
        var video = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == job.OutputAssetId);
        change(job, video);
        await db.SaveChangesAsync();
    }

    private static async Task PrepareRefusedAsync(HttpClient client, Guid shotId, int version, Guid start, string because)
    {
        using var prepared = await client.PostAsJsonAsync($"/api/shots/{shotId}/blockout-motion",
            new PrepareBlockoutMotionRequest(version, Direction, FirstFrameCandidateId: start, TakeId: $"v01-{Guid.NewGuid():N}"), RenderFromBlockoutTests.WebJson);
        var body = await prepared.Content.ReadAsStringAsync();
        Assert.True(prepared.StatusCode == HttpStatusCode.Conflict, $"{(int)prepared.StatusCode} {body}");
        Assert.Contains(because, body);
    }

    private static async Task<ShotVideoPlansSummary> PlansAsync(HttpClient client, Guid shotId, int version, Guid? start, Guid? renderJobId = null, string quality = "Low")
    {
        var query = $"expectedShotVersion={version}&quality={quality}{(start is { } s ? $"&startCandidateId={s}" : "")}{(renderJobId is { } r ? $"&renderJobId={r}" : "")}";
        using var response = await client.GetAsync($"/api/shots/{shotId}/video-plans?{query}");
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ShotVideoPlansSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<ShotVideoChoiceSummary?> ChoiceAsync(HttpClient client, Guid shotId)
        => (await client.GetFromJsonAsync<ShotVideoChoiceState>($"/api/shots/{shotId}/video-choice", RenderFromBlockoutTests.WebJson))!.Choice;

    private static async Task<ShotVideoChoiceSummary> SaveAsync(HttpClient client, Guid shotId, SaveShotVideoChoiceRequest request)
    {
        using var response = await client.PutAsJsonAsync($"/api/shots/{shotId}/video-choice", request, RenderFromBlockoutTests.WebJson);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ShotVideoChoiceState>(RenderFromBlockoutTests.WebJson))!.Choice!;
    }

    private static async Task RefusedAsync(HttpClient client, Guid shotId, SaveShotVideoChoiceRequest request, HttpStatusCode status, string because)
    {
        using var response = await client.PutAsJsonAsync($"/api/shots/{shotId}/video-choice", request, RenderFromBlockoutTests.WebJson);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{request.DestinationId}: {(int)response.StatusCode} {body}");
        Assert.Contains(because, body);
    }

    /// <summary>Freezes a follow-motion packet; its id and hash ride along as __id and __hash.</summary>
    private static async Task<JsonNode> PrepareAsync(HttpClient client, StudioApiFactory factory, Guid shotId, int version, Guid start, Guid? guide)
    {
        using var prepared = await client.PostAsJsonAsync($"/api/shots/{shotId}/blockout-motion",
            new PrepareBlockoutMotionRequest(version, Direction, FirstFrameCandidateId: start, TakeId: $"v01-{Guid.NewGuid():N}", GuideRenderJobId: guide), RenderFromBlockoutTests.WebJson);
        Assert.True(prepared.StatusCode == HttpStatusCode.OK, await prepared.Content.ReadAsStringAsync());
        var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        Assert.False(manifest.ProviderCallMade);
        var json = await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id);
        json["__id"] = manifest.Id;
        json["__hash"] = manifest.ManifestHash;
        return json;
    }

    private static Task<string> AssetHashAsync(StudioApiFactory factory, Guid jobId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = db.Jobs.Single(x => x.Id == jobId);
        return Task.FromResult(db.Assets.Single(x => x.Id == job.OutputAssetId).ContentHash);
    }

    private static async Task<PortableProjectImportSummary> ImportAsync(HttpClient client, byte[] package, string name)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(package);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        content.Add(file, "file", name);
        using var imported = await client.PostAsync("/api/projects/import", content);
        Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync());
        var summary = (await imported.Content.ReadFromJsonAsync<PortableProjectImportSummary>())!;
        (await client.PostAsync($"/api/projects/{summary.ProjectId}/activate", null)).EnsureSuccessStatusCode();
        return summary;
    }

    private void Evidence(string step, object value) =>
        output.WriteLine(JsonSerializer.Serialize(new { v01 = "video", step, value }));
}
