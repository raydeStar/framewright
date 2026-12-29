namespace StoryboardStudio.Core;

// Rig & Animate. One vocabulary for a body, used by the page, the HTTP API and
// the MCP tools alike. Directions are [out, up, forward] for a limb, where out
// is away from the body on that limb's own side, so the same numbers mirror
// from left to right. Turns are [lean forward, turn left, lean left] degrees.

/// <summary>
/// One arm. Give <c>Upper</c> and <c>Fore</c> as directions, or <c>Hand</c> as a
/// place to reach, measured from the shoulder in arm lengths. All are relative
/// to the chest, so an arm follows the body it hangs from. Nothing given leaves
/// the arm where the file rests it.
/// </summary>
public sealed record CharacterArmPose(double[]? Upper = null, double[]? Fore = null, double[]? Hand = null, double? Curl = null);

/// <summary>
/// One leg. <c>Foot</c> moves the foot from where it stands, in leg lengths, and
/// the knee follows; with nothing given the foot stays planted whatever the hips
/// do. <c>Thigh</c> and <c>Shin</c> point the leg instead. <c>Pitch</c> lifts the
/// toes (positive) or the heel (negative), in degrees.
/// </summary>
public sealed record CharacterLegPose(double[]? Foot = null, double[]? Thigh = null, double[]? Shin = null, double? Pitch = null, double? KneeOut = null);

/// <summary>A whole-body pose. <c>Hips</c> is [left, up, forward] in leg lengths.</summary>
public sealed record CharacterPose(
    double[]? Hips = null, double[]? HipsTurn = null, double[]? Spine = null, double[]? Head = null,
    CharacterArmPose? LeftArm = null, CharacterArmPose? RightArm = null,
    CharacterLegPose? LeftLeg = null, CharacterLegPose? RightLeg = null);

/// <summary>A pose at a time. <c>Ease</c> is how it travels to the next one: smooth, linear, in, out or hold.</summary>
public sealed record CharacterMotionKey(double Time, CharacterPose Pose, string? Ease = null);

/// <summary>Key poses and the time between them: enough to say a motion without naming a bone.</summary>
public sealed record CharacterMotionScript(string? Name, double Duration, bool Loop, CharacterMotionKey[] Keys);

/// <summary>What to show or measure: exactly one built-in motion, clip in the model's own file, pose, or script.</summary>
/// <remarks><c>ClipAssetId</c> names the library file a clip lives in when it is not the character's own.</remarks>
public sealed record CharacterMotionSource(
    string? Motion = null, string? Clip = null, CharacterPose? Pose = null, CharacterMotionScript? Script = null, Guid? ClipAssetId = null);

/// <summary>A hand or foot dragged to a place in the scene, in metres.</summary>
public sealed record CharacterDrag(string Part, double[] To);

/// <summary>Start from a pose, or from the moment <c>Time</c> of a script, and optionally drag one part from there.</summary>
public sealed record CharacterPoseRequest(CharacterPose? Pose = null, CharacterDrag? Drag = null, CharacterMotionScript? Script = null, double? Time = null);

/// <summary>One model in the picker, read from its file's header alone.</summary>
public sealed record CharacterListItem(
    Guid AssetId, Guid FamilyId, string Name, int RevisionNumber, bool IsCurrentRevision,
    bool HasSkeleton, int JointCount, int ClipCount, string? RevisionEngine, DateTimeOffset CreatedAt);

public sealed record CharacterMotionSummary(string Id, string Name, string Kind, string Description, double Duration, bool Loop);

/// <summary>
/// A clip this exact skeleton can play. <c>Script</c> is there when it was made
/// here, so it can be opened and changed again.
/// </summary>
public sealed record CharacterClipSummary(
    Guid AssetId, string Name, double Duration, bool InThisModel, bool Supported, string[] Findings,
    CharacterMotionScript? Script = null, string? MadeBy = null);

/// <summary>
/// Keeps a motion as a clip in the library, made for one character's exact
/// skeleton. <c>Replaces</c> adds it as the next revision of a clip already saved.
/// </summary>
public sealed record SaveCharacterMotionRequest(string Name, CharacterMotionScript Script, Guid? Replaces = null);

/// <summary>A sheet of pictures: a row for each view and a column for each time.</summary>
public sealed record CharacterPictureRequest(
    CharacterMotionSource Source, double[]? Times = null, string[]? Views = null, int CellHeight = 420, bool Bones = false, bool Stretch = false);


/// <summary>One thing found by looking at the numbers. <c>Level</c> is problem, watch or info.</summary>
public sealed record CharacterFinding(string Level, string What, string Where, double? From = null, double? To = null, double? Amount = null, string? Unit = null);

/// <summary>A hand or foot the artist can drag, and where it is at rest.</summary>
public sealed record CharacterHandle(string Part, int Node, double[] Position);

public sealed record CharacterDetail(
    Guid AssetId, string Name, string ContentHash, string ContentUrl, int RevisionNumber, bool IsCurrentRevision,
    bool HasSkeleton, bool AnimationReady, string ProfileName, string? Fingerprint, string[] RigFindings,
    bool Humanoid, string? NotHumanoid, IReadOnlyDictionary<string, string> Bones,
    double HeightMetres, double LegMetres, double ArmMetres, double[] Forward,
    CharacterFinding[] Checks, CharacterMotionSummary[] Motions, CharacterClipSummary[] Clips, CharacterHandle[] Handles,
    // Pairs of nodes, a joint and the one it hangs from, that make up the body.
    int[][] Lines,
    // A rig being made from this model right now.
    Guid? RigJobId = null,
    // How this rig can be put right, when it can.
    CharacterRepair? Repair = null);

/// <summary>
/// A joint a person may put where it belongs. <c>Words</c> is what they would
/// call it. <c>Followers</c> are the joints of the back or neck carried along
/// between it and the next one, each with its share of the way moved.
/// </summary>
public sealed record CharacterPlacedJoint(string Role, string Words, int Node, double[] Position, CharacterFollower[] Followers);
public sealed record CharacterFollower(int Node, double[] Position, double Share);

/// <summary>
/// Making a rig again. It always starts from the version without a skeleton, so
/// with none there is nothing to start from and <c>Problem</c> says so.
/// <c>Joints</c> is empty when this skeleton is not one the compiler builds:
/// then every joint can be found again, but not one of them moved.
/// </summary>
public sealed record CharacterRepair(Guid? UnriggedAssetId, int? UnriggedRevision, string? Problem, CharacterPlacedJoint[] Joints);

/// <summary>Rig a character again, with the joints named by role where a person put them, or with none to have them all found again.</summary>
public sealed record RepairCharacterRequest(IReadOnlyDictionary<string, double[]>? Joints = null);

/// <summary>
/// What someone saw wrong with a character, or a suggestion from an assistant.
/// It keeps the pose or motion, the moment and the side it was seen from, so
/// whoever reads it sees the same thing. <c>Joints</c> is a suggestion of where
/// joints belong; a person tries it and decides.
/// </summary>
public sealed record CharacterNoteRequest(
    string Body, string? Part = null, CharacterMotionSource? Source = null, double? Time = null,
    double? ViewYaw = null, double? ViewPitch = null, IReadOnlyDictionary<string, double[]>? Joints = null);

/// <summary>The part of a character note kept beside its words.</summary>
public sealed record CharacterNoteContext(
    string? Part = null, CharacterMotionSource? Source = null, double? Time = null, bool ByAssistant = false,
    IReadOnlyDictionary<string, double[]>? Joints = null);

public sealed record CharacterNote(
    Guid Id, Guid AssetId, int RevisionNumber, string Body, string State, DateTimeOffset CreatedAt,
    double? ViewYaw, double? ViewPitch, CharacterNoteContext Context);

/// <summary>Local transforms for one node of the file, by its index there: a turn per frame, and a place per frame when it moves.</summary>
public sealed record CharacterNodeTrack(int Node, string Bone, double[] Rotations, double[]? Translations, double[]? Scales = null);
public sealed record CharacterMotionFrames(
    string Name, double FramesPerSecond, int FrameCount, double Duration, bool Loop, CharacterNodeTrack[] Tracks, string[] Notes, double[][]? Journey = null);
public sealed record CharacterJoint(string Role, string Bone, double[] Position);
public sealed record CharacterPoseResult(CharacterPose Pose, CharacterNodeTrack[] Tracks, CharacterJoint[] Joints, CharacterHandle[] Handles, string[] Notes);
public sealed record CharacterMotionReport(string Name, double Duration, int FrameCount, bool Clean, CharacterFinding[] Findings, string Measured);
