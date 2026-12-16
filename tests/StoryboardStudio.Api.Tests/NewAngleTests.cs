using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// B06: New angle sees a picture from another place around its subject,
/// through Qwen-Image-Edit-2511 and the multiple-angles LoRA, and adds the
/// result as an unratified draft on a shot the artist picks. The view snaps to
/// what the LoRA learned, the packet freezes the picture, the view and the
/// shot, a shot that changed is refused, and nothing is sent before the
/// artist's Generate. Every ComfyUI here is a stand-in on a loopback port.
/// </summary>
public sealed class NewAngleTests
{
    private const string Lora = "qwen-image-edit-2511-multiple-angles-lora.safetensors";

    [Theory]
    [InlineData(0, 0)]
    [InlineData(22, 0)]
    [InlineData(23, 45)]
    [InlineData(-45, 315)]
    [InlineData(200, 180)]
    [InlineData(360, 0)]
    [InlineData(720, 0)]
    [InlineData(-360, 0)]
    public void ATurnSnapsToTheNearestStopWithinOneCircle(int asked, int snapped) => Assert.Equal(snapped, NewAngle.Snap(asked));

    [Theory]
    [InlineData(721)]
    [InlineData(-361)]
    [InlineData(int.MaxValue)]
    public void ATurnBeyondACircleEitherWayIsRefused(int asked) => Assert.Null(NewAngle.Snap(asked));

    [Fact]
    public void EveryViewIsASentenceTheLoraLearned()
    {
        string[] azimuths = ["front view", "front-right quarter view", "right side view", "back-right quarter view",
            "back view", "back-left quarter view", "left side view", "front-left quarter view"];
        string[] elevations = ["low-angle shot", "eye-level shot", "elevated shot", "high-angle shot"];
        string[] distances = ["wide shot", "medium shot", "close-up"];
        var prompts = new HashSet<string>();
        for (var rotate = 0; rotate < 360; rotate += 45)
            foreach (var tilt in Enum.GetValues<NewAngleTilt>())
                foreach (var zoom in Enum.GetValues<NewAngleZoom>())
                {
                    var prompt = NewAngle.Prompt(rotate, tilt, zoom);
                    Assert.Equal($"<sks> {azimuths[rotate / 45]} {elevations[(int)tilt]} {distances[(int)zoom]}", prompt);
                    prompts.Add(prompt);
                }
        Assert.Equal(96, prompts.Count);
        Assert.Equal("<sks> front-right quarter view low-angle shot wide shot", NewAngle.Prompt(45, NewAngleTilt.Low, NewAngleZoom.Wide));
    }

    [Fact]
    public async Task NewAngleIsOffUntilTurnedOnNamesTheLoraComfyUiLacksAndNoOtherRouteMakesOne()
    {
        await using var comfy = await NewAngleComfy.StartAsync(loraInstalled: false);
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var picture = await AssetUploads.ImageAsync(client, "pilot-frame.png");
        var shot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots[0];

        // Listed only for New angle: no draft, final or video picker offers it.
        var engine = await EngineAsync(client);
        Assert.Equal([GenerationPurpose.NewAngle], engine.Purposes);
        Assert.Equal("Protected", engine.State);
        Assert.False(engine.CanDispatch);
        Assert.Contains(Lora, engine.Detail);

        // Preparing freezes a packet and sends nothing; off, it cannot be dispatched.
        var prepared = await PrepareAsync(client, shot.Id, new(shot.Version, picture.Id, 90, NewAngleTilt.Level, NewAngleZoom.Medium));
        Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        var manifest = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        Assert.Equal(GenerationPurpose.NewAngle, manifest.Purpose);
        Assert.False(manifest.ProviderCallMade);
        var off = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
        Assert.Equal(HttpStatusCode.Conflict, off.StatusCode);

        // Turned on, the preflight names the LoRA ComfyUI lacks and where it goes.
        await TurnOnAsync(client, comfy.Endpoint);
        Assert.True((await EngineAsync(client)).CanDispatch);
        var proof = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{manifest.Id}/preflight?adapterId={ComfyUiNewAngleAdapter.AdapterId}", RenderFromBlockoutTests.WebJson))!;
        Assert.False(proof.Ready);
        var missing = Assert.Single(proof.Checks, check => check.State == "Block");
        Assert.Contains(Lora, missing.Detail);
        Assert.Contains("loras", missing.Detail);

        // Production setup's connection test lists New angle once it is on.
        using var probe = new HttpRequestMessage(HttpMethod.Post, "/api/setup/comfyui/test") { Content = JsonContent.Create(new ComfyUiConnectionTestRequest(comfy.Endpoint.ToString())) };
        probe.Headers.Add("X-Storyboard-Studio", "1");
        var tested = (await (await client.SendAsync(probe)).Content.ReadFromJsonAsync<ComfyUiConnectionTest>())!;
        Assert.Equal("Missing", Assert.Single(tested.Workflows!, item => item.Route == "New angle").State);

        // The general prepare route cannot make a new-angle packet, and the
        // engine refuses an ordinary draft.
        var general = await client.PostAsJsonAsync($"/api/shots/{shot.Id}/manifests/prepare",
            new PrepareGenerationManifestRequest(shot.Version, 0, GenerationRoute.FastDraft, GenerationPurpose.NewAngle, picture.Id, AllowSketchCompositionFallback: false));
        Assert.Equal(HttpStatusCode.BadRequest, general.StatusCode);
        var draft = await client.PostAsJsonAsync($"/api/shots/{shot.Id}/manifests/prepare",
            new PrepareGenerationManifestRequest(shot.Version, 0, GenerationRoute.FastDraft, GenerationPurpose.Draft, picture.Id, AllowSketchCompositionFallback: false));
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftManifest = (await draft.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
        var misrouted = await client.PostAsJsonAsync($"/api/manifests/{draftManifest.Id}/dispatch", new DispatchManifestRequest(draftManifest.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
        Assert.Equal(HttpStatusCode.BadRequest, misrouted.StatusCode);

        // ComfyUI was only asked what it has.
        Assert.Empty(comfy.Uploads);
        Assert.Empty(comfy.Prompts);
        Assert.DoesNotContain((await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Jobs, job => job.Kind == "New angle");
    }

    [Fact]
    public async Task ANewAngleFreezesThePictureTheViewAndTheShotThenLandsAsAnUnratifiedDraft()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-new-angle", Guid.NewGuid().ToString("N"));
        await using var comfy = await NewAngleComfy.StartAsync(loraInstalled: true);
        try
        {
            Guid shotId, outputId, pictureId;
            string pictureHash;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                var picture = await AssetUploads.ImageAsync(client, "pilot-frame.png");
                pictureId = picture.Id;
                pictureHash = picture.ContentHash;
                var pictureBytes = await client.GetByteArrayAsync(picture.ContentUrl);
                await TurnOnAsync(client, comfy.Endpoint);

                // The target is another shot, with its own approved look.
                var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
                var look = await RenderFromBlockoutTests.AuthorityAsync(client, "Painterly look", "Style");
                var target = studio.Shots[1];
                shotId = target.Id;
                var attached = await client.PutAsJsonAsync($"/api/shots/{target.Id}", new UpdateShotRequest(
                    target.UpdatedAt, target.Title, target.Description, target.DurationFrames, target.Camera, target.Action,
                    [.. target.ReferenceIds, look], target.Constraints));
                attached.EnsureSuccessStatusCode();
                target = (await attached.Content.ReadFromJsonAsync<ShotSummary>())!;
                // A review pin places that look on the target's current frame. It
                // belongs to that frame, not to a picture seen from somewhere else.
                var pinned = await client.PostAsJsonAsync($"/api/shots/{target.Id}/comments", new CreateCommentRequest(.31, .42, "Stand the guard here.", look));
                Assert.Equal(HttpStatusCode.OK, pinned.StatusCode);
                target = await RenderFromBlockoutTests.ShotAsync(client, target.Id);

                // A turn of 200 degrees snaps to the back; nothing is sent yet.
                var reverse = await ManifestAsync(client, target.Id, new(target.Version, picture.Id, 200, NewAngleTilt.High, NewAngleZoom.Close));
                var side = await ManifestAsync(client, target.Id, new(target.Version, picture.Id, -90, NewAngleTilt.Level, NewAngleZoom.Wide));
                Assert.Equal(reverse.Id, (await ManifestAsync(client, target.Id, new(target.Version, picture.Id, 180, NewAngleTilt.High, NewAngleZoom.Close))).Id);
                Assert.NotEqual(reverse.Id, side.Id);
                Assert.False(Assert.Single(reverse.Authorities, authority => authority.Id == look).IsPinned);
                Assert.DoesNotContain("REFERENCE PLACEMENTS", reverse.CreativeBrief);
                Assert.Empty(comfy.Uploads);

                var frozen = await RenderFromBlockoutTests.ManifestJsonAsync(factory, reverse.Id);
                var angle = frozen["newAngle"]!;
                Assert.Equal(picture.Id, angle["sourceAssetId"]!.GetValue<Guid>());
                Assert.Equal(pictureHash, angle["sourceHash"]!.GetValue<string>());
                Assert.Equal(180, angle["rotate"]!.GetValue<int>());
                Assert.Equal("High", angle["tilt"]!.GetValue<string>());
                Assert.Equal("Close", angle["zoom"]!.GetValue<string>());
                Assert.Equal("<sks> back view elevated shot close-up", angle["prompt"]!.GetValue<string>());
                Assert.Equal(Lora, angle["lora"]!.GetValue<string>());
                Assert.Equal(pictureHash, frozen["frozenInputs"]!["composition"]!["contentHash"]!.GetValue<string>());
                Assert.Contains(frozen["authorities"]!.AsArray(), item => item!["id"]!.GetValue<string>() == look);
                Assert.Equal("NewAngle", frozen["purpose"]!.GetValue<string>());
                Assert.False(frozen["isCurrentFrameEdit"]!.GetValue<bool>());
                Assert.Contains("back view, elevated shot, close-up", reverse.CreativeBrief);
                Assert.Equal(270, (await RenderFromBlockoutTests.ManifestJsonAsync(factory, side.Id))["newAngle"]!["rotate"]!.GetValue<int>());

                var proof = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{reverse.Id}/preflight?adapterId={ComfyUiNewAngleAdapter.AdapterId}", RenderFromBlockoutTests.WebJson))!;
                Assert.True(proof.Ready, string.Join(" ", proof.Checks.Where(check => check.State != "Pass").Select(check => check.Detail)));
                Assert.Contains(proof.Checks, check => check.Title == "ComfyUI has this workflow's nodes and models" && check.State == "Pass");
                // GPU headroom is H3's concern; a picture route does not ask.
                Assert.DoesNotContain(proof.Checks, check => check.Title == "ComfyUI keeps GPU memory free for H3");

                var dispatched = await client.PostAsJsonAsync($"/api/manifests/{reverse.Id}/dispatch", new DispatchManifestRequest(reverse.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
                Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
                var job = (await dispatched.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
                Assert.Equal("New angle", job.Kind);
                Assert.Equal(ComfyUiNewAngleAdapter.AdapterId, job.AdapterId);
                var done = await RenderFromBlockoutTests.WaitAsync(client, job.Id);
                Assert.True(done.State == JobState.Completed, done.Error);
                outputId = done.OutputAssetId!.Value;

                // ComfyUI got the picture's own bytes and the LoRA's own sentence.
                Assert.Equal(pictureBytes, Assert.Single(comfy.Uploads));
                var graph = JsonNode.Parse(Assert.Single(comfy.Prompts))!["prompt"]!;
                Assert.Equal(comfy.UploadedName, graph["6"]!["inputs"]!["image"]!.GetValue<string>());
                Assert.Equal("<sks> back view elevated shot close-up", graph["8"]!["inputs"]!["prompt"]!.GetValue<string>());
                Assert.Equal(Lora, graph["13"]!["inputs"]!["lora_name"]!.GetValue<string>());
                Assert.Equal("13", graph["2"]!["inputs"]!["model"]![0]!.GetValue<string>());
                Assert.InRange(graph["13"]!["inputs"]!["strength_model"]!.GetValue<double>(), 0.8, 1.0);
                Assert.True(graph["10"]!["inputs"]!["seed"]!.GetValue<ulong>() > 0);

                // An unratified draft on the target shot; the picture is untouched.
                var shot = await RenderFromBlockoutTests.ShotAsync(client, target.Id);
                Assert.Equal(outputId, shot.CurrentAssetId);
                Assert.Equal(ApprovalState.Working, shot.Approval);
                Assert.Equal(ShotStage.Draft, shot.Stage);
                var candidate = Assert.Single(await RenderFromBlockoutTests.CandidatesAsync(factory, target.Id), x => x.IsCurrent);
                Assert.Equal(outputId, candidate.AssetId);
                Assert.Equal(reverse.Id, candidate.SourceManifestId);
                var source = (await client.GetFromJsonAsync<List<AssetSummary>>($"/api/assets/{picture.Id}/revisions", RenderFromBlockoutTests.WebJson))!;
                Assert.Equal(pictureHash, Assert.Single(source).ContentHash);

                // The shot moved on, so the second packet and the old version are refused.
                Assert.True(shot.Version > target.Version);
                var stale = await client.PostAsJsonAsync($"/api/manifests/{side.Id}/dispatch", new DispatchManifestRequest(side.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
                Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
                Assert.Equal(HttpStatusCode.Conflict, (await PrepareAsync(client, target.Id, new(target.Version, picture.Id, 45, NewAngleTilt.Low, NewAngleZoom.Medium))).StatusCode);
                var again = await client.PostAsJsonAsync($"/api/manifests/{reverse.Id}/dispatch", new DispatchManifestRequest(reverse.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
                Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
                Assert.Single(comfy.Prompts);
            }

            using (var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = restarted.CreateClient())
            {
                var shot = await RenderFromBlockoutTests.ShotAsync(client, shotId);
                Assert.Equal(outputId, shot.CurrentAssetId);
                Assert.Equal(ApprovalState.Working, shot.Approval);
                var source = (await client.GetFromJsonAsync<List<AssetSummary>>($"/api/assets/{pictureId}/revisions", RenderFromBlockoutTests.WebJson))!;
                Assert.Equal(pictureHash, Assert.Single(source).ContentHash);
            }
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AViewOutsideTheOrbitOrAnythingButAPictureIsRefused()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var picture = await AssetUploads.ImageAsync(client, "pilot-frame.png");
        var model = await AssetUploads.ModelAsync(client, ModelFixtures.AsymmetricBlock(), "crate.glb");
        var shot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots[0];

        Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, shot.Id, new(shot.Version, picture.Id, 721, NewAngleTilt.Level, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, shot.Id, new(shot.Version, picture.Id, 0, (NewAngleTilt)9, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, shot.Id, new(shot.Version, picture.Id, 0, NewAngleTilt.Level, (NewAngleZoom)9))).StatusCode);
        var sideways = await client.PostAsync($"/api/shots/{shot.Id}/new-angle", new StringContent(
            $$"""{"expectedShotVersion":{{shot.Version}},"sourceAssetId":"{{picture.Id}}","rotate":0,"tilt":"Sideways","zoom":"Medium"}""",
            System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, sideways.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, shot.Id, new(shot.Version, model.Id, 0, NewAngleTilt.Level, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PrepareAsync(client, shot.Id, new(shot.Version, Guid.NewGuid(), 0, NewAngleTilt.Level, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PrepareAsync(client, Guid.NewGuid(), new(shot.Version, picture.Id, 0, NewAngleTilt.Level, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PrepareAsync(client, shot.Id, new(shot.Version + 1, picture.Id, 0, NewAngleTilt.Level, NewAngleZoom.Medium))).StatusCode);
        Assert.Equal(0, (await RenderFromBlockoutTests.CountWorkAsync(factory)).Manifests);
    }

    [Fact]
    public async Task ARestartWhileComfyUiIsWorkingReconnectsToTheSamePromptInsteadOfSendingThePictureAgain()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-new-angle-restart", Guid.NewGuid().ToString("N"));
        await using var comfy = await NewAngleComfy.StartAsync(loraInstalled: true);
        try
        {
            Guid jobId, shotId;
            string promptId;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                await TurnOnAsync(client, comfy.Endpoint);
                var picture = await AssetUploads.ImageAsync(client, "restart-frame.png");
                var shot = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots[1];
                shotId = shot.Id;
                var manifest = await ManifestAsync(client, shot.Id, new(shot.Version, picture.Id, 90, NewAngleTilt.Level, NewAngleZoom.Medium));
                comfy.Hold = true;
                var dispatched = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, ComfyUiNewAngleAdapter.AdapterId));
                Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
                jobId = (await dispatched.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!.Id;

                // ComfyUI has the prompt, and Framewright has written down its id.
                var deadline = DateTime.UtcNow.AddSeconds(20);
                string? recorded = null;
                while (recorded is null && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(100);
                    using var scope = factory.Services.CreateScope();
                    recorded = (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == jobId)).ProviderRequestId;
                }
                promptId = recorded ?? throw new Xunit.Sdk.XunitException("The prompt id was never recorded.");
                Assert.Single(comfy.Prompts);
                Assert.Single(comfy.Uploads);
            }

            // Framewright went away mid-job: its lease is left behind, as a crash leaves it.
            using (var closed = new StudioApiFactory(dataRoot, deleteDataRoot: false, startGenerationWorker: false))
            {
                using var scope = closed.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var record = await db.Jobs.IgnoreQueryFilters().SingleAsync(x => x.Id == jobId);
                Assert.Equal(JobState.Running.ToString(), record.State);
                record.LeaseExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            }

            comfy.Hold = false;
            using (var reopened = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = reopened.CreateClient())
            {
                var done = await RenderFromBlockoutTests.WaitAsync(client, jobId);
                Assert.True(done.State == JobState.Completed, done.Error);
                // The same prompt, collected: nothing was uploaded or sent twice.
                Assert.Single(comfy.Prompts);
                Assert.Single(comfy.Uploads);
                using (var scope = reopened.Services.CreateScope())
                    Assert.Equal(promptId, (await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == jobId)).ProviderRequestId);
                Assert.Equal(done.OutputAssetId, (await RenderFromBlockoutTests.ShotAsync(client, shotId)).CurrentAssetId);
            }
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    private static Task<HttpResponseMessage> PrepareAsync(HttpClient client, Guid shotId, NewAngleRequest request)
        => client.PostAsJsonAsync($"/api/shots/{shotId}/new-angle", request, RenderFromBlockoutTests.WebJson);

    private static async Task<GenerationManifestSummary> ManifestAsync(HttpClient client, Guid shotId, NewAngleRequest request)
    {
        var response = await PrepareAsync(client, shotId, request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GenerationManifestSummary>(RenderFromBlockoutTests.WebJson))!;
    }

    private static async Task<GenerationAdapterSummary> EngineAsync(HttpClient client)
        => Assert.Single((await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!,
            item => item.Id == ComfyUiNewAngleAdapter.AdapterId);

    private static async Task TurnOnAsync(HttpClient client, Uri endpoint)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/setup/generation")
        {
            Content = JsonContent.Create(new GenerationSetupChange(endpoint.ToString(), false, false, false, ComfyUiNewAngleEnabled: true)),
        };
        request.Headers.Add("X-Storyboard-Studio", "1");
        var saved = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True((await saved.Content.ReadFromJsonAsync<GenerationSetupSummary>())!.ComfyUi.NewAngleEnabled);
    }

    /// <summary>A loopback ComfyUI that knows the new-angle graph and returns one picture.</summary>
    private sealed class NewAngleComfy : IAsyncDisposable
    {
        private WebApplication? app;
        public Uri Endpoint { get; private set; } = null!;
        public List<byte[]> Uploads { get; } = [];
        public List<string> Prompts { get; } = [];
        public string UploadedName { get; } = "framewright-new-angle-source.png";
        // While held, a submitted prompt waits in the queue and never finishes.
        public volatile bool Hold;
        private readonly List<string> pending = [];

        public static async Task<NewAngleComfy> StartAsync(bool loraInstalled)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var fake = new NewAngleComfy();
            var app = builder.Build();
            var models = new Dictionary<string, (string Field, string File)>
            {
                ["UNETLoader"] = ("unet_name", "qwen_image_edit_2511_fp8_e4m3fn.safetensors"),
                ["CLIPLoader"] = ("clip_name", "qwen_2.5_vl_7b_fp8_scaled.safetensors"),
                ["VAELoader"] = ("vae_name", "qwen_image_vae.safetensors"),
                ["LoraLoaderModelOnly"] = ("lora_name", loraInstalled ? Lora : "some-other-lora.safetensors"),
            };
            string[] known = ["ModelSamplingAuraFlow", "CFGNorm", "LoadImage", "FluxKontextImageScale", "TextEncodeQwenImageEditPlus",
                "FluxKontextMultiReferenceLatentMethod", "VAEEncode", "KSampler", "VAEDecode", "SaveImage"];
            app.MapGet("/queue", () =>
            {
                lock (fake.pending)
                    return Results.Json(new { queue_running = Array.Empty<object>(), queue_pending = fake.Hold ? fake.pending.Select(id => new object[] { 0, id }).ToArray() : [] });
            });
            app.MapGet("/object_info/{node}", (string node) => models.TryGetValue(node, out var model)
                ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = new Dictionary<string, object> { [model.Field] = new object[] { new[] { model.File } } } } } })
                : known.Contains(node) ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = new { } } } }) : Results.Json(new { }));
            app.MapPost("/upload/image", async (HttpRequest request) =>
            {
                var form = await request.ReadFormAsync();
                using var stream = new MemoryStream();
                await form.Files["image"]!.CopyToAsync(stream);
                lock (fake.Uploads) fake.Uploads.Add(stream.ToArray());
                return Results.Json(new { name = fake.UploadedName, subfolder = "", type = "input" });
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
                    outputs = new Dictionary<string, object> { ["12"] = new { images = new[] { new { filename = "new-angle_00001_.png", subfolder = "framewright", type = "output" } } } },
                },
            }));
            app.MapGet("/view", () => Results.Bytes(CutoutPngs.Make(2, 2, colourType: 2, seed: 4), "image/png"));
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
