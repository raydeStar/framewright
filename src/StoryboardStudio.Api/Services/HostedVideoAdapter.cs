using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// A hosted video destination as a generation adapter: the job, for every
/// destination. It runs only a packet prepared for its destination, only for
/// a job the artist approved, and records every step in the job's ledger
/// before taking the next: uploads, the moment submission began, the
/// provider's video id (before following it), and the archived original. A
/// job that restarts with an id follows it and never submits again; one whose
/// submission began without an id fails honestly rather than risk a second
/// paid take. What comes back is checked against the plan, archived
/// unchanged, and imported muted.
/// </summary>
public abstract class HostedVideoAdapter : IGenerationAdapter, IRecoverableGenerationAdapter, IVideoProfileSource
{
    /// <summary>Off, or without a credential: it plans, and prepares nothing.</summary>
    public const string PlanningOnly = "PlanningOnly";
    private const int PollFailuresBeforeAttention = 3;
    private const int PollFailuresBeforeGivingUp = 20;
    private readonly IHostedVideoTools tools;
    private readonly IVideoMediaProbe probe;

    private protected HostedVideoAdapter(IHostedVideoDestination destination, IHostedVideoTools tools, IVideoMediaProbe probe)
    {
        var profile = destination.Profile;
        // The shared route depends on these: one id for profile, adapter and packet; a fixed size and rate to conform to and check against.
        if (!string.Equals(profile.AdapterId, profile.Id, StringComparison.Ordinal) || profile.Locality != VideoProfileV1.Remote || !profile.FollowsPerformance
            || profile.NativeWidth is not > 0 || profile.NativeHeight is not > 0 || profile.FramesPerSecond <= 0 || profile.MaxPictures < 1)
            throw new InvalidOperationException($"Hosted video destination {profile.Id} must be a remote follow-performance profile with its own id as adapter id, a fixed size and rate, and room for the look.");
        Destination = destination;
        this.tools = tools;
        this.probe = probe;
    }

    public IHostedVideoDestination Destination { get; }

    public VideoProfileV1 DestinationProfile => Destination.Profile;

    private HostedVideoTerms Terms => Destination.Terms;

    private string Ambiguous
        => $"{Terms.Provider} may have received this request, but no video id came back. Framewright did not send it again, so you are not charged twice; check your {Terms.Provider} usage before you try another attempt.";

    public GenerationAdapterSummary Describe()
    {
        var (profile, terms, readiness) = (Destination.Profile, Terms, Destination.Readiness());
        var paid = profile.GuideUsdCentsPerSecond is > 0 || profile.OutputUsdCentsPerSecond is > 0;
        var ready = readiness.Enabled && readiness.CredentialSaved && readiness.EndpointProblem is null;
        var state = !readiness.Enabled || !readiness.CredentialSaved ? PlanningOnly : ready ? "Ready" : "NeedsSetup";
        var detail = !readiness.Enabled ? $"Planning only: {terms.Name} is off. It is a {(paid ? "paid " : "")}hosted route; turn it on in Production setup and save a {terms.Provider} API key to prepare a take. Nothing is uploaded until you approve it."
            : !readiness.CredentialSaved ? $"Planning only: save a {terms.Provider} API key in Production setup to prepare a take. Nothing is uploaded until you approve it."
            : readiness.EndpointProblem is { } problem ? problem
            : $"Uploads the guide and pictures you approve to {terms.Provider}, then follows the job it owns until the take returns.{(paid ? " Paid: each attempt is estimated before you approve it." : "")}";
        return new(profile.Id, profile.Name, "Hosted service", state, detail, ready, [GenerationRoute.FastDraft], [GenerationPurpose.Video], Hosted: true);
    }

    public bool CanResume(string providerRequestId) => Owned(providerRequestId);

    private bool Owned(string remoteId) => remoteId.Length is > 0 and <= 200 && !remoteId.Any(char.IsWhiteSpace) && Destination.CanResume(remoteId);

    public async Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
    {
        var descriptor = Describe();
        if (!descriptor.CanDispatch) throw new GenerationDispatchException(descriptor.Detail);
        var input = context.HostedVideo is { } frozen && string.Equals(frozen.AdapterId, descriptor.Id, StringComparison.OrdinalIgnoreCase)
            ? frozen : throw new GenerationDispatchException($"This packet was not prepared for {Terms.Name}. Nothing was uploaded.");
        var ledger = context.Ledger ?? throw new GenerationDispatchException("This job has no hosted ledger. Nothing was uploaded.");
        if (!await ledger.ApprovedAsync(cancellationToken))
            throw new GenerationDispatchException("Nothing was uploaded: this job has no upload approval. Review what would be uploaded and choose Upload and generate.");
        var session = Destination.Open();
        var provider = Terms.Provider;

        string remoteId;
        var submission = await ledger.SubmissionAsync(cancellationToken);
        if ((context.ExistingProviderRequestId is { Length: > 0 } ? context.ExistingProviderRequestId : submission.RemoteId) is { Length: > 0 } existing)
        {
            // The job owns this id: follow it and never submit again.
            remoteId = existing;
            await context.ReportSubmittedAsync(45, $"Reconnected to {provider} video {existing}; it is not submitted again", existing, cancellationToken);
        }
        else
        {
            if (submission.StartedAt is not null) throw new GenerationDispatchException(Ambiguous, true);
            var files = new List<HostedUploadedFile>();
            for (var index = 0; index < input.Uploads.Count; index++)
            {
                var upload = input.Uploads[index];
                var fileId = await ledger.FindUploadAsync(session.CredentialSlotId, upload.Asset.ContentHash, cancellationToken);
                if (fileId is null)
                {
                    try { fileId = await session.UploadAsync(upload, cancellationToken); }
                    catch (GenerationDispatchException) { throw; }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        throw new GenerationDispatchException($"Uploading the {upload.Role} to {provider} failed before {provider} answered. No video was requested.", true, null, ex);
                    }
                    if (string.IsNullOrWhiteSpace(fileId) || fileId.Length > 200)
                        throw new GenerationDispatchException($"{provider} accepted the {upload.Role} upload but returned no file id. No video was requested.", true);
                    await ledger.RecordUploadAsync(session.CredentialSlotId, upload.Role, upload.Asset.Id, upload.Asset.ContentHash, fileId, cancellationToken);
                }
                files.Add(new(upload, fileId));
                await context.ReportAsync(36 + index, $"Uploaded {upload.Role} {upload.Tag} to {provider} ({index + 1} of {input.Uploads.Count})", cancellationToken);
            }
            // Recorded before the request leaves: from here on, a job without an id is never sent again.
            await ledger.MarkSubmittingAsync(cancellationToken);
            HostedSubmitResult result;
            try { result = await session.SubmitAsync(input, files, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { throw new GenerationDispatchException(Ambiguous, true, null, ex); }
            if (result.Refusal is { } refused) throw new GenerationDispatchException(refused, true);
            if (result.RemoteId is not { } id || !Owned(id)) throw new GenerationDispatchException(Ambiguous, true);
            remoteId = id;
            await ledger.RecordRemoteAsync(remoteId, "submitted", null, cancellationToken);
            await context.ReportSubmittedAsync(45, $"Submitted to {provider} · waiting for {provider}", remoteId, cancellationToken);
        }

        await FollowAsync(session, remoteId, context, ledger, cancellationToken);
        return await ImportAsync(session, remoteId, input, ledger, cancellationToken);
    }

    private async Task FollowAsync(IHostedVideoSession session, string remoteId, GenerationExecutionContext context, IHostedJobLedger ledger, CancellationToken cancellationToken)
    {
        var provider = Terms.Provider;
        var interval = session.PollInterval;
        var deadline = DateTimeOffset.UtcNow + session.MaxWait;
        var failures = 0;
        string? lastStatus = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HostedPollResult answer;
            try { answer = await session.PollAsync(remoteId, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { answer = HostedPollResult.Unreadable; }
            var wait = interval;
            switch (answer.Kind)
            {
                case HostedPollKind.Throttled:
                    wait = answer.Wait > interval ? answer.Wait : interval;
                    break;
                case HostedPollKind.Stopped:
                    throw new GenerationDispatchException(answer.Detail ?? $"{provider} stopped answering about video {remoteId}. Framewright did not submit it again.", true, remoteId);
                case HostedPollKind.Status when answer.Status is { Length: > 0 } status:
                    failures = 0;
                    if (!string.Equals(status, lastStatus, StringComparison.Ordinal))
                    {
                        await ledger.RecordRemoteAsync(remoteId, status, answer.Usage, cancellationToken);
                        lastStatus = status;
                    }
                    switch (answer.State)
                    {
                        case HostedRemoteState.Completed:
                            if (answer.Usage is not null) await ledger.RecordRemoteAsync(remoteId, status, answer.Usage, cancellationToken);
                            return;
                        case HostedRemoteState.Failed:
                            throw new GenerationDispatchException($"{provider} reports video {remoteId} failed{HostedVideoText.Reason(answer.Error)}. Nothing was imported.", true, remoteId);
                        case HostedRemoteState.Expired:
                            throw new GenerationDispatchException($"{provider} reports video {remoteId} expired before Framewright downloaded it. Nothing was imported.", true, remoteId);
                        case HostedRemoteState.Cancelled:
                            throw new GenerationDispatchException($"{provider} reports video {remoteId} {status}{HostedVideoText.Reason(answer.Error)}. Nothing was imported.", true, remoteId);
                    }
                    // Shown as the provider gives it: progress may stay at zero until the take is done.
                    var progress = answer.Progress is { } percent ? 45 + (int)Math.Round(Math.Clamp(percent, 0, 100) * 0.35) : 45;
                    await context.ReportAsync(progress, $"{provider}: {status}{(answer.Progress is { } shown ? string.Create(CultureInfo.InvariantCulture, $" · {shown:0}%") : "")}", cancellationToken);
                    await context.ReportAttentionAsync(null, cancellationToken);
                    break;
                default:
                    failures++;
                    break;
            }
            if (failures >= PollFailuresBeforeGivingUp)
                throw new GenerationDispatchException($"{provider}'s answers about video {remoteId} could not be read {failures} times in a row. Framewright stopped following it and did not submit it again.", true, remoteId);
            if (failures >= PollFailuresBeforeAttention)
                await context.ReportAttentionAsync($"{provider} has not answered clearly about video {remoteId} for {failures} checks. Still following it; nothing was submitted again.", cancellationToken);
            if (DateTimeOffset.UtcNow > deadline)
                throw new GenerationDispatchException($"{provider} video {remoteId} did not finish in time. Framewright stopped following it and did not submit it again.", true, remoteId);
            await Task.Delay(wait, cancellationToken);
        }
    }

    private async Task<GenerationAdapterOutput> ImportAsync(IHostedVideoSession session, string remoteId, HostedVideoInput input, IHostedJobLedger ledger, CancellationToken cancellationToken)
    {
        var provider = Terms.Provider;
        var work = Path.Combine(Path.GetTempPath(), "framewright-hosted", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var original = Path.Combine(work, "original.mp4");
        var editing = Path.Combine(work, "editing.mp4");
        try
        {
            await using (var file = File.Create(original))
            await using (var bounded = new BoundedWriteStream(file, AssetStore.MaxMediaBytes,
                () => new GenerationDispatchException($"{provider}'s file for video {remoteId} is larger than Framewright accepts.", true, remoteId)))
            {
                try { await session.FetchAsync(remoteId, bounded, cancellationToken); }
                catch (GenerationDispatchException) { throw; }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    throw new GenerationDispatchException($"{provider} finished video {remoteId} but its file could not be downloaded. Nothing was submitted again.", true, remoteId, ex);
                }
            }

            // Checked locally before anything is imported: an MP4 of H.264 at the size, rate and length the plan promised.
            var expectation = new VideoMediaExpectation(input.Width, input.Height, input.FramesPerSecond, input.OutputFrames);
            var head = new byte[12];
            await using (var stream = File.OpenRead(original)) _ = await stream.ReadAsync(head, cancellationToken);
            if (Encoding.ASCII.GetString(head, 4, 4) != "ftyp")
                throw new GenerationDispatchException($"{provider}'s file for video {remoteId} is not an MP4. Nothing was imported.", true, remoteId);
            var facts = await tools.InspectAsync(original, cancellationToken)
                ?? throw new GenerationDispatchException($"Framewright could not inspect {provider}'s file for video {remoteId}. Nothing was imported.", true, remoteId);
            if (!string.Equals(facts.VideoCodec, "h264", StringComparison.OrdinalIgnoreCase))
                throw new GenerationDispatchException($"{provider}'s file for video {remoteId} is {facts.VideoCodec ?? "not a readable video"}, not H.264. Nothing was imported.", true, remoteId);
            if (facts.Rotation != 0)
                throw new GenerationDispatchException($"{provider}'s file for video {remoteId} carries a {facts.Rotation}° rotation. Nothing was imported.", true, remoteId);
            var checkedOriginal = await probe.ValidateAsync(original, expectation, cancellationToken);
            if (!checkedOriginal.IsValid)
                throw new GenerationDispatchException($"{provider}'s take did not match the plan: {checkedOriginal.Detail} Nothing was imported.", true, remoteId);

            var name = $"{input.ShotCode.ToLowerInvariant()}-{Terms.FileSlug}-{HostedVideoText.Short(remoteId)}";
            await ledger.ArchiveOriginalAsync(original, $"{name}-original.mp4", cancellationToken);
            var muted = await tools.StripAudioAsync(original, editing, cancellationToken);
            if (!muted.Success) throw new GenerationDispatchException($"{muted.Detail} The original is archived; the take was not imported for editing.", true, remoteId);
            var editingFacts = await tools.InspectAsync(editing, cancellationToken);
            if (editingFacts is null || editingFacts.HasAudio)
                throw new GenerationDispatchException($"The editing copy still carries {provider}'s sound. The original is archived; the take was not imported for editing.", true, remoteId);
            var checkedEditing = await probe.ValidateAsync(editing, expectation, cancellationToken);
            if (!checkedEditing.IsValid)
                throw new GenerationDispatchException($"The muted editing copy did not keep the picture: {checkedEditing.Detail}", true, remoteId);
            var content = new FileStream(editing, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81_920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            return new GenerationAdapterOutput(content, $"{name}.mp4", "video/mp4", true, remoteId, AssetKind.Video);
        }
        finally
        {
            try { if (File.Exists(original)) File.Delete(original); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

/// <summary>The adapter for one registered destination; see <see cref="HostedVideoRegistration"/>.</summary>
public sealed class HostedVideoAdapter<TDestination>(TDestination destination, IHostedVideoTools tools, IVideoMediaProbe probe)
    : HostedVideoAdapter(destination, tools, probe) where TDestination : class, IHostedVideoDestination;

internal static class HostedVideoText
{
    /// <summary>A provider's own reason, as one clean line: from a JSON error or plain text, without control characters, bounded.</summary>
    public static string Reason(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string? message = text;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            message = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error)
                ? error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var inner) ? inner.GetString() : error.ValueKind == JsonValueKind.String ? error.GetString() : null
                : root.ValueKind == JsonValueKind.String ? root.GetString() : null;
        }
        catch (JsonException) { }
        if (string.IsNullOrWhiteSpace(message)) return "";
        var clean = new string(message.Where(character => !char.IsControl(character)).ToArray()).Trim();
        return ": " + (clean.Length <= 300 ? clean : clean[..300] + "...");
    }

    /// <summary>The tail of a provider id, safe in a file name.</summary>
    public static string Short(string id)
    {
        var safe = new string(id.Where(char.IsAsciiLetterOrDigit).ToArray());
        return safe.Length <= 12 ? safe : safe[^12..];
    }
}

/// <summary>Refuses to write past a limit, so a provider's file cannot fill the disk however it arrives.</summary>
internal sealed class BoundedWriteStream(Stream inner, long limit, Func<Exception> tooLarge) : Stream
{
    private long written;

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => written;
    public override long Position { get => written; set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count)
    {
        Count(count);
        inner.Write(buffer, offset, count);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Count(buffer.Length);
        return inner.WriteAsync(buffer, cancellationToken);
    }

    private void Count(int count)
    {
        written += count;
        if (written > limit) throw tooLarge();
    }
}

public sealed record HostedSubmission(DateTimeOffset? StartedAt, string? RemoteId);

/// <summary>
/// What a hosted job records about itself while it runs, in the job's own
/// project: its approval, the files it uploaded, when submission began, the
/// provider's id and status, and the archived original.
/// </summary>
public interface IHostedJobLedger
{
    Task<bool> ApprovedAsync(CancellationToken cancellationToken);
    Task<string?> FindUploadAsync(string credentialSlotId, string contentHash, CancellationToken cancellationToken);
    Task RecordUploadAsync(string credentialSlotId, string role, Guid assetId, string contentHash, string remoteFileId, CancellationToken cancellationToken);
    /// <summary>When submission began and the provider's id, if it gave one: whatever the job record says.</summary>
    Task<HostedSubmission> SubmissionAsync(CancellationToken cancellationToken);
    Task MarkSubmittingAsync(CancellationToken cancellationToken);
    Task RecordRemoteAsync(string remoteId, string status, string? actualUsageJson, CancellationToken cancellationToken);
    Task<Guid> ArchiveOriginalAsync(string path, string fileName, CancellationToken cancellationToken);
}

internal sealed class HostedJobLedger(StudioDbContext db, AssetStore assets, JobRecord job, GenerationManifestRecord manifest, HostedVideoTerms terms, TimeProvider clock) : IHostedJobLedger
{
    private static readonly TimeSpan ReuseWindow = TimeSpan.FromHours(24);
    private string Provider => terms.Provider;

    public Task<bool> ApprovedAsync(CancellationToken cancellationToken)
        => db.HostedVideoApprovals.AnyAsync(x => x.JobId == job.Id && x.ManifestId == manifest.Id && x.ManifestHash == manifest.ManifestHash, cancellationToken);

    /// <summary>A file this project already uploaded with the same credential, recently: never another project's or account's.</summary>
    public async Task<string?> FindUploadAsync(string credentialSlotId, string contentHash, CancellationToken cancellationToken)
    {
        var earlier = await db.HostedProviderFiles.AsNoTracking()
            .Where(x => x.ProjectId == manifest.ProjectId && x.Provider == Provider && x.CredentialSlotId == credentialSlotId && x.ContentHash == contentHash)
            .ToListAsync(cancellationToken);
        var since = clock.GetUtcNow() - ReuseWindow;
        return earlier.Where(x => x.UploadedAt >= since).OrderByDescending(x => x.UploadedAt).Select(x => x.RemoteFileId).FirstOrDefault();
    }

    public async Task RecordUploadAsync(string credentialSlotId, string role, Guid assetId, string contentHash, string remoteFileId, CancellationToken cancellationToken)
    {
        db.HostedProviderFiles.Add(new HostedProviderFileRecord
        {
            Id = Guid.NewGuid(), ProjectId = manifest.ProjectId, ManifestId = manifest.Id, JobId = job.Id, Provider = Provider,
            CredentialSlotId = credentialSlotId, Role = role, AssetId = assetId, ContentHash = contentHash, RemoteFileId = remoteFileId,
            UploadedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<HostedSubmission> SubmissionAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        return new(run.SubmissionStartedAt, run.RemoteVideoId);
    }

    public async Task MarkSubmittingAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.SubmissionStartedAt = clock.GetUtcNow();
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordRemoteAsync(string remoteId, string status, string? actualUsageJson, CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.RemoteVideoId = remoteId;
        run.RemoteStatus = status.Length <= 64 ? status : status[..64];
        if (actualUsageJson is not null) run.ActualUsageJson = actualUsageJson.Length <= 4_000 ? actualUsageJson : actualUsageJson[..4_000];
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> ArchiveOriginalAsync(string path, string fileName, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var imported = await assets.ImportGeneratedMediaAsync(stream, fileName, "video/mp4", stream.Length, AssetKind.Video, cancellationToken,
            $"{terms.Name} original, archived unchanged with its sound");
        if (imported.Value is null) throw new GenerationDispatchException(imported.Error ?? $"{Provider}'s original could not be archived in the library.", true, job.ProviderRequestId);
        var run = await RunAsync(cancellationToken);
        run.OriginalAssetId = imported.Value.Id;
        run.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return imported.Value.Id;
    }

    internal async Task RecordEditingAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var run = await RunAsync(cancellationToken);
        run.EditingAssetId = assetId;
        run.UpdatedAt = clock.GetUtcNow();
    }

    private async Task<HostedVideoRunRecord> RunAsync(CancellationToken cancellationToken)
    {
        var run = await db.HostedVideoRuns.SingleOrDefaultAsync(x => x.JobId == job.Id, cancellationToken);
        if (run is not null) return run;
        run = new HostedVideoRunRecord { JobId = job.Id, ProjectId = manifest.ProjectId, ShotId = manifest.ShotId, ManifestId = manifest.Id, Provider = Provider, UpdatedAt = clock.GetUtcNow() };
        db.HostedVideoRuns.Add(run);
        return run;
    }
}

/// <summary>What a hosted route checks in a file before it is sent and after it returns.</summary>
public sealed record HostedVideoFacts(string? Container, string? VideoCodec, int Rotation, bool HasAudio);

/// <summary>The FFmpeg work every hosted route needs: inspect, conform a guide, and mute a returned take.</summary>
public interface IHostedVideoTools
{
    Task<HostedVideoFacts?> InspectAsync(string path, CancellationToken cancellationToken);
    Task<VideoDeliveryConversion> ConformGuideAsync(string sourcePath, int width, int height, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken);
    Task<VideoDeliveryConversion> StripAudioAsync(string sourcePath, string outputPath, CancellationToken cancellationToken);
}

internal sealed class FfmpegHostedVideoTools(IConfiguration configuration) : IHostedVideoTools
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public async Task<HostedVideoFacts?> InspectAsync(string path, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        var ffprobe = ffmpeg is null ? MediaTools.FindOnPath("ffprobe")
            : Path.Combine(Path.GetDirectoryName(ffmpeg) ?? "", OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe") is { } sibling && File.Exists(sibling) ? sibling : MediaTools.FindOnPath("ffprobe");
        if (ffprobe is null || !File.Exists(path)) return null;
        var (exit, output, _) = await RunAsync(ffprobe, ["-v", "error", "-show_entries", "stream=codec_type,codec_name:stream_side_data=rotation:format=format_name", "-of", "json", path], cancellationToken);
        if (exit != 0) return null;
        try
        {
            using var document = JsonDocument.Parse(output);
            var streams = document.RootElement.TryGetProperty("streams", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToArray() : [];
            var video = streams.FirstOrDefault(item => item.TryGetProperty("codec_type", out var type) && type.GetString() == "video");
            var rotation = 0;
            if (video.ValueKind == JsonValueKind.Object && video.TryGetProperty("side_data_list", out var side) && side.ValueKind == JsonValueKind.Array)
                foreach (var item in side.EnumerateArray())
                    if (item.TryGetProperty("rotation", out var value) && value.TryGetInt32(out var degrees)) rotation = degrees;
            var container = document.RootElement.TryGetProperty("format", out var format) && format.TryGetProperty("format_name", out var name) ? name.GetString() : null;
            return new(container, video.ValueKind == JsonValueKind.Object && video.TryGetProperty("codec_name", out var codec) ? codec.GetString() : null,
                rotation, streams.Any(item => item.TryGetProperty("codec_type", out var type) && type.GetString() == "audio"));
        }
        catch (JsonException) { return null; }
    }

    public async Task<VideoDeliveryConversion> ConformGuideAsync(string sourcePath, int width, int height, int framesPerSecond, int frameCount, string outputPath, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        if (ffmpeg is null) return new(false, "FFmpeg was not found. Install it on PATH or set Studio:Tools:FfmpegPath so the guide can be conformed for the hosted route.");
        var (exit, _, error) = await RunAsync(ffmpeg,
        [
            "-y", "-loglevel", "error", "-i", sourcePath,
            "-vf", string.Create(CultureInfo.InvariantCulture, $"fps={framesPerSecond},scale={width}:{height}:flags=lanczos,setsar=1"),
            "-frames:v", frameCount.ToString(CultureInfo.InvariantCulture),
            "-an", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:v", "+bitexact",
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p", "-threads", "1", "-movflags", "+faststart",
            outputPath,
        ], cancellationToken);
        return exit == 0 && File.Exists(outputPath)
            ? new(true, string.Create(CultureInfo.InvariantCulture, $"Conformed to {width} × {height} at {framesPerSecond} fps, {frameCount} frames, silent."))
            : new(false, $"FFmpeg could not conform the guide for the hosted route: {Bound(error)}");
    }

    public async Task<VideoDeliveryConversion> StripAudioAsync(string sourcePath, string outputPath, CancellationToken cancellationToken)
    {
        var ffmpeg = MediaTools.ResolveFfmpeg(configuration);
        if (ffmpeg is null) return new(false, "FFmpeg was not found, so the returned sound could not be removed from the editing copy.");
        var (exit, _, error) = await RunAsync(ffmpeg,
            ["-y", "-loglevel", "error", "-i", sourcePath, "-map", "0:v:0", "-c:v", "copy", "-an", "-map_metadata", "-1", "-fflags", "+bitexact", outputPath], cancellationToken);
        return exit == 0 && File.Exists(outputPath) ? new(true, "Muted copy made; the picture is unchanged.") : new(false, $"FFmpeg could not mute the editing copy: {Bound(error)}");
    }

    private static async Task<(int Exit, string Output, string Error)> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo { FileName = executable, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) return (-1, "", "could not be started");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested) throw;
            return (-1, "", "timed out after five minutes");
        }
    }

    private static string Bound(string text) => text.Length <= 1_000 ? text.Trim() : text[..1_000] + "...";
}
