using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// Small editable scenes made of distinct instances of exact model revisions.
///
/// A scene saves as one unit against the version it was read at, so a save
/// built on a stale view is refused rather than quietly erasing newer work.
/// Instances are pinned to a revision, never to "whatever the library calls
/// this now": renaming a model in the library moves nothing, and removing an
/// instance removes the placement, not the asset.
/// </summary>
public sealed class SceneService(StudioDbContext db, AssetStore assets, IProjectScope projectScope, TimeProvider timeProvider)
{
    private const int MaxInstances = 200;
    /// <summary>Stand-in geometry the viewport can draw without loading anything.</summary>
    internal static readonly string[] SupportedShapes = ["Box", "Cylinder", "Sphere", "Plane", "Person", "Card"];
    /// <summary>
    /// The poses a Person stand-in can hold. The names match the Sketch blocking
    /// kit's, so a pose means the same thing in 2D and 3D. A Person saved with
    /// no pose stands in Neutral.
    /// </summary>
    internal static readonly string[] SupportedPoses = ["Neutral", "Walking", "Running", "Seated", "Kneeling", "Pointing", "Reaching", "Conversation", "Prone"];
    private const double MaxDistanceFromOrigin = 10_000;

    public async Task<IReadOnlyList<SceneListItem>> ListAsync(CancellationToken cancellationToken)
    {
        // SQLite cannot order DateTimeOffset, so materialize the project's
        // local scene set before choosing the 200 most recently changed rows.
        // Taking first made the selected subset arbitrary and also raised EF's
        // row-limit-without-ordering warning on every scene-workspace load.
        var scenes = await db.Scenes.AsNoTracking().ToArrayAsync(cancellationToken);
        var counts = await db.SceneInstances.AsNoTracking()
            .GroupBy(x => x.SceneId)
            .Select(group => new { SceneId = group.Key, Count = group.Count() })
            .ToArrayAsync(cancellationToken);
        // SQLite cannot order DateTimeOffset, so the bounded set is ordered here.
        return [.. scenes
            .OrderByDescending(scene => scene.UpdatedAt)
            .ThenByDescending(scene => scene.Id)
            .Take(200)
            .Select(scene => new SceneListItem(
                scene.Id, scene.Name, scene.Version,
                counts.FirstOrDefault(count => count.SceneId == scene.Id)?.Count ?? 0,
                scene.UpdatedAt))];
    }

    public async Task<RepositoryResult<SceneSummary>> GetAsync(Guid sceneId, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        return scene is null
            ? RepositoryResult<SceneSummary>.NotFound()
            : RepositoryResult<SceneSummary>.Ok(await DescribeAsync(scene, cancellationToken));
    }

    public async Task<RepositoryResult<SceneSummary>> CreateAsync(CreateSceneRequest request, CancellationToken cancellationToken)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length is 0 or > 120) return RepositoryResult<SceneSummary>.Invalid("A scene name must be 1 to 120 characters.");
        if (await db.Scenes.CountAsync(cancellationToken) >= 200)
            return RepositoryResult<SceneSummary>.Invalid("This project already holds the supported number of scenes.");

        var now = timeProvider.GetUtcNow();
        var scene = new SceneRecord
        {
            Id = Guid.NewGuid(), ProjectId = projectScope.ProjectId, Name = name, Version = 1,
            CameraYaw = 0.9, CameraPitch = 0.42, CameraDistance = 6,
            CameraTargetX = 0, CameraTargetY = 0.5, CameraTargetZ = 0, CameraFieldOfView = 38,
            KeyLightIntensity = 2.2, KeyLightYaw = 0.8, KeyLightPitch = 0.9, AmbientLightIntensity = 1.4,
            CreatedAt = now, UpdatedAt = now,
        };
        db.Scenes.Add(scene);
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "SceneCreated", TargetType = "Scene", TargetId = scene.Id.ToString(),
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new { scene.Name }), CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        return RepositoryResult<SceneSummary>.Ok(await DescribeAsync(scene, cancellationToken));
    }

    /// <summary>
    /// Saves the whole scene atomically against the version it was read at.
    /// Everything is validated before anything is written, so a rejected save
    /// leaves the stored scene exactly as it was.
    /// </summary>
    public async Task<RepositoryResult<SceneSummary>> SaveAsync(Guid sceneId, SaveSceneRequest request, CancellationToken cancellationToken)
    {
        var scene = await db.Scenes.SingleOrDefaultAsync(x => x.Id == sceneId, cancellationToken);
        if (scene is null) return RepositoryResult<SceneSummary>.NotFound();
        if (scene.Version != request.ExpectedVersion)
            return RepositoryResult<SceneSummary>.Conflict($"This scene is now version {scene.Version}. Reopen it before saving, so newer work is not overwritten.");

        var name = (request.Name ?? "").Trim();
        if (name.Length is 0 or > 120) return RepositoryResult<SceneSummary>.Invalid("A scene name must be 1 to 120 characters.");

        var instances = request.Instances ?? [];
        if (instances.Length > MaxInstances)
            return RepositoryResult<SceneSummary>.Invalid($"A scene supports up to {MaxInstances} instances in this build.");
        if (instances.Select(x => x.Id).Distinct().Count() != instances.Length)
            return RepositoryResult<SceneSummary>.Invalid("Each instance needs its own identifier.");

        if (Validate(request.Camera, request.Environment) is { } environmentError)
            return RepositoryResult<SceneSummary>.Invalid(environmentError);

        foreach (var instance in instances)
        {
            if ((instance.Name ?? "").Trim().Length is 0 or > 120)
                return RepositoryResult<SceneSummary>.Invalid("Each instance needs a name of 1 to 120 characters.");
            if (Validate(instance) is { } instanceError) return RepositoryResult<SceneSummary>.Invalid(instanceError);
        }

        // Every modelled instance must point at a model revision this project
        // really holds, so a scene can never cite another project's asset or a
        // picture. Placeholders point at no asset at all.
        var assetIds = instances.Where(x => x.AssetId is not null).Select(x => x.AssetId!.Value).Distinct().ToArray();
        var models = await db.Assets.AsNoTracking()
            .Where(x => assetIds.Contains(x.Id) && x.Kind == nameof(AssetKind.Model))
            .Select(x => x.Id).ToArrayAsync(cancellationToken);
        if (models.Length != assetIds.Length)
            return RepositoryResult<SceneSummary>.Invalid("Every modelled scene instance must reference a model in this project.");

        // A card shows a picture this project holds, never another project's
        // and never a model or a video.
        var cardImageIds = instances.Where(x => x.Placeholder?.ImageAssetId is not null)
            .Select(x => x.Placeholder!.ImageAssetId!.Value).Distinct().ToArray();
        var images = await db.Assets.AsNoTracking()
            .Where(x => cardImageIds.Contains(x.Id) && x.Kind == nameof(AssetKind.Image))
            .Select(x => x.Id).ToArrayAsync(cancellationToken);
        if (images.Length != cardImageIds.Length)
            return RepositoryResult<SceneSummary>.Invalid("Every image card must show an image in this project.");

        // A cast person names authorities this project holds, the same check a
        // Sketch blocker's cast gets. References are project-scoped, so another
        // project's character is as unknown here as an invented id.
        var castReferenceIds = instances
            .Select(x => CastColumns(x.Placeholder))
            .SelectMany(cast => new[] { cast.CharacterReferenceId, cast.WardrobeReferenceId })
            .Where(id => id is not null).Select(id => id!)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (castReferenceIds.Length > 0)
        {
            var known = await db.References.AsNoTracking()
                .Where(x => castReferenceIds.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(cancellationToken);
            var missing = castReferenceIds.Except(known, StringComparer.Ordinal).ToArray();
            if (missing.Length > 0)
                return RepositoryResult<SceneSummary>.Invalid(
                    $"A cast stand-in names an authority this project does not hold: {string.Join(", ", missing)}. Choose the character or appearance again.");
        }

        var existing = await db.SceneInstances.Where(x => x.SceneId == scene.Id).ToListAsync(cancellationToken);

        // A clip binding is checked against the clip's own file and against the
        // rig it would drive, before any of it is written. A mismatched skeleton
        // or an out-of-range trim is refused here rather than at playback.
        var motionVersions = new Dictionary<SaveSceneInstanceRequest, int>(ReferenceEqualityComparer.Instance);
        foreach (var instance in instances.Where(instance => instance.Clip is not null))
        {
            // Animation readiness is judged against the compiler's skeleton
            // profiles when a clip is first bound to a model revision. Both are
            // immutable, so a binding this scene already holds keeps that verdict:
            // a studio without the compiler (another machine, an imported copy)
            // can still save the scene rather than having it stranded.
            var held = existing.FirstOrDefault(record => record.Id == instance.Id && record.AssetId == instance.AssetId
                && record.ClipAssetId == instance.Clip!.ClipAssetId && record.ClipName == instance.Clip.ClipName);
            var alreadyBound = held is not null;
            if (await ValidateClipAsync(instance, alreadyBound, cancellationToken) is { } clipError)
                return RepositoryResult<SceneSummary>.Invalid(clipError);

            // A binding keeps the scene-motion rules it was saved under, so an
            // approved scene is never quietly re-read under new ones. Moving an
            // old binding to scene motion is the artist's explicit choice, and
            // nothing new is ever bound under the legacy rules.
            var version = instance.Clip!.MotionVersion ?? held?.ClipMotionVersion ?? await NewMotionVersionAsync(instance.Clip, cancellationToken);
            if (version is not (SceneMotion.LegacyVersion or SceneMotion.CurrentVersion or SceneMotion.SharedTravelVersion))
                return RepositoryResult<SceneSummary>.Invalid("A clip's motion version must be 1, as saved before scene motion, 2 for scene motion, or 3 for shared travel.");
            if (version == SceneMotion.LegacyVersion && held?.ClipMotionVersion != SceneMotion.LegacyVersion)
                return RepositoryResult<SceneSummary>.Invalid(
                    $"{instance.Name}'s clip cannot play under the legacy motion rules: only a clip bound before scene motion keeps them.");
            motionVersions[instance] = version;
        }

        // A performance's locks reach into the scene: a locked camera, a
        // timing-locked actor's clip and an anchor-locked prop's model stay as
        // they are until the artist unlocks them in the performance.
        if (await ScenePerformanceService.SceneSaveViolationAsync(db, scene, request, existing, cancellationToken) is { } locked)
            return RepositoryResult<SceneSummary>.Invalid(locked);

        var now = timeProvider.GetUtcNow();
        var kept = new HashSet<Guid>();
        var order = 0;
        foreach (var instance in instances)
        {
            var record = existing.SingleOrDefault(x => x.Id == instance.Id);
            if (record is null)
            {
                record = new SceneInstanceRecord
                {
                    Id = instance.Id == Guid.Empty ? Guid.NewGuid() : instance.Id,
                    ProjectId = projectScope.ProjectId, SceneId = scene.Id, Name = "", CreatedAt = now,
                };
                db.SceneInstances.Add(record);
            }
            record.AssetId = instance.AssetId;
            // Exactly one of these describes the object, checked before anything
            // is written, so pinning a model clears the stand-in it replaces.
            record.PlaceholderShape = instance.Placeholder?.Shape;
            record.PlaceholderSizeX = instance.Placeholder?.Size[0] ?? 0;
            record.PlaceholderSizeY = instance.Placeholder?.Size[1] ?? 0;
            record.PlaceholderSizeZ = instance.Placeholder?.Size[2] ?? 0;
            record.PlaceholderPose = instance.Placeholder?.Shape == "Person" ? instance.Placeholder.Pose ?? "Neutral" : null;
            record.PlaceholderImageAssetId = instance.Placeholder?.Shape == "Card" ? instance.Placeholder.ImageAssetId : null;
            var cast = CastColumns(instance.Placeholder);
            record.PlaceholderIdentityMode = cast.IdentityMode;
            record.PlaceholderCharacterReferenceId = cast.CharacterReferenceId;
            record.PlaceholderWardrobeReferenceId = cast.WardrobeReferenceId;
            record.PlaceholderCardRole = cast.CardRole;
            // A custom pose is kept whole and rounded; turns that match the preset store nothing.
            record.PlaceholderJointsJson = instance.Placeholder?.Shape == "Person"
                ? PersonPose.ToJson(PersonPose.Normalize(instance.Placeholder.Pose, instance.Placeholder.Joints)) : null;
            record.Name = instance.Name.Trim();
            record.SortOrder = order++;
            record.PositionX = instance.Position[0]; record.PositionY = instance.Position[1]; record.PositionZ = instance.Position[2];
            record.RotationX = instance.Rotation[0]; record.RotationY = instance.Rotation[1]; record.RotationZ = instance.Rotation[2];
            record.ScaleX = instance.Scale[0]; record.ScaleY = instance.Scale[1]; record.ScaleZ = instance.Scale[2];
            // Playback settings live on the object, which is what lets two
            // objects share one clip and still be trimmed and scrubbed apart.
            record.ClipAssetId = instance.Clip?.ClipAssetId;
            record.ClipName = instance.Clip?.ClipName;
            record.ClipStart = instance.Clip?.Start ?? 0;
            record.ClipEnd = instance.Clip?.End ?? 0;
            record.ClipSpeed = instance.Clip?.Speed ?? 1;
            record.ClipTime = instance.Clip?.Time ?? 0;
            record.ClipLoop = instance.Clip?.Loop ?? false;
            record.ClipRootMotion = instance.Clip?.RootMotion;
            record.ClipMotionVersion = motionVersions.TryGetValue(instance, out var motionVersion) ? motionVersion : SceneMotion.CurrentVersion;
            record.MotionAxis = instance.Motion?.Axis;
            record.MotionPivotX = instance.Motion?.Pivot[0] ?? 0;
            record.MotionPivotY = instance.Motion?.Pivot[1] ?? 0;
            record.MotionPivotZ = instance.Motion?.Pivot[2] ?? 0;
            record.MotionFrom = instance.Motion?.FromRadians ?? 0;
            record.MotionTo = instance.Motion?.ToRadians ?? 0;
            record.MotionSeconds = instance.Motion?.Seconds ?? 0;
            record.MotionPingPong = instance.Motion?.PingPong ?? false;
            // A swing that names no version came from a page opened before there
            // were any, which draws every swing, new or old, by the first rules.
            record.MotionVersion = instance.Motion is null ? RigidMotionSampler.CurrentVersion
                : instance.Motion.MotionVersion ?? RigidMotionSampler.LegacyVersion;
            record.UpdatedAt = now;
            kept.Add(record.Id);
        }

        // Removing an instance removes the placement only. The library asset it
        // was pinned to is untouched.
        foreach (var removed in existing.Where(x => !kept.Contains(x.Id))) db.SceneInstances.Remove(removed);

        scene.Name = name;
        scene.CameraYaw = request.Camera.Yaw; scene.CameraPitch = request.Camera.Pitch; scene.CameraDistance = request.Camera.Distance;
        scene.CameraTargetX = request.Camera.Target[0]; scene.CameraTargetY = request.Camera.Target[1]; scene.CameraTargetZ = request.Camera.Target[2];
        scene.CameraFieldOfView = request.Camera.FieldOfView;
        scene.KeyLightIntensity = request.Environment.KeyIntensity;
        scene.KeyLightYaw = request.Environment.KeyYaw;
        scene.KeyLightPitch = request.Environment.KeyPitch;
        scene.AmbientLightIntensity = request.Environment.AmbientIntensity;
        scene.EnvironmentJson = System.Text.Json.JsonSerializer.Serialize(request.Environment);
        scene.Version += 1;
        scene.UpdatedAt = now;

        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "SceneSaved", TargetType = "Scene", TargetId = scene.Id.ToString(),
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new { scene.Version, instances = instances.Length }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return RepositoryResult<SceneSummary>.Conflict(
                "This scene changed while it was being saved. Reopen it before saving again.");
        }
        return RepositoryResult<SceneSummary>.Ok(await DescribeAsync(scene, cancellationToken));
    }

    private async Task<SceneSummary> DescribeAsync(SceneRecord scene, CancellationToken cancellationToken)
    {
        var rows = await db.SceneInstances.AsNoTracking()
            .Where(x => x.SceneId == scene.Id).OrderBy(x => x.SortOrder).Take(MaxInstances).ToArrayAsync(cancellationToken);
        var assetIds = rows.Where(x => x.AssetId is not null).Select(x => x.AssetId!.Value)
            .Concat(rows.Where(x => x.PlaceholderImageAssetId is not null).Select(x => x.PlaceholderImageAssetId!.Value))
            .Distinct().ToArray();
        var models = await db.Assets.AsNoTracking().Where(x => assetIds.Contains(x.Id)).ToArrayAsync(cancellationToken);
        var clipAssetIds = rows.Where(x => x.ClipAssetId is not null).Select(x => x.ClipAssetId!.Value).Distinct().ToArray();
        var clipNames = (await db.Assets.AsNoTracking()
            .Where(x => clipAssetIds.Contains(x.Id)).Select(x => new { x.Id, x.DisplayName }).ToArrayAsync(cancellationToken))
            .ToDictionary(x => x.Id, x => x.DisplayName);

        var instances = new List<SceneInstanceSummary>(rows.Length);
        foreach (var row in rows)
        {
            if (row.PlaceholderShape is { } shape)
            {
                // A placeholder is always drawable: it is the simple geometry
                // itself, not a stand-in for a file that could go missing.
                double[] size = [row.PlaceholderSizeX, row.PlaceholderSizeY, row.PlaceholderSizeZ];
                instances.Add(new SceneInstanceSummary(
                    row.Id, null, row.Name,
                    [row.PositionX, row.PositionY, row.PositionZ],
                    [row.RotationX, row.RotationY, row.RotationZ],
                    [row.ScaleX, row.ScaleY, row.ScaleZ],
                    "Placeholder", 1, null, true, false, size,
                    DescribePlaceholder(row, shape, size, models), row.Role, row.SourcePlanId,
                    null, DescribeMotion(row)));
                continue;
            }

            var asset = models.FirstOrDefault(x => x.Id == row.AssetId);
            // An instance survives its model becoming unavailable. It reports
            // that honestly and keeps its identity, rather than disappearing.
            var available = asset is not null && assets.StoredFileExists(asset.StoragePath);
            var dimensions = available ? await DimensionsAsync(row.AssetId!.Value, cancellationToken) : [0d, 0d, 0d];
            instances.Add(new SceneInstanceSummary(
                row.Id, row.AssetId, row.Name,
                [row.PositionX, row.PositionY, row.PositionZ],
                [row.RotationX, row.RotationY, row.RotationZ],
                [row.ScaleX, row.ScaleY, row.ScaleZ],
                asset?.DisplayName ?? "Unavailable model",
                asset?.RevisionNumber ?? 1,
                available ? $"/api/assets/{row.AssetId}/content" : null,
                available, asset?.IsArchived ?? false, dimensions,
                null, row.Role, row.SourcePlanId,
                DescribeClip(row, clipNames), DescribeMotion(row)));
        }

        return new SceneSummary(
            scene.Id, scene.Name, scene.Version,
            new SceneCameraSummary(scene.CameraYaw, scene.CameraPitch, scene.CameraDistance,
                [scene.CameraTargetX, scene.CameraTargetY, scene.CameraTargetZ], scene.CameraFieldOfView),
            scene.EnvironmentJson is { } lighting
                ? System.Text.Json.JsonSerializer.Deserialize<SceneEnvironmentSummary>(lighting)!
                : new SceneEnvironmentSummary(scene.KeyLightIntensity, scene.KeyLightYaw, scene.KeyLightPitch, scene.AmbientLightIntensity),
            [.. instances], scene.UpdatedAt);
    }

    /// <summary>
    /// A stand-in as the viewport needs it. A card names its picture by id and
    /// content hash, so a snapshot cites the exact image; the picture's URL is
    /// left out when its file is gone, and the card draws blank rather than the
    /// scene losing the object.
    /// </summary>
    private ScenePlaceholderSummary DescribePlaceholder(SceneInstanceRecord row, string shape, double[] size, AssetRecord[] assetRecords)
    {
        if (shape == "Person") return new ScenePlaceholderSummary(shape, size, row.PlaceholderPose ?? "Neutral",
            IdentityMode: row.PlaceholderIdentityMode,
            CharacterReferenceId: row.PlaceholderCharacterReferenceId,
            WardrobeReferenceId: row.PlaceholderWardrobeReferenceId,
            Joints: PersonPose.FromJson(row.PlaceholderJointsJson));
        if (shape != "Card" || row.PlaceholderImageAssetId is not { } imageId) return new ScenePlaceholderSummary(shape, size);
        var image = assetRecords.FirstOrDefault(x => x.Id == imageId);
        var present = image is not null && assets.StoredFileExists(image.StoragePath);
        return new ScenePlaceholderSummary(shape, size, null, imageId,
            present ? $"/api/assets/{imageId}/content" : null, image?.ContentHash,
            CardRole: row.PlaceholderCardRole);
    }

    /// <summary>
    /// The cast as it is stored. Only the non-default parts are kept, so an
    /// uncast person and a backdrop card store nothing and describe exactly as
    /// they did before casting existed. A character authority belongs only to
    /// an exact-character person: switching a person to another identity drops
    /// it rather than leaving a face the figure no longer carries.
    /// </summary>
    internal static (string? IdentityMode, string? CharacterReferenceId, string? WardrobeReferenceId, string? CardRole) CastColumns(
        ScenePlaceholderSummary? placeholder)
    {
        if (placeholder?.Shape == "Card")
            return (null, null, null, placeholder.CardRole == ReplaceCard ? ReplaceCard : null);
        if (placeholder?.Shape != "Person") return (null, null, null, null);
        var mode = placeholder.IdentityMode ?? BlockingCast.UniquePerson;
        var wardrobe = string.IsNullOrWhiteSpace(placeholder.WardrobeReferenceId) ? null : placeholder.WardrobeReferenceId.Trim();
        return (
            mode == BlockingCast.UniquePerson ? null : mode,
            mode == BlockingCast.ExactCharacter ? placeholder.CharacterReferenceId?.Trim() : null,
            wardrobe,
            null);
    }

    /// <summary>A card standing in for a subject the finished frame renders, rather than a backdrop it keeps.</summary>
    internal const string ReplaceCard = "Replace";
    /// <summary>The default card role: a background plate the finished frame keeps.</summary>
    internal const string PlateCard = "Plate";

    private static SceneClipBindingSummary? DescribeClip(SceneInstanceRecord row, IReadOnlyDictionary<Guid, string> clipNames)
    {
        if (row.ClipAssetId is not { } clipAssetId || row.ClipName is not { } clipName) return null;
        return new SceneClipBindingSummary(
            clipAssetId, clipName, clipNames.GetValueOrDefault(clipAssetId),
            row.ClipStart, row.ClipEnd, row.ClipSpeed, row.ClipTime, row.ClipLoop,
            row.ClipRootMotion ?? nameof(ClipRootMotion.Hold), row.ClipMotionVersion);
    }

    private static SceneRigidMotionSummary? DescribeMotion(SceneInstanceRecord row) =>
        row.MotionAxis is { } axis
            ? new SceneRigidMotionSummary(
                [row.MotionPivotX, row.MotionPivotY, row.MotionPivotZ],
                axis, row.MotionFrom, row.MotionTo, row.MotionSeconds, row.MotionPingPong, row.MotionVersion)
            : null;

    /// <summary>The rules for a binding nobody chose any for: shared travel for a clip that carries it, or it would walk off its object.</summary>
    private async Task<int> NewMotionVersionAsync(SceneClipBindingSummary binding, CancellationToken cancellationToken) =>
        (await assets.RigAndClipsAsync(binding.ClipAssetId, cancellationToken))?.Clips.FirstOrDefault(clip => clip.Name == binding.ClipName) is { SharedTravel: true }
            ? SceneMotion.SharedTravelVersion : SceneMotion.CurrentVersion;

    /// <summary>
    /// Moves a swing saved before the hinge was the object's own onto its own
    /// hinge, when a pivot exists that plays it just as before. One with no such
    /// pivot is left alone and keeps the rules it was saved under. Used once on
    /// each saved scene and on each project package made before this.
    /// </summary>
    internal static bool AdoptOwnHinge(SceneInstanceRecord row)
    {
        if (row.MotionAxis is not { } axis || row.MotionVersion != RigidMotionSampler.LegacyVersion) return false;
        if (RigidMotionSampler.OwnHinge(
                new RigidMotionSampler.Motion([row.MotionPivotX, row.MotionPivotY, row.MotionPivotZ],
                    axis, row.MotionFrom, row.MotionTo, row.MotionSeconds, row.MotionPingPong, row.MotionVersion),
                [row.PositionX, row.PositionY, row.PositionZ],
                [row.RotationX, row.RotationY, row.RotationZ],
                [row.ScaleX, row.ScaleY, row.ScaleZ]) is not { } pivot) return false;
        (row.MotionPivotX, row.MotionPivotY, row.MotionPivotZ) = (pivot[0], pivot[1], pivot[2]);
        row.MotionVersion = RigidMotionSampler.CurrentVersion;
        return true;
    }

    /// <summary>
    /// A clip may only be bound to an object whose rig it actually fits. The
    /// clip's own file is read for this, so a binding can never outlive the
    /// skeleton it was checked against. Readiness is asked only of a new
    /// binding; the bone match and trim are checked on every save.
    /// </summary>
    private async Task<string?> ValidateClipAsync(SaveSceneInstanceRequest instance, bool alreadyBound, CancellationToken cancellationToken)
    {
        var binding = instance.Clip!;
        if (instance.AssetId is not { } assetId)
            return "A clip needs a model to drive. A placeholder has no skeleton to animate.";
        if (instance.Motion is not null)
            return "An object plays a clip or turns about a pivot, not both at once.";

        var clipSource = await assets.RigAndClipsAsync(binding.ClipAssetId, cancellationToken);
        if (clipSource is null) return "That clip is not a model this project holds.";
        var clip = clipSource.Value.Clips.FirstOrDefault(candidate => candidate.Name == binding.ClipName);
        if (clip is null) return $"That clip has no animation called {binding.ClipName}.";
        if (!clip.Supported) return "That clip is not supported, so it cannot be bound. Read its findings first.";

        var target = await assets.RigAndClipsAsync(assetId, cancellationToken);
        if (target is null) return "That object's model could not be read.";
        var rig = target.Value.Rig;
        if (!rig.HasSkeleton) return "That object has no skeleton, so it cannot play a clip.";
        if (!rig.AnimationReady && !alreadyBound) return "That object's rig is not animation-ready, so it cannot play a clip.";

        // Every bone the clip moves has to exist on the rig it would drive.
        var bones = rig.Bones.Select(bone => bone.Name).ToHashSet(StringComparer.Ordinal);
        var unmatched = clip.TargetBones.Where(bone => !bones.Contains(bone)).ToArray();
        if (unmatched.Length > 0)
            return $"That clip moves bones this object's skeleton does not have, starting with {unmatched[0]}.";

        // A clip from another model is only honestly playable on the skeleton
        // it was made for. Matching bone names is not enough: a skeleton with
        // the same names and other proportions or rest turns would slide its
        // feet or bend its limbs wrongly. Retargeting is the compiler's work, so
        // a new binding needs the exact skeleton; one already held keeps its
        // verdict like readiness does.
        if (!alreadyBound && binding.ClipAssetId != assetId)
        {
            var source = clipSource.Value.Rig;
            if (source.Fingerprint is null || rig.Fingerprint is null)
                return "That clip's skeleton cannot be confirmed as this object's own, so it is not bound. Bind a clip made for this model.";
            if (!string.Equals(source.Fingerprint, rig.Fingerprint, StringComparison.Ordinal))
                return "That clip was made for a different skeleton from this object's, so it is not bound. Bind a clip made for this model, or have the compiler retarget it.";
        }

        if (!double.IsFinite(binding.Start) || !double.IsFinite(binding.End) || binding.Start < 0 || binding.End > clip.Duration)
            return $"A clip trim must lie between 0 and {clip.Duration} seconds.";
        if (binding.End <= binding.Start)
            return "A clip trim must end after it starts.";
        if (!double.IsFinite(binding.Speed) || binding.Speed is < 0.1 or > 4)
            return "Clip speed must be between 0.1 and 4.";
        if (!double.IsFinite(binding.Time) || binding.Time < binding.Start || binding.Time > binding.End)
            return "The playback position must lie inside the trimmed clip.";
        if (binding.RootMotion is not (nameof(ClipRootMotion.Hold) or nameof(ClipRootMotion.Offset)))
            return "Root motion must be Hold or Offset.";
        return null;
    }

    private async Task<double[]> DimensionsAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var profile = await assets.ModelProfileAsync(assetId, cancellationToken);
        return profile.Value?.Dimensions ?? [0d, 0d, 0d];
    }

    internal static string? Validate(SceneCameraSummary camera, SceneEnvironmentSummary environment)
    {
        if (camera.Target is not { Length: 3 } || camera.Target.Any(value => !double.IsFinite(value) || Math.Abs(value) > MaxDistanceFromOrigin))
            return "The camera target must be three finite coordinates inside the supported working volume.";
        if (!double.IsFinite(camera.Yaw) || !double.IsFinite(camera.Pitch)) return "The camera orbit must be finite.";
        if (!double.IsFinite(camera.Distance) || camera.Distance is <= 0 or > MaxDistanceFromOrigin) return "The camera distance must be greater than zero and inside the working volume.";
        if (!double.IsFinite(camera.FieldOfView) || camera.FieldOfView is < 10 or > 120) return "The camera field of view must be between 10 and 120 degrees.";
        foreach (var value in (double[])[environment.KeyIntensity, environment.AmbientIntensity])
            if (!double.IsFinite(value) || value is < 0 or > 20) return "Light intensity must be between 0 and 20.";
        if (!double.IsFinite(environment.KeyYaw) || !double.IsFinite(environment.KeyPitch)) return "The key light direction must be finite.";
        static bool Color(string? value) => value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
        if (!Color(environment.KeyColor) || !Color(environment.AmbientColor) || !Color(environment.BackgroundColor))
            return "Lighting colors must use #RRGGBB.";
        if (!double.IsFinite(environment.Exposure) || environment.Exposure is < 0.1 or > 5)
            return "Exposure must be between 0.1 and 5.";
        var lights = environment.PointLights ?? [];
        if (lights.Any(light => light is null)) return "A local light cannot be empty.";
        if (lights.Length > 12 || lights.Count(light => light.CastShadow) > 2)
            return "A scene supports twelve local lights, with shadows on at most two.";
        if (lights.Any(light => light.Id == Guid.Empty) || lights.Select(light => light.Id).Distinct().Count() != lights.Length)
            return "Each local light needs a distinct identifier.";
        foreach (var light in lights)
        {
            if ((light.Name ?? "").Trim().Length is 0 or > 80 || !Color(light.Color))
                return "Each local light needs a name and #RRGGBB color.";
            if (light.Position is not { Length: 3 } || light.Position.Any(value => !double.IsFinite(value) || Math.Abs(value) > MaxDistanceFromOrigin))
                return "Local light positions must be three finite coordinates inside the working volume.";
            if (!double.IsFinite(light.Intensity) || light.Intensity is < 0 or > 3000 || !double.IsFinite(light.Distance) || light.Distance is <= 0 or > 100)
                return "Local light intensity must be 0 to 3000 and reach greater than zero through 100 metres.";
        }
        return null;
    }

    /// <summary>
    /// Every scene object is either a model revision or a placeholder. Both at
    /// once would leave two sources of truth for what is drawn; neither would
    /// leave a transform with nothing under it.
    /// </summary>
    internal static string? ValidatePlaceholder(Guid? assetId, ScenePlaceholderSummary? placeholder)
    {
        if (assetId is not null && placeholder is not null)
            return "A scene object is either a model revision or a placeholder, not both.";
        if (assetId is null && placeholder is null)
            return "Each scene object needs either a model revision or placeholder geometry.";
        if (placeholder is null) return null;
        if (!SupportedShapes.Contains(placeholder.Shape))
            return "Placeholder geometry must be one of " + string.Join(", ", SupportedShapes) + ".";
        if (placeholder.Size is not { Length: 3 } || placeholder.Size.Any(value => !double.IsFinite(value) || value is < 0.01 or > 1000))
            return "Placeholder size must be three finite values between 0.01 and 1000 metres.";
        if (placeholder.Shape != "Person" && placeholder.Pose is not null)
            return "Only a Person stand-in has a pose.";
        if (placeholder.Shape == "Card" && placeholder.ImageAssetId is null)
            return "An image card needs the library image it shows.";
        if (placeholder.Shape != "Card" && placeholder.ImageAssetId is not null)
            return "Only an image card shows a picture.";
        if (placeholder.Pose is { } pose && !SupportedPoses.Contains(pose))
            return "A Person stand-in's pose must be one of " + string.Join(", ", SupportedPoses) + ".";
        if (placeholder.Shape != "Person" && (placeholder.IdentityMode is not null
            || placeholder.CharacterReferenceId is not null || placeholder.WardrobeReferenceId is not null))
            return "Only a Person stand-in can be cast.";
        if (placeholder.Shape == "Person" && BlockingCast.Validate("stand-in",
                placeholder.IdentityMode ?? BlockingCast.UniquePerson,
                placeholder.CharacterReferenceId, placeholder.WardrobeReferenceId) is { } castError)
            return castError;
        if (placeholder.Shape != "Card" && placeholder.CardRole is not null)
            return "Only an image card is kept as a plate or replaced.";
        if (placeholder.CardRole is { } role && role is not (PlateCard or ReplaceCard))
            return $"An image card is either {PlateCard} or {ReplaceCard}.";
        if (placeholder.Shape != "Person" && placeholder.Joints is not null)
            return "Only a Person stand-in has joints to pose.";
        if (PersonPose.Validate(placeholder.Joints) is { } jointsError) return jointsError;
        return null;
    }

    private static string? Validate(SaveSceneInstanceRequest instance)
    {
        if (ValidatePlaceholder(instance.AssetId, instance.Placeholder) is { } placeholderError) return placeholderError;
        if (instance.Motion is { } motion)
        {
            if (instance.Clip is not null) return "An object plays a clip or turns about a pivot, not both at once.";
            if (motion.MotionVersion is not (null or RigidMotionSampler.LegacyVersion or RigidMotionSampler.CurrentVersion))
                return "A pivot's motion version must be 1, along the scene's axes, or 2, the object's own hinge.";
            if (RigidMotionSampler.Validate(new RigidMotionSampler.Motion(
                motion.Pivot, motion.Axis ?? "", motion.FromRadians, motion.ToRadians, motion.Seconds, motion.PingPong,
                RigidMotionSampler.CurrentVersion)) is { } motionError)
                return motionError;
        }
        if (instance.Position is not { Length: 3 } || instance.Rotation is not { Length: 3 } || instance.Scale is not { Length: 3 })
            return "Each instance needs a three-axis position, rotation, and scale.";
        if (instance.Position.Any(value => !double.IsFinite(value) || Math.Abs(value) > MaxDistanceFromOrigin))
            return "Instance positions must be finite and inside the supported working volume.";
        if (instance.Rotation.Any(value => !double.IsFinite(value)))
            return "Instance rotations must be finite.";
        if (instance.Scale.Any(value => !double.IsFinite(value) || value is < 0.001 or > 1000))
            return "Instance scale must be between 0.001 and 1000 on every axis.";
        return null;
    }
}
