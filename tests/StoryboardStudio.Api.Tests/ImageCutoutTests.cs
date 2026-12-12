using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
/// B05: Cut out turns one library picture into a new revision of itself with
/// a transparent background, through ComfyUI's own background removal. It is
/// off until the artist turns it on, says what ComfyUI lacks before anything is
/// sent, runs only on an explicit request, keeps the picture it came from, and
/// refuses a result that cannot be seen through or is not the same picture.
/// Every ComfyUI here is a stand-in on a loopback port.
/// </summary>
public sealed class ImageCutoutTests
{
    [Fact]
    public async Task CutOutIsOffUntilTurnedOnThenNamesTheModelComfyUiLacksAndSendsNothing()
    {
        await using var comfy = await CutoutComfy.StartAsync(modelInstalled: false);
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var picture = await AssetUploads.ImageAsync(client, "harbour-crate.png");

        var off = (await client.GetFromJsonAsync<ImageCutoutReadiness>($"/api/assets/{picture.Id}/cutout-readiness"))!;
        Assert.False(off.CanCutOut);
        Assert.Equal("Off", off.State);
        Assert.Contains("Production setup", off.Detail);
        Assert.Equal(HttpStatusCode.Conflict, (await PostCutoutAsync(client, picture.Id)).StatusCode);

        await TurnOnAsync(client, comfy.Endpoint);
        var missing = (await client.GetFromJsonAsync<ImageCutoutReadiness>($"/api/assets/{picture.Id}/cutout-readiness"))!;
        Assert.False(missing.CanCutOut);
        Assert.Equal("Missing", missing.State);
        Assert.Equal("birefnet.safetensors", missing.Model);
        var model = Assert.Single(missing.MissingModels);
        Assert.Equal("birefnet.safetensors", model.File);
        Assert.Equal("background_removal", model.Folder);
        var refused = await PostCutoutAsync(client, picture.Id);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("birefnet.safetensors", await refused.Content.ReadAsStringAsync());

        // Production setup's connection test lists Cut out once it is on.
        using var probe = new HttpRequestMessage(HttpMethod.Post, "/api/setup/comfyui/test") { Content = JsonContent.Create(new ComfyUiConnectionTestRequest(comfy.Endpoint.ToString())) };
        probe.Headers.Add("X-Storyboard-Studio", "1");
        var tested = (await (await client.SendAsync(probe)).Content.ReadFromJsonAsync<ComfyUiConnectionTest>())!;
        var listed = Assert.Single(tested.Workflows!, item => item.Route == "Cut out");
        Assert.Equal("Missing", listed.State);

        // Nothing was queued, and ComfyUI was only asked what it has.
        Assert.DoesNotContain((await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Jobs, job => job.Kind == "Cut out");
        Assert.All(comfy.Requests, request => Assert.True(request.StartsWith("GET /object_info/", StringComparison.Ordinal) || request == "GET /queue", request));
        Assert.Empty(comfy.Uploads);
    }

    [Fact]
    public async Task ACutOutIsANewRevisionThatCanBeSeenThroughKeepsTheOriginalAndSurvivesARestart()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-cutout", Guid.NewGuid().ToString("N"));
        await using var comfy = await CutoutComfy.StartAsync(modelInstalled: true);
        try
        {
            Guid sourceId, cutoutId;
            string sourceHash;
            using (var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = factory.CreateClient())
            {
                var source = await AssetUploads.ImageAsync(client, "harbour-crate.png");
                sourceId = source.Id;
                sourceHash = source.ContentHash;
                var sourceBytes = await client.GetByteArrayAsync(source.ContentUrl);
                await TurnOnAsync(client, comfy.Endpoint);

                var ready = (await client.GetFromJsonAsync<ImageCutoutReadiness>($"/api/assets/{source.Id}/cutout-readiness"))!;
                Assert.True(ready.CanCutOut, ready.Detail);
                Assert.Equal("Ready", ready.State);
                Assert.Empty(comfy.Uploads);

                // The header guard is the same one generation uses.
                using (var bare = new HttpRequestMessage(HttpMethod.Post, $"/api/assets/{source.Id}/cutout"))
                    Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(bare)).StatusCode);

                var queued = await PostCutoutAsync(client, source.Id);
                Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
                var job = (await queued.Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
                Assert.Equal("Cut out", job.Kind);
                Assert.Equal(ComfyUiCutoutAdapter.AdapterId, job.AdapterId);
                var done = await RenderFromBlockoutTests.WaitAsync(client, job.Id);
                Assert.True(done.State == JobState.Completed, done.Error);
                cutoutId = done.OutputAssetId!.Value;

                // ComfyUI got the picture's own bytes, bound into the shipped graph.
                Assert.Equal(sourceBytes, Assert.Single(comfy.Uploads));
                var graph = JsonNode.Parse(Assert.Single(comfy.Prompts))!["prompt"]!;
                Assert.Equal(comfy.UploadedName, graph["1"]!["inputs"]!["image"]!.GetValue<string>());
                Assert.Equal("birefnet.safetensors", graph["2"]!["inputs"]!["bg_removal_name"]!.GetValue<string>());
                Assert.Equal("RemoveBackground", graph["3"]!["class_type"]!.GetValue<string>());
                Assert.Equal("InvertMask", graph["4"]!["class_type"]!.GetValue<string>());
                // Join Image with Alpha reads its mask as transparency, so it gets the inverted one.
                Assert.Equal("4", graph["5"]!["inputs"]!["alpha"]![0]!.GetValue<string>());

                // The packet froze the picture by hash before anything was sent.
                using (var scope = factory.Services.CreateScope())
                {
                    var record = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Jobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == job.Id);
                    Assert.Contains(sourceHash, record.RequestJson, StringComparison.Ordinal);
                }

                await AssertStackAsync(client, sourceId, sourceHash, cutoutId);
                var cutoutBytes = await client.GetByteArrayAsync((await RevisionsAsync(client, sourceId)).Single(x => x.Id == cutoutId).ContentUrl);
                Assert.Equal(comfy.Output, cutoutBytes);

                // A second cut out of the picture is allowed once the first is done,
                // but not while one is still waiting.
                comfy.Hold = true;
                var first = (await (await PostCutoutAsync(client, cutoutId)).Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
                var twice = await PostCutoutAsync(client, cutoutId);
                Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
                Assert.Contains("already being cut out", await twice.Content.ReadAsStringAsync());
                Assert.Single((await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Jobs, item => item.Id != job.Id && item.Kind == "Cut out");
                comfy.Output = CutoutPngs.Make(1, 1, colourType: 6, seed: 9);
                comfy.Hold = false;
                Assert.Equal(JobState.Completed, (await RenderFromBlockoutTests.WaitAsync(client, first.Id)).State);

                // An image card can stand the cut out in a scene.
                var scene = (await (await client.PostAsJsonAsync("/api/scenes", new { name = "Harbour" })).Content.ReadFromJsonAsync<SceneSummary>())!;
                var card = new SaveSceneInstanceRequest(Guid.NewGuid(), null, "Crate card", [0, 1, -2], [0, 0, 0], [1, 1, 1],
                    new ScenePlaceholderSummary("Card", [2, 2, 0.01], ImageAssetId: cutoutId));
                var saved = await client.PutAsJsonAsync($"/api/scenes/{scene.Id}", new SaveSceneRequest(1, "Harbour",
                    new SceneCameraSummary(0.9, 0.42, 6, [0, 0.5, 0], 38), new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4), [card]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            }

            using (var restarted = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = restarted.CreateClient())
            {
                var stack = await RevisionsAsync(client, sourceId);
                Assert.Equal(3, stack.Count);
                Assert.Contains(stack, x => x.Id == sourceId && x.ContentHash == sourceHash && !x.IsCurrentRevision);
                Assert.Contains(stack, x => x.Id == cutoutId && x.ParentAssetId == sourceId);
                Assert.Equal(200, (int)(await client.GetAsync(stack.Single(x => x.Id == sourceId).ContentUrl)).StatusCode);
            }
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("opaque", "without transparency")]
    [InlineData("resized", "returned a 2 × 2 picture for a 1 × 1 one")]
    [InlineData("not-a-png", "something other than a PNG")]
    public async Task AResultThatCannotBeSeenThroughOrIsNotTheSamePictureIsNotSaved(string output, string reason)
    {
        await using var comfy = await CutoutComfy.StartAsync(modelInstalled: true);
        comfy.Output = output switch
        {
            "opaque" => CutoutPngs.Make(1, 1, colourType: 2),
            "resized" => CutoutPngs.Make(2, 2, colourType: 6),
            _ => "GIF89a not a png"u8.ToArray(),
        };
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var source = await AssetUploads.ImageAsync(client, "harbour-crate.png");
        await TurnOnAsync(client, comfy.Endpoint);
        var before = (await client.GetFromJsonAsync<AssetSummary[]>("/api/assets"))!.Length;

        var job = (await (await PostCutoutAsync(client, source.Id)).Content.ReadFromJsonAsync<JobSummary>(RenderFromBlockoutTests.WebJson))!;
        var done = await RenderFromBlockoutTests.WaitAsync(client, job.Id);

        Assert.Equal(JobState.Failed, done.State);
        Assert.Contains(reason, done.Error);
        Assert.Null(done.OutputAssetId);
        Assert.Equal(before, (await client.GetFromJsonAsync<AssetSummary[]>("/api/assets"))!.Length);
        var stack = await RevisionsAsync(client, source.Id);
        Assert.Equal(source.ContentHash, Assert.Single(stack).ContentHash);
    }

    [Fact]
    public async Task OnlyAPictureCanBeCutOutAndNoShotEngineOffersIt()
    {
        await using var comfy = await CutoutComfy.StartAsync(modelInstalled: true);
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        await TurnOnAsync(client, comfy.Endpoint);
        var model = await AssetUploads.ModelAsync(client, ModelFixtures.AsymmetricBlock(), "crate.glb");

        var notAPicture = (await client.GetFromJsonAsync<ImageCutoutReadiness>($"/api/assets/{model.Id}/cutout-readiness"))!;
        Assert.Equal("NotAPicture", notAPicture.State);
        Assert.False(notAPicture.CanCutOut);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCutoutAsync(client, model.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/assets/{Guid.NewGuid()}/cutout-readiness")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostCutoutAsync(client, Guid.NewGuid())).StatusCode);

        // The engine is listed only for Cut out: it cannot draft, finish or animate a shot,
        // and the general image route will not take it either.
        var engine = Assert.Single((await client.GetFromJsonAsync<GenerationAdapterSummary[]>("/api/generation/adapters", RenderFromBlockoutTests.WebJson))!,
            item => item.Id == ComfyUiCutoutAdapter.AdapterId);
        Assert.Equal([GenerationPurpose.Cutout], engine.Purposes);
        var picture = await AssetUploads.ImageAsync(client, "harbour-crate.png");
        using var general = new HttpRequestMessage(HttpMethod.Post, "/api/assets/generate-image")
        {
            Content = JsonContent.Create(new GenerateAssetImageRequest("Crate", "Remove the background.", GenerationRoute.FastDraft, ComfyUiCutoutAdapter.AdapterId,
                CompositionAssetId: picture.Id, ParentAssetId: picture.Id)),
        };
        general.Headers.Add("X-Storyboard-Studio", "1");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(general)).StatusCode);

        Assert.DoesNotContain((await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Jobs, job => job.Kind == "Cut out");
        Assert.Empty(comfy.Uploads);
    }

    private static async Task AssertStackAsync(HttpClient client, Guid sourceId, string sourceHash, Guid cutoutId)
    {
        var stack = await RevisionsAsync(client, sourceId);
        Assert.Equal(2, stack.Count);
        var original = stack.Single(x => x.Id == sourceId);
        Assert.Equal(sourceHash, original.ContentHash);
        Assert.False(original.IsCurrentRevision);
        var cut = stack.Single(x => x.Id == cutoutId);
        Assert.True(cut.IsCurrentRevision);
        Assert.Equal(sourceId, cut.ParentAssetId);
        Assert.Equal(2, cut.RevisionNumber);
        Assert.Equal("ComfyUI cut out", cut.RevisionEngine);
        Assert.Contains($"Cut out of v1 ({sourceHash[..12]})", cut.RevisionPrompt);
        Assert.Contains("birefnet.safetensors", cut.RevisionPrompt);
        Assert.Equal("image/png", cut.MimeType);
        Assert.Equal(original.DisplayName, cut.DisplayName);
    }

    private static async Task<List<AssetSummary>> RevisionsAsync(HttpClient client, Guid assetId)
        => (await client.GetFromJsonAsync<List<AssetSummary>>($"/api/assets/{assetId}/revisions", RenderFromBlockoutTests.WebJson))!;

    private static Task<HttpResponseMessage> PostCutoutAsync(HttpClient client, Guid assetId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/assets/{assetId}/cutout");
        request.Headers.Add("X-Storyboard-Studio", "1");
        return client.SendAsync(request);
    }

    private static async Task TurnOnAsync(HttpClient client, Uri endpoint)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/setup/generation")
        {
            Content = JsonContent.Create(new GenerationSetupChange(endpoint.ToString(), false, false, false, ComfyUiCutoutEnabled: true)),
        };
        request.Headers.Add("X-Storyboard-Studio", "1");
        var saved = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True((await saved.Content.ReadFromJsonAsync<GenerationSetupSummary>())!.ComfyUi.CutoutEnabled);
    }

    /// <summary>A loopback ComfyUI that knows the cut-out nodes and returns one picture.</summary>
    private sealed class CutoutComfy : IAsyncDisposable
    {
        private WebApplication? app;
        public Uri Endpoint { get; private set; } = null!;
        public List<string> Requests { get; } = [];
        public List<byte[]> Uploads { get; } = [];
        public List<string> Prompts { get; } = [];
        public string UploadedName { get; } = "framewright-cutout-source.png";
        public byte[] Output { get; set; } = CutoutPngs.Make(1, 1, colourType: 6);
        // While held, a submitted prompt stays in the queue and never finishes.
        public volatile bool Hold;
        private readonly HashSet<string> finished = [];
        private static readonly string[] Birefnet = ["birefnet.safetensors"];

        public static async Task<CutoutComfy> StartAsync(bool modelInstalled)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var fake = new CutoutComfy();
            var app = builder.Build();
            app.Use(async (context, next) =>
            {
                lock (fake.Requests) fake.Requests.Add($"{context.Request.Method} {context.Request.Path}");
                await next();
            });
            string[] known = ["LoadImage", "RemoveBackground", "InvertMask", "JoinImageWithAlpha", "SaveImage"];
            app.MapGet("/queue", () =>
            {
                lock (fake.finished)
                    return Results.Json(new { queue_running = Array.Empty<object>(), queue_pending = fake.Hold ? fake.pending.Select(id => new object[] { 0, id }).ToArray() : [] });
            });
            app.MapGet("/object_info/{node}", (string node) => node == "LoadBackgroundRemovalModel"
                ? Results.Json(new Dictionary<string, object> { [node] = new { input = new { required = new Dictionary<string, object> { ["bg_removal_name"] = new object[] { modelInstalled ? Birefnet : Array.Empty<string>(), new { } } } } } })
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
                var id = Guid.NewGuid().ToString();
                lock (fake.finished) { fake.Prompts.Add(body); fake.pending.Add(id); }
                return Results.Json(new { prompt_id = id });
            });
            app.MapGet("/history/{id}", (string id) =>
            {
                lock (fake.finished)
                {
                    if (fake.Hold) return Results.Json(new { });
                    fake.pending.Remove(id);
                    fake.finished.Add(id);
                }
                return Results.Json(new Dictionary<string, object>
                {
                    [id] = new
                    {
                        status = new { status_str = "success", completed = true },
                        outputs = new Dictionary<string, object> { ["6"] = new { images = new[] { new { filename = "cutout_00001_.png", subfolder = "framewright", type = "output" } } } },
                    },
                });
            });
            app.MapGet("/view", () => Results.Bytes(fake.Output, "image/png"));
            await app.StartAsync();
            fake.app = app;
            fake.Endpoint = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() + "/");
            return fake;
        }

        private readonly List<string> pending = [];

        public async ValueTask DisposeAsync()
        {
            if (app is null) return;
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}

/// <summary>Small, valid PNGs of a chosen colour type, so a test can say exactly
/// whether a picture can be seen through.</summary>
internal static class CutoutPngs
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    /// <param name="colourType">2 is RGB (opaque), 6 is RGBA.</param>
    public static byte[] Make(int width, int height, byte colourType, byte seed = 0)
    {
        var channels = colourType == 6 ? 4 : 3;
        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < width; x++)
            {
                raw.WriteByte((byte)(180 + seed)); raw.WriteByte(120); raw.WriteByte(60);
                // The left half is clear, the right half solid.
                if (channels == 4) raw.WriteByte((byte)(x < width / 2 ? 0 : 255));
            }
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(raw.ToArray());
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = colourType;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        stream.Write(body);
        var crc = 0xFFFFFFFFu;
        foreach (var b in body) crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        var check = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(check, crc ^ 0xFFFFFFFFu);
        stream.Write(check);
    }
}
