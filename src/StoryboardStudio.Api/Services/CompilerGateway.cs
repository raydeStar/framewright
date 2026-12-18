using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>What the Reference Asset Compiler can do on this workstation right now.</summary>
/// <param name="Blender">The Blender the compiler reports, in its own answer.</param>
/// <param name="BlenderInstall">The Blender this studio handed it, and how it was found.</param>
public sealed record CompilerCapabilities(
    bool Installed,
    bool Commissioned,
    string? Version,
    string? Checkout,
    string? Blender,
    IReadOnlyList<CompilerStage> Stages,
    string? Detail = null,
    string? StudioTree = null,
    BlenderInstallSummary? BlenderInstall = null)
{
    public bool CanRun(string stage) =>
        Installed && Stages.Any(candidate => candidate.Stage == stage && candidate.Available);

    public static CompilerCapabilities Absent(string detail, BlenderInstallSummary? blender = null) =>
        new(false, false, null, null, null, [], detail, BlenderInstall: blender);
}

/// <summary>
/// What <c>rac budget</c> said one asset should cost, field for field. The
/// decision is the compiler's; this is only its answer, read.
/// </summary>
public sealed record CompilerBudgetSuggestion(
    TriangleBudgetState State, string? Detail,
    string? Role = null, string? RoleReason = null, string? SizeClass = null, double? LongestMetres = null,
    int? TriangleBudget = null, double? MaximumP99Metres = null, double? MaximumMaxMetres = null,
    int[]? Ladder = null, string? Summary = null)
{
    public const string Schema = "reference-asset-compiler.triangle-budget.v1";
}

/// <param name="Options">
/// The options the stage says it takes, in the compiler's own spelling
/// (<c>asset_name</c>, <c>role</c>). What a stage accepts is the compiler's to
/// say, so a newer behaviour is detected from its answer rather than assumed.
/// </param>
/// <param name="Accepts">
/// The request schemas the stage says it reads, such as
/// <c>reference-asset-compiler.interaction-request.v1</c>. A caller that writes
/// a request checks its schema is listed here, so a compiler that cannot read
/// it is reported unavailable instead of being sent something it will refuse.
/// </param>
public sealed record CompilerStage(
    string Stage, string Runner, string Summary, string Produces, bool Available, string[] Missing,
    CompilerSize[]? Sizes = null, string OutputSuffix = ".glb",
    CompilerColour[]? Colours = null, string[]? Options = null, string[]? Accepts = null);

/// <summary>One colour a stage will accept, as the compiler describes it.</summary>
public sealed record CompilerColour(string Colour, string Description);

/// <summary>
/// One size a stage will accept, as the compiler describes it. The vocabulary
/// and the metres behind it belong to the compiler; this studio offers what it
/// is told and keeps no list of its own.
/// </summary>
public sealed record CompilerSize(string Size, string Description, double Metres);

/// <summary>What one stage run produced, or why it did not.</summary>
public sealed record CompilerStageRun(
    bool Ok, string Stage, int ExitCode, double Seconds,
    string? PayloadPath, string? ReceiptJson, string? Error, IReadOnlyList<string> Log);

public sealed record CompilerAnimationExport(byte[]? Content, string? Error);

/// <summary>
/// The one place this studio talks to the Reference Asset Compiler.
///
/// The compiler owns geometry, rigs and clips; this studio owns the library,
/// the scenes and the review. So nothing here re-derives a verdict: it names a
/// stage, waits, and reads the receipt the compiler wrote. Everything about
/// where the compiler lives, which Blender it uses, and whether the route is
/// commissioned at all stays behind this interface, which is also what lets the
/// application be proved end to end against controlled output rather than a GPU.
/// </summary>
public interface ICompilerGateway
{
    Task<CompilerCapabilities> DescribeAsync(CancellationToken cancellationToken);

    Task<CompilerAnimationExport> ExportAnimationsAsync(
        string sourcePath, IReadOnlyList<string> clips, CancellationToken cancellationToken);

    Task<CompilerStageRun> RunStageAsync(
        string stage, string sourcePath, string outputPath, string reportPath,
        CancellationToken cancellationToken,
        // A sequence of pairs rather than a dictionary, because some stages
        // take an option more than once: naming four parts of a model and the
        // surface each should be is four --assign, and a dictionary can only
        // hold the last of them.
        IEnumerable<KeyValuePair<string, string>>? options = null);

    /// <summary>
    /// Asks the compiler what an asset of this name and real size should cost
    /// at runtime. A question rather than a stage: it needs no Blender, runs
    /// nothing on a GPU, and is answered in about a second.
    /// </summary>
    Task<CompilerBudgetSuggestion> SuggestTriangleBudgetAsync(
        string name, IReadOnlyList<double> dimensions, CancellationToken cancellationToken);
}

/// <summary>
/// Drives the compiler's own `rac run-stage` command, so this studio binds to a
/// stage name rather than to a file layout it does not own.
/// </summary>
public sealed class CompilerGateway(
    IConfiguration configuration, TimeProvider timeProvider, IBlenderLocator blenderLocator) : ICompilerGateway
{
    private const string Section = "Integrations:ReferenceAssetCompiler";

    private string Executable => configuration.GetValue($"{Section}:Executable", "rac") ?? "rac";
    private string? Checkout => Trimmed(configuration.GetValue<string>($"{Section}:CheckoutPath"));

    /// <summary>
    /// The studio tree holding the geometry weights and their environment. It
    /// is a separate install from the compiler checkout, and most workstations
    /// have the one without the other, which is exactly why the compiler is
    /// told where it is rather than left to find it. Unset is an ordinary
    /// answer: the compiler then reports geometry as unavailable, by name.
    /// </summary>
    private string? StudioTree => Trimmed(configuration.GetValue<string>($"{Section}:StudioTreePath"));

    /// <summary>
    /// False until the artist commissions the route, exactly as provider
    /// submission is. An uncommissioned route still reports what it could do.
    /// </summary>
    private bool Commissioned => configuration.GetValue($"{Section}:SubmissionEnabled", false);

    private TimeSpan Timeout => TimeSpan.FromMinutes(
        Math.Clamp(configuration.GetValue($"{Section}:StageTimeoutMinutes", 60), 1, 600));

    /// <summary>
    /// The section pass runs the painter once a section, up to twelve times.
    /// Each run took about two minutes on the workstation that proved it, but
    /// the stage allows each one fifty, and a busier or slower GPU spends more
    /// of that; an hour, which is ample for every other stage and is also the
    /// compiler's own default, could end it partway through a model that was
    /// going to finish. It gets four hours unless the artist says otherwise,
    /// and the compiler is told the same limit, so neither side gives up on it
    /// before the other.
    /// </summary>
    private const string SectionsStage = "paint-sections";

    private TimeSpan SectionsTimeout => TimeSpan.FromMinutes(
        Math.Clamp(configuration.GetValue($"{Section}:SectionsStageTimeoutMinutes", 240), 1, 1440));

    private TimeSpan TimeoutFor(string stage) => stage == SectionsStage ? SectionsTimeout : Timeout;

    public async Task<CompilerAnimationExport> ExportAnimationsAsync(
        string sourcePath, IReadOnlyList<string> clips, CancellationToken cancellationToken)
    {
        var output = Path.Combine(Path.GetTempPath(), $"framewright-clips-{Guid.NewGuid():N}.glb");
        try
        {
            var arguments = new List<string> { "export-animations", sourcePath, output };
            foreach (var clip in clips) { arguments.Add("--clip"); arguments.Add(clip); }
            var run = await RunAsync(arguments, TimeSpan.FromSeconds(90), cancellationToken);
            if (!run.Started || run.ExitCode != 0 || !File.Exists(output))
                return new(null, Tail(run.StandardError) ??
                    "The Reference Asset Compiler could not export these animations.");
            return new(await File.ReadAllBytesAsync(output, cancellationToken), null);
        }
        finally
        {
            if (File.Exists(output)) File.Delete(output);
        }
    }

    private readonly Lock describeGate = new();
    private Task<CompilerCapabilities>? describing;

    /// <summary>
    /// Opening a model asks the compiler what it can do from several places at
    /// once, and each question started the compiler twice. Questions asked while
    /// an answer is on its way now share that one answer. Nothing is kept after it
    /// arrives: the next question starts the compiler afresh, so an update to the
    /// compiler or its settings is seen as soon as it would have been before.
    /// </summary>
    public Task<CompilerCapabilities> DescribeAsync(CancellationToken cancellationToken)
    {
        Task<CompilerCapabilities> answer;
        lock (describeGate)
        {
            if (describing is null || describing.IsCompleted) describing = Task.Run(DescribeOnceAsync);
            answer = describing;
        }
        // The shared run belongs to no one caller, so one caller giving up stops
        // only its own wait. The run itself is bounded by its process timeouts.
        return answer.WaitAsync(cancellationToken);
    }

    private async Task<CompilerCapabilities> DescribeOnceAsync()
    {
        var cancellationToken = CancellationToken.None;
        var blender = await blenderLocator.LocateAsync(cancellationToken);
        var arguments = new List<string> { "run-stage", "--list" };
        AddLocations(arguments, blender);

        var run = await RunAsync(arguments, TimeSpan.FromSeconds(60), cancellationToken);
        if (!run.Started)
            return CompilerCapabilities.Absent(
                $"The Reference Asset Compiler was not found. Configure {Section}:Executable, or install it with pip.",
                blender);
        if (run.ExitCode != 0)
        {
            // An installed compiler that predates run-stage is a version skew,
            // not a missing tool, and saying so is the difference between
            // "install it" and "update it".
            var complaint = (run.StandardError ?? "") + (run.StandardOutput ?? "");
            if (complaint.Contains("invalid choice", StringComparison.OrdinalIgnoreCase)
                && complaint.Contains("run-stage", StringComparison.OrdinalIgnoreCase))
                return CompilerCapabilities.Absent(
                    "The installed Reference Asset Compiler is older than this studio needs: it has no "
                    + "run-stage command. Update it from a checkout with pip install -e .", blender);
            return CompilerCapabilities.Absent(
                $"The compiler refused to describe itself: {Tail(run.StandardError) ?? $"exit code {run.ExitCode}"}",
                blender);
        }

        try
        {
            using var document = JsonDocument.Parse(run.StandardOutput);
            var root = document.RootElement;
            var stages = root.TryGetProperty("stages", out var listed) && listed.ValueKind == JsonValueKind.Array
                ? listed.EnumerateArray().Select(stage => new CompilerStage(
                    stage.GetProperty("stage").GetString() ?? "",
                    stage.TryGetProperty("runner", out var runner) ? runner.GetString() ?? "" : "",
                    stage.TryGetProperty("summary", out var summary) ? summary.GetString() ?? "" : "",
                    stage.TryGetProperty("produces", out var produces) ? produces.GetString() ?? "" : "",
                    stage.TryGetProperty("available", out var available) && available.ValueKind == JsonValueKind.True,
                    stage.TryGetProperty("missing", out var missing) && missing.ValueKind == JsonValueKind.Array
                        ? [.. missing.EnumerateArray().Select(item => item.GetString() ?? "")]
                        : [],
                    stage.TryGetProperty("sizes", out var sizes) && sizes.ValueKind == JsonValueKind.Array
                        ? [.. sizes.EnumerateArray().Select(size => new CompilerSize(
                            Text(size, "size") ?? "", Text(size, "description") ?? "",
                            size.TryGetProperty("metres", out var metres) ? metres.GetDouble() : 0))]
                        : null,
                    Text(stage, "output_suffix") ?? ".glb",
                    stage.TryGetProperty("colours", out var colours) && colours.ValueKind == JsonValueKind.Array
                        ? [.. colours.EnumerateArray().Select(colour => new CompilerColour(
                            Text(colour, "colour") ?? "", Text(colour, "description") ?? ""))]
                        : null,
                    stage.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array
                        ? [.. options.EnumerateArray()
                            .Where(option => option.ValueKind == JsonValueKind.String)
                            .Select(option => option.GetString() ?? "")]
                        : null,
                    stage.TryGetProperty("accepts", out var accepts) && accepts.ValueKind == JsonValueKind.Array
                        ? [.. accepts.EnumerateArray()
                            .Where(schema => schema.ValueKind == JsonValueKind.String)
                            .Select(schema => schema.GetString() ?? "")]
                        : null)).ToArray()
                : [];

            return new CompilerCapabilities(
                Installed: true,
                Commissioned: Commissioned,
                Version: await VersionAsync(cancellationToken),
                Checkout: Text(root, "checkout"),
                Blender: Text(root, "blender"),
                Stages: stages,
                StudioTree: Text(root, "legacy_root"),
                BlenderInstall: blender);
        }
        catch (JsonException)
        {
            return CompilerCapabilities.Absent("The compiler's capability report could not be read as JSON.", blender);
        }
    }

    public async Task<CompilerBudgetSuggestion> SuggestTriangleBudgetAsync(
        string name, IReadOnlyList<double> dimensions, CancellationToken cancellationToken)
    {
        if (dimensions.Count != 3)
            return new CompilerBudgetSuggestion(TriangleBudgetState.Refused,
                "A budget is decided from three measured dimensions, and this model has none.");

        // "--name=value" rather than two arguments, so a name that starts with
        // a dash is read as a name rather than as an option nobody meant.
        var arguments = new List<string> { "budget", $"--name={name}", "--dims" };
        arguments.AddRange(dimensions.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)));

        var run = await RunAsync(arguments, TimeSpan.FromSeconds(30), cancellationToken);
        if (!run.Started)
            return new CompilerBudgetSuggestion(TriangleBudgetState.NotInstalled,
                "The Reference Asset Compiler was not found, so nothing can suggest a budget.");

        if (run.ExitCode != 0)
        {
            // The same version skew as a compiler without run-stage, and the
            // same difference: this one needs updating, not installing.
            var complaint = run.StandardError + run.StandardOutput;
            if (complaint.Contains("invalid choice", StringComparison.OrdinalIgnoreCase)
                && complaint.Contains("budget", StringComparison.OrdinalIgnoreCase))
                return new CompilerBudgetSuggestion(TriangleBudgetState.Outdated,
                    "The installed Reference Asset Compiler is older than this: it has no budget command, so it "
                    + "cannot choose a budget itself. Enter one, or update the compiler.");
            return new CompilerBudgetSuggestion(TriangleBudgetState.Refused,
                Tail(run.StandardError)?.Replace("RAC_ERROR ", "", StringComparison.Ordinal)
                ?? $"The compiler could not suggest a budget (exit code {run.ExitCode}).");
        }

        try
        {
            using var document = JsonDocument.Parse(run.StandardOutput);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "schema") != CompilerBudgetSuggestion.Schema)
                return new CompilerBudgetSuggestion(TriangleBudgetState.Refused,
                    "The compiler answered, but not with a triangle budget this studio can read.");
            return new CompilerBudgetSuggestion(
                TriangleBudgetState.Decided, null,
                Role: Text(root, "role"),
                RoleReason: Text(root, "role_reason"),
                SizeClass: Text(root, "size_class"),
                LongestMetres: Number(root, "longest_m"),
                // Null for a character, which the compiler budgets by its rig
                // route instead; that is an answer, not a missing one.
                TriangleBudget: root.TryGetProperty("triangle_budget", out var budget)
                                && budget.ValueKind == JsonValueKind.Number && budget.TryGetInt32(out var count)
                    ? count : null,
                MaximumP99Metres: Number(root, "maximum_p99_m"),
                MaximumMaxMetres: Number(root, "maximum_max_m"),
                Ladder: root.TryGetProperty("ladder", out var ladder) && ladder.ValueKind == JsonValueKind.Array
                    ? [.. ladder.EnumerateArray()
                        .Where(rung => rung.ValueKind == JsonValueKind.Number && rung.TryGetInt32(out _))
                        .Select(rung => rung.GetInt32())]
                    : [],
                Summary: Text(root, "summary"));
        }
        catch (JsonException)
        {
            return new CompilerBudgetSuggestion(TriangleBudgetState.Refused,
                "The compiler's budget could not be read as JSON.");
        }
    }

    /// <summary>
    /// Where the compiler's pieces are, told rather than left for it to find.
    /// A Blender this studio found is passed exactly the way a configured one
    /// always was, so the receipt names the executable either way.
    /// </summary>
    private void AddLocations(List<string> arguments, BlenderInstallSummary blender)
    {
        if (Checkout is { } checkout) { arguments.Add("--repo-root"); arguments.Add(checkout); }
        if (blender.Executable is { } executable) { arguments.Add("--blender"); arguments.Add(executable); }
        if (StudioTree is { } studio) { arguments.Add("--legacy-root"); arguments.Add(studio); }
    }

    public async Task<CompilerStageRun> RunStageAsync(
        string stage, string sourcePath, string outputPath, string reportPath,
        CancellationToken cancellationToken,
        IEnumerable<KeyValuePair<string, string>>? options = null)
    {
        var arguments = new List<string>
        {
            "run-stage", stage,
            "--source", sourcePath, "--output", outputPath, "--report", reportPath,
        };
        // Options are passed through by name rather than interpreted here. The
        // compiler owns what a stage accepts and what each setting means; a
        // studio that second-guessed either would be keeping a second copy of
        // somebody else's contract.
        foreach (var (name, value) in options ?? [])
        {
            arguments.Add("--" + name);
            // An empty value is a switch rather than a setting. Passing "" as
            // its argument would make the compiler read the next flag as this
            // one's value, which fails in a way that names the wrong option.
            if (value.Length > 0) arguments.Add(value);
        }
        AddLocations(arguments, await blenderLocator.LocateAsync(cancellationToken));
        var timeout = TimeoutFor(stage);
        if (stage == SectionsStage)
        {
            // run-stage's own limit, which otherwise stays at its default hour.
            arguments.Add("--timeout");
            arguments.Add(((int)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        }

        var started = timeProvider.GetTimestamp();
        var run = await RunAsync(arguments, timeout, cancellationToken);
        var seconds = Math.Round(timeProvider.GetElapsedTime(started).TotalSeconds, 3);
        if (!run.Started)
            return new CompilerStageRun(false, stage, -1, seconds, null, null,
                "The Reference Asset Compiler could not be started.", []);

        // The compiler answers in one JSON payload carrying its own receipt, so
        // a caller reads one answer rather than an answer and then a file.
        string? receipt = null;
        string? reason = null;
        try
        {
            using var document = JsonDocument.Parse(run.StandardOutput);
            if (document.RootElement.TryGetProperty("receipt", out var payload))
                receipt = payload.GetRawText();
            if (document.RootElement.TryGetProperty("error", out var reported))
                reason = reported.GetString();
        }
        catch (JsonException)
        {
            reason ??= "The compiler's stage report could not be read as JSON.";
        }

        // The compiler's own words first. Every stage refuses by naming what it
        // refused and why -- glass it cannot see through, a part too large to be
        // debris, a budget that would not reduce anything -- and the generic
        // fallback was winning over all of it, so an artist was told "the stage
        // exited with code 1" and nothing else. That is the message those
        // refusals were written to replace.
        string? error = run.ExitCode == 0 && receipt is not null
            ? null
            : reason ?? Tail(run.StandardError) ?? $"The stage exited with code {run.ExitCode}.";

        var ok = run.ExitCode == 0 && receipt is not null;
        return new CompilerStageRun(ok, stage, run.ExitCode, seconds,
            ok ? outputPath : null, receipt, ok ? null : error ?? "The stage produced no receipt.",
            [.. Lines(run.StandardOutput).TakeLast(10), .. Lines(run.StandardError).TakeLast(10)]);
    }

    private async Task<string?> VersionAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(["--version"], TimeSpan.FromSeconds(30), cancellationToken);
        return run.Started && run.ExitCode == 0 ? run.StandardOutput.Trim() : null;
    }

    private async Task<(bool Started, int ExitCode, string StandardOutput, string StandardError)> RunAsync(
        IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo
        {
            FileName = Executable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) return (false, -1, "", "");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return (false, -1, "", error.Message);
        }

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var failure = process.StandardError.ReadToEndAsync(cancellationToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A stage that overran is left alone rather than half-killed: the
            // caller is told it did not finish, and the compiler's own receipt
            // stays the record of what happened.
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return (true, -2, await output, $"The stage did not finish within {timeout.TotalMinutes:0} minutes.");
        }
        return (true, process.ExitCode, await output, await failure);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string[] Lines(string? text) =>
        (text ?? "").Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToArray();

    private static string? Tail(string? text)
    {
        var lines = Lines(text);
        return lines.Length == 0 ? null : string.Join(" ", lines.TakeLast(3));
    }
}
