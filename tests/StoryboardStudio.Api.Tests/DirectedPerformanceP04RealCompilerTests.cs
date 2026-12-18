using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// Runs only when a workstation names a real compiler, Blender and a cleared
/// library; everywhere else it is reported as skipped, never as passed.
/// </summary>
public sealed class RealMotionCompilerFactAttribute : FactAttribute
{
    public static readonly string[] Variables =
    [
        "FRAMEWRIGHT_P04_RAC_EXECUTABLE", "FRAMEWRIGHT_P04_RAC_CHECKOUT", "FRAMEWRIGHT_P04_BLENDER",
        "FRAMEWRIGHT_P04_LIBRARY", "FRAMEWRIGHT_P04_LICENSE",
    ];

    public RealMotionCompilerFactAttribute()
    {
        var missing = Variables.Where(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))).ToArray();
        if (missing.Length > 0) Skip = $"Opt-in real-compiler check: set {string.Join(", ", missing)}.";
    }
}

/// <summary>
/// P04 through the real chain: Framewright's own CompilerGateway, the
/// compiler's animation-recipe, animation-sequence and interaction-candidate
/// stages, Blender in background mode on the CPU, and the CC0 UAL1 library's
/// Idle_Loop and Interact clips, on HALL-010 laid out so its handle converts to
/// P03's anchor. The whole plan is assembled into one clip from frame 0, the
/// palm is held on it, and the approved clip is used, so every beat plays on the
/// performance's own frame. The compiler must offer animation-sequence: a
/// compiler without it fails this check rather than passing on the old path.
/// No GPU work, no network, no provider: a local process on local files, in an
/// isolated data root.
/// </summary>
public sealed class DirectedPerformanceP04RealCompilerTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [RealMotionCompilerFact]
    public async Task TheRealCompilerAssemblesHall010HoldsItsHandleAndTheUsedClipPlaysEveryBeatOnItsFrame()
    {
        string Env(string name) => Environment.GetEnvironmentVariable(name)!.Trim();
        var library = Env("FRAMEWRIGHT_P04_LIBRARY");
        var license = Env("FRAMEWRIGHT_P04_LICENSE");
        var evidence = Environment.GetEnvironmentVariable("FRAMEWRIGHT_P04_EVIDENCE")?.Trim();
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-p04-real", Guid.NewGuid().ToString("N"));
        var profiles = Path.Combine(dataRoot + "-profiles");
        Directory.CreateDirectory(profiles);
        // A scratch skeleton profile read from the library itself, so the
        // library's own character can be the actor. Not a production profile.
        await File.WriteAllTextAsync(Path.Combine(profiles, "ual1-scratch.json"), ScratchProfile(await File.ReadAllBytesAsync(library)));
        static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        const string p = "Integrations:ReferenceAssetCompiler:MotionLibraries:0:";
        var settings = new Dictionary<string, string?>
        {
            ["Integrations:ReferenceAssetCompiler:Executable"] = Env("FRAMEWRIGHT_P04_RAC_EXECUTABLE"),
            ["Integrations:ReferenceAssetCompiler:CheckoutPath"] = Env("FRAMEWRIGHT_P04_RAC_CHECKOUT"),
            ["Integrations:ReferenceAssetCompiler:SubmissionEnabled"] = "true",
            ["Integrations:ReferenceAssetCompiler:StageTimeoutMinutes"] = "10",
            ["Integrations:ReferenceAssetCompiler:SkeletonProfilePath"] = profiles,
            [p + "Id"] = "ual1",
            [p + "Name"] = "Quaternius UAL1 Standard (CC0)",
            [p + "Asset"] = "Quaternius UAL1 Standard character (CC0)",
            [p + "Path"] = library,
            [p + "Sha256"] = Sha(await File.ReadAllBytesAsync(library)),
            [p + "LicenseId"] = "CC0-1.0",
            [p + "LicenseEvidencePath"] = license,
            [p + "LicenseEvidenceSha256"] = Sha(await File.ReadAllBytesAsync(license)),
            [p + "SampleRate"] = "30",
            [p + "Rig"] = "ual1-rigify",
            [p + "Actions:idle:Clip"] = "Idle_Loop",
            [p + "Actions:idle:SourceIn"] = "0",
            [p + "Actions:idle:SourceOut"] = "1",
            [p + "Actions:idle:Loop"] = "true",
            [p + "Actions:reach:Clip"] = "Interact",
            [p + "Actions:reach:SourceIn"] = "0",
            [p + "Actions:reach:SourceOut"] = "2",
        };
        var blender = Env("FRAMEWRIGHT_P04_BLENDER");
        var factory = new StudioApiFactory(dataRoot, deleteDataRoot: evidence is null, configureServices: services =>
        {
            services.RemoveAll<IBlenderLocator>();
            services.AddSingleton<IBlenderLocator>(new FixedBlender(blender));
        }, settings: settings);
        var timings = new JsonObject();
        try
        {
            using var client = factory.CreateClient();
            var watch = Stopwatch.StartNew();
            var overview = (await client.GetFromJsonAsync<MotionLibraryOverview>("/api/motion-library"))!;
            timings["describe_s"] = Math.Round(watch.Elapsed.TotalSeconds, 2);
            Assert.True(overview.Compiler.Available, overview.Compiler.Unavailable);
            Assert.True(overview.Compiler.Assembles, overview.Compiler.AssemblyUnavailable);
            Assert.True(overview.Libraries.Single().Available, string.Join(" ", overview.Libraries.Single().Problems));

            // The library's own character is the actor; HALL-010 is laid out as in the P03-equivalent backend test.
            var figure = await ImportAsync(client, await File.ReadAllBytesAsync(library), "ual1-standard.glb");
            using var created = await client.PostAsJsonAsync("/api/scenes", new { name = "HALL-010" });
            var sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
            var actor = Guid.NewGuid();
            var door = Guid.NewGuid();
            using (var saved = await client.PutAsJsonAsync($"/api/scenes/{sceneId}", new
            {
                expectedVersion = 1, name = "HALL-010",
                camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d },
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances = new[]
                {
                    new SaveSceneInstanceRequest(actor, figure, "Hall actor", [1, 0, 2], [0, Math.PI / 2, 0], [1, 1, 1],
                        Clip: new SceneClipBindingSummary(figure, "Idle_Loop", null, 0, 1, 1, 0, false, "Hold")),
                    new SaveSceneInstanceRequest(door, null, "Door", [1.5, 0, 1.9], [0, Math.PI / 2, 0], [1, 1, 1],
                        Placeholder: new ScenePlaceholderSummary("Box", [0.9, 2.0, 0.05])),
                },
            }))
                Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            var projection = (await client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{sceneId}/instances/{actor}/performance"))!;
            using (var performance = await client.PutAsJsonAsync($"/api/scenes/{sceneId}/instances/{actor}/performance", new SaveScenePerformanceRequest(2, 0, Guid.NewGuid().ToString("N"), projection.Payload with
            {
                DurationFrames = 120,
                Spans = [projection.Payload.Spans[0] with { EndFrame = 120 }],
                Events = [new("grip", "Grip", 42), new("knock", "Knock", 48), new("release", "Release", 60), new("rearFootPlant", "Rear foot plant", 82)],
                Contacts = [new PerformanceContactV1("handle", "LeftHand", door, null, [0.042, 1.2759, 0.043], 42, 60, 10)],
            })))
                Assert.True(performance.IsSuccessStatusCode, await performance.Content.ReadAsStringAsync());

            MotionPlanSpanRequest[] plan = [new("idle", 0, 30), new("reach", 27, 75)];
            async Task<MotionCandidateSummary> Make(Guid? correctionOf, double[]? adjust, string label)
            {
                var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                var revision = (await client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{sceneId}/instances/{actor}/performance"))!.Revision;
                var started = Stopwatch.StartNew();
                using var response = await client.PostAsJsonAsync($"/api/scenes/{sceneId}/instances/{actor}/motion-candidates",
                    new CreateMotionCandidateRequest(scene.Version, revision, "handle", "ual1", plan, Guid.NewGuid().ToString("N"), correctionOf, adjust));
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                var attempt = (await response.Content.ReadFromJsonAsync<MotionCandidateSummary>())!;
                while (attempt.State is "Queued" or "Running")
                {
                    Assert.True(started.Elapsed < TimeSpan.FromMinutes(12), $"{label} is still {attempt.State}: {attempt.Progress}");
                    await Task.Delay(500);
                    attempt = (await client.GetFromJsonAsync<MotionCandidateSummary>($"/api/motion-candidates/{attempt.Id}"))!;
                }
                timings[label + "_s"] = Math.Round(started.Elapsed.TotalSeconds, 2);
                output.WriteLine($"{label}: {attempt.State} in {started.Elapsed.TotalSeconds:0.0} s {attempt.Refusal}{attempt.Failure}");
                return attempt;
            }

            var first = await Make(null, null, "attempt_1");
            Assert.True(first.State == "Completed", first.Failure ?? first.Refusal);
            Assert.Equal([14.2, 54.3, 127.59], first.Inputs.AnchorCm);
            // The baseline is the assembled clip before the hold, sampled on the performance's 24 fps
            // grid: 311.4755 mm, where the single 30 fps span measured 311.4761 mm. It fails either way.
            Assert.Equal(311.4755, first.Baseline!.TangentialDriftMm, 4);
            Assert.False(first.Baseline.Passed);
            Assert.True(first.Candidate!.TangentialDriftMm < 0.1, $"candidate drift {first.Candidate.TangentialDriftMm} mm");
            Assert.True(first.Candidate.Passed);
            Assert.Equal((true, true, 53), (first.OnlyChainChanged, first.ModelPreserved, first.SkeletonBones));
            // One clip from the whole plan, from frame 0, with its one hand-over measured by the compiler.
            Assert.True(first.Assembled);
            Assert.Equal((MotionCandidateRequests.AssembledClip, 0, 24), (first.ClipName, first.Inputs.ClipStartFrame, first.Inputs.SampleRate));
            Assert.Equal((76, "in_place"), (first.Sequence!.TotalFrames, first.Sequence.Root));
            var handOver = Assert.Single(first.Sequence.Transitions);
            Assert.Equal((27, 30, true), (handOver.StartFrame, handOver.EndFrame, handOver.Passed));
            Assert.Equal(4, handOver.Feet.Length);
            Assert.All(handOver.Feet, foot => Assert.True(foot.Planted && foot.SlideCm < 0.01, $"{foot.Bone} slides {foot.SlideCm} cm"));
            Assert.Equal(new double?[] { 42, 48, 60 }, first.Events.Where(x => x.Covered).Select(x => x.OutputFrame));

            // Rejected, then corrected out of reach: the compiler refuses in its own words.
            using (var reject = await client.PostAsJsonAsync($"/api/motion-candidates/{first.Id}/decision", new DecideMotionCandidateRequest("Rejected", "Check the refusal path next.")))
                Assert.True(reject.IsSuccessStatusCode, await reject.Content.ReadAsStringAsync());
            var far = await Make(first.Id, [0, 150, 0], "attempt_2_unreachable");
            Assert.Equal("Refused", far.State);
            Assert.StartsWith("anchor door.handle is out of reach of left_palm: unreachable contact at", far.Refusal);
            Assert.Contains("Move the anchor, the actor or the pose first.", far.Refusal);

            // Corrected back: a second candidate, approved and used.
            var near = await Make(far.Id, [0, 0, 0], "attempt_3");
            Assert.True(near.State == "Completed", near.Failure ?? near.Refusal);
            Assert.True(near.Assembled);
            using (var approve = await client.PostAsJsonAsync($"/api/motion-candidates/{near.Id}/decision", new DecideMotionCandidateRequest("Approved", "The palm holds the handle.")))
                Assert.True(approve.IsSuccessStatusCode, await approve.Content.ReadAsStringAsync());
            var sceneNow = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
            using var use = await client.PostAsJsonAsync($"/api/motion-candidates/{near.Id}/use", new UseMotionCandidateRequest(sceneNow.Version, 1, Guid.NewGuid().ToString("N")));
            var useBody = await use.Content.ReadAsStringAsync();
            output.WriteLine($"use: {(int)use.StatusCode} {useBody[..Math.Min(400, useBody.Length)]}");
            timings["use_status"] = (int)use.StatusCode;
            timings["use_body"] = useBody.Length > 600 ? useBody[..600] : useBody;
            // What the binding rules compare: the actor's skeleton and the candidate clip's.
            var actorModel = (await client.GetFromJsonAsync<ModelProfileSummary>($"/api/assets/{figure}/model-profile"))!;
            var candidateModel = (await client.GetFromJsonAsync<ModelProfileSummary>($"/api/assets/{near.ClipAssetId}/model-profile"))!;
            var candidateClip = candidateModel.Clips!.Single(x => x.Name == MotionCandidateRequests.AssembledClip);
            var actorBones = actorModel.Rig!.Bones.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
            timings["actor_fingerprint"] = actorModel.Rig.Fingerprint;
            timings["candidate_fingerprint"] = candidateModel.Rig!.Fingerprint;
            timings["candidate_clip_targets_not_bones"] = new JsonArray([.. candidateClip.TargetBones.Where(x => !actorBones.Contains(x)).Select(x => (JsonNode)x)]);

            if (evidence is not null)
            {
                Directory.CreateDirectory(evidence);
                var attempts = new JsonArray();
                foreach (var attempt in new[] { first, far, near })
                    attempts.Add(JsonNode.Parse(JsonSerializer.Serialize(attempt, Web)));
                await File.WriteAllTextAsync(Path.Combine(evidence, "real-compiler-result.json"), new JsonObject
                {
                    ["data_root"] = dataRoot, ["timings"] = timings, ["attempts"] = attempts,
                }.ToJsonString(Indented));
                foreach (var attempt in new[] { first, far, near })
                {
                    var source = Path.Combine(dataRoot, "motion-candidates", attempt.Id.ToString("N"));
                    var target = Path.Combine(evidence, $"attempt-{attempt.Number}");
                    foreach (var file in Directory.EnumerateFiles(source, "*.json", SearchOption.AllDirectories)
                                 .Where(x => !x.Contains("attempt0", StringComparison.Ordinal)))
                    {
                        var to = Path.Combine(target, Path.GetRelativePath(source, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Copy(file, to, overwrite: true);
                    }
                }
            }
            // The approved assembled clip is used: it keeps the actor's skeleton exactly, moves
            // only its joints, and plays from the performance's frame 0, so grip, knock and
            // release land on frames 42, 48 and 60.
            Assert.True(use.IsSuccessStatusCode, $"use refused: {useBody}; fingerprints {timings["actor_fingerprint"]} / {timings["candidate_fingerprint"]}");
            Assert.Equal(actorModel.Rig.Fingerprint, candidateModel.Rig.Fingerprint);
            Assert.DoesNotContain(candidateClip.TargetBones, x => !actorBones.Contains(x));
            var used = (await client.GetFromJsonAsync<MotionCandidateSummary>($"/api/motion-candidates/{near.Id}"))!;
            Assert.Equal(2, used.UsedInRevision);
            var bound = (await client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{sceneId}/instances/{actor}/performance"))!;
            var span = Assert.Single(bound.Payload.Spans);
            Assert.Equal((near.ClipAssetId, MotionCandidateRequests.AssembledClip, 0d, 0), (span.ClipAssetId, span.ClipName, span.SourceIn, span.StartFrame));
            Assert.Equal([42, 48, 60, 82], bound.Payload.Events.Select(x => x.Frame));
            Assert.Equal(new double?[] { 42, 48, 60 }, near.Events.Where(x => x.Covered).Select(x => x.OutputFrame));
            var instance = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!.Instances.Single(x => x.Id == actor);
            Assert.Equal((near.ClipAssetId, MotionCandidateRequests.AssembledClip, 0d), (instance.Clip!.ClipAssetId, instance.Clip.ClipName, instance.Clip.Start));
            timings["used_revision"] = used.UsedInRevision;
        }
        finally
        {
            factory.Dispose();
            if (evidence is null && Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
            if (Directory.Exists(profiles)) Directory.Delete(profiles, recursive: true);
        }
    }

    private static async Task<Guid> ImportAsync(HttpClient client, byte[] bytes, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
        content.Add(file, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = content };
        request.Headers.Add("X-Storyboard-Studio", "1");
        using var response = await client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AssetSummary>())!.Id;
    }

    /// <summary>The library skeleton as a profile: every joint required, each with its parent.</summary>
    private static string ScratchProfile(byte[] glb)
    {
        var length = BitConverter.ToInt32(glb, 12);
        var document = JsonNode.Parse(glb.AsSpan(20, length))!;
        var nodes = document["nodes"]!.AsArray();
        var joints = document["skins"]![0]!["joints"]!.AsArray().Select(x => (int)x!).ToArray();
        var parent = new Dictionary<int, int>();
        for (var i = 0; i < nodes.Count; i++)
            foreach (var child in nodes[i]!["children"]?.AsArray() ?? [])
                parent[(int)child!] = i;
        var names = joints.Select(j => (string)nodes[j]!["name"]!).ToArray();
        var parents = new JsonObject();
        foreach (var j in joints)
            if (parent.TryGetValue(j, out var above) && joints.Contains(above))
                parents[(string)nodes[j]!["name"]!] = (string)nodes[above]!["name"]!;
        var root = joints.First(j => !parent.TryGetValue(j, out var above) || !joints.Contains(above));
        return new JsonObject
        {
            ["profile_id"] = "ual1-scratch",
            ["description"] = "Scratch profile for the opt-in P04 real-compiler check. Not a production profile.",
            ["root_bone"] = (string)nodes[root]!["name"]!,
            ["root_may_be_armature_object"] = false,
            ["required_bones"] = new JsonArray([.. names.Select(x => (JsonNode)x)]),
            ["expected_parents"] = parents,
            ["optional_bones"] = new JsonArray(),
            ["allow_unlisted_bones"] = false,
            ["exact_bone_count"] = names.Length,
            ["max_influences"] = 4,
            ["tri_budget"] = 500000,
        }.ToJsonString();
    }

    private sealed class FixedBlender(string executable) : IBlenderLocator
    {
        public Task<BlenderInstallSummary> LocateAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new BlenderInstallSummary(executable, null, "configured", "the opt-in check's environment", BlenderLocator.OverrideAdvice, null));
    }
}
