using System.Text.Json.Serialization;

namespace StoryboardStudio.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShotStage
{
    Sketch,
    Draft,
    Final,
    Video
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApprovalState
{
    Working,
    NeedsWork,
    Ratified
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IntegrationState
{
    Connected,
    Ready,
    NeedsSetup,
    Offline,
    Protected
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum JobState
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GenerationRoute
{
    FastDraft,
    PrecisionDraft
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GenerationPurpose
{
    Draft,
    Final,
    Video,
    // A library picture with its background removed; never a shot render.
    Cutout,
    // A picture seen from another place around its subject, as a draft on a shot.
    NewAngle
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VideoQuality
{
    Low,
    Medium,
    High,
    Max
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ManifestState
{
    Prepared,
    Dispatched,
    Completed,
    Failed,
    Cancelled
}

/// <summary>
/// A note on one scene object. It reports whether the revision it was anchored
/// to is still the one in the scene, so a note never silently describes
/// geometry that has changed underneath it.
/// </summary>
public sealed record SceneAnnotationSummary(
    Guid Id, Guid SceneId, Guid InstanceId, Guid AssetId, string InstanceName,
    double[] Anchor, SceneCameraSummary Camera, string Body, string State,
    bool Stale, bool Orphaned, DateTimeOffset CreatedAt);

public sealed record CreateSceneAnnotationRequest(Guid InstanceId, double[] Anchor, SceneCameraSummary Camera, string Body);

/// <summary>A staged change to exactly one instance. Applying it is the artist's move.</summary>
public sealed record SceneProposalSummary(
    Guid Id, Guid SceneId, Guid InstanceId, string InstanceName, int BaseSceneVersion,
    string Direction, string Rationale,
    double[]? Position, double[]? Rotation, double[]? Scale,
    string State, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, DateTimeOffset? AppliedAt);

public sealed record CreateSceneProposalRequest(
    Guid SceneId, Guid InstanceId, int ExpectedSceneVersion, string ObservedStateToken,
    string Direction, string Rationale,
    double[]? Position, double[]? Rotation, double[]? Scale, string IdempotencyKey,
    double ObservedSceneTime = 0);

/// <summary>Where the scene's inspection camera sits. Orbit values, not a matrix, so a saved view reopens exactly.</summary>
public sealed record SceneCameraSummary(double Yaw, double Pitch, double Distance, double[] Target, double FieldOfView);

/// <summary>Persisted scene lighting, including local practical lights in metres.</summary>
public sealed record ScenePointLightSummary(Guid Id, string Name, double[] Position, string Color, double Intensity, double Distance, bool CastShadow = false);
public sealed record SceneEnvironmentSummary(double KeyIntensity, double KeyYaw, double KeyPitch, double AmbientIntensity,
    string KeyColor = "#ffffff", string AmbientColor = "#ffffff", string BackgroundColor = "#171b19",
    double Exposure = 1, bool Cinematic = false, bool ShowGrid = true, ScenePointLightSummary[]? PointLights = null);

/// <summary>
/// Simple geometry standing in for an object that has no library model yet. A
/// placeholder is a real object in the scene with its own identity and
/// transform, so replacing it later does not disturb anything around it.
/// </summary>
/// <summary>
/// Simple stand-in geometry. A Person stand-in also carries a pose preset,
/// and a Card shows one library image; every other shape has neither.
/// Absent fields are left out of JSON, so every other shape serialises exactly
/// as it did before people and cards existed and frozen snapshots of those
/// scenes are unchanged. A card's picture URL and content hash are the
/// service's description of the image; a save sends only its asset id.
/// <para>
/// A person may also be cast, with the Sketch blocker's vocabulary: an
/// <see cref="IdentityMode"/> of "Exact character" (which names
/// <see cref="CharacterReferenceId"/>) or "Anonymous", and an optional
/// appearance or role authority in <see cref="WardrobeReferenceId"/>. An uncast
/// person ("Unique person" with no appearance authority) leaves all three
/// out. A card's <see cref="CardRole"/> is "Replace" when it stands in for a
/// subject the finished frame should render; the default, a background plate
/// to keep, is left out.
/// </para>
/// </summary>
public sealed record ScenePlaceholderSummary(string Shape, double[] Size,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Pose = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ImageAssetId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImageUrl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImageContentHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IdentityMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CharacterReferenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WardrobeReferenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CardRole = null,
    // A Person's custom pose: an XYZ turn in radians for every joint. Null for a
    // preset, which Pose names; with turns, Pose is the preset it started from.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, double[]>? Joints = null);

/// <summary>
/// One placed object. It is either pinned to an exact model revision or drawn
/// as a placeholder, never both, and it reports whether that revision can still
/// be loaded, so a scene opens honestly rather than silently dropping something
/// it cannot draw.
/// </summary>
public sealed record SceneInstanceSummary(
    Guid Id, Guid? AssetId, string Name,
    double[] Position, double[] Rotation, double[] Scale,
    string AssetName, int RevisionNumber, string? ContentUrl,
    bool Available, bool Archived, double[] Dimensions,
    ScenePlaceholderSummary? Placeholder = null, string? Role = null, Guid? PlanId = null,
    SceneClipBindingSummary? Clip = null, SceneRigidMotionSummary? Motion = null);

public sealed record SceneSummary(
    Guid Id, string Name, int Version,
    SceneCameraSummary Camera, SceneEnvironmentSummary Environment,
    SceneInstanceSummary[] Instances, DateTimeOffset UpdatedAt);

public sealed record SceneListItem(Guid Id, string Name, int Version, int InstanceCount, DateTimeOffset UpdatedAt);

public sealed record CreateSceneRequest(string Name);

public sealed record SaveSceneInstanceRequest(
    Guid Id, Guid? AssetId, string Name, double[] Position, double[] Rotation, double[] Scale,
    ScenePlaceholderSummary? Placeholder = null,
    SceneClipBindingSummary? Clip = null,
    SceneRigidMotionSummary? Motion = null);

public sealed record SaveSceneRequest(
    int ExpectedVersion, string Name,
    SceneCameraSummary Camera, SceneEnvironmentSummary Environment,
    SaveSceneInstanceRequest[] Instances);

/// <summary>
/// An immutable handoff from one saved scene version into one working shot
/// revision. SnapshotHash covers the complete scene, shot camera, timing, and
/// delivery contract recorded by the service when the still was accepted.
/// </summary>
public sealed record SceneShotBindingSummary(
    Guid Id, Guid SceneId, string SceneName, int SceneVersion,
    Guid ShotId, string ShotCode, int ShotVersion,
    SceneCameraSummary Camera, double StartTime, double EndTime, double StillTime,
    int DeliveryWidth, int DeliveryHeight, int FramesPerSecond, string ColorSpace,
    string SnapshotHash, Guid StillAssetId, string StillAssetUrl, DateTimeOffset CreatedAt);

/// <summary>
/// One object as a scene still shows it, derived by the service from the
/// still's frozen snapshot. Position and size are fractions of the frame (0,0
/// top left) and describe the part the frame shows. <see cref="Cropped"/> names
/// the frame edges the object crosses, and "camera" when part of it is behind
/// the lens. Kind is the stand-in shape, or "Model" for a library model.
/// </summary>
public sealed record SceneBlockingObjectSummary(
    Guid InstanceId, string Name, string Kind,
    double CentreAcross, double CentreDown, double Width, double Height,
    string[] Cropped,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Pose = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Facing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FullBody = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IdentityMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CharacterReferenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WardrobeReferenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CardRole = null,
    bool MovesDuringShot = false,
    // For a custom pose: the limbs that differ from Pose, the nearest preset.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? PoseChanges = null,
    // For an object turning on a pivot, or a character an advancing clip has
    // walked (scene motion only): the still's time, in seconds, at which its
    // placement was worked out. Null when the placement is the saved one.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? PlacedAt = null);

/// <summary>An object of the saved scene that the still does not show, and why.</summary>
public sealed record SceneBlockingOmissionSummary(Guid InstanceId, string Name, string Reason);

/// <summary>
/// What a render from this scene still would tell the generator about its
/// objects: the frame-placed objects, the ones left out, the floor stand-ins,
/// and the contract text. Derived from the binding's frozen snapshot only, so
/// later scene edits never reach an older still; deriving it starts no work.
/// </summary>
public sealed record SceneBlockingContractSummary(
    Guid BindingId, Guid SceneId, string SceneName, int SceneVersion, string ShotCode, string SnapshotHash,
    SceneBlockingObjectSummary[] Objects, SceneBlockingOmissionSummary[] Omitted, string[] Grounds, string Contract);

/// <summary>
/// Render a finished draft from one scene still with the chosen engine.
/// ExpectedShotVersion is the shot version the artist saw; a later draft made
/// from the same still does not make the still stale. StartCandidateId makes
/// it an end to match: a finished draft of this shot, rendered from another
/// still of the same scene, is attached first as the continuity anchor.
/// </summary>
public sealed record RenderFromBlockoutRequest(int ExpectedShotVersion, string AdapterId, Guid? StartCandidateId = null);

/// <summary>
/// B06: see a picture from another place around its subject, as a draft on
/// the target shot. Rotate is degrees around the subject from its front,
/// toward its right, snapped to 45; tilt and zoom are the heights and
/// distances the multiple-angles LoRA learned. Preparing sends nothing.
/// </summary>
public sealed record NewAngleRequest(int ExpectedShotVersion, Guid SourceAssetId, int Rotate, NewAngleTilt Tilt, NewAngleZoom Zoom);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NewAngleTilt { Low, Level, High, Top }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NewAngleZoom { Wide, Medium, Close }

/// <summary>
/// B09 (experimental, off by default): a video that takes its camera move and
/// blocking from the shot's animated blockout take, through H3's reference
/// node. The take is &lt;Video 1&gt;, the start frame &lt;Picture 1&gt;, and
/// the cast follows. Preparing sends nothing. Since B10 its takes promote to
/// Max like any video take.
/// TakeId is a take label that varies the seed; it never selects a take. V01:
/// GuideRenderJobId names the blockout take to follow. Without it the shot's
/// pinned take is used, and a shot with no pin falls back to its newest take.
/// </summary>
/// <param name="PlanDigest">V01a · the H3 plan the artist reviewed; when given, the packet is prepared only if planning now gives the same plan.</param>
public sealed record PrepareBlockoutMotionRequest(int ExpectedShotVersion, string MotionBrief, VideoQuality Quality = VideoQuality.Low, Guid? FirstFrameCandidateId = null, string? TakeId = null, Guid? GuideRenderJobId = null, string? PlanDigest = null);

/// <summary>The animated blockout take a plan follows: its rate and length as rendered.</summary>
public sealed record BlockoutMotionTakeSummary(Guid JobId, Guid AssetId, Guid BindingId, int FramesPerSecond, int FrameCount, double Seconds, DateTimeOffset? CompletedAt, string? ContentHash = null, bool Pinned = false);

/// <summary>One picture H3 would receive, by the tag the prompt calls it.</summary>
public sealed record BlockoutMotionPictureSummary(string Tag, string Name, string Role, string? ReferenceId = null, Guid? AssetId = null);

/// <summary>
/// What Follow blockout motion would send, read without saving or sending
/// anything: the take, whether it is re-encoded to 24 fps first, how many of
/// its frames H3 reads, the pictures in tag order, and the references that
/// travel as text only. Refusal says why it cannot be prepared yet.
/// </summary>
public sealed record BlockoutMotionPlanSummary(
    bool Enabled, BlockoutMotionTakeSummary? Take, bool Reencode, int ReferenceFrames, int FramesRead,
    BlockoutMotionPictureSummary[] Pictures, string[] TextOnly, string? Refusal);

/// <summary>
/// V01 · the performance a shot's video follows, pinned by the artist: the
/// finished blockout take (its render job, asset, content hash and binding)
/// and the frame range followed, [FromFrame, ToFrame). Where it would be made
/// is a destination profile id. Revision guards a stale save.
/// </summary>
public sealed record ShotVideoChoiceSummary(
    int Revision, string Mode, Guid RenderJobId, Guid AssetId, string ContentHash, Guid BindingId,
    int FromFrame, int ToFrame, string DestinationId, DateTimeOffset? SavedAt);

/// <summary>The saved choice, or none.</summary>
public sealed record ShotVideoChoiceState(ShotVideoChoiceSummary? Choice);

/// <summary>
/// Saves which take a shot's video follows and where it would be made. Mode is
/// FollowPerformance, the only mode V01 saves. The range must be the whole take.
/// </summary>
public sealed record SaveShotVideoChoiceRequest(
    int ExpectedRevision, Guid RenderJobId, string ContentHash, int FromFrame, int ToFrame, string DestinationId,
    string Mode = ShotVideoModes.FollowPerformance);

public static class ShotVideoModes
{
    public const string FollowPerformance = "FollowPerformance";
}

/// <summary>One finished blockout take of the shot, as a guide could pin it.</summary>
public sealed record VideoGuideTakeSummary(
    Guid RenderJobId, Guid AssetId, string ContentHash, Guid BindingId, int SceneVersion, int BindingShotVersion,
    int FramesPerSecond, int FrameCount, double Seconds, DateTimeOffset? CompletedAt, bool Pinned, bool Newest);

/// <summary>One file a destination would receive, in the order it receives them.</summary>
public sealed record VideoPlanMediaSummary(string Role, string Kind, string Name, string? Tag, string? ContentHash, bool Silent);

/// <summary>
/// V01 · VideoPlanV1: what one destination would make from the shot's pinned
/// performance, worked out from local data only. Status is Ready, NeedsDecision
/// or Unavailable, with a direct remedy. Nothing is uploaded, queued or spent;
/// CanPrepare says whether this build can prepare a packet for it at all.
/// </summary>
public sealed record VideoPlanSummary(
    string ProfileId, string Name, string ShortName, string Model, string Locality, string Status, string? Remedy,
    bool FollowsPerformance, bool CanPrepare, string? PrepareNote,
    string IntentDigest, string ProfileDigest, string PlanDigest,
    string? GuideHash, int GuideFrames, int GuideFramesRead, int UnreadGuideFrames, string? Transformation,
    int NativeWidth, int NativeHeight, int FramesPerSecond, int OutputFrames, double OutputSeconds, int DeliveryFrames,
    int DeliveryWidth, int DeliveryHeight, string DeliveryConversion,
    VideoPlanMediaSummary[] Sends, string[] WordsOnly, string[] Unsupported, string Exposure, string[] Approvals,
    bool Seed, int? EstimatedUsdCents, string? PricingDate, string? Retention, string? AdapterId = null);

/// <summary>
/// The plans for every registered video destination from one guide: the take
/// they follow (pinned, named in the request, or the newest), the shot's
/// takes to choose from, and the saved choice. Refusal says why there is no
/// guide to plan from.
/// </summary>
public sealed record ShotVideoPlansSummary(
    Guid ShotId, int ShotVersion, string IntentDigest, VideoGuideTakeSummary? Guide, bool GuidePinned,
    VideoGuideTakeSummary[] Takes, ShotVideoChoiceSummary? Choice, VideoPlanSummary[] Plans, string? Refusal);

/// <summary>V01a · export a shot's guide for a tool Framewright has no connection to. Nothing is uploaded: the folder is downloaded.</summary>
public sealed record ExportVideoGuideRequest(int ExpectedShotVersion, string Direction, Guid? GuideRenderJobId = null, string? Destination = null, Guid? FirstFrameCandidateId = null);

/// <summary>One file in an exported guide folder, with its SHA-256.</summary>
public sealed record VideoGuideExportFileSummary(string Path, string Role, string Sha256, long Bytes);

/// <summary>
/// A take returned from outside Framewright. Tool and settings are as typed and
/// unverified; the picture facts are what the probe read. Never current or
/// approved by itself.
/// </summary>
public sealed record VideoTakeImportSummary(
    Guid Id, Guid ReturnId, Guid AssetId, string ContentUrl, string ContentHash, int Attempt, string Tool, string Settings,
    int Width, int Height, double FramesPerSecond, long FrameCount, double DurationSeconds, string Origin, string[] Notes,
    DateTimeOffset CreatedAt, bool Duplicate = false);

/// <summary>An exported guide, its return ID, and the takes imported against it. <paramref name="Stale"/> says why it can no longer take a return.</summary>
public sealed record VideoGuideExportSummary(
    Guid ReturnId, Guid ShotId, string ShotCode, int ShotVersion, Guid GuideRenderJobId, string GuideContentHash,
    int FramesPerSecond, int FrameCount, string Destination, string ManifestHash, VideoGuideExportFileSummary[] Files,
    string DownloadUrl, string? Stale, VideoTakeImportSummary[] Takes, DateTimeOffset CreatedAt);

public sealed record ShotVideoGuideExportsSummary(Guid ShotId, VideoGuideExportSummary[] Exports);

/// <summary>V01a · one input a frozen H3 follow packet names, checked against the library now.</summary>
public sealed record H3PacketMediaCheck(string Tag, string Role, Guid AssetId, string ContentHash, bool Present, bool HashMatches);

public sealed record H3PacketCheck(string Name, bool Passed, string Detail);

/// <summary>
/// V01a · what a frozen H3 follow packet would give H3, read offline: the
/// guide frames it reads and leaves, the ordered media and tags, the prompt and
/// workflow hashes, and the guards it would meet. Nothing is sent or changed.
/// </summary>
public sealed record H3PacketDiagnosticsSummary(
    Guid ManifestId, int SchemaVersion, string AdapterId, Guid TakeJobId, string TakeContentHash, int TakeFramesPerSecond, int TakeFrameCount,
    Guid ReferenceAssetId, string ReferenceContentHash, int ReferenceFrames, bool Reencoded, int ShotFrames, int OutputFrames,
    int FramesRead, int UnreadFrames, double ReadSeconds, double? UnreadFromSeconds, int? HoldFramesForFullRead, string Coverage,
    string PromptSha256, string[] PromptTags, H3PacketMediaCheck[] Media, string? WorkflowSha256, int? WorkflowCastSlots,
    H3PacketCheck[] Checks, bool ProviderCallMade);

/// <summary>
/// V01b · prepares a packet for one hosted video destination (Meta Muse Video
/// 2 today) that follows the shot's pinned take. The direction is the artist's
/// plain words: Framewright adds the destination's tags, so typed tags are
/// refused. <paramref name="PlanDigest"/> is the plan the artist reviewed for
/// that destination; a changed plan is refused.
/// </summary>
public sealed record PrepareHostedVideoRequest(
    int ExpectedShotVersion, string MotionBrief, Guid? FirstFrameCandidateId = null, Guid? GuideRenderJobId = null,
    string? PlanDigest = null, string? TakeId = null);

/// <summary>V01b · one file the hosted packet would upload, in upload order.</summary>
/// <summary>One file a hosted attempt uploads: its library name, and the role name it is actually sent under.</summary>
public sealed record HostedUploadFileSummary(string Role, string Tag, string Name, string SentAs, string Kind, Guid AssetId, long Bytes, string Sha256);

/// <summary>
/// V01b · what the artist approves before anything leaves the computer: every
/// file, the estimate, and the provider's terms as Framewright understands
/// them. <paramref name="ConsentDigest"/> binds the approval to exactly this view.
/// </summary>
public sealed record HostedVideoConsentSummary(
    Guid ManifestId, string ManifestHash, string ShotCode, string Provider, string Model, string EndpointHost,
    HostedUploadFileSummary[] Files, long TotalBytes, int EstimatedUsdCents, string? PricingDate, string[] Notices, string Prompt,
    string ConsentDigest, bool CanGenerate, string? Blocked);

/// <summary>V01b · Upload and generate: the approval of one consent view, dispatched in the same step.</summary>
public sealed record HostedVideoGenerateRequest(string ExpectedManifestHash, string ConsentDigest);

/// <summary>
/// V01b · one hosted attempt as Framewright owns it: the job, the provider's id
/// and status as the provider gave them, the muted editing copy and the
/// archived original. A hosted take is never current or approved by itself.
/// <paramref name="ProfileId"/>, <paramref name="Destination"/> and
/// <paramref name="Provider"/> say which destination made it.
/// </summary>
public sealed record HostedVideoTakeSummary(
    Guid JobId, Guid ManifestId, string ManifestHash, string State, int Progress, string Phase, string? Error,
    string? RemoteVideoId, string? RemoteStatus, Guid? EditingAssetId, string? EditingUrl, Guid? OriginalAssetId, string? OriginalUrl,
    int EstimatedUsdCents, string? ActualUsage, bool Stale, string Origin, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt,
    string ProfileId, string Destination, string Provider);

public sealed record ShotHostedVideoTakesSummary(Guid ShotId, HostedVideoTakeSummary[] Takes);

/// <summary>
/// A finished draft of this shot rendered from another still of the same
/// scene, which an end render from this still can match.
/// </summary>
public sealed record SceneBlockoutStartDraftSummary(Guid CandidateId, int Version, Guid BindingId, double StillTime, Guid AssetId, string AssetUrl);

/// <summary>
/// A start draft and the end draft rendered to match it, with a motion brief
/// worked out from the two stills' frozen scenes and cameras: which stand-ins
/// moved, from where to where in frame, and how the camera changed. Reading
/// it saves nothing; the brief is plain words the artist may edit.
/// </summary>
public sealed record SceneBlockoutPairSummary(
    Guid StartCandidateId, int StartVersion, Guid StartBindingId, double StartStillTime,
    Guid EndCandidateId, int EndVersion, Guid EndBindingId, double EndStillTime,
    string MotionBrief);

/// <summary>
/// One engine a render from blockout can use, and what it would receive: how
/// many reference images, and which authorities travel as images or as text
/// only. Reading it prepares nothing.
/// </summary>
public sealed record SceneBlockoutEngineSummary(
    string AdapterId, string Name, bool CanDispatch, string Detail,
    int MaxReferenceImages, GenerationPreflightReference[] References);

/// <summary>
/// What Render from blockout would use for one scene still, engine by
/// engine. CurrentSceneVersion is the scene's saved version now: newer than
/// SceneVersion means the still is older than the scene, and null means the
/// scene is gone. The still itself never changes.
/// </summary>
public sealed record SceneBlockoutRenderPlanSummary(
    Guid BindingId, Guid ShotId, Guid SceneId, int SceneVersion, int? CurrentSceneVersion,
    SceneBlockoutEngineSummary[] Engines,
    // Finished drafts from this scene's other stills that this still can be
    // rendered to match, newest first; and the one the engines' lists assume.
    SceneBlockoutStartDraftSummary[]? StartDrafts = null,
    Guid? StartCandidateId = null);

/// <summary>
/// Starts a deterministic animated take from one accepted scene still. The
/// binding is the immutable authority: it identifies the saved scene, shot,
/// camera, timing, delivery format, and still the artist already approved.
/// </summary>
public sealed record PrepareSceneRenderRequest(Guid BindingId);

/// <summary>Receipt for one exact browser-rendered frame in a scene take.</summary>
public sealed record SceneRenderFrameReceipt(
    Guid JobId, int FrameIndex, string ContentHash, bool AlreadyPresent,
    int UploadedFrames, int FrameCount);

/// <summary>
/// Durable state for a deterministic scene render. MissingFrames lets the
/// browser resume after navigation or an application restart without drawing
/// frames the service has already validated.
/// </summary>
public sealed record SceneRenderSummary(
    Guid JobId, Guid ManifestId, Guid BindingId,
    Guid SceneId, Guid ShotId, string ShotCode, int SourceShotVersion,
    JobState State, int Progress, string Phase, string? Error,
    int Width, int Height, int FramesPerSecond, int FrameCount,
    double StartTime, double EndTime,
    SceneCameraSummary StartCamera, SceneCameraSummary EndCamera,
    IReadOnlyList<int> MissingFrames,
    string Encoder, string ManifestHash,
    int Attempt, Guid? RetryOfJobId,
    Guid? OutputAssetId = null, string? OutputAssetUrl = null,
    bool Promoted = false);

/// <summary>
/// One object in a construction plan: what it is for, what would stand in for
/// it, roughly where it goes, and how sure the plan is about it. Confidence is
/// carried per object because a reference shows some things plainly and hides
/// others behind what is in front of them.
/// </summary>
public sealed record SceneBlockoutItemSummary(
    Guid Id, string Role, Guid? MatchAssetId, string? MatchAssetName,
    ScenePlaceholderSummary? Placeholder,
    double[] Position, double[] Rotation, double[] Scale,
    string MotionIntent, string Confidence, string Note, Guid? InstanceId);

/// <summary>
/// A reviewable construction plan read off one reference image. It builds
/// nothing by itself: until the artist approves it there is no scene, and
/// approving it generates no assets, only placeholders and library matches the
/// project already holds.
/// </summary>
public sealed record SceneBlockoutPlanSummary(
    Guid Id, Guid ReferenceAssetId, string ReferenceName, string ReferenceContentHash,
    string? ReferenceUrl, bool ReferenceChanged,
    string Title, string Summary, string State,
    SceneCameraSummary Camera, string[] Assumptions, string[] Uncertainties,
    SceneBlockoutItemSummary[] Items, Guid? SceneId, string? SceneName,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, DateTimeOffset? AppliedAt);

/// <summary>
/// One object an agent proposes. A Person stand-in may name its pose, and a Card
/// names the project image it shows, exactly as the artist's own stand-ins do.
/// </summary>
public sealed record ProposeSceneBlockoutItemRequest(
    string Role, Guid? MatchAssetId, string? Shape, double[]? Size,
    double[]? Position, double[]? Rotation, double[]? Scale,
    string? MotionIntent, string? Confidence, string? Note,
    string? Pose = null, Guid? ImageAssetId = null,
    string? IdentityMode = null, string? CharacterReferenceId = null, string? WardrobeReferenceId = null);

public sealed record ProposeSceneBlockoutRequest(
    Guid ReferenceAssetId, string ObservedReferenceHash, string Title, string Summary,
    SceneCameraSummary? Camera, string[]? Assumptions, string[]? Uncertainties,
    ProposeSceneBlockoutItemRequest[] Items, string IdempotencyKey);

public sealed record ApplySceneBlockoutRequest(string? SceneName);

/// <summary>One material as the model inspector reports it.</summary>
public sealed record ModelMaterialSummary(
    string Name, bool Textured, string AlphaMode, bool DoubleSided, double Transmission = 0);

/// <summary>The bounded GLB subset and the ceilings that refuse a model before it loads.</summary>
public sealed record ModelSupportLimits(
    long MaxBytes, int MaxVertices, int MaxTriangles, long MaxEmbeddedTextureBytes,
    int MaxNodes, int MaxMaterials, int MaxImages, string[] SupportedRequiredExtensions);

/// <summary>What the artist reads about a stored model before and while inspecting it.</summary>
/// <summary>One bone of a stored rig, with its rest pose as the file holds it.</summary>
public sealed record ModelBoneSummary(
    string Name, string? Parent, int Depth,
    double[] RestTranslation, double[] RestRotation, double[] RestScale, double[] RestWorldPosition);

/// <summary>
/// What is known about a stored model's rig, and what could not be confirmed.
///
/// AnimationReady is the only claim anything downstream may act on, and it is
/// granted solely when a documented body profile is matched and every check
/// passed. A skeleton with bones named something else is reported as an unknown
/// skeleton, never as an almost-humanoid that might work.
/// </summary>
public sealed record ModelRigSummary(
    bool HasSkeleton, string ProfileId, string ProfileName, bool ProfileMatched,
    string[] MissingBones, string[] UnexpectedBones,
    int SkinCount, int BoneCount, int SkinnedVertexCount, int MaxInfluencesPerVertex,
    ModelBoneSummary[] Bones,
    bool TransformsFinite, bool BindPoseValid, bool SkinWeightsValid, int SkinWeightsChecked,
    string[] Findings, bool AnimationReady,
    /// <summary>
    /// This exact skeleton's identity, agreed with the compiler that produced
    /// it. A clip authored against a matching fingerprint belongs to this rig;
    /// it is not a claim that anything retargets.
    /// </summary>
    string? Fingerprint = null);

/// <summary>A rotation in radians applied to one named bone, on top of its rest pose.</summary>
public sealed record RigBonePoseRequest(string Bone, double[] Rotation);

public sealed record RigPoseRequest(RigBonePoseRequest[] Pose);

/// <param name="WorldPosition">Where the joint is in the scene, for a sample of a placed object; absent for a pose of the model alone.</param>
public sealed record RigJointPlacementSummary(string Bone, string? Parent, double[] Position, double[] RestPosition, double[]? WorldPosition = null);

/// <summary>
/// Where a rig's bones land under one pose. It is bound to the exact model
/// revision it was calculated from, and it stores and draws nothing.
/// </summary>
public sealed record RigPoseSummary(
    Guid AssetId, string ContentHash, string ProfileId, RigJointPlacementSummary[] Joints);

/// <summary>What the artist asks for: this reference image, made into a model.</summary>
/// <summary>
/// A generator normalises: whatever it makes arrives about two metres tall, a
/// lantern exactly as much as a person. Nothing downstream can fix that by
/// measuring, so the artist says how big the thing is -- not in metres, which
/// almost nobody can judge for a prop, but as a landmark on a person. A number
/// invented to get past a prompt would be worse than none, because every
/// measurement after it would be taken against a lie.
/// </summary>
/// <param name="Detail">
/// How close the camera will get: "set" for something seen from a distance,
/// "hero" for something shot up close -- a character, a held prop. A hero is
/// rebuilt at four times the triangles, painted onto a 4096 sheet, and has its
/// head painted a second time on its own, because a full-body paint gives a
/// face about ninety pixels of each view and nothing after the diffusion can
/// put back what it never saw. Unnamed means set.
/// </param>
/// <param name="HeadEnd">
/// Where the head is in the picture, for a hero: "top" for a standing figure,
/// "left" or "right" for an animal seen from the side. The head pass cuts the
/// model and crops the picture at that end. "none" says the hero is a prop with
/// no head: it gets no head pass, which on a prop paints its top again as if it
/// were a face and leaves a hard line across it. Unnamed means top.
/// </param>
/// <param name="PaintSections">
/// For a hero prop: whether a large one is painted again in sections of about
/// half a metre, so it is as sharp up close as a small prop. Unnamed means yes
/// where the compiler can; false switches it off. Never asked of set dressing,
/// nor of a hero with a head, which keeps its head pass instead.
/// </param>
/// <param name="Engine">
/// What makes the shape: "hunyuan3d" (unnamed: the route every model was made
/// by until now) or "pixal3d", which keeps rivets, straps and plank seams as
/// real geometry and is the route the owner chose for props. Pixal3D is for a
/// prop ("none" for the head end): it has no head pass. Its model is painted
/// onto an 8192 sheet for a hero, and its dense mesh baked into the normal map.
/// </param>
/// <param name="Seed">
/// Pixal3D only: which of its designs to make. A seed picks the design, not
/// exact triangles, since Pixal3D is not deterministic. Unnamed is the
/// compiler's default.
/// </param>
/// <param name="Up">
/// Pixal3D only: how the piece stands. "shortest" (unnamed) for a long, low
/// piece such as a boat or a bench; "longest" for a tall one, a lantern or a
/// column; "middle" for a panel standing on its edge.
/// </param>
public sealed record CreateModelGenerationRequest(
    Guid SourceAssetId, string Name, string? Size = null, double? SizeAdjust = null,
    string? GlassColour = null, string? Detail = null, string? HeadEnd = null,
    bool? PaintSections = null, string? Engine = null, int? Seed = null, string? Up = null,
    string? Topology = null, double? SizeM = null, string? SizeIs = null, string? GameExport = null,
    FrameMounts? Mounts = null);

public sealed record FrameMounts(double[] LowerFoot, double[] UpperFoot, double[] PostTop, double RiseM)
{
    public bool Valid()
    {
        var points = new[] { LowerFoot, UpperFoot, PostTop };
        return double.IsFinite(RiseM) && RiseM is >= 0 and <= 50
            && points.All(point => point is { Length: 2 } && point.All(v => double.IsFinite(v) && v is >= 0 and <= 1))
            && points.Select(point => (point[0], point[1])).Distinct().Count() == 3;
    }
}

/// <summary>
/// Whether model generation can run on this workstation, and whether it is
/// allowed to. Capability and permission are separate answers: a route that
/// could run is still uncommissioned until the artist says otherwise.
/// </summary>
/// <summary>
/// Re-encode a model's textures, leaving everything else about it alone.
///
/// A finished asset is mostly texture, and almost all of it arrives
/// uncompressed. Nothing about the mesh, the UVs or the rig is touched.
/// </summary>
public sealed record CreateModelCompressionRequest(
    Guid SourceAssetId, string? Name,
    int? ColourSize, int? DataSize, int? Quality, string? Format);

/// <summary>
/// Delete the faces nothing outside this model can see.
///
/// A generated mesh carries interior shells, the inward faces of a hollow
/// body, and fragments sealed inside -- on a raw decoded lantern, 47% of it.
/// Faces are deleted and never moved, so creases stay as sharp as they were
/// and no UV shifts.
/// </summary>
/// <param name="IgnoreTransparency">
/// A ray cannot tell glass from brass, so a model with anything see-through is
/// refused by default: culling it would delete exactly what you look at
/// through the panes. This says, in as many words, that nothing behind those
/// surfaces is meant to be seen.
/// </param>
/// <summary>Rigs one prepared humanoid model to the UE5 Manny browser skeleton, as a candidate revision.</summary>
public sealed record CreateModelRigRequest(Guid SourceAssetId, string? Name);

/// <summary>
/// Paint a large prop again in sections of about half a metre, from the picture
/// linked to it, and deliver the result as a revision beside it. The picture is
/// the model's own <c>ReferenceAssetId</c>; nothing else is asked.
/// </summary>
public sealed record CreateModelSectionPaintRequest(Guid SourceAssetId, string? Name);

/// <summary>
/// Whether one model revision can be painted again in sections, and what it
/// would cost, answered before anything is queued.
/// </summary>
/// <param name="CanQueue">True when nothing stands in the way.</param>
/// <param name="Refusal">Why it cannot be queued, in one plain sentence; null when it can.</param>
/// <param name="Cost">What it costs in painter runs and GPU, said before it is queued.</param>
/// <param name="LongestMetres">The model's longest side, measured from its stored bytes.</param>
/// <param name="MaterialCount">How many materials this revision carries. Sections need exactly one.</param>
/// <param name="ReferenceAssetId">The picture linked to the model, which each section is cropped from.</param>
/// <param name="ReferenceName">That picture's name in the library.</param>
public sealed record ModelSectionPaintPlan(
    Guid AssetId, bool CanQueue, string? Refusal, string Cost,
    double LongestMetres, int MaterialCount, Guid? ReferenceAssetId, string? ReferenceName,
    double MinimumLengthMetres, double SectionMetres, int MaximumSections);

public sealed record CreateModelCullRequest(
    Guid SourceAssetId, string? Name,
    int? Directions, double? Most, double? LargestPart, bool? IgnoreTransparency);

/// <summary>
/// What a model is currently made of, part by part.
///
/// A painter answers in one material, so a whole model arrives as one surface
/// and every part of it inherits whatever that paint's roughness and metallic
/// maps happened to say. This is that state, measured, in the same words used
/// to change it -- so judging a part is a comparison rather than an invention.
/// </summary>
public sealed record ModelSurfaceSurvey(
    Guid AssetId, int FacesTotal, ModelSurfacePart[] Parts,
    string[] Surfaces, string[] Tones);

/// <summary>
/// One part of a model: named the way somebody points at one, and measured.
/// </summary>
/// <param name="ReadsAs">
/// Which named surface these measurements are nearest to. This is the whole
/// point of the survey: "this reads as cast metal and it is supposed to be a
/// crystal" is a judgement a person or a vision model makes well, where
/// "invent a roughness value from this picture" is one they make badly.
/// </param>
public sealed record ModelSurfacePart(
    string Part, string Colour, string Tone, int Faces, double Share,
    double? RoughnessMedian, double? MetallicMedian, string? ReadsAs,
    double[]? HeightRange);

/// <summary>One part, and the surface the artist says it should be.</summary>
public sealed record ModelSurfaceAssignment(string Part, string Surface);

/// <summary>
/// Give a model's parts the surfaces they are supposed to be, and bake the
/// occlusion its own geometry already implies. Nothing about the source is
/// touched; what comes back is a revision beside it.
/// </summary>
/// <param name="Relief">
/// How hard to lift a normal map out of the paint, 0 to 1. The painter makes
/// an albedo, a metallic and a roughness map and no normal map at all, so
/// without this a model has no surface relief whatsoever: every fold is
/// geometry or it is nothing, and at close range cloth reads as painted
/// plastic. This is not measured detail and does not pretend to be -- it is
/// the paint's own luminance read as height, which is right for weave and
/// stitching and wrong for anything whose shading came from lighting.
/// </param>
public sealed record CreateModelSurfacingRequest(
    Guid SourceAssetId, string? Name, ModelSurfaceAssignment[] Assignments,
    int? Resolution, double? EdgeWear, double? Relief);

/// <summary>
/// Prepare an existing library model for browser or runtime use: the same
/// compiler, a different route. Nothing about the source is touched.
/// </summary>
/// <param name="TriangleBudget">
/// A number the artist chose, or null for Auto: the compiler decides the
/// budget from what the model is and how big it is, and its receipt records
/// what it decided and why. This studio never fills in a number of its own.
/// </param>
public sealed record CreateModelPreparationRequest(
    Guid SourceAssetId, string? Name, int? TriangleBudget);

/// <summary>Whether the compiler could say what a model should cost.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TriangleBudgetState
{
    /// <summary>The compiler answered. A character's answer has no number: it takes the rig route.</summary>
    Decided,
    /// <summary>No compiler is installed, so nobody can say.</summary>
    NotInstalled,
    /// <summary>The installed compiler predates <c>rac budget</c>.</summary>
    Outdated,
    /// <summary>The compiler was asked and refused, in its own words.</summary>
    Refused,
}

/// <summary>
/// What the Reference Asset Compiler says one model should cost at runtime,
/// read from its <c>rac budget</c> answer for this model's name and measured
/// size. Every field but the first three is the compiler's; this studio only
/// carries them, and when the compiler cannot answer there is no number here
/// at all rather than one invented to fill the gap.
/// </summary>
public sealed record ModelTriangleBudget(
    Guid AssetId, int TriangleCount, TriangleBudgetState State, string? Detail,
    string? Role = null, string? RoleReason = null, string? SizeClass = null, double? LongestMetres = null,
    int? TriangleBudget = null, double? MaximumP99Metres = null, double? MaximumMaxMetres = null,
    int[]? Ladder = null, string? Summary = null);

/// <summary>
/// Which Blender the compiler is handed, and how this studio came to choose it.
/// </summary>
/// <param name="Executable">The exact path passed as <c>--blender</c>, or null when none is passed.</param>
/// <param name="Version">What it said to <c>--version</c>, such as "5.2.2 LTS"; null when it did not answer as Blender.</param>
/// <param name="Source">
/// Where it came from: setting, environment, path, program-files,
/// microsoft-store, steam, applications, system, none or disabled.
/// </param>
/// <param name="FoundBy">The same thing in a sentence fragment a person reads, such as "found in your Steam library".</param>
/// <param name="Override">How to choose a different one.</param>
/// <param name="Problem">Why there is no usable Blender, or what is wrong with the one that was set.</param>
public sealed record BlenderInstallSummary(
    string? Executable, string? Version, string Source, string FoundBy, string Override, string? Problem);

/// <summary>
/// The artist's verdict on a prepared derivative, recorded where it belongs --
/// on the derivative. Refusing one says so rather than deleting it, because
/// the reason a derivative was refused is worth keeping.
/// </summary>
public sealed record SetPreparationAcceptanceRequest(bool Accepted, string? Note);

/// <summary>
/// The fixed views a person compares a derivative to its source by, named so a
/// studio can fetch them without knowing where a job kept its workspace.
/// </summary>
public sealed record ModelPreparationEvidence(
    Guid JobId, Guid? SourceAssetId, Guid? DerivativeAssetId,
    ModelPreparationViews? Source, ModelPreparationViews? Derivative,
    /// <summary>A rig's pose suite and landmark overlays, when the route rigged a humanoid.</summary>
    ModelPreparationViews? Deformation = null);

public sealed record ModelPreparationViews(
    string Step, string SourceSha256, ModelPreparationView[] Views);

public sealed record ModelPreparationView(
    string View, string Pass, string Url, string Sha256);

/// <param name="Blender">The Blender the compiler reports it used, in its own words.</param>
/// <param name="BlenderInstall">The Blender this studio handed it, its version, and how it was found.</param>
/// <param name="RemeshDecidesBudget">
/// True when the compiler's remesh stage decides a generated model's triangle
/// budget itself, from its name and real size; false for an older compiler,
/// which is given the detail choice's fixed number instead.
/// </param>
/// <param name="PreparationKeepsPaint">
/// True when the compiler can re-bake a reduced painted model's maps from its
/// original and hold the result to the original's fixed views. A preparation of
/// a textured model then routes through it; false for an older compiler, whose
/// reduction slides painted detail with the UVs.
/// </param>
/// <param name="PaintSections">
/// Present when the compiler can paint a large model again in sections: the
/// lengths this studio asks for and what it costs, in a sentence. Null for a
/// compiler without the stage.
/// </param>
public sealed record ModelGenerationReadiness(
    bool Installed, bool Commissioned, bool CanRun,
    string? CompilerVersion, string? Checkout, string? Blender,
    string[] Missing, string Detail, ModelSizeChoice[]? Sizes = null,
    IReadOnlyDictionary<string, string>? Suffixes = null, ModelColourChoice[]? Colours = null,
    ModelDetailChoice[]? Details = null, BlenderInstallSummary? BlenderInstall = null,
    bool RemeshDecidesBudget = false, bool PreparationKeepsPaint = false,
    ModelSectionsOffer? PaintSections = null, ModelEngineChoice[]? Engines = null,
    bool PixalGeometryChecks = false, bool PixalSolidExport = false, bool PixalMounts = false,
    // True when this compiler builds a rig on joints a person placed.
    bool RigTakesJoints = false);

/// <summary>
/// A way of making the shape that this compiler can run: "hunyuan3d" or
/// "pixal3d", said in an artist's terms, with what it costs.
/// </summary>
public sealed record ModelEngineChoice(string Engine, string Description, string Cost);

/// <summary>
/// What painting in sections means on this compiler, in the numbers this
/// studio sends it: a model shorter than <c>MinimumLengthMetres</c> passes
/// through untouched, a longer one is cut into sections of about
/// <c>SectionMetres</c>, at most <c>MaximumSections</c> of them, each one
/// painter run.
/// </summary>
public sealed record ModelSectionsOffer(
    double MinimumLengthMetres, double SectionMetres, int MaximumSections, string Cost);

/// <summary>
/// How close the camera will get to a generated model, offered in those terms
/// rather than as triangle counts and sheet sizes. The studio owns this
/// vocabulary because it is the studio's question: the compiler is told the
/// numbers each answer stands for. Hero is only offered when the compiler can
/// paint a head on its own.
/// </summary>
public sealed record ModelDetailChoice(string Detail, string Description, string Cost);

/// <summary>
/// A colour a model's glass might have been painted, offered the way a person
/// would name it. Nothing in a mesh says which faces are glass -- a pane and
/// its frame are the same surface -- so the paint is what says so, and the
/// artist says which paint. The compiler owns this vocabulary.
/// </summary>
public sealed record ModelColourChoice(string Colour, string Description);

/// <summary>
/// How big a thing is, offered the way a person can judge it: where it comes
/// up to on someone standing next to it. The compiler owns this vocabulary and
/// the metres behind each landmark; this studio shows what it is told.
/// </summary>
public sealed record ModelSizeChoice(string Size, string Description, double Metres);

/// <summary>
/// One reusable clip a model carries, as the file declares it. With
/// <c>SharedTravel</c> every topmost bone crosses the ground together, so a scene
/// must bind it under the rules that take the travel off all of them.
/// </summary>
public sealed record ModelClipSummary(
    string Name, double Duration, int ChannelCount,
    string[] TargetBones, string[] Paths, bool MovesRoot,
    bool Supported, string[] Findings, bool SharedTravel = false);

/// <summary>
/// A clip bound to one scene object, with that object's own playback settings.
/// Two objects can share one clip and still be trimmed, looped, sped, and
/// scrubbed independently, because every one of these values lives here.
///
/// <paramref name="MotionVersion"/> is the version of the scene-motion rules the
/// binding plays under: 1 for a binding saved before scene motion, which keeps
/// the clip's root travel inside the pose as it was always drawn; 2 for scene
/// motion. A scene always reports it. Left out when saving, a binding the scene
/// already holds keeps its version and a new one gets scene motion; a snapshot
/// written before it existed is version 1.
/// </summary>
public sealed record SceneClipBindingSummary(
    Guid ClipAssetId, string ClipName, string? ClipAssetName,
    double Start, double End, double Speed, double Time, bool Loop, string RootMotion,
    int? MotionVersion = null);

/// <summary>
/// A rigid part turning about a declared pivot, with no skeleton involved. The
/// pivot is a point in the object's own space, and it is the one point the
/// motion leaves exactly where it is.
///
/// <paramref name="MotionVersion"/> is the version of the rules the swing plays
/// under: 1 for one saved before the hinge was the object's own, whose pivot is
/// an offset along the scene's axes; 2 for the object's own hinge. A scene
/// always reports it. Left out, it is 1, in a save as in a snapshot: whatever
/// wrote it did so before there were versions, and meant the first rules.
/// </summary>
public sealed record SceneRigidMotionSummary(
    double[] Pivot, string Axis, double FromRadians, double ToRadians, double Seconds, bool PingPong,
    int? MotionVersion = null);

/// <summary>
/// Where one object sits at one exact time. Calculated, never stored.
/// <paramref name="Position"/> is the object's place in the scene at that time;
/// <paramref name="RootOffset"/> is how far its clip has moved it there from
/// where it was put. For a character, <paramref name="ClipTime"/>,
/// <paramref name="Cycle"/> and <paramref name="Phase"/> say where it is inside
/// its clip, and each joint carries its scene position as well as its position
/// in the skeleton's own space.
/// </summary>
public sealed record SceneMotionSampleSummary(
    Guid SceneId, Guid InstanceId, string InstanceName, double Time, string Kind,
    RigJointPlacementSummary[] Joints, double[] RootOffset, string RootMotion,
    double[] Position, double[] Rotation, double Angle,
    double[]? Scale = null, double? ClipTime = null, long? Cycle = null, string? Phase = null, int? MotionVersion = null);

/// <summary>Every object in one scene version at one scene time, as the viewport draws and a capture renders it.</summary>
public sealed record SceneMotionEvaluationSummary(Guid SceneId, int SceneVersion, double Time, SceneMotionSampleSummary[] Instances);

// P02 · a performance in the scene (docs/goals/directed-performance.md, sections 5 and 7).

/// <summary>
/// One named beat, at a whole frame of the performance's own timeline (frame 0
/// is scene time 0). Ids are the artist's stable handles for a beat, so a
/// rename is not a move.
/// </summary>
public sealed record PerformanceEventV1(string Id, string Name, int Frame);

/// <summary>
/// One span of motion. In this build a performance holds exactly one, and it is
/// the actor's own clip binding: the same clip, trim, speed, loop, root motion
/// and motion version, covering the whole timeline. The binding stays the one
/// source that moves the actor; the span says which binding a revision was
/// made against.
/// </summary>
public sealed record PerformanceSpanV1(
    string Id, Guid ClipAssetId, string ClipName, double SourceIn, double SourceOut, double Speed, bool Loop,
    string RootMotion, int MotionVersion, int StartFrame, int EndFrame);

/// <summary>
/// A hand or sole held on one point of another object in the scene for a frame
/// interval. <paramref name="LocalTarget"/> is in the prop's own space, in
/// metres, so moving the prop moves the target with it.
/// <paramref name="PropAssetId"/> is the model revision the point was chosen
/// on (null for a stand-in), so re-pinning the prop makes the anchor stale
/// rather than silently meaning a different point.
/// </summary>
public sealed record PerformanceContactV1(
    string Id, string Effector, Guid PropInstanceId, Guid? PropAssetId, double[] LocalTarget,
    int StartFrame, int EndFrame, double ToleranceMm);

/// <summary>Who the actor is, kept with the performance so replacing a stand-in with a model keeps it.</summary>
public sealed record PerformanceCastV1(string IdentityMode, string? CharacterReferenceId, string? WardrobeReferenceId);

/// <summary>
/// What a later change may not touch. A locked value can change only in a
/// revision made after the lock was taken off, never in the same save.
/// The camera lock guards the scene's camera; the rest guard this payload,
/// and timing and prop anchors also guard the actor's clip and the prop's
/// model revision in the scene.
/// </summary>
public sealed record PerformanceLocksV1(bool ContactWindows, bool PropAnchors, bool Camera, bool Timing, bool Casting);

/// <summary>
/// The versioned, validated content of one performance revision.
/// <paramref name="Schema"/> is "framewright.performance/1".
/// </summary>
public sealed record ScenePerformancePayloadV1(
    string Schema, int FramesPerSecond, int DurationFrames,
    PerformanceSpanV1[] Spans, PerformanceEventV1[] Events, PerformanceContactV1[] Contacts,
    PerformanceCastV1 Cast, PerformanceLocksV1 Locks, string Rationale);

/// <summary>
/// One immutable revision. <paramref name="Kind"/> is Save or Undo; an undo
/// names the revision whose content it restored. <paramref name="Changes"/>
/// says in plain words what differs from the revision before it.
/// </summary>
public sealed record ScenePerformanceRevisionSummary(
    int Revision, string Kind, string Origin, int? RestoresRevision, string[] Changes, string PayloadHash,
    int SceneVersion, DateTimeOffset CreatedAt);

/// <summary>
/// The performance an actor has, or the read-only one-span projection of its
/// clip binding when it has none yet (<paramref name="Source"/> "Clip binding",
/// revision 0). <paramref name="Findings"/> lists what no longer agrees with
/// the scene, such as a re-pinned prop or a changed clip.
/// <paramref name="UndoRestores"/> is the revision an undo would restore, or
/// null when the head is where the performance starts.
/// </summary>
public sealed record ScenePerformanceSummary(
    Guid? Id, Guid SceneId, Guid InstanceId, string InstanceName, int SceneVersion,
    int Revision, string Source, bool ReadOnly,
    ScenePerformancePayloadV1 Payload, string? PayloadHash,
    string[] Findings, ScenePerformanceRevisionSummary[] History, int? UndoRestores = null);

/// <summary>Saves a new revision built on <paramref name="ExpectedRevision"/> (0 for the first) of an unchanged scene.</summary>
public sealed record SaveScenePerformanceRequest(
    int ExpectedSceneVersion, int ExpectedRevision, string IdempotencyKey, ScenePerformancePayloadV1 Payload);

/// <summary>Restores the content the head revision was built on, as a new revision.</summary>
public sealed record UndoScenePerformanceRequest(int ExpectedSceneVersion, int ExpectedRevision, string IdempotencyKey);

// P05 · a bounded performance proposal for one actor and one frame range
// (docs/goals/directed-performance.md, sections 5 and 7).

/// <summary>
/// The artist stages their own edit as a proposal instead of saving it. It is
/// bound to the scene version, the revision and the payload hash (the state
/// token) it was made on, and to a frame range it may change nothing outside.
/// </summary>
public sealed record StagePerformanceProposalRequest(
    int ExpectedSceneVersion, int ExpectedRevision, string ObservedStateToken,
    int RangeStart, int RangeEnd, string? Rationale, string IdempotencyKey,
    ScenePerformancePayloadV1 Payload, double? ObservedTime = null);

/// <summary>
/// One beat an agent proposes to add, move, rename or remove, named by its
/// stable id. A new id adds a beat and needs a name and a frame.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PerformanceBeatChangeV1(string Id, string? Name = null, int? Frame = null, bool Remove = false);

/// <summary>
/// One contact an agent proposes to add, retime, re-anchor or remove, named by
/// its stable id. The prop's model revision is never proposed: it is the one
/// the scene holds for the prop.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PerformanceContactChangeV1(
    string Id, string? Effector = null, Guid? PropInstanceId = null, double[]? LocalTarget = null,
    int? StartFrame = null, int? EndFrame = null, double? ToleranceMm = null, bool Remove = false);

/// <summary>
/// An agent's bounded change to one actor's performance: beats and contacts
/// only, by id, inside the range. It cannot carry locks, the cast, the clip or
/// the timeline length, and it writes no revision.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProposePerformanceChangeRequest(
    Guid SceneId, Guid InstanceId, int ExpectedSceneVersion, int ExpectedRevision, string ObservedStateToken,
    int RangeStart, int RangeEnd, string? Rationale, string IdempotencyKey,
    PerformanceBeatChangeV1[]? Beats = null, PerformanceContactChangeV1[]? Contacts = null, double? ObservedTime = null);

/// <summary>One beat, contact or span a proposal adds, changes or removes, before and after, in the artist's words.</summary>
public sealed record PerformanceDiffItemV1(string Id, string Label, string Change, string? Before, string? After);

/// <summary>
/// What a proposal changes against the revision it was made on.
/// <paramref name="PreservedLocks"/> names each lock the base revision holds
/// that the proposal leaves held and untouched. <paramref name="UnchangedOutsideRange"/>
/// says nothing outside the proposal's frame range differs.
/// </summary>
public sealed record PerformanceProposalDiffV1(
    string[] Changes, PerformanceDiffItemV1[] Events, PerformanceDiffItemV1[] Contacts, PerformanceDiffItemV1[] Spans,
    string[] PreservedLocks, bool UnchangedOutsideRange);

/// <summary>
/// A staged change to one actor's performance. <paramref name="State"/> is
/// Pending, Applied, Rejected or Stale; a pending proposal whose scene or
/// performance has moved on reads as Stale, with <paramref name="StaleReason"/>
/// saying why, and can no longer be applied. <paramref name="Origin"/> is
/// manual, mcp or webmcp. <paramref name="AppliedRevision"/> is the revision
/// applying it wrote.
/// </summary>
public sealed record ScenePerformanceProposalSummary(
    Guid Id, Guid SceneId, Guid InstanceId, string InstanceName,
    int BaseSceneVersion, int BaseRevision, string BasePayloadHash,
    int RangeStart, int RangeEnd, double? ObservedTime, SceneCameraSummary? Camera,
    string Origin, string Rationale, string State, string? StaleReason,
    ScenePerformancePayloadV1 Payload, string PayloadHash, PerformanceProposalDiffV1 Diff,
    int? AppliedRevision, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt);

// P04 · motion candidates (docs/goals/directed-performance.md, "P03-P04 · motion candidates").

/// <summary>
/// Where one cleared library covers one action: the clip, the stretch of it
/// the action plays, and what the library declares about it. Feet, speed and
/// events are the library's declarations, not measurements.
/// </summary>
public sealed record MotionActionSourceSummary(
    string LibraryId, string Clip, double SourceIn, double SourceOut,
    string EntryFoot, string ExitFoot, double DeclaredSpeedCmPerSecond,
    MotionDeclaredEventSummary[] DeclaredEvents, bool Available, string? Unavailable);

/// <summary>An event a library declares in a clip's own seconds.</summary>
public sealed record MotionDeclaredEventSummary(string Name, double SourceSeconds);

/// <summary>
/// One parameterized action: what it aims at (None, Point or Anchor), what the
/// artist may vary, and which libraries cover it. An action no cleared library
/// covers is unavailable, with the reason.
/// </summary>
public sealed record MotionActionSummary(
    string Id, string Label, string TargetKind, string[] Variations,
    MotionActionSourceSummary[] Sources, bool Available, string? Unavailable);

/// <summary>A cleared motion library as the browser sees it: names and licence, never a path.</summary>
public sealed record MotionLibrarySummary(
    string Id, string Name, string LicenseId, int SampleRate, string Rig,
    bool Available, string[] Problems, string[] Effectors);

/// <summary>
/// Whether the compiler can make a candidate here, and if not, why.
/// <paramref name="Assembles"/> says whether it offers <c>animation-sequence</c>, so an
/// attempt compiles the whole plan into one clip; when it does not,
/// <paramref name="AssemblyUnavailable"/> says why and an attempt compiles only
/// the span that holds the contact.
/// </summary>
public sealed record MotionCompilerSummary(
    bool Available, string? Unavailable, string? Version, bool Assembles = false, string? AssemblyUnavailable = null);

public sealed record MotionLibraryOverview(
    MotionCompilerSummary Compiler, MotionLibrarySummary[] Libraries, MotionActionSummary[] Actions,
    int MaxSpans, int MaxOverlapFrames, string AssemblyNote);

/// <summary>One span of a plan as the browser sends it: an action and two frames, nothing else.</summary>
public sealed record MotionPlanSpanRequest(string ActionId, int StartFrame, int EndFrame);

/// <summary>
/// A plan to check. <paramref name="Assemble"/> asks for the rules of a plan compiled
/// whole into one clip, as the overview says this compiler can; making an attempt
/// checks the plan again against what the compiler actually offers.
/// </summary>
public sealed record CheckMotionPlanRequest(string LibraryId, string ContactId, MotionPlanSpanRequest[] Spans, bool Assemble = false);

/// <summary>One span of a checked plan, with the source the library gives it.</summary>
public sealed record MotionPlanSpanSummary(
    int Index, string ActionId, string ActionLabel, int StartFrame, int EndFrame,
    string Clip, double SourceIn, double SourceOut, string EntryFoot, string ExitFoot,
    bool HoldsContact, bool Compiled);

/// <summary>How one span hands over to the next: the overlap and the feet, and the verdict.</summary>
public sealed record MotionTransitionSummary(int From, int To, string Label, int OverlapFrames, bool Ok, string Verdict);

/// <summary>
/// The server's verdict on a plan. <paramref name="Problems"/> refuse it;
/// <paramref name="Notes"/> are worth knowing but refuse nothing.
/// </summary>
public sealed record MotionPlanVerdict(
    bool Ok, MotionPlanSpanSummary[] Spans, MotionTransitionSummary[] Transitions,
    int? ContactSpan, string[] Problems, string[] Notes, string AssemblyNote);

/// <summary>
/// Asks for one owned compiler attempt. Only identifiers and checked numbers:
/// the service resolves every file itself. <paramref name="CorrectionOf"/>
/// names a rejected or refused attempt this one corrects, with the anchor
/// nudged by <paramref name="AdjustCm"/> (actor space, centimetres) or a new
/// drift tolerance.
/// </summary>
public sealed record CreateMotionCandidateRequest(
    int ExpectedSceneVersion, int ExpectedPerformanceRevision, string ContactId, string LibraryId,
    MotionPlanSpanRequest[] Spans, string IdempotencyKey,
    Guid? CorrectionOf = null, double[]? AdjustCm = null, double? DriftToleranceMm = null);

/// <summary>The compiler's measurement of one clip against the anchor, as its receipt states it.</summary>
public sealed record MotionContactMeasureSummary(
    double TangentialDriftMm, double PenetrationMm, double SeparationMm, double WorstDriftAtSeconds,
    int Samples, bool Passed, double DriftToleranceMm, double PenetrationToleranceMm);

/// <summary>
/// One beat and where the compiler's receipt put it. <paramref name="Id"/> is
/// the name the compiler was given: the performance event's id, or a made-up
/// edge of the contact when no beat marks it.
/// </summary>
public sealed record MotionCandidateEventSummary(
    string Id, string Name, int Frame, double SourceSeconds, double? OutputFrame, bool Covered, string? Note);

/// <summary>One foot through one blend: planted in both clips or not, and how far it slid if it was.</summary>
public sealed record MotionFootSlideSummary(string Foot, string Bone, bool Planted, double? SlideCm, double? SourceSlideCm);

/// <summary>
/// One hand-over in the assembled clip, as the compiler measured it: the blend's
/// frames, how far apart the two spans' poses are where it starts and ends, the
/// worst change of joint velocity in it beside the worst the clips reach on their
/// own, each foot's slide, and the root's position and heading gaps.
/// </summary>
public sealed record MotionSequenceTransitionSummary(
    int From, int To, string Label, int StartFrame, int EndFrame,
    double PoseGapStartCm, double PoseGapEndCm, string PoseGapJoint,
    double VelocityJumpCmPerSecond, string VelocityJumpJoint, int VelocityJumpFrame,
    double SourcesVelocityJumpCmPerSecond, double AllowedVelocityJumpCmPerSecond,
    MotionFootSlideSummary[] Feet, double RootGapCm, double HeadingGapDegrees, bool Passed);

/// <summary>
/// The clip the compiler assembled from the whole plan: its name, its length from
/// the performance's frame 0, how its root was carried, and every transition as
/// measured. <paramref name="ReceiptSha256"/> is the sequence receipt this was read from.
/// </summary>
public sealed record MotionSequenceSummary(
    string Clip, int TotalFrames, string Root, MotionSequenceTransitionSummary[] Transitions, string ReceiptSha256);

/// <summary>The frozen numbers an attempt was made from, in the compiler's actor space.</summary>
public sealed record MotionCandidateInputsSummary(
    string Effector, string EffectorName, string AnchorId, double[] AnchorCm, double[] AdjustCm, double[] SurfaceNormal,
    string Clip, int ClipStartFrame, int SampleRate, int FramesPerSecond, double BlendSeconds,
    double DriftToleranceMm, double PenetrationToleranceMm, string Coordinates);

/// <summary>
/// One owned compiler attempt, as the artist reviews it. Paths stay on the
/// server; the summary carries identifiers, numbers and the compiler's words.
/// <paramref name="State"/> is Queued, Running, Completed, Refused, Failed or
/// Interrupted; <paramref name="Decision"/> is Pending, Approved or Rejected.
/// <paramref name="Assembled"/> is true for an attempt that compiled the whole plan
/// into one clip from frame 0, with <paramref name="Sequence"/> its measured
/// transitions once it finished; false for one that compiled only the span
/// holding the contact.
/// </summary>
public sealed record MotionCandidateSummary(
    Guid Id, Guid SceneId, Guid InstanceId, int Number, Guid? CorrectionOf,
    string State, string Progress, string? Refusal, string? Failure,
    int SceneVersion, int PerformanceRevision, string ContactId, string LibraryId, string LibraryName,
    MotionPlanSpanSummary[] Plan, MotionTransitionSummary[] Transitions, string AssemblyNote,
    MotionCandidateInputsSummary Inputs,
    MotionContactMeasureSummary? Baseline, MotionContactMeasureSummary? Candidate,
    MotionCandidateEventSummary[] Events,
    bool? OnlyChainChanged, bool? ModelPreserved, int? SkeletonBones,
    Guid? ClipAssetId, string? ClipName, string? ClipContentHash, string? ReceiptSha256,
    bool Adopted, string Decision, string? DecisionNote, DateTimeOffset? DecidedAt,
    bool Stale, string? StaleReason, int? UsedInRevision,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    bool Assembled = false, MotionSequenceSummary? Sequence = null);

/// <summary>Approve or reject a completed attempt, once. A decision is final.</summary>
public sealed record DecideMotionCandidateRequest(string Decision, string? Note);

/// <summary>Puts an approved clip into the actor's performance as a new revision, against the versions read.</summary>
public sealed record UseMotionCandidateRequest(int ExpectedSceneVersion, int ExpectedPerformanceRevision, string IdempotencyKey);

public sealed record UsedMotionCandidateSummary(MotionCandidateSummary Attempt, SceneSummary Scene, ScenePerformanceSummary Performance);

/// <summary>
/// G02 · one event as a motion package carries it: its kind and its exact
/// time in the clip, a fraction of seconds. A contact's opening and closing
/// events have a fixed kind; the artist chooses gameplay, audio or fx for the rest.
/// </summary>
public sealed record MotionPackageEventSummary(string Name, string Kind, bool KindFixed, long Numerator, long Denominator, double Seconds);

/// <summary>One file of a motion package, by its package-relative path. Server paths are never sent.</summary>
public sealed record MotionPackageFileSummary(string Path, string Sha256, long Bytes);

/// <summary>
/// One immutable export of an approved motion candidate as a
/// <c>framewright.motion-package/1</c> folder. <paramref name="State"/> is
/// Queued, Running, Completed, Refused, Failed or Interrupted. The same inputs
/// return the same export (<paramref name="Reused"/>); a changed input makes a
/// new one, with the next revision of its clip.
/// </summary>
public sealed record MotionPackageSummary(
    Guid Id, Guid AttemptId, int AttemptNumber, string State, string Progress, string? Refusal, string? Failure,
    string PackageId, string ClipId, string ClipName, int Revision, string SkeletonProfile, string LicenseId,
    string WeightCurve, MotionPackageEventSummary[] Events, string InputsHash,
    string? ManifestSha256, string? ReceiptSha256, MotionPackageFileSummary[] Files, long Bytes,
    bool Adopted, bool Reused, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

/// <summary>
/// What an approved attempt can be exported as, why it cannot when it cannot,
/// and the packages already made from it, newest first.
/// </summary>
public sealed record MotionPackageExportsSummary(
    Guid AttemptId, int AttemptNumber, bool Exportable, string? Unavailable, string? CompilerVersion,
    string DefaultClipName, string SkeletonProfile, string LicenseId, string WeightCurve,
    MotionPackageEventSummary[] Events, string[] ChoosableKinds, MotionPackageSummary[] Packages);

/// <summary>
/// Asks for a motion package of an approved attempt. <paramref name="EventKinds"/>
/// maps an event to gameplay, audio or fx; an event left out is gameplay.
/// </summary>
public sealed record CreateMotionPackageRequest(string? ClipName, Dictionary<string, string>? EventKinds, string IdempotencyKey);

public sealed record ModelProfileSummary(
    Guid AssetId, string DisplayName, string ContentHash, long Bytes, string ContentUrl,
    string Container, string SpecificationVersion, string Generator,
    int NodeCount, int MeshCount, int PrimitiveCount, int VertexCount, int TriangleCount,
    int ImageCount, long EmbeddedTextureBytes, long BinaryChunkBytes,
    string[] DeclaredExtensions, string[] RequiredExtensions,
    ModelMaterialSummary[] Materials,
    double[] BoundsMin, double[] BoundsMax, double[] Dimensions,
    ModelSupportLimits Limits,
    ModelRigSummary? Rig = null,
    ModelClipSummary[]? Clips = null,
    // What a derivative is checked against for UV integrity. A mesh with no
    // UVs cannot show the texture it already has, and until this was reported
    // a derivative that had lost its map looked exactly like one that kept it.
    int[]? UvChannels = null,
    int PrimitivesWithoutUvs = 0);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AssetKind
{
    Image,
    Video,
    Audio,
    Model
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ContinuityCheckState
{
    Pass,
    Info,
    Review,
    Block
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisualAuditSeverity
{
    Review,
    Block
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisualCorrectionRoute
{
    RefineCurrent,
    RebuildFromSketch
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisualReconciliationAction
{
    FixImage,
    AdoptImage,
    DecideLater
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TimelineTrackKind
{
    Dialogue,
    Voice,
    Music,
    // Sound design: mixed into the editorial audio and the film like any other
    // placed clip, never captioned and never sent to image or video generation.
    Effects
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VoiceProfileKind
{
    ProviderPreset,
    ConsentedClone
}

public static class StudioDefaults
{
    public static readonly Guid ProjectId = Guid.Parse("2e883b13-6cc6-46e2-b9ed-f9c3aac6c5ec");

    public const string VisualStyle = "Prestige stylized animation with painterly cel shading, hand-painted textures, graphic shape language, controlled linework, expressive faces, and cinematic lighting. Aim for the visual qualities of premium adult animated drama without imitating a specific copyrighted character or frame.";
    public const string WorldCanon = "Skychasers is an arcane civic-fantasy world of monumental stone architecture, ceremonial technology, suspended structures, sculpted haze, oxidized metals, and restrained magical light. World features remain canon when they are outside the shot crop.";
    public const string PromptDirectives = "Preserve approved character identity, wardrobe, props, architecture, and shot blocking. Treat face and wardrobe authorities as separate compatible layers. Preserve distinctive marks and asymmetric features on the subject's specified anatomical side. Render characters as designed animation models with intentional silhouettes and simplified, expressive anatomy. Keep materials painterly and shapes readable.";
    public const string NegativeDirectives = "No photoreal live-action people, glossy game-engine rendering, waxy skin, generic cosplay photography, neon sci-fi bloom, literal stick figures, interface chrome, watermarks, or unintended text.";
}

public sealed record ProjectSummary(
    Guid Id,
    string Name,
    string Production,
    string SequenceCode,
    string SequenceName,
    int FramesPerSecond,
    string AspectRatio,
    int DeliveryWidth,
    int DeliveryHeight,
    string VisualStyle,
    string WorldCanon,
    string PromptDirectives,
    string NegativeDirectives,
    DateTimeOffset UpdatedAt = default,
    string ColorSpace = "Rec.709",
    int AudioSampleRate = 48000,
    bool IsSample = false);

public sealed record UpdateProjectRequest(
    DateTimeOffset ExpectedUpdatedAt,
    string Name,
    string Production,
    string SequenceCode,
    string SequenceName,
    int FramesPerSecond,
    string AspectRatio,
    int DeliveryWidth,
    int DeliveryHeight,
    string VisualStyle,
    string WorldCanon,
    string PromptDirectives,
    string NegativeDirectives,
    string ColorSpace = "Rec.709",
    int AudioSampleRate = 48000);

/// <summary>
/// One row in the project switcher. Carries the counts the artist needs to tell
/// two productions apart at a glance without opening either.
/// </summary>
public sealed record ProjectListItem(
    Guid Id,
    string Name,
    string Production,
    string SequenceCode,
    string SequenceName,
    int ShotCount,
    int AuthorityCount,
    bool IsActive,
    DateTimeOffset UpdatedAt,
    bool IsSample = false);

/// <summary>
/// Creates a project. World settings are deliberately optional: a new production
/// starts from the studio defaults and the artist (or the Codex interview) refines
/// them afterwards, rather than being made to write four essays up front.
/// </summary>
public sealed record CreateProjectRequest(
    string Name,
    string Production,
    string SequenceCode,
    string SequenceName,
    int FramesPerSecond,
    string AspectRatio,
    int DeliveryWidth,
    int DeliveryHeight,
    string? VisualStyle = null,
    string? WorldCanon = null,
    string? PromptDirectives = null,
    string? NegativeDirectives = null,
    string ColorSpace = "Rec.709",
    int AudioSampleRate = 48000);

/// <summary>
/// The artist's answers to the project interview. Four plain-language questions
/// rather than a form: what this is, what it looks like, who is in it, and what is
/// already locked.
/// </summary>
public sealed record ProjectInterviewRequest(
    string Kind,
    string Look,
    string Cast,
    string Locked);

/// <summary>
/// A proposed starter authority. Deliberately shaped like the fields
/// <c>POST /api/references</c> accepts, so ratifying it is an ordinary create and
/// not a special path that bypasses review.
/// </summary>
public sealed record ProposedAuthority(
    string Name,
    string Category,
    string Description,
    string LockedConstraint,
    string Accent);

/// <summary>
/// What Codex proposes for a new project.
///
/// A proposal, never an application: nothing here is written until the artist
/// ratifies it. Every other Codex integration in this codebase advises while the
/// human ratifies, and a wizard that silently wrote world canon would be the one
/// place that boundary broke.
/// </summary>
public sealed record ProjectInterviewProposal(
    string Name,
    string Production,
    string SequenceCode,
    string SequenceName,
    int FramesPerSecond,
    string AspectRatio,
    int DeliveryWidth,
    int DeliveryHeight,
    string VisualStyle,
    string WorldCanon,
    string PromptDirectives,
    string NegativeDirectives,
    IReadOnlyList<ProposedAuthority> StarterAuthorities,
    string Rationale,
    bool Live,
    string Detail);

/// <summary>
/// A library authority as the active project sees it.
///
/// The import fields describe this project's relationship to it, which is what makes
/// the list actionable: not yet imported, imported at the current version, or
/// imported at an older one and therefore pullable.
/// </summary>
public sealed record LibraryAuthoritySummary(
    Guid Id,
    string Slug,
    string Name,
    string Category,
    int Version,
    string Description,
    string LockedConstraint,
    string Accent,
    int VisualVariant,
    string? ImageUrl,
    DateTimeOffset UpdatedAt,
    string? ImportedAsReferenceId,
    int? ImportedVersion,
    bool UpdateAvailable);

public sealed record LibraryAuthorityVersionSummary(
    Guid Id,
    Guid LibraryAuthorityId,
    int Version,
    string Description,
    string LockedConstraint,
    string? ImageUrl,
    string ContentHash,
    DateTimeOffset RatifiedAt,
    Guid? OriginProjectId);

/// <summary>
/// An authority in the active project, plus where it came from. Provenance is what
/// turns "port quickly" into an explicit act rather than a silent divergence.
/// </summary>
public sealed record ImportedAuthoritySummary(
    ReferenceSummary Reference,
    Guid? OriginLibraryId,
    int? OriginVersion,
    int? LibraryVersion,
    bool UpdateAvailable);

public sealed record ReorderShotsRequest(IReadOnlyList<Guid> ShotIds);

public sealed record ShotSummary(
    Guid Id,
    string Code,
    string Title,
    string Description,
    ShotStage Stage,
    ApprovalState Approval,
    int Version,
    int DurationFrames,
    int SortOrder,
    int VisualVariant,
    int OpenComments,
    string ContinuityState,
    string Camera,
    string Action,
    IReadOnlyList<string> ReferenceIds,
    IReadOnlyList<string> Constraints,
    DateTimeOffset UpdatedAt,
    Guid? CurrentAssetId = null,
    string? CurrentAssetUrl = null,
    Guid? VideoFirstFrameCandidateId = null,
    Guid? VideoLastFrameCandidateId = null,
    Guid? ProductionVideoJobId = null,
    Guid? ProductionVideoAssetId = null,
    string? ProductionVideoAssetUrl = null);

public sealed record UpdateVideoEndpointsRequest(
    DateTimeOffset ExpectedUpdatedAt,
    Guid? FirstFrameCandidateId = null,
    Guid? LastFrameCandidateId = null);

public sealed record ReferenceSummary(
    string Id,
    string Name,
    string Category,
    string Description,
    int Version,
    string Status,
    string Accent,
    string LockedConstraint,
    int VisualVariant,
    Guid? ImageAssetId = null,
    string? ImageUrl = null);

public sealed record CreateReferenceRequest(
    string Name,
    string Category,
    string Description,
    string LockedConstraint,
    string Accent,
    Guid? ImageAssetId = null);

public sealed record CreateReferenceVersionRequest(
    int ExpectedVersion,
    string Description,
    string LockedConstraint,
    Guid? ImageAssetId = null);

public sealed record ReferenceVersionSummary(
    Guid Id,
    string ReferenceId,
    int Version,
    string Description,
    string LockedConstraint,
    Guid? ImageAssetId,
    string? ImageUrl,
    string ContentHash,
    DateTimeOffset RatifiedAt);

public sealed record CreateShotRequest(
    string Code,
    string Title,
    string Description,
    int DurationFrames,
    string Camera,
    string Action,
    IReadOnlyList<string> ReferenceIds,
    IReadOnlyList<string> Constraints,
    Guid? InitialImageAssetId = null);

public sealed record SuggestShotIntentRequest(string Description);

public sealed record ShotIntentSuggestion(
    string Title,
    string Description,
    int DurationFrames,
    string Camera,
    string Action,
    IReadOnlyList<string> ReferenceIds,
    IReadOnlyList<string> Constraints,
    bool Live,
    string Detail);

public sealed record UpdateShotRequest(
    DateTimeOffset ExpectedUpdatedAt,
    string Title,
    string Description,
    int DurationFrames,
    string Camera,
    string Action,
    IReadOnlyList<string> ReferenceIds,
    IReadOnlyList<string> Constraints);

public sealed record CommentSummary(
    Guid Id,
    Guid ShotId,
    int Version,
    double X,
    double Y,
    string Body,
    string State,
    DateTimeOffset CreatedAt,
    string? ReferenceId = null,
    int? ReferenceVersion = null);

/// <summary>
/// A review instruction bound to one immutable asset revision. On an image it
/// is pinned to a point; on video or audio it may name a moment; on a model it
/// may name the orbit camera it was written from; any non-image note may
/// simply be about the whole asset. The same note is visible wherever that
/// revision is opened.
/// </summary>
/// <param name="Anchor">Point, Time, View or None: what the note is attached to.</param>
public sealed record AssetReviewNoteSummary(
    Guid Id,
    Guid AssetId,
    double X,
    double Y,
    string Body,
    string State,
    DateTimeOffset CreatedAt,
    string Anchor = AssetReviewNoteAnchors.Point,
    double? TimeSeconds = null,
    double? ViewYaw = null,
    double? ViewPitch = null);

/// <summary>What a review note can be attached to.</summary>
public static class AssetReviewNoteAnchors
{
    public const string Point = "Point";
    public const string Time = "Time";
    public const string View = "View";
    public const string None = "None";
}

/// <summary>
/// A new review note. An image note needs <paramref name="X"/> and
/// <paramref name="Y"/>; a video or audio note may give
/// <paramref name="TimeSeconds"/>; a model note may give the orbit camera's
/// <paramref name="ViewYaw"/> and <paramref name="ViewPitch"/> (radians).
/// Leaving those out of a non-image note makes it about the whole asset.
/// </summary>
public sealed record CreateAssetReviewNoteRequest(
    double? X, double? Y, string Body,
    double? TimeSeconds = null, double? ViewYaw = null, double? ViewPitch = null);

/// <summary>Whether a person has said an asset revision is fit to ship.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AssetReviewDecision
{
    Pending,
    Approved,
    ChangesRequested,
}

/// <summary>
/// A person's decision about one asset revision. Sending one back needs a
/// reason, because the reason is what the next revision answers.
/// </summary>
public sealed record SetAssetReviewDecisionRequest(AssetReviewDecision Decision, string? Note);

/// <summary>
/// What to hand to a game: one collection, or a chosen set of library assets
/// (each resolved to its family's current revision). Only Approved revisions
/// ship unless <paramref name="IncludePending"/> says Pending ones may too;
/// a revision that was sent back never ships.
/// </summary>
/// <param name="Target">The name of a configured destination; ignored for a zip download.</param>
public sealed record ShipAssetsRequest(
    Guid? CollectionId, Guid[]? AssetIds, bool IncludePending = false, string? Target = null);

/// <summary>A configured place a bundle can be written, and whether it can be written now.</summary>
public sealed record ShippingTargetSummary(string Name, string Path, bool Available, string? Problem);

/// <summary>One asset's place in a shipment: whether it goes, and if not, why.</summary>
public sealed record ShipmentItemPreview(
    Guid AssetId, Guid RevisionId, string DisplayName, AssetKind Kind,
    AssetReviewDecision Decision, bool Ships, string? Reason);

/// <summary>What a shipment would contain, before anything is written.</summary>
public sealed record ShipmentPreview(
    string SourceName, bool IncludePending, ShipmentItemPreview[] Items, int ShipCount, int SkippedCount);

/// <summary>
/// What a shipment wrote: a new, versioned folder (or a zip), never on top of
/// an earlier one. <paramref name="Folder"/> is null for a zip download.
/// </summary>
public sealed record ShipmentReceipt(
    Guid ShipmentId, string? Target, string? Folder, string BundleName, int ItemCount, int SkippedCount,
    string[] Files, DateTimeOffset CreatedAt);

public sealed record MoveCommentRequest(double X, double Y);

public sealed record PromoteCandidateRequest(int ExpectedCurrentVersion);

public sealed record ShotVersionSummary(
    Guid Id,
    Guid ShotId,
    int Version,
    ShotStage Stage,
    ApprovalState Approval,
    int VisualVariant,
    string ManifestHash,
    DateTimeOffset RatifiedAt,
    Guid? AssetId = null,
    string? AssetUrl = null,
    Guid? ProductionVideoJobId = null,
    Guid? ProductionVideoAssetId = null,
    string? ProductionVideoAssetUrl = null,
    string Code = "",
    string Title = "",
    string Description = "",
    int DurationFrames = 1,
    string Camera = "",
    string Action = "",
    Guid? VideoFirstFrameCandidateId = null,
    Guid? VideoLastFrameCandidateId = null);

public sealed record CandidateVersionSummary(
    Guid Id,
    Guid ShotId,
    int Version,
    ShotStage Stage,
    ApprovalState Approval,
    bool IsCurrent,
    Guid? AssetId,
    string? AssetUrl,
    Guid? SourceManifestId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SupersededAt,
    int? Width = null,
    int? Height = null);

public sealed record ContinuityCheckSummary(
    string Id,
    Guid ShotId,
    ContinuityCheckState State,
    string Category,
    string Title,
    string Detail,
    string Evidence,
    bool RequiresVisualReview = false);

public sealed record ShotContinuityReport(
    Guid ShotId,
    string ShotCode,
    int Version,
    string GateState,
    IReadOnlyList<ContinuityCheckSummary> Checks,
    DateTimeOffset EvaluatedAt,
    string ScopeNote);

public sealed record VisualAuditFindingSummary(
    string Id,
    string Category,
    VisualAuditSeverity Severity,
    string Title,
    string ContractExpectation,
    string ObservedImage,
    double Confidence,
    VisualCorrectionRoute SuggestedRoute,
    string FixInstruction);

public sealed record ShotContractProposal(
    string Description,
    string Action,
    IReadOnlyList<string> Constraints,
    IReadOnlyList<string> ReferenceIds,
    string Rationale);

public sealed record VisualAuditDecisionSummary(
    string FindingId,
    VisualReconciliationAction Action,
    string MoreDetails);

public sealed record ShotVisualAuditSummary(
    Guid Id,
    Guid ShotId,
    int ShotVersion,
    Guid AssetId,
    string AssetHash,
    string ContractHash,
    string State,
    string GateState,
    string Summary,
    IReadOnlyList<VisualAuditFindingSummary> Findings,
    IReadOnlyList<VisualAuditDecisionSummary> Decisions,
    ShotContractProposal? AdoptedShotProposal,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    string ScopeNote);

public sealed record RunVisualAuditRequest(bool Force = false);

public sealed record VisualAuditDecisionRequest(
    string FindingId,
    VisualReconciliationAction Action,
    string MoreDetails = "");

public sealed record ReconcileVisualAuditRequest(
    IReadOnlyList<VisualAuditDecisionRequest> Decisions,
    bool ApplyContract = false);

public sealed record VisualReconciliationPlan(
    ShotVisualAuditSummary Audit,
    bool ContractApplied,
    bool RequiresImageGeneration,
    VisualCorrectionRoute? ImageRoute,
    string GenerationDirection,
    ShotSummary? UpdatedShot,
    string Detail);

public sealed record TimelineClipSummary(
    Guid Id,
    TimelineTrackKind Track,
    string Label,
    int StartFrame,
    int DurationFrames,
    double TrimStartSeconds,
    double Volume,
    Guid? AssetId,
    string? AssetUrl,
    Guid? VoiceProfileId,
    string Text,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SaveTimelineClipRequest(
    TimelineTrackKind Track,
    string Label,
    int StartFrame,
    int DurationFrames,
    double TrimStartSeconds,
    double Volume,
    Guid? AssetId,
    Guid? VoiceProfileId,
    string Text,
    DateTimeOffset? ExpectedUpdatedAt = null);

public sealed record VoiceProfileSummary(
    Guid Id,
    string Name,
    VoiceProfileKind Kind,
    string Provider,
    string ProviderVoiceId,
    string CharacterName,
    string ConsentAttestation,
    DateTimeOffset? ConsentedAt,
    DateTimeOffset CreatedAt,
    string? CharacterReferenceId = null,
    Guid? SampleAssetId = null,
    string? SampleAssetUrl = null);

public sealed record CreateVoiceProfileRequest(
    string Name,
    VoiceProfileKind Kind,
    string Provider,
    string ProviderVoiceId,
    string CharacterName,
    bool ConsentConfirmed,
    string ConsentAttestation,
    string? CharacterReferenceId = null,
    Guid? SampleAssetId = null);

public sealed record VoiceSynthesisStatus(
    bool Enabled,
    bool CredentialConfigured,
    bool CanSynthesize,
    string Model,
    string Detail,
    bool LocalCanSynthesize = false,
    string? LocalModel = null,
    string? LocalDetail = null);

public sealed record DesignVoiceAuditionsRequest(
    string Direction,
    string CalibrationText,
    int Count = 3);

public sealed record VoiceAuditionSummary(
    Guid AssetId,
    string AssetUrl,
    string ProviderVoiceId,
    int Seed,
    string CalibrationText,
    string Direction,
    string Model);

public sealed record SynthesizeVoiceRequest(DateTimeOffset ExpectedUpdatedAt);

public sealed record VoiceSynthesisResult(
    TimelineClipSummary Clip,
    string Model,
    string? ProviderRequestId,
    bool ProviderCallMade);

public sealed record AudioMasteringStatus(
    bool ToolAvailable,
    int ClipsWithMedia,
    int GuideClips,
    bool CanMix,
    string Detail);

public sealed record PairingClaimRequest(string Code);

public sealed record PairingStatusSummary(
    bool LanEnabled,
    bool IsLoopback,
    bool IsPaired,
    string Workstation,
    string? PairingCode,
    DateTimeOffset? CodeExpiresAt,
    string SecurityNote);

public sealed record JobSummary(
    Guid Id,
    Guid ShotId,
    string ShotCode,
    string Kind,
    JobState State,
    int Progress,
    string Phase,
    string Backend,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    string? Error,
    Guid? ManifestId = null,
    string? AdapterId = null,
    Guid? OutputAssetId = null,
    string? OutputAssetUrl = null,
    string? ProviderRequestId = null,
    int Attempt = 1,
    Guid? RetryOfJobId = null,
    DateTimeOffset? LastHeartbeatAt = null,
    string WorkType = "Shot",
    DateTimeOffset? AcknowledgedAt = null,
    string? Warning = null);

public sealed record GenerationAdapterSummary(
    string Id,
    string Name,
    string Kind,
    string State,
    string Detail,
    bool CanDispatch,
    IReadOnlyList<GenerationRoute> Routes,
    IReadOnlyList<GenerationPurpose> Purposes,
    // V01b · a hosted video destination: prepared from a reviewed plan, sent only on an upload approval.
    bool Hosted = false);

/// <summary>The concrete graph selected behind the artist-facing draft action.</summary>
public sealed record DraftWorkflowSummary(
    string Id,
    string Name,
    string Mode,
    string Summary,
    bool UsesComposition,
    IReadOnlyList<string>? Capabilities = null,
    int MaxReferenceImages = 0);

public sealed record GenerationPreflightReference(
    string Id,
    string Name,
    string Category,
    int Version,
    bool HasApprovedImage,
    bool WillBindVisually,
    string Detail);

public sealed record GenerationPreflightCheck(string State, string Title, string Detail);

public sealed record GenerationPreflightSummary(
    Guid ManifestId,
    string ManifestHash,
    string AdapterId,
    string AdapterName,
    string Route,
    string Purpose,
    string WorkflowId,
    string WorkflowName,
    IReadOnlyList<string> WorkflowCapabilities,
    int MaxReferenceImages,
    bool HasComposition,
    IReadOnlyList<GenerationPreflightReference> References,
    IReadOnlyList<string> Constraints,
    int DeliveryWidth,
    int DeliveryHeight,
    int FramesPerSecond,
    string ColorSpace,
    int AudioSampleRate,
    IReadOnlyList<GenerationPreflightCheck> Checks,
    bool Ready);

public sealed record DispatchManifestRequest(
    string ExpectedManifestHash,
    string AdapterId);

public sealed record IntegrationSummary(
    string Id,
    string Name,
    IntegrationState State,
    string Headline,
    string Detail,
    string? Endpoint,
    bool CanInspect,
    bool CanSubmit,
    DateTimeOffset CheckedAt);

public sealed record StudioSnapshot(
    ProjectSummary Project,
    IReadOnlyList<ShotSummary> Shots,
    IReadOnlyList<ReferenceSummary> References,
    IReadOnlyList<CommentSummary> Comments,
    IReadOnlyList<JobSummary> Jobs,
    DateTimeOffset ServerTime,
    bool DemoMode);

public sealed record SketchPoint(double X, double Y, double Pressure);

public sealed record SketchStroke(
    string Id,
    IReadOnlyList<SketchPoint> Points,
    string Color,
    double Width,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SketchBrush? Brush = null);

// Optional fields keep existing sketch and frame-markup JSON byte-compatible.
// A missing brush means opaque legacy ink on the base layer.
public sealed record SketchBrush(string LayerId, int Opacity, bool Erase, double CanvasWidth);
public sealed record SketchInkLayer(string Id, string Name, int Opacity, bool Visible, bool Locked);

public sealed record SketchLabel(
    string Id,
    double X,
    double Y,
    string Text);

public sealed record SketchJoint(
    string Name,
    double X,
    double Y);

public sealed record PosePresetSummary(
    Guid Id,
    string Name,
    IReadOnlyList<SketchJoint> Joints,
    DateTimeOffset CreatedAt);

public sealed record CreatePosePresetRequest(
    string Name,
    IReadOnlyList<SketchJoint> Joints);

public sealed record SketchObject(
    string Id,
    string Kind,
    double X,
    double Y,
    double Width,
    double Height,
    double Rotation,
    string Color,
    string Label,
    string Pose,
    string Facing,
    string Build,
    string IdentityMode,
    bool FullBody,
    string? CharacterReferenceId,
    string? WardrobeReferenceId,
    IReadOnlyList<SketchJoint> Joints);

public sealed record SketchContent(
    IReadOnlyList<SketchStroke> Strokes,
    IReadOnlyList<SketchLabel> Labels,
    IReadOnlyList<SketchObject>? Objects = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<SketchInkLayer>? Layers = null);

public sealed record SaveSketchRequest(
    int ExpectedRevision,
    string CreativeBrief,
    SketchContent Content,
    Guid? UnderlayAssetId = null,
    Guid? CompositionAssetId = null);

public sealed record SketchDocumentSummary(
    Guid Id,
    Guid ShotId,
    int Revision,
    string CreativeBrief,
    SketchContent Content,
    Guid? UnderlayAssetId,
    Guid? CompositionAssetId,
    string ContentHash,
    DateTimeOffset UpdatedAt);

public sealed record SaveFrameMarkupRequest(
    int ExpectedRevision,
    IReadOnlyList<SketchStroke> Strokes);

public sealed record FrameMarkupSummary(
    Guid Id,
    Guid ShotId,
    int Version,
    int Revision,
    IReadOnlyList<SketchStroke> Strokes,
    string ContentHash,
    DateTimeOffset UpdatedAt);

public sealed record AuthorityBinding(
    string Id,
    string Name,
    string Category,
    int Version,
    bool IsPinned = false,
    IReadOnlyList<AuthorityPlacementBinding>? Placements = null,
    int SourceOrder = 0);

/// <summary>
/// A frozen semantic placement for one authority. This travels separately from
/// the prose prompt so provider routing never has to guess whether a reference
/// was pinned by searching for a particular sentence fragment.
/// </summary>
public sealed record AuthorityPlacementBinding(
    double X,
    double Y,
    string Body,
    string Instruction);

public sealed record PrepareGenerationManifestRequest(
    int ExpectedShotVersion,
    int ExpectedSketchRevision,
    GenerationRoute Route,
    GenerationPurpose Purpose = GenerationPurpose.Draft,
    Guid? CompositionAssetId = null,
    string? CreativeBriefOverride = null,
    int? MarkupRevision = null,
    bool AllowSketchCompositionFallback = true,
    string? VideoEndpointRole = null,
    Guid? VideoEndpointSourceCandidateId = null);

/// <summary>
/// Starts the ordinary draft path from the shot card. The service resolves the
/// current authority packet and automatically chooses text-to-image when no
/// composition exists, or sketch-to-image when one does.
/// </summary>
public sealed record GenerateDraftRequest(
    int ExpectedShotVersion,
    string? AdapterId = null,
    Guid? CompositionAssetId = null,
    string? CreativeBriefOverride = null,
    int? MarkupRevision = null,
    bool AllowSketchCompositionFallback = true);

public sealed record PrepareVideoManifestRequest(
    int ExpectedShotVersion,
    string MotionBrief,
    bool ConfirmEndpointCompatibility = false,
    Guid? FirstFrameCandidateId = null,
    Guid? LastFrameCandidateId = null,
    VideoQuality Quality = VideoQuality.Low,
    string? TakeId = null);

/// <summary>Options for rendering the sequence as one finished film.</summary>
public sealed record FilmExportRequest(bool Fades = true, bool Captions = true, bool NormalizeLoudness = true);

/// <param name="Source">Production (the shot's Max take), Take (its latest video
/// take), Still (its current image held), or Missing (black).</param>
public sealed record FilmShotSource(Guid ShotId, string Code, string Title, int DurationFrames, string Source, string Detail, Guid? AssetId);

public sealed record FilmExportStatus(
    bool CanRender,
    string Detail,
    int TotalFrames,
    int FramesPerSecond,
    int DeliveryWidth,
    int DeliveryHeight,
    IReadOnlyList<FilmShotSource> Shots,
    int AudioClips,
    int Captions,
    int ApprovedShots);

/// <summary>
/// Video endpoints made by moving the camera across one approved image rather
/// than generating a new moment. The browser crops the windows and uploads
/// them; a missing asset means that endpoint is the source image itself.
/// </summary>
public sealed record CameraMoveEndpointsRequest(
    DateTimeOffset ExpectedUpdatedAt,
    Guid SourceCandidateId,
    string Move,
    int Amount,
    Guid? StartAssetId = null,
    Guid? EndAssetId = null);

public sealed record PromoteVideoTakeRequest(
    int ExpectedShotVersion,
    string AdapterId = "comfyui-h3-video");

public sealed record GenerationManifestSummary(
    Guid Id,
    Guid ShotId,
    string ShotCode,
    int ShotVersion,
    Guid SketchId,
    int SketchRevision,
    GenerationRoute Route,
    GenerationPurpose Purpose,
    ManifestState State,
    string CreativeBrief,
    IReadOnlyList<AuthorityBinding> Authorities,
    IReadOnlyList<string> Constraints,
    string ManifestHash,
    bool ProviderCallMade,
    Guid? CompositionAssetId,
    string? CompositionAssetHash,
    DateTimeOffset CreatedAt,
    Guid? LastFrameAssetId = null,
    string? LastFrameAssetHash = null,
    VideoQuality? VideoQuality = null,
    long? VideoSeed = null,
    string? VideoTakeId = null,
    Guid? PromotedFromJobId = null);

public sealed record AssetSummary(
    Guid Id,
    Guid ProjectId,
    AssetKind Kind,
    string OriginalFileName,
    string MimeType,
    long Bytes,
    int? Width,
    int? Height,
    double? DurationSeconds,
    string ContentHash,
    string ContentUrl,
    DateTimeOffset CreatedAt,
    string DisplayName = "",
    Guid? CollectionId = null,
    IReadOnlyList<string>? Tags = null,
    string Notes = "",
    string Source = "Imported",
    bool IsArchived = false,
    DateTimeOffset UpdatedAt = default,
    Guid? RevisionFamilyId = null,
    int? RevisionNumber = null,
    bool IsCurrentRevision = false,
    Guid? ParentAssetId = null,
    string RevisionPrompt = "",
    string RevisionEngine = "",
    // Acceptance is a fact about this one asset, which is what stops it being
    // inherited. A prepared derivative is a new revision and therefore a new
    // row, so it starts unaccepted however long its parent has been approved.
    DateTimeOffset? PreparationAcceptedAt = null,
    string PreparationAcceptedBy = "",
    string PreparationAcceptanceNote = "",
    // True when the derivative's triangle or vertex count differs from the
    // revision it came from. A rig or an anchor agreed against the old surface
    // cannot follow it across a change of topology, and a reader should not
    // have to work that out by comparing two profiles.
    bool PreparationTopologyChanged = false,
    // Whether a person has said this revision is fit to ship, why, and when.
    AssetReviewDecision ReviewDecision = AssetReviewDecision.Pending,
    string ReviewNote = "",
    DateTimeOffset? ReviewDecidedAt = null,
    // The revision whose send-back this one answers, and what it asked for.
    Guid? ReviewAnswersAssetId = null,
    string ReviewAnswersNote = "",
    // The image this asset was made from (a model's concept art), if one is linked.
    Guid? ReferenceAssetId = null);

/// <summary>Link an asset to the image it was made from, or clear the link with null.</summary>
public sealed record SetAssetReferenceRequest(Guid? ReferenceAssetId);

public sealed record AssetCollectionSummary(
    Guid Id,
    Guid ProjectId,
    string Name,
    string Color,
    int SortOrder,
    int AssetCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateAssetCollectionRequest(string Name, string Color = "#73b7cf");
public sealed record UpdateAssetCollectionRequest(string Name, string Color);
public sealed record UpdateAssetRequest(string DisplayName, Guid? CollectionId, IReadOnlyList<string> Tags, string Notes);

/// <summary>
/// Generates a library image without manufacturing a fake shot. The same
/// adapters and composition contract serve both subjects; only the promotion
/// target differs (asset library instead of a shot candidate stack).
/// </summary>
public sealed record GenerateAssetImageRequest(
    string Name,
    string CreativeBrief,
    GenerationRoute Route,
    string AdapterId,
    Guid? CompositionAssetId = null,
    IReadOnlyList<Guid>? ReferenceAssetIds = null,
    Guid? RevisionFamilyId = null,
    Guid? ParentAssetId = null,
    bool UseCurrentFrame = false,
    AuthorityGenerationTarget? AuthorityTarget = null,
    IReadOnlyList<AssetGenerationReference>? ReferenceBindings = null);

/// <summary>
/// A deliberately selected asset reference and the visual role it controls.
/// Legacy callers may continue to send <c>ReferenceAssetIds</c>; those become
/// explicit General references rather than silently disappearing during edits.
/// </summary>
public sealed record AssetGenerationReference(
    Guid AssetId,
    string Role = "General");

/// <summary>
/// Optional durable promotion target for an asset generation. Keeping this in
/// the frozen job packet means an authority render can finish after the artist
/// navigates away without relying on a browser callback to append the version.
/// </summary>
public sealed record AuthorityGenerationTarget(
    string ReferenceId,
    int ExpectedVersion,
    string Description,
    string LockedConstraint);
public sealed record AddAssetRevisionRequest(Guid AssetId, string Prompt = "Imported revision", string Engine = "Imported");
public sealed record CreateAssetPlacementRequest(Guid ShotId, string Role);
/// <summary>
/// Where one asset is actually being used, across everything that can use one.
///
/// The library only ever counted shot placements, which meant a model standing
/// in a scene -- the main way a model is used at all -- showed as unused, and
/// an artist tidying up had no way to tell what was safe to archive.
/// </summary>
public sealed record AssetUsageSummary(
    Guid AssetId, int Shots, int Scenes, int Clips, string[] Where, int Performances = 0);

public sealed record AssetPlacementSummary(Guid Id, Guid AssetId, Guid ShotId, string ShotCode, string ShotTitle, string Role, DateTimeOffset CreatedAt);

public sealed record CreateCommentRequest(double X, double Y, string Body, string? ReferenceId = null);

public sealed record RatifyRequest(int ExpectedVersion, string Reason);

public sealed record CodexAssistRequest(string Mode, string Message, Guid? ShotId);

public sealed record CodexAssistResponse(
    string Mode,
    string Headline,
    string Message,
    IReadOnlyList<string> Findings,
    IReadOnlyList<string> SuggestedActions,
    bool Live,
    DateTimeOffset CompletedAt);

public sealed record ImproveGenerationDirectionRequest(
    string Direction,
    string Purpose);

public sealed record ImprovedGenerationDirection(
    string OriginalText,
    string ImprovedText,
    string Summary,
    bool Live);

/// <summary>A one-line "do this differently" note that re-renders the shot.</summary>
public sealed record RedirectShotRequest(
    string Direction,
    string? AdapterId = null,
    Guid? GuidanceAssetId = null,
    int? MarkupRevision = null);

/// <summary>What deleting a shot slot destroyed, so the UI can say it plainly.</summary>
public sealed record ShotDeletionSummary(string Code, int Candidates, int RatifiedVersions, int Comments, int Jobs);

/// <summary>
/// What deleting a project destroyed. AssetRecords counts rows, not stored files:
/// the asset store is content-addressed and shared, so the bytes stay put.
/// </summary>
public sealed record ProjectDeletionSummary(string Name, int Shots, int Authorities, int RatifiedVersions, int AssetRecords);

/// <summary>Identity metadata only. Versioned content still needs a new version.</summary>
public sealed record UpdateReferenceRequest(string Name, string Category, string Accent);
