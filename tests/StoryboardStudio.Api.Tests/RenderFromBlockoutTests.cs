using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// B03 Render from blockout, through the real API, the real GPT Image and
/// Codex ImageGen adapters, and the ordinary dispatch and import path. Only the
/// provider ends are stand-ins: a fake HTTP handler for GPT Image and a fake
/// Codex process. Nothing leaves the test host.
/// </summary>
public sealed class RenderFromBlockoutTests
{
    private static readonly byte[] PixelPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
    internal static readonly JsonSerializerOptions WebJson = CreateWebJson();
    private const string Gpt = "openai-gpt-image";
    private const string Codex = "codex-imagegen";
    private const string Comfy = "comfyui-fast-draft";

    [Fact]
    public async Task ABlockoutRenderFreezesTheStillItsContractAndItsCastForTheChosenEngineAndAddsADraft()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-render-from-blockout", Guid.NewGuid().ToString("N"));
        var provider = new StandInProviders();
        try
        {
            Guid bindingId, shotId, gptManifestId, gptCandidateId;
            string planJson;
            using (var factory = Factory(dataRoot, provider))
            using (var client = factory.CreateClient())
            {
                // An approved look on the shot, and three cast authorities in the scene.
                var look = await AuthorityAsync(client, "Painterly look", "Style");
                var harbour = await AuthorityAsync(client, "Harbour town", "Location");
                var pilot = await AuthorityAsync(client, "Pilot", "Character");
                var jacket = await AuthorityAsync(client, "Flight jacket", "Wardrobe");
                var navigator = await AuthorityAsync(client, "Navigator", "Character");
                var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
                var shot = studio.Shots[0];
                shotId = shot.Id;
                var attached = await client.PutAsJsonAsync($"/api/shots/{shot.Id}", new UpdateShotRequest(
                    shot.UpdatedAt, shot.Title, shot.Description, shot.DurationFrames, shot.Camera, shot.Action,
                    [.. shot.ReferenceIds, look, harbour], shot.Constraints));
                attached.EnsureSuccessStatusCode();
                shot = (await attached.Content.ReadFromJsonAsync<ShotSummary>())!;

                var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Blockout" });
                created.EnsureSuccessStatusCode();
                var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Blockout",
                    new SceneCameraSummary(0.4, 0.3, 8, [0, 1, 0], 38), new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4),
                    [
                        SceneBlockingTests.Instance("Hero", [0, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Pointing",
                            IdentityMode: "Exact character", CharacterReferenceId: pilot, WardrobeReferenceId: jacket)),
                        SceneBlockingTests.Instance("Second", [1.4, 0.875, 0], [0, -Math.PI / 2, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Walking",
                            IdentityMode: "Exact character", CharacterReferenceId: navigator)),
                        SceneBlockingTests.Instance("Crate", [-1.2, 0.4, 0.5], [0, 0.3, 0], new ScenePlaceholderSummary("Box", [0.8, 0.8, 0.8])),
                    ]));
                saved.EnsureSuccessStatusCode();
                var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                using var still = await SceneBlockingTests.RenderStillAsync(client, sceneId, shot.Id, scene.Version, shot.Version,
                    new SceneCameraSummary(0, 0.15, 6, [0, 0.9, 0], 40), shot.DurationFrames / (double)studio.Project.FramesPerSecond,
                    SceneBlockingTests.PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight));
                Assert.Equal(HttpStatusCode.OK, still.StatusCode);
                var binding = (await still.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
                bindingId = binding.Id;
                var contract = (await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{bindingId}/blocking", WebJson))!;
                shot = await ShotAsync(client, shotId);
                string[] expectedOrder = [.. new[] { pilot, jacket, navigator }.Concat(shot.ReferenceIds).Distinct(StringComparer.OrdinalIgnoreCase)];

                // The plan says what each engine would get, and prepares nothing.
                var work = await CountWorkAsync(factory);
                planJson = await client.GetStringAsync($"/api/scene-stills/{bindingId}/render-plan");
                Assert.Equal(work, await CountWorkAsync(factory));
                var plan = JsonSerializer.Deserialize<SceneBlockoutRenderPlanSummary>(planJson, WebJson)!;
                Assert.Equal((binding.SceneVersion, (int?)binding.SceneVersion), (plan.SceneVersion, plan.CurrentSceneVersion));
                Assert.Equal([Comfy, Gpt, Codex], plan.Engines.Select(x => x.AdapterId));
                var comfy = plan.Engines[0];
                Assert.False(comfy.CanDispatch);
                Assert.Contains("turned off", comfy.Detail, StringComparison.Ordinal);
                Assert.Equal(2, comfy.MaxReferenceImages);
                Assert.Equal(["Painterly look", "Pilot"], comfy.References.Where(x => x.WillBindVisually).Select(x => x.Name));
                // Overflow travels as text and says so; nothing is dropped.
                Assert.Equal(expectedOrder.Length, comfy.References.Length);
                Assert.All(comfy.References.Where(x => x.HasApprovedImage && !x.WillBindVisually),
                    x => Assert.Equal("Text canon travels; all 2 visual reference slots are already assigned.", x.Detail));
                var gpt = plan.Engines[1];
                Assert.True(gpt.CanDispatch);
                Assert.Equal(8, gpt.MaxReferenceImages);
                Assert.Equal(["Painterly look", "Pilot", "Navigator", "Flight jacket", "Harbour town"],
                    gpt.References.Where(x => x.WillBindVisually).Select(x => x.Name));

                // A stale shot version is refused and creates nothing; so is an
                // engine the blockout does not offer.
                Assert.Equal(HttpStatusCode.Conflict, (await RenderAsync(client, bindingId, shot.Version + 1, Gpt)).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await RenderAsync(client, bindingId, shot.Version, "local-proof")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await RenderAsync(client, Guid.NewGuid(), shot.Version, Gpt)).StatusCode);
                Assert.Equal(work, await CountWorkAsync(factory));

                // GPT Image: one frozen packet from the still.
                using var gptResponse = await RenderAsync(client, bindingId, shot.Version, Gpt);
                Assert.Equal(HttpStatusCode.OK, gptResponse.StatusCode);
                var gptManifest = (await gptResponse.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                gptManifestId = gptManifest.Id;
                Assert.Equal((binding.StillAssetId, GenerationRoute.PrecisionDraft, GenerationPurpose.Draft, ManifestState.Prepared),
                    (gptManifest.CompositionAssetId!.Value, gptManifest.Route, gptManifest.Purpose, gptManifest.State));
                Assert.Equal(expectedOrder, gptManifest.Authorities.Select(x => x.Id));
                Assert.Equal(Enumerable.Range(0, expectedOrder.Length), gptManifest.Authorities.Select(x => x.SourceOrder));
                Assert.Contains("\n\n" + contract.Contract + "\n\nAPPROVED AUTHORITY SPECS:\n", gptManifest.CreativeBrief, StringComparison.Ordinal);
                Assert.Equal(1, Occurrences(gptManifest.CreativeBrief, "BLOCKING OBJECT CONTRACT:"));
                // The world rules and the shot's own constraints travel as in any other draft.
                Assert.StartsWith("PROJECT WORLD SETTINGS", gptManifest.CreativeBrief, StringComparison.Ordinal);
                Assert.NotEmpty(shot.Constraints);
                Assert.Equal(shot.Constraints, gptManifest.Constraints);
                var frozen = await ManifestJsonAsync(factory, gptManifestId);
                var lineage = frozen["sceneBlockout"]!;
                Assert.Equal((bindingId.ToString(), binding.SnapshotHash, binding.SceneId.ToString(), binding.SceneVersion, binding.StillAssetId.ToString(), Gpt),
                    (lineage["bindingId"]!.GetValue<string>(), lineage["snapshotHash"]!.GetValue<string>(), lineage["sceneId"]!.GetValue<string>(),
                     lineage["sceneVersion"]!.GetValue<int>(), lineage["stillAssetId"]!.GetValue<string>(), lineage["adapterId"]!.GetValue<string>()));
                Assert.Equal([pilot, jacket, navigator], lineage["castReferenceIds"]!.AsArray().Select(x => x!.GetValue<string>()));
                Assert.False(frozen["isCurrentFrameEdit"]!.GetValue<bool>());
                Assert.Null(frozen["sketch"]);
                Assert.Empty(frozen["sceneObjects"]!.AsArray());
                Assert.Empty(frozen["referencePlacements"]!.AsArray());

                // Identical inputs resolve to the same packet; another engine on
                // the same still is its own packet.
                using var again = await RenderAsync(client, bindingId, shot.Version, Gpt);
                Assert.Equal(gptManifestId, (await again.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!.Id);
                using var codexEarly = await RenderAsync(client, bindingId, shot.Version, Codex);
                var codexEarlyManifest = (await codexEarly.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                Assert.NotEqual(gptManifestId, codexEarlyManifest.Id);
                Assert.NotEqual(gptManifest.ManifestHash, codexEarlyManifest.ManifestHash);
                Assert.Equal(work.Manifests + 2, (await CountWorkAsync(factory)).Manifests);

                // The packet goes only to the engine it was frozen for.
                var wrongEngine = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{gptManifestId}/preflight?adapterId={Codex}", WebJson))!;
                Assert.False(wrongEngine.Ready);
                Assert.Equal("Block", wrongEngine.Checks.Single(x => x.Title == "Prepared for this engine").State);
                var rightEngine = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{gptManifestId}/preflight?adapterId={Gpt}", WebJson))!;
                Assert.True(rightEngine.Ready);
                Assert.True(rightEngine.HasComposition);
                Assert.Equal(gpt.References.Select(x => (x.Id, x.WillBindVisually)), rightEngine.References.Select(x => (x.Id, x.WillBindVisually)));
                using var misrouted = await client.PostAsJsonAsync($"/api/manifests/{gptManifestId}/dispatch", new DispatchManifestRequest(gptManifest.ManifestHash, Codex));
                Assert.Equal(HttpStatusCode.BadRequest, misrouted.StatusCode);
                Assert.Equal(work.Jobs, (await CountWorkAsync(factory)).Jobs);

                var history = await CandidatesAsync(factory, shotId);
                var bindingRow = await BindingAsync(factory, bindingId);
                using var dispatched = await client.PostAsJsonAsync($"/api/manifests/{gptManifestId}/dispatch", new DispatchManifestRequest(gptManifest.ManifestHash, Gpt));
                Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
                var job = await WaitAsync(client, (await dispatched.Content.ReadFromJsonAsync<JobSummary>(WebJson))!.Id);
                Assert.Equal(JobState.Completed, job.State);

                // The prompt says the picture is a blocking guide, and the images
                // follow it in the order the map names them.
                var request = Assert.Single(provider.GptRequests);
                Assert.Contains(SceneBlockoutWording.ImageOne, request, StringComparison.Ordinal);
                Assert.Contains(SceneBlockoutWording.Composition, request, StringComparison.Ordinal);
                Assert.DoesNotContain("CURRENT VISUAL BASE", request, StringComparison.Ordinal);
                Assert.DoesNotContain("ROUGH BLOCKING GUIDE", request, StringComparison.Ordinal);
                Assert.Contains(contract.Contract, request, StringComparison.Ordinal);
                InOrder(request, "- IMAGE 2: Painterly look (Style) v1.", "- IMAGE 3: Pilot (Character) v1.", "- IMAGE 4: Navigator (Character) v1.",
                    "- IMAGE 5: Flight jacket (Wardrobe) v1.", "- IMAGE 6: Harbour town (Location) v1.");
                InOrder(request, "01-current-frame.png", "02-style-painterly-look-v1.png", "03-character-pilot-v1.png", "04-character-navigator-v1.png",
                    "05-wardrobe-flight-jacket-v1.png", "06-location-harbour-town-v1.png");

                // A new unratified draft; the still, its binding, and every
                // earlier candidate are untouched history.
                var after = await CandidatesAsync(factory, shotId);
                var draft = Assert.Single(after, x => !history.Any(earlier => earlier.Id == x.Id));
                gptCandidateId = draft.Id;
                Assert.Equal((gptManifestId, true, "Working", "Draft"), (draft.SourceManifestId!.Value, draft.IsCurrent, draft.Approval, draft.Stage));
                Assert.Equal(job.OutputAssetId, draft.AssetId);
                foreach (var earlier in history)
                {
                    var now = after.Single(x => x.Id == earlier.Id);
                    Assert.Equal((earlier.AssetId, earlier.Approval, earlier.Version, earlier.SourceManifestId), (now.AssetId, now.Approval, now.Version, now.SourceManifestId));
                }
                var bindingNow = await BindingAsync(factory, bindingId);
                Assert.Equal((bindingRow.SnapshotHash, bindingRow.StillAssetId, bindingRow.SnapshotJson), (bindingNow.SnapshotHash, bindingNow.StillAssetId, bindingNow.SnapshotJson));

                // A duplicate delivery of the finished job imports nothing again.
                using (var scope = factory.Services.CreateScope())
                    await scope.ServiceProvider.GetRequiredService<GenerationOrchestrator>().RunAsync(job.Id, CancellationToken.None);
                Assert.Equal(after.Count, (await CandidatesAsync(factory, shotId)).Count);
                Assert.Single(provider.GptRequests);

                // The draft moved the shot on, so the Codex packet frozen
                // beforehand is stale; the still is not, and makes a fresh one.
                var codexStale = await client.PostAsJsonAsync($"/api/manifests/{codexEarlyManifest.Id}/dispatch", new DispatchManifestRequest(codexEarlyManifest.ManifestHash, Codex));
                Assert.Equal(HttpStatusCode.Conflict, codexStale.StatusCode);
                shot = await ShotAsync(client, shotId);
                using var codexResponse = await RenderAsync(client, bindingId, shot.Version, Codex);
                Assert.Equal(HttpStatusCode.OK, codexResponse.StatusCode);
                var codexManifest = (await codexResponse.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                Assert.Equal(binding.StillAssetId, codexManifest.CompositionAssetId);
                Assert.Contains(contract.Contract, codexManifest.CreativeBrief, StringComparison.Ordinal);
                using var codexDispatched = await client.PostAsJsonAsync($"/api/manifests/{codexManifest.Id}/dispatch", new DispatchManifestRequest(codexManifest.ManifestHash, Codex));
                Assert.Equal(HttpStatusCode.Accepted, codexDispatched.StatusCode);
                Assert.Equal(JobState.Completed, (await WaitAsync(client, (await codexDispatched.Content.ReadFromJsonAsync<JobSummary>(WebJson))!.Id)).State);
                var codexInput = Assert.Single(provider.CodexInputs);
                Assert.Contains(SceneBlockoutWording.CodexIntroduction, codexInput, StringComparison.Ordinal);
                Assert.Contains(SceneBlockoutWording.ImageOne, codexInput, StringComparison.Ordinal);
                Assert.Contains("the blocking guide's camera and layout, with no stand-in left,", codexInput, StringComparison.Ordinal);
                Assert.Contains(SceneBlockoutWording.Composition, codexInput, StringComparison.Ordinal);
                Assert.DoesNotContain("current visual base", codexInput, StringComparison.OrdinalIgnoreCase);
                InOrder(codexInput, "- IMAGE 2: Painterly look (Style) v1.", "- IMAGE 3: Pilot (Character) v1.", "- IMAGE 4: Navigator (Character) v1.");
                Assert.Equal(after.Count + 1, (await CandidatesAsync(factory, shotId)).Count);

                // A scene saved after the still is reported; the still keeps
                // its own snapshot.
                var resaved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, "Blockout",
                    scene.Camera, scene.Environment,
                    scene.Instances.Select(x => new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name,
                        x.Name == "Hero" ? [2.5, 0.875, 0] : x.Position, x.Rotation, x.Scale, x.Placeholder)).ToArray()));
                resaved.EnsureSuccessStatusCode();
                var stalePlan = (await client.GetFromJsonAsync<SceneBlockoutRenderPlanSummary>($"/api/scene-stills/{bindingId}/render-plan", WebJson))!;
                Assert.Equal(binding.SceneVersion, stalePlan.SceneVersion);
                Assert.True(stalePlan.CurrentSceneVersion > stalePlan.SceneVersion);
                Assert.Equal(contract.Contract, (await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{bindingId}/blocking", WebJson))!.Contract);
            }

            // After a restart the draft, its packet, and the plan are still there.
            using (var restarted = Factory(dataRoot, provider))
            using (var client = restarted.CreateClient())
            {
                var candidates = await CandidatesAsync(restarted, shotId);
                Assert.Equal(gptManifestId, candidates.Single(x => x.Id == gptCandidateId).SourceManifestId);
                Assert.NotNull((await ManifestJsonAsync(restarted, gptManifestId))["sceneBlockout"]);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/scene-stills/{bindingId}/render-plan")).StatusCode);

                // Another project's still is not this project's to render.
                var other = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest(
                    "Other production", "Isolation", "OT-01", "Other sequence", 24, "2.39:1", 2304, 960));
                other.EnsureSuccessStatusCode();
                var otherId = (await other.Content.ReadFromJsonAsync<ProjectSummary>())!.Id;
                (await client.PostAsync($"/api/projects/{otherId}/activate", null)).EnsureSuccessStatusCode();
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/scene-stills/{bindingId}/render-plan")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await RenderAsync(client, bindingId, 1, Gpt)).StatusCode);
            }
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    internal static StudioApiFactory Factory(string dataRoot, StandInProviders provider) => new(dataRoot, deleteDataRoot: false,
        configureServices: services =>
        {
            services.RemoveAll<IProviderCredentialStore>();
            services.AddSingleton<IProviderCredentialStore>(new TestOnlyCredentials());
            services.AddHttpClient("openai-generation").ConfigurePrimaryHttpMessageHandler(() => new StandInHandler(provider.AnswerGptAsync));
            services.RemoveAll<ICodexRuntime>();
            services.AddSingleton<ICodexRuntime>(provider);
        },
        settings: new Dictionary<string, string?>
        {
            ["Integrations:OpenAI:AllowCustomEndpoint"] = "true",
            ["Integrations:OpenAI:ImageEditEndpoint"] = "https://gpt-image.stand-in.test/v1/images/edits",
            ["Integrations:Codex:NonInteractiveImageEnabled"] = "true",
        });

    internal static Task<HttpResponseMessage> RenderAsync(HttpClient client, Guid bindingId, int shotVersion, string adapterId, Guid? startCandidateId = null)
        => client.PostAsJsonAsync($"/api/scene-stills/{bindingId}/render-from-blockout", new RenderFromBlockoutRequest(shotVersion, adapterId, startCandidateId));

    internal static async Task<ShotSummary> ShotAsync(HttpClient client, Guid shotId)
        => (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!.Shots.Single(x => x.Id == shotId);

    internal static async Task<string> AuthorityAsync(HttpClient client, string name, string category)
    {
        var image = await AssetUploads.ImageAsync(client, $"{name}.png");
        var response = await client.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
            name, category, $"{name}, as approved.", $"Keep {name} consistent.", "#8ea6cc", image.Id));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
    }

    internal static async Task<JobSummary> WaitAsync(HttpClient client, Guid jobId)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            var job = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio", WebJson))!.Jobs.Single(item => item.Id == jobId);
            if (job.State is JobState.Completed or JobState.Failed or JobState.Cancelled || DateTimeOffset.UtcNow > deadline) return job;
            await Task.Delay(100);
        }
    }

    internal static async Task<(int Jobs, int Manifests, int Candidates)> CountWorkAsync(StudioApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        return (await db.Jobs.IgnoreQueryFilters().CountAsync(), await db.GenerationManifests.IgnoreQueryFilters().CountAsync(),
            await db.CandidateVersions.IgnoreQueryFilters().CountAsync());
    }

    internal static async Task<List<CandidateVersionRecord>> CandidatesAsync(StudioApiFactory factory, Guid shotId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().CandidateVersions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.ShotId == shotId).ToListAsync();
    }

    private static async Task<SceneShotBindingRecord> BindingAsync(StudioApiFactory factory, Guid bindingId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().SceneShotBindings.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(x => x.Id == bindingId);
    }

    internal static async Task<JsonNode> ManifestJsonAsync(StudioApiFactory factory, Guid manifestId)
    {
        using var scope = factory.Services.CreateScope();
        var manifest = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().GenerationManifests.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(x => x.Id == manifestId);
        return JsonNode.Parse(manifest.ManifestJson)!;
    }

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal)) count++;
        return count;
    }

    internal static void InOrder(string text, params string[] values)
    {
        var at = -1;
        foreach (var value in values)
        {
            var next = text.IndexOf(value, at + 1, StringComparison.Ordinal);
            Assert.True(next > at, $"Expected '{value}' after position {at}.");
            at = next;
        }
    }

    private static JsonSerializerOptions CreateWebJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        return options;
    }

    /// <summary>The provider ends of GPT Image and Codex ImageGen; they record what they were sent.</summary>
    internal sealed class StandInProviders : ICodexRuntime
    {
        private int answers;
        public List<string> GptRequests { get; } = [];
        public List<string> CodexInputs { get; } = [];

        public async Task<HttpResponseMessage> AnswerGptAsync(HttpRequestMessage request)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync();
            lock (GptRequests) GptRequests.Add(body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"data":[{"b64_json":"{{Convert.ToBase64String(UniquePng())}}"}]}""", Encoding.UTF8, "application/json")
            };
        }

        public CodexRuntimeStatus Inspect() => new(true, true, "Logged in using ChatGPT");

        public async Task<CodexProcessResult> RunAsync(IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout,
            CancellationToken cancellationToken, string? standardInput = null)
        {
            lock (CodexInputs) CodexInputs.Add(standardInput ?? string.Empty);
            await File.WriteAllBytesAsync(Path.Combine(workingDirectory, "framewright-result.png"), UniquePng(), cancellationToken);
            return new CodexProcessResult(true, 0, "Image written", "");
        }

        // Each answer is its own content, so each draft is its own asset.
        private byte[] UniquePng() => [.. PixelPng, .. BitConverter.GetBytes(Interlocked.Increment(ref answers))];
    }

    private sealed class StandInHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    private sealed class TestOnlyCredentials : IProviderCredentialStore
    {
        public string? GetOpenAiApiKey() => "sk-render-from-blockout-test-only";
        public CredentialStatus GetOpenAiStatus() => new(true, "Test", false, "Test only");
        public void SaveOpenAiApiKey(string apiKey) { }
        public void DeleteOpenAiApiKey() { }
    }
}
