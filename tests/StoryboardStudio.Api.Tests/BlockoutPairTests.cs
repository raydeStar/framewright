using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using static StoryboardStudio.Api.Tests.RenderFromBlockoutTests;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// B08 video from two blockout frames: an end draft rendered to match a start
/// draft, and the pair that a video is prepared from. Through the real API, the
/// real GPT Image adapter, and the ordinary dispatch and import path; only the
/// provider end is a stand-in.
/// </summary>
public sealed class BlockoutPairTests
{
    private const string Gpt = "openai-gpt-image";
    private const string Codex = "codex-imagegen";
    private const string Comfy = "comfyui-fast-draft";
    private static readonly SceneCameraSummary Still = new(0, 0.15, 6, [0, 0.9, 0], 40);

    [Fact]
    public async Task AnEndRenderMatchesItsStartDraftFirstAndThePairBriefsTheMotionBetweenItsStills()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-blockout-pair", Guid.NewGuid().ToString("N"));
        var provider = new StandInProviders();
        try
        {
            Guid shotId;
            string pairsJson;
            using (var factory = Factory(dataRoot, provider))
            using (var client = factory.CreateClient())
            {
                var look = await AuthorityAsync(client, "Painterly look", "Style");
                var pilot = await AuthorityAsync(client, "Pilot", "Character");
                var studio = (await client.GetFromJsonAsync<StudioSnapshot>("/api/studio"))!;
                var shot = studio.Shots[0];
                shotId = shot.Id;
                var attached = await client.PutAsJsonAsync($"/api/shots/{shot.Id}", new UpdateShotRequest(
                    shot.UpdatedAt, shot.Title, shot.Description, shot.DurationFrames, shot.Camera, shot.Action,
                    [look], shot.Constraints));
                attached.EnsureSuccessStatusCode();
                var seconds = shot.DurationFrames / (double)studio.Project.FramesPerSecond;
                var png = SceneBlockingTests.PngHeader(studio.Project.DeliveryWidth, studio.Project.DeliveryHeight);

                // The start: the pilot stands on the left, the crate in the middle.
                var created = await client.PostAsJsonAsync("/api/scenes", new { name = "Crossing" });
                created.EnsureSuccessStatusCode();
                var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Crossing",
                    Still, new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4),
                    [
                        SceneBlockingTests.Instance("Hero", [-3, 0.875, 0], [0, 0, 0], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Neutral",
                            IdentityMode: "Exact character", CharacterReferenceId: pilot)),
                        SceneBlockingTests.Instance("Crate", [0, 0.4, -1], [0, 0, 0], new ScenePlaceholderSummary("Box", [0.8, 0.8, 0.8])),
                    ]));
                saved.EnsureSuccessStatusCode();
                var scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                shot = await ShotAsync(client, shotId);
                using var firstStill = await SceneBlockingTests.RenderStillAsync(client, sceneId, shotId, scene.Version, shot.Version, Still, seconds, png);
                Assert.Equal(HttpStatusCode.OK, firstStill.StatusCode);
                var startStill = (await firstStill.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
                shot = await ShotAsync(client, shotId);
                var stillCandidate = (await CandidatesAsync(factory, shotId)).Single(x => x.IsCurrent);
                using (var started = await RenderAsync(client, startStill.Id, shot.Version, Gpt))
                {
                    var manifest = (await started.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                    Assert.DoesNotContain(SceneBlockoutWording.EndToMatch, manifest.CreativeBrief, StringComparison.Ordinal);
                    Assert.Null((await ManifestJsonAsync(factory, manifest.Id))["sceneBlockout"]!["continuityAnchor"]);
                    await DispatchAsync(client, manifest, Gpt);
                }
                var start = (await CandidatesAsync(factory, shotId)).Single(x => x.IsCurrent);
                var startAsset = await AssetAsync(factory, start.AssetId!.Value);

                // A draft cannot be the end of its own still.
                var ownPlan = (await client.GetFromJsonAsync<SceneBlockoutRenderPlanSummary>($"/api/scene-stills/{startStill.Id}/render-plan", WebJson))!;
                Assert.Empty(ownPlan.StartDrafts!);

                // The end: the pilot has walked across to the right and turned.
                saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, "Crossing",
                    scene.Camera, scene.Environment,
                    scene.Instances.Select(x => x.Name == "Hero"
                        ? new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, [3, 0.875, 0], [0, Math.PI / 2, 0], x.Scale, x.Placeholder! with { Pose = "Walking" })
                        : new SaveSceneInstanceRequest(x.Id, x.AssetId, x.Name, x.Position, x.Rotation, x.Scale, x.Placeholder)).ToArray()));
                saved.EnsureSuccessStatusCode();
                scene = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                shot = await ShotAsync(client, shotId);
                using var lastStill = await SceneBlockingTests.RenderStillAsync(client, sceneId, shotId, scene.Version, shot.Version, Still, seconds, png, seconds);
                Assert.Equal(HttpStatusCode.OK, lastStill.StatusCode);
                var endStill = (await lastStill.Content.ReadFromJsonAsync<SceneShotBindingSummary>())!;
                shot = await ShotAsync(client, shotId);

                // The plan offers the start draft, and with it chosen every
                // engine lists the start frame first.
                var work = await CountWorkAsync(factory);
                var plan = (await client.GetFromJsonAsync<SceneBlockoutRenderPlanSummary>($"/api/scene-stills/{endStill.Id}/render-plan", WebJson))!;
                var offered = Assert.Single(plan.StartDrafts!);
                Assert.Equal((start.Id, start.Version, startStill.Id, start.AssetId!.Value), (offered.CandidateId, offered.Version, offered.BindingId, offered.AssetId));
                Assert.Null(plan.StartCandidateId);
                Assert.DoesNotContain(plan.Engines.SelectMany(x => x.References), x => x.Category == "Continuity");
                var matched = (await client.GetFromJsonAsync<SceneBlockoutRenderPlanSummary>($"/api/scene-stills/{endStill.Id}/render-plan?startCandidateId={start.Id}", WebJson))!;
                Assert.Equal(start.Id, matched.StartCandidateId);
                var comfy = matched.Engines.Single(x => x.AdapterId == Comfy);
                Assert.Equal(["Start frame", "Painterly look"], comfy.References.Where(x => x.WillBindVisually).Select(x => x.Name));
                Assert.False(comfy.References.Single(x => x.Name == "Pilot").WillBindVisually);
                var gpt = matched.Engines.Single(x => x.AdapterId == Gpt);
                Assert.Equal(["Start frame", "Painterly look", "Pilot"], gpt.References.Where(x => x.WillBindVisually).Select(x => x.Name));
                Assert.Equal(HttpStatusCode.BadRequest,
                    (await client.GetAsync($"/api/scene-stills/{startStill.Id}/render-plan?startCandidateId={start.Id}")).StatusCode);

                // Refused, and nothing is made: a draft this shot does not
                // have, a still that is not a blockout draft, and a draft from
                // the same still.
                Assert.Equal(HttpStatusCode.BadRequest, (await RenderAsync(client, endStill.Id, shot.Version, Gpt, Guid.NewGuid())).StatusCode);
                var otherShot = studio.Shots[1];
                using (var otherStill = await SceneBlockingTests.RenderStillAsync(client, sceneId, otherShot.Id, scene.Version, otherShot.Version, Still,
                    otherShot.DurationFrames / (double)studio.Project.FramesPerSecond, png))
                    Assert.Equal(HttpStatusCode.OK, otherStill.StatusCode);
                var otherDraft = (await CandidatesAsync(factory, otherShot.Id)).Single(x => x.IsCurrent);
                using (var elsewhere = await RenderAsync(client, endStill.Id, shot.Version, Gpt, otherDraft.Id))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);
                    Assert.Contains("draft of this shot", await elsewhere.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                work = await CountWorkAsync(factory);
                using (var notDraft = await RenderAsync(client, endStill.Id, shot.Version, Gpt, stillCandidate.Id))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, notDraft.StatusCode);
                    Assert.Contains("rendered from blockout", await notDraft.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                using (var sameStill = await RenderAsync(client, startStill.Id, shot.Version, Gpt, start.Id))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, sameStill.StatusCode);
                    Assert.Contains("same still", await sameStill.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
                Assert.Equal(work, await CountWorkAsync(factory));

                // The end packet freezes the start draft by asset and hash and
                // says what must carry over.
                using var ended = await RenderAsync(client, endStill.Id, shot.Version, Gpt, start.Id);
                Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
                var endManifest = (await ended.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                Assert.Contains(SceneBlockoutWording.EndToMatch, endManifest.CreativeBrief, StringComparison.Ordinal);
                Assert.Equal(endStill.StillAssetId, endManifest.CompositionAssetId);
                var anchor = (await ManifestJsonAsync(factory, endManifest.Id))["sceneBlockout"]!["continuityAnchor"]!;
                Assert.Equal((start.Id.ToString(), start.Version, startStill.Id.ToString(), startAsset.Id.ToString(), startAsset.ContentHash),
                    (anchor["candidateId"]!.GetValue<string>(), anchor["candidateVersion"]!.GetValue<int>(), anchor["startBindingId"]!.GetValue<string>(),
                     anchor["image"]!["id"]!.GetValue<string>(), anchor["image"]!["contentHash"]!.GetValue<string>()));
                // The plain render from the same still is a different packet.
                using (var plain = await RenderAsync(client, endStill.Id, shot.Version, Gpt))
                    Assert.NotEqual(endManifest.Id, (await plain.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!.Id);

                var preflight = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{endManifest.Id}/preflight?adapterId={Gpt}", WebJson))!;
                Assert.True(preflight.Ready);
                Assert.Equal(("Start frame", "Continuity", true), (preflight.References[0].Name, preflight.References[0].Category, preflight.References[0].WillBindVisually));
                Assert.Equal("Pass", preflight.Checks.Single(x => x.Title == "Start frame is the one it was prepared with").State);

                await DispatchAsync(client, endManifest, Gpt);
                var request = provider.GptRequests[^1];
                Assert.Contains(SceneBlockoutWording.EndToMatch, request, StringComparison.Ordinal);
                InOrder(request, "- IMAGE 1:", $"- IMAGE 2: Start frame (Continuity) v{start.Version}. {SceneBlockoutWording.ContinuityRole}",
                    "- IMAGE 3: Painterly look (Style) v1.", "- IMAGE 4: Pilot (Character) v1.");
                InOrder(request, "01-current-frame.png", $"02-continuity-start-frame-v{start.Version}.png", "03-style-painterly-look-v1.png", "04-character-pilot-v1.png");
                var end = (await CandidatesAsync(factory, shotId)).Single(x => x.IsCurrent);
                Assert.Equal(endManifest.Id, end.SourceManifestId);

                // The pair: reading it makes nothing, and its brief says who
                // moved and what the camera did.
                work = await CountWorkAsync(factory);
                var pair = Assert.Single((await client.GetFromJsonAsync<SceneBlockoutPairSummary[]>($"/api/shots/{shotId}/blockout-pairs", WebJson))!);
                Assert.Equal(work, await CountWorkAsync(factory));
                Assert.Equal((start.Id, startStill.Id, 0d, end.Id, endStill.Id, seconds),
                    (pair.StartCandidateId, pair.StartBindingId, pair.StartStillTime, pair.EndCandidateId, pair.EndBindingId, pair.EndStillTime));
                var brief = pair.MotionBrief;
                Assert.StartsWith(SceneBlockoutMotion.Opening, brief, StringComparison.Ordinal);
                Assert.Contains("Hero moves right across the frame, from the left third to the right third", brief, StringComparison.Ordinal);
                Assert.Contains("goes from neutral to walking", brief, StringComparison.Ordinal);
                var facings = new List<string>();
                foreach (var still in new[] { startStill.Id, endStill.Id })
                    facings.Add((await client.GetFromJsonAsync<SceneBlockingContractSummary>($"/api/scene-stills/{still}/blocking", WebJson))!
                        .Objects.Single(x => x.Name == "Hero").Facing!.ToLowerInvariant());
                Assert.NotEqual(facings[0], facings[1]);
                Assert.Contains($"turns from facing {facings[0]} to facing {facings[1]}", brief, StringComparison.Ordinal);
                Assert.Contains("The camera holds still. Everything else stays where it is.", brief, StringComparison.Ordinal);
                Assert.DoesNotContain("Crate", brief, StringComparison.Ordinal);
                Assert.EndsWith(SceneBlockoutMotion.Keep, brief, StringComparison.Ordinal);

                // The pair prepares a video through the ordinary path.
                shot = await ShotAsync(client, shotId);
                using var video = await client.PostAsJsonAsync($"/api/shots/{shotId}/video-manifests/prepare",
                    new PrepareVideoManifestRequest(shot.Version, brief, true, start.Id, end.Id));
                Assert.Equal(HttpStatusCode.OK, video.StatusCode);
                var videoManifest = (await video.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                Assert.Equal(GenerationPurpose.Video, videoManifest.Purpose);
                Assert.Equal((start.AssetId, end.AssetId), (videoManifest.CompositionAssetId, videoManifest.LastFrameAssetId));

                // Codex ImageGen is handed the start draft first as well.
                using (var codexEnd = await RenderAsync(client, endStill.Id, shot.Version, Codex, start.Id))
                    await DispatchAsync(client, (await codexEnd.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!, Codex);
                var codexInput = provider.CodexInputs[^1];
                Assert.Contains(SceneBlockoutWording.EndToMatch, codexInput, StringComparison.Ordinal);
                InOrder(codexInput, $"- IMAGE 2: Start frame (Continuity) v{start.Version}. {SceneBlockoutWording.ContinuityRole}",
                    "- IMAGE 3: Painterly look (Style) v1.", "- IMAGE 4: Pilot (Character) v1.");
                pairsJson = await client.GetStringAsync($"/api/shots/{shotId}/blockout-pairs");
                var both = JsonSerializer.Deserialize<SceneBlockoutPairSummary[]>(pairsJson, WebJson)!;
                Assert.Equal(2, both.Length);
                Assert.All(both, item => Assert.Equal((start.Id, brief), (item.StartCandidateId, item.MotionBrief)));
                Assert.Equal(end.Id, both[1].EndCandidateId);

                // A start picture changed after the end was frozen is caught
                // before any provider is called.
                shot = await ShotAsync(client, shotId);
                using (var codex = await RenderAsync(client, endStill.Id, shot.Version, Codex, start.Id))
                {
                    var codexManifest = (await codex.Content.ReadFromJsonAsync<GenerationManifestSummary>(WebJson))!;
                    await TamperAsync(factory, startAsset.Id, "0000000000000000000000000000000000000000000000000000000000000000");
                    var blocked = (await client.GetFromJsonAsync<GenerationPreflightSummary>($"/api/manifests/{codexManifest.Id}/preflight?adapterId={Codex}", WebJson))!;
                    Assert.False(blocked.Ready);
                    Assert.Equal("Block", blocked.Checks.Single(x => x.Title == "Start frame is the one it was prepared with").State);
                    var codexCalls = provider.CodexInputs.Count;
                    using var refused = await client.PostAsJsonAsync($"/api/manifests/{codexManifest.Id}/dispatch", new DispatchManifestRequest(codexManifest.ManifestHash, Codex));
                    if (refused.StatusCode == HttpStatusCode.Accepted)
                        Assert.Equal(JobState.Failed, (await WaitAsync(client, (await refused.Content.ReadFromJsonAsync<JobSummary>(WebJson))!.Id)).State);
                    Assert.Equal(codexCalls, provider.CodexInputs.Count);
                    await TamperAsync(factory, startAsset.Id, startAsset.ContentHash);
                }
            }

            // After a restart the pairs and their briefs are the same.
            using (var restarted = Factory(dataRoot, provider))
            using (var client = restarted.CreateClient())
                Assert.Equal(pairsJson, await client.GetStringAsync($"/api/shots/{shotId}/blockout-pairs"));
        }
        finally { if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true); }
    }

    [Fact]
    public void AFigureTurningOnAPivotWithinOneSavedSceneIsSaidToMove()
    {
        // Both stills come from one saved scene, so only their times differ.
        // Read where each still shows the figure, it walks and turns; read as
        // saved, it would be a held shot.
        var crate = Placed("Crate", [0, 0.4, -1], 0.5, 0.55, 0.2);
        var saved = Placed("Walker", [3, 0.875, -0.6], 0.77, 0.55, 0.41, "Walking", "Profile left");
        var walker = saved with { Instance = saved.Instance with { Rotation = [0, -Math.PI / 2, 0], Motion = new SceneRigidMotionSummary([0, 0, 4], "Y", 0, 0.55, 3, false) } };
        var later = walker with { Framed = walker.Framed with { CentreAcross = 0.5, Facing = "Three-quarter left" } };
        var (start, end) = (Frame(Still, walker, crate), Frame(Still, later, crate));
        Assert.Equal(SceneBlockoutMotion.NothingMoves, SceneBlockoutMotion.Brief(start, end));

        var brief = SceneBlockoutMotion.Brief(
            SceneBlockoutMotion.At(start.Contract, start.Scene, start.Camera, 0),
            SceneBlockoutMotion.At(end.Contract, end.Scene, end.Camera, 4));
        Assert.Equal(
            "One continuous take from the start frame to the end frame. Walker moves left across the frame, from the right third to the centre, and turns from facing profile left to facing three-quarter left. "
            + "The camera holds still. Everything else stays where it is. " + SceneBlockoutMotion.Keep, brief);
    }

    [Fact]
    public void AFigureCrossingTheFrameIsTheOnlyMotionNamed()
    {
        var crate = Placed("Crate", [0, 0.4, -1], 0.5, 0.55, 0.2);
        var brief = SceneBlockoutMotion.Brief(
            Frame(Still, Placed("Hero", [-3, 0.875, 0], 0.2, 0.5, 0.5, "Neutral", "Front"), crate),
            Frame(Still, Placed("Hero", [3, 0.875, 0], 0.8, 0.5, 0.5, "Walking", "Front"), crate));
        Assert.Equal(
            "One continuous take from the start frame to the end frame. Hero moves right across the frame, from the left third to the right third, and goes from neutral to walking. "
            + "The camera holds still. Everything else stays where it is. " + SceneBlockoutMotion.Keep, brief);
    }

    [Fact]
    public void ACameraTruckMovesNoSubject()
    {
        // The whole camera slides a metre to its right; the frame slides left
        // over subjects that never moved.
        var truck = Still with { Target = [1, 0.9, 0] };
        var brief = SceneBlockoutMotion.Brief(
            Frame(Still, Placed("Hero", [0, 0.875, 0], 0.5, 0.5, 0.5, "Neutral", "Front")),
            Frame(truck, Placed("Hero", [0, 0.875, 0], 0.4, 0.5, 0.5, "Neutral", "Front")));
        Assert.Equal($"{SceneBlockoutMotion.Opening} The camera trucks right. Everything else stays where it is. {SceneBlockoutMotion.Keep}", brief);
    }

    [Fact]
    public void APushInIsTheCameraNotTheSubjectComingCloser()
    {
        var brief = SceneBlockoutMotion.Brief(
            Frame(Still, Placed("Hero", [0, 0.875, 0], 0.5, 0.5, 0.4, "Neutral", "Front")),
            Frame(Still with { Distance = 3.5 }, Placed("Hero", [0, 0.875, 0], 0.5, 0.5, 0.7, "Neutral", "Front")));
        Assert.Equal($"{SceneBlockoutMotion.Opening} The camera pushes in. Everything else stays where it is. {SceneBlockoutMotion.Keep}", brief);
    }

    [Fact]
    public void TwoMatchingFramesAreAHeldShot()
    {
        var hero = Placed("Hero", [0, 0.875, 0], 0.5, 0.5, 0.5, "Neutral", "Front");
        Assert.Equal(SceneBlockoutMotion.NothingMoves, SceneBlockoutMotion.Brief(Frame(Still, hero), Frame(Still, hero)));
    }

    [Theory]
    [InlineData("pan", "pans right")]
    [InlineData("tilt", "tilts up")]
    [InlineData("arc", "arcs right around its subject")]
    [InlineData("crane", "cranes up, looking down more steeply")]
    [InlineData("zoom", "zooms in")]
    [InlineData("boom", "booms up")]
    public void EachCameraMoveHasItsOwnWords(string move, string words)
    {
        // A pan or tilt turns in place: the orbit's target moves around a
        // camera that stays put.
        var position = new[] { 0d, 0.9 + 6 * Math.Sin(0.15), 6 * Math.Cos(0.15) };
        var turned = move switch
        {
            // Turning the orbit's yaw the other way looks to the right.
            "pan" => Turned(position, -20 * Math.PI / 180, 0.15, 6),
            "tilt" => Turned(position, 0, 0.15 - 10 * Math.PI / 180, 6),
            "arc" => Still with { Yaw = 20 * Math.PI / 180 },
            "crane" => Still with { Pitch = 0.5 },
            "zoom" => Still with { FieldOfView = 30 },
            "boom" => Still with { Target = [0, 1.9, 0] },
            _ => throw new ArgumentOutOfRangeException(nameof(move)),
        };
        Assert.Equal([words], SceneBlockoutMotion.CameraWords(Still, turned));
    }

    [Fact]
    public void SubjectsLeavingAndEnteringAreNamed()
    {
        var hero = Placed("Hero", [0, 0.875, 0], 0.5, 0.5, 0.5, "Neutral", "Front");
        var crate = Placed("Crate", [2, 0.4, 0], 0.85, 0.6, 0.2);
        var start = Frame(Still, hero);
        // The crate is in the scene but out of shot at the start.
        start = start with { Scene = start.Scene with { Instances = [.. start.Scene.Instances, crate.Instance] } };
        var end = Frame(Still, crate);
        end = end with { Scene = end.Scene with { Instances = [.. end.Scene.Instances, hero.Instance] } };
        var brief = SceneBlockoutMotion.Brief(start, end);
        Assert.Contains("Hero is out of frame by the end. Crate comes into frame and ends in the right third. The camera holds still.", brief, StringComparison.Ordinal);
    }

    // A camera at this position, turned to look along the given heading and pitch.
    private static SceneCameraSummary Turned(double[] position, double yaw, double pitch, double distance) => new(yaw, pitch, distance,
        [position[0] - distance * Math.Cos(pitch) * Math.Sin(yaw), position[1] - distance * Math.Sin(pitch), position[2] - distance * Math.Cos(pitch) * Math.Cos(yaw)],
        Still.FieldOfView);

    private sealed record Subject(SceneInstanceSummary Instance, SceneBlockingObjectSummary Framed);

    private static readonly Dictionary<string, Guid> Ids = [];

    private static Subject Placed(string name, double[] position, double across, double down, double height, string? pose = null, string? facing = null)
    {
        lock (Ids) if (!Ids.ContainsKey(name)) Ids[name] = Guid.NewGuid();
        var id = Ids[name];
        var placeholder = pose is null ? new ScenePlaceholderSummary("Box", [0.8, 0.8, 0.8]) : new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], pose);
        return new Subject(
            new SceneInstanceSummary(id, null, name, position, [0, 0, 0], [1, 1, 1], name, 0, null, true, false, [1, 1, 1], placeholder),
            new SceneBlockingObjectSummary(id, name, pose is null ? "Box" : "Person", across, down, height / 2, height, [], pose, facing));
    }

    private static SceneBlockoutMotion.Still Frame(SceneCameraSummary camera, params Subject[] subjects) => new(
        new SceneBlockingContractSummary(Guid.Empty, Guid.Empty, "Scene", 1, "SH", "hash", [.. subjects.Select(x => x.Framed)], [], [], "contract"),
        new SceneSummary(Guid.Empty, "Scene", 1, camera, new SceneEnvironmentSummary(1, 0, 0, 1), [.. subjects.Select(x => x.Instance)], DateTimeOffset.UnixEpoch),
        camera);

    private static async Task DispatchAsync(HttpClient client, GenerationManifestSummary manifest, string adapterId)
    {
        using var dispatched = await client.PostAsJsonAsync($"/api/manifests/{manifest.Id}/dispatch", new DispatchManifestRequest(manifest.ManifestHash, adapterId));
        Assert.Equal(HttpStatusCode.Accepted, dispatched.StatusCode);
        Assert.Equal(JobState.Completed, (await WaitAsync(client, (await dispatched.Content.ReadFromJsonAsync<JobSummary>(WebJson))!.Id)).State);
    }

    private static async Task<AssetRecord> AssetAsync(StudioApiFactory factory, Guid assetId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == assetId);
    }

    private static async Task TamperAsync(StudioApiFactory factory, Guid assetId, string contentHash)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var asset = await db.Assets.IgnoreQueryFilters().SingleAsync(x => x.Id == assetId);
        asset.ContentHash = contentHash;
        await db.SaveChangesAsync();
    }
}
