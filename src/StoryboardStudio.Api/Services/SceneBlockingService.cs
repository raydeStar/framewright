using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;
using static StoryboardStudio.Api.Services.SceneFraming;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// What a render from a scene still is told about the still's objects. It is
/// derived from the binding's frozen snapshot, never from the browser or the
/// scene as it is now, so a later scene edit cannot leak into an older still.
/// Deriving it reads only: it creates no job, manifest, or candidate.
/// </summary>
public sealed class SceneBlockingService(StudioDbContext db, AssetStore assets)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<RepositoryResult<SceneBlockingContractSummary>> DeriveAsync(Guid bindingId, CancellationToken cancellationToken)
    {
        // Bindings are project-scoped, so another project's still is not found.
        var binding = await db.SceneShotBindings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == bindingId, cancellationToken);
        if (binding is null) return RepositoryResult<SceneBlockingContractSummary>.NotFound();

        using var snapshot = JsonDocument.Parse(binding.SnapshotJson);
        var scene = snapshot.RootElement.GetProperty("scene").Deserialize<SceneSummary>(Json)
            ?? throw new InvalidDataException("A scene still's snapshot has no scene.");
        var shotCamera = snapshot.RootElement.GetProperty("camera").Deserialize<SceneCameraSummary>(Json)
            ?? throw new InvalidDataException("A scene still's snapshot has no camera.");
        var camera = CameraFor(shotCamera, (double)binding.DeliveryWidth / binding.DeliveryHeight);

        var bounds = new Dictionary<Guid, (Vector Min, Vector Max)?>();
        foreach (var assetId in scene.Instances.Where(x => x.AssetId is not null && x.Placeholder is null).Select(x => x.AssetId!.Value).Distinct())
        {
            var profile = await assets.ModelProfileAsync(assetId, cancellationToken);
            bounds[assetId] = profile.Value is { BoundsMin.Length: 3, BoundsMax.Length: 3 } found
                ? (Vector.From(found.BoundsMin), Vector.From(found.BoundsMax))
                : null;
        }

        var objects = new List<SceneBlockingObjectSummary>();
        var omitted = new List<SceneBlockingOmissionSummary>();
        var grounds = new List<string>();
        foreach (var saved in scene.Instances)
        {
            // An object turning on a pivot is where its motion has it at the still's time.
            var instance = AtTime(saved, binding.StillTime);
            // So is a character that its clip walks across the scene.
            var travelled = await TravelledAsync(saved, binding.StillTime, cancellationToken);
            if (travelled is not null) instance = instance with { Position = travelled };
            var placeholder = instance.Placeholder;
            // A floor is the ground the scene stands on, not a subject to render.
            if (placeholder?.Shape == "Plane") { grounds.Add(instance.Name); continue; }
            (Vector Min, Vector Max)? local = placeholder is not null ? LocalBox(placeholder)
                : instance.AssetId is { } assetId ? bounds.GetValueOrDefault(assetId) : null;
            if (local is not { } box)
            {
                omitted.Add(new SceneBlockingOmissionSummary(instance.Id, instance.Name, "its model is unavailable"));
                continue;
            }
            var corners = Corners(box.Min, box.Max).Select(corner => ToWorld(corner, instance.Position, instance.Rotation, instance.Scale)).ToArray();
            var (framed, missing) = Frame(camera, corners);
            if (framed is null)
            {
                omitted.Add(new SceneBlockingOmissionSummary(instance.Id, instance.Name, missing!));
                continue;
            }
            var isPerson = placeholder?.Shape == "Person";
            // A custom pose is told as the preset it is closest to and the limbs that differ.
            var custom = isPerson && placeholder!.Joints is { } joints ? PersonPose.Describe(joints) : default((string Preset, string[] Changed)?);
            var cast = SceneService.CastColumns(placeholder);
            objects.Add(new SceneBlockingObjectSummary(
                instance.Id, instance.Name, placeholder?.Shape ?? "Model",
                Round(framed.CentreAcross), Round(framed.CentreDown), Round(framed.Width), Round(framed.Height),
                [.. framed.Cropped],
                Pose: isPerson ? custom?.Preset ?? KnownPose(placeholder!.Pose) : null,
                Facing: isPerson ? FacingFor(camera, Vector.From(instance.Position), instance.Rotation) : null,
                FullBody: isPerson ? framed.Cropped.Count == 0 : null,
                IdentityMode: cast.IdentityMode,
                CharacterReferenceId: cast.CharacterReferenceId,
                WardrobeReferenceId: cast.WardrobeReferenceId,
                CardRole: placeholder?.Shape == "Card" ? cast.CardRole ?? SceneService.PlateCard : null,
                MovesDuringShot: instance.Clip is not null || instance.Motion is not null,
                PoseChanges: custom is { Changed.Length: > 0 } posed ? posed.Changed : null,
                PlacedAt: instance.Motion is not null || travelled is not null ? Round(binding.StillTime) : null));
        }

        var authorityNames = await db.References.AsNoTracking()
            .ToDictionaryAsync(x => x.Id, x => x.Name, StringComparer.Ordinal, cancellationToken);
        return RepositoryResult<SceneBlockingContractSummary>.Ok(new SceneBlockingContractSummary(
            binding.Id, binding.SceneId, binding.SceneName, binding.SceneVersion, binding.ShotCode, binding.SnapshotHash,
            [.. objects], [.. omitted], [.. grounds], BuildContract(objects, grounds, authorityNames)));
    }

    /// <summary>
    /// An object as a still at <paramref name="time"/> shows it. One turning on
    /// a pivot is placed where its motion has it then, holding its end pose
    /// once the motion is over, exactly as the viewport draws it. A still frozen
    /// before a hinge was the object's own names no motion version, and is read
    /// under the rules it was drawn with. Anything else is returned as saved.
    /// </summary>
    internal static SceneInstanceSummary AtTime(SceneInstanceSummary instance, double time)
    {
        if (instance.Motion is not { } motion) return instance;
        var sampled = RigidMotionSampler.Sample(
            new RigidMotionSampler.Motion(motion.Pivot, motion.Axis, motion.FromRadians, motion.ToRadians, motion.Seconds, motion.PingPong,
                motion.MotionVersion ?? RigidMotionSampler.LegacyVersion),
            instance.Position, instance.Rotation, instance.Scale, Math.Clamp(time, 0, motion.Seconds));
        return sampled.Ok ? instance with { Position = sampled.Position, Rotation = sampled.Rotation } : instance;
    }

    /// <summary>
    /// Where a character advancing under scene motion stands at <paramref name="time"/>:
    /// its saved place plus the ground its clip has covered by then, exactly as the
    /// viewport and the capture place it. A clip played in place never leaves its
    /// mark, and a binding saved before scene motion keeps its travel inside the
    /// pose, so both stay at their saved placement, as before. Null when the clip
    /// or the model cannot be read, which leaves the saved placement too.
    /// </summary>
    private async Task<double[]?> TravelledAsync(SceneInstanceSummary instance, double time, CancellationToken cancellationToken)
    {
        if (instance.Clip is not { } clip || instance.AssetId is not { } assetId) return null;
        if ((clip.MotionVersion ?? SceneMotion.LegacyVersion) < SceneMotion.CurrentVersion) return null;
        if (clip.RootMotion != nameof(ClipRootMotion.Offset)) return null;
        var source = await assets.RigAndClipsAsync(clip.ClipAssetId, cancellationToken);
        var target = await assets.RigAndClipsAsync(assetId, cancellationToken);
        var played = source?.Clips.FirstOrDefault(candidate => candidate.Name == clip.ClipName);
        if (played is null || target is null) return null;
        var evaluated = SceneMotion.Evaluate(
            target.Value.Rig, played,
            new SceneMotion.Binding(clip.Start, clip.End > clip.Start ? clip.End : played.Duration, clip.Speed, clip.Loop, true, clip.MotionVersion ?? SceneMotion.CurrentVersion),
            instance.Position, instance.Rotation, instance.Scale, Math.Max(0, time), SceneMotion.Mode.Scene);
        return evaluated.Ok ? evaluated.ObjectPosition : null;
    }

    /// <summary>A stand-in's own box, around its origin, the way the viewport draws its shape.</summary>
    internal static (Vector Min, Vector Max) LocalBox(ScenePlaceholderSummary placeholder)
    {
        var (width, height, depth) = (placeholder.Size[0], placeholder.Size[1], placeholder.Size[2]);
        switch (placeholder.Shape)
        {
            case "Person":
                var e = placeholder.Joints is { } joints ? PersonPose.Extents(placeholder.Pose, joints) : PersonExtents[KnownPose(placeholder.Pose)];
                return (new Vector(e[0], e[1], e[2]) * height, new Vector(e[3], e[4], e[5]) * height);
            case "Card":
                return (new Vector(-width / 2, -height / 2, 0), new Vector(width / 2, height / 2, 0));
            case "Sphere":
                var radius = Math.Max(width, Math.Max(height, depth)) / 2;
                return (new Vector(-radius, -radius, -radius), new Vector(radius, radius, radius));
            case "Cylinder":
                return (new Vector(-width / 2, -height / 2, -width / 2), new Vector(width / 2, height / 2, width / 2));
            default:
                return (new Vector(-width / 2, -height / 2, -depth / 2), new Vector(width / 2, height / 2, depth / 2));
        }
    }

    private static string KnownPose(string? pose) => pose is not null && PersonExtents.ContainsKey(pose) ? pose : "Neutral";

    private static double Round(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The contract text, in the Sketch contract's shape and with its identity
    /// and clothing wording, adjusted for a rendered 3D blockout. The same
    /// objects and names always give the same text.
    /// </summary>
    internal static string BuildContract(IReadOnlyList<SceneBlockingObjectSummary> objects, IReadOnlyList<string> grounds, IReadOnlyDictionary<string, string> authorityNames)
    {
        if (objects.Count == 0) return string.Empty;
        string? Name(string? id) => id is not null && authorityNames.TryGetValue(id, out var name) ? name : null;
        var lines = new StringBuilder();
        lines.Append("BLOCKING OBJECT CONTRACT:\n");
        lines.Append("- The attached composition is a 3D blocking render of this shot. Its mannequins, blocks, and cards stand in for position, scale, pose, and camera only; do not keep their colours, surfaces, or plain shapes.");
        if (objects.Any(item => item.Kind == "Card" && item.CardRole != SceneService.ReplaceCard))
            lines.Append(" The one exception is a card kept below as the background plate: keep its picture.");
        lines.Append(" Convert every object into one coherent cinematic scene.\n");
        lines.Append("- Render exactly one subject or prop for every object below. Do not omit, merge, duplicate, collage, ghost, or turn a stand-in into a floating portrait.\n");
        lines.Append("- Preserve each object's position, relative scale, facing, pose, and full-body requirement. Empty space in the plan is intentional.");
        for (var index = 0; index < objects.Count; index++)
        {
            var item = objects[index];
            var number = index + 1;
            var placement = Placement(item);
            var moving = !item.MovesDuringShot ? string.Empty
                : item.PlacedAt is { } at ? string.Create(CultureInfo.InvariantCulture, $" It moves during the shot; this is where it is at {at:0.##} s, the moment the composition shows.")
                : " It moves during the shot and this is its saved placement; where the composition shows it elsewhere, follow the composition.";
            lines.Append('\n');
            lines.Append(item.Kind switch
            {
                "Person" => $"- Human {number} '{item.Name}': {placement}; {PoseWords(item)};{FacingPhrase(item.Pose, item.Facing)} " +
                    $"{BlockingCast.IdentityDirection(item.IdentityMode, Name(item.CharacterReferenceId))}; " +
                    $"{BlockingCast.ClothingDirection(Name(item.WardrobeReferenceId))}; " +
                    (item.FullBody == true
                        ? "REQUIRED: keep the entire figure visible from head to toe with no cropped limbs"
                        : "the figure is cropped by the frame only as the composition shows") +
                    $". Match the mannequin's silhouette and limb directions in the composition.{moving}",
                "Card" when item.CardRole == SceneService.ReplaceCard =>
                    $"- Card {number} '{item.Name}': {placement}. The flat picture stands in for a subject: render that subject here, at this placement and scale, as part of the scene rather than as a flat picture.{moving}",
                "Card" => $"- Card {number} '{item.Name}': {placement}. This picture is the background plate: keep what it shows, where it shows it.{moving}",
                "Model" => $"- Object {number}, library model '{item.Name}': {placement}. Preserve this object's placement, scale, and orientation.{moving}",
                _ => $"- Object {number}, {item.Kind} '{item.Name}': {placement}. Preserve this object's placement, scale, and orientation.{moving}",
            });
        }
        if (grounds.Count > 0)
            lines.Append(CultureInfo.InvariantCulture, $"\n- The floor stand-ins ({string.Join(", ", grounds.Select(name => $"'{name}'"))}) mark the ground; keep its level and perspective.");
        return lines.ToString();
    }

    private static string Placement(SceneBlockingObjectSummary item)
    {
        static string Percent(double value) => Math.Round(value * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
        var text = $"centered at {Percent(item.CentreAcross)}% across and {Percent(item.CentreDown)}% down; occupies about {Percent(item.Width)}% of frame width by {Percent(item.Height)}% of frame height";
        var edges = item.Cropped.Where(edge => edge != "camera").ToArray();
        if (edges.Length > 0) text += $"; cut off by the {string.Join(" and ", edges)} frame {(edges.Length == 1 ? "edge" : "edges")}";
        if (item.Cropped.Contains("camera")) text += "; partly behind the camera";
        return text;
    }

    /// <summary>A preset by name; a custom pose as the preset it is closest to and the limbs that differ.</summary>
    internal static string PoseWords(SceneBlockingObjectSummary item) => item.PoseChanges is { Length: > 0 } changed
        ? $"a custom pose close to {item.Pose!.ToLowerInvariant()}, with the {JoinWords(changed)} moved"
        : $"{item.Pose!.ToLowerInvariant()} pose";

    private static string JoinWords(string[] words) =>
        words.Length == 1 ? words[0] : $"{string.Join(", ", words[..^1])} and {words[^1]}";

    private static string FacingPhrase(string? pose, string? facing) => facing switch
    {
        null => string.Empty,
        // The prone figure lies face down with its head where a standing
        // figure would face, so its facing is where its head points.
        _ when pose == "Prone" => facing switch
        {
            "Front" => " lying face down with its head toward the camera;",
            "Back" => " lying face down with its head away from the camera;",
            _ => $" lying face down with its head toward frame {facing[(facing.LastIndexOf(' ') + 1)..]};",
        },
        "Front" => " facing front (toward the camera);",
        "Back" => " facing back (away from the camera);",
        _ when facing.StartsWith("Profile", StringComparison.Ordinal) => $" facing {facing.ToLowerInvariant()} (looking toward frame {facing[8..]});",
        _ => $" facing {facing.ToLowerInvariant()} (turned toward frame {facing[14..]});",
    };
}
