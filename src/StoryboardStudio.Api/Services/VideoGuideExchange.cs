using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01a · the manual route for a tool Framewright has no connection to.
/// <b>Export guide</b> freezes the pinned take, the start frame and cast
/// pictures, plain-language direction, a timing sheet and hashes under a
/// return ID, as a folder the artist downloads; nothing is uploaded anywhere.
/// <b>Import take</b> probes a returned video and binds it to that export,
/// with its outside origin and typed settings recorded as unverified. A
/// return against a guide that has since changed is refused, the same bytes
/// twice are one take, and an import is never made current or approved.
/// </summary>
public sealed partial class VideoGuideExchangeService(
    StudioDbContext db,
    BlockoutMotionService motion,
    AssetStore assets,
    IVideoMediaProbe probe,
    TimeProvider clock)
{
    public const string Format = "framewright-guide-export";
    public const int FormatVersion = 1;
    public const string Origin = "Returned from a tool outside Framewright. Its tool and settings are as typed, not verified.";
    private const int MaxDirection = 8_000;
    private const int MaxLabel = 200;
    private const int MaxSettings = 4_000;

    public async Task<RepositoryResult<VideoGuideExportSummary>> ExportAsync(Guid shotId, ExportVideoGuideRequest request, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<VideoGuideExportSummary>.NotFound();
        if (shot.Version != request.ExpectedShotVersion)
            return RepositoryResult<VideoGuideExportSummary>.Conflict($"The shot changed from version {request.ExpectedShotVersion} to {shot.Version}. Refresh before exporting its guide.");
        var direction = request.Direction?.Trim() ?? "";
        if (direction.Length is 0 or > MaxDirection) return RepositoryResult<VideoGuideExportSummary>.Invalid("Direction must contain 1 to 8,000 characters.");
        var destination = string.IsNullOrWhiteSpace(request.Destination) ? "A tool outside Framewright" : request.Destination.Trim();
        if (destination.Length > MaxLabel) return RepositoryResult<VideoGuideExportSummary>.Invalid("Name the outside tool in 200 characters or fewer.");
        if (request.GuideRenderJobId is { } named && !await motion.IsTakeAsync(shot.Id, named, cancellationToken))
            return RepositoryResult<VideoGuideExportSummary>.Invalid("That render is not a finished blockout take of this shot. Choose one of its takes.");

        var resolved = await motion.ResolveAsync(shot, request.FirstFrameCandidateId, request.GuideRenderJobId, cancellationToken);
        if (resolved.Summary.Refusal is { } refusal) return RepositoryResult<VideoGuideExportSummary>.Conflict(refusal);
        var take = resolved.Summary.Take!;
        var video = resolved.TakeAsset!;
        if (!assets.StoredFileExists(video.StoragePath))
            return RepositoryResult<VideoGuideExportSummary>.Conflict("The blockout take's video is no longer in the library. Render the take again.");

        var returnId = Guid.NewGuid();
        var files = new List<ExportFile>();
        files.Add(ExportFile.Of($"guide/{Slug(shot.Code)}-guide{Extension(video)}", "guide", video));
        var stills = 0;
        if (resolved.Start is { } start && assets.StoredFileExists(start.StoragePath))
            files.Add(ExportFile.Of($"stills/{++stills:00}-start-frame{Extension(start)}", "start", start));
        var castPictureIds = (resolved.Cast ?? []).Where(item => item.Picture && item.ImageAssetId is not null).ToArray();
        var pictureAssets = await db.Assets.AsNoTracking().Where(x => castPictureIds.Select(item => item.ImageAssetId!.Value).Contains(x.Id)).ToListAsync(cancellationToken);
        foreach (var member in castPictureIds)
        {
            var picture = pictureAssets.SingleOrDefault(x => x.Id == member.ImageAssetId);
            if (picture is null || !assets.StoredFileExists(picture.StoragePath)) continue;
            files.Add(ExportFile.Of($"stills/{++stills:00}-{Slug(member.Name)}{Extension(picture)}", "cast", picture));
        }

        var castLines = (resolved.Cast ?? []).Select(item => item.Picture && castPictureIds.Contains(item)
            ? $"{item.Name} ({item.Category}): see its picture in stills."
            : $"{item.Name} ({item.Category}): in words only, no picture.").ToArray();
        var seconds = take.FrameCount / (double)take.FramesPerSecond;
        files.Add(ExportFile.Written("direction.txt", "direction", DirectionText(shot, direction, castLines, take, seconds)));
        files.Add(ExportFile.Written("timing.csv", "timing", TimingSheet(take.FramesPerSecond, take.FrameCount)));
        files.Add(ExportFile.Written("README.txt", "instructions", Readme(shot.Code, returnId, destination)));
        foreach (var file in files.Where(item => item.AssetId is not null))
        {
            var asset = file.Asset!;
            file.Sha256 = asset.ContentHash;
            file.Bytes = asset.Bytes;
        }

        var manifest = JsonSerializer.Serialize(new
        {
            format = Format,
            version = FormatVersion,
            returnId,
            shot = new { code = shot.Code, version = shot.Version },
            guide = new
            {
                renderJobId = take.JobId, contentHash = video.ContentHash, framesPerSecond = take.FramesPerSecond, frameCount = take.FrameCount,
                durationSeconds = Math.Round(seconds, 3), silent = true,
            },
            destination,
            files = files.Select(item => new { path = item.Path, role = item.Role, sha256 = item.Sha256, bytes = item.Bytes }),
            instructions = "Make a take from these files, then choose Import take in Framewright and give this return ID.",
        }, ManifestJson);
        var manifestHash = Hash(Encoding.UTF8.GetBytes(manifest));
        var record = new VideoGuideExportRecord
        {
            Id = returnId,
            ReturnId = returnId,
            ProjectId = shot.ProjectId,
            ShotId = shot.Id,
            ShotCode = shot.Code,
            ShotVersion = shot.Version,
            GuideJobId = take.JobId,
            GuideAssetId = video.Id,
            GuideContentHash = video.ContentHash,
            GuideBindingId = take.BindingId,
            FramesPerSecond = take.FramesPerSecond,
            FrameCount = take.FrameCount,
            Destination = destination,
            Direction = direction,
            FilesJson = JsonSerializer.Serialize(files.Select(item => item.Stored()), ManifestJson),
            ManifestJson = manifest,
            ManifestHash = manifestHash,
            CreatedAt = clock.GetUtcNow(),
        };
        db.VideoGuideExports.Add(record);
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(),
            Type = "VideoGuideExported",
            TargetType = "Shot",
            TargetId = shot.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { returnId, renderJobId = take.JobId, contentHash = video.ContentHash, manifestHash, destination }),
            CreatedAt = record.CreatedAt,
        });
        await db.SaveChangesAsync(cancellationToken);
        return RepositoryResult<VideoGuideExportSummary>.Ok(await MapAsync(record, shot, null, cancellationToken));
    }

    public async Task<RepositoryResult<ShotVideoGuideExportsSummary>> ListAsync(Guid shotId, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<ShotVideoGuideExportsSummary>.NotFound();
        var exports = await db.VideoGuideExports.AsNoTracking().Where(x => x.ShotId == shotId).ToListAsync(cancellationToken);
        var takes = await motion.TakesAsync(shot, cancellationToken);
        var summaries = new List<VideoGuideExportSummary>();
        foreach (var export in exports.OrderByDescending(x => x.CreatedAt))
            summaries.Add(await MapAsync(export, shot, takes, cancellationToken));
        return RepositoryResult<ShotVideoGuideExportsSummary>.Ok(new(shot.Id, [.. summaries]));
    }

    /// <summary>The folder as a zip, rebuilt from the frozen export: the same bytes every time it is downloaded.</summary>
    public async Task<RepositoryResult<(byte[] Zip, string FileName)>> DownloadAsync(Guid returnId, CancellationToken cancellationToken)
    {
        var export = await db.VideoGuideExports.AsNoTracking().SingleOrDefaultAsync(x => x.ReturnId == returnId, cancellationToken);
        if (export is null) return RepositoryResult<(byte[], string)>.NotFound();
        var files = JsonSerializer.Deserialize<StoredFile[]>(export.FilesJson, ManifestJson) ?? [];
        var stamp = new DateTimeOffset(export.CreatedAt.UtcDateTime.Year < 1980 ? new DateTime(1980, 1, 1) : export.CreatedAt.UtcDateTime, TimeSpan.Zero);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                byte[] bytes;
                if (file.Text is { } text) bytes = Encoding.UTF8.GetBytes(text);
                else
                {
                    var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == file.AssetId, cancellationToken);
                    if (asset is null || !assets.StoredFileExists(asset.StoragePath) || !string.Equals(asset.ContentHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                        return RepositoryResult<(byte[], string)>.Conflict($"{file.Path} is no longer in the library as it was exported. Export the guide again.");
                    bytes = await File.ReadAllBytesAsync(assets.ResolveContentPath(asset), cancellationToken);
                }
                if (!string.Equals(Hash(bytes), file.Sha256, StringComparison.OrdinalIgnoreCase))
                    return RepositoryResult<(byte[], string)>.Conflict($"{file.Path} no longer matches the hash it was exported with. Export the guide again.");
                Add(zip, file.Path, bytes, stamp);
            }
            Add(zip, "manifest.json", Encoding.UTF8.GetBytes(export.ManifestJson), stamp);
        }
        return RepositoryResult<(byte[], string)>.Ok((buffer.ToArray(), $"{Slug(export.ShotCode)}-guide-{export.ReturnId.ToString("N")[..8]}.zip"));
    }

    public async Task<RepositoryResult<VideoTakeImportSummary>> ImportAsync(
        Guid shotId, Guid returnId, IFormFile? file, string? tool, string? settings, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<VideoTakeImportSummary>.NotFound();
        var export = await db.VideoGuideExports.AsNoTracking().SingleOrDefaultAsync(x => x.ReturnId == returnId && x.ShotId == shotId, cancellationToken);
        if (export is null)
            return RepositoryResult<VideoTakeImportSummary>.NotFound();
        var typedTool = tool?.Trim() ?? "";
        var typedSettings = settings?.Trim() ?? "";
        if (typedTool.Length > MaxLabel) return RepositoryResult<VideoTakeImportSummary>.Invalid("Name the tool in 200 characters or fewer.");
        if (typedSettings.Length > MaxSettings) return RepositoryResult<VideoTakeImportSummary>.Invalid("Settings must be 4,000 characters or fewer.");
        if (file is null || file.Length <= 0) return RepositoryResult<VideoTakeImportSummary>.Invalid("Choose the returned video file.");
        if (file.Length > AssetStore.MaxMediaBytes) return RepositoryResult<VideoTakeImportSummary>.Invalid($"Returned takes cannot exceed {AssetStore.MaxMediaBytes / (1024 * 1024)} MB.");

        if (Stale(export, shot, await motion.TakesAsync(shot, cancellationToken)) is { } stale)
            return RepositoryResult<VideoTakeImportSummary>.Conflict(stale);

        var work = Path.Combine(Path.GetTempPath(), "framewright-guide-return", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var path = Path.Combine(work, "returned-take");
            await using (var target = File.Create(path))
                await file.CopyToAsync(target, cancellationToken);
            string contentHash;
            await using (var read = File.OpenRead(path))
                contentHash = Convert.ToHexString(await SHA256.HashDataAsync(read, cancellationToken)).ToLowerInvariant();

            // The same bytes against the same return are one take, however often they arrive.
            var earlier = await db.VideoTakeImports.AsNoTracking().SingleOrDefaultAsync(x => x.ExportId == export.Id && x.ContentHash == contentHash, cancellationToken);
            if (earlier is not null)
                return RepositoryResult<VideoTakeImportSummary>.Ok(await MapTakeAsync(earlier, export, shot, cancellationToken) with { Duplicate = true });

            // What the file is, read from the file: never the name, the type it claims or the settings typed.
            var probed = await probe.ValidateAsync(path, new VideoMediaExpectation(1, 1, export.FramesPerSecond, 1), cancellationToken);
            if (probed.Metadata is not { } media || media.Width <= 0 || media.Height <= 0 || media.FrameCount <= 0)
                return RepositoryResult<VideoTakeImportSummary>.Invalid($"Framewright could not read that file as a video: {probed.Detail}");

            await using var stream = File.OpenRead(path);
            var name = string.IsNullOrWhiteSpace(file.FileName) ? "returned-take.mp4" : Path.GetFileName(file.FileName);
            var imported = await assets.ImportGeneratedMediaAsync(stream, name, file.ContentType ?? "video/mp4", stream.Length, AssetKind.Video, cancellationToken,
                $"Returned for {shot.Code} from {export.Destination}");
            if (imported.Value is null) return RepositoryResult<VideoTakeImportSummary>.Invalid(imported.Error ?? "The returned take could not be added to the library.");

            var attempt = await db.VideoTakeImports.CountAsync(x => x.ExportId == export.Id, cancellationToken) + 1;
            var record = new VideoTakeImportRecord
            {
                Id = Guid.NewGuid(),
                ProjectId = shot.ProjectId,
                ShotId = shot.Id,
                ExportId = export.Id,
                AssetId = imported.Value.Id,
                ContentHash = contentHash,
                Attempt = attempt,
                Tool = typedTool.Length == 0 ? export.Destination : typedTool,
                Settings = typedSettings,
                Width = media.Width,
                Height = media.Height,
                FramesPerSecond = Math.Round(media.FramesPerSecond, 3),
                FrameCount = media.FrameCount,
                DurationSeconds = Math.Round(media.DurationSeconds, 3),
                CreatedAt = clock.GetUtcNow(),
            };
            db.VideoTakeImports.Add(record);
            db.AuditEvents.Add(new AuditEventRecord
            {
                Id = Guid.NewGuid(),
                Type = "VideoTakeImported",
                TargetType = "Shot",
                TargetId = shot.Id.ToString(),
                PayloadJson = JsonSerializer.Serialize(new { returnId = export.ReturnId, record.AssetId, contentHash, attempt, tool = record.Tool, verified = false }),
                CreatedAt = record.CreatedAt,
            });
            await db.SaveChangesAsync(cancellationToken);
            return RepositoryResult<VideoTakeImportSummary>.Ok(await MapTakeAsync(record, export, shot, cancellationToken));
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Why an export can no longer take a return, or null. It is stale once the
    /// shot moved on, the take it froze is gone or changed, or the shot now
    /// follows another take.
    /// </summary>
    internal static string? Stale(VideoGuideExportRecord export, ShotRecord shot, IReadOnlyList<BlockoutMotionService.GuideTake> takes)
    {
        if (shot.Version != export.ShotVersion)
            return $"{shot.Code} changed since this guide was exported (version {export.ShotVersion}, now {shot.Version}). Export the guide again and make the take from that.";
        var take = takes.SingleOrDefault(item => item.Job.Id == export.GuideJobId);
        if (take is null)
            return $"The take this guide was exported from is no longer a finished blockout take of {shot.Code}. Export the guide again.";
        if (!string.Equals(take.Video.ContentHash, export.GuideContentHash, StringComparison.OrdinalIgnoreCase))
            return "The guide's video changed since it was exported. Export the guide again.";
        if (shot.VideoGuideJobId is { } pinned && pinned != export.GuideJobId)
            return $"{shot.Code} now follows a different take. This return belongs to the take it was exported from; export the guide again.";
        return null;
    }

    private async Task<VideoGuideExportSummary> MapAsync(VideoGuideExportRecord export, ShotRecord shot, IReadOnlyList<BlockoutMotionService.GuideTake>? takes, CancellationToken cancellationToken)
    {
        takes ??= await motion.TakesAsync(shot, cancellationToken);
        var files = JsonSerializer.Deserialize<StoredFile[]>(export.FilesJson, ManifestJson) ?? [];
        var imports = await db.VideoTakeImports.AsNoTracking().Where(x => x.ExportId == export.Id).ToListAsync(cancellationToken);
        var mapped = new List<VideoTakeImportSummary>();
        foreach (var item in imports.OrderBy(x => x.Attempt)) mapped.Add(await MapTakeAsync(item, export, shot, cancellationToken));
        return new(
            export.ReturnId, export.ShotId, export.ShotCode, export.ShotVersion, export.GuideJobId, export.GuideContentHash,
            export.FramesPerSecond, export.FrameCount, export.Destination, export.ManifestHash,
            [.. files.Select(item => new VideoGuideExportFileSummary(item.Path, item.Role, item.Sha256, item.Bytes)),
                new VideoGuideExportFileSummary("manifest.json", "manifest", export.ManifestHash, Encoding.UTF8.GetByteCount(export.ManifestJson))],
            $"/api/video-guide-exports/{export.ReturnId}/download", Stale(export, shot, takes), [.. mapped], export.CreatedAt);
    }

    private async Task<VideoTakeImportSummary> MapTakeAsync(VideoTakeImportRecord take, VideoGuideExportRecord export, ShotRecord shot, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().SingleAsync(x => x.Id == shot.ProjectId, cancellationToken);
        var notes = new List<string> { "Not current and not approved: review it before it is used anywhere." };
        if (take.Width != project.DeliveryWidth || take.Height != project.DeliveryHeight)
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"Returned at {take.Width} × {take.Height}; the delivery canvas is {project.DeliveryWidth} × {project.DeliveryHeight}."));
        if (Math.Abs(take.FramesPerSecond - export.FramesPerSecond) > 0.01 || take.FrameCount != export.FrameCount)
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"Returned as {take.FrameCount} frames at {take.FramesPerSecond:0.###} fps; the guide is {export.FrameCount} frames at {export.FramesPerSecond} fps."));
        return new(
            take.Id, export.ReturnId, take.AssetId, $"/api/assets/{take.AssetId}/content", take.ContentHash, take.Attempt, take.Tool, take.Settings,
            take.Width, take.Height, take.FramesPerSecond, take.FrameCount, take.DurationSeconds, Origin, [.. notes], take.CreatedAt);
    }

    private static string DirectionText(ShotRecord shot, string direction, string[] cast, BlockoutMotionTakeSummary take, double seconds)
    {
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"{shot.Code} · direction for one take\n\n")
            .Append("Follow the camera move, timing and blocking of the guide video. It is a grey 3D blockout: take its motion and staging, never its look, colours or shapes.\n")
            .Append(CultureInfo.InvariantCulture, $"The guide runs {take.FrameCount} frames at {take.FramesPerSecond} fps ({seconds:0.###} s). Keep that length and timing; see timing.csv.\n\n")
            .Append("DIRECTION\n").Append(direction).Append('\n');
        if (!string.IsNullOrWhiteSpace(shot.Description)) text.Append("\nSHOT\n").Append(shot.Description.Trim()).Append('\n');
        if (cast.Length > 0) text.Append("\nCAST\n").AppendJoin("\n", cast.Select(line => $"- {line}")).Append('\n');
        text.Append("\nThe first still is the start frame: keep its look, light, setting and characters.\nPicture only: no dialogue, voices, music or sound.\n");
        return text.ToString();
    }

    internal static string TimingSheet(int framesPerSecond, int frameCount)
    {
        var sheet = new StringBuilder("frame,seconds,timecode\n");
        for (var frame = 0; frame < frameCount; frame++)
        {
            var seconds = frame / (double)framesPerSecond;
            var whole = frame / framesPerSecond;
            sheet.Append(CultureInfo.InvariantCulture, $"{frame},{seconds:0.0000},{whole / 60:00}:{whole % 60:00}:{frame % framesPerSecond:00}\n");
        }
        return sheet.ToString();
    }

    private static string Readme(string code, Guid returnId, string destination)
        => $"""
            {code} guide for {destination}

            guide/       the silent blockout take, byte for byte as Framewright rendered it
            stills/      the start frame, then each cast member's picture
            direction.txt  what the take should do, in plain words
            timing.csv   every frame of the guide with its time
            manifest.json  the SHA-256 of every file and this return ID

            Return ID: {returnId}

            Make one take, then in Framewright open {code}, choose Import take, pick this
            return ID and the video file. Framewright reads the file itself and records
            the tool and settings you type as unverified. Nothing here was uploaded.

            """.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static void Add(ZipArchive zip, string path, byte[] bytes, DateTimeOffset stamp)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        entry.LastWriteTime = stamp;
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    private static string Extension(AssetRecord asset)
    {
        var extension = Path.GetExtension(asset.OriginalFileName);
        return string.IsNullOrWhiteSpace(extension) || extension.Length > 6 ? asset.Kind == AssetKind.Video.ToString() ? ".mp4" : ".png" : extension.ToLowerInvariant();
    }

    internal static string Slug(string value)
    {
        var slug = NonWord().Replace(value.Trim().ToLowerInvariant(), "-").Trim('-');
        return slug.Length == 0 ? "item" : slug.Length > 40 ? slug[..40] : slug;
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonWord();

    internal static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed class ExportFile
    {
        public required string Path { get; init; }
        public required string Role { get; init; }
        public Guid? AssetId { get; init; }
        public AssetRecord? Asset { get; init; }
        public string? Text { get; init; }
        public string Sha256 { get; set; } = "";
        public long Bytes { get; set; }

        public static ExportFile Of(string path, string role, AssetRecord asset) => new() { Path = path, Role = role, AssetId = asset.Id, Asset = asset };

        public static ExportFile Written(string path, string role, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            return new() { Path = path, Role = role, Text = text, Sha256 = Hash(bytes), Bytes = bytes.Length };
        }

        public StoredFile Stored() => new(Path, Role, Sha256, Bytes, AssetId, Text);
    }

    internal sealed record StoredFile(string Path, string Role, string Sha256, long Bytes, Guid? AssetId, string? Text);
}
