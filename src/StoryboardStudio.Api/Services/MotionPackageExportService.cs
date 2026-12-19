using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// G02 · motion packages. An approved motion candidate is exported as a
/// <c>framewright.motion-package/1</c> folder a game engine imports: the
/// compiler builds the Unreal-target FBX files, the exact events and the
/// contact's weight curve (that is compiler work, asked for through its
/// <c>motion-package</c> stage); this service decides what goes in, freezes
/// it, owns one compiler run per export, verifies the folder it gets back
/// file by file and records it.
/// <para>
/// An export is immutable. The same inputs return the same export, so the same
/// package and hashes; any changed input makes a new export with the next
/// revision of its clip. Only an approved attempt whose clip, candidate file
/// and receipt are still the ones approved can be exported. The browser is told
/// package-relative paths, hashes and words; it downloads the folder as a zip.
/// This is separate from shipping: shipments and their v1 bundles are untouched.
/// </para>
/// </summary>
public sealed partial class MotionPackageExportService(
    StudioDbContext db,
    IProjectScope projectScope,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ICompilerGateway compiler,
    AssetStore assets,
    MotionPackageExportSignal queue,
    TimeProvider timeProvider)
{
    public const string Stage = "motion-package";
    public const string RequestSchema = "reference-asset-compiler.motion-package-request.v1";
    public const string ReceiptSchema = "reference-asset-compiler.motion-package-receipt.v1";
    public const string PackageSchema = "framewright.motion-package/1";
    public const string Manifest = "motion-package.json";
    private const string LibrarySection = "Integrations:ReferenceAssetCompiler:MotionLibraries";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    public static readonly string[] ChoosableKinds = ["gameplay", "audio", "fx"];

    public static class States
    {
        public const string Queued = "Queued";
        public const string Running = "Running";
        public const string Completed = "Completed";
        public const string Refused = "Refused";
        public const string Failed = "Failed";
        public const string Interrupted = "Interrupted";
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex IdPattern();
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex NamePattern();
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_.-]{0,63}$")]
    private static partial Regex EventNamePattern();
    [GeneratedRegex("^[A-Za-z0-9_.-]{1,96}$")]
    private static partial Regex PathSegment();
    [GeneratedRegex(@"(^[A-Za-z]:[\\/])|(^\\\\)|([\\/](Users|home|Documents and Settings)[\\/])", RegexOptions.IgnoreCase)]
    private static partial Regex PrivateText();

    private string Root => Path.Combine(StudioPaths.ResolveDataRoot(configuration, environment), "motion-packages");

    private string Directory(Guid id) => Path.Combine(Root, id.ToString("N"));

    private MotionLibraryOptions[] Libraries() =>
        configuration.GetSection(LibrarySection).Get<MotionLibraryOptions[]>()?.Where(x => !string.IsNullOrWhiteSpace(x.Id)).ToArray() ?? [];

    /// <summary>One event of the approved attempt, with its exact time in the clip and the kind it must have, if any.</summary>
    internal sealed record SourceEvent(string Name, long Numerator, long Denominator, string? FixedKind);

    /// <summary>Everything an export is made from, read from the approved attempt as it is now.</summary>
    internal sealed record Source(
        MotionCandidateRecord Attempt, string ReceiptPath, string CandidatePath, MotionLibraryOptions Library,
        string LicenseEvidenceSha256, string SkeletonProfile, string WeightCurve, string DefaultClipName, SourceEvent[] Events);

    // ---- Reading: what can be exported, and what was. ----

    /// <summary>
    /// What this approved attempt can be exported as, and every export made from
    /// it, newest first. Describing the compiler starts a process, so the panel
    /// asks once per opening.
    /// </summary>
    public async Task<RepositoryResult<MotionPackageExportsSummary>> ExportsAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var attempt = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (attempt is null) return RepositoryResult<MotionPackageExportsSummary>.NotFound();
        var (source, problem) = await SourceAsync(attempt, cancellationToken);
        (bool Available, string? Unavailable, string? Version) described = source is null ? (false, null, null) : await CompilerAsync(cancellationToken);
        var (available, unavailable, version) = described;
        var rows = await db.MotionPackageExports.AsNoTracking().Where(x => x.AttemptId == attemptId).ToArrayAsync(cancellationToken);
        var packages = rows.OrderByDescending(x => x.Revision).ThenByDescending(x => x.CreatedAt).Select(x => Describe(x, false)).ToArray();
        // The last export's choices are the next one's starting point.
        var last = rows.OrderByDescending(x => x.CreatedAt).FirstOrDefault();
        var chosen = last is null ? [] : Read<MotionPackageEventSummary[]>(last.EventsJson).ToDictionary(x => x.Name, x => x.Kind, StringComparer.Ordinal);
        var events = source?.Events.Select(x => Event(x, x.FixedKind ?? (chosen.TryGetValue(x.Name, out var kind) && ChoosableKinds.Contains(kind) ? kind : "gameplay"))).ToArray() ?? [];
        return RepositoryResult<MotionPackageExportsSummary>.Ok(new MotionPackageExportsSummary(
            attempt.Id, attempt.Number, source is not null && available, problem ?? unavailable, version,
            last?.ClipName ?? source?.DefaultClipName ?? "", source?.SkeletonProfile ?? "", source?.Library.LicenseId.Trim() ?? "",
            source?.WeightCurve ?? "", events, ChoosableKinds, packages));
    }

    public async Task<RepositoryResult<MotionPackageSummary>> GetAsync(Guid exportId, CancellationToken cancellationToken)
    {
        var row = await db.MotionPackageExports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        return row is null ? RepositoryResult<MotionPackageSummary>.NotFound() : RepositoryResult<MotionPackageSummary>.Ok(Describe(row, false));
    }

    /// <summary>
    /// Freezes one export and hands it to the runner. The same idempotency key
    /// returns the same export; the same inputs return the export already made
    /// from them. Refuses an attempt that is not approved, a clip that is no
    /// longer the one approved and an unavailable compiler, and queues nothing then.
    /// </summary>
    public async Task<RepositoryResult<MotionPackageSummary>> CreateAsync(Guid attemptId, CreateMotionPackageRequest request, CancellationToken cancellationToken)
    {
        var key = request.IdempotencyKey?.Trim() ?? "";
        if (key.Length is < 8 or > 128) return RepositoryResult<MotionPackageSummary>.Invalid("A motion package request needs an idempotency key of 8 to 128 characters.");
        var requestHash = MotionCandidateRequests.Hash([
            attemptId.ToString(), request.ClipName?.Trim() ?? "",
            .. (request.EventKinds ?? []).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}={x.Value}"),
        ]);
        var earlier = await db.MotionPackageExports.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (earlier is not null)
            return earlier.AttemptId == attemptId && earlier.RequestHash == requestHash
                ? RepositoryResult<MotionPackageSummary>.Ok(Describe(earlier, true))
                : RepositoryResult<MotionPackageSummary>.Conflict("That idempotency key already belongs to a different motion package.");

        var attempt = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attemptId, cancellationToken);
        if (attempt is null) return RepositoryResult<MotionPackageSummary>.NotFound();
        var (source, problem) = await SourceAsync(attempt, cancellationToken);
        if (source is null) return RepositoryResult<MotionPackageSummary>.Conflict(problem!);

        var clipName = string.IsNullOrWhiteSpace(request.ClipName) ? source.DefaultClipName : request.ClipName.Trim();
        if (!NamePattern().IsMatch(clipName))
            return RepositoryResult<MotionPackageSummary>.Invalid("A clip name in a game engine starts with a letter and uses only letters, digits and underscores, at most 64.");
        var clipId = clipName.ToLowerInvariant().Replace('_', '-');
        var kinds = request.EventKinds ?? [];
        foreach (var name in kinds.Keys)
            if (source.Events.All(x => x.Name != name))
                return RepositoryResult<MotionPackageSummary>.Invalid($"Attempt {attempt.Number}'s clip has no event {name}; only its own events go into the package.");
        var events = new List<MotionPackageEventSummary>();
        foreach (var item in source.Events)
        {
            var asked = kinds.TryGetValue(item.Name, out var value) ? value?.Trim() : null;
            if (item.FixedKind is { } fixedKind)
            {
                if (asked is not null && asked != fixedKind)
                    return RepositoryResult<MotionPackageSummary>.Invalid(
                        $"{item.Name} is where the contact {(fixedKind == "contact_open" ? "opens" : "closes")}, so its kind is {fixedKind}.");
                events.Add(Event(item, fixedKind));
                continue;
            }
            if (asked is not null && !ChoosableKinds.Contains(asked))
                return RepositoryResult<MotionPackageSummary>.Invalid($"An event's kind is gameplay, audio or fx; {item.Name} was given {asked}.");
            events.Add(Event(item, asked ?? "gameplay"));
        }

        var library = source.Library;
        var inputsHash = MotionCandidateRequests.Hash([
            PackageSchema, RequestSchema, attempt.Id.ToString(), attempt.ClipContentHash!, attempt.ReceiptSha256!,
            library.Id, library.Sha256.Trim().ToLowerInvariant(), library.LicenseId.Trim(), source.LicenseEvidenceSha256,
            source.SkeletonProfile, source.WeightCurve, clipId, clipName,
            .. events.Select(x => $"{x.Name}|{x.Kind}|{x.Numerator}/{x.Denominator}"),
        ]);
        var made = await db.MotionPackageExports.AsNoTracking()
            .Where(x => x.AttemptId == attemptId && x.InputsHash == inputsHash
                        && (x.State == States.Completed || x.State == States.Queued || x.State == States.Running))
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(cancellationToken);
        if (made is not null) return RepositoryResult<MotionPackageSummary>.Ok(Describe(made, true));
        var busy = await db.MotionPackageExports.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AttemptId == attemptId && (x.State == States.Queued || x.State == States.Running), cancellationToken);
        if (busy is not null)
            return RepositoryResult<MotionPackageSummary>.Conflict($"Revision {busy.Revision} of {busy.ClipName} is still being packaged. Wait for it before asking for another.");

        var (available, unavailable, _) = await CompilerAsync(cancellationToken);
        if (!available) return RepositoryResult<MotionPackageSummary>.Unavailable(unavailable ?? "The compiler cannot make motion packages here.");

        var revision = (await db.MotionPackageExports.Where(x => x.ClipId == clipId).MaxAsync(x => (int?)x.Revision, cancellationToken) ?? 0) + 1;
        var id = Guid.NewGuid();
        var now = timeProvider.GetUtcNow();
        var packageId = $"fw-{attemptId:N}"[..15] + $"-r{revision}";
        var requestId = $"framewright-{id:N}-motion-package";
        var evidence = library.LicenseEvidencePath;
        var compilerRequest = new JsonObject
        {
            ["schema"] = RequestSchema,
            ["request_id"] = requestId,
            ["package_id"] = packageId,
            ["created"] = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["skeleton_profile"] = source.SkeletonProfile,
            ["interaction"] = new JsonObject
            {
                ["receipt"] = new JsonObject { ["path"] = source.ReceiptPath, ["sha256"] = attempt.ReceiptSha256 },
            },
            ["clip"] = new JsonObject
            {
                ["id"] = clipId,
                ["name"] = clipName,
                ["revision"] = revision,
                ["weight_curve"] = source.WeightCurve,
                ["events"] = new JsonArray([.. events.Select(x => (JsonNode)new JsonObject
                {
                    ["name"] = x.Name, ["kind"] = x.Kind,
                    ["time"] = new JsonObject { ["numerator"] = x.Numerator, ["denominator"] = x.Denominator },
                })]),
            },
            ["license"] = new JsonObject
            {
                ["id"] = library.LicenseId.Trim(),
                ["evidence"] = new JsonObject { ["path"] = evidence, ["sha256"] = source.LicenseEvidenceSha256 },
            },
            // Travels inside the package: identifiers and hashes only, no names, notes or paths.
            ["provenance"] = new JsonObject
            {
                ["schema"] = "framewright.motion-package-provenance/1",
                ["producer"] = "Framewright",
                ["export_id"] = id.ToString("N"),
                ["inputs_sha256"] = inputsHash,
                ["revision"] = revision,
                ["attempt"] = new JsonObject
                {
                    ["id"] = attempt.Id.ToString("N"),
                    ["number"] = attempt.Number,
                    ["decision"] = attempt.Decision,
                    ["decided_at"] = attempt.DecidedAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                    ["interaction_request_id"] = attempt.InteractionRequestId,
                    ["interaction_receipt_sha256"] = attempt.ReceiptSha256,
                    ["clip_content_sha256"] = attempt.ClipContentHash,
                },
                ["library"] = new JsonObject
                {
                    ["id"] = library.Id,
                    ["sha256"] = library.Sha256.Trim().ToLowerInvariant(),
                    ["license_id"] = library.LicenseId.Trim(),
                },
                ["human_approved_in"] = "Framewright: the artist approved the motion candidate; the compiler records no approval.",
            },
        };
        var directory = Directory(id);
        System.IO.Directory.CreateDirectory(directory);
        var requestBytes = JsonSerializer.SerializeToUtf8Bytes(compilerRequest, Indented);
        await File.WriteAllBytesAsync(Path.Combine(directory, "request.json"), requestBytes, cancellationToken);

        var record = new MotionPackageExportRecord
        {
            Id = id, ProjectId = projectScope.ProjectId, AttemptId = attempt.Id, SceneId = attempt.SceneId, InstanceId = attempt.InstanceId,
            AttemptNumber = attempt.Number, State = States.Queued, Progress = "Queued for the compiler.", Version = 1,
            RequestId = requestId, IdempotencyKey = key, RequestHash = requestHash, InputsHash = inputsHash,
            PackageId = packageId, ClipId = clipId, ClipName = clipName, Revision = revision,
            SkeletonProfile = source.SkeletonProfile, LicenseId = library.LicenseId.Trim(), WeightCurve = source.WeightCurve,
            EventsJson = JsonSerializer.Serialize(events, Json),
            ClipContentHash = attempt.ClipContentHash!, AttemptReceiptSha256 = attempt.ReceiptSha256!,
            RequestJson = Encoding.UTF8.GetString(requestBytes),
            CreatedAt = now, UpdatedAt = now,
        };
        db.MotionPackageExports.Add(record);
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = "MotionPackageQueued", TargetType = "MotionPackageExport", TargetId = id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { attemptId, attempt.Number, packageId, clipId, revision, inputsHash, requestId }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            TryDelete(directory);
            var raced = await db.MotionPackageExports.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
            return raced is not null && raced.RequestHash == requestHash && raced.AttemptId == attemptId
                ? RepositoryResult<MotionPackageSummary>.Ok(Describe(raced, true))
                : RepositoryResult<MotionPackageSummary>.Conflict("Another package of this clip was asked for at the same moment. Reopen the list and try again.");
        }
        queue.Enqueue(projectScope.ProjectId, id);
        return RepositoryResult<MotionPackageSummary>.Ok(Describe(record, false));
    }

    /// <summary>
    /// The package as a zip, rebuilt from the recorded folder: the same bytes
    /// every time. Every file is checked against the hash it was recorded with
    /// first, so a changed folder is refused, never handed over.
    /// </summary>
    public async Task<RepositoryResult<(byte[] Zip, string FileName)>> DownloadAsync(Guid exportId, CancellationToken cancellationToken)
    {
        var row = await db.MotionPackageExports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        if (row is null) return RepositoryResult<(byte[], string)>.NotFound();
        if (row.State != States.Completed || row.FilesJson is null)
            return RepositoryResult<(byte[], string)>.Conflict($"Revision {row.Revision} of {row.ClipName} is {row.State.ToLowerInvariant()}; only a finished package is downloaded.");
        var files = Read<MotionPackageFileSummary[]>(row.FilesJson);
        var package = Path.Combine(Directory(row.Id), "package");
        var stamp = new DateTimeOffset((row.CompletedAt ?? row.CreatedAt).UtcDateTime.Year < 1980 ? new DateTime(1980, 1, 1) : (row.CompletedAt ?? row.CreatedAt).UtcDateTime, TimeSpan.Zero);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files.OrderBy(x => x.Path, StringComparer.Ordinal))
            {
                var path = Inside(package, file.Path);
                byte[] bytes;
                try { bytes = path is null ? [] : await File.ReadAllBytesAsync(path, cancellationToken); }
                catch (IOException) { bytes = []; }
                if (path is null || bytes.LongLength != file.Bytes || Sha(bytes) != file.Sha256)
                    return RepositoryResult<(byte[], string)>.Conflict($"{file.Path} no longer matches the package as it was recorded. Export the clip again.");
                var entry = zip.CreateEntry($"{row.PackageId}/{file.Path}", CompressionLevel.Optimal);
                entry.LastWriteTime = stamp;
                await using var stream = entry.Open();
                await stream.WriteAsync(bytes, cancellationToken);
            }
        }
        return RepositoryResult<(byte[], string)>.Ok((buffer.ToArray(), $"{row.PackageId}.zip"));
    }

    // ---- The runner's side: one owned export, run once, delivered once. ----

    internal async Task RunAsync(Guid exportId, CancellationToken cancellationToken)
    {
        var row = await db.MotionPackageExports.SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        if (row is null || row.State != States.Queued) return;
        // Running is written before the compiler starts, so a restart knows this
        // export may have reached it and never starts it again.
        if (!await MoveAsync(row, States.Running, "The compiler is building the package: motion-package.", cancellationToken)) return;
        var attempt = await db.MotionCandidates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == row.AttemptId, cancellationToken);
        (Source? Source, string? Problem) read = attempt is null ? (null, "the motion candidate is gone.") : await SourceAsync(attempt, cancellationToken);
        var (source, problem) = read;
        if (source is null || attempt!.ClipContentHash != row.ClipContentHash || attempt.ReceiptSha256 != row.AttemptReceiptSha256)
        {
            await FinishAsync(row, States.Failed,
                failure: $"The approved candidate changed after this package was asked for, so nothing was sent: {problem ?? "its clip or receipt is not the one frozen."}",
                cancellationToken: cancellationToken);
            return;
        }
        var directory = Directory(row.Id);
        var run = await compiler.RunStageAsync(Stage, Path.Combine(directory, "request.json"), Path.Combine(directory, "package"),
            Path.Combine(directory, "receipt.json"), cancellationToken);
        if (!run.Ok)
        {
            // A stage that never started is a failure of this workstation; one
            // that ran and said no is the compiler's refusal, in its own words.
            if (run.ExitCode < 0)
                await FinishAsync(row, States.Failed, failure: $"The compiler could not be run: {Scrub(run.Error ?? "it did not start.")}", cancellationToken: cancellationToken);
            else
                await FinishAsync(row, States.Refused, refusal: Scrub(run.Error ?? "The compiler refused to build the package."), cancellationToken: cancellationToken);
            return;
        }
        await DeliverAsync(row.Id, adopted: false, run.ReceiptJson, cancellationToken);
    }

    /// <summary>
    /// Checks the compiler's receipt and then the package folder itself, file by
    /// file, before the export is completed. A second delivery finds it finished
    /// and changes nothing.
    /// </summary>
    internal async Task DeliverAsync(Guid exportId, bool adopted, string? reportedReceipt, CancellationToken cancellationToken)
    {
        var row = await db.MotionPackageExports.SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        if (row is null || row.State != States.Running) return;
        var directory = Directory(row.Id);
        var report = Path.Combine(directory, "receipt.json");
        var receiptBytes = File.Exists(report) ? await File.ReadAllBytesAsync(report, cancellationToken)
            : reportedReceipt is null ? null : Encoding.UTF8.GetBytes(reportedReceipt);
        if (receiptBytes is null)
        {
            await FinishAsync(row, States.Failed, failure: "The compiler finished without a receipt, so the package was not recorded.", cancellationToken: cancellationToken);
            return;
        }
        var receipt = Encoding.UTF8.GetString(receiptBytes);
        row.Adopted = adopted;
        var package = Path.Combine(directory, "package");
        var events = Read<MotionPackageEventSummary[]>(row.EventsJson);
        var (files, error) = CheckReceipt(receipt, row, package) is { } receiptError
            ? (null, receiptError)
            : VerifyPackage(package, row, events, PrivateNeedles());
        if (files is null)
        {
            await FinishAsync(row, States.Failed, receipt: receipt, receiptBytes: receiptBytes,
                failure: $"The package failed a check: {Scrub(error!)} It was not recorded.", cancellationToken: cancellationToken);
            return;
        }
        row.FilesJson = JsonSerializer.Serialize(files, Json);
        row.ManifestSha256 = files.Single(x => x.Path == Manifest).Sha256;
        row.Bytes = files.Sum(x => x.Bytes);
        await FinishAsync(row, States.Completed, receipt: receipt, receiptBytes: receiptBytes, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// After a restart: a queued export is interrupted; a running one is adopted
    /// only when its own receipt answers its own request and its package is
    /// there. Nothing is ever started again by itself.
    /// </summary>
    internal async Task ReconcileAsync(Guid exportId, CancellationToken cancellationToken)
    {
        var row = await db.MotionPackageExports.SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        if (row is null) return;
        if (row.State == States.Queued)
        {
            await FinishAsync(row, States.Interrupted,
                failure: "Framewright stopped before the compiler was started. Nothing was sent; export again if you still want this package.",
                cancellationToken: cancellationToken);
            return;
        }
        if (row.State != States.Running) return;
        var directory = Directory(row.Id);
        var report = Path.Combine(directory, "receipt.json");
        if (File.Exists(report) && File.Exists(Path.Combine(directory, "package", Manifest)))
        {
            if (MotionCandidateReceipts.RequestId(await File.ReadAllTextAsync(report, cancellationToken)) == row.RequestId)
            {
                await DeliverAsync(row.Id, adopted: true, null, cancellationToken);
                return;
            }
            await FinishAsync(row, States.Interrupted,
                failure: "Framewright stopped while the compiler was running. A receipt was found, but it answers another request, so it was not adopted and nothing was resubmitted.",
                cancellationToken: cancellationToken);
            return;
        }
        await FinishAsync(row, States.Interrupted,
            failure: "Framewright stopped while the compiler was running, and no finished package was found. Nothing was resubmitted; export again if you still want it.",
            cancellationToken: cancellationToken);
    }

    internal async Task EscapedAsync(Guid exportId, string message, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var row = await db.MotionPackageExports.SingleOrDefaultAsync(x => x.Id == exportId, cancellationToken);
        if (row is null || row.State is not (States.Queued or States.Running)) return;
        await FinishAsync(row, States.Failed, failure: $"The export stopped on an error in Framewright ({message}). Nothing was resubmitted.", cancellationToken: cancellationToken);
    }

    /// <summary>Exports a restart must reconcile, across every project.</summary>
    internal async Task<(Guid ProjectId, Guid ExportId)[]> UnfinishedAsync(CancellationToken cancellationToken) =>
        [.. (await db.MotionPackageExports.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.State == States.Queued || x.State == States.Running)
                .Select(x => new { x.ProjectId, x.Id }).ToArrayAsync(cancellationToken))
            .Select(x => (x.ProjectId, x.Id))];

    // ---- Checks. ----

    /// <summary>
    /// The approved attempt as it is now, or the first reason it cannot be
    /// exported: not approved, its clip no longer the one approved, its files
    /// changed, or its library or licence evidence gone.
    /// </summary>
    private async Task<(Source? Source, string? Problem)> SourceAsync(MotionCandidateRecord attempt, CancellationToken cancellationToken)
    {
        if (attempt.Decision != MotionCandidateService.Decisions.Approved)
            return (null, $"Attempt {attempt.Number} is not approved. Only an approved candidate goes into a game-engine package.");
        if (attempt.State != MotionCandidateService.States.Completed || attempt.ClipAssetId is null
            || attempt.ClipContentHash is null || attempt.ReceiptSha256 is null || attempt.ReceiptJson is null)
            return (null, $"Attempt {attempt.Number} has no finished clip to package.");
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attempt.ClipAssetId, cancellationToken);
        if (asset is null || !string.Equals(asset.ContentHash, attempt.ClipContentHash, StringComparison.OrdinalIgnoreCase))
            return (null, $"The library no longer holds the clip attempt {attempt.Number} approved.");
        if (!assets.StoredFileExists(asset.StoragePath)
            || !string.Equals(MotionCandidateCatalog.FreshSha256(assets.ResolveContentPath(asset)), attempt.ClipContentHash, StringComparison.OrdinalIgnoreCase))
            return (null, $"The approved clip's bytes in the library are not the ones approved for attempt {attempt.Number}.");

        JsonNode frozen;
        try { frozen = JsonNode.Parse(attempt.FrozenJson)!; }
        catch (JsonException) { return (null, $"Attempt {attempt.Number}'s frozen request cannot be read."); }
        var directory = Text(frozen, "directory");
        if (directory is null) return (null, $"Attempt {attempt.Number}'s frozen request names no attempt folder.");
        var receiptPath = Path.Combine(directory, "candidate", "receipt.json");
        var candidatePath = Path.Combine(directory, "candidate", "candidate.glb");
        if (!string.Equals(MotionCandidateCatalog.FreshSha256(receiptPath), attempt.ReceiptSha256, StringComparison.OrdinalIgnoreCase))
            return (null, $"The compiler's receipt for attempt {attempt.Number} has changed or is gone, so it cannot be packaged.");
        if (!string.Equals(MotionCandidateCatalog.FreshSha256(candidatePath), attempt.ClipContentHash, StringComparison.OrdinalIgnoreCase))
            return (null, $"Attempt {attempt.Number}'s candidate file has changed or is gone, so it cannot be packaged.");

        var library = Libraries().FirstOrDefault(x => x.Id == attempt.LibraryId);
        if (library is null) return (null, $"The cleared library attempt {attempt.Number} used is no longer configured on this workstation.");
        // Which licences a package may carry is the compiler's policy, enforced by its stages; the studio
        // only makes sure the evidence it hands over is the evidence that was cleared.
        var evidenceSha = MotionCandidateCatalog.FreshSha256(library.LicenseEvidencePath ?? "");
        if (evidenceSha is null || !string.Equals(evidenceSha, library.LicenseEvidenceSha256?.Trim(), StringComparison.OrdinalIgnoreCase))
            return (null, "The library's licence evidence has changed since it was cleared, so the package cannot carry it.");
        var profile = (library.Rig ?? "").Trim().ToLowerInvariant();
        if (!IdPattern().IsMatch(profile)) return (null, $"The library's rig {library.Rig} is not a skeleton profile name a package can carry.");

        JsonNode inputs;
        try { inputs = JsonNode.Parse(attempt.InputsJson)!; }
        catch (JsonException) { return (null, $"Attempt {attempt.Number}'s inputs cannot be read."); }
        var effector = Text(inputs["inputs"], "effector") ?? "";
        var curve = $"{effector}IKAlpha";
        if (!NamePattern().IsMatch(curve)) return (null, $"The effector {effector} cannot name a weight curve.");

        // Every covered event, at its exact time in the clip: (frame - clip start) / frame rate.
        JsonNode receipt;
        try { receipt = JsonNode.Parse(attempt.ReceiptJson)!; }
        catch (JsonException) { return (null, $"Attempt {attempt.Number}'s receipt cannot be read."); }
        var fps = Int(frozen, "framesPerSecond");
        var start = Int(frozen["interaction"]?["placement"], "clip_start_frame");
        if (fps is not > 0 || start is null) return (null, $"Attempt {attempt.Number} does not record where its clip starts.");
        var opens = Text(receipt["contact"], "opens");
        var closes = Text(receipt["contact"], "closes");
        var sent = (frozen["sent"] as JsonArray ?? []).Select(x => (Name: Text(x, "name"), Frame: Int(x, "frame")))
            .Where(x => x.Name is not null && x.Frame is not null).ToDictionary(x => x.Name!, x => x.Frame!.Value, StringComparer.Ordinal);
        var events = new List<SourceEvent>();
        foreach (var covered in receipt["events"] as JsonArray ?? [])
        {
            var name = Text(covered, "name");
            if (name is null || !sent.TryGetValue(name, out var frame))
                return (null, $"The compiler covered an event attempt {attempt.Number} did not send.");
            if (!EventNamePattern().IsMatch(name))
                return (null, $"The event {name} cannot be named in a game-engine package: use letters, digits, dots, dashes or underscores, starting with a letter.");
            var numerator = (long)frame - start.Value;
            var divisor = (long)BigGcd(Math.Abs(numerator), fps.Value);
            var item = new SourceEvent(name, numerator / divisor, fps.Value / divisor,
                name == opens ? "contact_open" : name == closes ? "contact_close" : null);
            if (numerator < 0 || Math.Abs((double)item.Numerator / item.Denominator - (Number(covered, "source_s") ?? double.NaN)) > 1e-6)
                return (null, $"The compiler placed {name} at another time than attempt {attempt.Number} asked for.");
            events.Add(item);
        }
        if (events.Count == 0 || events.All(x => x.FixedKind != "contact_open") || events.All(x => x.FixedKind != "contact_close"))
            return (null, $"Attempt {attempt.Number}'s clip does not cover both edges of its contact, so it cannot be packaged.");

        var clip = Text(frozen, "clip") ?? "Clip";
        var words = Regex.Replace(clip, "[^A-Za-z0-9]+", "_").Trim('_');
        var defaultName = $"{(words.Length > 0 && char.IsLetter(words[0]) ? words : "Clip_" + words)}_A{attempt.Number}";
        if (defaultName.Length > 64) defaultName = defaultName[..64];
        return (new Source(attempt, receiptPath, candidatePath, library, evidenceSha, profile, curve, defaultName,
            [.. events.OrderBy(x => (double)x.Numerator / x.Denominator).ThenBy(x => x.Name, StringComparer.Ordinal)]), null);
    }

    private static long BigGcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a == 0 ? 1 : a;
    }

    /// <summary>The compiler's receipt answers this export's own request and names the package it built.</summary>
    internal static string? CheckReceipt(string json, MotionPackageExportRecord row, string package)
    {
        JsonNode receipt;
        try { receipt = JsonNode.Parse(json)!; }
        catch (JsonException) { return "the compiler's receipt is not JSON."; }
        if (Text(receipt, "schema") != ReceiptSchema) return $"the receipt is not a {ReceiptSchema}.";
        if (Text(receipt, "request_id") != row.RequestId)
            return $"the receipt answers request {Text(receipt, "request_id") ?? "(none)"}, not this export's.";
        if (receipt["human_approved"] is not JsonValue approved || approved.GetValueKind() != JsonValueKind.False)
            return "the receipt claims a human approval; only the artist approves, in Framewright.";
        if (Text(receipt["package"], "package_id") != row.PackageId) return "the receipt names another package.";
        var manifest = MotionCandidateCatalog.FreshSha256(Path.Combine(package, Manifest));
        if (manifest is null || Text(receipt["package"], "manifest_sha256") != manifest)
            return "the package's manifest is not the one the receipt names.";
        var clip = receipt["clip"];
        if (Text(clip, "id") != row.ClipId || Text(clip, "name") != row.ClipName || Int(clip, "revision") != row.Revision)
            return "the receipt describes another clip or revision.";
        return null;
    }

    /// <summary>
    /// Framewright's own check of the folder: the manifest says what was asked,
    /// every file it binds is inside the folder with its hash and size, no other
    /// file is there, and nothing in any file names this workstation.
    /// </summary>
    internal static (MotionPackageFileSummary[]? Files, string? Error) VerifyPackage(
        string package, MotionPackageExportRecord row, MotionPackageEventSummary[] events, IReadOnlyCollection<string> needles)
    {
        var manifestPath = Path.Combine(package, Manifest);
        if (!File.Exists(manifestPath)) return (null, $"{Manifest} is missing.");
        JsonNode manifest;
        try { manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!; }
        catch (JsonException) { return (null, $"{Manifest} is not JSON."); }
        if (Text(manifest, "schema") != PackageSchema) return (null, $"the manifest is not {PackageSchema}.");
        if (Text(manifest, "package_id") != row.PackageId) return (null, "the manifest names another package.");
        if (Text(manifest["license"], "id") != row.LicenseId) return (null, "the manifest carries another licence.");
        if (Text(manifest["rig"], "skeleton_profile") != row.SkeletonProfile) return (null, "the manifest names another skeleton profile.");
        if (manifest["clips"] is not JsonArray { Count: 1 } clips) return (null, "the manifest must carry exactly the one clip asked for.");
        var clip = clips[0]!;
        if (Text(clip, "id") != row.ClipId || Text(clip, "name") != row.ClipName || Int(clip, "revision") != row.Revision)
            return (null, "the manifest's clip is not the clip and revision asked for.");
        var written = (clip["events"] as JsonArray ?? []).Select(x => (Text(x, "name"), Text(x, "kind"), Int(x?["time"], "numerator"), Int(x?["time"], "denominator"))).ToArray();
        var asked = events.Select(x => ((string?)x.Name, (string?)x.Kind, (int?)x.Numerator, (int?)x.Denominator)).ToArray();
        if (!written.SequenceEqual(asked)) return (null, "the manifest's events are not the events, kinds and times asked for.");
        if (clip["contacts"] is not JsonArray { Count: 1 } contacts || Text(contacts[0], "weight_curve") != row.WeightCurve)
            return (null, "the manifest's contact is not weighted by the curve asked for.");
        if (clip["curves"] is not JsonArray curves || curves.All(x => Text(x, "name") != row.WeightCurve))
            return (null, $"the manifest carries no {row.WeightCurve} curve.");
        foreach (var text in Strings(manifest))
            if (PrivateText().IsMatch(text)) return (null, "the manifest names a local path; a package carries package-relative paths only.");

        var bindings = new List<JsonNode?>();
        foreach (var key in new[] { "skeleton", "rest_pose", "fbx" }) bindings.Add(manifest["rig"]?["files"]?[key]);
        bindings.Add(clip["files"]?["fbx"]);
        bindings.Add(clip["files"]?["glb"]);
        bindings.AddRange(curves);
        bindings.AddRange(manifest["receipts"] as JsonArray ?? []);
        bindings.Add(manifest["license"]?["evidence"]);
        var files = new List<MotionPackageFileSummary>();
        foreach (var binding in bindings)
        {
            var relative = Text(binding, "path");
            var sha = Text(binding, "sha256");
            var bytes = binding?["bytes"] is JsonValue value && value.TryGetValue<long>(out var size) ? size : -1;
            if (relative is null || sha is null || bytes < 0) return (null, "a file binding is missing its path, sha256 or size.");
            if (Inside(package, relative) is not { } path) return (null, $"{relative} is not a package-relative path inside the package.");
            if (!File.Exists(path) || new FileInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint)) return (null, $"{relative} is missing.");
            if (new FileInfo(path).Length != bytes) return (null, $"{relative} is not the size the manifest records.");
            if (MotionCandidateCatalog.FreshSha256(path) != sha) return (null, $"{relative} does not match its sha256.");
            if (files.Any(x => string.Equals(x.Path, relative, StringComparison.OrdinalIgnoreCase))) return (null, $"{relative} is bound twice.");
            files.Add(new MotionPackageFileSummary(relative, sha, bytes));
        }
        var manifestBytes = File.ReadAllBytes(manifestPath);
        files.Add(new MotionPackageFileSummary(Manifest, Sha(manifestBytes), manifestBytes.LongLength));
        var bound = files.Select(x => x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in System.IO.Directory.EnumerateFileSystemEntries(package, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(package, path).Replace('\\', '/');
            if (System.IO.Directory.Exists(path))
            {
                if (new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint)) return (null, $"{relative} is a link; a package holds files only.");
                continue;
            }
            if (!bound.Contains(relative)) return (null, $"{relative} is in the folder but not in the manifest.");
        }
        foreach (var file in files)
            if (Leak(File.ReadAllBytes(Inside(package, file.Path)!), needles) is { } found)
                return (null, $"{file.Path} names this workstation: {found}. A package carries no local paths or user names.");
        return ([.. files.OrderBy(x => x.Path == Manifest ? 0 : 1).ThenBy(x => x.Path, StringComparer.Ordinal)], null);
    }

    /// <summary>What a package must never contain: this workstation's folders and the user's name in a path.</summary>
    private string[] PrivateNeedles()
    {
        var needles = new List<string>();
        void Folder(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (full.Length < 4) return;
            needles.Add(full);
            needles.Add(full.Replace('\\', '/'));
        }
        Folder(StudioPaths.ResolveDataRoot(configuration, environment));
        Folder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Folder(configuration["Integrations:ReferenceAssetCompiler:CheckoutPath"]);
        foreach (var library in Libraries())
        {
            Folder(Path.GetDirectoryName(library.Path));
            Folder(Path.GetDirectoryName(library.LicenseEvidencePath));
        }
        var user = Environment.UserName;
        if (user.Length >= 2)
        {
            needles.Add($"\\{user}\\");
            needles.Add($"/{user}/");
        }
        needles.Add("\\Users\\");
        needles.Add("/Users/");
        return [.. needles.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The first needle found in a file's bytes, as UTF-8 or UTF-16, ignoring ASCII case.</summary>
    internal static string? Leak(byte[] bytes, IEnumerable<string> needles)
    {
        var lowered = new byte[bytes.Length];
        for (var i = 0; i < bytes.Length; i++) lowered[i] = bytes[i] is >= (byte)'A' and <= (byte)'Z' ? (byte)(bytes[i] + 32) : bytes[i];
        foreach (var needle in needles)
        {
            var lower = needle.ToLowerInvariant();
            if (lowered.AsSpan().IndexOf(Encoding.UTF8.GetBytes(lower)) >= 0 || lowered.AsSpan().IndexOf(Encoding.Unicode.GetBytes(lower)) >= 0)
                return "a local folder or a user name";
        }
        return null;
    }

    /// <summary>A package-relative path inside the folder, or null for anything else.</summary>
    private static string? Inside(string package, string relative)
    {
        if (relative.Length == 0 || relative.Contains('\\') || relative.StartsWith('/') || Path.IsPathRooted(relative)) return null;
        var segments = relative.Split('/');
        if (segments.Any(x => x is "." or ".." || !PathSegment().IsMatch(x))) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(package));
        var full = Path.GetFullPath(Path.Combine([root, .. segments]));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>Words from the compiler with this workstation's folders replaced, so a refusal can be shown.</summary>
    private string Scrub(string text)
    {
        foreach (var needle in PrivateNeedles().Where(x => x.Length > 8).OrderByDescending(x => x.Length))
            text = text.Replace(needle, "<local>", StringComparison.OrdinalIgnoreCase);
        var user = Environment.UserName;
        if (user.Length >= 2)
            text = text.Replace($"\\{user}\\", "\\<user>\\", StringComparison.OrdinalIgnoreCase).Replace($"/{user}/", "/<user>/", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private async Task<(bool Available, string? Unavailable, string? Version)> CompilerAsync(CancellationToken cancellationToken)
    {
        var capabilities = await compiler.DescribeAsync(cancellationToken);
        if (!capabilities.Installed)
            return (false, capabilities.Detail ?? "The Reference Asset Compiler is not installed.", capabilities.Version);
        if (!capabilities.Commissioned)
            return (false, "The compiler route is not commissioned on this workstation, so no package is made.", capabilities.Version);
        var found = capabilities.Stages.FirstOrDefault(x => x.Stage == Stage);
        if (found is null)
            return (false, $"This compiler has no {Stage} stage. Update it to export motion packages.", capabilities.Version);
        if (!found.Available)
            return (false, $"The compiler's {Stage} stage is unavailable here: {string.Join(", ", found.Missing)}.", capabilities.Version);
        if (found.Accepts is not { } accepts || !accepts.Contains(RequestSchema, StringComparer.Ordinal))
            return (false, $"The compiler's {Stage} stage does not read {RequestSchema}. Update it to export motion packages.", capabilities.Version);
        return (true, null, capabilities.Version);
    }

    // ---- Writing. ----

    private async Task<bool> MoveAsync(MotionPackageExportRecord row, string state, string progress, CancellationToken cancellationToken)
    {
        row.State = state;
        row.Progress = progress;
        row.UpdatedAt = timeProvider.GetUtcNow();
        row.Version += 1;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private async Task FinishAsync(
        MotionPackageExportRecord row, string state, string? refusal = null, string? failure = null,
        string? receipt = null, byte[]? receiptBytes = null, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        row.State = state;
        row.Progress = state switch
        {
            States.Completed => row.Adopted ? "Packaged; adopted after a restart." : "Packaged and verified.",
            States.Refused => "Refused by the compiler.",
            States.Interrupted => "Interrupted.",
            _ => "Failed.",
        };
        row.Refusal = refusal;
        row.Failure = failure;
        if (receipt is not null)
        {
            row.ReceiptJson = receipt;
            row.ReceiptSha256 = receiptBytes is null ? null : Sha(receiptBytes);
        }
        if (state != States.Completed)
        {
            row.FilesJson = null;
            row.ManifestSha256 = null;
            row.Bytes = 0;
        }
        row.CompletedAt = now;
        row.UpdatedAt = now;
        row.Version += 1;
        db.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.NewGuid(), Type = $"MotionPackage{state}", TargetType = "MotionPackageExport", TargetId = row.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { row.AttemptId, row.PackageId, row.ClipId, row.Revision, row.ManifestSha256, row.ReceiptSha256, row.Adopted, refusal, failure }),
            CreatedAt = now,
        });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
    }

    // ---- Small helpers. ----

    private static MotionPackageEventSummary Event(SourceEvent item, string kind) =>
        new(item.Name, kind, item.FixedKind is not null, item.Numerator, item.Denominator, Math.Round((double)item.Numerator / item.Denominator, 9));

    private static MotionPackageSummary Describe(MotionPackageExportRecord row, bool reused) => new(
        row.Id, row.AttemptId, row.AttemptNumber, row.State, row.Progress, row.Refusal, row.Failure,
        row.PackageId, row.ClipId, row.ClipName, row.Revision, row.SkeletonProfile, row.LicenseId, row.WeightCurve,
        Read<MotionPackageEventSummary[]>(row.EventsJson), row.InputsHash,
        row.ManifestSha256, row.ReceiptSha256, row.FilesJson is null ? [] : Read<MotionPackageFileSummary[]>(row.FilesJson), row.Bytes,
        row.Adopted, reused, row.CreatedAt, row.CompletedAt);

    private static IEnumerable<string> Strings(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(x => Strings(x.Value).Prepend(x.Key)),
        JsonArray a => a.SelectMany(Strings),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => [v.GetValue<string>()],
        _ => [],
    };

    private static string? Text(JsonNode? node, string name) =>
        node is JsonObject o && o[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    private static int? Int(JsonNode? node, string name) =>
        node is JsonObject o && o[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<int>(out var number) ? number : null;

    private static double? Number(JsonNode? node, string name) =>
        node is JsonObject o && o[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : null;

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void TryDelete(string directory)
    {
        try { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Exports waiting for the runner, by project and id.</summary>
public sealed class MotionPackageExportSignal
{
    private readonly Channel<(Guid ProjectId, Guid ExportId)> channel = Channel.CreateUnbounded<(Guid, Guid)>();

    public void Enqueue(Guid projectId, Guid exportId) => channel.Writer.TryWrite((projectId, exportId));

    internal ChannelReader<(Guid ProjectId, Guid ExportId)> Reader => channel.Reader;
}

/// <summary>
/// Runs owned motion-package exports one at a time, outside any request. At
/// startup it reconciles what a previous run left, before taking new work,
/// and never resubmits anything on its own.
/// </summary>
public sealed partial class MotionPackageExportRunner(MotionPackageExportSignal queue, IServiceScopeFactory scopes, ILogger<MotionPackageExportRunner> logger) : BackgroundService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Motion package export {ExportId} escaped its runner")]
    private static partial void LogEscaped(ILogger logger, Exception exception, Guid exportId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            (Guid ProjectId, Guid ExportId)[] unfinished;
            await using (var scope = scopes.CreateAsyncScope())
                unfinished = await scope.ServiceProvider.GetRequiredService<MotionPackageExportService>().UnfinishedAsync(stoppingToken);
            foreach (var (projectId, exportId) in unfinished)
                await WithProjectAsync(projectId, service => service.ReconcileAsync(exportId, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        catch (Exception exception) { LogEscaped(logger, exception, Guid.Empty); }

        try
        {
            await foreach (var (projectId, exportId) in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try { await WithProjectAsync(projectId, service => service.RunAsync(exportId, stoppingToken)); }
                // Left as it is: the next startup reconciles it, by its own identity.
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception exception)
                {
                    LogEscaped(logger, exception, exportId);
                    try { await WithProjectAsync(projectId, service => service.EscapedAsync(exportId, exception.GetType().Name, stoppingToken)); }
                    catch (Exception again) when (again is not OperationCanceledException) { LogEscaped(logger, again, exportId); }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task WithProjectAsync(Guid projectId, Func<MotionPackageExportService, Task> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IProjectScope>().Bind(projectId);
        await work(scope.ServiceProvider.GetRequiredService<MotionPackageExportService>());
    }
}
