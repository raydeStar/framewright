using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using StoryboardStudio.Api.Services.Characters;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Rig &amp; Animate for an assistant: look at a character, bend it, measure what
/// happened and keep a motion worth showing. Every answer comes from the service
/// the page uses. Rigging is not here because it starts compiler work, which is
/// the artist's to start; joints suggested here wait on the page until the artist
/// tries them. A saved motion begins unreviewed and changes no scene.
/// </summary>
[McpServerToolType]
public sealed class CharacterMcpTools(CharacterStudio studio)
{
    private const string PoseHelp = "A pose. Directions are [out, up, forward]: out is away from the body on that limb's own side. "
        + "hips moves [left, up, forward] in leg lengths. hipsTurn, spine and head turn [lean forward, turn left, lean left] in degrees. "
        + "Arms are relative to the chest: give upper and fore as directions, or hand as a place measured from the shoulder in arm lengths; curl 0 to 1 closes the hand. "
        + "Legs: foot moves the foot from where it stands, in leg lengths, and stays planted when left out; or give thigh and shin as directions; pitch lifts the toes (+) or heel (-) in degrees; kneeOut opens the knee in degrees. "
        + "Anything left out stays at rest.";
    private const string SourceHelp = "Exactly one of: motion (an id from get_character), clip (a clip's name, with clipAssetId when it is another file), pose, or script "
        + "(duration in seconds, loop, and keys of time, pose and ease: smooth, linear, in, out or hold). " + PoseHelp;

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("List every model that could be a character, with whether it has a skeleton and how many clips it carries. Read-only.")]
    public Task<IReadOnlyList<CharacterListItem>> ListCharacters(CancellationToken cancellationToken) => studio.ListAsync(cancellationToken);

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Get one character: its size, which bone is which part of the body, what looks wrong with it standing still, the built-in test poses and motions, and every clip in the library made for its exact skeleton, with the editable key poses of motions made here. Read-only.")]
    public async Task<CharacterDetail> GetCharacter(
        [Description("Character asset UUID, or its exact name")] string character, CancellationToken cancellationToken = default)
        => Value(await studio.DetailAsync(await FindAsync(character, cancellationToken), cancellationToken));

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Get the key poses of a built-in test pose or motion, as a script to copy and change. The walk is a worked example of planted feet, heel strikes and swinging arms on the spot, and walking is one that covers ground. Read-only.")]
    public CharacterMotionScript GetCharacterMotion([Description("A motion id from get_character, such as walk or squat")] string motion)
        => Value(CharacterStudio.BuiltIn(motion));

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Bend a character through every test pose and report where the surface tears, stretches, or is held by nothing, and where left and right disagree. Start here after a rig is made, then look at the poses it names. Read-only.")]
    public async Task<CharacterMotionReport> CheckCharacterRig(
        [Description("Character asset UUID, or its exact name")] string character, CancellationToken cancellationToken = default)
        => Value(await studio.CheckRigAsync(await FindAsync(character, cancellationToken), cancellationToken));

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("See a character: a sheet of clay pictures with a row for each view and a column for each time. Its left limbs are warm and its right limbs are cool. Nothing is opened, rendered elsewhere or saved. Read-only.")]
    public async Task<IEnumerable<ContentBlock>> LookAtCharacter(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description(SourceHelp)] CharacterMotionSource source,
        [Description("Seconds to look at. Left out, a motion is seen at up to six moments spread across it.")] double[]? times = null,
        [Description("Any of front, left, right, back, three-quarter, top. Left out: front and left. At most 24 pictures in all.")] string[]? views = null,
        [Description("Height of each picture in pixels, 120 to 900")] int cellHeight = 420,
        [Description("Draw the skeleton over the body")] bool bones = false,
        [Description("Paint surface stretched to more than twice its length red")] bool stretch = false,
        CancellationToken cancellationToken = default)
    {
        var id = await FindAsync(character, cancellationToken);
        var picture = Value(await studio.PictureAsync(id, new CharacterPictureRequest(source, times, views, cellHeight, bones, stretch), cancellationToken));
        return [ImageContentBlock.FromBytes(picture, "image/png")];
    }

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Pose a character and get back where its joints landed in metres and anything it could not reach. Give a drag to put one hand, foot or the hips at an exact place: the answer's pose is the one that does it, ready to use in a script. Read-only.")]
    public async Task<object> PoseCharacter(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description(PoseHelp)] CharacterPose? pose = null,
        [Description("Optional: part is hips, leftHand, rightHand, leftFoot or rightFoot; to is [x, y, z] in metres in the model's own space")] CharacterDrag? drag = null,
        CancellationToken cancellationToken = default)
    {
        var posed = Value(await studio.PoseAsync(await FindAsync(character, cancellationToken), new CharacterPoseRequest(pose, drag), cancellationToken));
        return new { posed.Pose, posed.Joints, posed.Notes };
    }

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Measure a motion: feet through the floor, feet sliding while they are down, sudden jumps, knees bent backwards, places out of reach, and whether a loop closes, each with when and how much. Clean means these measurements found nothing, not that it looks right: look at it too. Read-only.")]
    public async Task<CharacterMotionReport> MeasureCharacterMotion(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description(SourceHelp)] CharacterMotionSource source, CancellationToken cancellationToken = default)
        => Value(await studio.MeasureAsync(await FindAsync(character, cancellationToken), source, cancellationToken));

    [McpServerTool(ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false), Description("Keep a motion as a new clip in the library, made for this character's exact skeleton, so the artist can play, change and review it on the Rig & Animate page. It starts unreviewed. It replaces nothing and puts nothing in a scene. Measure it and look at it first.")]
    public async Task<object> SaveCharacterMotion(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description("What the artist will see it called, 1 to 80 characters")] string name,
        [Description("The motion: duration in seconds, loop, and keys of time, pose and ease (smooth, linear, in, out or hold). " + PoseHelp)] CharacterMotionScript script,
        CancellationToken cancellationToken = default)
    {
        var saved = Value(await studio.SaveAsync(await FindAsync(character, cancellationToken), new SaveCharacterMotionRequest(name, script), CharacterStudio.MadeByAssistant, cancellationToken));
        return new { assetId = saved.Id, saved.DisplayName, review = saved.ReviewDecision.ToString(), next = "The artist can open it under this character on the Rig & Animate page." };
    }

    private const string JointsHelp = "Joints by the roles listed in get_character's repair.joints, each as [x, y, z] in metres in the model's own space, standing at rest. Name only the ones that belong somewhere else.";

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("Read what the artist said looks wrong with a character: their words, the part, and the pose or motion, moment and view it was seen in, across all its versions, newest first. Look at the same moment yourself before answering a note. The artist closes notes. Read-only.")]
    public async Task<IReadOnlyList<CharacterNote>> ListCharacterNotes(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description("Also list the ones already dealt with")] bool resolved = false, CancellationToken cancellationToken = default)
        => [.. Value(await studio.NotesAsync(await FindAsync(character, cancellationToken), cancellationToken)).Where(note => resolved || note.State == "Open")];

    [McpServerTool(ReadOnly = true, Destructive = false, OpenWorld = false), Description("See where joints would go before suggesting them: the character standing, front and left, with its skeleton as it is now beside its skeleton with these joints moved. A knee belongs in the middle of the knee, not of the leg. Nothing is kept. Read-only.")]
    public async Task<IEnumerable<ContentBlock>> PreviewCharacterJoints(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description(JointsHelp)] Dictionary<string, double[]> joints, CancellationToken cancellationToken = default)
        => [ImageContentBlock.FromBytes(Value(await studio.JointPictureAsync(await FindAsync(character, cancellationToken), joints, cancellationToken)), "image/png")];

    [McpServerTool(ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false), Description("Suggest where joints belong. It is kept as a note on this version of the character, where the artist can try it, change it, and make a new rig from it. It moves nothing and rigs nothing. Preview it first.")]
    public async Task<object> SuggestCharacterJoints(
        [Description("Character asset UUID, or its exact name")] string character,
        [Description(JointsHelp)] Dictionary<string, double[]> joints,
        [Description("Why, in a sentence or two the artist will read")] string why, CancellationToken cancellationToken = default)
    {
        if (joints is not { Count: > 0 }) throw new McpException("Name at least one joint and where it belongs.");
        var note = Value(await studio.AddNoteAsync(await FindAsync(character, cancellationToken), new CharacterNoteRequest(why, Joints: joints), byAssistant: true, cancellationToken));
        return new { noteId = note.Id, note.State, next = "The artist can try these joints from the notes on the Rig & Animate page. Nothing has moved." };
    }

    private async Task<Guid> FindAsync(string character, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(character, out var id)) return id;
        var named = (await studio.ListAsync(cancellationToken)).Where(item => string.Equals(item.Name, character?.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        // The working revision is the one meant by a bare name; two families with one name need the UUID.
        var current = named.Where(item => item.IsCurrentRevision).ToArray();
        return current.Length == 1 ? current[0].AssetId
            : named.Length == 1 ? named[0].AssetId
            : throw new McpException(named.Length == 0 ? $"No character is called \"{character}\". Call list_characters." : $"{named.Length} characters are called \"{character}\". Use the UUID from list_characters.");
    }

    private static T Value<T>(RepositoryResult<T> result) => result.Kind == RepositoryResultKind.Ok && result.Value is { } value
        ? value : throw new McpException(result.Error ?? (result.Kind == RepositoryResultKind.NotFound ? "That character was not found." : "That could not be done."));
}
