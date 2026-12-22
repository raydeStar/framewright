using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Follow blockout motion (B09, experimental and off by default): a video that takes its camera move,
/// timing, and blocking from the shot's animated blockout take, through H3's
/// reference-to-video node. The take is <c>&lt;Video 1&gt;</c>, the start draft
/// <c>&lt;Picture 1&gt;</c>, and the cast's pictures follow in order.
///
/// The node reads a reference video as 24 frames a second whatever the file
/// says, keeps at most as many frames as it renders, and rounds that down to
/// its 17k+5 frame grid (comfy_extras/nodes_minimax_h3.py). It checks nothing
/// else, so Framewright checks the length, re-encodes another rate to 24 fps
/// itself, and says how many frames H3 will read.
/// </summary>
public static class BlockoutMotion
{
    public const string EnabledKey = "Integrations:ComfyUi:BlockoutMotionEnabled";
    public const string WorkflowKey = "Integrations:ComfyUi:BlockoutMotionWorkflowPath";
    public const string RouteName = "Follow blockout motion";
    public const string SceneRenderWorkType = "SceneRender";
    public const int FramesPerSecond = 24;
    public const double MinSeconds = 2;
    public const double MaxSeconds = 15;
    /// <summary>Pictures of the cast after the start draft; the workflow has three slots.</summary>
    public const int MaxCastPictures = 3;
    private static readonly string[] PictureCategories = ["Character", "Role", "Wardrobe"];

    /// <summary>The frames H3 renders for a requested length: at least 5, rounded up to its 17k+5 grid.</summary>
    public static int AlignedLength(int length)
    {
        var frames = Math.Max(5, length);
        var over = (frames - 5) % 17;
        return over == 0 ? frames : frames + 17 - over;
    }

    /// <summary>How many frames of a reference video H3 reads: no more than it renders, rounded down to the grid.</summary>
    public static int FramesRead(int referenceFrames, int length)
    {
        var frames = Math.Min(referenceFrames, AlignedLength(length));
        while (frames >= 5 && frames % 17 != 5) frames--;
        return frames < 5 ? 0 : frames;
    }

    /// <summary>The take's frame count once it runs at 24 fps.</summary>
    public static int ReferenceFrames(int frameCount, int framesPerSecond)
        => framesPerSecond == FramesPerSecond
            ? frameCount
            : (int)Math.Round(frameCount * (double)FramesPerSecond / framesPerSecond, MidpointRounding.AwayFromZero);

    /// <summary>Why a take of this length cannot be a reference video, or null.</summary>
    public static string? CheckLength(int frameCount, int framesPerSecond)
    {
        if (frameCount <= 0 || framesPerSecond <= 0) return "The blockout take has no readable length. Render it again.";
        var seconds = frameCount / (double)framesPerSecond;
        return seconds is < MinSeconds or > MaxSeconds
            ? string.Create(CultureInfo.InvariantCulture, $"The blockout take runs {seconds:0.##} seconds. H3 follows a reference video of {MinSeconds:0} to {MaxSeconds:0} seconds; change the shot's length and render a new take.")
            : null;
    }

    /// <summary>Where a figure stands across the frame, in words.</summary>
    public static string Placement(double centreAcross)
        => centreAcross < 0.4 ? "on the left" : centreAcross > 0.6 ? "on the right" : "in the middle";

    /// <summary>
    /// The prompt H3 receives, naming every input by its tag. The tags follow
    /// the node's fixed order: pictures first, then the video. Authorities
    /// without a picture slot, and the shot's constraints, travel as words, in
    /// the same form as the ordinary video prompt.
    /// </summary>
    public static string Prompt(string motionBrief, string shotDescription, IReadOnlyList<string> castLines,
        IReadOnlyList<string>? wordsOnly = null, IReadOnlyList<string>? constraints = null)
    {
        var prompt = new StringBuilder()
            .Append("Follow the camera move, timing, and blocking of <Video 1>. <Video 1> is a grey 3D blockout: take only its motion and staging, never its look, colours, or shapes.\n")
            .Append("<Picture 1> is the first frame: keep its look, light, setting, characters, and rendering.\n");
        for (var index = 0; index < castLines.Count; index++)
            prompt.Append(CultureInfo.InvariantCulture, $"<Picture {index + 2}> {castLines[index]}\n");
        prompt.Append("\nMOTION: ").Append(motionBrief.Trim());
        if (!string.IsNullOrWhiteSpace(shotDescription)) prompt.Append("\nSHOT: ").Append(shotDescription.Trim());
        if (wordsOnly is { Count: > 0 })
            prompt.Append("\n\nIN WORDS ONLY (no picture is sent for these; keep them):\n").AppendJoin("\n", wordsOnly.Select(line => $"- {line}"));
        if (constraints is { Count: > 0 })
            prompt.Append("\n\nSHOT CONSTRAINTS:\n").AppendJoin("\n", constraints.Select(line => $"- {line}"));
        return prompt.Append("\n\nPicture only: no dialogue, voices, music, or sound.").ToString();
    }

    /// <summary>The contract recorded in the packet's brief.</summary>
    public static string Contract(int referenceFrames, int framesRead, bool reencoded, int takeFramesPerSecond)
        => string.Create(CultureInfo.InvariantCulture,
            $"FOLLOW BLOCKOUT MOTION: the shot's animated blockout take is <Video 1> for H3's reference node{(reencoded ? $", re-encoded from {takeFramesPerSecond} to {FramesPerSecond} fps" : $", at {FramesPerSecond} fps")}: {referenceFrames} frames, of which H3 reads the first {framesRead}. The start draft is <Picture 1>; the cast follows. H3 has no keyframe input, so the first frame is a reference, not a pinned frame. H3's own sound is not kept.");

    internal static bool IsPictureCategory(string category) => PictureCategories.Contains(category, StringComparer.OrdinalIgnoreCase);

    /// <summary>The frozen follow-motion section of a video packet, or null for any other packet.</summary>
    internal static FollowBlockoutPacket? Read(string manifestJson)
    {
        try
        {
            using var document = JsonDocument.Parse(manifestJson);
            if (!document.RootElement.TryGetProperty("followBlockout", out var node) || node.ValueKind != JsonValueKind.Object) return null;
            return node.Deserialize<FollowBlockoutPacket>(PacketJson);
        }
        catch (JsonException) { return null; }
    }

    internal static readonly JsonSerializerOptions PacketJson = new(JsonSerializerDefaults.Web);
}

internal sealed record FollowBlockoutTake(Guid JobId, Guid AssetId, string ContentHash, Guid BindingId, int FramesPerSecond, int FrameCount);
internal sealed record FollowBlockoutVideo(FrozenGenerationImageInput Asset, int FramesPerSecond, int FrameCount);
internal sealed record FollowBlockoutPicture(string Tag, string Role, string? ReferenceId, Guid AssetId, string ContentHash, string Line);
internal sealed record FollowBlockoutPacket(
    string AdapterId, FollowBlockoutTake Take, FollowBlockoutVideo ReferenceVideo, bool Reencoded, int FramesRead,
    FollowBlockoutPicture[] Pictures, string Prompt);

/// <summary>What the follow-motion packet is prepared from; the repository freezes it.</summary>
internal sealed record BlockoutMotionSource(
    Guid TakeJobId, AssetRecord Take, Guid BindingId, int TakeFramesPerSecond, int TakeFrameCount,
    AssetRecord Reference, int ReferenceFrames, int FramesRead, bool Reencoded,
    IReadOnlyList<string> ReferenceIds, IReadOnlyList<(string ReferenceId, string Line)> CastPictures);

/// <summary>The follow-motion inputs an engine binds, resolved from the frozen packet.</summary>
public sealed record BlockoutMotionInput(string Prompt, AssetRecord Video, string VideoPath, IReadOnlyList<string> CastReferenceIds);

public interface IVideoFrameRateConverter
{
    /// <summary>Re-encodes a video, silent, at exactly this frame rate and frame count.</summary>
    Task<VideoDeliveryConversion> ConformAsync(string sourcePath, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken);
}

/// <summary>
/// FFmpeg's fps filter: each output frame is the source frame showing at that
/// moment, so a 30 fps take becomes 24 fps by dropping frames evenly, never by
/// blending them. Bit-exact flags keep the same take re-encoding to the same
/// bytes, so preparing it again finds the same asset.
/// </summary>
internal sealed class FfmpegVideoFrameRateConverter(IConfiguration configuration) : IVideoFrameRateConverter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public async Task<VideoDeliveryConversion> ConformAsync(string sourcePath, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        if (ffmpeg is null) return new(false, "FFmpeg was not found. Install it on PATH or set Studio:Tools:FfmpegPath so the blockout take can be re-encoded to 24 fps.");
        var start = new ProcessStartInfo { FileName = ffmpeg, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var argument in BuildArguments(sourcePath, framesPerSecond, frameCount, outputPath)) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) return new(false, "FFmpeg could not be started.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            _ = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var error = await errors;
            return process.ExitCode == 0 && File.Exists(outputPath)
                ? new(true, string.Create(CultureInfo.InvariantCulture, $"Re-encoded to {framesPerSecond} fps, {frameCount} frames."))
                : new(false, $"FFmpeg could not re-encode the blockout take: {(error.Length <= 1_000 ? error : error[..1_000] + "...")}");
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested) throw;
            return new(false, "FFmpeg did not finish re-encoding the blockout take within five minutes.");
        }
    }

    internal static IReadOnlyList<string> BuildArguments(string sourcePath, int framesPerSecond, int frameCount, string outputPath) =>
    [
        "-y", "-loglevel", "error", "-i", sourcePath,
        "-vf", string.Create(CultureInfo.InvariantCulture, $"fps={framesPerSecond}"),
        "-frames:v", frameCount.ToString(CultureInfo.InvariantCulture),
        "-an", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:v", "+bitexact",
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p", "-threads", "1",
        outputPath,
    ];
}

/// <summary>
/// Reads what Follow blockout motion would send and prepares its frozen video
/// packet. Planning saves nothing; preparing re-encodes the take when its rate
/// is not 24 fps (a new library video, never a change to the take) and freezes
/// the packet. Neither sends anything.
/// </summary>
public sealed class BlockoutMotionService(
    StudioDbContext db,
    SceneBlockingService blocking,
    StudioRepository repository,
    AssetStore assets,
    IVideoFrameRateConverter converter,
    IVideoMediaProbe probe,
    IConfiguration configuration,
    GenerationSettingsStore? settings = null)
{
    private bool Enabled => settings?.ComfyUiBlockoutMotionEnabled ?? configuration.GetValue(BlockoutMotion.EnabledKey, false);

    /// <summary>
    /// The references a take's figures name, derived again from the binding's
    /// frozen scene still as a follow-motion packet derives them: each figure's
    /// character, then its wardrobe. Promotion uses it to tell them from the
    /// shot's own references, which the packet froze in the same list. A still
    /// that can no longer be read names none, so its take is refused.
    /// </summary>
    public async Task<IReadOnlyList<string>> CastReferenceIdsAsync(Guid bindingId, CancellationToken cancellationToken)
    {
        var contract = await blocking.DeriveAsync(bindingId, cancellationToken);
        return contract.Value is { } blockingContract
            ? [.. blockingContract.Objects.SelectMany(figure => new[] { figure.CharacterReferenceId, figure.WardrobeReferenceId }).OfType<string>()]
            : [];
    }

    public async Task<RepositoryResult<BlockoutMotionPlanSummary>> PlanAsync(Guid shotId, Guid? startCandidateId, CancellationToken cancellationToken, Guid? takeJobId = null)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<BlockoutMotionPlanSummary>.NotFound();
        if (takeJobId is { } named && !await IsTakeAsync(shot.Id, named, cancellationToken)) return RepositoryResult<BlockoutMotionPlanSummary>.NotFound();
        var plan = await ResolveAsync(shot, startCandidateId, takeJobId, cancellationToken);
        return RepositoryResult<BlockoutMotionPlanSummary>.Ok(plan.Summary);
    }

    /// <summary>Whether this render job is a finished blockout take of this shot, in the open project.</summary>
    internal Task<bool> IsTakeAsync(Guid shotId, Guid jobId, CancellationToken cancellationToken)
        => FinishedTakes(shotId).AnyAsync(x => x.Id == jobId, cancellationToken);

    private IQueryable<JobRecord> FinishedTakes(Guid shotId)
        => db.Jobs.AsNoTracking().Where(x => x.ShotId == shotId && x.WorkType == BlockoutMotion.SceneRenderWorkType && x.State == JobState.Completed.ToString() && x.OutputAssetId != null);

    /// <summary>
    /// V01 · every finished blockout take of the shot a guide could pin, newest
    /// first: its job, video, rate and length, and the scene still it came from.
    /// A take whose record or video can no longer be read is left out.
    /// </summary>
    internal async Task<IReadOnlyList<GuideTake>> TakesAsync(ShotRecord shot, CancellationToken cancellationToken)
    {
        var jobs = await FinishedTakes(shot.Id).ToListAsync(cancellationToken);
        var assetIds = jobs.Select(x => x.OutputAssetId!.Value).ToArray();
        var videos = await db.Assets.AsNoTracking().Where(x => assetIds.Contains(x.Id) && x.Kind == AssetKind.Video.ToString()).ToListAsync(cancellationToken);
        var bindings = await db.SceneShotBindings.AsNoTracking().Where(x => x.ShotId == shot.Id).ToListAsync(cancellationToken);
        var takes = new List<GuideTake>();
        foreach (var job in jobs.OrderByDescending(x => x.CompletedAt ?? x.CreatedAt))
        {
            var packet = ReadTake(job.RequestJson);
            var video = videos.SingleOrDefault(x => x.Id == job.OutputAssetId);
            if (packet is null || video is null || !assets.StoredFileExists(video.StoragePath)) continue;
            takes.Add(new(job, video, packet, bindings.SingleOrDefault(x => x.Id == packet.BindingId)));
        }
        return takes;
    }

    internal static TakePacket? ReadTake(string? requestJson)
    {
        TakePacket? packet;
        try { packet = JsonSerializer.Deserialize<TakePacket>(requestJson ?? "", BlockoutMotion.PacketJson); }
        catch (JsonException) { packet = null; }
        return packet is null || packet.FramesPerSecond <= 0 || packet.FrameCount <= 0 ? null : packet;
    }

    public async Task<RepositoryResult<GenerationManifestSummary>> PrepareAsync(Guid shotId, PrepareBlockoutMotionRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return RepositoryResult<GenerationManifestSummary>.Conflict("Follow blockout motion is turned off. Turn it on in Production setup first.");
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<GenerationManifestSummary>.NotFound();
        if (shot.Version != request.ExpectedShotVersion)
            return RepositoryResult<GenerationManifestSummary>.Conflict($"The shot changed from version {request.ExpectedShotVersion} to {shot.Version}. Refresh before preparing video.");
        if (request.Quality == VideoQuality.Max)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Max quality is created by promoting an approved video take.");
        if (string.IsNullOrWhiteSpace(request.MotionBrief) || request.MotionBrief.Trim().Length > 8_000)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Motion brief must contain 1 to 8,000 characters.");

        if (request.GuideRenderJobId is { } named && !await IsTakeAsync(shot.Id, named, cancellationToken))
            return RepositoryResult<GenerationManifestSummary>.Invalid("That render is not a finished blockout take of this shot. Choose one of its takes.");
        var plan = await ResolveAsync(shot, request.FirstFrameCandidateId, request.GuideRenderJobId, cancellationToken);
        if (plan.Summary.Refusal is { } refusal) return RepositoryResult<GenerationManifestSummary>.Conflict(refusal);
        var take = plan.TakeAsset!;
        var takeSummary = plan.Summary.Take!;

        var reference = take;
        if (plan.Summary.Reencode)
        {
            var conformed = await ReencodeAsync(shot.Id, take, plan.Width, plan.Height, plan.Summary.ReferenceFrames, cancellationToken);
            if (conformed.Asset is null) return RepositoryResult<GenerationManifestSummary>.Unavailable(conformed.Detail);
            reference = conformed.Asset;
        }

        var source = new BlockoutMotionSource(
            takeSummary.JobId, take, takeSummary.BindingId, takeSummary.FramesPerSecond, takeSummary.FrameCount,
            reference, plan.Summary.ReferenceFrames, plan.Summary.FramesRead, plan.Summary.Reencode,
            plan.ReferenceIds, plan.CastPictures);
        return await repository.PrepareVideoManifestAsync(
            shotId,
            new PrepareVideoManifestRequest(request.ExpectedShotVersion, request.MotionBrief, false, request.FirstFrameCandidateId, null, request.Quality, request.TakeId),
            source,
            cancellationToken);
    }

    /// <summary>
    /// The take's 24 fps copy. A take is re-encoded once: a packet already frozen
    /// from it names its copy. Otherwise it is converted, and the library, which
    /// is content-addressed, returns any identical copy it already holds.
    /// </summary>
    private async Task<(AssetRecord? Asset, string Detail)> ReencodeAsync(
        Guid shotId, AssetRecord take, int width, int height, int frames, CancellationToken cancellationToken)
    {
        var earlier = await db.GenerationManifests.AsNoTracking()
            .Where(x => x.ShotId == shotId && x.Purpose == GenerationPurpose.Video.ToString() && x.ManifestJson.Contains("\"followBlockout\""))
            .Select(x => x.ManifestJson).ToListAsync(cancellationToken);
        foreach (var follow in earlier.Select(BlockoutMotion.Read))
        {
            if (follow is not { Reencoded: true } || follow.ReferenceVideo.FrameCount != frames
                || !string.Equals(follow.Take.ContentHash, take.ContentHash, StringComparison.OrdinalIgnoreCase)) continue;
            var copy = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == follow.ReferenceVideo.Asset.Id && x.Kind == AssetKind.Video.ToString(), cancellationToken);
            if (copy is not null && string.Equals(copy.ContentHash, follow.ReferenceVideo.Asset.ContentHash, StringComparison.OrdinalIgnoreCase) && assets.StoredFileExists(copy.StoragePath))
                return (copy, "The take's 24 fps copy is already in the library.");
        }

        var work = Path.Combine(Path.GetTempPath(), "framewright-blockout-motion", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var output = Path.Combine(work, "reference-24fps.mp4");
            var converted = await converter.ConformAsync(assets.ResolveContentPath(take), BlockoutMotion.FramesPerSecond, frames, output, cancellationToken);
            if (!converted.Success) return (null, converted.Detail);
            var checkedMedia = await probe.ValidateAsync(output, new VideoMediaExpectation(width, height, BlockoutMotion.FramesPerSecond, frames), cancellationToken);
            if (!checkedMedia.IsValid)
                return (null, $"The re-encoded take did not come out at {BlockoutMotion.FramesPerSecond} fps and {frames} frames: {checkedMedia.Detail}");
            // Identical bytes already in the library come back as that asset, not a second one.
            var name = $"{Path.GetFileNameWithoutExtension(take.OriginalFileName)}-24fps.mp4";
            await using var stream = File.OpenRead(output);
            var imported = await assets.ImportGeneratedMediaAsync(stream, name, "video/mp4", stream.Length, AssetKind.Video, cancellationToken, "Blockout take at 24 fps");
            if (imported.Value is null) return (null, imported.Error ?? "The re-encoded take could not be added to the library.");
            var asset = await db.Assets.AsNoTracking().SingleAsync(x => x.Id == imported.Value.Id, cancellationToken);
            return (asset, converted.Detail);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed record Resolved(
        BlockoutMotionPlanSummary Summary, AssetRecord? TakeAsset, int Width, int Height,
        IReadOnlyList<string> ReferenceIds, IReadOnlyList<(string ReferenceId, string Line)> CastPictures,
        AssetRecord? Start = null, IReadOnlyList<CastEntry>? Cast = null);

    /// <summary>One reference of the cast, in the order a packet names them; Picture when it can be sent as one.</summary>
    internal sealed record CastEntry(string ReferenceId, string Name, string Category, Guid? ImageAssetId, bool Picture);

    /// <summary>
    /// The take to follow and what it would send. The take is the one named, else
    /// the shot's pinned take (V01), else, for a shot with no pin, its newest
    /// finished take. A pinned take that is gone, or whose video changed, is
    /// refused: it is never silently swapped for another.
    /// </summary>
    internal async Task<Resolved> ResolveAsync(ShotRecord shot, Guid? startCandidateId, Guid? takeJobId, CancellationToken cancellationToken)
    {
        Resolved Refuse(string why, BlockoutMotionTakeSummary? take = null)
            => new(new BlockoutMotionPlanSummary(Enabled, take, false, 0, 0, [], [], why), null, 0, 0, [], []);

        var jobs = await FinishedTakes(shot.Id).ToListAsync(cancellationToken);
        JobRecord? job;
        if (takeJobId is { } named)
        {
            job = jobs.SingleOrDefault(x => x.Id == named);
            if (job is null) return Refuse("That render is not a finished blockout take of this shot. Choose one of its takes.");
        }
        else if (shot.VideoGuideJobId is { } pin)
        {
            job = jobs.SingleOrDefault(x => x.Id == pin);
            if (job is null) return Refuse($"The take pinned for {shot.Code}'s video is no longer a finished blockout take. Choose another take and save the choice again.");
        }
        else job = jobs.OrderByDescending(x => x.CompletedAt ?? x.CreatedAt).FirstOrDefault();
        if (job is null) return Refuse($"{shot.Code} has no animated blockout take yet. In its scene, give an object motion or move the shot camera, render the shot's take, then come back.");
        var packet = ReadTake(job.RequestJson);
        if (packet is null)
            return Refuse("The blockout take's record cannot be read. Render the take again.");
        var takeAsset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == job.OutputAssetId && x.Kind == AssetKind.Video.ToString(), cancellationToken);
        if (takeAsset is null || !assets.StoredFileExists(takeAsset.StoragePath))
            return Refuse("The blockout take's video is no longer in the library. Render the take again.");
        var pinned = job.Id == shot.VideoGuideJobId;
        var take = new BlockoutMotionTakeSummary(job.Id, takeAsset.Id, packet.BindingId, packet.FramesPerSecond, packet.FrameCount,
            Math.Round(packet.FrameCount / (double)packet.FramesPerSecond, 3), job.CompletedAt, takeAsset.ContentHash, pinned);
        if (pinned && !string.Equals(takeAsset.ContentHash, shot.VideoGuideContentHash, StringComparison.OrdinalIgnoreCase))
            return Refuse($"The pinned take's video is not the one chosen for {shot.Code}. Choose the take again and save the choice.", take);
        if (BlockoutMotion.CheckLength(packet.FrameCount, packet.FramesPerSecond) is { } tooLong) return Refuse(tooLong, take);
        var reencode = packet.FramesPerSecond != BlockoutMotion.FramesPerSecond;
        var referenceFrames = BlockoutMotion.ReferenceFrames(packet.FrameCount, packet.FramesPerSecond);
        var framesRead = BlockoutMotion.FramesRead(referenceFrames, shot.DurationFrames);

        // Picture 1 is the finished start draft, never the grey still the take came from.
        Guid? startAssetId = shot.CurrentAssetId;
        if (startCandidateId is not null)
        {
            var candidate = await db.CandidateVersions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == startCandidateId && x.ShotId == shot.Id, cancellationToken);
            if (candidate?.AssetId is null) return Refuse("The selected start frame is not an image revision attached to this shot.", take);
            startAssetId = candidate.AssetId;
        }
        if (startAssetId is null) return Refuse($"{shot.Code} has no start frame. Render a finished draft from the blockout first.", take);
        var stills = await db.SceneShotBindings.AsNoTracking().Where(x => x.ShotId == shot.Id).Select(x => x.StillAssetId).ToListAsync(cancellationToken);
        if (stills.Contains(startAssetId.Value))
            return Refuse("The start frame is the grey blockout still. Choose a finished start draft, such as one rendered from the blockout, as Picture 1.", take);
        var start = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == startAssetId && x.Kind == AssetKind.Image.ToString(), cancellationToken);
        if (start is null) return Refuse("The start frame is not an image in the library.", take);

        // The cast as the take's still frames it, then the shot's own references.
        var cast = new List<(string ReferenceId, Func<string, string> Line)>();
        var contract = await blocking.DeriveAsync(packet.BindingId, cancellationToken);
        if (contract.Value is { } blockingContract)
            foreach (var figure in blockingContract.Objects)
            {
                var where = BlockoutMotion.Placement(figure.CentreAcross);
                if (figure.CharacterReferenceId is { } character)
                    cast.Add((character, name => $"is {name}, the figure {where} at the start."));
                if (figure.WardrobeReferenceId is { } wardrobe)
                    cast.Add((wardrobe, name => $"is what the figure {where} wears: {name}."));
            }
        var shotReferenceIds = JsonSerializer.Deserialize<string[]>(shot.ReferenceIdsJson) ?? [];
        var referenceIds = cast.Select(item => item.ReferenceId).Concat(shotReferenceIds)
            .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var references = await db.References.AsNoTracking().Where(x => referenceIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var versions = await db.ReferenceVersions.AsNoTracking().Where(x => referenceIds.Contains(x.ReferenceId)).ToListAsync(cancellationToken);
        var pictures = new List<BlockoutMotionPictureSummary> { new("<Picture 1>", "Start frame", "Start frame", null, start.Id) };
        var castPictures = new List<(string ReferenceId, string Line)>();
        var textOnly = new List<string>();
        var castEntries = new List<CastEntry>();
        foreach (var referenceId in referenceIds)
        {
            var reference = references.SingleOrDefault(x => string.Equals(x.Id, referenceId, StringComparison.OrdinalIgnoreCase));
            if (reference is null) continue;
            var version = versions.SingleOrDefault(x => x.ReferenceId == reference.Id && x.Version == reference.CurrentVersion);
            var line = cast.FirstOrDefault(item => string.Equals(item.ReferenceId, referenceId, StringComparison.OrdinalIgnoreCase)).Line?.Invoke(reference.Name)
                ?? $"is {reference.Name} ({reference.Category.ToLowerInvariant()}).";
            var canPicture = version?.ImageAssetId is not null && BlockoutMotion.IsPictureCategory(reference.Category);
            castEntries.Add(new(reference.Id, reference.Name, reference.Category, version?.ImageAssetId, canPicture));
            if (version?.ImageAssetId is { } image && canPicture && castPictures.Count < BlockoutMotion.MaxCastPictures)
            {
                castPictures.Add((reference.Id, line));
                pictures.Add(new($"<Picture {castPictures.Count + 1}>", reference.Name, reference.Category, reference.Id, image));
            }
            else textOnly.Add(reference.Name);
        }

        var summary = new BlockoutMotionPlanSummary(Enabled, take, reencode, referenceFrames, framesRead, [.. pictures], [.. textOnly], null);
        return new(summary, takeAsset, packet.Width, packet.Height, referenceIds, castPictures, start, castEntries);
    }

    internal sealed record TakePacket(Guid BindingId, int Width, int Height, int FramesPerSecond, int FrameCount);

    internal sealed record GuideTake(JobRecord Job, AssetRecord Video, TakePacket Packet, SceneShotBindingRecord? Binding);
}

/// <summary>
/// H3's reference-to-video route. Binds the start draft, up to three cast
/// pictures, and the blockout take into <c>workflows/h3-video-reference.json</c>
/// in the order the prompt's tags name them, and keeps only the picture: H3's
/// own sound is not saved. It persists the prompt id before polling and
/// reconnects after a restart.
/// </summary>
public sealed class ComfyUiBlockoutMotionAdapter(IHttpClientFactory clients, IConfiguration configuration, GenerationSettingsStore? settings = null, IComfyUiProgressSource? progress = null) : IGenerationAdapter, IRecoverableGenerationAdapter, IVideoProfileSource
{
    public VideoProfileV1 DestinationProfile => VideoProfiles.H3Follow;

    public const string AdapterId = "comfyui-h3-blockout-motion";
    private bool Enabled => settings?.ComfyUiBlockoutMotionEnabled ?? configuration.GetValue(BlockoutMotion.EnabledKey, false);
    private string? WorkflowPath => ComfyUi.ResolveWorkflowPath(configuration[BlockoutMotion.WorkflowKey]);
    private Uri? Endpoint => Uri.TryCreate(settings?.ComfyUiEndpoint ?? configuration["Integrations:ComfyUi:Endpoint"], UriKind.Absolute, out var uri) ? uri : null;

    public GenerationAdapterSummary Describe()
    {
        var endpoint = Endpoint;
        var local = endpoint is not null && (endpoint.IsLoopback || configuration.GetValue("Integrations:ComfyUi:AllowRemote", false));
        var workflowReady = WorkflowPath is not null;
        var ready = Enabled && local && workflowReady;
        var state = !Enabled ? "Protected" : ready ? "Ready" : "NeedsSetup";
        var detail = !Enabled ? "Follow blockout motion is off. It is experimental: turn it on in Production setup to have H3 follow a shot's blockout take."
            : !local ? "The endpoint is invalid or non-loopback; remote ComfyUI requires explicit AllowRemote approval."
            : !workflowReady ? "The H3 reference workflow (workflows/h3-video-reference.json) is missing."
            : "H3 follows the blockout take's motion and the start draft's look. It joins the shared queue and never clears, interrupts, or edits ComfyUI.";
        return new(AdapterId, "ComfyUI H3 · follow blockout motion", "Local service", state, detail, ready, [GenerationRoute.FastDraft], [GenerationPurpose.Video]);
    }

    public bool CanResume(string providerRequestId) => Guid.TryParse(providerRequestId, out _);

    public async Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
    {
        var descriptor = Describe(); if (!descriptor.CanDispatch) throw new GenerationDispatchException(descriptor.Detail);
        var endpoint = Endpoint!; var client = clients.CreateClient("comfyui-generation");
        // Already submitted: reconnect first, never "nothing was submitted".
        if (context.ExistingProviderRequestId is { Length: > 0 } existingPromptId)
        {
            await context.ReportAsync(40, "Reconnecting to the existing ComfyUI video job", cancellationToken);
            await using var resumed = progress?.Watch(endpoint, ComfyUiWorkflowNodes.ClientIdFor(context.JobId), new Dictionary<string, ComfyUiNodeInfo>());
            resumed?.Track(existingPromptId);
            return await ComfyUiVideoGenerationAdapter.DownloadVideoAsync(client, endpoint, existingPromptId, context, configuration, resumed, cancellationToken);
        }
        await ComfyUi.EnsureReachableAsync(client, endpoint, cancellationToken);
        var motion = context.BlockoutMotion ?? throw new GenerationDispatchException("This packet has no blockout take. Prepare it with Follow blockout motion.");
        if (context.Composition is null || context.CompositionPath is null) throw new GenerationDispatchException("Follow blockout motion needs the start draft as Picture 1.");
        if (context.VideoFramesPerSecond is not (>= 1 and <= 120) || context.VideoFrameCount is not (>= 1 and <= 86_400))
            throw new GenerationDispatchException("The frozen video packet has no valid project frame rate or shot frame count. Prepare a new video manifest.");
        if (new FileInfo(WorkflowPath!).Length > ComfyUi.MaxWorkflowBytes) throw new GenerationDispatchException("The H3 reference workflow exceeds the 5 MB safety limit.");
        var raw = await File.ReadAllTextAsync(WorkflowPath!, cancellationToken);
        foreach (var required in new[] { "{{PROMPT}}", "{{INPUT_IMAGE}}", "{{REFERENCE_VIDEO}}", "{{VIDEO_FPS}}", "{{VIDEO_LENGTH}}" })
            if (!raw.Contains(required, StringComparison.Ordinal)) throw new GenerationDispatchException($"The H3 reference workflow must contain {required}.");

        // The cast in tag order: Picture 2 onward, exactly as frozen.
        var cast = motion.CastReferenceIds.Select(id => context.ReferenceImages.FirstOrDefault(item => string.Equals(item.Binding.Id, id, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (cast.Any(item => item.Asset is null)) throw new GenerationDispatchException("A cast picture frozen in this packet was not resolved. Prepare it again.");
        var slots = GenerationReferenceDispatchPlanner.CountComfyVisualSlots(raw);
        if (cast.Length > slots) throw new GenerationDispatchException($"This packet has {cast.Length} cast pictures, but the H3 reference workflow has {slots} slots.");

        var startName = await ComfyUi.UploadImageAsync(client, endpoint, context.CompositionPath, context.Composition.MimeType, context.Composition.OriginalFileName, cancellationToken);
        var castNames = new List<string>();
        foreach (var item in cast) castNames.Add(await ComfyUi.UploadImageAsync(client, endpoint, item.Path, item.Asset.MimeType, item.Asset.OriginalFileName, cancellationToken));
        var videoName = await ComfyUi.UploadImageAsync(client, endpoint, motion.VideoPath, motion.Video.MimeType, motion.Video.OriginalFileName, cancellationToken);

        var profile = ComfyUiVideoGenerationAdapter.VideoProfile.For(context.VideoQuality, context.VideoWidth, context.VideoHeight, context.DeliveryWidth, context.DeliveryHeight);
        string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        raw = raw.Replace("\"{{PROMPT}}\"", JsonSerializer.Serialize(motion.Prompt), StringComparison.Ordinal)
            .Replace("\"{{INPUT_IMAGE}}\"", JsonSerializer.Serialize(startName), StringComparison.Ordinal)
            .Replace("\"{{REFERENCE_VIDEO}}\"", JsonSerializer.Serialize(videoName), StringComparison.Ordinal);
        for (var slot = 0; slot < castNames.Count; slot++)
            raw = raw.Replace($"\"{{{{REFERENCE_IMAGE_{slot + 1}}}}}\"", JsonSerializer.Serialize(castNames[slot]), StringComparison.Ordinal);
        raw = raw.Replace("{{VIDEO_WIDTH}}", Number(profile.Width), StringComparison.Ordinal)
            .Replace("{{VIDEO_HEIGHT}}", Number(profile.Height), StringComparison.Ordinal)
            .Replace("{{VIDEO_STEPS}}", Number(profile.Steps), StringComparison.Ordinal)
            .Replace("{{VIDEO_OUTPUT_WIDTH}}", Number(profile.OutputWidth), StringComparison.Ordinal)
            .Replace("{{VIDEO_OUTPUT_HEIGHT}}", Number(profile.OutputHeight), StringComparison.Ordinal)
            .Replace("{{VIDEO_FPS}}", Number(context.VideoFramesPerSecond.Value), StringComparison.Ordinal)
            .Replace("{{VIDEO_LENGTH}}", Number(context.VideoFrameCount.Value), StringComparison.Ordinal)
            .Replace("\"{{VIDEO_FILENAME_PREFIX}}\"", JsonSerializer.Serialize($"storyboard-studio/h3-follow-{profile.Label.ToLowerInvariant()}"), StringComparison.Ordinal);
        var seed = context.VideoSeed ?? (BitConverter.ToInt64(Convert.FromHexString(context.ManifestHash[..16])) & long.MaxValue);
        raw = raw.Replace("\"{{SEED}}\"", seed.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        JsonNode? workflow; try { workflow = JsonNode.Parse(raw); } catch (JsonException ex) { throw new GenerationDispatchException("The H3 reference workflow is invalid after placeholder binding.", false, null, ex); }
        // A shot with fewer cast pictures drops the unused slots and their links,
        // so the node numbers only the pictures it was given.
        for (var slot = castNames.Count + 1; slot <= slots; slot++) ComfyUi.PruneUnboundOptionalNodes(workflow, $"{{{{REFERENCE_IMAGE_{slot}}}}}");

        var clientId = ComfyUiWorkflowNodes.ClientIdFor(context.JobId);
        await using var watch = progress?.Watch(endpoint, clientId, ComfyUiWorkflowNodes.Map(workflow));
        using var submit = await client.PostAsJsonAsync(new Uri(endpoint, "/prompt"), new { prompt = workflow, client_id = clientId }, cancellationToken);
        var requestId = submit.Headers.TryGetValues("x-request-id", out var requestIds) ? requestIds.FirstOrDefault() : null;
        var body = await ComfyUi.ReadControlJsonAsync(submit.Content, "The ComfyUI video submission response exceeded the 5 MB safety limit.", true, requestId, cancellationToken);
        if (!submit.IsSuccessStatusCode) throw new GenerationDispatchException(ComfyUiRejection.Describe((int)submit.StatusCode, body, "H3 reference video"), true, requestId);
        string promptId;
        try { using var json = JsonDocument.Parse(body); promptId = json.RootElement.GetProperty("prompt_id").GetString() ?? throw new JsonException(); }
        catch (Exception ex) { throw new GenerationDispatchException("ComfyUI did not return a video prompt id.", true, requestId, ex); }
        watch?.Track(promptId);
        await context.ReportSubmittedAsync(38, "Submitted to ComfyUI", promptId, cancellationToken);
        return await ComfyUiVideoGenerationAdapter.DownloadVideoAsync(client, endpoint, promptId, context, configuration, watch, cancellationToken);
    }
}
