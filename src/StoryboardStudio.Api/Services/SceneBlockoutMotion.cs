using System.Text.Json;
using StoryboardStudio.Core;
using static StoryboardStudio.Api.Services.SceneFraming;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// What happens between two scene stills of the same scene, in plain words:
/// which subjects move, from where to where in frame, and what the camera
/// does. It is worked out from the two stills' frozen snapshots and blocking
/// contracts, never from the scene as it is now, and working it out saves
/// nothing. A subject that stands still in the scene is not said to move, even
/// when the camera carries it across the frame: the camera words cover that.
/// </summary>
internal static class SceneBlockoutMotion
{
    /// <summary>One still as the brief reads it: its contract, its frozen scene, and its camera.</summary>
    internal sealed record Still(SceneBlockingContractSummary Contract, SceneSummary Scene, SceneCameraSummary Camera);

    /// <summary>
    /// A still as the brief reads it. Two stills of one saved scene differ only
    /// in time, so an object turning on a pivot is compared where each still
    /// shows it, not where it was saved.
    /// </summary>
    internal static Still At(SceneBlockingContractSummary contract, SceneSummary scene, SceneCameraSummary camera, double time)
        => new(contract, scene with { Instances = [.. scene.Instances.Select(item => SceneBlockingService.AtTime(item, time))] }, camera);

    internal const string Opening = "One continuous take from the start frame to the end frame.";
    internal const string Keep = "Keep every person's identity and clothing, the place, and the light the same throughout.";
    internal const string NothingMoves = "Nothing moves between the two frames: the camera holds still and every subject stays where it is. Keep it a held shot, with only small, natural movement.";

    // How far something must change before the brief mentions it.
    private const double FrameShift = 0.08;
    private const double SizeRatio = 1.2;
    private const double PlaceShift = 0.02;
    private const double TurnDegrees = 2;

    internal static string Brief(Still start, Still end)
    {
        var startScene = start.Scene.Instances.ToDictionary(item => item.Id);
        var endScene = end.Scene.Instances.ToDictionary(item => item.Id);
        var endFramed = end.Contract.Objects.ToDictionary(item => item.InstanceId);
        var startFramed = start.Contract.Objects.Select(item => item.InstanceId).ToHashSet();

        var sentences = new List<string>();
        var anyStill = false;
        foreach (var item in start.Contract.Objects)
        {
            if (!endFramed.TryGetValue(item.InstanceId, out var later))
            {
                sentences.Add($"{item.Name} is out of frame by the end.");
                continue;
            }
            var moved = Moved(startScene.GetValueOrDefault(item.InstanceId), endScene.GetValueOrDefault(item.InstanceId));
            var words = moved ? SubjectWords(item, later) : [];
            if (words.Count == 0) anyStill = true;
            else sentences.Add($"{item.Name} {Join(words)}.");
        }
        foreach (var item in end.Contract.Objects.Where(item => !startFramed.Contains(item.InstanceId)))
            sentences.Add($"{item.Name} comes into frame and ends in the {Third(item.CentreAcross)}.");

        var camera = CameraWords(start.Camera, end.Camera);
        if (sentences.Count == 0 && camera.Count == 0) return NothingMoves;
        sentences.Add(camera.Count == 0 ? "The camera holds still." : $"The camera {Join(camera)}.");
        if (anyStill) sentences.Add("Everything else stays where it is.");
        return string.Join(' ', [Opening, .. sentences, Keep]);
    }

    /// <summary>What a subject that moved in the scene does in frame, in the order a viewer notices it.</summary>
    internal static List<string> SubjectWords(SceneBlockingObjectSummary from, SceneBlockingObjectSummary to)
    {
        var words = new List<string>();
        var across = to.CentreAcross - from.CentreAcross;
        if (Math.Abs(across) >= FrameShift)
        {
            var direction = across > 0 ? "right" : "left";
            var (was, now) = (Third(from.CentreAcross), Third(to.CentreAcross));
            words.Add(was == now
                ? $"moves {direction} within the {now}"
                : $"moves {direction} across the frame, from the {was} to the {now}");
        }
        var down = to.CentreDown - from.CentreDown;
        if (Math.Abs(down) >= FrameShift) words.Add(down > 0 ? "moves down the frame" : "moves up the frame");
        if (from.Height > 0 && to.Height > 0)
        {
            var ratio = to.Height / from.Height;
            if (ratio >= SizeRatio) words.Add("comes closer to camera");
            else if (ratio <= 1 / SizeRatio) words.Add("moves away from camera");
        }
        var (posedFrom, posedTo) = (PoseWords(from), PoseWords(to));
        if (posedFrom is not null && posedTo is not null && posedFrom != posedTo) words.Add($"goes from {posedFrom} to {posedTo}");
        if (from.Facing is not null && to.Facing is not null && from.Facing != to.Facing)
            words.Add($"turns from facing {from.Facing.ToLowerInvariant()} to facing {to.Facing.ToLowerInvariant()}");
        return words;
    }

    /// <summary>What the camera does between two stills. Empty when it holds still.</summary>
    internal static List<string> CameraWords(SceneCameraSummary from, SceneCameraSummary to)
    {
        var words = new List<string>();
        // Axes and position only: the frame's shape does not change them.
        var (a, b) = (CameraFor(from, 1), CameraFor(to, 1));
        var reach = Math.Max(0.02, 0.03 * Math.Max(from.Distance, 0.5));
        var move = b.Position - a.Position;
        var targetMoved = (Vector.From(to.Target) - Vector.From(from.Target)).Length > reach;
        var (turn, tilt) = (Heading(b) - Heading(a), Elevation(b) - Elevation(a));
        turn = turn > 180 ? turn - 360 : turn < -180 ? turn + 360 : turn;

        if (move.Length > reach && !targetMoved)
        {
            // Moving around a fixed point it keeps looking at.
            var yaw = (to.Yaw - from.Yaw) * 180 / Math.PI;
            yaw = Math.IEEERemainder(yaw, 360);
            if (Math.Abs(yaw) >= TurnDegrees) words.Add($"arcs {(yaw > 0 ? "right" : "left")} around its subject");
            var pitch = (to.Pitch - from.Pitch) * 180 / Math.PI;
            if (Math.Abs(pitch) >= TurnDegrees) words.Add(pitch > 0 ? "cranes up, looking down more steeply" : "cranes down, looking up more");
            if (Math.Abs(to.Distance - from.Distance) > reach) words.Add(to.Distance < from.Distance ? "pushes in" : "pulls back");
        }
        else if (move.Length > reach)
        {
            var (right, up, forward) = (move.Dot(a.Right), move.Dot(a.Up), -move.Dot(a.Back));
            if (Math.Abs(right) > reach) words.Add(right > 0 ? "trucks right" : "trucks left");
            if (Math.Abs(up) > reach) words.Add(up > 0 ? "booms up" : "booms down");
            if (Math.Abs(forward) > reach) words.Add(forward > 0 ? "pushes in" : "pulls back");
            if (Math.Abs(turn) >= TurnDegrees) words.Add(turn > 0 ? "pans right" : "pans left");
            if (Math.Abs(tilt) >= TurnDegrees) words.Add(tilt > 0 ? "tilts up" : "tilts down");
        }
        else
        {
            if (Math.Abs(turn) >= TurnDegrees) words.Add(turn > 0 ? "pans right" : "pans left");
            if (Math.Abs(tilt) >= TurnDegrees) words.Add(tilt > 0 ? "tilts up" : "tilts down");
        }
        var zoom = to.FieldOfView - from.FieldOfView;
        if (Math.Abs(zoom) >= 1) words.Add(zoom < 0 ? "zooms in" : "zooms out");
        return words;
    }

    /// <summary>Whether a subject was moved, turned, resized, or reposed in the scene between the two stills.</summary>
    internal static bool Moved(SceneInstanceSummary? from, SceneInstanceSummary? to)
    {
        if (from is null || to is null) return true;
        if ((Vector.From(to.Position) - Vector.From(from.Position)).Length > PlaceShift) return true;
        for (var axis = 0; axis < 3; axis++)
        {
            var turned = Math.IEEERemainder(to.Rotation[axis] - from.Rotation[axis], 2 * Math.PI) * 180 / Math.PI;
            if (Math.Abs(turned) >= TurnDegrees) return true;
            if (Math.Abs(to.Scale[axis] - from.Scale[axis]) > 0.01 * Math.Max(1, Math.Abs(from.Scale[axis]))) return true;
        }
        return JsonSerializer.Serialize(from.Placeholder) != JsonSerializer.Serialize(to.Placeholder);
    }

    private static string? PoseWords(SceneBlockingObjectSummary item) => item.Pose is null
        ? null
        : item.PoseChanges is { Length: > 0 } changes
            ? $"a custom pose close to {item.Pose.ToLowerInvariant()}, with the {Join([.. changes])} moved"
            : item.Pose.ToLowerInvariant();

    private static string Third(double across) => across < 1.0 / 3 ? "left third" : across <= 2.0 / 3 ? "centre" : "right third";

    // Degrees the camera looks to the right of straight down -Z, and above the horizon.
    private static double Heading(Camera camera) => Math.Atan2(-camera.Back.X, camera.Back.Z) * 180 / Math.PI;
    private static double Elevation(Camera camera) => Math.Asin(Math.Clamp(-camera.Back.Y, -1, 1)) * 180 / Math.PI;

    private static string Join(List<string> words) => words.Count switch
    {
        1 => words[0],
        // A first phrase with its own comma needs one before the "and".
        2 => words[0].Contains(',') ? $"{words[0]}, and {words[1]}" : $"{words[0]} and {words[1]}",
        _ => $"{string.Join(", ", words.Take(words.Count - 1))}, and {words[^1]}",
    };
}
