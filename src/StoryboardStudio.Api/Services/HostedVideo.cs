using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01b · the Meta Muse Video 2 route, as the artist drives it: prepare a
/// frozen packet from the reviewed plan (nothing is sent), review exactly what
/// would be uploaded and what it is estimated to cost, then Upload and
/// generate, which records that approval and starts the job in one step.
/// Browser and agent tools may read and prepare; only this approval, made
/// from the workstation, uploads or spends anything.
/// </summary>
public sealed class MuseVideoService(
    StudioDbContext db,
    StudioRepository repository,
    BlockoutMotionService motion,
    VideoPlanningService planning,
    AssetStore assets,
    IHostedVideoTools tools,
    IVideoMediaProbe probe,
    GenerationOrchestrator orchestrator,
    IEnumerable<IGenerationAdapter> adapters,
    IConfiguration configuration,
    TimeProvider clock)
{
    private GenerationAdapterSummary? Route()
        => adapters.FirstOrDefault(item => item.Describe().Id.Equals(MetaMuseVideoAdapter.AdapterId, StringComparison.OrdinalIgnoreCase))?.Describe();

    /// <summary>Freezes a Muse packet from the plan the artist reviewed. It uploads nothing and spends nothing.</summary>
    public async Task<RepositoryResult<GenerationManifestSummary>> PrepareAsync(Guid shotId, PrepareMuseVideoRequest request, CancellationToken cancellationToken)
    {
        var route = Route();
        if (route is null) return RepositoryResult<GenerationManifestSummary>.Unavailable("Meta Muse Video 2 is not part of this build.");
        if (route.State == MetaMuseVideoAdapter.PlanningOnly) return RepositoryResult<GenerationManifestSummary>.Conflict(route.Detail);
        if (!route.CanDispatch) return RepositoryResult<GenerationManifestSummary>.Unavailable(route.Detail);
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<GenerationManifestSummary>.NotFound();
        if (shot.Version != request.ExpectedShotVersion)
            return RepositoryResult<GenerationManifestSummary>.Conflict($"The shot changed from version {request.ExpectedShotVersion} to {shot.Version}. Refresh before preparing video.");
        if (string.IsNullOrWhiteSpace(request.MotionBrief) || request.MotionBrief.Trim().Length > 8_000)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Motion brief must contain 1 to 8,000 characters.");
        if (MetaMuse.CheckPlainWords(request.MotionBrief) is { } typedTags) return RepositoryResult<GenerationManifestSummary>.Invalid(typedTags);
        if (request.PlanDigest is not { Length: > 0 } reviewed)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Review the Muse plan first: a Muse packet is prepared only from the plan you reviewed.");
        if (request.GuideRenderJobId is { } named && !await motion.IsTakeAsync(shot.Id, named, cancellationToken))
            return RepositoryResult<GenerationManifestSummary>.Invalid("That render is not a finished blockout take of this shot. Choose one of its takes.");

        var plans = await planning.PlanAsync(shotId, request.ExpectedShotVersion, request.GuideRenderJobId, request.FirstFrameCandidateId, VideoQuality.Low, cancellationToken);
        if (plans.Value is not { } current) return new(null, plans.Kind, plans.Error);
        var plan = current.Plans.SingleOrDefault(item => item.ProfileId == MuseVideo2Profile.Id);
        if (plan is null) return RepositoryResult<GenerationManifestSummary>.Unavailable("Meta Muse Video 2 is not a registered destination.");
        if (!string.Equals(plan.PlanDigest, reviewed, StringComparison.Ordinal))
            return RepositoryResult<GenerationManifestSummary>.Conflict("The Muse plan changed since you reviewed it. Review the plan again before preparing.");
        if (!plan.CanPrepare) return RepositoryResult<GenerationManifestSummary>.Conflict(plan.Remedy ?? plan.PrepareNote ?? "This Muse plan cannot be prepared.");

        var resolved = await motion.ResolveAsync(shot, request.FirstFrameCandidateId, request.GuideRenderJobId, cancellationToken);
        if (resolved.Summary.Refusal is { } refusal) return RepositoryResult<GenerationManifestSummary>.Conflict(refusal);
        var take = resolved.TakeAsset!;
        var takeSummary = resolved.Summary.Take!;
        var guideFrames = plan.GuideFrames;
        var conform = resolved.Width != MetaMuse.Width || resolved.Height != MetaMuse.Height || takeSummary.FramesPerSecond != MetaMuse.FramesPerSecond;
        var guide = take;
        if (conform)
        {
            var conformed = await ConformAsync(shot.Id, take, guideFrames, cancellationToken);
            if (conformed.Asset is null) return RepositoryResult<GenerationManifestSummary>.Unavailable(conformed.Detail);
            guide = conformed.Asset;
        }
        if (await CheckGuideAsync(guide, guideFrames, cancellationToken) is { } guideProblem) return RepositoryResult<GenerationManifestSummary>.Conflict(guideProblem);

        var cast = resolved.CastPictures.Take(1).ToArray();
        var source = new BlockoutMotionSource(
            takeSummary.JobId, take, takeSummary.BindingId, takeSummary.FramesPerSecond, takeSummary.FrameCount,
            guide, guideFrames, guideFrames, conform, resolved.ReferenceIds, cast);
        var muse = new MuseVideoSource(plan.PlanDigest, plan.IntentDigest, cast.FirstOrDefault().ReferenceId, cast.FirstOrDefault().Line,
            plan.OutputFrames, plan.EstimatedUsdCents ?? 0, plan.PricingDate, plan.Retention);
        return await repository.PrepareVideoManifestAsync(
            shotId,
            new PrepareVideoManifestRequest(request.ExpectedShotVersion, request.MotionBrief, false, request.FirstFrameCandidateId, null, VideoQuality.Low, request.TakeId),
            source, cancellationToken, muse);
    }

    /// <summary>
    /// What Upload and generate would send, read from the frozen packet: every
    /// file with its role, size and hash, the estimate and Meta's terms. The
    /// digest binds an approval to exactly this view.
    /// </summary>
    public async Task<RepositoryResult<HostedVideoConsentSummary>> ConsentAsync(Guid manifestId, CancellationToken cancellationToken)
    {
        var manifest = await db.GenerationManifests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manifestId, cancellationToken);
        if (manifest is null) return RepositoryResult<HostedVideoConsentSummary>.NotFound();
        var packet = MetaMuse.Read(manifest.ManifestJson);
        if (packet is null) return RepositoryResult<HostedVideoConsentSummary>.Invalid("This packet was not prepared for Meta Muse Video 2.");
        var ids = packet.Uploads.Select(item => item.Asset.Id).ToArray();
        var records = await db.Assets.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        var files = new List<HostedUploadFileSummary>();
        string? blocked = null;
        foreach (var upload in packet.Uploads)
        {
            var asset = records.SingleOrDefault(x => x.Id == upload.Asset.Id);
            if (asset is null || !string.Equals(asset.ContentHash, upload.Asset.ContentHash, StringComparison.OrdinalIgnoreCase) || !assets.StoredFileExists(asset.StoragePath))
            {
                blocked ??= $"The frozen {upload.Role} file is no longer in the library as it was prepared. Prepare the video again.";
                files.Add(new(upload.Role, upload.Tag, "(missing)", MetaMuse.UploadName(upload.Role, upload.Kind, upload.Asset.OriginalFileName), upload.Kind, upload.Asset.Id, 0, upload.Asset.ContentHash));
                continue;
            }
            files.Add(new(upload.Role, upload.Tag, string.IsNullOrWhiteSpace(asset.DisplayName) ? asset.OriginalFileName : asset.DisplayName,
                MetaMuse.UploadName(upload.Role, upload.Kind, asset.OriginalFileName), upload.Kind, asset.Id, asset.Bytes, asset.ContentHash));
        }

        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manifest.ShotId, cancellationToken);
        var route = Route();
        var endpoint = MetaEndpointPolicy.Resolve(configuration, out var endpointProblem);
        var attempts = await db.Jobs.AsNoTracking().Where(x => x.ManifestId == manifest.Id).ToListAsync(cancellationToken);
        var notices = MetaMuse.Notices.Prepend($"Files are sent to Meta under role names ({string.Join(", ", files.Select(item => item.SentAs))}), not their library names.").ToList();
        if (attempts.Any(x => x.State == JobState.Failed.ToString() && (x.ProviderRequestId is not null || (x.Error ?? "").Contains("may have received", StringComparison.Ordinal))))
            notices.Add("An earlier attempt of this packet reached Meta, or may have. Another attempt is a new take and is charged again.");
        blocked ??= route is null ? "Meta Muse Video 2 is not part of this build."
            : !route.CanDispatch ? route.Detail
            : endpoint is null ? endpointProblem
            : shot is null ? "The shot is no longer in this project."
            : shot.Version != manifest.ShotVersion ? "The shot changed after this packet was prepared. Prepare it again from the current shot."
            : attempts.Any(x => x.State is "Queued" or "Running" or "Completed") ? "This packet already has a Muse attempt. Prepare a new packet for another take."
            : manifest.State is not ("Prepared" or "Failed" or "Cancelled") ? $"This packet is {manifest.State.ToLowerInvariant()}."
            : null;
        var host = endpoint?.Host ?? MetaMuse.OfficialHost;
        var total = files.Sum(item => item.Bytes);
        var digest = MetaMuse.Digest(new
        {
            manifestId = manifest.Id, manifest.ManifestHash, packet.Model, host, files, packet.EstimatedUsdCents, packet.PricingDate, notices, packet.Prompt,
        });
        return RepositoryResult<HostedVideoConsentSummary>.Ok(new(
            manifest.Id, manifest.ManifestHash, manifest.ShotCode, MetaMuse.Provider, packet.Model, host,
            [.. files], total, packet.EstimatedUsdCents, packet.PricingDate, [.. notices], packet.Prompt, digest, blocked is null, blocked));
    }

    /// <summary>
    /// Upload and generate: records the artist's approval of this exact consent
    /// view and starts the job in the same transaction. A changed packet, file,
    /// estimate or notice is refused, so a stale approval never uploads.
    /// </summary>
    public async Task<RepositoryResult<JobSummary>> GenerateAsync(Guid manifestId, HostedVideoGenerateRequest request, CancellationToken cancellationToken)
    {
        var consent = await ConsentAsync(manifestId, cancellationToken);
        if (consent.Value is not { } view) return new(null, consent.Kind, consent.Error);
        if (!string.Equals(view.ManifestHash, request.ExpectedManifestHash, StringComparison.Ordinal))
            return RepositoryResult<JobSummary>.Conflict("Nothing was uploaded: the packet changed since you reviewed it. Review the upload again.");
        if (!string.Equals(view.ConsentDigest, request.ConsentDigest, StringComparison.Ordinal))
            return RepositoryResult<JobSummary>.Conflict("Nothing was uploaded: what would be sent, its estimate or Meta's terms changed since you reviewed them. Review the upload again.");
        if (!view.CanGenerate) return RepositoryResult<JobSummary>.Conflict($"Nothing was uploaded: {view.Blocked}");
        var approval = new HostedVideoApprovalRecord
        {
            Id = Guid.NewGuid(),
            ManifestId = view.ManifestId,
            ManifestHash = view.ManifestHash,
            AdapterId = MetaMuseVideoAdapter.AdapterId,
            ConsentDigest = view.ConsentDigest,
            FilesJson = JsonSerializer.Serialize(view.Files, BlockoutMotion.PacketJson),
            EstimatedUsdCents = view.EstimatedUsdCents,
            ApprovedAt = clock.GetUtcNow(),
        };
        var manifest = await db.GenerationManifests.AsNoTracking().SingleAsync(x => x.Id == manifestId, cancellationToken);
        if (manifest.State == ManifestState.Prepared.ToString())
            return await orchestrator.DispatchAsync(manifestId, new DispatchManifestRequest(view.ManifestHash, MetaMuseVideoAdapter.AdapterId), cancellationToken, approval);
        var failed = await db.Jobs.AsNoTracking().Where(x => x.ManifestId == manifestId && (x.State == "Failed" || x.State == "Cancelled"))
            .OrderByDescending(x => x.Attempt).FirstOrDefaultAsync(cancellationToken);
        return failed is null
            ? RepositoryResult<JobSummary>.Conflict($"Nothing was uploaded: this packet is {manifest.State.ToLowerInvariant()}.")
            : await orchestrator.RetryAsync(failed.Id, cancellationToken, approval);
    }

    /// <summary>Every Muse attempt of the shot, newest first, with its take and Meta's own status: what reopens after a reload.</summary>
    public async Task<RepositoryResult<ShotHostedVideoTakesSummary>> TakesAsync(Guid shotId, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<ShotHostedVideoTakesSummary>.NotFound();
        var jobs = await db.Jobs.AsNoTracking().Where(x => x.ShotId == shotId && x.AdapterId == MetaMuseVideoAdapter.AdapterId).ToListAsync(cancellationToken);
        var manifestIds = jobs.Select(x => x.ManifestId).OfType<Guid>().ToArray();
        var manifests = await db.GenerationManifests.AsNoTracking().Where(x => manifestIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        var runs = await db.HostedVideoRuns.AsNoTracking().Where(x => x.ShotId == shotId).ToDictionaryAsync(x => x.JobId, cancellationToken);
        var takes = jobs.OrderByDescending(x => x.CreatedAt).Select(job =>
        {
            var manifest = job.ManifestId is { } id ? manifests.GetValueOrDefault(id) : null;
            var run = runs.GetValueOrDefault(job.Id);
            var packet = manifest is null ? null : MetaMuse.Read(manifest.ManifestJson);
            var editing = job.State == JobState.Completed.ToString() ? job.OutputAssetId : null;
            return new HostedVideoTakeSummary(
                job.Id, manifest?.Id ?? Guid.Empty, manifest?.ManifestHash ?? "", job.State, job.Progress, job.Phase, job.Error,
                run?.RemoteVideoId ?? job.ProviderRequestId, run?.RemoteStatus,
                editing, editing is null ? null : $"/api/assets/{editing}/content",
                run?.OriginalAssetId, run?.OriginalAssetId is { } original ? $"/api/assets/{original}/content" : null,
                packet?.EstimatedUsdCents ?? 0, run?.ActualUsageJson,
                manifest is not null && manifest.ShotVersion != shot.Version, MetaMuse.Origin, job.CreatedAt, job.CompletedAt);
        }).ToArray();
        return RepositoryResult<ShotHostedVideoTakesSummary>.Ok(new(shot.Id, takes));
    }

    /// <summary>
    /// The take at Muse's size and rate, as a new library video: the take itself
    /// is never changed. A copy already frozen into an earlier Muse packet is reused.
    /// </summary>
    private async Task<(AssetRecord? Asset, string Detail)> ConformAsync(Guid shotId, AssetRecord take, int frames, CancellationToken cancellationToken)
    {
        var earlier = await db.GenerationManifests.AsNoTracking()
            .Where(x => x.ShotId == shotId && x.Purpose == GenerationPurpose.Video.ToString() && x.ManifestJson.Contains("\"museVideo\""))
            .Select(x => x.ManifestJson).ToListAsync(cancellationToken);
        foreach (var packet in earlier.Select(MetaMuse.Read))
        {
            if (packet is not { Conformed: true } || !string.Equals(packet.Take.ContentHash, take.ContentHash, StringComparison.OrdinalIgnoreCase)) continue;
            var frozen = packet.Uploads.FirstOrDefault(item => item.Kind == "video")?.Asset;
            if (frozen is null) continue;
            var copy = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == frozen.Id && x.Kind == AssetKind.Video.ToString(), cancellationToken);
            if (copy is not null && string.Equals(copy.ContentHash, frozen.ContentHash, StringComparison.OrdinalIgnoreCase) && assets.StoredFileExists(copy.StoragePath)
                && (await probe.ValidateAsync(assets.ResolveContentPath(copy), new VideoMediaExpectation(MetaMuse.Width, MetaMuse.Height, MetaMuse.FramesPerSecond, frames), cancellationToken)).IsValid)
                return (copy, "The take's Muse copy is already in the library.");
        }

        var work = Path.Combine(Path.GetTempPath(), "framewright-muse-guide", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var output = Path.Combine(work, "guide-1280x720-24fps.mp4");
            var converted = await tools.ConformGuideAsync(assets.ResolveContentPath(take), MetaMuse.Width, MetaMuse.Height, MetaMuse.FramesPerSecond, frames, output, cancellationToken);
            if (!converted.Success) return (null, converted.Detail);
            var checkedMedia = await probe.ValidateAsync(output, new VideoMediaExpectation(MetaMuse.Width, MetaMuse.Height, MetaMuse.FramesPerSecond, frames), cancellationToken);
            if (!checkedMedia.IsValid) return (null, $"The guide conformed for Meta did not come out at {MetaMuse.Width} × {MetaMuse.Height}, {MetaMuse.FramesPerSecond} fps and {frames} frames: {checkedMedia.Detail}");
            var name = $"{Path.GetFileNameWithoutExtension(take.OriginalFileName)}-muse-1280x720-24fps.mp4";
            await using var stream = File.OpenRead(output);
            var imported = await assets.ImportGeneratedMediaAsync(stream, name, "video/mp4", stream.Length, AssetKind.Video, cancellationToken, "Blockout take conformed for Meta Muse Video 2");
            if (imported.Value is null) return (null, imported.Error ?? "The conformed guide could not be added to the library.");
            return (await db.Assets.AsNoTracking().SingleAsync(x => x.Id == imported.Value.Id, cancellationToken), converted.Detail);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The guide exactly as Muse takes it, or why not: an MP4 of 1280 × 720 at 24 fps, 4 to 30 seconds, unrotated.</summary>
    private async Task<string?> CheckGuideAsync(AssetRecord guide, int frames, CancellationToken cancellationToken)
    {
        var seconds = frames / (double)MetaMuse.FramesPerSecond;
        if (seconds is < 4 or > 30)
            return string.Create(CultureInfo.InvariantCulture, $"The guide runs {seconds:0.##} seconds; Meta Muse Video 2 takes a guide of 4 to 30 seconds. Change the shot's length and render a new take.");
        var path = assets.ResolveContentPath(guide);
        var head = new byte[12];
        await using (var stream = File.OpenRead(path)) _ = await stream.ReadAsync(head, cancellationToken);
        if (Encoding.ASCII.GetString(head, 4, 4) != "ftyp") return "The guide is not an MP4 file, so it cannot be sent to Meta. Render the take again.";
        var facts = await tools.InspectAsync(path, cancellationToken);
        if (facts is null) return "Framewright could not inspect the guide, so it was not prepared for Meta.";
        if (facts.Rotation != 0) return $"The guide carries a {facts.Rotation}° rotation; Meta Muse Video 2 takes an unrotated guide. Render the take again.";
        var media = await probe.ValidateAsync(path, new VideoMediaExpectation(MetaMuse.Width, MetaMuse.Height, MetaMuse.FramesPerSecond, frames), cancellationToken);
        return media.IsValid ? null : $"The guide is not what Meta Muse Video 2 takes: {media.Detail}";
    }
}
