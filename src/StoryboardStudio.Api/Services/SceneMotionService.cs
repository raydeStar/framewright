using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Where scene objects sit at one exact time.
///
/// This is the answer a browser's playback is checked against: it is calculated
/// from the stored files every time, stores nothing, and draws nothing, so
/// scrubbing to a known time has one correct result rather than whatever a
/// renderer happened to accumulate. A clip's movement of the root reaches the
/// scene exactly once, under the rules its binding was saved with
/// (<see cref="SceneMotion"/>).
///
/// One object's sample is strict: a time past a clip that does not loop is
/// refused, as it always was. The scene's evaluation answers every object at
/// once and holds an ended clip's last pose and place, which is what the
/// viewport draws and what a still or a take captures.
/// </summary>
public sealed class SceneMotionService(Persistence.StudioDbContext db, AssetStore assets)
{
    public async Task<RepositoryResult<SceneMotionSampleSummary>> SampleAsync(
        Guid sceneId, Guid instanceId, double time, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<SceneMotionSampleSummary>.NotFound();
        var instance = await db.SceneInstances.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == instanceId && x.SceneId == sceneId, cancellationToken);
        if (instance is null) return RepositoryResult<SceneMotionSampleSummary>.NotFound();
        return await SampleAsync(sceneId, instance, time, SceneMotion.Mode.Strict, cancellationToken);
    }

    /// <summary>Every object in a scene at one scene time, with an ended clip holding its end.</summary>
    public async Task<RepositoryResult<SceneMotionEvaluationSummary>> EvaluateAsync(
        Guid sceneId, double time, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<SceneMotionEvaluationSummary>.NotFound();
        if (!double.IsFinite(time) || time < 0)
            return RepositoryResult<SceneMotionEvaluationSummary>.Invalid("A sample time must be zero or more.");
        var instances = await db.SceneInstances.AsNoTracking()
            .Where(x => x.SceneId == sceneId).OrderBy(x => x.SortOrder).ToListAsync(cancellationToken);

        var samples = new List<SceneMotionSampleSummary>(instances.Count);
        foreach (var instance in instances)
        {
            var sampled = await SampleAsync(sceneId, instance, time, SceneMotion.Mode.Scene, cancellationToken);
            if (sampled.Value is not { } sample)
                return sampled.Kind == RepositoryResultKind.Unavailable
                    ? RepositoryResult<SceneMotionEvaluationSummary>.Unavailable($"{instance.Name}: {sampled.Error}")
                    : RepositoryResult<SceneMotionEvaluationSummary>.Invalid($"{instance.Name}: {sampled.Error}");
            samples.Add(sample);
        }
        return RepositoryResult<SceneMotionEvaluationSummary>.Ok(
            new SceneMotionEvaluationSummary(sceneId, scene.Version, Math.Round(time, 4), [.. samples]));
    }

    private async Task<RepositoryResult<SceneMotionSampleSummary>> SampleAsync(
        Guid sceneId, Persistence.SceneInstanceRecord instance, double time, SceneMotion.Mode mode, CancellationToken cancellationToken)
    {
        double[] position = [instance.PositionX, instance.PositionY, instance.PositionZ];
        double[] rotation = [instance.RotationX, instance.RotationY, instance.RotationZ];
        double[] scale = [instance.ScaleX, instance.ScaleY, instance.ScaleZ];

        if (instance.MotionAxis is { } axis)
        {
            var motion = new RigidMotionSampler.Motion(
                [instance.MotionPivotX, instance.MotionPivotY, instance.MotionPivotZ],
                axis, instance.MotionFrom, instance.MotionTo, instance.MotionSeconds, instance.MotionPingPong, instance.MotionVersion);
            // The scene holds a finished turn at its end pose, as the viewport draws it.
            var at = mode == SceneMotion.Mode.Scene && double.IsFinite(time) && time >= 0 ? Math.Min(time, instance.MotionSeconds) : time;
            var swung = RigidMotionSampler.Sample(motion, position, rotation, scale, at);
            if (!swung.Ok) return RepositoryResult<SceneMotionSampleSummary>.Invalid(swung.Error!);
            return RepositoryResult<SceneMotionSampleSummary>.Ok(new SceneMotionSampleSummary(
                sceneId, instance.Id, instance.Name, Math.Round(time, 4), "RigidPart",
                [], [0, 0, 0], nameof(ClipRootMotion.Hold),
                swung.Position, swung.Rotation, swung.Angle, Scale: scale));
        }

        if (instance.ClipAssetId is not { } clipAssetId || instance.ClipName is not { } clipName)
        {
            // A static prop is not an error: it simply sits where it was put,
            // at every time anyone asks about.
            if (!double.IsFinite(time) || time < 0)
                return RepositoryResult<SceneMotionSampleSummary>.Invalid("A sample time must be zero or more.");
            return RepositoryResult<SceneMotionSampleSummary>.Ok(new SceneMotionSampleSummary(
                sceneId, instance.Id, instance.Name, Math.Round(time, 4), "Static",
                [], [0, 0, 0], nameof(ClipRootMotion.Hold), position, rotation, 0, Scale: scale));
        }

        var clipSource = await assets.RigAndClipsAsync(clipAssetId, cancellationToken);
        if (clipSource is null) return RepositoryResult<SceneMotionSampleSummary>.Unavailable("The clip this object plays could not be read.");
        var clip = clipSource.Value.Clips.FirstOrDefault(candidate => candidate.Name == clipName);
        if (clip is null) return RepositoryResult<SceneMotionSampleSummary>.Invalid($"That clip no longer has an animation called {clipName}.");

        if (instance.AssetId is not { } assetId) return RepositoryResult<SceneMotionSampleSummary>.Invalid("This object has no model to animate.");
        var target = await assets.RigAndClipsAsync(assetId, cancellationToken);
        if (target is null) return RepositoryResult<SceneMotionSampleSummary>.Unavailable("This object's model could not be read.");

        // Playback time runs inside the trim at this object's own speed, so two
        // objects sharing one clip are at different places in it.
        var rootMotion = instance.ClipRootMotion == nameof(ClipRootMotion.Offset) ? ClipRootMotion.Offset : ClipRootMotion.Hold;
        var start = instance.ClipStart;
        var end = instance.ClipEnd > instance.ClipStart ? instance.ClipEnd : clip.Duration;
        var evaluated = SceneMotion.Evaluate(
            target.Value.Rig, clip,
            new SceneMotion.Binding(start, end, instance.ClipSpeed, instance.ClipLoop, rootMotion == ClipRootMotion.Offset, instance.ClipMotionVersion),
            position, rotation, scale, time, mode);
        if (!evaluated.Ok) return RepositoryResult<SceneMotionSampleSummary>.Invalid(evaluated.Error!);

        return RepositoryResult<SceneMotionSampleSummary>.Ok(new SceneMotionSampleSummary(
            sceneId, instance.Id, instance.Name, Math.Round(time, 4), "Character",
            [.. evaluated.Joints.Select((joint, index) => new RigJointPlacementSummary(
                joint.Bone, joint.Parent, joint.Position, joint.RestPosition, evaluated.WorldJoints[index]))],
            evaluated.RootOffset, rootMotion.ToString(),
            evaluated.ObjectPosition, rotation, 0,
            Scale: scale,
            ClipTime: Math.Round(evaluated.Clock.ClipTime, 6),
            Cycle: evaluated.Clock.Cycle,
            Phase: evaluated.Clock.Phase,
            MotionVersion: instance.ClipMotionVersion));
    }
}
