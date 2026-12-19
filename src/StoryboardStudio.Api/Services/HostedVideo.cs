using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

// ---------------------------------------------------------------------------
// The hosted video destination contract. A destination (Meta Muse Video 2
// today; another hosted service later) supplies its profile, its words, how
// its prompt and tags are written, and a session that uploads, submits, polls
// and fetches. Everything the artist relies on is Framewright's and the same
// for every destination: the reviewed plan, the frozen packet, the consent and
// its approval, the owned job with each stage persisted, reconnecting after a
// restart without resubmitting, and the muted, unpromoted, stale-aware import
// (HostedVideoAdapter below and HostedVideoService).
// ---------------------------------------------------------------------------

/// <summary>
/// The words and fixed request settings of one hosted destination: what the
/// artist is told about it, and what its frozen packet asks the provider for.
/// </summary>
/// <param name="Name">The product, as in "This video was prepared for Meta Muse Video 2".</param>
/// <param name="Label">One word for sentences, as in "the Muse plan" or "a Muse take".</param>
/// <param name="Provider">Who receives the files, as in "Approve this upload to Meta".</param>
/// <param name="Model">The provider's own model name, frozen into the packet and sent with the request.</param>
/// <param name="Ratio">The provider's ratio setting, frozen into the packet.</param>
/// <param name="Resolution">The provider's resolution setting, frozen into the packet.</param>
/// <param name="FileSlug">A lower-case word for library file names.</param>
/// <param name="Notices">What happens to the files and the take at the provider: shown before approval and bound by its digest.</param>
public sealed record HostedVideoTerms(
    string Name, string Label, string Provider, string Model, string Ratio, string Resolution, string FileSlug, IReadOnlyList<string> Notices);

/// <summary>Whether a destination may prepare and send, read from configuration and its credential slot only: never a provider call.</summary>
/// <param name="EndpointHost">The host files would be sent to, shown in the consent.</param>
/// <param name="EndpointProblem">Why the configured endpoint is refused, or null.</param>
public sealed record HostedVideoReadiness(bool Enabled, bool CredentialSaved, string EndpointHost, string? EndpointProblem);

/// <summary>One upload as the prompt names it, in upload order. <paramref name="Line"/> is a cast picture's description.</summary>
public sealed record HostedPromptUpload(string Role, string Tag, string Kind, string? Line);

/// <summary>What a destination's prompt is written from: the artist's own words and the shot's, never a typed tag.</summary>
/// <param name="WordsOnly">References with no picture sent, kept in words.</param>
public sealed record HostedPromptInput(
    string Direction, string ShotDescription, IReadOnlyList<HostedPromptUpload> Uploads, IReadOnlyList<string> WordsOnly, IReadOnlyList<string> Constraints);

/// <summary>
/// A hosted video destination. Registered with
/// <see cref="HostedVideoRegistration.AddHostedVideoDestination{TDestination}"/>,
/// it is planned, prepared, approved, sent, followed and imported like every
/// other one; it never sees the database, the approval or the shot.
/// </summary>
public interface IHostedVideoDestination
{
    /// <summary>The planning profile: a fixed size, rate, lengths, pictures and prices. Its id is the adapter id its jobs record.</summary>
    VideoProfileV1 Profile { get; }

    HostedVideoTerms Terms { get; }

    /// <summary>Its switch, credential and endpoint, from configuration only.</summary>
    HostedVideoReadiness Readiness();

    /// <summary>Why the artist's direction cannot be compiled, or null. Framewright adds every tag itself.</summary>
    string? CheckPlainWords(string direction);

    /// <summary>The prompt's tag for the <paramref name="number"/>th upload of a kind (<c>video</c> or <c>image</c>), counted from 1.</summary>
    string Tag(string kind, int number);

    string Prompt(HostedPromptInput input);

    /// <summary>Why the prompt does not name each upload exactly once, or null.</summary>
    string? CheckTags(string prompt, IReadOnlyList<string> uploadTags);

    /// <summary>The line recorded in the packet's brief.</summary>
    string Contract(int guideFrames, bool conformed);

    /// <summary>Whether an id this destination returned can be followed again after a restart.</summary>
    bool CanResume(string remoteId);

    /// <summary>The calls for one approved job. Opening sends nothing; it refuses when no credential is saved.</summary>
    IHostedVideoSession Open();
}

/// <summary>A destination's own calls for one job. Framewright decides when each is made and records each result first.</summary>
public interface IHostedVideoSession
{
    /// <summary>Changes whenever the credential does, and says nothing about it: remote files are reused only under the same slot.</summary>
    string CredentialSlotId { get; }

    TimeSpan PollInterval { get; }

    TimeSpan MaxWait { get; }

    /// <summary>Uploads one frozen file and returns the provider's file id. Every failure here comes before any video is asked for.</summary>
    Task<string> UploadAsync(HostedVideoUpload upload, CancellationToken cancellationToken);

    /// <summary>
    /// Asks for the video once. Return <see cref="HostedSubmitResult.Refused"/>
    /// only when the provider said plainly that nothing was created; anything
    /// unclear is <see cref="HostedSubmitResult.Unknown"/>, and is never sent again.
    /// </summary>
    Task<HostedSubmitResult> SubmitAsync(HostedVideoInput input, IReadOnlyList<HostedUploadedFile> files, CancellationToken cancellationToken);

    Task<HostedPollResult> PollAsync(string remoteId, CancellationToken cancellationToken);

    /// <summary>Writes the finished take to <paramref name="target"/>, or throws a <see cref="GenerationDispatchException"/> in the provider's words.</summary>
    Task FetchAsync(string remoteId, Stream target, CancellationToken cancellationToken);
}

/// <summary>One frozen upload, resolved and hash-checked by the orchestrator, in upload order.</summary>
public sealed record HostedVideoUpload(string Role, string Tag, string Kind, AssetRecord Asset, string Path);

public sealed record HostedUploadedFile(HostedVideoUpload Upload, string FileId);

/// <summary>The frozen request a session sends, resolved from the packet.</summary>
public sealed record HostedVideoInput(
    string AdapterId, string Model, int Duration, string Ratio, string Resolution, string Prompt, IReadOnlyList<HostedVideoUpload> Uploads,
    int Width, int Height, int FramesPerSecond, int OutputFrames, string ShotCode);

/// <summary>What one submission came to.</summary>
public sealed record HostedSubmitResult
{
    private HostedSubmitResult(string? remoteId, string? refusal) { RemoteId = remoteId; Refusal = refusal; }

    public string? RemoteId { get; }

    public string? Refusal { get; }

    public static HostedSubmitResult Accepted(string remoteId) => new(remoteId, null);

    /// <summary>The provider said nothing was created, in these words.</summary>
    public static HostedSubmitResult Refused(string detail) => new(null, detail);

    /// <summary>No id, and nothing says nothing was created: it may have been received.</summary>
    public static HostedSubmitResult Unknown { get; } = new(null, null);
}

public enum HostedRemoteState { Working, Completed, Failed, Expired, Cancelled }

public enum HostedPollKind { Status, Unreadable, Throttled, Stopped }

/// <summary>One answer about a submitted video.</summary>
public sealed record HostedPollResult
{
    private HostedPollResult(HostedPollKind kind) { Kind = kind; }

    public HostedPollKind Kind { get; }

    public HostedRemoteState State { get; private init; }

    /// <summary>The provider's own word for its status, shown as given.</summary>
    public string? Status { get; private init; }

    public double? Progress { get; private init; }

    public string? Error { get; private init; }

    /// <summary>The provider's own usage report, recorded apart from the estimate.</summary>
    public string? Usage { get; private init; }

    public TimeSpan Wait { get; private init; }

    public string? Detail { get; private init; }

    public static HostedPollResult Reported(HostedRemoteState state, string status, double? progress = null, string? error = null, string? usage = null)
        => new(HostedPollKind.Status) { State = state, Status = status, Progress = progress, Error = error, Usage = usage };

    /// <summary>No clear answer this time: counted, and followed again.</summary>
    public static HostedPollResult Unreadable { get; } = new(HostedPollKind.Unreadable);

    /// <summary>Asked to wait: nothing changed at the provider.</summary>
    public static HostedPollResult Throttled(TimeSpan wait) => new(HostedPollKind.Throttled) { Wait = wait };

    /// <summary>The provider will not answer about this video again (its key was refused, or it no longer knows it), in these words.</summary>
    public static HostedPollResult Stopped(string detail) => new(HostedPollKind.Stopped) { Detail = detail };
}

public static class HostedVideoRegistration
{
    /// <summary>
    /// Registers a hosted destination: its planning profile, its adapter, and
    /// with them every route, check and panel. Nothing else changes.
    /// </summary>
    public static IServiceCollection AddHostedVideoDestination<TDestination>(this IServiceCollection services)
        where TDestination : class, IHostedVideoDestination
    {
        services.AddSingleton<TDestination>();
        services.AddSingleton<IGenerationAdapter, HostedVideoAdapter<TDestination>>();
        return services;
    }
}

// ---------------------------------------------------------------------------
// The frozen packet.
// ---------------------------------------------------------------------------

internal sealed record HostedTakeRecord(Guid JobId, Guid AssetId, string ContentHash, Guid BindingId, int FramesPerSecond, int FrameCount);

internal sealed record HostedUploadRecord(string Role, string Tag, string Kind, string? ReferenceId, FrozenGenerationImageInput Asset);

/// <summary>The frozen <c>hostedVideo</c> section: exactly what would be uploaded and asked for, by hash, for one destination, with no path and no seed.</summary>
internal sealed record HostedVideoPacket(
    string AdapterId, string ProfileId, string PlanDigest, string IntentDigest,
    string Model, int Duration, string Ratio, string Resolution, int Width, int Height, int FramesPerSecond, int OutputFrames,
    HostedTakeRecord Take, bool Conformed, HostedUploadRecord[] Uploads, string Prompt,
    int EstimatedUsdCents, string? PricingDate, string? Retention);

/// <summary>What the repository freezes for a hosted destination beside the shared follow-performance source.</summary>
internal sealed record HostedVideoSource(
    IHostedVideoDestination Destination, string PlanDigest, string IntentDigest, IReadOnlyList<(string ReferenceId, string Line)> Cast,
    int OutputFrames, int EstimatedUsdCents, string? PricingDate, string? Retention);

public static class HostedVideoPackets
{
    /// <summary>Every hosted destination's packet is frozen under this section, whichever destination it names.</summary>
    public const string Section = "hostedVideo";

    /// <summary>
    /// V01b froze Meta Muse packets under their own section before hosted
    /// destinations were generalized. One is still read as a hosted packet, so
    /// it can never reach an ordinary engine.
    /// </summary>
    internal const string V01bSection = "museVideo";

    /// <summary>The frozen hosted section of a video packet, or null for any other packet.</summary>
    internal static HostedVideoPacket? Read(string manifestJson)
    {
        try
        {
            using var document = JsonDocument.Parse(manifestJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var section in (string[])[Section, V01bSection])
                if (document.RootElement.TryGetProperty(section, out var node) && node.ValueKind == JsonValueKind.Object)
                    return node.Deserialize<HostedVideoPacket>(BlockoutMotion.PacketJson);
            return null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A cheap filter before <see cref="Read"/>.</summary>
    internal static bool MayContain(string manifestJson)
        => manifestJson.Contains($"\"{Section}\"", StringComparison.Ordinal) || manifestJson.Contains($"\"{V01bSection}\"", StringComparison.Ordinal);

    /// <summary>The name a file is uploaded under: its role, never its library name.</summary>
    public static string UploadName(string role, string kind, string originalFileName)
        => kind == "video" ? $"{role}.mp4"
            : role + (Path.GetExtension(originalFileName) is { Length: > 1 and <= 6 } extension ? extension.ToLowerInvariant() : ".png");

    internal static string Digest(object value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, BlockoutMotion.PacketJson)))).ToLowerInvariant();
}

// ---------------------------------------------------------------------------
// The route, as the artist drives it, for any destination.
// ---------------------------------------------------------------------------

/// <summary>
/// V01b, for every hosted destination: prepare a frozen packet from the
/// reviewed plan (nothing is sent), review exactly what would be uploaded and
/// what it is estimated to cost, then Upload and generate, which records that
/// approval and starts the job in one step. Browser and agent tools may read
/// and prepare; only this approval, made from the workstation, uploads or
/// spends anything.
/// </summary>
public sealed class HostedVideoService(
    StudioDbContext db,
    StudioRepository repository,
    BlockoutMotionService motion,
    VideoPlanningService planning,
    AssetStore assets,
    IHostedVideoTools tools,
    IVideoMediaProbe probe,
    GenerationOrchestrator orchestrator,
    IEnumerable<IGenerationAdapter> adapters,
    TimeProvider clock)
{
    private HostedVideoAdapter? Find(string? profileId)
        => profileId is null ? null
            : adapters.OfType<HostedVideoAdapter>().FirstOrDefault(item => item.DestinationProfile.Id.Equals(profileId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Freezes a packet for one destination from the plan the artist reviewed. It uploads nothing and spends nothing.</summary>
    public async Task<RepositoryResult<GenerationManifestSummary>> PrepareAsync(Guid shotId, string profileId, PrepareHostedVideoRequest request, CancellationToken cancellationToken)
    {
        if (Find(profileId) is not { } hosted) return RepositoryResult<GenerationManifestSummary>.Unavailable("That video destination cannot be sent from this build.");
        var destination = hosted.Destination;
        var (terms, profile) = (destination.Terms, destination.Profile);
        var route = hosted.Describe();
        if (route.State == HostedVideoAdapter.PlanningOnly) return RepositoryResult<GenerationManifestSummary>.Conflict(route.Detail);
        if (!route.CanDispatch) return RepositoryResult<GenerationManifestSummary>.Unavailable(route.Detail);
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<GenerationManifestSummary>.NotFound();
        if (shot.Version != request.ExpectedShotVersion)
            return RepositoryResult<GenerationManifestSummary>.Conflict($"The shot changed from version {request.ExpectedShotVersion} to {shot.Version}. Refresh before preparing video.");
        if (string.IsNullOrWhiteSpace(request.MotionBrief) || request.MotionBrief.Trim().Length > 8_000)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Motion brief must contain 1 to 8,000 characters.");
        if (destination.CheckPlainWords(request.MotionBrief) is { } typedTags) return RepositoryResult<GenerationManifestSummary>.Invalid(typedTags);
        if (request.PlanDigest is not { Length: > 0 } reviewed)
            return RepositoryResult<GenerationManifestSummary>.Invalid($"Review the {terms.Label} plan first: a {terms.Label} packet is prepared only from the plan you reviewed.");
        if (request.GuideRenderJobId is { } named && !await motion.IsTakeAsync(shot.Id, named, cancellationToken))
            return RepositoryResult<GenerationManifestSummary>.Invalid("That render is not a finished blockout take of this shot. Choose one of its takes.");

        var plans = await planning.PlanAsync(shotId, request.ExpectedShotVersion, request.GuideRenderJobId, request.FirstFrameCandidateId, VideoQuality.Low, cancellationToken);
        if (plans.Value is not { } current) return new(null, plans.Kind, plans.Error);
        var plan = current.Plans.SingleOrDefault(item => item.ProfileId == profile.Id);
        if (plan is null) return RepositoryResult<GenerationManifestSummary>.Unavailable($"{terms.Name} is not a registered destination.");
        if (!string.Equals(plan.PlanDigest, reviewed, StringComparison.Ordinal))
            return RepositoryResult<GenerationManifestSummary>.Conflict($"The {terms.Label} plan changed since you reviewed it. Review the plan again before preparing.");
        if (!plan.CanPrepare) return RepositoryResult<GenerationManifestSummary>.Conflict(plan.Remedy ?? plan.PrepareNote ?? $"This {terms.Label} plan cannot be prepared.");

        var resolved = await motion.ResolveAsync(shot, request.FirstFrameCandidateId, request.GuideRenderJobId, cancellationToken);
        if (resolved.Summary.Refusal is { } refusal) return RepositoryResult<GenerationManifestSummary>.Conflict(refusal);
        var take = resolved.TakeAsset!;
        var takeSummary = resolved.Summary.Take!;
        var guideFrames = plan.GuideFrames;
        var (width, height, rate) = Size(profile);
        var conform = resolved.Width != width || resolved.Height != height || takeSummary.FramesPerSecond != rate;
        var guide = take;
        if (conform)
        {
            var conformed = await ConformAsync(shot.Id, take, guideFrames, destination, cancellationToken);
            if (conformed.Asset is null) return RepositoryResult<GenerationManifestSummary>.Unavailable(conformed.Detail);
            guide = conformed.Asset;
        }
        if (await CheckGuideAsync(guide, guideFrames, destination, cancellationToken) is { } guideProblem) return RepositoryResult<GenerationManifestSummary>.Conflict(guideProblem);

        // The look takes the first picture; the cast takes the rest, in the order the take frames them, as planned.
        var cast = resolved.CastPictures.Take(Math.Max(0, profile.MaxPictures - 1)).ToArray();
        var source = new BlockoutMotionSource(
            takeSummary.JobId, take, takeSummary.BindingId, takeSummary.FramesPerSecond, takeSummary.FrameCount,
            guide, guideFrames, guideFrames, conform, resolved.ReferenceIds, cast);
        var frozen = new HostedVideoSource(destination, plan.PlanDigest, plan.IntentDigest, cast,
            plan.OutputFrames, plan.EstimatedUsdCents ?? 0, plan.PricingDate, plan.Retention);
        return await repository.PrepareVideoManifestAsync(
            shotId,
            new PrepareVideoManifestRequest(request.ExpectedShotVersion, request.MotionBrief, false, request.FirstFrameCandidateId, null, VideoQuality.Low, request.TakeId),
            source, cancellationToken, frozen);
    }

    /// <summary>
    /// What Upload and generate would send, read from the frozen packet: every
    /// file with its role, size and hash, the estimate and the provider's terms.
    /// The digest binds an approval to exactly this view.
    /// </summary>
    public async Task<RepositoryResult<HostedVideoConsentSummary>> ConsentAsync(Guid manifestId, CancellationToken cancellationToken)
    {
        var review = await ReviewAsync(manifestId, cancellationToken);
        return review.Result;
    }

    private async Task<(RepositoryResult<HostedVideoConsentSummary> Result, HostedVideoPacket? Packet, GenerationManifestRecord? Manifest)> ReviewAsync(Guid manifestId, CancellationToken cancellationToken)
    {
        var manifest = await db.GenerationManifests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manifestId, cancellationToken);
        if (manifest is null) return (RepositoryResult<HostedVideoConsentSummary>.NotFound(), null, null);
        var packet = HostedVideoPackets.Read(manifest.ManifestJson);
        if (packet is null) return (RepositoryResult<HostedVideoConsentSummary>.Invalid("This packet was not prepared for a hosted video destination."), null, manifest);
        var hosted = Find(packet.AdapterId);
        var terms = hosted?.Destination.Terms;
        var provider = terms?.Provider ?? packet.AdapterId;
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
                files.Add(new(upload.Role, upload.Tag, "(missing)", HostedVideoPackets.UploadName(upload.Role, upload.Kind, upload.Asset.OriginalFileName), upload.Kind, upload.Asset.Id, 0, upload.Asset.ContentHash));
                continue;
            }
            files.Add(new(upload.Role, upload.Tag, string.IsNullOrWhiteSpace(asset.DisplayName) ? asset.OriginalFileName : asset.DisplayName,
                HostedVideoPackets.UploadName(upload.Role, upload.Kind, asset.OriginalFileName), upload.Kind, asset.Id, asset.Bytes, asset.ContentHash));
        }

        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manifest.ShotId, cancellationToken);
        var route = hosted?.Describe();
        var readiness = hosted?.Destination.Readiness();
        var attempts = await db.Jobs.AsNoTracking().Where(x => x.ManifestId == manifest.Id).ToListAsync(cancellationToken);
        var notices = (terms?.Notices ?? []).Prepend($"Files are sent to {provider} under role names ({string.Join(", ", files.Select(item => item.SentAs))}), not their library names.").ToList();
        if (attempts.Any(x => x.State == JobState.Failed.ToString() && (x.ProviderRequestId is not null || (x.Error ?? "").Contains("may have received", StringComparison.Ordinal))))
            notices.Add($"An earlier attempt of this packet reached {provider}, or may have. Another attempt is a new take and is charged again.");
        blocked ??= route is null ? "That hosted video destination is not part of this build."
            : !route.CanDispatch ? route.Detail
            : shot is null ? "The shot is no longer in this project."
            : shot.Version != manifest.ShotVersion ? "The shot changed after this packet was prepared. Prepare it again from the current shot."
            : attempts.Any(x => x.State is "Queued" or "Running" or "Completed") ? $"This packet already has a {terms!.Label} attempt. Prepare a new packet for another take."
            : manifest.State is not ("Prepared" or "Failed" or "Cancelled") ? $"This packet is {manifest.State.ToLowerInvariant()}."
            : null;
        var host = readiness?.EndpointHost ?? "";
        var total = files.Sum(item => item.Bytes);
        var digest = HostedVideoPackets.Digest(new
        {
            manifestId = manifest.Id, manifest.ManifestHash, packet.AdapterId, provider, packet.Model, host, files, packet.EstimatedUsdCents, packet.PricingDate, notices, packet.Prompt,
        });
        return (RepositoryResult<HostedVideoConsentSummary>.Ok(new(
            manifest.Id, manifest.ManifestHash, manifest.ShotCode, provider, packet.Model, host,
            [.. files], total, packet.EstimatedUsdCents, packet.PricingDate, [.. notices], packet.Prompt, digest, blocked is null, blocked)), packet, manifest);
    }

    /// <summary>
    /// Upload and generate: records the artist's approval of this exact consent
    /// view and starts the job in the same transaction. A changed packet, file,
    /// estimate or notice is refused, so a stale approval never uploads.
    /// </summary>
    public async Task<RepositoryResult<JobSummary>> GenerateAsync(Guid manifestId, HostedVideoGenerateRequest request, CancellationToken cancellationToken)
    {
        var (consent, packet, manifest) = await ReviewAsync(manifestId, cancellationToken);
        if (consent.Value is not { } view || packet is null || manifest is null) return new(null, consent.Kind, consent.Error);
        if (!string.Equals(view.ManifestHash, request.ExpectedManifestHash, StringComparison.Ordinal))
            return RepositoryResult<JobSummary>.Conflict("Nothing was uploaded: the packet changed since you reviewed it. Review the upload again.");
        if (!string.Equals(view.ConsentDigest, request.ConsentDigest, StringComparison.Ordinal))
            return RepositoryResult<JobSummary>.Conflict($"Nothing was uploaded: what would be sent, its estimate or {view.Provider}'s terms changed since you reviewed them. Review the upload again.");
        if (!view.CanGenerate) return RepositoryResult<JobSummary>.Conflict($"Nothing was uploaded: {view.Blocked}");
        var approval = new HostedVideoApprovalRecord
        {
            Id = Guid.NewGuid(),
            ManifestId = view.ManifestId,
            ManifestHash = view.ManifestHash,
            AdapterId = packet.AdapterId,
            ConsentDigest = view.ConsentDigest,
            FilesJson = JsonSerializer.Serialize(view.Files, BlockoutMotion.PacketJson),
            EstimatedUsdCents = view.EstimatedUsdCents,
            ApprovedAt = clock.GetUtcNow(),
        };
        if (manifest.State == ManifestState.Prepared.ToString())
            return await orchestrator.DispatchAsync(manifestId, new DispatchManifestRequest(view.ManifestHash, packet.AdapterId), cancellationToken, approval);
        var failed = await db.Jobs.AsNoTracking().Where(x => x.ManifestId == manifestId && (x.State == "Failed" || x.State == "Cancelled"))
            .OrderByDescending(x => x.Attempt).FirstOrDefaultAsync(cancellationToken);
        return failed is null
            ? RepositoryResult<JobSummary>.Conflict($"Nothing was uploaded: this packet is {manifest.State.ToLowerInvariant()}.")
            : await orchestrator.RetryAsync(failed.Id, cancellationToken, approval);
    }

    /// <summary>
    /// Every hosted attempt of the shot, newest first, with its take and the
    /// provider's own status: what reopens after a reload. With
    /// <paramref name="profileId"/>, only that destination's.
    /// </summary>
    public async Task<RepositoryResult<ShotHostedVideoTakesSummary>> TakesAsync(Guid shotId, string? profileId, CancellationToken cancellationToken)
    {
        var shot = await db.Shots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == shotId, cancellationToken);
        if (shot is null) return RepositoryResult<ShotHostedVideoTakesSummary>.NotFound();
        var jobs = await db.Jobs.AsNoTracking().Where(x => x.ShotId == shotId && x.Kind == "Video" && x.ManifestId != null).ToListAsync(cancellationToken);
        var manifestIds = jobs.Select(x => x.ManifestId!.Value).Distinct().ToArray();
        // A take is hosted because its packet is, whether or not its destination is still installed.
        var packets = (await db.GenerationManifests.AsNoTracking().Where(x => manifestIds.Contains(x.Id)).ToListAsync(cancellationToken))
            .Where(x => HostedVideoPackets.MayContain(x.ManifestJson))
            .Select(x => (Manifest: x, Packet: HostedVideoPackets.Read(x.ManifestJson)))
            .Where(x => x.Packet is not null && (profileId is null || x.Packet.AdapterId.Equals(profileId, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(x => x.Manifest.Id);
        var runs = await db.HostedVideoRuns.AsNoTracking().Where(x => x.ShotId == shotId).ToDictionaryAsync(x => x.JobId, cancellationToken);
        var takes = jobs.Where(job => packets.ContainsKey(job.ManifestId!.Value)).OrderByDescending(x => x.CreatedAt).Select(job =>
        {
            var (manifest, packet) = packets[job.ManifestId!.Value];
            var run = runs.GetValueOrDefault(job.Id);
            var terms = Find(packet!.AdapterId)?.Destination.Terms;
            var editing = job.State == JobState.Completed.ToString() ? job.OutputAssetId : null;
            var name = terms?.Name ?? packet.AdapterId;
            return new HostedVideoTakeSummary(
                job.Id, manifest.Id, manifest.ManifestHash, job.State, job.Progress, job.Phase, job.Error,
                run?.RemoteVideoId ?? job.ProviderRequestId, run?.RemoteStatus,
                editing, editing is null ? null : $"/api/assets/{editing}/content",
                run?.OriginalAssetId, run?.OriginalAssetId is { } original ? $"/api/assets/{original}/content" : null,
                packet.EstimatedUsdCents, run?.ActualUsageJson,
                manifest.ShotVersion != shot.Version,
                $"Made by {name} from this shot's pinned take. Not current and not approved: review it before it is used anywhere.",
                job.CreatedAt, job.CompletedAt, packet.ProfileId, name, terms?.Provider ?? run?.Provider ?? packet.AdapterId);
        }).ToArray();
        return RepositoryResult<ShotHostedVideoTakesSummary>.Ok(new(shot.Id, takes));
    }

    private static (int Width, int Height, int FramesPerSecond) Size(VideoProfileV1 profile)
        => (profile.NativeWidth!.Value, profile.NativeHeight!.Value, profile.FramesPerSecond);

    /// <summary>
    /// The take at the destination's size and rate, as a new library video: the
    /// take itself is never changed. A copy already frozen into an earlier hosted
    /// packet at the same size and rate is reused.
    /// </summary>
    private async Task<(AssetRecord? Asset, string Detail)> ConformAsync(Guid shotId, AssetRecord take, int frames, IHostedVideoDestination destination, CancellationToken cancellationToken)
    {
        var (width, height, rate) = Size(destination.Profile);
        var expectation = new VideoMediaExpectation(width, height, rate, frames);
        var earlier = (await db.GenerationManifests.AsNoTracking()
            .Where(x => x.ShotId == shotId && x.Purpose == GenerationPurpose.Video.ToString())
            .Select(x => x.ManifestJson).ToListAsync(cancellationToken)).Where(HostedVideoPackets.MayContain);
        foreach (var packet in earlier.Select(HostedVideoPackets.Read))
        {
            if (packet is not { Conformed: true } || packet.Width != width || packet.Height != height || packet.FramesPerSecond != rate
                || !string.Equals(packet.Take.ContentHash, take.ContentHash, StringComparison.OrdinalIgnoreCase)) continue;
            var frozen = packet.Uploads.FirstOrDefault(item => item.Kind == "video")?.Asset;
            if (frozen is null) continue;
            var copy = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == frozen.Id && x.Kind == AssetKind.Video.ToString(), cancellationToken);
            if (copy is not null && string.Equals(copy.ContentHash, frozen.ContentHash, StringComparison.OrdinalIgnoreCase) && assets.StoredFileExists(copy.StoragePath)
                && (await probe.ValidateAsync(assets.ResolveContentPath(copy), expectation, cancellationToken)).IsValid)
                return (copy, $"The take's {destination.Terms.Label} copy is already in the library.");
        }

        var work = Path.Combine(Path.GetTempPath(), "framewright-hosted-guide", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var size = string.Create(CultureInfo.InvariantCulture, $"{width}x{height}-{rate}fps");
            var output = Path.Combine(work, $"guide-{size}.mp4");
            var converted = await tools.ConformGuideAsync(assets.ResolveContentPath(take), width, height, rate, frames, output, cancellationToken);
            if (!converted.Success) return (null, converted.Detail);
            var checkedMedia = await probe.ValidateAsync(output, expectation, cancellationToken);
            if (!checkedMedia.IsValid)
                return (null, string.Create(CultureInfo.InvariantCulture, $"The guide conformed for {destination.Terms.Name} did not come out at {width} × {height}, {rate} fps and {frames} frames: {checkedMedia.Detail}"));
            var name = $"{Path.GetFileNameWithoutExtension(take.OriginalFileName)}-{destination.Terms.FileSlug}-{size}.mp4";
            await using var stream = File.OpenRead(output);
            var imported = await assets.ImportGeneratedMediaAsync(stream, name, "video/mp4", stream.Length, AssetKind.Video, cancellationToken, $"Blockout take conformed for {destination.Terms.Name}");
            if (imported.Value is null) return (null, imported.Error ?? "The conformed guide could not be added to the library.");
            return (await db.Assets.AsNoTracking().SingleAsync(x => x.Id == imported.Value.Id, cancellationToken), converted.Detail);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The guide exactly as the destination takes it, or why not: an unrotated MP4 at its size and rate, within its guide lengths.</summary>
    private async Task<string?> CheckGuideAsync(AssetRecord guide, int frames, IHostedVideoDestination destination, CancellationToken cancellationToken)
    {
        var (profile, name) = (destination.Profile, destination.Terms.Name);
        var (width, height, rate) = Size(profile);
        var seconds = frames / (double)rate;
        if (seconds < profile.MinGuideSeconds || seconds > profile.MaxGuideSeconds)
            return string.Create(CultureInfo.InvariantCulture, $"The guide runs {seconds:0.##} seconds; {name} takes a guide of {profile.MinGuideSeconds:0.##} to {profile.MaxGuideSeconds:0.##} seconds. Change the shot's length and render a new take.");
        var path = assets.ResolveContentPath(guide);
        var head = new byte[12];
        await using (var stream = File.OpenRead(path)) _ = await stream.ReadAsync(head, cancellationToken);
        if (Encoding.ASCII.GetString(head, 4, 4) != "ftyp") return $"The guide is not an MP4 file, so it cannot be sent to {destination.Terms.Provider}. Render the take again.";
        var facts = await tools.InspectAsync(path, cancellationToken);
        if (facts is null) return $"Framewright could not inspect the guide, so it was not prepared for {destination.Terms.Provider}.";
        if (facts.Rotation != 0) return $"The guide carries a {facts.Rotation}° rotation; {name} takes an unrotated guide. Render the take again.";
        var media = await probe.ValidateAsync(path, new VideoMediaExpectation(width, height, rate, frames), cancellationToken);
        return media.IsValid ? null : $"The guide is not what {name} takes: {media.Detail}";
    }
}
