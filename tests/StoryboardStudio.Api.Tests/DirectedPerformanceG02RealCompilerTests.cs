using System.Diagnostics;
using System.IO.Compression;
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
/// Runs only when a workstation names a real compiler with a motion-package
/// stage, Blender, a cleared library and the Python that runs the compiler's
/// own package validator; everywhere else it is reported as skipped, never as passed.
/// </summary>
public sealed class RealMotionPackageFactAttribute : FactAttribute
{
    public static readonly string[] Variables = [.. RealMotionCompilerFactAttribute.Variables, "FRAMEWRIGHT_G02_PYTHON"];

    public RealMotionPackageFactAttribute()
    {
        var missing = Variables.Where(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))).ToArray();
        if (missing.Length > 0) Skip = $"Opt-in real-compiler check: set {string.Join(", ", missing)}.";
    }
}

/// <summary>
/// G02 through the real chain: a P04 candidate made and approved on HALL-010
/// with the CC0 UAL1 Interact clip, then exported through Framewright's own
/// CompilerGateway to the compiler's motion-package stage, Blender in
/// background mode on the CPU. The downloaded zip is opened and checked by the
/// compiler's own consumer validator. No GPU work, no network, no provider.
/// </summary>
public sealed class DirectedPerformanceG02RealCompilerTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [RealMotionPackageFact]
    public async Task TheRealCompilerPackagesAnApprovedCandidateThatItsOwnConsumerAccepts()
    {
        string Env(string name) => Environment.GetEnvironmentVariable(name)!.Trim();
        var library = Env("FRAMEWRIGHT_P04_LIBRARY");
        var license = Env("FRAMEWRIGHT_P04_LICENSE");
        var checkout = Env("FRAMEWRIGHT_P04_RAC_CHECKOUT");
        var evidence = Environment.GetEnvironmentVariable("FRAMEWRIGHT_G02_EVIDENCE")?.Trim();
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-g02-real", Guid.NewGuid().ToString("N"));
        var profiles = dataRoot + "-profiles";
        var unpacked = dataRoot + "-unpacked";
        Directory.CreateDirectory(profiles);
        await File.WriteAllTextAsync(Path.Combine(profiles, "ual1-scratch.json"), ScratchProfile(await File.ReadAllBytesAsync(library)));
        static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        const string p = "Integrations:ReferenceAssetCompiler:MotionLibraries:0:";
        var settings = new Dictionary<string, string?>
        {
            ["Integrations:ReferenceAssetCompiler:Executable"] = Env("FRAMEWRIGHT_P04_RAC_EXECUTABLE"),
            ["Integrations:ReferenceAssetCompiler:CheckoutPath"] = checkout,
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

            // One candidate through the P04 chain, approved by the test as the artist would.
            var scene = (await client.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
            var revision = (await client.GetFromJsonAsync<ScenePerformanceSummary>($"/api/scenes/{sceneId}/instances/{actor}/performance"))!.Revision;
            var watch = Stopwatch.StartNew();
            using var made = await client.PostAsJsonAsync($"/api/scenes/{sceneId}/instances/{actor}/motion-candidates",
                new CreateMotionCandidateRequest(scene.Version, revision, "handle", "ual1", [new("idle", 0, 30), new("reach", 27, 75)], Guid.NewGuid().ToString("N"), null, null));
            Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync());
            var attempt = (await made.Content.ReadFromJsonAsync<MotionCandidateSummary>())!;
            while (attempt.State is "Queued" or "Running")
            {
                Assert.True(watch.Elapsed < TimeSpan.FromMinutes(12), $"the candidate is still {attempt.State}: {attempt.Progress}");
                await Task.Delay(500);
                attempt = (await client.GetFromJsonAsync<MotionCandidateSummary>($"/api/motion-candidates/{attempt.Id}"))!;
            }
            timings["candidate_s"] = Math.Round(watch.Elapsed.TotalSeconds, 2);
            Assert.True(attempt.State == "Completed", attempt.Failure ?? attempt.Refusal);
            Assert.True(attempt.Candidate!.Passed);

            // Not approved yet: not exportable.
            var before = (await client.GetFromJsonAsync<MotionPackageExportsSummary>($"/api/motion-candidates/{attempt.Id}/motion-packages"))!;
            Assert.False(before.Exportable);
            Assert.Contains("is not approved", before.Unavailable);
            using (var approve = await client.PostAsJsonAsync($"/api/motion-candidates/{attempt.Id}/decision", new DecideMotionCandidateRequest("Approved", "The palm holds the handle.")))
                Assert.True(approve.IsSuccessStatusCode, await approve.Content.ReadAsStringAsync());

            var view = (await client.GetFromJsonAsync<MotionPackageExportsSummary>($"/api/motion-candidates/{attempt.Id}/motion-packages"))!;
            Assert.True(view.Exportable, view.Unavailable);
            Assert.Equal(("ual1-rigify", "CC0-1.0", "LeftHandIKAlpha"), (view.SkeletonProfile, view.LicenseId, view.WeightCurve));
            // A compiler with animation-sequence assembles the whole plan into one clip that
            // plays from the performance's frame 0, so the beats sit on the performance's own
            // times (frames 42, 48 and 60 at 24 fps). Without it the clip is the reach span,
            // which starts at frame 27, so they sit 27 frames earlier in that clip.
            output.WriteLine($"candidate: {(attempt.Assembled ? "assembled from the whole plan" : "the contact span only")}");
            (string, string, long, long)[] events = attempt.Assembled
                ? [("grip", "contact_open", 7L, 4L), ("knock", "gameplay", 2L, 1L), ("release", "contact_close", 5L, 2L)]
                : [("grip", "contact_open", 5L, 8L), ("knock", "gameplay", 7L, 8L), ("release", "contact_close", 11L, 8L)];
            Assert.Equal(events, view.Events.Select(x => (x.Name, x.Kind, x.Numerator, x.Denominator)));

            async Task<MotionPackageSummary> Export(Dictionary<string, string> kinds, string label)
            {
                var started = Stopwatch.StartNew();
                using var response = await client.PostAsJsonAsync($"/api/motion-candidates/{attempt.Id}/motion-packages",
                    new CreateMotionPackageRequest("Door_Knock", kinds, Guid.NewGuid().ToString("N")));
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                var export = (await response.Content.ReadFromJsonAsync<MotionPackageSummary>())!;
                while (export.State is "Queued" or "Running")
                {
                    Assert.True(started.Elapsed < TimeSpan.FromMinutes(12), $"{label} is still {export.State}: {export.Progress}");
                    await Task.Delay(250);
                    export = (await client.GetFromJsonAsync<MotionPackageSummary>($"/api/motion-packages/{export.Id}"))!;
                }
                timings[label + "_s"] = Math.Round(started.Elapsed.TotalSeconds, 2);
                output.WriteLine($"{label}: {export.State} r{export.Revision} in {started.Elapsed.TotalSeconds:0.0} s {export.Refusal}{export.Failure}");
                return export;
            }

            var first = await Export(new() { ["knock"] = "audio" }, "export_r1");
            Assert.True(first.State == "Completed", first.Failure ?? first.Refusal);
            Assert.Equal(("door-knock", 1), (first.ClipId, first.Revision));
            Assert.Contains(first.Files, x => x.Path == "clips/door-knock.fbx");
            Assert.Contains(first.Files, x => x.Path == "curves/door-knock-LeftHandIKAlpha.json");
            Assert.Contains(first.Files, x => x.Path == "license/" + Path.GetFileName(license));
            var again = await Export(new() { ["knock"] = "audio" }, "export_r1_again");
            Assert.Equal((first.Id, first.ManifestSha256, true), (again.Id, again.ManifestSha256, again.Reused));
            var second = await Export(new() { ["knock"] = "gameplay" }, "export_r2");
            Assert.True(second.State == "Completed", second.Failure ?? second.Refusal);
            Assert.Equal(("door-knock", 2), (second.ClipId, second.Revision));
            Assert.NotEqual(first.ManifestSha256, second.ManifestSha256);

            // What the browser was told names no folder on this machine.
            foreach (var json in new[] { JsonSerializer.Serialize(first, Web), JsonSerializer.Serialize(second, Web), JsonSerializer.Serialize(view, Web) })
            {
                Assert.DoesNotContain(":\\\\", json);
                Assert.DoesNotContain(Environment.UserName, json, StringComparison.OrdinalIgnoreCase);
            }

            // The download, twice the same bytes, opened and checked by the compiler's own consumer.
            var verdicts = new JsonObject();
            foreach (var export in new[] { first, second })
            {
                var zip = await client.GetByteArrayAsync($"/api/motion-packages/{export.Id}/download");
                Assert.Equal(Sha(zip), Sha(await client.GetByteArrayAsync($"/api/motion-packages/{export.Id}/download")));
                var into = Path.Combine(unpacked, $"r{export.Revision}");
                ZipFile.ExtractToDirectory(new MemoryStream(zip), into);
                var package = Path.Combine(into, export.PackageId!);
                Assert.Equal(export.ManifestSha256, Sha(await File.ReadAllBytesAsync(Path.Combine(package, "motion-package.json"))));
                var (code, text) = await PythonAsync(checkout, "verify", package);
                output.WriteLine($"verify r{export.Revision}: {code} {text}");
                Assert.True(code == 0, text);
                Assert.Contains("\"verified\": true", text);
                var (planCode, plan) = await PythonAsync(checkout, "plan", package);
                Assert.True(planCode == 0, plan);
                Assert.Equal("new", (string)JsonNode.Parse(plan)!["clips"]![0]!["action"]!);
                verdicts[$"r{export.Revision}"] = new JsonObject { ["zip_sha256"] = Sha(zip), ["verify"] = text.Trim(), ["plan_on_empty_target"] = JsonNode.Parse(plan) };
                if (evidence is not null)
                {
                    Directory.CreateDirectory(evidence);
                    await File.WriteAllBytesAsync(Path.Combine(evidence, $"{export.PackageId}.zip"), zip);
                }
            }

            if (evidence is not null)
            {
                await File.WriteAllTextAsync(Path.Combine(evidence, "real-compiler-result.json"), new JsonObject
                {
                    ["timings"] = timings,
                    ["attempt"] = JsonNode.Parse(JsonSerializer.Serialize(attempt, Web)),
                    ["view"] = JsonNode.Parse(JsonSerializer.Serialize(view, Web)),
                    ["exports"] = new JsonArray(JsonNode.Parse(JsonSerializer.Serialize(first, Web)), JsonNode.Parse(JsonSerializer.Serialize(second, Web))),
                    ["consumer"] = verdicts,
                }.ToJsonString(Indented));
                foreach (var export in new[] { first, second })
                    foreach (var name in new[] { "request.json", "receipt.json" })
                        File.Copy(Path.Combine(dataRoot, "motion-packages", export.Id.ToString("N"), name),
                            Path.Combine(evidence, $"r{export.Revision}-{name}"), overwrite: true);
            }
        }
        finally
        {
            factory.Dispose();
            if (evidence is null && Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
            foreach (var folder in new[] { profiles, unpacked })
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The compiler's own package validator, run offline as the workstation's Python.</summary>
    private static async Task<(int Code, string Text)> PythonAsync(string checkout, string command, string package)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("FRAMEWRIGHT_G02_PYTHON")!.Trim())
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(checkout, "scripts", "anim", "motion_package.py"));
        start.ArgumentList.Add(command);
        start.ArgumentList.Add(package);
        start.Environment["PIP_NO_INDEX"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await stdout + await stderr);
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

    /// <summary>The library skeleton as a scratch profile, as the P04 check builds it.</summary>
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
            ["description"] = "Scratch profile for the opt-in G02 real-compiler check. Not a production profile.",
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
