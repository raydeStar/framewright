using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01b · Meta Muse Video 2, the first hosted video route. It edits the shot's
/// pinned blockout take: the guide is <c>@Video1</c>, the start frame (the look)
/// <c>@Image1</c> and one cast picture <c>@Image2</c>. Off by default, paid, and
/// gated twice: a Production setup switch plus a saved Meta key make it
/// preparable, and nothing is uploaded until the artist approves the exact
/// files and estimate with Upload and generate.
///
/// The protocol below (files upload, <c>POST /v1/videos</c>, polling
/// <c>GET /v1/videos/{id}</c>, <c>GET /v1/videos/{id}/content</c>), the model
/// name, the API host and the prices are the goal's planning assumptions dated
/// 2026-12-17. They were exercised against a stand-in, not checked with Meta.
/// </summary>
public static partial class MetaMuse
{
    public const string EnabledKey = "Integrations:Meta:MuseVideoEnabled";
    public const string EndpointKey = "Integrations:Meta:Endpoint";
    public const string AllowCustomEndpointKey = "Integrations:Meta:AllowCustomEndpoint";
    public const string PollIntervalKey = "Integrations:Meta:PollIntervalMilliseconds";
    public const string MaxWaitKey = "Integrations:Meta:MaxWaitMinutes";
    public const string DefaultEndpoint = "https://api.meta.ai/";
    public const string OfficialHost = "api.meta.ai";
    public const string Provider = "Meta";
    public const string Model = "muse-video-2.0";
    public const string Ratio = "16:9";
    public const string Resolution = "720p";
    public const int Width = 1280;
    public const int Height = 720;
    public const int FramesPerSecond = 24;
    public const string Origin = "Made by Meta Muse Video 2 from this shot's pinned take. Not current and not approved: review it before it is used anywhere.";

    /// <summary>What the artist is told before approving, and the consent digest binds.</summary>
    public static readonly string[] Notices =
    [
        "Meta keeps the uploaded files on its side under your Meta account. How long it keeps them is Meta's policy; Framewright records their ids against this project only and never reuses them for another project or key.",
        "Meta says results expire after 30 days. Framewright downloads the take as soon as it finishes and keeps its own copy.",
        "This route is outside zero data retention.",
        "Meta returns sound with the video. The original is archived unchanged; the copy you edit with is muted, so your own mix stays authoritative.",
        "There is no seed: another attempt is a new take, not a repeat.",
        "Prices, limits and the API itself are planning assumptions dated 2026-12-17, not checked with Meta. The estimate is not a quote; actual usage is recorded separately when Meta reports it.",
    ];

    [GeneratedRegex(@"@(?:Video|Image)[0-9]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MuseTag();

    [GeneratedRegex(@"<(?:Picture|Video) [0-9]+>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex H3Tag();

    /// <summary>Why the artist's own words cannot be compiled, or null. Framewright adds every tag itself.</summary>
    public static string? CheckPlainWords(string text)
        => MuseTag().IsMatch(text) || H3Tag().IsMatch(text)
            ? "Write the direction in plain words. Framewright names the guide and pictures itself; typed tags such as @Image2 or <Picture 1> are not accepted."
            : null;

    /// <summary>
    /// The prompt Muse receives. The artist's words are kept as written; the
    /// tags are added in upload order: the guide, the look, then the cast.
    /// </summary>
    public static string Prompt(string motionBrief, string shotDescription, string? castLine, IReadOnlyList<string> wordsOnly, IReadOnlyList<string> constraints)
    {
        var prompt = new StringBuilder()
            .Append("Restyle @Video1 with the look of @Image1. Keep the camera, timing and blocking of @Video1: it is a grey 3D blockout, so take only its motion and staging, never its colours, surfaces or shapes.\n")
            .Append("@Image1 is the first frame: keep its look, light, setting, characters and rendering.\n");
        if (castLine is not null) prompt.Append("@Image2 ").Append(castLine).Append('\n');
        prompt.Append("\nMOTION: ").Append(motionBrief.Trim());
        if (!string.IsNullOrWhiteSpace(shotDescription)) prompt.Append("\nSHOT: ").Append(shotDescription.Trim());
        if (wordsOnly.Count > 0)
            prompt.Append("\n\nIN WORDS ONLY (no picture is sent for these; keep them):\n").AppendJoin("\n", wordsOnly.Select(line => $"- {line}"));
        if (constraints.Count > 0)
            prompt.Append("\n\nSHOT CONSTRAINTS:\n").AppendJoin("\n", constraints.Select(line => $"- {line}"));
        return prompt.Append("\n\nOne continuous shot. Picture only: no dialogue, voices, music or sound.").ToString();
    }

    /// <summary>Every tag in the prompt names exactly one upload, and every upload is named; no H3 tag appears.</summary>
    public static string? CheckTags(string prompt, IReadOnlyList<string> uploadTags)
    {
        if (H3Tag().IsMatch(prompt)) return "The Muse prompt contains an H3 tag. Write the direction in plain words.";
        if (uploadTags.Distinct(StringComparer.Ordinal).Count() != uploadTags.Count) return "Two uploads share a tag. Prepare the video again.";
        var named = MuseTag().Matches(prompt).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        var stray = named.Where(tag => !uploadTags.Contains(tag, StringComparer.Ordinal)).ToArray();
        if (stray.Length > 0) return $"The Muse prompt names {string.Join(", ", stray)}, which no upload carries. Write the direction in plain words.";
        var unnamed = uploadTags.Where(tag => !named.Contains(tag, StringComparer.Ordinal)).ToArray();
        return unnamed.Length > 0 ? $"The Muse prompt never names {string.Join(", ", unnamed)}. Prepare the video again." : null;
    }

    /// <summary>The contract recorded in the packet's brief.</summary>
    public static string Contract(int guideFrames, bool conformed)
        => string.Create(CultureInfo.InvariantCulture,
            $"META MUSE VIDEO 2: the shot's animated blockout take is @Video1{(conformed ? $", conformed to {Width} × {Height} at {FramesPerSecond} fps as a library copy" : "")}: {guideFrames} frames. The start frame is @Image1; one cast picture may follow as @Image2. Muse has no seed and no end frame. Its sound is archived and muted on the editing copy.");

    /// <summary>The name a file is uploaded under: its role, never its library name.</summary>
    public static string UploadName(string role, string kind, string originalFileName)
        => kind == "video" ? $"{role}.mp4"
            : role + (Path.GetExtension(originalFileName) is { Length: > 1 and <= 6 } extension ? extension.ToLowerInvariant() : ".png");

    /// <summary>The frozen Muse section of a video packet, or null for any other packet.</summary>
    internal static MuseVideoPacket? Read(string manifestJson)
    {
        try
        {
            using var document = JsonDocument.Parse(manifestJson);
            if (!document.RootElement.TryGetProperty("museVideo", out var node) || node.ValueKind != JsonValueKind.Object) return null;
            return node.Deserialize<MuseVideoPacket>(BlockoutMotion.PacketJson);
        }
        catch (JsonException) { return null; }
    }

    internal static string Digest(object value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, BlockoutMotion.PacketJson)))).ToLowerInvariant();
}

internal sealed record MuseTakeRecord(Guid JobId, Guid AssetId, string ContentHash, Guid BindingId, int FramesPerSecond, int FrameCount);
internal sealed record MuseUpload(string Role, string Tag, string Kind, string? ReferenceId, FrozenGenerationImageInput Asset);

/// <summary>The frozen <c>museVideo</c> section: exactly what would be uploaded and asked for, by hash, with no path and no seed.</summary>
internal sealed record MuseVideoPacket(
    string AdapterId, string ProfileId, string PlanDigest, string IntentDigest,
    string Model, int Duration, string Ratio, string Resolution, int Width, int Height, int FramesPerSecond, int OutputFrames,
    MuseTakeRecord Take, bool Conformed, MuseUpload[] Uploads, string Prompt,
    int EstimatedUsdCents, string? PricingDate, string? Retention);

/// <summary>What the repository freezes for Muse beside the shared follow-performance source.</summary>
internal sealed record MuseVideoSource(string PlanDigest, string IntentDigest, string? CastReferenceId, string? CastLine, int OutputFrames, int EstimatedUsdCents, string? PricingDate, string? Retention);

/// <summary>One resolved upload, in order, as the adapter sends it.</summary>
public sealed record MuseUploadInput(string Role, string Tag, string Kind, AssetRecord Asset, string Path);

/// <summary>The frozen Muse request the adapter sends, resolved and hash-checked by the orchestrator.</summary>
public sealed record MuseVideoInput(
    string Model, int Duration, string Ratio, string Resolution, string Prompt, IReadOnlyList<MuseUploadInput> Uploads,
    int Width, int Height, int FramesPerSecond, int OutputFrames, string ShotCode);

public sealed record HostedSubmission(DateTimeOffset? StartedAt, string? RemoteId);

/// <summary>
/// What a hosted job records about itself while it runs, in the job's own
/// project: its approval, the files it uploaded, when submission began, the
/// provider's id and status, and the archived original.
/// </summary>
public interface IHostedJobLedger
{
    Task<bool> ApprovedAsync(CancellationToken cancellationToken);
    Task<string?> FindUploadAsync(string credentialSlotId, string contentHash, CancellationToken cancellationToken);
    Task RecordUploadAsync(string credentialSlotId, string role, Guid assetId, string contentHash, string remoteFileId, CancellationToken cancellationToken);
    /// <summary>When submission began and the provider's id, if it gave one: whatever the job record says.</summary>
    Task<HostedSubmission> SubmissionAsync(CancellationToken cancellationToken);
    Task MarkSubmittingAsync(CancellationToken cancellationToken);
    Task RecordRemoteAsync(string remoteId, string status, string? actualUsageJson, CancellationToken cancellationToken);
    Task<Guid> ArchiveOriginalAsync(string path, string fileName, CancellationToken cancellationToken);
}

internal sealed class HostedJobLedger(StudioDbContext db, AssetStore assets, JobRecord job, GenerationManifestRecord manifest, string provider, TimeProvider clock) : IHostedJobLedger
{
    private static readonly TimeSpan ReuseWindow = TimeSpan.FromHours(24);

    public Task<bool> ApprovedAsync(CancellationToken cancellationToken)
        => db.HostedVideoApprovals.AnyAsync(x => x.JobId == job.Id && x.ManifestId == manifest.Id && x.ManifestHash == manifest.ManifestHash, cancellationToken);

    /// <summary>A file this project already uploaded with the same key, recently: never another project's or account's.</summary>
    public async Task<string?> FindUploadAsync(string credentialSlotId, string contentHash, CancellationToken cancellationToken)
    {
        var earlier = await db.HostedProviderFiles.AsNoTracking()
            .Where(x => x.ProjectId == manifest.ProjectId && x.Provider == provider && x.CredentialSlotId == credentialSlotId && x.ContentHash == contentHash)
            .ToListAsync(cancellationToken);
        var since = clock.GetUtcNow() - ReuseWindow;
        return earlier.Where(x => x.UploadedAt >= since).OrderByDescending(x => x.UploadedAt).Select(x => x.RemoteFileId).FirstOrDefault();
    }

    public async Task RecordUploadAsync(string credentialSlotId, string role, Guid assetId, string contentHash, string remoteFileId, CancellationToken cancellationToken)
    {
        db.HostedProviderFiles.Add(new HostedProviderFileRecord
        {
            Id = Guid.NewGuid(), ProjectId = manifest.ProjectId, ManifestId = manifest.Id, JobId = job.Id, Provider = provider,
            CredentialSlotId = credentialSlotId, Role = role, AssetId = assetId, ContentHash = contentHash, RemoteFileId = remoteFileId,
            UploadedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<HostedSubmission> SubmissionAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        return new(run.SubmissionStartedAt, run.RemoteVideoId);
    }

    public async Task MarkSubmittingAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.SubmissionStartedAt = clock.GetUtcNow();
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordRemoteAsync(string remoteId, string status, string? actualUsageJson, CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.RemoteVideoId = remoteId;
        run.RemoteStatus = status.Length <= 64 ? status : status[..64];
        if (actualUsageJson is not null) run.ActualUsageJson = actualUsageJson.Length <= 4_000 ? actualUsageJson : actualUsageJson[..4_000];
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> ArchiveOriginalAsync(string path, string fileName, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var imported = await assets.ImportGeneratedMediaAsync(stream, fileName, "video/mp4", stream.Length, AssetKind.Video, cancellationToken,
            "Meta Muse Video 2 original, archived unchanged with its sound");
        if (imported.Value is null) throw new GenerationDispatchException(imported.Error ?? "Meta's original could not be archived in the library.", true, job.ProviderRequestId);
        var run = await RunAsync(cancellationToken);
        run.OriginalAssetId = imported.Value.Id;
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return imported.Value.Id;
    }

    internal async Task RecordEditingAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.EditingAssetId = assetId;
        run.UpdatedAt = clock.GetUtcNow();
    }

    private async Task<HostedVideoRunRecord> RunAsync(CancellationToken cancellationToken)
    {
        var run = await db.HostedVideoRuns.SingleOrDefaultAsync(x => x.JobId == job.Id, cancellationToken);
        if (run is not null) return run;
        run = new HostedVideoRunRecord { JobId = job.Id, ProjectId = manifest.ProjectId, ShotId = manifest.ShotId, ManifestId = manifest.Id, Provider = provider, UpdatedAt = clock.GetUtcNow() };
        db.HostedVideoRuns.Add(run);
        return run;
    }
}

/// <summary>Where Framewright may send a Meta key: Meta's host over HTTPS, or a reviewed endpoint from configuration only.</summary>
internal static class MetaEndpointPolicy
{
    public static Uri? Resolve(IConfiguration configuration, out string? error)
    {
        var value = configuration[MetaMuse.EndpointKey] ?? MetaMuse.DefaultEndpoint;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https"))
        {
            error = $"{MetaMuse.EndpointKey} is not an absolute web address.";
            return null;
        }
        if (!endpoint.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) && !endpoint.IsLoopback)
        {
            error = "A Meta key may be sent only over HTTPS, or to an explicit loopback test endpoint.";
            return null;
        }
        var official = endpoint.Host.Equals(MetaMuse.OfficialHost, StringComparison.OrdinalIgnoreCase);
        if (!official && !configuration.GetValue(MetaMuse.AllowCustomEndpointKey, false))
        {
            error = $"The Meta endpoint is not {MetaMuse.OfficialHost}. Set {MetaMuse.AllowCustomEndpointKey} only for a reviewed stand-in or proxy.";
            return null;
        }
        error = null;
        return new Uri(endpoint.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }
}

public interface IMetaCredentialStore
{
    string? GetApiKey();
    CredentialStatus GetStatus();
    void SaveApiKey(string apiKey);
    void DeleteApiKey();
    /// <summary>Changes whenever a key is saved: remote files are bound to it, never to the key itself.</summary>
    string? SlotId();
    /// <summary>A stable, opaque identifier for this installation, sent as Meta's end-user id. It names no person.</summary>
    string EndUserId();
}

/// <summary>
/// The Meta key in its own Windows CurrentUser DPAPI envelope beside the
/// OpenAI one, outside every project, export and backup. Its value is never
/// returned, logged or frozen; there is no environment fallback.
/// </summary>
public sealed class MetaCredentialStore(IConfiguration configuration, IWebHostEnvironment environment) : IMetaCredentialStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("StoryboardStudio/Meta/v1");
    private readonly Lock gate = new();
    private string Directory => Path.GetFullPath(Path.Combine(StudioPaths.ResolveDataRoot(configuration, environment), "credentials"));
    private string KeyPath => Path.Combine(Directory, "meta.dpapi");
    private string EndUserPath => Path.Combine(Directory, "meta-end-user.txt");

    public string? GetApiKey()
    {
        if (!OperatingSystem.IsWindows()) return null;
        lock (gate)
        {
            if (!File.Exists(KeyPath)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), Entropy, DataProtectionScope.CurrentUser)); }
            catch (CryptographicException) { return null; }
        }
    }

    public CredentialStatus GetStatus()
    {
        var configured = !string.IsNullOrWhiteSpace(GetApiKey());
        return new(configured, configured ? "Windows user credential" : "Not configured", OperatingSystem.IsWindows(), configured
            ? "A Meta API key is saved for this Windows user. Its value is never shown again or sent to the browser."
            : OperatingSystem.IsWindows()
                ? "Save a Meta API key into the Windows user-bound encrypted store. Nothing is sent to Meta until you approve an upload."
                : "Meta keys can be saved only on Windows.");
    }

    public void SaveApiKey(string apiKey)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Interactive credential storage is available only on Windows.");
        var value = apiKey?.Trim() ?? "";
        if (value.Length is < 20 or > 500 || value.Any(char.IsWhiteSpace))
            throw new ArgumentException("The Meta API key must contain 20 to 500 non-whitespace characters.", nameof(apiKey));
        lock (gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temporary = KeyPath + $".{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(temporary, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
            File.Move(temporary, KeyPath, overwrite: true);
        }
    }

    public void DeleteApiKey()
    {
        lock (gate) { if (File.Exists(KeyPath)) File.Delete(KeyPath); }
    }

    public string? SlotId()
    {
        lock (gate)
        {
            // A hash of the encrypted envelope: new for every save, and it says nothing about the key.
            return File.Exists(KeyPath) ? "slot-" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(KeyPath)))[..16].ToLowerInvariant() : null;
        }
    }

    public string EndUserId()
    {
        lock (gate)
        {
            if (File.Exists(EndUserPath) && File.ReadAllText(EndUserPath).Trim() is { Length: 35 } saved && saved.StartsWith("fw-", StringComparison.Ordinal)) return saved;
            System.IO.Directory.CreateDirectory(Directory);
            var created = "fw-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(EndUserPath, created);
            return created;
        }
    }
}

/// <summary>What the Muse route checks in a file before it is sent and after it returns.</summary>
public sealed record HostedVideoFacts(string? Container, string? VideoCodec, int Rotation, bool HasAudio);

/// <summary>The FFmpeg work the hosted route needs: inspect, conform a guide, and mute a returned take.</summary>
public interface IHostedVideoTools
{
    Task<HostedVideoFacts?> InspectAsync(string path, CancellationToken cancellationToken);
    Task<VideoDeliveryConversion> ConformGuideAsync(string sourcePath, int width, int height, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken);
    Task<VideoDeliveryConversion> StripAudioAsync(string sourcePath, string outputPath, CancellationToken cancellationToken);
}

internal sealed class FfmpegHostedVideoTools(IConfiguration configuration) : IHostedVideoTools
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public async Task<HostedVideoFacts?> InspectAsync(string path, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        var ffprobe = ffmpeg is null ? MediaTools.FindOnPath("ffprobe")
            : Path.Combine(Path.GetDirectoryName(ffmpeg) ?? "", OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe") is { } sibling && File.Exists(sibling) ? sibling : MediaTools.FindOnPath("ffprobe");
        if (ffprobe is null || !File.Exists(path)) return null;
        var (exit, output, _) = await RunAsync(ffprobe, ["-v", "error", "-show_entries", "stream=codec_type,codec_name:stream_side_data=rotation:format=format_name", "-of", "json", path], cancellationToken);
        if (exit != 0) return null;
        try
        {
            using var document = JsonDocument.Parse(output);
            var streams = document.RootElement.TryGetProperty("streams", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToArray() : [];
            var video = streams.FirstOrDefault(item => item.TryGetProperty("codec_type", out var type) && type.GetString() == "video");
            var rotation = 0;
            if (video.ValueKind == JsonValueKind.Object && video.TryGetProperty("side_data_list", out var side) && side.ValueKind == JsonValueKind.Array)
                foreach (var item in side.EnumerateArray())
                    if (item.TryGetProperty("rotation", out var value) && value.TryGetInt32(out var degrees)) rotation = degrees;
            var container = document.RootElement.TryGetProperty("format", out var format) && format.TryGetProperty("format_name", out var name) ? name.GetString() : null;
            return new(container, video.ValueKind == JsonValueKind.Object && video.TryGetProperty("codec_name", out var codec) ? codec.GetString() : null,
                rotation, streams.Any(item => item.TryGetProperty("codec_type", out var type) && type.GetString() == "audio"));
        }
        catch (JsonException) { return null; }
    }

    public async Task<VideoDeliveryConversion> ConformGuideAsync(string sourcePath, int width, int height, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        if (ffmpeg is null) return new(false, "FFmpeg was not found. Install it on PATH or set Studio:Tools:FfmpegPath so the guide can be conformed for Meta.");
        var (exit, _, error) = await RunAsync(ffmpeg,
        [
            "-y", "-loglevel", "error", "-i", sourcePath,
            "-vf", string.Create(CultureInfo.InvariantCulture, $"fps={framesPerSecond},scale={width}:{height}:flags=lanczos,setsar=1"),
            "-frames:v", frameCount.ToString(CultureInfo.InvariantCulture),
            "-an", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:v", "+bitexact",
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p", "-threads", "1", "-movflags", "+faststart",
            outputPath,
        ], cancellationToken);
        return exit == 0 && File.Exists(outputPath)
            ? new(true, string.Create(CultureInfo.InvariantCulture, $"Conformed to {width} × {height} at {framesPerSecond} fps, {frameCount} frames, silent."))
            : new(false, $"FFmpeg could not conform the guide for Meta: {Bound(error)}");
    }

    public async Task<VideoDeliveryConversion> StripAudioAsync(string sourcePath, string outputPath, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        if (ffmpeg is null) return new(false, "FFmpeg was not found, so Meta's sound could not be removed from the editing copy.");
        var (exit, _, error) = await RunAsync(ffmpeg,
            ["-y", "-loglevel", "error", "-i", sourcePath, "-map", "0:v:0", "-c:v", "copy", "-an", "-map_metadata", "-1", "-fflags", "+bitexact", outputPath], cancellationToken);
        return exit == 0 && File.Exists(outputPath) ? new(true, "Muted copy made; the picture is unchanged.") : new(false, $"FFmpeg could not mute the editing copy: {Bound(error)}");
    }

    private static async Task<(int Exit, string Output, string Error)> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo { FileName = executable, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) return (-1, "", "could not be started");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested) throw;
            return (-1, "", "timed out after five minutes");
        }
    }

    private static string Bound(string text) => text.Length <= 1_000 ? text.Trim() : text[..1_000] + "...";
}

/// <summary>
/// Meta Muse Video 2 as a generation adapter. It runs only a packet prepared
/// for it, only for a job the artist approved, and records every step in the
/// job's ledger before taking the next: uploads, the moment submission began,
/// Meta's video id (before polling), and the archived original. A job that
/// restarts with an id polls it and never submits again; one whose submission
/// began without an id fails honestly rather than risk a second paid take.
/// </summary>
public sealed class MetaMuseVideoAdapter(
    IHttpClientFactory clients, IConfiguration configuration, IMetaCredentialStore credentials, IHostedVideoTools tools, IVideoMediaProbe probe,
    GenerationSettingsStore? settings = null) : IGenerationAdapter, IRecoverableGenerationAdapter
{
    public const string AdapterId = MuseVideo2Profile.Id;
    public const string ClientName = "meta-muse";
    public const string PlanningOnly = "PlanningOnly";
    private const int MaxControlBytes = 1_048_576;
    private const int CreateAttempts = 4;
    private const int PollFailuresBeforeAttention = 3;
    private const int PollFailuresBeforeGivingUp = 20;
    internal const string Ambiguous = "Meta may have received this request, but no video id came back. Framewright did not send it again, so you are not charged twice; check your Meta usage before you try another attempt.";

    private bool Enabled => settings?.MetaMuseVideoEnabled ?? configuration.GetValue(MetaMuse.EnabledKey, false);

    public GenerationAdapterSummary Describe()
    {
        var keySaved = !string.IsNullOrWhiteSpace(credentials.GetApiKey());
        var endpoint = MetaEndpointPolicy.Resolve(configuration, out var endpointProblem);
        var ready = Enabled && keySaved && endpoint is not null;
        var state = !Enabled || !keySaved ? PlanningOnly : ready ? "Ready" : "NeedsSetup";
        var detail = !Enabled ? "Planning only: Meta Muse Video 2 is off. It is a paid hosted route; turn it on in Production setup and save a Meta API key to prepare a take. Nothing is uploaded until you approve it."
            : !keySaved ? "Planning only: save a Meta API key in Production setup to prepare a take. Nothing is uploaded until you approve it."
            : endpoint is null ? endpointProblem!
            : "Uploads the guide and pictures you approve to Meta, then follows the job it owns until the take returns. Paid: each attempt is estimated before you approve it.";
        return new(AdapterId, "Meta Muse Video 2 · edit this performance", "Hosted service", state, detail, ready, [GenerationRoute.FastDraft], [GenerationPurpose.Video]);
    }

    public bool CanResume(string providerRequestId) => providerRequestId.Length is > 0 and <= 200 && !providerRequestId.Any(char.IsWhiteSpace);

    private TimeSpan PollInterval(Uri endpoint)
    {
        var configured = configuration.GetValue(MetaMuse.PollIntervalKey, 15_000);
        // Meta is polled every 10 to 20 seconds; only a loopback stand-in may be polled faster.
        return TimeSpan.FromMilliseconds(endpoint.IsLoopback ? Math.Clamp(configured, 20, 20_000) : Math.Clamp(configured, 10_000, 20_000));
    }

    public async Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
    {
        var descriptor = Describe();
        if (!descriptor.CanDispatch) throw new GenerationDispatchException(descriptor.Detail);
        var input = context.MuseVideo ?? throw new GenerationDispatchException("This packet was not prepared for Meta Muse Video 2. Nothing was uploaded.");
        var ledger = context.Ledger ?? throw new GenerationDispatchException("This job has no hosted ledger. Nothing was uploaded.");
        if (!await ledger.ApprovedAsync(cancellationToken))
            throw new GenerationDispatchException("Nothing was uploaded: this job has no upload approval. Review what would be uploaded and choose Upload and generate.");
        var key = credentials.GetApiKey() ?? throw new GenerationDispatchException("No Meta API key is saved. Nothing was uploaded.");
        var slot = credentials.SlotId() ?? throw new GenerationDispatchException("No Meta API key is saved. Nothing was uploaded.");
        var endpoint = MetaEndpointPolicy.Resolve(configuration, out var endpointProblem) ?? throw new GenerationDispatchException(endpointProblem!);
        var client = clients.CreateClient(ClientName);

        string videoId;
        var submission = await ledger.SubmissionAsync(cancellationToken);
        if ((context.ExistingProviderRequestId is { Length: > 0 } ? context.ExistingProviderRequestId : submission.RemoteId) is { Length: > 0 } existing)
        {
            // The job owns this id: follow it and never submit again.
            videoId = existing;
            await context.ReportSubmittedAsync(45, $"Reconnected to Meta video {existing}; it is not submitted again", existing, cancellationToken);
        }
        else
        {
            if (submission.StartedAt is not null) throw new GenerationDispatchException(Ambiguous, true);
            var files = new List<(MuseUploadInput Upload, string FileId)>();
            for (var index = 0; index < input.Uploads.Count; index++)
            {
                var upload = input.Uploads[index];
                var fileId = await ledger.FindUploadAsync(slot, upload.Asset.ContentHash, cancellationToken);
                if (fileId is null)
                {
                    fileId = await UploadAsync(client, endpoint, key, upload, cancellationToken);
                    await ledger.RecordUploadAsync(slot, upload.Role, upload.Asset.Id, upload.Asset.ContentHash, fileId, cancellationToken);
                }
                files.Add((upload, fileId));
                await context.ReportAsync(36 + index, $"Uploaded {upload.Role} {upload.Tag} to Meta ({index + 1} of {input.Uploads.Count})", cancellationToken);
            }
            var body = Body(input, files, credentials.EndUserId());
            await ledger.MarkSubmittingAsync(cancellationToken);
            videoId = await CreateAsync(client, endpoint, key, body, cancellationToken);
            await ledger.RecordRemoteAsync(videoId, "submitted", null, cancellationToken);
            await context.ReportSubmittedAsync(45, "Submitted to Meta · waiting for Meta", videoId, cancellationToken);
        }

        await PollAsync(client, endpoint, key, videoId, context, ledger, cancellationToken);
        return await DownloadAsync(client, endpoint, key, videoId, input, ledger, cancellationToken);
    }

    /// <summary>The JSON Muse receives: references by Meta file id in tag order, the compiled prompt, no seed and no path.</summary>
    internal static Dictionary<string, object> Body(MuseVideoInput input, IReadOnlyList<(MuseUploadInput Upload, string FileId)> files, string endUserId) => new()
    {
        ["model"] = input.Model,
        ["duration"] = input.Duration,
        ["ratio"] = input.Ratio,
        ["resolution"] = input.Resolution,
        ["reference_videos"] = files.Where(item => item.Upload.Kind == "video").Select(item => new Dictionary<string, string> { ["file_id"] = item.FileId }).ToArray(),
        ["reference_images"] = files.Where(item => item.Upload.Kind == "image").Select(item => new Dictionary<string, string> { ["file_id"] = item.FileId }).ToArray(),
        ["prompt"] = input.Prompt,
        ["user"] = endUserId,
    };

    private static HttpRequestMessage Request(HttpMethod method, Uri endpoint, string path, string key, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, new Uri(endpoint, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    private static async Task<string> UploadAsync(HttpClient client, Uri endpoint, string key, MuseUploadInput upload, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        var file = new StreamContent(File.OpenRead(upload.Path));
        file.Headers.ContentType = new MediaTypeHeaderValue(upload.Asset.MimeType);
        form.Add(file, "file", MetaMuse.UploadName(upload.Role, upload.Kind, upload.Asset.OriginalFileName));
        form.Add(new StringContent(upload.Kind == "video" ? "video_reference" : "image_reference"), "purpose");
        HttpResponseMessage response;
        try
        {
            using var request = Request(HttpMethod.Post, endpoint, "v1/files", key, form);
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new GenerationDispatchException($"Uploading the {upload.Role} to Meta failed before Meta answered. No video was requested.", true, null, ex);
        }
        using (response)
        {
            var text = await ReadControlAsync(response, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new GenerationDispatchException($"Meta refused the saved API key ({(int)response.StatusCode}) while uploading the {upload.Role}. No video was requested; save a working key and try again.", true);
            if (!response.IsSuccessStatusCode)
                throw new GenerationDispatchException($"Meta refused the {upload.Role} upload ({(int)response.StatusCode}){Reason(text)}. No video was requested.", true);
            return ReadId(text) ?? throw new GenerationDispatchException($"Meta accepted the {upload.Role} upload but returned no file id. No video was requested.", true);
        }
    }

    private static async Task<string> CreateAsync(HttpClient client, Uri endpoint, string key, Dictionary<string, object> body, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = Request(HttpMethod.Post, endpoint, "v1/videos", key, JsonContent(body));
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new GenerationDispatchException(Ambiguous, true, null, ex);
            }
            using (response)
            {
                var text = await ReadControlAsync(response, cancellationToken);
                // A 429 is an explicit refusal: nothing was created, so waiting and asking again is safe.
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    if (attempt >= CreateAttempts)
                        throw new GenerationDispatchException("Meta kept refusing the request as too many at once (429). Nothing was created; try again later.", true);
                    await Task.Delay(RetryAfter(response), cancellationToken);
                    continue;
                }
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new GenerationDispatchException($"Meta refused the saved API key ({(int)response.StatusCode}). Nothing was created; save a working key and try again.", true);
                if ((int)response.StatusCode >= 500) throw new GenerationDispatchException(Ambiguous, true);
                if (!response.IsSuccessStatusCode)
                    throw new GenerationDispatchException($"Meta refused the request ({(int)response.StatusCode}){Reason(text)}. Nothing was created.", true);
                return ReadId(text) ?? throw new GenerationDispatchException(Ambiguous, true);
            }
        }
    }

    private async Task PollAsync(HttpClient client, Uri endpoint, string key, string videoId, GenerationExecutionContext context, IHostedJobLedger ledger, CancellationToken cancellationToken)
    {
        var interval = PollInterval(endpoint);
        var deadline = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(configuration.GetValue(MetaMuse.MaxWaitKey, 60), 1, 24 * 60));
        var failures = 0;
        string? lastStatus = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HttpResponseMessage? response = null;
            try
            {
                using var request = Request(HttpMethod.Get, endpoint, $"v1/videos/{Uri.EscapeDataString(videoId)}", key);
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested)) { failures++; }
            var wait = interval;
            if (response is not null)
            {
                using (response)
                {
                    var text = await ReadControlAsync(response, cancellationToken);
                    if (response.StatusCode == HttpStatusCode.TooManyRequests) wait = Max(interval, RetryAfter(response));
                    else if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        throw new GenerationDispatchException($"Meta refused the saved key ({(int)response.StatusCode}) while Framewright was following video {videoId}. It may still finish at Meta; Framewright did not submit it again.", true, videoId);
                    else if (response.StatusCode == HttpStatusCode.NotFound)
                        throw new GenerationDispatchException($"Meta no longer knows video {videoId} (404). Framewright did not submit it again.", true, videoId);
                    else if (!response.IsSuccessStatusCode) failures++;
                    else if (Status(text) is not { } status) failures++;
                    else
                    {
                        failures = 0;
                        if (!string.Equals(status.State, lastStatus, StringComparison.Ordinal))
                        {
                            await ledger.RecordRemoteAsync(videoId, status.State, status.Usage, cancellationToken);
                            lastStatus = status.State;
                        }
                        switch (status.State)
                        {
                            case "completed" or "succeeded":
                                if (status.Usage is not null) await ledger.RecordRemoteAsync(videoId, status.State, status.Usage, cancellationToken);
                                return;
                            case "failed" or "error":
                                throw new GenerationDispatchException($"Meta reports video {videoId} failed{Reason(status.Error)}. Nothing was imported.", true, videoId);
                            case "expired":
                                throw new GenerationDispatchException($"Meta reports video {videoId} expired before Framewright downloaded it. Nothing was imported.", true, videoId);
                            case "cancelled" or "canceled" or "rejected":
                                throw new GenerationDispatchException($"Meta reports video {videoId} {status.State}{Reason(status.Error)}. Nothing was imported.", true, videoId);
                        }
                        // Shown as Meta gives it: progress may stay at zero until the take is done.
                        var progress = status.Progress is { } percent ? 45 + (int)Math.Round(Math.Clamp(percent, 0, 100) * 0.35) : 45;
                        await context.ReportAsync(progress, $"Meta: {status.State}{(status.Progress is { } shown ? string.Create(CultureInfo.InvariantCulture, $" · {shown:0}%") : "")}", cancellationToken);
                        await context.ReportAttentionAsync(null, cancellationToken);
                    }
                }
            }
            if (failures >= PollFailuresBeforeGivingUp)
                throw new GenerationDispatchException($"Meta's answers about video {videoId} could not be read {failures} times in a row. Framewright stopped following it and did not submit it again.", true, videoId);
            if (failures >= PollFailuresBeforeAttention)
                await context.ReportAttentionAsync($"Meta has not answered clearly about video {videoId} for {failures} checks. Still following it; nothing was submitted again.", cancellationToken);
            if (DateTimeOffset.UtcNow > deadline)
                throw new GenerationDispatchException($"Meta video {videoId} did not finish in time. Framewright stopped following it and did not submit it again.", true, videoId);
            await Task.Delay(wait, cancellationToken);
        }
    }

    private async Task<GenerationAdapterOutput> DownloadAsync(HttpClient client, Uri endpoint, string key, string videoId, MuseVideoInput input, IHostedJobLedger ledger, CancellationToken cancellationToken)
    {
        var work = Path.Combine(Path.GetTempPath(), "framewright-muse", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var original = Path.Combine(work, "original.mp4");
        var editing = Path.Combine(work, "editing.mp4");
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                using var request = Request(HttpMethod.Get, endpoint, $"v1/videos/{Uri.EscapeDataString(videoId)}/content", key);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < CreateAttempts) { await Task.Delay(RetryAfter(response), cancellationToken); continue; }
                if (!response.IsSuccessStatusCode)
                    throw new GenerationDispatchException($"Meta finished video {videoId} but its file could not be downloaded ({(int)response.StatusCode}). It is kept at Meta for 30 days; nothing was submitted again.", true, videoId);
                if (response.Content.Headers.ContentLength is > AssetStore.MaxMediaBytes)
                    throw new GenerationDispatchException($"Meta's file for video {videoId} is larger than Framewright accepts.", true, videoId);
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using (var target = File.Create(original))
                {
                    var buffer = new byte[81_920];
                    long total = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        total += read;
                        if (total > AssetStore.MaxMediaBytes) throw new GenerationDispatchException($"Meta's file for video {videoId} is larger than Framewright accepts.", true, videoId);
                        await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    }
                }
                break;
            }

            // Checked locally before anything is imported: an MP4 of H.264 at the size, rate and length the plan promised.
            var expectation = new VideoMediaExpectation(input.Width, input.Height, input.FramesPerSecond, input.OutputFrames);
            var head = new byte[12];
            await using (var stream = File.OpenRead(original)) _ = await stream.ReadAsync(head, cancellationToken);
            if (Encoding.ASCII.GetString(head, 4, 4) != "ftyp")
                throw new GenerationDispatchException($"Meta's file for video {videoId} is not an MP4. Nothing was imported.", true, videoId);
            var facts = await tools.InspectAsync(original, cancellationToken)
                ?? throw new GenerationDispatchException($"Framewright could not inspect Meta's file for video {videoId}. Nothing was imported.", true, videoId);
            if (!string.Equals(facts.VideoCodec, "h264", StringComparison.OrdinalIgnoreCase))
                throw new GenerationDispatchException($"Meta's file for video {videoId} is {facts.VideoCodec ?? "not a readable video"}, not H.264. Nothing was imported.", true, videoId);
            if (facts.Rotation != 0)
                throw new GenerationDispatchException($"Meta's file for video {videoId} carries a {facts.Rotation}° rotation. Nothing was imported.", true, videoId);
            var checkedOriginal = await probe.ValidateAsync(original, expectation, cancellationToken);
            if (!checkedOriginal.IsValid)
                throw new GenerationDispatchException($"Meta's take did not match the plan: {checkedOriginal.Detail} Nothing was imported.", true, videoId);

            var slug = input.ShotCode.ToLowerInvariant();
            await ledger.ArchiveOriginalAsync(original, $"{slug}-muse-{Short(videoId)}-original.mp4", cancellationToken);
            var muted = await tools.StripAudioAsync(original, editing, cancellationToken);
            if (!muted.Success) throw new GenerationDispatchException($"{muted.Detail} The original is archived; the take was not imported for editing.", true, videoId);
            var editingFacts = await tools.InspectAsync(editing, cancellationToken);
            if (editingFacts is null || editingFacts.HasAudio)
                throw new GenerationDispatchException("The editing copy still carries Meta's sound. The original is archived; the take was not imported for editing.", true, videoId);
            var checkedEditing = await probe.ValidateAsync(editing, expectation, cancellationToken);
            if (!checkedEditing.IsValid)
                throw new GenerationDispatchException($"The muted editing copy did not keep the picture: {checkedEditing.Detail}", true, videoId);
            var content = new FileStream(editing, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81_920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            return new GenerationAdapterOutput(content, $"{slug}-muse-{Short(videoId)}.mp4", "video/mp4", true, videoId, AssetKind.Video);
        }
        finally
        {
            try { if (File.Exists(original)) File.Delete(original); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private sealed record RemoteStatus(string State, double? Progress, string? Error, string? Usage);

    private static RemoteStatus? Status(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var state) || state.ValueKind != JsonValueKind.String) return null;
            double? progress = root.TryGetProperty("progress", out var value) && value.TryGetDouble(out var number) ? number : null;
            string? error = root.TryGetProperty("error", out var problem)
                ? problem.ValueKind == JsonValueKind.String ? problem.GetString()
                    : problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("message", out var message) ? message.GetString() : null
                : null;
            var usage = root.TryGetProperty("usage", out var used) && used.ValueKind == JsonValueKind.Object ? used.GetRawText() : null;
            return new(state.GetString()!.Trim().ToLowerInvariant(), progress, error, usage);
        }
        catch (JsonException) { return null; }
    }

    private static string? ReadId(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("id", out var id)
                && id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 and <= 200 } value && !value.Any(char.IsWhiteSpace) ? value : null;
        }
        catch (JsonException) { return null; }
    }

    private static async Task<string> ReadControlAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, MaxControlBytes));
    }

    private static TimeSpan RetryAfter(HttpResponseMessage response)
    {
        var after = response.Headers.RetryAfter;
        var wait = after?.Delta ?? (after?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(2));
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : wait;
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;

    private static string Reason(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string? message = text;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            message = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error)
                ? error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var inner) ? inner.GetString() : error.ValueKind == JsonValueKind.String ? error.GetString() : null
                : root.ValueKind == JsonValueKind.String ? root.GetString() : null;
        }
        catch (JsonException) { }
        if (string.IsNullOrWhiteSpace(message)) return "";
        var clean = new string(message.Where(character => !char.IsControl(character)).ToArray()).Trim();
        return ": " + (clean.Length <= 300 ? clean : clean[..300] + "...");
    }

    private static StringContent JsonContent(object body)
        => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    private static string Short(string id)
    {
        var safe = new string(id.Where(char.IsAsciiLetterOrDigit).ToArray());
        return safe.Length <= 12 ? safe : safe[^12..];
    }
}
