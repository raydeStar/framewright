using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01 · VideoProfileV1: what one video destination can take and make, for one
/// route and model version. It is a description only: reading it asks no
/// provider anything, and it names no endpoint, node, credential or path.
/// A profile with no <see cref="AdapterId"/> can be planned but not prepared
/// or sent from this build.
/// </summary>
/// <param name="FollowsPerformance">Whether it can receive a guide video. An image-only destination says why not in <paramref name="Remedy"/>.</param>
/// <param name="Locality">Local or Remote: whether planning a send would expose media to another service.</param>
/// <param name="MaxPictures">Pictures it receives, the first of them the start draft (or look), then the cast.</param>
/// <param name="NativeWidth">Fixed native size, or null for the project's quality canvas.</param>
/// <param name="AspectRatio">The only ratio it returns, or null for the project's own.</param>
/// <param name="MinOutputSeconds">Output lengths in whole seconds, or null when it renders the shot's own length.</param>
/// <param name="GuideGridStep">It reads guide frames on a grid of step·k + offset (H3: 17k + 5); 1 reads every frame.</param>
public sealed record VideoProfileV1(
    string Id,
    string Name,
    string ShortName,
    string Model,
    string? AdapterId,
    string? Provider,
    bool FollowsPerformance,
    string Locality,
    int MaxPictures,
    string FirstPictureRole,
    bool Tagged,
    bool GuideFirst,
    int? NativeWidth,
    int? NativeHeight,
    string? AspectRatio,
    int FramesPerSecond,
    double MinGuideSeconds,
    double MaxGuideSeconds,
    int? MinOutputSeconds,
    int? MaxOutputSeconds,
    int GuideGridStep,
    int GuideGridOffset,
    bool Seed,
    int? GuideUsdCentsPerSecond,
    int? OutputUsdCentsPerSecond,
    string? PricingDate,
    string? Retention,
    string[] Unsupported,
    string? Remedy = null)
{
    public const string Local = "Local";
    public const string Remote = "Remote";
}

/// <summary>
/// A registered video destination. Adapters that make video describe theirs;
/// a destination with no adapter yet registers a profile on its own. The
/// planner lists every one it is given, so adding a destination is a
/// registration, not a change to the shot, scene or video panel.
/// </summary>
public interface IVideoProfileSource
{
    VideoProfileV1 DestinationProfile { get; }
}

public static class VideoProfiles
{
    public const string ImageOnlyRemedy = "This destination accepts still images only, so it cannot follow a performance. Explore from a still is a separate action with its own brief.";

    /// <summary>Local H3 through ComfyUI's reference node: follows the take, keeps nothing remote.</summary>
    public static readonly VideoProfileV1 H3Follow = new(
        ComfyUiBlockoutMotionAdapter.AdapterId, "MiniMax H3 · follow this performance", "H3",
        "MiniMax H3 reference-to-video, local ComfyUI", ComfyUiBlockoutMotionAdapter.AdapterId, null,
        FollowsPerformance: true, VideoProfileV1.Local,
        MaxPictures: 1 + BlockoutMotion.MaxCastPictures, FirstPictureRole: "start", Tagged: true, GuideFirst: false,
        NativeWidth: null, NativeHeight: null, AspectRatio: null, FramesPerSecond: BlockoutMotion.FramesPerSecond,
        MinGuideSeconds: BlockoutMotion.MinSeconds, MaxGuideSeconds: BlockoutMotion.MaxSeconds,
        MinOutputSeconds: null, MaxOutputSeconds: null, GuideGridStep: 17, GuideGridOffset: 5,
        Seed: true, GuideUsdCentsPerSecond: null, OutputUsdCentsPerSecond: null, PricingDate: null, Retention: null,
        Unsupported:
        [
            "No end frame: the take decides where the shot lands.",
            "No keyframe input: the start frame sets the look but is not pinned as the first frame.",
            "H3's own sound is not kept.",
        ]);

    /// <summary>Local H3 from start and end stills: video, but it accepts images only.</summary>
    public static readonly VideoProfileV1 H3FromStills = new(
        ComfyUiVideoGenerationAdapter.AdapterId, "MiniMax H3 · from stills", "H3 from stills",
        "MiniMax H3 image-to-video, local ComfyUI", ComfyUiVideoGenerationAdapter.AdapterId, null,
        FollowsPerformance: false, VideoProfileV1.Local,
        MaxPictures: 2, FirstPictureRole: "start", Tagged: false, GuideFirst: false,
        NativeWidth: null, NativeHeight: null, AspectRatio: null, FramesPerSecond: 24,
        MinGuideSeconds: 0, MaxGuideSeconds: 0, MinOutputSeconds: null, MaxOutputSeconds: null, GuideGridStep: 1, GuideGridOffset: 0,
        Seed: true, GuideUsdCentsPerSecond: null, OutputUsdCentsPerSecond: null, PricingDate: null, Retention: null,
        Unsupported: ["No guide video: it receives a start frame and an optional end frame."],
        Remedy: ImageOnlyRemedy);
}

/// <summary>
/// Meta Muse Video 2. The figures are the goal's planning assumptions dated
/// 2026-12-17: 1280 × 720 at 24 fps (16:9 only), one silent guide of at least
/// 4 s plus a look and a cast picture, output of 4 to 30 whole seconds, no
/// seed, 8 cents a second for the guide and for the output. V01b connects it
/// to <see cref="MetaMuseVideoDestination"/>, whose hosted adapter registers
/// it; while that is off or has no Meta key it stays planning only, and it
/// never sends anything without the artist's explicit upload approval.
/// </summary>
public static class MuseVideo2Profile
{
    public const string Id = "meta-muse-video-2";

    public static VideoProfileV1 Profile { get; } = new(
        Id, "Meta Muse Video 2 · edit this performance", "Muse Video 2",
        "Meta Muse Video 2 (planning assumptions, 2026-12-17)", AdapterId: Id, Provider: "Meta",
        FollowsPerformance: true, VideoProfileV1.Remote,
        MaxPictures: 2, FirstPictureRole: "look", Tagged: false, GuideFirst: true,
        NativeWidth: 1280, NativeHeight: 720, AspectRatio: "16:9", FramesPerSecond: 24,
        MinGuideSeconds: 4, MaxGuideSeconds: 30, MinOutputSeconds: 4, MaxOutputSeconds: 30, GuideGridStep: 1, GuideGridOffset: 0,
        Seed: false, GuideUsdCentsPerSecond: 8, OutputUsdCentsPerSecond: 8, PricingDate: "2026-12-17",
        Retention: "Results expire after 30 days, and the service is outside zero data retention.",
        Unsupported:
        [
            "No selectable seed.",
            "Returned audio is archived and muted on the editing copy.",
            "No end frame: the guide decides where the shot lands.",
        ]);
}
