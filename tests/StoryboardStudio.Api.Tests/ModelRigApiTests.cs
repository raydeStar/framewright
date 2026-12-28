using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// M14: one prepared humanoid rigged through the compiler's rig stage, and
/// left as a candidate for a person to judge by its pose suite.
///
/// No Blender runs here. The stand-in answers the way `rac run-stage rig`
/// does: a rigged GLB, a receipt that names its evidence directory, and a
/// views.json of pose renders beside it. The source is the rigged fixture with
/// its skin stripped, so the triangles match and only the skeleton differs.
/// </summary>
public sealed class ModelRigApiTests
{
    private sealed class RigCompiler : ICompilerGateway
    {
        public byte[] Payload { get; set; } = ModelFixtures.RiggedFigure();
        public string? FailingStage { get; set; }
        /// <summary>Where the receipt says the evidence is. Null means beside the output, as the real stage does.</summary>
        public string? EvidenceOverride { get; set; }
        public List<string> Calls { get; } = [];
        /// <summary>What the rig stage says it reads. An older compiler says nothing.</summary>
        public string[]? Accepts { get; set; } = ["reference-asset-compiler.placed-joints.v1"];
        /// <summary>Builds its own rig whatever joints it was handed.</summary>
        public bool Ignores { get; set; }
        /// <summary>The placed joints each rig was asked for, as the compiler would read them.</summary>
        public List<JsonElement?> Placed { get; } = [];

        private CompilerStage Stage(string name) => new(
            name, name is "review-views" or "rig" ? "powershell" : "blender",
            $"The {name} stage.", $"reference-asset-compiler.{name}.v1", true, [],
            OutputSuffix: name == "review-views" ? "" : ".glb", Accepts: name == "rig" ? Accepts : null);

        public Task<CompilerCapabilities> DescribeAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new CompilerCapabilities(
                Installed: true, Commissioned: true, Version: "reference-asset-compiler 0.1.3",
                Checkout: "C:/checkout", Blender: "C:/blender.exe",
                Stages: [Stage("review-views"), Stage("rig"), Stage("browser-payload")]));

        public Task<CompilerAnimationExport> ExportAnimationsAsync(
            string sourcePath, IReadOnlyList<string> clips, CancellationToken cancellationToken) =>
            Task.FromResult(new CompilerAnimationExport(null, "Not used here."));

        public Task<CompilerBudgetSuggestion> SuggestTriangleBudgetAsync(
            string name, IReadOnlyList<double> dimensions, CancellationToken cancellationToken) =>
            Task.FromResult(new CompilerBudgetSuggestion(TriangleBudgetState.NotInstalled, "Not used here."));

        public async Task<CompilerStageRun> RunStageAsync(
            string stage, string sourcePath, string outputPath, string reportPath,
            CancellationToken cancellationToken, IEnumerable<KeyValuePair<string, string>>? options = null)
        {
            Calls.Add(stage);
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
            if (FailingStage == stage)
                return new CompilerStageRun(false, stage, 1, 0.1, null, null,
                    "The humanoid could not be rigged: derive humanoid landmarks failed", ["refused"]);

            string receipt;
            if (stage == "review-views")
            {
                Directory.CreateDirectory(outputPath);
                var of = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(sourcePath, cancellationToken)));
                var views = await WriteViewsAsync(outputPath, of, [("front", "beauty"), ("side", "beauty")], cancellationToken);
                receipt = JsonSerializer.Serialize(new { schema = "reference-asset-compiler.review-views.v1", source_sha256 = of, views });
                await File.WriteAllTextAsync(Path.Combine(outputPath, "views.json"), receipt, cancellationToken);
            }
            else
            {
                var asked = options?.ToArray() ?? [];
                Assert.All(asked, option => Assert.Equal("joints", option.Key));
                Placed.Add(asked is [var joints] ? JsonDocument.Parse(await File.ReadAllTextAsync(joints.Value, cancellationToken)).RootElement : null);
                var moved = Placed[^1]?.GetProperty("moved").EnumerateObject().ToDictionary(joint => joint.Name, joint => joint.Value.EnumerateArray().Select(value => value.GetDouble()).ToArray());
                await File.WriteAllBytesAsync(outputPath, moved is null || Ignores ? Payload : ModelFixtures.CompilerNamed("placed", moved), cancellationToken);
                var of = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(sourcePath, cancellationToken)));
                var attempt = Path.Combine(Path.GetDirectoryName(outputPath)!,
                    Path.GetFileNameWithoutExtension(outputPath) + "-rig-attempt001");
                var evidence = EvidenceOverride ?? Path.Combine(attempt, "evidence");
                Directory.CreateDirectory(evidence);
                var views = await WriteViewsAsync(evidence, of,
                    [("front", "elbows_bent"), ("side", "knees_bent"), ("front", "landmarks")], cancellationToken);
                await File.WriteAllTextAsync(Path.Combine(evidence, "views.json"),
                    JsonSerializer.Serialize(new { schema = "reference-asset-compiler.rig-evidence.v1", source_sha256 = of, views }),
                    cancellationToken);
                receipt = JsonSerializer.Serialize(new
                {
                    schema = "reference-asset-compiler.rig-candidate.v1",
                    source_sha256 = of,
                    skeleton_profile = "ue5_manny_browser",
                    gate = new { passed = true },
                    deformation = new { passed = true },
                    evidence_directory = evidence,
                    production_grade = false,
                    requires_deformation_review = true,
                });
            }
            await File.WriteAllTextAsync(reportPath, receipt, cancellationToken);
            return new CompilerStageRun(true, stage, 0, 0.5, outputPath, receipt, null, ["done"]);
        }

        private static async Task<List<object>> WriteViewsAsync(
            string directory, string of, (string View, string Pass)[] wanted, CancellationToken cancellationToken)
        {
            var views = new List<object>();
            foreach (var (view, pass) in wanted)
            {
                var name = $"{pass}-{view}.png";
                var picture = Encoding.UTF8.GetBytes($"picture of {of} {name}");
                await File.WriteAllBytesAsync(Path.Combine(directory, name), picture, cancellationToken);
                views.Add(new { view, pass, file = name, sha256 = Convert.ToHexStringLower(SHA256.HashData(picture)) });
            }
            return views;
        }
    }

    [Fact]
    public async Task AHumanoidComesBackAsACandidateRevisionWithItsPoseSuite()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var source = await ImportModelAsync(client, "hero.glb", Unrigged());

        var queued = await client.PostAsJsonAsync("/api/models/rig", new { sourceAssetId = source.Id, name = "Hero rig" });
        queued.EnsureSuccessStatusCode();
        var job = await queued.Content.ReadFromJsonAsync<JobSummary>() ?? throw new InvalidOperationException();
        Assert.Equal("Rig", job.Kind);
        var finished = await RunAsync(factory, job.Id);

        Assert.Equal(JobState.Completed, finished.State);
        Assert.Equal(["review-views", "rig", "review-views"], compiler.Calls);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var rigged = await db.Assets.SingleAsync(asset => asset.Id == finished.OutputAssetId);
            var original = await db.Assets.SingleAsync(asset => asset.Id == source.Id);
            // Beside the source, not over it, and not accepted by anything but a person.
            Assert.Equal(original.RevisionFamilyId, rigged.RevisionFamilyId);
            Assert.False(rigged.IsCurrentRevision);
            Assert.True(original.IsCurrentRevision);
            Assert.Null(rigged.PreparationAcceptedAt);
            Assert.StartsWith("Rigged from hero", rigged.RevisionPrompt);
            Assert.Contains("bones on the UE5 Manny browser skeleton", rigged.RevisionPrompt);
        }

        var evidence = await client.GetFromJsonAsync<ModelPreparationEvidence>($"/api/jobs/{job.Id}/preparation-evidence")
            ?? throw new InvalidOperationException();
        Assert.NotNull(evidence.Source);
        Assert.NotNull(evidence.Derivative);
        Assert.NotNull(evidence.Deformation);
        Assert.Equal(["elbows_bent", "knees_bent", "landmarks"], evidence.Deformation!.Views.Select(view => view.Pass).ToArray());
        var pose = await client.GetAsync(evidence.Deformation.Views[0].Url);
        Assert.Equal(HttpStatusCode.OK, pose.StatusCode);
        Assert.StartsWith("picture of", Encoding.UTF8.GetString(await pose.Content.ReadAsByteArrayAsync()));
        // A name the manifest does not list is not evidence, whatever is on disk.
        var unlisted = evidence.Deformation.Views[0].Url.Replace("elbows_bent-front.png", "views.json", StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(unlisted)).StatusCode);
    }

    [Fact]
    public async Task AModelThatAlreadyHasASkeletonIsNotRiggedAgain()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var source = await ImportModelAsync(client, "already.glb", ModelFixtures.RiggedFigure());

        var refused = await client.PostAsJsonAsync("/api/models/rig", new { sourceAssetId = source.Id, name = "Again" });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("already has a skeleton", await refused.Content.ReadAsStringAsync());
        Assert.Empty(compiler.Calls);
    }

    [Fact]
    public async Task ARigThatArrivesWithoutASkeletonIsRefusedAndAddsNothing()
    {
        var compiler = new RigCompiler { Payload = Unrigged() };
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var source = await ImportModelAsync(client, "hero.glb", Unrigged());
        var job = await QueueAsync(client, source.Id);

        var finished = await RunAsync(factory, job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Contains("without a skeleton", finished.Error);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        Assert.Single(await db.Assets.Where(asset => asset.Kind == "Model").ToArrayAsync());
    }

    [Fact]
    public async Task EvidenceOutsideTheJobsWorkspaceIsNeverServed()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), "framewright-foreign-evidence", Guid.NewGuid().ToString("N"));
        var compiler = new RigCompiler { EvidenceOverride = elsewhere };
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        try
        {
            var source = await ImportModelAsync(client, "hero.glb", Unrigged());
            var job = await QueueAsync(client, source.Id);
            Assert.Equal(JobState.Completed, (await RunAsync(factory, job.Id)).State);

            var evidence = await client.GetFromJsonAsync<ModelPreparationEvidence>($"/api/jobs/{job.Id}/preparation-evidence")
                ?? throw new InvalidOperationException();
            // The receipt named a directory this job does not own, so there is
            // no pose suite to show rather than somebody else's pictures.
            Assert.Null(evidence.Deformation);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.GetAsync($"/api/jobs/{job.Id}/preparation-views/2/elbows_bent-front.png")).StatusCode);
        }
        finally
        {
            if (Directory.Exists(elsewhere)) Directory.Delete(elsewhere, recursive: true);
        }
    }

    [Fact]
    public async Task ARefusedRigSaysWhyAndLeavesTheSourceAsItWas()
    {
        var compiler = new RigCompiler { FailingStage = "rig" };
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var source = await ImportModelAsync(client, "hero.glb", Unrigged());
        var job = await QueueAsync(client, source.Id);

        var finished = await RunAsync(factory, job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Contains("landmarks", finished.Error);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var original = await db.Assets.SingleAsync(asset => asset.Id == source.Id);
        Assert.Null(original.RevisionFamilyId);
        Assert.Single(await db.Assets.Where(asset => asset.Kind == "Model").ToArrayAsync());
    }

    private static readonly double[] KneeAt = [0.12, 0.55, 0.01];

    /// <summary>A figure with the bones the compiler names, rigged through the page's own route.</summary>
    private static async Task<(Guid Plain, Guid Rigged)> RiggedAsync(StudioApiFactory factory, HttpClient client, RigCompiler compiler)
    {
        compiler.Payload = ModelFixtures.CompilerNamed("first");
        var plain = await ImportModelAsync(client, "courier.glb", Unrigged());
        var finished = await RunAsync(factory, (await QueueAsync(client, plain.Id)).Id);
        Assert.Equal(JobState.Completed, finished.State);
        compiler.Payload = ModelFixtures.CompilerNamed("second");
        return (plain.Id, finished.OutputAssetId!.Value);
    }

    [Fact]
    public async Task AKneePlacedByHandBecomesANewVersionAndTheOldRigStays()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var (plain, rigged) = await RiggedAsync(factory, client, compiler);
        var detail = await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{rigged}");
        Assert.Equal((plain, 1, null), (detail!.Repair!.UnriggedAssetId, detail.Repair.UnriggedRevision, detail.Repair.Problem));
        var knee = Assert.Single(detail.Repair.Joints, joint => joint.Role == "leftLowerLeg");
        Assert.Equal("left knee", knee.Words);

        // The hips are where they already were, so only the knee is asked for.
        var hips = detail.Repair.Joints.Single(joint => joint.Role == "hips").Position;
        using var queued = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { joints = new Dictionary<string, double[]> { ["leftLowerLeg"] = KneeAt, ["hips"] = hips } });
        Assert.True(queued.IsSuccessStatusCode, await queued.Content.ReadAsStringAsync());
        var job = (await queued.Content.ReadFromJsonAsync<JobSummary>())!;
        // Found again on the version it is for, and not started twice.
        Assert.Equal(job.Id, (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{rigged}"))!.RigJobId);
        using (var twice = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { })) Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        var finished = await RunAsync(factory, job.Id);
        Assert.True(finished.State == JobState.Completed, finished.Error);

        var request = compiler.Placed[^1]!.Value;
        Assert.Equal("reference-asset-compiler.placed-joints.v1", request.GetProperty("schema").GetString());
        Assert.Equal("gltf_metres_y_up", request.GetProperty("space").GetString());
        Assert.Equal(["calf_l"], request.GetProperty("moved").EnumerateObject().Select(joint => joint.Name).ToArray());
        Assert.Equal(KneeAt, request.GetProperty("moved").GetProperty("calf_l").EnumerateArray().Select(value => value.GetDouble()).ToArray());
        // Every other joint is named where it is, so finding them again cannot shift one.
        Assert.Equal(17, request.GetProperty("base").EnumerateObject().Count());
        Assert.Equal(0.47, request.GetProperty("base").GetProperty("calf_l")[1].GetDouble(), 3);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var (source, before, after) = (await db.Assets.SingleAsync(x => x.Id == plain), await db.Assets.SingleAsync(x => x.Id == rigged), await db.Assets.SingleAsync(x => x.Id == finished.OutputAssetId));
        // Bound to the exact mesh the compiler is handed, which is the one with no skeleton.
        Assert.Equal(source.ContentHash.ToLowerInvariant(), request.GetProperty("source_sha256").GetString()!.ToLowerInvariant());
        Assert.Equal(3, after.RevisionNumber);
        Assert.False(after.IsCurrentRevision);
        Assert.Null(after.PreparationAcceptedAt);
        Assert.Contains("Made after version 2, with joints placed by hand: left knee 8.", after.RevisionPrompt, StringComparison.Ordinal);
        Assert.False(before.IsArchived);
        Assert.Equal((2, plain), (before.RevisionNumber, before.ParentAssetId));
    }

    [Fact]
    public async Task ARigThatIgnoresThePlacedJointsIsNotKept()
    {
        var compiler = new RigCompiler { Ignores = true };
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var (_, rigged) = await RiggedAsync(factory, client, compiler);
        using var queued = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { joints = new Dictionary<string, double[]> { ["leftLowerLeg"] = KneeAt } });
        var finished = await RunAsync(factory, (await queued.Content.ReadFromJsonAsync<JobSummary>())!.Id);
        Assert.Equal(JobState.Failed, finished.State);
        Assert.Contains("left knee 8.3 cm from where it was placed", finished.Error, StringComparison.Ordinal);
        Assert.Equal(2, (await client.GetFromJsonAsync<CharacterListItem[]>("/api/characters"))!.Length);
    }

    [Fact]
    public async Task AnArchivedVersionWithoutASkeletonIsNamedAndItsNotesAreLeftOut()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var (plain, rigged) = await RiggedAsync(factory, client, compiler);
        using (var said = await client.PostAsJsonAsync($"/api/characters/{plain}/notes", new { body = "The boots are too big." })) Assert.True(said.IsSuccessStatusCode);
        Assert.Single((await client.GetFromJsonAsync<CharacterNote[]>($"/api/characters/{rigged}/notes"))!);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.Where(x => x.Id == plain).ExecuteUpdateAsync(row => row.SetProperty(x => x.IsArchived, true));
        Assert.Contains("Version 1, the one without a skeleton, is archived.", (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{rigged}"))!.Repair!.Problem, StringComparison.Ordinal);
        Assert.Empty((await client.GetFromJsonAsync<CharacterNote[]>($"/api/characters/{rigged}/notes"))!);
    }

    [Fact]
    public async Task JointsAreNotCarriedToAVersionOfAnotherShape()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var plain = await ImportModelAsync(client, "block.glb", ModelFixtures.AsymmetricBlock());
        var other = await ImportModelAsync(client, "figure.glb", ModelFixtures.CompilerNamed("other shape"));
        using (var stacked = await client.PostAsJsonAsync($"/api/assets/{plain.Id}/revisions", new { assetId = other.Id })) Assert.True(stacked.IsSuccessStatusCode, await stacked.Content.ReadAsStringAsync());
        using var refused = await client.PostAsJsonAsync($"/api/characters/{other.Id}/repair", new { joints = new Dictionary<string, double[]> { ["leftLowerLeg"] = KneeAt } });
        Assert.Contains("has a different shape from this one", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(compiler.Calls);
    }

    [Fact]
    public async Task ABadRigCanHaveEveryJointFoundAgainByAnOlderCompilerToo()
    {
        var compiler = new RigCompiler { Accepts = null };
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var (_, rigged) = await RiggedAsync(factory, client, compiler);

        // This compiler cannot be handed a joint, and is not started to find that out.
        Assert.False((await client.GetFromJsonAsync<ModelGenerationReadiness>("/api/models/rig/readiness"))!.RigTakesJoints);
        using (var placed = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { joints = new Dictionary<string, double[]> { ["leftLowerLeg"] = KneeAt } }))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, placed.StatusCode);
            Assert.Contains("older than placing joints", await placed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        Assert.Single(compiler.Placed);

        using var queued = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { });
        Assert.True(queued.IsSuccessStatusCode, await queued.Content.ReadAsStringAsync());
        var finished = await RunAsync(factory, (await queued.Content.ReadFromJsonAsync<JobSummary>())!.Id);
        Assert.True(finished.State == JobState.Completed, finished.Error);
        Assert.Null(compiler.Placed[^1]);
        using var scope = factory.Services.CreateScope();
        var made = await scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.SingleAsync(x => x.Id == finished.OutputAssetId);
        Assert.Contains("Made after version 2, with every joint found again from the mesh.", made.RevisionPrompt, StringComparison.Ordinal);

        // The same answer twice is not a new version.
        using var again = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { });
        var same = await RunAsync(factory, (await again.Content.ReadFromJsonAsync<JobSummary>())!.Id);
        Assert.Equal(JobState.Failed, same.State);
        Assert.Contains("exactly the same as version 3", same.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("leftLowerLeg", 0.1, 1.2, 0, "not above the left knee")]
    [InlineData("leftLowerLeg", 0.1, 9, 0, "outside the character")]
    [InlineData("leftLowerArm", 0.18, 1.49, 0, "left shoulder is on top of the left elbow")]
    [InlineData("leftLowerLeg", 0.1, 0.47, 0, "No joint was moved")]
    [InlineData("leftTail", 0.1, 0.5, 0, "leftTail")]
    public async Task AJointThatCannotBeThereIsRefusedBeforeAnythingStarts(string role, double x, double y, double z, string says)
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var (_, rigged) = await RiggedAsync(factory, client, compiler);
        double[] at = [x, y, z];
        using var refused = await client.PostAsJsonAsync($"/api/characters/{rigged}/repair", new { joints = new Dictionary<string, double[]> { [role] = at } });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(says, await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Single(compiler.Placed);
    }

    [Fact]
    public async Task ARigWithNothingToStartFromSaysSo()
    {
        var compiler = new RigCompiler();
        using var factory = Factory(compiler);
        using var client = factory.CreateClient();
        var alone = await ImportModelAsync(client, "alone.glb", ModelFixtures.CompilerNamed("alone"));
        Assert.Contains("no version of this character without a skeleton", (await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{alone.Id}"))!.Repair!.Problem, StringComparison.Ordinal);
        using var refused = await client.PostAsJsonAsync($"/api/characters/{alone.Id}/repair", new { });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        // Bones under other names can be found again as a whole, but not one at a time.
        var foreign = await ImportModelAsync(client, "foreign.glb", ModelFixtures.RiggedFigure());
        Assert.Empty((await client.GetFromJsonAsync<CharacterDetail>($"/api/characters/{foreign.Id}"))!.Repair!.Joints);
        Assert.Empty(compiler.Calls);
    }

    /// <summary>The rigged fixture with its skin removed: the same triangles, no skeleton.</summary>
    private static byte[] Unrigged() => ModelFixtures.Rewritten(document =>
    {
        document.Remove("skins");
        document.Remove("animations");
        foreach (var node in document["nodes"]!.AsArray()) node!.AsObject().Remove("skin");
        foreach (var mesh in document["meshes"]!.AsArray())
            foreach (var primitive in mesh!["primitives"]!.AsArray())
            {
                var attributes = primitive!["attributes"]!.AsObject();
                attributes.Remove("JOINTS_0");
                attributes.Remove("WEIGHTS_0");
            }
    });

    private static StudioApiFactory Factory(RigCompiler compiler) =>
        new(Path.Combine(Path.GetTempPath(), "storyboard-studio-tests", Guid.NewGuid().ToString("N")), true,
            startGenerationWorker: false,
            configureServices: services => services.AddSingleton<ICompilerGateway>(compiler));

    private static async Task<JobSummary> QueueAsync(HttpClient client, Guid sourceAssetId)
    {
        var queued = await client.PostAsJsonAsync("/api/models/rig", new { sourceAssetId, name = "Hero rig" });
        queued.EnsureSuccessStatusCode();
        return await queued.Content.ReadFromJsonAsync<JobSummary>() ?? throw new InvalidOperationException();
    }

    private static async Task<JobSummary> RunAsync(StudioApiFactory factory, Guid jobId)
    {
        using var scope = factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ModelGenerationService>().RunAsync(jobId, CancellationToken.None);
        return result.Value ?? throw new InvalidOperationException(result.Error);
    }

    private static async Task<AssetSummary> ImportModelAsync(HttpClient client, string fileName, byte[] bytes)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
        content.Add(file, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = content };
        request.Headers.Add("X-Storyboard-Studio", "1");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AssetSummary>() ?? throw new InvalidOperationException();
    }
}
