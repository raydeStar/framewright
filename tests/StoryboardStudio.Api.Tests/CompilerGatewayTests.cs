using Microsoft.Extensions.Configuration;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// The studio's one door to the Reference Asset Compiler. A missing compiler,
/// an outdated one, and one that answers nonsense are three different answers,
/// and an artist deserves to be told which. Nothing here runs a stage: this is
/// the capability question, which is the one that has to be answered before any
/// work is queued.
/// </summary>
public sealed class CompilerGatewayTests
{
    /// <summary>
    /// A stand-in compiler, so the gateway's own behaviour is tested rather than
    /// whichever compiler happens to be installed on the machine running this.
    /// </summary>
    private sealed class StubCompiler : IDisposable
    {
        public required string Path { get; init; }

        public void Dispose()
        {
            foreach (var leftover in new[] { Path, Path + ".args" })
            {
                try { File.Delete(leftover); } catch (IOException) { }
            }
        }
    }

    private static StubCompiler Stub(params string[] lines)
    {
        var path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"rac-stub-{Guid.NewGuid():N}.cmd");
        // CRLF: a batch file is read line by line by cmd itself, and one
        // written with bare newlines runs some lines and silently mangles
        // others — a redirect on the first line is where it shows.
        File.WriteAllText(path, "@echo off\r\n" + string.Join("\r\n", lines) + "\r\n");
        return new StubCompiler { Path = path };
    }

    /// <summary>A Blender that has already been found, or not, without looking.</summary>
    private sealed class FixedBlenderLocator(BlenderInstallSummary answer) : IBlenderLocator
    {
        public Task<BlenderInstallSummary> LocateAsync(CancellationToken cancellationToken) => Task.FromResult(answer);
    }

    private static readonly BlenderInstallSummary NoBlender =
        new(null, null, "none", "not found", BlenderLocator.OverrideAdvice, "No Blender was found.");

    private static CompilerGateway Gateway(params (string Key, string Value)[] settings) =>
        Gateway(NoBlender, settings);

    private static CompilerGateway Gateway(BlenderInstallSummary blender, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting =>
                new KeyValuePair<string, string?>($"Integrations:ReferenceAssetCompiler:{setting.Key}", setting.Value)))
            .Build();
        return new CompilerGateway(configuration, TimeProvider.System, new FixedBlenderLocator(blender));
    }

    /// <summary>
    /// A stand-in that writes each command line it is given to a log, then waits
    /// until the test releases it, so the test decides when an answer arrives
    /// rather than racing a clock.
    /// </summary>
    private static (StubCompiler Compiler, string Log, string Release) HeldStub()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"rac-held-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var log = System.IO.Path.Combine(root, "calls.log");
        var release = System.IO.Path.Combine(root, "release");
        var compiler = Stub(
            $"echo %1 %2>> \"{log}\"",
            ":held",
            $"if not exist \"{release}\" (ping -n 2 -w 100 127.0.0.1 >nul & goto held)",
            "if \"%1\"==\"--version\" (echo rac 9.9.9& exit /b 0)",
            "echo {\"ok\": true, \"stages\": [{\"stage\": \"browser-payload\", \"available\": true}]}");
        return (compiler, log, release);
    }

    [Fact]
    public async Task QuestionsAskedTogetherShareOneAnswerAndTheNextQuestionAsksAgain()
    {
        var (compiler, log, release) = HeldStub();
        using (compiler)
        {
            var gateway = Gateway(("Executable", compiler.Path));
            using var impatient = new CancellationTokenSource();

            // Four parts of the page ask at once while the compiler is still answering.
            var asked = Enumerable.Range(0, 4).Select(_ => gateway.DescribeAsync(CancellationToken.None)).ToArray();
            var givesUp = gateway.DescribeAsync(impatient.Token);
            impatient.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => givesUp);
            Assert.All(asked, question => Assert.False(question.IsCompleted));

            File.WriteAllText(release, "");
            var answers = await Task.WhenAll(asked);

            // One caller giving up did not stop the others, and they all got the same answer.
            Assert.All(answers, answer => Assert.True(answer.CanRun("browser-payload")));
            Assert.All(answers, answer => Assert.Same(answers[0], answer));
            Assert.Equal(["run-stage --list", "--version"], File.ReadAllLines(log).Select(line => line.Trim()));

            // Nothing is kept once the answer arrives: the next question starts the compiler again.
            await gateway.DescribeAsync(CancellationToken.None);
            Assert.Equal(2, File.ReadAllLines(log).Count(line => line.Trim() == "run-stage --list"));
        }
        Directory.Delete(System.IO.Path.GetDirectoryName(log)!, recursive: true);
    }

    [Fact]
    public async Task ACompilerThatIsNotInstalledIsNamedAsMissingRatherThanAsBroken()
    {
        var gateway = Gateway(("Executable", "rac-that-is-not-installed-anywhere"));

        var capabilities = await gateway.DescribeAsync(CancellationToken.None);

        Assert.False(capabilities.Installed);
        Assert.False(capabilities.Commissioned);
        Assert.Empty(capabilities.Stages);
        Assert.Contains("not found", capabilities.Detail, StringComparison.OrdinalIgnoreCase);
        // A missing tool cannot run anything, and says so rather than throwing.
        Assert.False(capabilities.CanRun("browser-payload"));
    }

    [Fact]
    public async Task ACompilerOlderThanThisStudioIsToldToUpdateRatherThanToInstall()
    {
        // A compiler that predates run-stage answers exactly like this, because
        // that is what argparse says about a subcommand it has never heard of.
        // An installed-but-old tool is a different problem from a missing one,
        // and the difference is "update it" rather than "install it".
        using var outdated = Stub(
            "echo usage: rac [-h] {new,plan,promote,audit} ... 1>&2",
            "echo rac: error: argument command: invalid choice: 'run-stage' 1>&2",
            "exit /b 2");

        var capabilities = await Gateway(("Executable", outdated.Path)).DescribeAsync(CancellationToken.None);

        Assert.False(capabilities.Installed);
        Assert.False(capabilities.CanRun("browser-payload"));
        Assert.Contains("older", capabilities.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("run-stage", capabilities.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACompilerThatAnswersNonsenseIsNotTreatedAsCapable()
    {
        using var confused = Stub("echo not json at all");

        var capabilities = await Gateway(("Executable", confused.Path)).DescribeAsync(CancellationToken.None);

        Assert.False(capabilities.Installed);
        Assert.Empty(capabilities.Stages);
        Assert.Contains("JSON", capabilities.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AStageThatIsAvailableIsReportedAsRunnable()
    {
        // The capability answer the real compiler gives, so the parsing is
        // exercised rather than assumed.
        using var capable = Stub(
            "echo {\"ok\": true, \"checkout\": \"C:/checkout\", \"blender\": \"C:/blender.exe\", "
            + "\"stages\": [{\"stage\": \"browser-payload\", \"runner\": \"blender\", "
            + "\"summary\": \"Export a browser GLB.\", \"produces\": \"reference-asset-compiler.browser-payload.v1\", "
            + "\"available\": true, \"missing\": []}]}");

        var capabilities = await Gateway(("Executable", capable.Path)).DescribeAsync(CancellationToken.None);

        Assert.True(capabilities.Installed);
        Assert.Equal("C:/checkout", capabilities.Checkout);
        Assert.Equal("C:/blender.exe", capabilities.Blender);
        Assert.True(capabilities.CanRun("browser-payload"));
        Assert.Equal("reference-asset-compiler.browser-payload.v1", capabilities.Stages[0].Produces);
        // Capability is not permission: the route is still uncommissioned.
        Assert.False(capabilities.Commissioned);
    }

    [Fact]
    public async Task AStageThatIsMissingItsToolsIsReportedAsNotRunnable()
    {
        using var unequipped = Stub(
            "echo {\"ok\": true, \"checkout\": null, \"blender\": null, "
            + "\"stages\": [{\"stage\": \"browser-payload\", \"runner\": \"blender\", \"summary\": \"\", "
            + "\"produces\": \"\", \"available\": false, \"missing\": [\"checkout\", \"blender\"]}]}");

        var capabilities = await Gateway(("Executable", unequipped.Path)).DescribeAsync(CancellationToken.None);

        Assert.True(capabilities.Installed);
        Assert.False(capabilities.CanRun("browser-payload"));
        Assert.Equal(["checkout", "blender"], capabilities.Stages[0].Missing);
    }

    [Fact]
    public async Task AnUncommissionedRouteStillReportsWhatItCouldDo()
    {
        // Submission defaults to false, as provider submission does. The
        // capability answer is separate from the permission to use it.
        var gateway = Gateway(("Executable", "rac-that-is-not-installed-anywhere"));
        var capabilities = await gateway.DescribeAsync(CancellationToken.None);

        Assert.False(capabilities.Commissioned);
        Assert.NotNull(capabilities.Detail);
    }

    [Fact]
    public async Task RunningAStageWithoutACompilerFailsWithAReasonAndNoReceipt()
    {
        var gateway = Gateway(("Executable", "rac-that-is-not-installed-anywhere"));

        var run = await gateway.RunStageAsync(
            "browser-payload", "source.fbx", "payload.glb", "report.json",
            CancellationToken.None);

        Assert.False(run.Ok);
        Assert.Null(run.ReceiptJson);
        Assert.Null(run.PayloadPath);
        Assert.False(string.IsNullOrWhiteSpace(run.Error));
    }

    /// <summary>
    /// The geometry route needs weights and an environment that are a separate
    /// install from the compiler checkout. The compiler is told where they are
    /// rather than left to find them, because a guessed tree is a different set
    /// of weights from the one an asset was gated with, and nothing in a
    /// receipt would show the difference.
    /// </summary>
    [Fact]
    public async Task TheStudioTreeIsPassedToTheCompilerWhenOneIsConfigured()
    {
        // The stub records its arguments beside itself rather than reporting
        // them in its JSON: they contain quotes and backslashes, which is
        // exactly what makes smuggling them through the answer unreliable.
        // Appended, not overwritten: describing also asks the compiler its
        // version, and the last call would otherwise be the only one recorded.
        using var recording = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"ok\":true,\"stages\":[]}");

        var capabilities = await Gateway(
            ("Executable", recording.Path),
            ("StudioTreePath", @"C:\studio\tree")).DescribeAsync(CancellationToken.None);

        Assert.True(capabilities.Installed);
        var passed = File.ReadAllText(recording.Path + ".args");
        Assert.Contains("--legacy-root", passed, StringComparison.Ordinal);
        Assert.Contains(@"C:\studio\tree", passed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunningAStageAlsoNamesTheStudioTree()
    {
        using var recording = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"ok\":true,\"stage\":\"geometry\",\"exit_code\":0,\"seconds\":1}");

        var run = await Gateway(
            ("Executable", recording.Path),
            ("StudioTreePath", @"C:\studio\tree")).RunStageAsync(
                "geometry", "reference.png", "candidate.glb", "receipt.json",
                CancellationToken.None);

        // Describing and running must agree about which tree is in use, or the
        // capability answer describes a machine the run does not happen on.
        // The run itself is not asserted to have succeeded: this stub writes no
        // receipt, and a run with no receipt is correctly not a success.
        Assert.False(run.Ok);
        var passed = File.ReadAllText(recording.Path + ".args");
        Assert.Contains("--legacy-root", passed, StringComparison.Ordinal);
        Assert.Contains(@"C:\studio\tree", passed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaintingInSectionsIsGivenLongerThanAnHourAndTheCompilerIsToldSo()
    {
        // Up to 48 painter runs of a few minutes each can outlast the hour
        // every other stage gets, and the compiler's own default hour with it.
        using var recording = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"ok\":true,\"stage\":\"paint-sections\",\"exit_code\":0,\"seconds\":1}");

        await Gateway(("Executable", recording.Path)).RunStageAsync(
            "paint-sections", "painted.glb", "sections.glb", "receipt.json", CancellationToken.None);
        var sections = File.ReadAllText(recording.Path + ".args");
        Assert.Contains("--timeout 14400", sections, StringComparison.Ordinal);

        File.Delete(recording.Path + ".args");
        await Gateway(("Executable", recording.Path), ("SectionsStageTimeoutMinutes", "300")).RunStageAsync(
            "paint-sections", "painted.glb", "sections.glb", "receipt.json", CancellationToken.None);
        Assert.Contains("--timeout 18000", File.ReadAllText(recording.Path + ".args"), StringComparison.Ordinal);

        // Every other stage keeps the limit it had, and the compiler's default.
        File.Delete(recording.Path + ".args");
        await Gateway(("Executable", recording.Path)).RunStageAsync(
            "texture", "mesh.obj", "painted.glb", "receipt.json", CancellationToken.None);
        Assert.DoesNotContain("--timeout", File.ReadAllText(recording.Path + ".args"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoStudioTreeIsAnOrdinaryAnswerRatherThanAFailure()
    {
        using var listing = Stub(
            "echo {\"ok\":true,\"legacy_root\":null,\"stages\":[" +
            "{\"stage\":\"geometry\",\"runner\":\"powershell\",\"summary\":\"s\",\"produces\":\"p\"," +
            "\"available\":false,\"missing\":[\"legacy-root\"]}]}");

        var capabilities = await Gateway(("Executable", listing.Path)).DescribeAsync(CancellationToken.None);

        // A workstation without the weights is the common case, and it must
        // read as "this machine cannot do that", not as a broken compiler.
        Assert.True(capabilities.Installed);
        Assert.Null(capabilities.StudioTree);
        Assert.False(capabilities.CanRun("geometry"));
        var geometry = Assert.Single(capabilities.Stages);
        Assert.Equal(["legacy-root"], geometry.Missing);
    }

    [Fact]
    public async Task AConfiguredStudioTreeIsReportedBackFromTheCompilersOwnAnswer()
    {
        using var listing = Stub(
            "echo {\"ok\":true,\"legacy_root\":\"C:\\\\studio\\\\tree\",\"stages\":[" +
            "{\"stage\":\"geometry\",\"runner\":\"powershell\",\"summary\":\"s\",\"produces\":\"p\"," +
            "\"available\":true,\"missing\":[]}]}");

        var capabilities = await Gateway(("Executable", listing.Path)).DescribeAsync(CancellationToken.None);

        // Reported from the compiler's answer rather than echoed back from this
        // studio's configuration: what matters is the tree it actually used.
        Assert.Equal(@"C:\studio\tree", capabilities.StudioTree);
        Assert.True(capabilities.CanRun("geometry"));
    }

    /// <summary>
    /// The compiler does no searching of its own, so a Blender this studio
    /// found has to reach it the same way a configured one always did: as
    /// --blender with the exact path, on describing and on running alike.
    /// </summary>
    [Fact]
    public async Task TheOptionsAStageTakesAreReadFromTheCompilersOwnAnswer()
    {
        // How generation tells a compiler that decides remesh budgets from one
        // that does not: the stage says which options it takes.
        using var listing = Stub(
            "echo {\"ok\":true,\"stages\":[" +
            "{\"stage\":\"remesh\",\"runner\":\"powershell\",\"summary\":\"s\",\"produces\":\"p\"," +
            "\"options\":[\"triangle_budget\",\"asset_name\",\"role\",\"asset_notes\"]," +
            "\"available\":true,\"missing\":[]}," +
            "{\"stage\":\"uv-unwrap\",\"runner\":\"powershell\",\"summary\":\"s\",\"produces\":\"p\"," +
            "\"available\":true,\"missing\":[]}]}");

        var capabilities = await Gateway(("Executable", listing.Path)).DescribeAsync(CancellationToken.None);

        var remesh = capabilities.Stages.Single(stage => stage.Stage == "remesh");
        Assert.Equal(["triangle_budget", "asset_name", "role", "asset_notes"], remesh.Options!);
        // A stage that says nothing about its options has none recorded.
        Assert.Null(capabilities.Stages.Single(stage => stage.Stage == "uv-unwrap").Options);
    }

    [Fact]
    public async Task AFoundBlenderIsPassedExactlyAsAConfiguredOneWouldBe()
    {
        using var recording = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"ok\":true,\"stages\":[]}");
        var found = new BlenderInstallSummary(@"D:\Games\steamapps\common\Blender\blender.exe", "5.2.2 LTS",
            "steam", "found in your Steam library", BlenderLocator.OverrideAdvice, null);
        var gateway = Gateway(found, ("Executable", recording.Path));

        var capabilities = await gateway.DescribeAsync(CancellationToken.None);
        await gateway.RunStageAsync("review-views", "model.glb", "views", "receipt.json", CancellationToken.None);

        var passed = File.ReadAllLines(recording.Path + ".args");
        const string Flag = @"--blender D:\Games\steamapps\common\Blender\blender.exe";
        Assert.Contains(passed, line => line.Contains("--list", StringComparison.Ordinal)
                                        && line.Contains(Flag, StringComparison.Ordinal));
        Assert.Contains(passed, line => line.Contains("review-views", StringComparison.Ordinal)
                                        && line.Contains(Flag, StringComparison.Ordinal));
        // And readiness can say which one, how it was found, and how to change it.
        Assert.Equal(found, capabilities.BlenderInstall);
    }

    [Fact]
    public async Task NoBlenderMeansTheCompilerIsNotHandedOne()
    {
        using var recording = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"ok\":true,\"stages\":[]}");

        var capabilities = await Gateway(("Executable", recording.Path)).DescribeAsync(CancellationToken.None);

        // Not an empty --blender, which the compiler would read as the next
        // flag's value: no flag at all, and the compiler says what is missing.
        Assert.DoesNotContain("--blender", File.ReadAllText(recording.Path + ".args"), StringComparison.Ordinal);
        Assert.True(capabilities.Installed);
        Assert.Equal("none", capabilities.BlenderInstall?.Source);
    }

    [Fact]
    public async Task AMissingCompilerStillSaysWhichBlenderItWouldHaveBeenGiven()
    {
        var found = new BlenderInstallSummary("/usr/bin/blender", "4.2.3 LTS", "system", "found in /usr/bin",
            BlenderLocator.OverrideAdvice, null);

        var capabilities = await Gateway(found, ("Executable", "rac-that-is-not-installed-anywhere"))
            .DescribeAsync(CancellationToken.None);

        Assert.False(capabilities.Installed);
        Assert.Equal("/usr/bin/blender", capabilities.BlenderInstall?.Executable);
    }

    [Fact]
    public async Task ABudgetIsAskedForByNameAndRealSizeAndReadFieldForField()
    {
        using var budget = Stub(
            "echo %* >> \"%~f0.args\"",
            "echo {\"schema\": \"reference-asset-compiler.triangle-budget.v1\", \"role\": \"prop\", "
            + "\"role_reason\": \"nothing in its name or notes marks it as anything but a prop\", "
            + "\"size_class\": \"medium\", \"longest_m\": 1.2, \"triangle_budget\": 10000, "
            + "\"maximum_p99_m\": 0.0039, \"maximum_max_m\": 0.0157, \"ladder\": [10000, 15000, 22500], "
            + "\"summary\": \"A medium prop: about 10,000 triangles.\"}");

        var answer = await Gateway(("Executable", budget.Path)).SuggestTriangleBudgetAsync(
            "Iron-bound chest", [1.2, 0.8, 0.75], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.Decided, answer.State);
        Assert.Equal("prop", answer.Role);
        Assert.Equal("medium", answer.SizeClass);
        Assert.Equal(10_000, answer.TriangleBudget);
        Assert.Equal(1.2, answer.LongestMetres);
        Assert.Equal(0.0039, answer.MaximumP99Metres);
        Assert.Equal(0.0157, answer.MaximumMaxMetres);
        Assert.Equal([10_000, 15_000, 22_500], answer.Ladder!);
        Assert.Equal("A medium prop: about 10,000 triangles.", answer.Summary);
        Assert.Contains("anything but a prop", answer.RoleReason, StringComparison.Ordinal);

        // The name the artist gave it and the size measured from its bytes,
        // in metres, the way the compiler's own command line takes them.
        var passed = File.ReadAllText(budget.Path + ".args");
        Assert.Contains("budget", passed, StringComparison.Ordinal);
        Assert.Contains("--name=Iron-bound chest", passed, StringComparison.Ordinal);
        Assert.Contains("--dims 1.2 0.8 0.75", passed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACharacterIsAnsweredWithNoNumberRatherThanAnInventedOne()
    {
        using var character = Stub(
            "echo {\"schema\": \"reference-asset-compiler.triangle-budget.v1\", \"role\": \"character\", "
            + "\"role_reason\": \"its name says 'npc'\", \"size_class\": \"medium\", \"longest_m\": 1.8, "
            + "\"triangle_budget\": null, \"ladder\": [], "
            + "\"summary\": \"A character takes the rig route; its skeleton profile sets its budget, not this table.\"}");

        var answer = await Gateway(("Executable", character.Path)).SuggestTriangleBudgetAsync(
            "Innkeeper NPC", [0.6, 1.8, 0.4], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.Decided, answer.State);
        Assert.Equal("character", answer.Role);
        Assert.Null(answer.TriangleBudget);
        Assert.Empty(answer.Ladder!);
        Assert.Contains("rig route", answer.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACompilerWithoutTheBudgetCommandIsOutdatedRatherThanMissing()
    {
        // What argparse says about a subcommand it has never heard of.
        using var outdated = Stub(
            "echo usage: rac [-h] {new,plan,run-stage,export-animations} ... 1>&2",
            "echo rac: error: argument command: invalid choice: 'budget' 1>&2",
            "exit /b 2");

        var answer = await Gateway(("Executable", outdated.Path)).SuggestTriangleBudgetAsync(
            "Iron-bound chest", [1.2, 0.8, 0.75], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.Outdated, answer.State);
        Assert.Null(answer.TriangleBudget);
        Assert.Contains("older", answer.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AMissingCompilerSuggestsNothing()
    {
        var answer = await Gateway(("Executable", "rac-that-is-not-installed-anywhere"))
            .SuggestTriangleBudgetAsync("Iron-bound chest", [1.2, 0.8, 0.75], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.NotInstalled, answer.State);
        Assert.Null(answer.TriangleBudget);
    }

    [Fact]
    public async Task ACompilerThatRefusesAModelIsQuotedInItsOwnWords()
    {
        using var refusing = Stub(
            "echo RAC_ERROR An object with no extent has no size to budget for. 1>&2",
            "exit /b 2");

        var answer = await Gateway(("Executable", refusing.Path)).SuggestTriangleBudgetAsync(
            "Flat decal", [0, 0, 0], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.Refused, answer.State);
        Assert.Contains("no size to budget for", answer.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("RAC_ERROR", answer.Detail, StringComparison.Ordinal);
        Assert.Null(answer.TriangleBudget);
    }

    [Fact]
    public async Task AnAnswerThatIsNotABudgetIsNotReadAsOne()
    {
        using var confused = Stub("echo {\"ok\": true, \"stages\": []}");

        var answer = await Gateway(("Executable", confused.Path)).SuggestTriangleBudgetAsync(
            "Iron-bound chest", [1.2, 0.8, 0.75], CancellationToken.None);

        Assert.Equal(TriangleBudgetState.Refused, answer.State);
        Assert.Null(answer.TriangleBudget);
    }
}
