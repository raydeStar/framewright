using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;
using static StoryboardStudio.Api.Tests.DirectedPerformanceP00VideoTests;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// V01a · the manual route and H3's offline diagnostics. HALL-010 is built
/// through the production path with no generator, and every HTTP client the
/// application makes counts the attempt and is refused: exporting a guide,
/// importing a take and diagnosing a packet must make none.
/// </summary>
public sealed class DirectedPerformanceV01aGuideExchangeTests(ITestOutputHelper output)
{
    private const string H3 = ComfyUiBlockoutMotionAdapter.AdapterId;
    private const string Direction = "Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock two seconds in, the eyes react first. Release at 2.5 seconds, take one step back and plant the rear foot at frame 82. Hold the final look.";

    [Fact]
    public async Task AGuideExportsAsAHashedFolderAndATakeReturnsAgainstItOnceWithoutBecomingCurrent()
    {
        var dataRoot = Root();
        var attempts = new ProviderAttempts();
        try
        {
            using var factory = Factory(dataRoot, attempts, ReturnProbe);
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var takeHash = await TakeHashAsync(factory, hall.TakeJobId);

            var export = await ExportAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, "Studio X");
            Evidence("export", export);
            Assert.Equal((hall.TakeJobId, takeHash, 24, 120, "Studio X"), (export.GuideRenderJobId, export.GuideContentHash, export.FramesPerSecond, export.FrameCount, export.Destination));
            Assert.Null(export.Stale);
            Assert.Equal(["guide", "start", "cast", "cast", "direction", "timing", "instructions", "manifest"], export.Files.Select(file => file.Role));
            Assert.Equal(takeHash, export.Files.Single(file => file.Role == "guide").Sha256);

            // The folder: every file listed, byte for byte, the same on every download, with nothing for H3 in it.
            var zip = await client.GetByteArrayAsync(export.DownloadUrl);
            Assert.Equal(zip, await client.GetByteArrayAsync(export.DownloadUrl));
            var entries = Entries(zip);
            Assert.Equal(export.Files.Select(file => file.Path).Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
            foreach (var file in export.Files)
                Assert.Equal(file.Sha256, Hash(entries[file.Path]));
            Assert.Equal(await TakeBytesAsync(factory, hall.TakeJobId), entries.Single(entry => entry.Key.StartsWith("guide/", StringComparison.Ordinal)).Value);
            var direction = Encoding.UTF8.GetString(entries["direction.txt"]);
            Assert.Contains(Direction, direction);
            Assert.Contains("120 frames at 24 fps", direction);
            Assert.DoesNotMatch("<(Picture|Video) [0-9]+>", direction);
            var timing = Encoding.UTF8.GetString(entries["timing.csv"]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(121, timing.Length);
            Assert.Equal("82,3.4167,00:03:10", timing[83]);
            var manifest = JsonNode.Parse(entries["manifest.json"])!;
            Assert.Equal(export.ReturnId, manifest["returnId"]!.GetValue<Guid>());
            Assert.Equal(takeHash, manifest["guide"]!["contentHash"]!.GetValue<string>());
            Assert.True(manifest["guide"]!["silent"]!.GetValue<bool>());
            Assert.Equal(export.ManifestHash, Hash(entries["manifest.json"]));
            Assert.DoesNotContain(dataRoot.Replace('\\', '/'), Encoding.UTF8.GetString(entries["manifest.json"]).Replace("\\\\", "/"), StringComparison.OrdinalIgnoreCase);

            // A take returns against the return ID: probed, recorded as unverified, never current.
            var before = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var first = await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("studio-x-take-1"), "Studio X 2.1", "seed 7, motion 0.8");
            Evidence("returned", first);
            Assert.Equal((1, false, "Studio X 2.1", "seed 7, motion 0.8"), (first.Attempt, first.Duplicate, first.Tool, first.Settings));
            Assert.Equal((1280, 720, 24.0, 120L), (first.Width, first.Height, first.FramesPerSecond, first.FrameCount));
            Assert.Equal(VideoGuideExchangeService.Origin, first.Origin);
            Assert.Contains(first.Notes, note => note.StartsWith("Not current and not approved", StringComparison.Ordinal));
            Assert.Contains(first.Notes, note => note.Contains("1280 × 720", StringComparison.Ordinal));
            Assert.Equal(Hash(Movie("studio-x-take-1")), first.ContentHash);
            Assert.Equal(Movie("studio-x-take-1"), await client.GetByteArrayAsync(first.ContentUrl));
            var after = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            Assert.Equal((before.Version, before.Stage, before.CurrentAssetId, before.ProductionVideoJobId, before.ProductionVideoAssetId),
                (after.Version, after.Stage, after.CurrentAssetId, after.ProductionVideoJobId, after.ProductionVideoAssetId));

            // The same bytes again are the same take; new bytes are the next attempt.
            var again = await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("studio-x-take-1"), "typed differently", "");
            Assert.Equal((first.Id, 1, true, "Studio X 2.1"), (again.Id, again.Attempt, again.Duplicate, again.Tool));
            var second = await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("studio-x-take-2"), "", "");
            Assert.Equal((2, "Studio X"), (second.Attempt, second.Tool));

            // A file that is not a video is refused by what it is, whatever it is called.
            await ReturnRefusedAsync(client, hall.ShotId, export.ReturnId, Encoding.ASCII.GetBytes("not-a-video, only text"), HttpStatusCode.BadRequest, "could not read that file as a video");
            using (var noHeader = new HttpRequestMessage(HttpMethod.Post, $"/api/shots/{hall.ShotId}/video-guide-exports/{export.ReturnId}/takes") { Content = Upload(Movie("x"), "", "") })
                Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(noHeader)).StatusCode);
            await ReturnRefusedAsync(client, hall.ShotId, Guid.NewGuid(), Movie("unknown"), HttpStatusCode.NotFound, "");

            var listed = await ListAsync(client, hall.ShotId);
            Assert.Equal([1, 2], listed.Exports.Single().Takes.Select(take => take.Attempt));
            Assert.Equal(2, await CountAsync(factory, db => db.VideoTakeImports.CountAsync()));
            Assert.Equal(0, attempts.Count);
        }
        finally { TryDelete(dataRoot); }
    }

    [Fact]
    public async Task AReturnAgainstAGuideThatChangedIsRefusedAndTheExportSaysWhy()
    {
        var dataRoot = Root();
        var attempts = new ProviderAttempts();
        try
        {
            using var factory = Factory(dataRoot, attempts, ReturnProbe);
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            await TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            var takeHash = await TakeHashAsync(factory, hall.TakeJobId);
            await SaveChoiceAsync(client, hall.ShotId, new(0, hall.TakeJobId, takeHash, 0, 120, H3));
            var export = await ExportAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, null);

            // A newer take does not make the export stale while the shot still follows the pinned one.
            var scene = await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{hall.SceneId}", RenderFromBlockoutTests.WebJson);
            var decoy = await RenderTakeAsync(client, hall.SceneId, scene!.Version, hall.ShotId);
            shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
            Assert.NotEqual(export.ShotVersion, shot.Version);
            await ReturnRefusedAsync(client, hall.ShotId, export.ReturnId, Movie("late"), HttpStatusCode.Conflict, "changed since this guide was exported (version");
            Assert.Contains("changed since this guide was exported", (await ListAsync(client, hall.ShotId)).Exports.Single().Stale);

            // Export again at the shot's version; then each change to the guide makes it stale.
            export = await ExportAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, null, hall.TakeJobId);
            Assert.Equal(hall.TakeJobId, export.GuideRenderJobId);
            Assert.Equal(1, (await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("fresh"), "", "")).Attempt);

            var decoyHash = await TakeHashAsync(factory, decoy.TakeJobId);
            var choice = (await client.GetFromJsonAsync<ShotVideoChoiceState>($"/api/shots/{hall.ShotId}/video-choice", RenderFromBlockoutTests.WebJson))!.Choice!;
            await SaveChoiceAsync(client, hall.ShotId, new(choice.Revision, decoy.TakeJobId, decoyHash, 0, 120, H3));
            await ReturnRefusedAsync(client, hall.ShotId, export.ReturnId, Movie("after-repin"), HttpStatusCode.Conflict, "now follows a different take");
            await SaveChoiceAsync(client, hall.ShotId, new(choice.Revision + 1, hall.TakeJobId, takeHash, 0, 120, H3));
            Assert.Equal(2, (await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("pinned-again"), "", "")).Attempt);

            await TamperAsync(factory, hall.TakeJobId, (job, video) => video.ContentHash = new string('0', 64));
            await ReturnRefusedAsync(client, hall.ShotId, export.ReturnId, Movie("changed-video"), HttpStatusCode.Conflict, "guide's video changed since it was exported");
            // The folder is refused, not served, once a file in it is no longer what was exported:
            // first when the library records another hash, then when the stored bytes changed under the same hash.
            await DownloadRefusedAsync(client, export.DownloadUrl, "is no longer in the library as it was exported");
            await TamperAsync(factory, hall.TakeJobId, (job, video) => video.ContentHash = takeHash);
            var stored = await StoredPathAsync(factory, hall.TakeJobId);
            var storedBytes = await File.ReadAllBytesAsync(stored);
            await File.WriteAllBytesAsync(stored, [.. storedBytes, 0]);
            await DownloadRefusedAsync(client, export.DownloadUrl, "no longer matches the hash it was exported with");
            await File.WriteAllBytesAsync(stored, storedBytes);
            using (var served = await client.GetAsync(export.DownloadUrl)) Assert.Equal(HttpStatusCode.OK, served.StatusCode);
            await TamperAsync(factory, hall.TakeJobId, (job, video) => job.State = JobState.Failed.ToString());
            await ReturnRefusedAsync(client, hall.ShotId, export.ReturnId, Movie("gone"), HttpStatusCode.Conflict, "no longer a finished blockout take");
            await TamperAsync(factory, hall.TakeJobId, (job, video) => job.State = JobState.Completed.ToString());
            Assert.Null((await ListAsync(client, hall.ShotId)).Exports.First().Stale);

            // A return ID from another shot is not this shot's.
            using (var other = await client.PostAsJsonAsync("/api/shots", new CreateShotRequest("HALL-020", "Other", "", 48, "", "", [], [], null)))
            {
                var otherShot = (await other.Content.ReadFromJsonAsync<ShotSummary>())!;
                await ReturnRefusedAsync(client, otherShot.Id, export.ReturnId, Movie("wrong-shot"), HttpStatusCode.NotFound, "");
            }
            Assert.Equal(2, await CountAsync(factory, db => db.VideoTakeImports.CountAsync()));
            Assert.Equal(0, attempts.Count);
        }
        finally { TryDelete(dataRoot); }
    }

    [Fact]
    public async Task ExportsAndReturnsTravelInAWorkingPackageKeepTheirReturnIdAndAnOldDatabaseUpgrades()
    {
        var dataRoot = Root();
        var attempts = new ProviderAttempts();
        try
        {
            Hall hall;
            VideoGuideExportSummary export;
            byte[] folder;
            Guid originalProjectId;
            using (var factory = Factory(dataRoot, attempts, ReturnProbe))
            using (var client = factory.CreateClient())
            {
                hall = await SetUpHallAsync(client);
                originalProjectId = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Project.Id;
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                export = await ExportAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId, "Studio X");
                folder = await client.GetByteArrayAsync(export.DownloadUrl);
                await ReturnAsync(client, hall.ShotId, export.ReturnId, Movie("packaged-take"), "Studio X", "");

                // A copy of the project keeps the export's return ID, files and take; the row ids are its own.
                var package = await client.GetByteArrayAsync("/api/export/working-package");
                var imported = await ImportAsync(client, package, "hall-copy.framewright.zip");
                var copyShot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(item => item.Code == "HALL-010");
                Assert.NotEqual(hall.ShotId, copyShot.Id);
                var copied = (await ListAsync(client, copyShot.Id)).Exports.Single();
                Assert.Equal((export.ReturnId, export.ManifestHash, export.GuideContentHash), (copied.ReturnId, copied.ManifestHash, copied.GuideContentHash));
                Assert.NotEqual(export.GuideRenderJobId, copied.GuideRenderJobId);
                Assert.Null(copied.Stale);
                Assert.Equal(folder, await client.GetByteArrayAsync(copied.DownloadUrl));
                Assert.Equal(Hash(Movie("packaged-take")), copied.Takes.Single().ContentHash);
                Assert.Equal(Movie("packaged-take"), await client.GetByteArrayAsync(copied.Takes.Single().ContentUrl));
                // A take made from the folder exported before the copy returns into the copy too.
                Assert.Equal(2, (await ReturnAsync(client, copyShot.Id, export.ReturnId, Movie("into-the-copy"), "", "")).Attempt);
                // The original project's export still has only its own take.
                Assert.NotEqual(Guid.Empty, imported.ProjectId);
            }

            // The database as it was before V01a: no export tables, the migration not yet run.
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261217-video-guide-exports-v34';
                    DROP TABLE "VideoTakeImports";
                    DROP TABLE "VideoGuideExports";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }
            using (var factory = Factory(dataRoot, attempts, ReturnProbe))
            using (var client = factory.CreateClient())
            {
                var copies = Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261217-video-guide-exports-v34-*.db");
                Assert.Single(copies);
                Assert.True(File.Exists(copies[0] + ".sha256"));
                await using (var copy = new SqliteConnection($"Data Source={copies[0]};Mode=ReadOnly;Pooling=False"))
                {
                    await copy.OpenAsync();
                    await using var tables = copy.CreateCommand();
                    tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('VideoGuideExports', 'VideoTakeImports')""";
                    Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                }
                // An upgraded project has no exports and exports a guide as a new one would.
                (await client.PostAsync($"/api/projects/{originalProjectId}/activate", null)).EnsureSuccessStatusCode();
                var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);
                Assert.Empty((await ListAsync(client, shot.Id)).Exports);
                var fresh = await ExportAsync(client, shot.Id, shot.Version, hall.StartCandidateId, null);
                Assert.Null(fresh.Stale);
            }
            Assert.Equal(0, attempts.Count);
        }
        finally { TryDelete(dataRoot); }
    }

    [Fact]
    public async Task H3DiagnosticsReadAFrozenPacketOfflineAndPreparingNeedsTheReviewedPlan()
    {
        var dataRoot = Root();
        var attempts = new ProviderAttempts();
        try
        {
            using var factory = Factory(dataRoot, attempts);
            using var client = factory.CreateClient();
            var hall = await SetUpHallAsync(client);
            await TurnOnAsync(client);
            var shot = await RenderFromBlockoutTests.ShotAsync(client, hall.ShotId);

            // Preparing is tied to the plan the artist reviewed: another digest is refused, the reviewed one is frozen.
            var plans = await PlansAsync(client, hall.ShotId, shot.Version, hall.StartCandidateId);
            var h3 = plans.Plans.Single(plan => plan.ProfileId == H3);
            var videoPackets = await CountAsync(factory, db => db.GenerationManifests.CountAsync(x => x.Purpose == "Video"));
            using (var stale = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/blockout-motion",
                new PrepareBlockoutMotionRequest(shot.Version, Direction, FirstFrameCandidateId: hall.StartCandidateId, TakeId: "v01a-stale", PlanDigest: new string('a', 64)), RenderFromBlockoutTests.WebJson))
            {
                Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
                Assert.Contains("The H3 plan changed since you reviewed it", await stale.Content.ReadAsStringAsync());
            }
            Assert.Equal(videoPackets, await CountAsync(factory, db => db.GenerationManifests.CountAsync(x => x.Purpose == "Video")));
            using var prepared = await client.PostAsJsonAsync($"/api/shots/{hall.ShotId}/blockout-motion",
                new PrepareBlockoutMotionRequest(shot.Version, Direction, FirstFrameCandidateId: hall.StartCandidateId, TakeId: "v01a-golden", PlanDigest: h3.PlanDigest), RenderFromBlockoutTests.WebJson);
            Assert.True(prepared.StatusCode == HttpStatusCode.OK, await prepared.Content.ReadAsStringAsync());
            var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;

            // The diagnostic: 107 of 120 guide frames on the 17k+5 grid, and a 4-frame hold would read all of them.
            var report = await DiagnoseAsync(client, hall.ShotId, manifest.Id);
            Evidence("diagnostics", report);
            Assert.Equal((4, H3, 120, 120, 124), (report.SchemaVersion, report.AdapterId, report.ReferenceFrames, report.ShotFrames, report.OutputFrames));
            Assert.Equal((107, 13, 4.458, 4.458, 4), (report.FramesRead, report.UnreadFrames, report.ReadSeconds, report.UnreadFromSeconds, report.HoldFramesForFullRead));
            Assert.Contains("reads guide frames 0 to 106", report.Coverage);
            Assert.Contains("all 120 (124 with the hold)", report.Coverage);
            Assert.Equal(["<Picture 1>", "<Picture 2>", "<Picture 3>", "<Video 1>"], report.Media.Select(item => item.Tag));
            // The prompt names the video first ("Follow ... <Video 1>"); every tag it names is sent, and every input is named.
            Assert.Equal(report.Media.Select(item => item.Tag).Order(StringComparer.Ordinal), report.PromptTags.Order(StringComparer.Ordinal));
            Assert.All(report.Media, item => Assert.True(item.Present && item.HashMatches, item.Tag));
            Assert.Equal(h3.Sends.Select(media => (media.Tag, media.ContentHash)).Where(item => item.ContentHash is not null),
                report.Media.Select(item => ((string?)item.Tag, (string?)item.ContentHash)));
            foreach (var name in new[] { "Packet hash", "Packet version", "Engine", "Frames read", "Inputs in the library", "Guide take", "Prompt tags" })
                Assert.True(report.Checks.Single(check => check.Name == name).Passed, name);
            Assert.False(report.ProviderCallMade);

            // The historical packet: the frozen follow section is the same version 4 shape and words as before V01a.
            var frozen = (await RenderFromBlockoutTests.ManifestJsonAsync(factory, manifest.Id))["followBlockout"]!;
            Evidence("follow-normalized", Normalize(frozen));
            Assert.Equal(Golden(), Normalize(frozen));

            // A changed input and a changed packet are reported, not repaired.
            var video = report.Media.Single(item => item.Tag == "<Video 1>");
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var asset = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == video.AssetId);
                asset.ContentHash = new string('f', 64);
                var row = await db.GenerationManifests.IgnoreQueryFilters().SingleAsync(x => x.Id == manifest.Id);
                row.ManifestJson = row.ManifestJson.Replace("\"schemaVersion\":4", "\"schemaVersion\":3", StringComparison.Ordinal);
                await db.SaveChangesAsync();
            }
            var broken = await DiagnoseAsync(client, hall.ShotId, manifest.Id);
            Assert.False(broken.Checks.Single(check => check.Name == "Packet hash").Passed);
            Assert.False(broken.Checks.Single(check => check.Name == "Packet version").Passed);
            Assert.False(broken.Checks.Single(check => check.Name == "Inputs in the library").Passed);
            Assert.False(broken.Media.Single(item => item.Tag == "<Video 1>").HashMatches);
            using (var notFollow = await client.GetAsync($"/api/shots/{hall.ShotId}/video-manifests/{Guid.NewGuid()}/h3-diagnostics"))
                Assert.Equal(HttpStatusCode.NotFound, notFollow.StatusCode);
            Assert.Equal(0, attempts.Count);
        }
        finally { TryDelete(dataRoot); }
    }

    /// <summary>A return probe: a movie made by <see cref="Movie"/> is 1280 × 720, 24 fps, 120 frames; anything else is unreadable.</summary>
    private static void ReturnProbe(IServiceCollection services)
    {
        services.RemoveAll<IVideoMediaProbe>();
        services.AddSingleton<IVideoMediaProbe>(new ReturnedTakeProbe());
    }

    private sealed class ReturnedTakeProbe : IVideoMediaProbe
    {
        public Task<VideoMediaValidation> ValidateAsync(string path, VideoMediaExpectation expectation, CancellationToken cancellationToken)
        {
            var bytes = File.ReadAllBytes(path);
            // The scene renderer's own takes are checked as the ordinary test probe checks them.
            if (Encoding.ASCII.GetString(bytes).Contains("hall-010-take-", StringComparison.Ordinal))
                return new AcceptingTestVideoMediaProbe().ValidateAsync(path, expectation, cancellationToken);
            return Task.FromResult(bytes.Length > 8 && Encoding.ASCII.GetString(bytes, 4, 4) == "ftyp"
                ? new VideoMediaValidation(false, "Test probe read a returned take.", new VideoMediaMetadata(1280, 720, 24, 120, 5))
                : new VideoMediaValidation(false, "Invalid data found when processing input"));
        }
    }

    private static byte[] Movie(string marker)
    {
        var bytes = new byte[16 + marker.Length];
        bytes[3] = 16;
        Encoding.ASCII.GetBytes("ftypisom").CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes(marker).CopyTo(bytes, 16);
        return bytes;
    }

    private static async Task<VideoGuideExportSummary> ExportAsync(HttpClient client, Guid shotId, int version, Guid? start, string? destination, Guid? guide = null)
    {
        using var response = await client.PostAsJsonAsync($"/api/shots/{shotId}/video-guide-exports",
            new ExportVideoGuideRequest(version, Direction, guide, destination, start), RenderFromBlockoutTests.WebJson);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<VideoGuideExportSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<ShotVideoGuideExportsSummary> ListAsync(HttpClient client, Guid shotId)
        => (await client.GetFromJsonAsync<ShotVideoGuideExportsSummary>($"/api/shots/{shotId}/video-guide-exports", RenderFromBlockoutTests.WebJson))!;

    private static MultipartFormDataContent Upload(byte[] bytes, string tool, string settings)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        content.Add(file, "file", "returned-take.mp4");
        content.Add(new StringContent(tool), "tool");
        content.Add(new StringContent(settings), "settings");
        return content;
    }

    private static async Task<HttpResponseMessage> SendReturnAsync(HttpClient client, Guid shotId, Guid returnId, byte[] bytes, string tool, string settings)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/shots/{shotId}/video-guide-exports/{returnId}/takes") { Content = Upload(bytes, tool, settings) };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    private static async Task<VideoTakeImportSummary> ReturnAsync(HttpClient client, Guid shotId, Guid returnId, byte[] bytes, string tool, string settings)
    {
        using var response = await SendReturnAsync(client, shotId, returnId, bytes, tool, settings);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<VideoTakeImportSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task ReturnRefusedAsync(HttpClient client, Guid shotId, Guid returnId, byte[] bytes, HttpStatusCode status, string because)
    {
        using var response = await SendReturnAsync(client, shotId, returnId, bytes, "", "");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {body}");
        Assert.Contains(because, body);
    }

    private static async Task SaveChoiceAsync(HttpClient client, Guid shotId, SaveShotVideoChoiceRequest request)
    {
        using var response = await client.PutAsJsonAsync($"/api/shots/{shotId}/video-choice", request, RenderFromBlockoutTests.WebJson);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static async Task<ShotVideoPlansSummary> PlansAsync(HttpClient client, Guid shotId, int version, Guid start)
        => (await client.GetFromJsonAsync<ShotVideoPlansSummary>($"/api/shots/{shotId}/video-plans?expectedShotVersion={version}&quality=Low&startCandidateId={start}", RenderFromBlockoutTests.WebJson))!;

    private static async Task<H3PacketDiagnosticsSummary> DiagnoseAsync(HttpClient client, Guid shotId, Guid manifestId)
    {
        using var response = await client.GetAsync($"/api/shots/{shotId}/video-manifests/{manifestId}/h3-diagnostics");
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<H3PacketDiagnosticsSummary>(RenderFromBlockoutTests.WebJson))!;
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

    private static async Task DownloadRefusedAsync(HttpClient client, string url, string reason)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task<string> StoredPathAsync(StudioApiFactory factory, Guid jobId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == jobId);
        var video = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == job.OutputAssetId);
        return scope.ServiceProvider.GetRequiredService<AssetStore>().ResolveContentPath(video);
    }

    private static async Task<int> CountAsync(StudioApiFactory factory, Func<StudioDbContext, Task<int>> count)
    {
        using var scope = factory.Services.CreateScope();
        return await count(scope.ServiceProvider.GetRequiredService<StudioDbContext>());
    }

    private static async Task<string> TakeHashAsync(StudioApiFactory factory, Guid jobId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.SingleAsync(x => x.Id == jobId);
        return (await db.Assets.SingleAsync(x => x.Id == job.OutputAssetId)).ContentHash;
    }

    private static async Task<byte[]> TakeBytesAsync(StudioApiFactory factory, Guid jobId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.SingleAsync(x => x.Id == jobId);
        var asset = await db.Assets.SingleAsync(x => x.Id == job.OutputAssetId);
        return await File.ReadAllBytesAsync(scope.ServiceProvider.GetRequiredService<AssetStore>().ResolveContentPath(asset));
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

    private static Dictionary<string, byte[]> Entries(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }, StringComparer.Ordinal);
    }

    /// <summary>The follow section with every local id replaced by its order of first appearance; hashes and words stay.</summary>
    private static string Normalize(JsonNode follow)
    {
        var json = follow.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return Regex.Replace(json, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
            match => ids.TryGetValue(match.Value, out var name) ? name : ids[match.Value] = $"id-{ids.Count + 1}").Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Golden()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "fixtures", "video", "hall-010-follow-packet-v4.json");
            if (File.Exists(candidate)) return File.ReadAllText(candidate).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
        }
        throw new FileNotFoundException("fixtures/video/hall-010-follow-packet-v4.json was not found above the test output directory.");
    }

    private static string Root() => Path.Combine(Path.GetTempPath(), "framewright-v01a-video", Guid.NewGuid().ToString("N"));

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void TryDelete(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void Evidence(string step, object value) =>
        output.WriteLine(JsonSerializer.Serialize(new { v01a = "video", step, value }));
}
