using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// A job ComfyUI already accepted, when Framewright restarts before ComfyUI
/// is answering again (2026-12-11, job 7241dcc1). The prompt was sent, so the
/// job must never be failed as "nothing was submitted": it waits for ComfyUI,
/// collects its own prompt, and if ComfyUI stays silent it ends with an
/// unknown outcome that keeps the provider call and the prompt id, and whose
/// Retry asks ComfyUI about that prompt before rendering anything new.
///
/// ComfyUI here is a stand-in on a random loopback port reserved by the test:
/// "down" is that port with nothing listening, "back" is the stand-in started
/// on it. The workstation's own ComfyUI (8188) is never contacted.
/// </summary>
[Collection("Provider adapter environment")]
public sealed class ComfyUiResumeAfterRestartTests
{
    private const string WaitingPhase = "Waiting for ComfyUI to answer";
    private static readonly byte[] PixelPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task AJobAlreadySentWaitsForComfyUiToStartAndThenCollectsItsOwnPrompt()
    {
        var port = ReservePort();
        var endpoint = new Uri($"http://127.0.0.1:{port}/");
        var dataRoot = DataRoot("waits");
        try
        {
            var sent = await SendAJobThenStopFramewrightAsync(dataRoot, endpoint, "Shot");

            using var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false, settings: Settings(endpoint, reconnectWaitSeconds: 120));
            using var client = restarted.CreateClient();
            // The phase and the warning are saved one after the other.
            var waiting = await WaitForJobAsync(client, sent.JobId,
                job => job.State is JobState.Failed or JobState.Completed || (job.Phase == WaitingPhase && job.Warning is not null),
                "the resumed job to wait for ComfyUI");

            Assert.Equal(JobState.Running, waiting.State);
            Assert.Equal(sent.PromptId, waiting.ProviderRequestId);
            Assert.Contains(sent.PromptId, waiting.Warning);
            Assert.Contains("will not send it again", waiting.Warning);

            await using var comfy = await StandInComfyUi.StartAsync(port, "image", sent.PromptId);
            var finished = await WaitForJobAsync(client, sent.JobId, job => job.State is JobState.Completed or JobState.Failed, "the resumed job to finish");

            Assert.True(finished.State == JobState.Completed, $"{finished.State}: {finished.Error}");
            Assert.NotNull(finished.OutputAssetId);
            Assert.Equal(sent.PromptId, finished.ProviderRequestId);
            Assert.Null(finished.Warning);
            Assert.Contains($"GET /history/{sent.PromptId}", comfy.Requests);
            Assert.DoesNotContain(comfy.Requests, request => request.StartsWith("POST", StringComparison.Ordinal));
            Assert.True((await ManifestAsync(restarted, sent.ManifestId)).ProviderCallMade);
        }
        finally { DeleteDataRoot(dataRoot); }
    }

    [Theory]
    [InlineData("Shot")]
    [InlineData("Asset")]
    public async Task AJobAlreadySentEndsAsOutcomeUnknownWhileComfyUiStaysDownAndRetryCollectsItWithoutResubmitting(string workType)
    {
        var port = ReservePort();
        var endpoint = new Uri($"http://127.0.0.1:{port}/");
        var dataRoot = DataRoot("unknown-" + workType.ToLowerInvariant());
        try
        {
            var sent = await SendAJobThenStopFramewrightAsync(dataRoot, endpoint, workType);

            using var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false, settings: Settings(endpoint, reconnectWaitSeconds: 1));
            using var client = restarted.CreateClient();
            var failed = await WaitForJobAsync(client, sent.JobId, job => job.State is JobState.Failed or JobState.Completed, "the resumed job to stop waiting");

            Assert.Equal(JobState.Failed, failed.State);
            Assert.Equal(GenerationJobPhases.OutcomeUnknown, failed.Phase);
            Assert.Equal(sent.PromptId, failed.ProviderRequestId);
            Assert.Contains($"already sent to ComfyUI (prompt {sent.PromptId})", failed.Error);
            Assert.Contains("cannot tell whether it finished", failed.Error);
            Assert.DoesNotContain("Nothing was submitted", failed.Error);
            if (workType == "Shot") Assert.True((await ManifestAsync(restarted, sent.ManifestId)).ProviderCallMade);

            // ComfyUI comes back still holding the finished prompt. Retry must
            // collect that prompt, not pay for a second render of it.
            await using var comfy = await StandInComfyUi.StartAsync(port, "image", sent.PromptId);
            var retry = await RetryAsync(client, sent.JobId);
            Assert.Equal(sent.JobId, retry.RetryOfJobId);
            Assert.Equal(sent.PromptId, retry.ProviderRequestId);
            var collected = await WaitForJobAsync(client, retry.Id, job => job.State is JobState.Completed or JobState.Failed, "the retry to finish");

            Assert.True(collected.State == JobState.Completed, $"{collected.State}: {collected.Error}");
            Assert.NotNull(collected.OutputAssetId);
            Assert.Equal(sent.PromptId, collected.ProviderRequestId);
            Assert.Contains($"GET /history/{sent.PromptId}", comfy.Requests);
            Assert.DoesNotContain(comfy.Requests, request => request.StartsWith("POST", StringComparison.Ordinal));
            if (workType == "Shot") Assert.True((await ManifestAsync(restarted, sent.ManifestId)).ProviderCallMade);
        }
        finally { DeleteDataRoot(dataRoot); }
    }

    [Fact]
    public async Task ARetryThatFindsThePromptGoneSaysSoAndOnlyTheNextRetryRendersAgain()
    {
        var port = ReservePort();
        var endpoint = new Uri($"http://127.0.0.1:{port}/");
        var dataRoot = DataRoot("gone");
        try
        {
            var sent = await SendAJobThenStopFramewrightAsync(dataRoot, endpoint, "Shot");
            using var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false, settings: Settings(endpoint, reconnectWaitSeconds: 1));
            using var client = restarted.CreateClient();
            var unknown = await WaitForJobAsync(client, sent.JobId, job => job.State is JobState.Failed or JobState.Completed, "the resumed job to stop waiting");
            Assert.Equal(GenerationJobPhases.OutcomeUnknown, unknown.Phase);

            // ComfyUI restarted too, so it has neither queue nor history for the prompt.
            await using var comfy = await StandInComfyUi.StartAsync(port, "image");
            var reconnect = await RetryAsync(client, sent.JobId);
            Assert.Equal(sent.PromptId, reconnect.ProviderRequestId);
            var gone = await WaitForJobAsync(client, reconnect.Id, job => job.State is JobState.Failed or JobState.Completed, "the reconnecting retry to finish");

            Assert.Equal(JobState.Failed, gone.State);
            Assert.Contains("no longer has this image job", gone.Error);
            Assert.NotEqual(GenerationJobPhases.OutcomeUnknown, gone.Phase);
            Assert.DoesNotContain(comfy.Requests, request => request == "POST /prompt");

            // ComfyUI said the prompt is gone, so the next Retry renders afresh, once.
            var fresh = await RetryAsync(client, reconnect.Id);
            Assert.Null(fresh.ProviderRequestId);
            var rendered = await WaitForJobAsync(client, fresh.Id, job => job.State is JobState.Completed or JobState.Failed, "the fresh retry to finish");

            Assert.True(rendered.State == JobState.Completed, $"{rendered.State}: {rendered.Error}");
            Assert.Single(comfy.Requests, request => request == "POST /prompt");
            Assert.Equal(comfy.SubmittedPromptIds.Single(), rendered.ProviderRequestId);
        }
        finally { DeleteDataRoot(dataRoot); }
    }

    [Fact]
    public async Task AJobAlreadySentKeepsItsProviderCallOnRecordWhateverStopsItsResume()
    {
        // Here the artist turned ComfyUI images off before the restart, so the
        // resumed job stops before asking ComfyUI. The call was still made.
        var port = ReservePort();
        var endpoint = new Uri($"http://127.0.0.1:{port}/");
        var dataRoot = DataRoot("switched-off");
        try
        {
            var sent = await SendAJobThenStopFramewrightAsync(dataRoot, endpoint, "Shot");
            var switchedOff = Settings(endpoint, reconnectWaitSeconds: 1);
            switchedOff["Integrations:ComfyUi:SubmissionEnabled"] = "false";

            using var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false, settings: switchedOff);
            using var client = restarted.CreateClient();
            var failed = await WaitForJobAsync(client, sent.JobId, job => job.State is JobState.Failed or JobState.Completed, "the resumed job to stop");

            Assert.Equal(JobState.Failed, failed.State);
            Assert.Contains("turned off", failed.Error);
            Assert.Equal(sent.PromptId, failed.ProviderRequestId);
            Assert.True((await ManifestAsync(restarted, sent.ManifestId)).ProviderCallMade);
        }
        finally { DeleteDataRoot(dataRoot); }
    }

    [Fact]
    public async Task TheVideoAdapterWaitsForComfyUiToComeBackAndCollectsItsOwnPrompt()
    {
        var port = ReservePort();
        var promptId = Guid.NewGuid().ToString();
        var root = DataRoot("video-back");
        try
        {
            var adapter = VideoAdapter(root, port, reconnectWaitSeconds: 60);
            var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var context = await VideoContextAsync(root, promptId, (_, phase, _, _) =>
            {
                if (phase == WaitingPhase) waiting.TrySetResult();
                return Task.CompletedTask;
            });
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));

            var run = adapter.ExecuteAsync(context, limit.Token);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(run.IsCompleted, "The resumed video job stopped instead of waiting for ComfyUI.");

            await using var comfy = await StandInComfyUi.StartAsync(port, "video", promptId);
            var result = await run;
            await using var output = result.Content;

            Assert.True(result.ProviderCallMade);
            Assert.Equal(promptId, result.ProviderRequestId);
            Assert.Equal(AssetKind.Video, result.Kind);
            Assert.Equal(StandInComfyUi.Mp4, await ReadAllAsync(output));
            Assert.DoesNotContain(comfy.Requests, request => request.StartsWith("POST", StringComparison.Ordinal));
        }
        finally { DeleteDataRoot(root); }
    }

    [Fact]
    public async Task TheVideoAdapterNamesItsPromptAndKeepsTheCallWhenComfyUiNeverAnswers()
    {
        var port = ReservePort();
        var promptId = Guid.NewGuid().ToString();
        var root = DataRoot("video-silent");
        try
        {
            var adapter = VideoAdapter(root, port, reconnectWaitSeconds: 1);
            var context = await VideoContextAsync(root, promptId, (_, _, _, _) => Task.CompletedTask);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            var failure = await Assert.ThrowsAsync<GenerationDispatchException>(() => adapter.ExecuteAsync(context, limit.Token));

            Assert.True(failure.ProviderCallMade);
            Assert.True(failure.OutcomeUnknown);
            Assert.Equal(promptId, failure.ProviderRequestId);
            Assert.Contains($"video job was already sent to ComfyUI (prompt {promptId})", failure.Message);
            Assert.DoesNotContain("Nothing was submitted", failure.Message);
        }
        finally { DeleteDataRoot(root); }
    }

    /// <summary>The routes added beside the image and video ones hold the same promise.</summary>
    [Theory]
    [InlineData("follow-motion", "video")]
    [InlineData("cut-out", "image")]
    [InlineData("new-angle", "image")]
    public async Task EveryOtherComfyUiRouteAlsoWaitsForComfyUiAndCollectsItsOwnPrompt(string route, string kind)
    {
        var port = ReservePort();
        var promptId = Guid.NewGuid().ToString();
        var root = DataRoot(route + "-back");
        try
        {
            var adapter = RouteAdapter(route, root, port, reconnectWaitSeconds: 60);
            var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var context = await RouteContextAsync(route, root, promptId, (_, phase, _, _) =>
            {
                if (phase == WaitingPhase) waiting.TrySetResult();
                return Task.CompletedTask;
            });
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));

            var run = adapter.ExecuteAsync(context, limit.Token);
            var first = await Task.WhenAny(run, waiting.Task).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(first == waiting.Task, $"The resumed {route} job stopped instead of waiting for ComfyUI: {run.Exception?.InnerException?.Message}");

            await using var comfy = await StandInComfyUi.StartAsync(port, kind, promptId);
            var result = await run;
            await using var output = result.Content;

            Assert.True(result.ProviderCallMade);
            Assert.Equal(promptId, result.ProviderRequestId);
            Assert.Equal(kind == "video" ? StandInComfyUi.Mp4 : PixelPng, await ReadAllAsync(output));
            Assert.Contains($"GET /history/{promptId}", comfy.Requests);
            Assert.DoesNotContain(comfy.Requests, request => request.StartsWith("POST", StringComparison.Ordinal));
        }
        finally { DeleteDataRoot(root); }
    }

    [Theory]
    [InlineData("follow-motion")]
    [InlineData("cut-out")]
    [InlineData("new-angle")]
    public async Task EveryOtherComfyUiRouteEndsAsOutcomeUnknownWhenComfyUiNeverAnswers(string route)
    {
        var port = ReservePort();
        var promptId = Guid.NewGuid().ToString();
        var root = DataRoot(route + "-silent");
        try
        {
            var adapter = RouteAdapter(route, root, port, reconnectWaitSeconds: 1);
            var context = await RouteContextAsync(route, root, promptId, (_, _, _, _) => Task.CompletedTask);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            var failure = await Assert.ThrowsAsync<GenerationDispatchException>(() => adapter.ExecuteAsync(context, limit.Token));

            Assert.DoesNotContain("Nothing was submitted", failure.Message);
            Assert.True(failure.ProviderCallMade);
            Assert.True(failure.OutcomeUnknown);
            Assert.Equal(promptId, failure.ProviderRequestId);
            // Retry reads this phase and asks about the same prompt, so the
            // route must be one a Retry can reconnect through.
            var failed = new JobRecord { ShotCode = "SH-VID", Kind = "Draft", State = nameof(JobState.Failed), Backend = "ComfyUI", Phase = GenerationJobPhases.OutcomeUnknown, ProviderRequestId = promptId };
            Assert.Equal(promptId, GenerationOrchestrator.ReconnectableRequest(failed, adapter));
        }
        finally { DeleteDataRoot(root); }
    }

    [Fact]
    public async Task AFreshPromptWhoseComfyUiStopsAnsweringMidRenderEndsAsOutcomeUnknown()
    {
        // The same silence after a fresh submission: ComfyUI took the prompt,
        // then closed. The connection error must not escape as "no provider call".
        var root = DataRoot("mid-render");
        try
        {
            var workflowPath = Path.Combine(root, "text-workflow.json");
            await File.WriteAllTextAsync(workflowPath, """{"text":"{{PROMPT}}","seed":"{{SEED}}"}""");
            const string promptId = "prompt-accepted-then-silent";
            var posts = 0;
            var handler = new Handler(request =>
            {
                var path = request.RequestUri!.AbsolutePath;
                if (path == "/queue" && Volatile.Read(ref posts) == 0) return Task.FromResult(Json("{\"queue_running\":[],\"queue_pending\":[]}"));
                if (path == "/prompt") { Interlocked.Increment(ref posts); return Task.FromResult(Json($"{{\"prompt_id\":\"{promptId}\"}}")); }
                throw new HttpRequestException("No connection could be made because the target machine actively refused it.");
            });
            var adapter = new ComfyUiGenerationAdapter(new Factory(handler), Configuration(new Dictionary<string, string?>
            {
                ["Integrations:ComfyUi:SubmissionEnabled"] = "true",
                ["Integrations:ComfyUi:Endpoint"] = "http://127.0.0.1:8199",
                ["Integrations:ComfyUi:ExternalWorkflowPath"] = workflowPath,
                ["Integrations:ComfyUi:ExternalTextWorkflowPath"] = workflowPath,
                ["Integrations:ComfyUi:PollIntervalMilliseconds"] = "250",
                ["Integrations:ComfyUi:ReconnectWaitSeconds"] = "0"
            }));
            var context = new GenerationExecutionContext(Guid.NewGuid(), Guid.NewGuid(), "SH-MID", GenerationRoute.FastDraft, GenerationPurpose.Draft,
                "A deck at dusk.", new string('c', 64), null, null, []);

            var failure = await Assert.ThrowsAsync<GenerationDispatchException>(() => adapter.ExecuteAsync(context, CancellationToken.None));

            Assert.Equal(1, posts);
            Assert.True(failure.ProviderCallMade);
            Assert.True(failure.OutcomeUnknown);
            Assert.Equal(promptId, failure.ProviderRequestId);
            Assert.Contains($"(prompt {promptId})", failure.Message);
        }
        finally { DeleteDataRoot(root); }
    }

    private sealed record SentJob(Guid JobId, Guid? ManifestId, string PromptId);

    /// <summary>Queues a real job through the API, then leaves it the way a
    /// crash after ComfyUI accepted the prompt does: Running, holding its
    /// prompt id, its lease expired and nobody renewing it.</summary>
    private static async Task<SentJob> SendAJobThenStopFramewrightAsync(string dataRoot, Uri endpoint, string workType)
    {
        var promptId = Guid.NewGuid().ToString();
        Guid jobId;
        Guid? manifestId = null;
        using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false, startGenerationWorker: false, settings: Settings(endpoint, reconnectWaitSeconds: 1)))
        using (var client = factory.CreateClient())
        {
            if (workType == "Shot")
            {
                var shot = await ReadAsync<ShotSummary>(await client.PostAsJsonAsync("/api/shots", new CreateShotRequest(
                    "SH-RSM", "Resume after restart", "A deck at dusk.", 48, "35mm · locked", "Hold.", [], [])));
                var sketch = await ReadAsync<SketchDocumentSummary>(await client.PutAsJsonAsync($"/api/shots/{shot.Id}/sketch",
                    new SaveSketchRequest(0, "Keep the layout.", new SketchContent(
                        [new SketchStroke("stroke-1", [new SketchPoint(.2, .3, .4), new SketchPoint(.6, .7, .8)], "#302b27", 4)], []))));
                var manifest = await ReadAsync<GenerationManifestSummary>(await client.PostAsJsonAsync($"/api/shots/{shot.Id}/manifests/prepare",
                    new PrepareGenerationManifestRequest(shot.Version, sketch.Revision, GenerationRoute.FastDraft)));
                jobId = (await ReadAsync<JobSummary>(await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch",
                    new DispatchManifestRequest(manifest.ManifestHash, ComfyUiGenerationAdapter.AdapterId)))).Id;
                manifestId = manifest.Id;
            }
            else
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/generate-image")
                {
                    Content = JsonContent.Create(new GenerateAssetImageRequest(
                        "Resume concept", "A severe limestone threshold.", GenerationRoute.FastDraft, ComfyUiGenerationAdapter.AdapterId))
                };
                request.Headers.Add("X-Storyboard-Studio", "1");
                jobId = (await ReadAsync<JobSummary>(await client.SendAsync(request))).Id;
            }

            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var job = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == jobId);
            job.State = JobState.Running.ToString();
            job.Progress = 38;
            job.Phase = "Submitted to ComfyUI";
            job.ProviderRequestId = promptId;
            job.LeaseOwner = "framewright-before-the-restart";
            job.LeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }
        return new(jobId, manifestId, promptId);
    }

    private static Dictionary<string, string?> Settings(Uri endpoint, int reconnectWaitSeconds) => new()
    {
        ["Integrations:ComfyUi:Endpoint"] = endpoint.ToString().TrimEnd('/'),
        ["Integrations:ComfyUi:SubmissionEnabled"] = "true",
        ["Integrations:ComfyUi:PollIntervalMilliseconds"] = "250",
        ["Integrations:ComfyUi:ReconnectWaitSeconds"] = reconnectWaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Integrations:ComfyUi:LostPromptGraceSeconds"] = "0",
        ["Integrations:ComfyUi:LiveProgress"] = "false"
    };

    private static async Task<JobSummary> WaitForJobAsync(HttpClient client, Guid jobId, Func<JobSummary, bool> done, string what)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(45);
        JobSummary? last = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            last = await client.GetFromJsonAsync<JobSummary>($"/api/jobs/{jobId}");
            if (last is not null && done(last)) return last;
            await Task.Delay(50);
        }
        Assert.Fail($"Gave up waiting for {what}. Last seen: {last?.State} · {last?.Phase} · {last?.Error}");
        throw new UnreachableException();
    }

    private static async Task<JobSummary> RetryAsync(HttpClient client, Guid jobId)
    {
        var response = await client.PostAsync($"/api/jobs/{jobId}/retry", null);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JobSummary>())!;
    }

    private static async Task<GenerationManifestRecord> ManifestAsync(StudioApiFactory factory, Guid? manifestId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        return await db.GenerationManifests.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == manifestId);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static ComfyUiVideoGenerationAdapter VideoAdapter(string root, int port, int reconnectWaitSeconds)
    {
        var workflowPath = Path.Combine(root, "video.json");
        File.WriteAllText(workflowPath, """{"1":{"class_type":"LoadImage","inputs":{"image":"{{INPUT_IMAGE}}"}},"2":{"class_type":"SaveVideo","inputs":{"text":"{{PROMPT}}","fps":{{VIDEO_FPS}},"length":{{VIDEO_LENGTH}}}}}""");
        return new ComfyUiVideoGenerationAdapter(new LoopbackFactory(), Configuration(new Dictionary<string, string?>
        {
            ["Integrations:ComfyUi:VideoSubmissionEnabled"] = "true",
            ["Integrations:ComfyUi:Endpoint"] = $"http://127.0.0.1:{port}",
            ["Integrations:ComfyUi:ExternalVideoWorkflowPath"] = workflowPath,
            ["Integrations:ComfyUi:PollIntervalMilliseconds"] = "250",
            ["Integrations:ComfyUi:ReconnectWaitSeconds"] = reconnectWaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Integrations:ComfyUi:LostPromptGraceSeconds"] = "0"
        }));
    }

    private static async Task<GenerationExecutionContext> VideoContextAsync(string root, string promptId, GenerationProgressReporter report)
    {
        var imagePath = Path.Combine(root, "first.png");
        await File.WriteAllBytesAsync(imagePath, PixelPng);
        var asset = new AssetRecord { Id = Guid.NewGuid(), ProjectId = StudioDefaults.ProjectId, Kind = "Image", OriginalFileName = "first.png", MimeType = "image/png", Bytes = PixelPng.Length, Width = 1, Height = 1, ContentHash = new string('a', 64), StoragePath = "first.png", CreatedAt = DateTimeOffset.UtcNow };
        return new(Guid.NewGuid(), Guid.NewGuid(), "SH-VID", GenerationRoute.FastDraft, GenerationPurpose.Video,
            "A slow drift.", new string('b', 64), asset, imagePath, [],
            Report: report, VideoFramesPerSecond: 24, VideoFrameCount: 48, ExistingProviderRequestId: promptId);
    }

    private static IGenerationAdapter RouteAdapter(string route, string root, int port, int reconnectWaitSeconds)
    {
        // A resumed job never reads its workflow again; the file only has to be there.
        var workflowPath = Path.Combine(root, "workflow.json");
        File.WriteAllText(workflowPath, "{}");
        var configuration = Configuration(new Dictionary<string, string?>
        {
            [BlockoutMotion.EnabledKey] = "true",
            [BlockoutMotion.WorkflowKey] = workflowPath,
            [GenerationSettingsStore.ComfyUiCutoutKey] = "true",
            [ComfyUiCutoutAdapter.WorkflowKey] = workflowPath,
            [NewAngle.EnabledKey] = "true",
            [NewAngle.WorkflowKey] = workflowPath,
            ["Integrations:ComfyUi:Endpoint"] = $"http://127.0.0.1:{port}",
            ["Integrations:ComfyUi:PollIntervalMilliseconds"] = "250",
            ["Integrations:ComfyUi:ReconnectWaitSeconds"] = reconnectWaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Integrations:ComfyUi:LostPromptGraceSeconds"] = "0"
        });
        return route switch
        {
            "follow-motion" => new ComfyUiBlockoutMotionAdapter(new LoopbackFactory(), configuration),
            "cut-out" => new ComfyUiCutoutAdapter(new LoopbackFactory(), configuration),
            _ => new ComfyUiNewAngleAdapter(new LoopbackFactory(), configuration)
        };
    }

    private static async Task<GenerationExecutionContext> RouteContextAsync(string route, string root, string promptId, GenerationProgressReporter report)
        => await VideoContextAsync(root, promptId, report) with
        {
            Purpose = route switch { "follow-motion" => GenerationPurpose.Video, "cut-out" => GenerationPurpose.Cutout, _ => GenerationPurpose.NewAngle },
            NewAnglePrompt = route == "new-angle" ? "Turn the camera to the left." : null
        };

    /// <summary>A loopback port nothing listens on: ComfyUI, not yet started.</summary>
    private static int ReservePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        Assert.NotEqual(8188, port);
        return port;
    }

    private static string DataRoot(string name)
        => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "framewright-comfy-resume", $"{name}-{Guid.NewGuid():N}")).FullName;

    private static void DeleteDataRoot(string root)
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    private static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory { public HttpClient CreateClient(string name) => new(handler, disposeHandler: false); }

    private sealed class LoopbackFactory : IHttpClientFactory { public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromSeconds(10) }; }

    /// <summary>
    /// A stand-in ComfyUI on the port the test reserved. It holds finished
    /// prompts in its history, accepts new prompts (each finishes at once), and
    /// records every request so a test can prove nothing was sent twice.
    /// </summary>
    private sealed class StandInComfyUi : IAsyncDisposable
    {
        public static readonly byte[] Mp4 = [0, 0, 0, 24, .. "ftypisom"u8, 0, 0, 2, 0, .. "isomiso2"u8, 0, 0, 0, 8, .. "free"u8];
        private readonly WebApplication app;
        private readonly ConcurrentDictionary<string, bool> finished = new(StringComparer.Ordinal);
        private readonly ConcurrentQueue<string> submitted = new();
        private readonly ConcurrentQueue<string> requests = new();

        private StandInComfyUi(WebApplication app) => this.app = app;

        public IReadOnlyList<string> Requests => requests.ToArray();
        public IReadOnlyList<string> SubmittedPromptIds => submitted.ToArray();

        public static async Task<StandInComfyUi> StartAsync(int port, string kind, params string[] finishedPrompts)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            var comfy = new StandInComfyUi(app);
            foreach (var prompt in finishedPrompts) comfy.finished[prompt] = true;
            app.Use(async (context, next) =>
            {
                comfy.requests.Enqueue($"{context.Request.Method} {context.Request.Path}");
                await next();
            });
            app.MapGet("/queue", () => Results.Json(new { queue_running = Array.Empty<object>(), queue_pending = Array.Empty<object>() }));
            app.MapGet("/history/{promptId}", (string promptId) => comfy.finished.ContainsKey(promptId)
                ? Results.Json(new Dictionary<string, object>
                {
                    [promptId] = new
                    {
                        status = new { status_str = "success", completed = true },
                        outputs = new Dictionary<string, object>
                        {
                            ["9"] = kind == "video"
                                ? (object)new { videos = new[] { new { filename = $"{promptId}.mp4", subfolder = "", type = "output" } } }
                                : new { images = new[] { new { filename = $"{promptId}.png", subfolder = "", type = "output" } } }
                        }
                    }
                })
                : Results.Json(new { }));
            app.MapGet("/view", () => kind == "video" ? Results.Bytes(Mp4, "video/mp4") : Results.Bytes(PixelPng, "image/png"));
            app.MapPost("/upload/image", () => Results.Json(new { name = "framewright-input.png", subfolder = "", type = "input" }));
            app.MapPost("/prompt", () =>
            {
                var promptId = Guid.NewGuid().ToString();
                comfy.submitted.Enqueue(promptId);
                comfy.finished[promptId] = true;
                return Results.Json(new { prompt_id = promptId, number = 1, node_errors = new { } });
            });
            await app.StartAsync();
            return comfy;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
