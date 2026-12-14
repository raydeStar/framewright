using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

public sealed record LocalPlanRequest(MusicCompositionDocument Composition, JsonElement? Score = null,
    Guid? CompositionId = null, Guid? ExpectedRevisionId = null);
public sealed record LocalScoreOptions(int Seed, double Room, Dictionary<string, double> Gains,
    double Feeling = .78, bool Glue = true, string Ensemble = "studio", string GuitarTone = "synth",
    string? BankId = null);
public sealed record SketchRequest(int? Tempo = null, string Meter = "4/4");
public sealed record ReferenceWindow(int Frames);
public sealed record LocalScoreStatus(bool Ready, string Detail, string[]? Banks = null, string? BankId = null);
internal sealed record LocalPlan(string Engine, JsonElement Score, string Abc);

/// <summary>Local instruments share the music job, project and immutable revision contracts.
/// Only the administrator chooses an interpreter. A song can provide data, never a command.</summary>
public sealed class LocalScoreService(
    IConfiguration configuration, IWebHostEnvironment environment, StudioDbContext db,
    IProjectScope project, TimeProvider clock, MusicCompositionService compositions, AssetStore assets)
{
    public const string Adapter = "score.cpu";
    private const string Engine = "score-1";
    private static readonly string[] Parts = ["piano", "cello", "guitar", "bass", "drums",
        "violin", "viola", "contrabass", "horn", "flute", "harp", "percussion", "lead"];
    private string Library => configuration["LocalScore:Library"] ?? "";

    private (string? Id, string[] Banks) ReadBank()
    {
        if (!Path.IsPathFullyQualified(Library)) return (null, []);
        var index = new FileInfo(Path.Combine(Library, "framewright-bank.json"));
        try
        {
            if (!index.Exists || index.Length is < 2 or > 4_000_000) return (null, []);
            var raw = File.ReadAllBytes(index.FullName);
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (!root.TryGetProperty("version", out var version) || version.GetInt32() != 1 ||
                !root.TryGetProperty("banks", out var names) || names.ValueKind != JsonValueKind.Array)
                return (null, []);
            var banks = names.EnumerateArray().Select(x => x.GetString())
                .Where(x => x is "chamber" or "orchestra" or "electric").OfType<string>().ToArray();
            return (Convert.ToHexStringLower(SHA256.HashData(raw)), banks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                   or InvalidOperationException or FormatException)
        {
            return (null, []);
        }
    }

    internal static bool UsesBank(LocalScoreOptions settings)
        => settings.Ensemble != "studio" || settings.GuitarTone != "synth";

    public LocalScoreOptions Freeze(LocalScoreOptions settings)
        => settings with { BankId = UsesBank(settings) ? settings.BankId ?? ReadBank().Id : null };

    internal static string? CheckPlayers(LocalScoreOptions settings, string? id, string[] banks)
    {
        if (settings.Ensemble is not ("studio" or "chamber" or "flight" or "concert") ||
            settings.GuitarTone is not ("synth" or "clean" or "crunch" or "drive" or "heavy" or "stack"))
            return "Unknown instrument or guitar selection.";
        if (!UsesBank(settings)) return null;
        if (id is null || settings.BankId != id)
            return "The recorded instruments are unavailable or changed. Refresh the instrument list before rendering.";
        if ((settings.Ensemble == "chamber" && !banks.Contains("chamber")) ||
            (settings.Ensemble is "flight" or "concert" && !banks.Contains("orchestra")) ||
            (settings.GuitarTone != "synth" && !banks.Contains("electric")))
            return "Install the selected recordings on this workstation first.";
        if (settings.Ensemble == "concert" && settings.GuitarTone != "synth")
            return "Choose Flight to include an electric guitar.";
        return null;
    }
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Script = Path.Combine(AppContext.BaseDirectory, "tools", "score", "score_tool.py");
    private static readonly SemaphoreSlim Slot = new(1);
    private string Root => Path.Combine(StudioPaths.ResolveDataRoot(configuration, environment),
        "score", project.ProjectId.ToString("N"));
    private string Python => configuration["LocalScore:Python"] ?? "";

    private string? Unavailable()
    {
        if (!configuration.GetValue<bool>("LocalScore:Enabled"))
            return "Local instruments are off. Enable LocalScore and select the local Python runtime in studio configuration.";
        if (!Path.IsPathFullyQualified(Python) || !File.Exists(Python) || !File.Exists(Script))
            return "The local score runtime or its instrument scripts are missing.";
        return null;
    }

    public async Task<LocalScoreStatus> StatusAsync(CancellationToken token)
    {
        if (Unavailable() is { } problem) return new(false, problem);
        var error = await InvokeAsync("probe", null, null, null, token);
        var bank = ReadBank();
        return error is null ? new(true, "Offline CPU instruments · 48 kHz stereo · 24-bit FLAC", bank.Banks, bank.Id)
            : new(false, error);
    }

    public async Task<RepositoryResult<MusicCompositionSummary>> SaveAsync(LocalPlanRequest input, CancellationToken token)
    {
        if (Unavailable() is { } problem) return RepositoryResult<MusicCompositionSummary>.Unavailable(problem);
        var doc = input.Composition;
        if (doc is null || string.IsNullOrWhiteSpace(doc.Title) || string.IsNullOrWhiteSpace(doc.Description)
            || string.IsNullOrWhiteSpace(doc.Meter) || string.IsNullOrWhiteSpace(doc.Key)
            || doc.Sections is not { Count: > 0 and <= 32 }
            || doc.Sections.Any(s => s is null || string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Type)
                || s.Chords is not { Count: > 0 and <= 128 } || s.Chords.Any(string.IsNullOrWhiteSpace)
                || s.Melody is null || s.Melody.Length > 4000 || !string.IsNullOrWhiteSpace(s.Lyrics))
            || input.CompositionId.HasValue != input.ExpectedRevisionId.HasValue)
            return RepositoryResult<MusicCompositionSummary>.Invalid("Provide a titled instrumental score, valid sections and chords. Save edits against a specific revision.");
        var validation = MusicCompositionService.ValidateDocument(doc);
        if (validation is not null) return RepositoryResult<MusicCompositionSummary>.Invalid(validation);
        var scratch = Path.Combine(Root, ".plan-" + Guid.NewGuid().ToString("N"));
        try
        {
            var error = await InvokeAsync("plan", scratch, input, null, token);
            if (error is not null) return RepositoryResult<MusicCompositionSummary>.Invalid(error);
            var plan = await ReadPlanAsync(Path.Combine(scratch, "out", "plan.json"), token);
            var manifest = JsonSerializer.Serialize(new { engine = Engine, plan.Score }, Json);
            if (input.CompositionId is { } id && input.ExpectedRevisionId is { } expected)
                return await compositions.ReviseAsync(id, new(expected, "Rearranged local performance", doc, plan.Abc), token, manifest);
            return await compositions.CreateAsync(new(doc.Title, doc.Description, doc.Style, null, doc.Tempo, doc.Meter,
                doc.Key, doc.Sections, doc.PerformancePrompt, plan.Abc), token, manifest);
        }
        finally { RemoveScratch(scratch); }
    }

    private static async Task<LocalPlan> ReadPlanAsync(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > 4_000_000) throw new InvalidDataException("Local score is too large.");
        var result = await JsonSerializer.DeserializeAsync<LocalPlan>(stream, Json, token);
        if (result?.Engine != Engine || result.Score.ValueKind != JsonValueKind.Object || string.IsNullOrWhiteSpace(result.Abc))
            throw new InvalidDataException("The local planner returned an incomplete score.");
        return result;
    }

    private static bool HasScore(string manifest, bool needsGuitar)
    {
        try
        {
            using var parsed = JsonDocument.Parse(manifest);
            return parsed.RootElement.ValueKind == JsonValueKind.Object &&
                parsed.RootElement.TryGetProperty("engine", out var id) && id.ValueKind == JsonValueKind.String &&
                id.GetString() == Engine && parsed.RootElement.TryGetProperty("score", out var score) &&
                score.ValueKind == JsonValueKind.Object &&
                (!needsGuitar || (score.TryGetProperty("tracks", out var tracks) && tracks.TryGetProperty("guitar", out _)));
        }
        catch (JsonException) { return false; }
    }

    public async Task<string?> ValidateAsync(Guid revisionId, LocalScoreOptions? options, CancellationToken token)
    {
        if (Unavailable() is { } problem) return problem;
        if (options?.Gains is null || options.Seed < 0 || options.Room is < 0 or > 1 || options.Feeling is < 0 or > 1 ||
            options.Gains.Any(g => !Parts.Contains(g.Key) || g.Value is < -60 or > 12))
            return "Choose a positive seed, room and timing from 0 to 1 and instrument levels from -60 to +12 dB.";
        var manifest = await db.MusicCompositionRevisions.AsNoTracking()
            .Where(x => x.Id == revisionId && x.ProjectId == project.ProjectId)
            .Select(x => x.PlanArtifactManifestJson).SingleOrDefaultAsync(token);
        var bank = ReadBank();
        if (CheckPlayers(options, bank.Id, bank.Banks) is { } error) return error;
        return manifest is not null && HasScore(manifest, options.GuitarTone != "synth") ? null :
            "Save a local arrangement in this project first. An electric amp needs a guitar part.";
    }

    public async Task<RepositoryResult<Guid>> RenderAsync(JobRecord job, RenderMusicRequest request, CancellationToken token)
    {
        if (job.ProjectId != project.ProjectId || job.AdapterId != Adapter || request.Local is null)
            return RepositoryResult<Guid>.Invalid("The frozen local score request does not match this job.");
        if (await ValidateAsync(request.RevisionId, request.Local, token) is { } invalid)
            return RepositoryResult<Guid>.Invalid(invalid);
        await Slot.WaitAsync(token);
        var scratch = Path.Combine(Root, ".render-" + Guid.NewGuid().ToString("N"));
        try
        {
            var previous = await db.MusicRenders.AsNoTracking().SingleOrDefaultAsync(r =>
                r.JobId == job.Id && r.ProjectId == project.ProjectId, token);
            if (previous is not null) return RepositoryResult<Guid>.Ok(previous.AssetId);
            var revision = await db.MusicCompositionRevisions.AsNoTracking()
                .SingleAsync(r => r.ProjectId == project.ProjectId && r.Id == request.RevisionId, token);
            var document = JsonSerializer.Deserialize<MusicCompositionDocument>(revision.CompositionJson, Json)!;
            using var plan = JsonDocument.Parse(revision.PlanArtifactManifestJson);
            var packet = new { score = plan.RootElement.GetProperty("score"), options = request.Local };
            var error = await InvokeAsync("render", scratch, packet, job, token);
            if (error is not null) return RepositoryResult<Guid>.Invalid(error);
            var output = Path.Combine(scratch, "out");
            var receipt = await File.ReadAllTextAsync(Path.Combine(output, "receipt.json"), token);
            using var report = JsonDocument.Parse(receipt);
            var root = report.RootElement;
            var expectedFrames = (long)Math.Round(48000d * 60 * packet.score.GetProperty("beats").GetDouble() / document.Tempo);
            var master = Path.Combine(output, "master.flac");
            await using (var check = File.OpenRead(master))
            {
                var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, token));
                if (root.GetProperty("engine").GetString() != Engine ||
                    root.GetProperty("frames").GetInt64() != expectedFrames ||
                    root.GetProperty("sampleRate").GetInt32() != 48000 ||
                    hash != root.GetProperty("masterSha256").GetString() ||
                    root.GetProperty("levels").GetProperty("outputTruePeakDb").GetDouble() > -1.49)
                    return RepositoryResult<Guid>.Invalid("The local render failed its duration, format, peak or file check.");
            }

            var id = Guid.NewGuid();
            var destination = Path.Combine(Root, id.ToString("N"));
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            RepositoryResult<AssetSummary> imported;
            await using (var audio = File.OpenRead(master))
            {
                var title = new string(document.Title.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-').Take(90).ToArray()).Trim();
                var players = UsesBank(request.Local) ? $" - {request.Local.Ensemble} {request.Local.GuitarTone}" : "";
                if (request.Local.Ensemble == "concert" || request.Local.GuitarTone == "synth")
                    players = players.Replace(" synth", "", StringComparison.Ordinal);
                imported = await assets.ImportGeneratedMediaAsync(audio, $"{title}{players} v{revision.RevisionNumber} {job.Id.ToString("N")[..6]}.flac",
                    "audio/flac", audio.Length, AssetKind.Audio, token, "Local score");
            }
            if (imported.Kind != RepositoryResultKind.Ok || imported.Value is null)
                return new(default, imported.Kind, imported.Error);
            db.MusicRenders.Add(new MusicRenderRecord
            {
                Id = id, ProjectId = project.ProjectId, JobId = job.Id, CompositionRevisionId = revision.Id,
                AssetId = imported.Value.Id, Renderer = "Local score",
                SettingsJson = JsonSerializer.Serialize(new { engine = Engine, compositionHash = revision.ContentHash,
                    settings = request.Local, levels = root.GetProperty("levels"),
                    parts = root.GetProperty("parts").EnumerateObject().Select(p => p.Name).ToArray() }, Json),
                ArtifactManifestJson = receipt, CreatedAt = clock.GetUtcNow()
            });
            await db.SaveChangesAsync(token);
            File.Delete(master); // AssetStore owns the approved container format from this point.
            Directory.Move(output, destination);
            await transaction.CommitAsync(token);
            return RepositoryResult<Guid>.Ok(imported.Value.Id);
        }
        finally { Slot.Release(); RemoveScratch(scratch); }
    }

    public async Task<IResult> InspectAsync(Guid id, ReferenceWindow? window, SketchRequest? sketch, CancellationToken token)
    {
        if (Unavailable() is { } problem) return Results.Problem(problem, statusCode: 503);
        if (window?.Frames is < 19200 or > 17280000)
            return Results.BadRequest(new { error = "Choose a passage between 400 ms and six minutes." });
        var asset = await assets.GetAsync(id, token);
        if (asset is null || asset.ProjectId != project.ProjectId || asset.Kind != nameof(AssetKind.Audio)
            || asset.IsArchived || asset.Bytes > 160_000_000 || assets.StoredFilePath(asset.StoragePath) is not { } path)
            return Results.NotFound();

        // A request carries a project asset ID, never a caller-supplied file path.
        var scratch = Path.Combine(Root, ".meter-" + Guid.NewGuid().ToString("N"));
        await Slot.WaitAsync(token);
        try
        {
            var error = sketch is null
                ? await InvokeAsync("measure", scratch, new { path, window!.Frames }, null, token)
                : await InvokeAsync("sketch", scratch, new { path, sketch.Tempo, sketch.Meter }, null, token);
            if (error is not null) return Results.BadRequest(new { error });
            var levels = await File.ReadAllTextAsync(Path.Combine(scratch, "out", sketch is null ? "levels.json" : "sketch.json"), token);
            return Results.Ok(JsonSerializer.Deserialize<JsonElement>(levels));
        }
        finally { Slot.Release(); RemoveScratch(scratch); }
    }

    public async Task<IResult> ArtifactAsync(Guid id, string file, CancellationToken token)
    {
        if (file is not ("score.mid" or "score.json" or "performance.json" or "receipt.json") && !Parts.Any(p => file == p + ".wav"))
            return Results.NotFound();
        if (!await db.MusicRenders.AsNoTracking().AnyAsync(r => r.Id == id && r.ProjectId == project.ProjectId
                && r.Renderer == "Local score", token)) return Results.NotFound();
        var path = Path.Combine(Root, id.ToString("N"), file);
        if (!File.Exists(path)) return Results.NotFound();
        var mime = file switch { "score.mid" => "audio/midi", "score.json" or "performance.json" or "receipt.json" => "application/json", _ => "audio/wav" };
        return Results.File(path, mime, file, enableRangeProcessing: true);
    }

    private async Task<string?> InvokeAsync(string mode, string? scratch, object? data, JobRecord? job, CancellationToken token)
    {
        var start = new ProcessStartInfo(Python) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8 };
        start.Environment.Remove("FRAMEWRIGHT_BANK");
        if (mode == "render" && Path.IsPathFullyQualified(Library))
            start.Environment["FRAMEWRIGHT_BANK"] = Library;
        foreach (var arg in new[] { "-E", "-B", "-P", "-X", "utf8", Script, mode }) start.ArgumentList.Add(arg);
        if (scratch is not null)
        {
            Directory.CreateDirectory(scratch);
            var path = Path.Combine(scratch, "input.json");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(data, Json), token);
            start.ArgumentList.Add(path);
            start.ArgumentList.Add(Path.Combine(scratch, "out"));
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(mode == "render" ? 1800 : 40));
        using var child = new Process { StartInfo = start };
        try { child.Start(); }
        catch (System.ComponentModel.Win32Exception) { return "Unable to start the configured score runtime."; }
        try
        {
            var stderr = child.StandardError.ReadToEndAsync(limit.Token);
            while (await child.StandardOutput.ReadLineAsync(limit.Token) is { } stage)
            {
                if (job is null || (!Parts.Contains(stage) && stage != "room")) continue;
                job.Phase = stage == "room" ? "Mixing and measuring" : "Playing " + stage;
                job.Progress = stage == "room" ? 90 : Math.Max(job.Progress, 15 + Array.IndexOf(Parts, stage)*6);
                job.LastHeartbeatAt = clock.GetUtcNow();
                await db.SaveChangesAsync(limit.Token);
            }
            await child.WaitForExitAsync(limit.Token);
            var message = (await stderr).Trim();
            if (child.ExitCode == 0) return null;
            return child.ExitCode == 2 && message.Length is > 0 and <= 225 && !message.Contains('\n')
                ? message : "Local score failed. Check Python 3.11+, NumPy, SciPy, SoundFile and free disk space.";
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return "The local score process exceeded its time limit.";
        }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
        }
    }

    private void RemoveScratch(string path)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (parent != Path.GetFullPath(Root) || !Path.GetFileName(path).StartsWith('.')) return;
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { /* A locked temporary file must not turn a completed job into a failed one. */ }
        catch (UnauthorizedAccessException) { }
    }
}
