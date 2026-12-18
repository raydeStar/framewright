using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01 · plans a shot's video for every registered destination from one pinned
/// performance, and saves which take and destination the artist chose.
/// Planning reads the open project's own records and asks no provider anything:
/// no upload, no request to ComfyUI or any other service, nothing queued or
/// spent. Saving writes only the shot's choice.
/// </summary>
public sealed class VideoPlanningService(
    StudioDbContext db,
    BlockoutMotionService motion,
    IEnumerable<IGenerationAdapter> adapters,
    IEnumerable<IVideoProfileSource> standalone,
    TimeProvider clock)
{
    /// <summary>Every registered destination: adapters that describe a video profile, then profiles registered on their own.</summary>
    public IReadOnlyList<VideoProfileV1> Profiles()
        => [.. adapters.OfType<IVideoProfileSource>().Select(item => item.DestinationProfile)
            .Concat(standalone.Select(item => item.DestinationProfile))
            .DistinctBy(profile => profile.Id, StringComparer.OrdinalIgnoreCase)];

    public async Task<RepositoryResult<ShotVideoChoiceState>> ChoiceAsync(Guid shotId, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        return shot is null
            ? RepositoryResult<ShotVideoChoiceState>.NotFound()
            : RepositoryResult<ShotVideoChoiceState>.Ok(new(MapChoice(shot)));
    }

    public async Task<RepositoryResult<ShotVideoChoiceState>> SaveChoiceAsync(Guid shotId, SaveShotVideoChoiceRequest request, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<ShotVideoChoiceState>.NotFound();
        if (!string.Equals(request.Mode, ShotVideoModes.FollowPerformance, StringComparison.Ordinal))
            return RepositoryResult<ShotVideoChoiceState>.Invalid("Only Follow this performance is saved as a shot's video choice. Explore from a still is a separate action with its own brief.");
        var profile = Profiles().SingleOrDefault(item => string.Equals(item.Id, request.DestinationId, StringComparison.OrdinalIgnoreCase));
        if (profile is null) return RepositoryResult<ShotVideoChoiceState>.Invalid("That video destination is not registered in this studio.");
        if (!profile.FollowsPerformance) return RepositoryResult<ShotVideoChoiceState>.Invalid(profile.Remedy ?? VideoProfiles.ImageOnlyRemedy);
        if (shot.VideoChoiceRevision != request.ExpectedRevision)
            return RepositoryResult<ShotVideoChoiceState>.Conflict($"{shot.Code}'s video choice was saved elsewhere since you opened it. Reopen the shot before saving again.");
        var take = (await motion.TakesAsync(shot, cancellationToken)).SingleOrDefault(item => item.Job.Id == request.RenderJobId);
        if (take is null) return RepositoryResult<ShotVideoChoiceState>.Invalid("That render is not a finished blockout take of this shot. Choose one of its takes.");
        if (!string.Equals(take.Video.ContentHash, request.ContentHash, StringComparison.OrdinalIgnoreCase))
            return RepositoryResult<ShotVideoChoiceState>.Conflict("That take's video is not the one you reviewed. Reopen the shot and choose the take again.");
        if (request.FromFrame != 0 || request.ToFrame != take.Packet.FrameCount)
            return RepositoryResult<ShotVideoChoiceState>.Invalid(string.Create(CultureInfo.InvariantCulture,
                $"A guide follows its whole take, frames 0 to {take.Packet.FrameCount}. To follow part of it, change the shot's length and render a new take."));

        var unchanged = shot.VideoChoiceMode == request.Mode && shot.VideoGuideJobId == take.Job.Id
            && string.Equals(shot.VideoGuideContentHash, take.Video.ContentHash, StringComparison.OrdinalIgnoreCase)
            && shot.VideoGuideFromFrame == request.FromFrame && shot.VideoGuideToFrame == request.ToFrame
            && string.Equals(shot.VideoDestinationId, profile.Id, StringComparison.Ordinal);
        if (unchanged) return RepositoryResult<ShotVideoChoiceState>.Ok(new(MapChoice(shot)));

        shot.VideoChoiceMode = request.Mode;
        shot.VideoGuideJobId = take.Job.Id;
        shot.VideoGuideAssetId = take.Video.Id;
        shot.VideoGuideContentHash = take.Video.ContentHash;
        shot.VideoGuideBindingId = take.Packet.BindingId;
        shot.VideoGuideFromFrame = request.FromFrame;
        shot.VideoGuideToFrame = request.ToFrame;
        shot.VideoDestinationId = profile.Id;
        shot.VideoChoiceRevision++;
        shot.VideoChoiceSavedAt = clock.GetUtcNow();
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(),
            Type = "VideoChoiceSaved",
            TargetType = "Shot",
            TargetId = shot.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new
            {
                revision = shot.VideoChoiceRevision, mode = shot.VideoChoiceMode, renderJobId = take.Job.Id, assetId = take.Video.Id,
                contentHash = take.Video.ContentHash, bindingId = take.Packet.BindingId, fromFrame = request.FromFrame, toFrame = request.ToFrame,
                destinationId = profile.Id,
            }),
            CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        return RepositoryResult<ShotVideoChoiceState>.Ok(new(MapChoice(shot)));
    }

    /// <summary>
    /// One plan per destination from the same guide: the take named, else the
    /// pinned take, else (no pin) the newest. Restricted to the open project,
    /// this shot at the version the artist sees, and a take of this shot.
    /// </summary>
    public async Task<RepositoryResult<ShotVideoPlansSummary>> PlanAsync(
        Guid shotId, int expectedShotVersion, Guid? renderJobId, Guid? startCandidateId, VideoQuality quality, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<ShotVideoPlansSummary>.NotFound();
        if (shot.Version != expectedShotVersion)
            return RepositoryResult<ShotVideoPlansSummary>.Conflict($"The shot changed from version {expectedShotVersion} to {shot.Version}. Refresh before planning video.");
        if (quality == VideoQuality.Max)
            return RepositoryResult<ShotVideoPlansSummary>.Invalid("Max is made by promoting an approved take. Plan a Low, Medium or High pass.");
        if (renderJobId is { } named && !await motion.IsTakeAsync(shot.Id, named, cancellationToken))
            return RepositoryResult<ShotVideoPlansSummary>.NotFound();
        var project = await db.Projects.AsNoTracking().SingleAsync(x => x.Id == shot.ProjectId, cancellationToken);

        var takes = await motion.TakesAsync(shot, cancellationToken);
        var newest = takes.Count > 0 ? takes[0].Job.Id : (Guid?)null;
        VideoGuideTakeSummary Map(BlockoutMotionService.GuideTake take) => new(
            take.Job.Id, take.Video.Id, take.Video.ContentHash, take.Packet.BindingId, take.Binding?.SceneVersion ?? 0, take.Binding?.ShotVersion ?? 0,
            take.Packet.FramesPerSecond, take.Packet.FrameCount, Math.Round(take.Packet.FrameCount / (double)take.Packet.FramesPerSecond, 3),
            take.Job.CompletedAt, take.Job.Id == shot.VideoGuideJobId, take.Job.Id == newest);

        var resolved = await motion.ResolveAsync(shot, startCandidateId, renderJobId, cancellationToken);
        var followed = resolved.Summary.Take is { } take ? takes.SingleOrDefault(item => item.Job.Id == take.JobId) : null;
        var guide = followed is null ? null : Map(followed);
        var refusal = resolved.Summary.Refusal ?? (followed is null ? "The blockout take's video is no longer in the library. Render the take again." : null);

        var cast = resolved.Cast ?? [];
        var pictureIds = cast.Where(item => item.Picture).Select(item => item.ImageAssetId!.Value).ToArray();
        var pictureHashes = await db.Assets.AsNoTracking().Where(x => pictureIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.ContentHash, cancellationToken);
        var intentDigest = Digest(new
        {
            version = 1,
            projectId = shot.ProjectId,
            shotId = shot.Id,
            shotVersion = shot.Version,
            guide = followed is null ? null : new
            {
                renderJobId = followed.Job.Id, assetId = followed.Video.Id, contentHash = followed.Video.ContentHash, bindingId = followed.Packet.BindingId,
                fromFrame = 0, toFrame = followed.Packet.FrameCount, framesPerSecond = followed.Packet.FramesPerSecond,
            },
            start = resolved.Start is null ? null : new { assetId = resolved.Start.Id, contentHash = resolved.Start.ContentHash },
            cast = cast.Select(item => new { referenceId = item.ReferenceId, picture = item.Picture ? pictureHashes.GetValueOrDefault(item.ImageAssetId!.Value) : null }),
            deliveryFrames = shot.DurationFrames,
            framesPerSecond = project.FramesPerSecond,
        });

        var context = new VideoPlanner.Context(
            intentDigest, refusal, followed is null ? null : new VideoPlanner.Guide(followed.Video.ContentHash, followed.Packet.FramesPerSecond, followed.Packet.FrameCount, followed.Packet.Width, followed.Packet.Height),
            shot.DurationFrames, project.FramesPerSecond, project.DeliveryWidth, project.DeliveryHeight, quality,
            resolved.Start is null ? null : new VideoPlanner.Picture("Start frame", "start", resolved.Start.ContentHash),
            [.. cast.Select(item => new VideoPlanner.CastMember(item.Name, item.Picture ? pictureHashes.GetValueOrDefault(item.ImageAssetId!.Value) : null))]);
        // Destinations that can follow the performance first, each in the order it was registered.
        var plans = Profiles().OrderByDescending(profile => profile.FollowsPerformance)
            .Select(profile => VideoPlanner.Plan(profile, context, Route(profile))).ToArray();
        return RepositoryResult<ShotVideoPlansSummary>.Ok(new(
            shot.Id, shot.Version, intentDigest, guide, guide is not null && guide.Pinned, [.. takes.Select(Map)], MapChoice(shot), plans, refusal));
    }

    /// <summary>The destination's route as its adapter describes itself: configuration only, never a provider call.</summary>
    private GenerationAdapterSummary? Route(VideoProfileV1 profile)
        => profile.AdapterId is null ? null
            : adapters.FirstOrDefault(item => item.Describe().Id.Equals(profile.AdapterId, StringComparison.OrdinalIgnoreCase))?.Describe();

    private static ShotVideoChoiceSummary? MapChoice(ShotRecord shot)
        => shot.VideoChoiceMode is null || shot.VideoGuideJobId is null || shot.VideoGuideAssetId is null || shot.VideoGuideContentHash is null
            || shot.VideoGuideBindingId is null || shot.VideoDestinationId is null
            ? null
            : new(shot.VideoChoiceRevision, shot.VideoChoiceMode, shot.VideoGuideJobId.Value, shot.VideoGuideAssetId.Value, shot.VideoGuideContentHash,
                shot.VideoGuideBindingId.Value, shot.VideoGuideFromFrame ?? 0, shot.VideoGuideToFrame ?? 0, shot.VideoDestinationId, shot.VideoChoiceSavedAt);

    internal static string Digest(object value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, DigestJson)))).ToLowerInvariant();

    private static readonly JsonSerializerOptions DigestJson = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// The pure half of V01 planning: one destination's plan from one guide, with
/// no I/O at all. Only the destination's own parts (its size, frame grid,
/// translated inputs, exposure and estimate) differ between profiles; the
/// guide, start frame and cast are the same for every one.
/// </summary>
public static class VideoPlanner
{
    public const string Ready = "Ready";
    public const string NeedsDecision = "NeedsDecision";
    public const string Unavailable = "Unavailable";

    /// <param name="Width">The take's picture size; 0 when unknown, and then no resize is planned.</param>
    public sealed record Guide(string ContentHash, int FramesPerSecond, int FrameCount, int Width = 0, int Height = 0);
    public sealed record Picture(string Name, string Role, string? ContentHash);
    public sealed record CastMember(string Name, string? PictureHash);
    public sealed record Context(
        string IntentDigest, string? Refusal, Guide? Guide, int ShotFrames, int ProjectFramesPerSecond,
        int DeliveryWidth, int DeliveryHeight, VideoQuality Quality, Picture? Start, IReadOnlyList<CastMember> Cast);

    public static VideoPlanSummary Plan(VideoProfileV1 profile, Context context, GenerationAdapterSummary? route)
    {
        var profileDigest = VideoPlanningService.Digest(profile);
        var (width, height) = profile.NativeWidth is { } fixedWidth && profile.NativeHeight is { } fixedHeight
            ? (fixedWidth, fixedHeight)
            : ProductionVideoContract.VideoCanvas(context.DeliveryWidth, context.DeliveryHeight, context.Quality);
        // V01b · a paid route that is switched off, or has no key, still plans: it says what would be
        // sent and how to turn it on, and it prepares nothing.
        var planningOnly = route is { CanDispatch: false, State: MetaMuseVideoAdapter.PlanningOnly };
        var canPrepare = profile.AdapterId is not null && !planningOnly;
        var prepareNote = canPrepare ? null
            : planningOnly ? route!.Detail
            : $"Planning only: this build has no connection to {profile.Provider ?? profile.ShortName}, so nothing can be prepared or sent there yet.";
        var exposure = profile.Locality == VideoProfileV1.Remote
            ? $"Would upload media to {profile.Provider ?? profile.ShortName}. {profile.Retention}".Trim()
            : "Stays on this computer: the local ComfyUI reads the guide and pictures.";

        VideoPlanSummary Empty(string remedy, string? guideHash = null) => Seal(new(
            profile.Id, profile.Name, profile.ShortName, profile.Model, profile.Locality, Unavailable, remedy,
            profile.FollowsPerformance, canPrepare && profile.FollowsPerformance, prepareNote, context.IntentDigest, profileDigest, "",
            guideHash, 0, 0, 0, null, width, height, profile.FramesPerSecond, 0, 0, context.ShotFrames,
            context.DeliveryWidth, context.DeliveryHeight, "", [], [], profile.Unsupported,
            profile.FollowsPerformance ? exposure : "Nothing would be sent.", [], profile.Seed, null, profile.PricingDate, profile.Retention, profile.AdapterId));

        // An image-only destination cannot receive the guide at all: explain the gap, plan nothing.
        if (!profile.FollowsPerformance) return Empty(profile.Remedy ?? VideoProfiles.ImageOnlyRemedy);
        if (context.Guide is not { } guide || context.Refusal is not null) return Empty(context.Refusal ?? "There is no blockout take to follow.", context.Guide?.ContentHash);

        var guideFrames = Conform(guide.FrameCount, guide.FramesPerSecond, profile.FramesPerSecond);
        var guideSeconds = guideFrames / (double)profile.FramesPerSecond;
        if (guideSeconds < profile.MinGuideSeconds || guideSeconds > profile.MaxGuideSeconds)
            return Empty(string.Create(CultureInfo.InvariantCulture,
                $"The blockout take runs {guide.FrameCount / (double)guide.FramesPerSecond:0.##} seconds. {profile.ShortName} follows a reference video of {profile.MinGuideSeconds:0} to {profile.MaxGuideSeconds:0} seconds; change the shot's length and render a new take."), guide.ContentHash);
        // A fixed-size destination gets the take at its own size: a scaled library copy, never the take changed.
        var resize = profile.NativeWidth is { } nativeWidth && profile.NativeHeight is { } nativeHeight && guide.Width > 0 && guide.Height > 0
            && (guide.Width != nativeWidth || guide.Height != nativeHeight)
            ? string.Create(CultureInfo.InvariantCulture, $"Scaled from {guide.Width} × {guide.Height} to {nativeWidth} × {nativeHeight}")
            : null;
        var rate = guide.FramesPerSecond == profile.FramesPerSecond ? null
            : string.Create(CultureInfo.InvariantCulture, $"Re-encoded from {guide.FramesPerSecond} to {profile.FramesPerSecond} fps");
        var transformation = resize is null && rate is null ? null
            : $"{(resize is not null && rate is not null ? $"{rate} and {char.ToLowerInvariant(resize[0])}{resize[1..]}" : rate ?? resize)} as a new library copy; the take itself is unchanged.";

        // What it renders, and how much of the guide it reads.
        var shotFrames = Conform(context.ShotFrames, context.ProjectFramesPerSecond, profile.FramesPerSecond);
        int outputFrames;
        if (profile.MinOutputSeconds is { } minimum && profile.MaxOutputSeconds is { } maximum)
        {
            var seconds = (int)Math.Ceiling(shotFrames / (double)profile.FramesPerSecond - 1e-9);
            if (seconds > maximum)
                return Empty(string.Create(CultureInfo.InvariantCulture, $"{profile.ShortName} returns at most {maximum} seconds; this shot runs {shotFrames / (double)profile.FramesPerSecond:0.##}. Shorten the shot."), guide.ContentHash);
            outputFrames = Math.Max(minimum, seconds) * profile.FramesPerSecond;
        }
        else outputFrames = Aligned(shotFrames, profile.GuideGridStep, profile.GuideGridOffset);
        var framesRead = OnGrid(Math.Min(guideFrames, outputFrames), profile.GuideGridStep, profile.GuideGridOffset);

        // The inputs, translated into this destination's roles and order.
        var sends = new List<VideoPlanMediaSummary>();
        var guideMedia = new VideoPlanMediaSummary("guide", "video", string.Create(CultureInfo.InvariantCulture, $"Blockout take · {guideFrames} frames at {profile.FramesPerSecond} fps"),
            profile.Tagged ? "<Video 1>" : null, transformation is null ? guide.ContentHash : null, Silent: true);
        if (profile.GuideFirst) sends.Add(guideMedia);
        var wordsOnly = new List<string>();
        var pictures = 0;
        if (context.Start is { } start && profile.MaxPictures > 0)
        {
            pictures++;
            sends.Add(new(profile.FirstPictureRole, "image", start.Name, profile.Tagged ? "<Picture 1>" : null, start.ContentHash, false));
        }
        foreach (var member in context.Cast)
        {
            if (member.PictureHash is { } hash && pictures < profile.MaxPictures)
            {
                pictures++;
                sends.Add(new("cast", "image", member.Name, profile.Tagged ? $"<Picture {pictures}>" : null, hash, false));
            }
            else wordsOnly.Add(member.Name);
        }
        if (!profile.GuideFirst) sends.Add(guideMedia);

        // Delivery: the native picture against the project's canvas and length.
        var approvals = new List<string>();
        var status = Ready;
        var deliveryRatio = context.DeliveryWidth / (double)context.DeliveryHeight;
        string conversion;
        if (profile.NativeWidth is null)
            conversion = context.Quality == VideoQuality.High
                ? $"Rendered at {width} × {height}, then scaled to the {context.DeliveryWidth} × {context.DeliveryHeight} delivery canvas."
                : $"A {context.Quality} proxy at {width} × {height}; only a High pass is scaled to the {context.DeliveryWidth} × {context.DeliveryHeight} delivery canvas.";
        else if (Math.Abs(width / (double)height - deliveryRatio) < 0.01)
            conversion = string.Create(CultureInfo.InvariantCulture, $"Returned at {width} × {height} ({profile.AspectRatio}), then scaled {context.DeliveryWidth / (double)width:0.##}× to the {context.DeliveryWidth} × {context.DeliveryHeight} delivery canvas.");
        else
        {
            conversion = $"Returned at {width} × {height} ({profile.AspectRatio}) only; the {context.DeliveryWidth} × {context.DeliveryHeight} delivery canvas needs a crop or letterbox.";
            approvals.Add($"Choose how to fit {profile.AspectRatio} into the {context.DeliveryWidth} × {context.DeliveryHeight} delivery canvas.");
            status = NeedsDecision;
        }
        var deliveryFrames = context.ShotFrames;
        var trimmed = outputFrames - shotFrames;
        if (trimmed > 0) conversion += string.Create(CultureInfo.InvariantCulture, $" The last {trimmed} rendered frames are trimmed to the shot's {deliveryFrames}.");
        if (profile.FramesPerSecond != context.ProjectFramesPerSecond)
            conversion += string.Create(CultureInfo.InvariantCulture, $" Converted from {profile.FramesPerSecond} to {context.ProjectFramesPerSecond} fps.");

        int? estimate = null;
        if (profile.GuideUsdCentsPerSecond is { } guideRate && profile.OutputUsdCentsPerSecond is { } outputRate)
        {
            estimate = (int)Math.Ceiling(guideSeconds - 1e-9) * guideRate + outputFrames / profile.FramesPerSecond * outputRate;
            approvals.Add(string.Create(CultureInfo.InvariantCulture, $"Spend about ${estimate.Value / 100.0:0.00} on one attempt (prices as of {profile.PricingDate})."));
        }
        else if (profile.Locality == VideoProfileV1.Local) estimate = 0;
        if (profile.Locality == VideoProfileV1.Remote)
            approvals.Insert(0, $"Send the silent guide and {pictures} picture{(pictures == 1 ? "" : "s")} to {profile.Provider ?? profile.ShortName}.");
        if (approvals.Count > 0 && status == Ready) status = NeedsDecision;

        string? remedy = null;
        if (route is { CanDispatch: false, State: "Protected" or "NeedsSetup" })
        {
            status = Unavailable;
            remedy = route.Detail;
        }
        else if (!canPrepare) remedy = prepareNote;

        return Seal(new(
            profile.Id, profile.Name, profile.ShortName, profile.Model, profile.Locality, status, remedy,
            true, canPrepare && status != Unavailable, prepareNote, context.IntentDigest, profileDigest, "",
            guide.ContentHash, guideFrames, framesRead, guideFrames - framesRead, transformation,
            width, height, profile.FramesPerSecond, outputFrames, Math.Round(outputFrames / (double)profile.FramesPerSecond, 3), deliveryFrames,
            context.DeliveryWidth, context.DeliveryHeight, conversion, [.. sends], [.. wordsOnly], profile.Unsupported, exposure, [.. approvals],
            profile.Seed, estimate, profile.PricingDate, profile.Retention, profile.AdapterId));
    }

    /// <summary>A frame count at another rate, as the 24 fps re-encode makes it.</summary>
    public static int Conform(int frames, int fromFramesPerSecond, int toFramesPerSecond)
        => fromFramesPerSecond == toFramesPerSecond ? frames
            : (int)Math.Round(frames * (double)toFramesPerSecond / fromFramesPerSecond, MidpointRounding.AwayFromZero);

    /// <summary>The length rendered for a requested length: at least the offset, rounded up to the grid.</summary>
    public static int Aligned(int frames, int step, int offset)
    {
        if (step <= 1) return frames;
        var at = Math.Max(offset, frames);
        var over = (at - offset) % step;
        return over == 0 ? at : at + step - over;
    }

    /// <summary>The most frames on the grid that fit.</summary>
    public static int OnGrid(int frames, int step, int offset)
    {
        if (step <= 1) return Math.Max(0, frames);
        if (frames < offset) return 0;
        return frames - (frames - offset) % step;
    }

    private static VideoPlanSummary Seal(VideoPlanSummary plan) => plan with { PlanDigest = VideoPlanningService.Digest(plan with { PlanDigest = "" }) };
}
