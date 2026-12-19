using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01a · reads a frozen H3 follow-motion packet offline and says what H3
/// would be given: which guide frames its 17k+5 grid reads and which it
/// leaves, how many held frames would let it read the whole take, the tags in
/// the prompt against the ordered media, every input's hash against the
/// library now, and the local workflow's hash and slots. It reads the
/// project's own records and the configured workflow file; it never asks
/// ComfyUI or any other service anything, and it changes nothing. Packets of
/// every version keep their own readers: this only reads.
/// </summary>
public sealed partial class H3PacketDiagnosticsService(
    StudioDbContext db,
    AssetStore assets,
    BlockoutMotionService motion,
    IConfiguration configuration)
{
    public const int PacketSchemaVersion = 4;
    private static readonly string[] RequiredPlaceholders = ["{{PROMPT}}", "{{INPUT_IMAGE}}", "{{REFERENCE_VIDEO}}", "{{VIDEO_FPS}}", "{{VIDEO_LENGTH}}"];

    public async Task<RepositoryResult<H3PacketDiagnosticsSummary>> DiagnoseAsync(Guid shotId, Guid manifestId, CancellationToken cancellationToken)
    {
        var manifest = await db.GenerationManifests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manifestId && x.ShotId == shotId, cancellationToken);
        if (manifest is null) return RepositoryResult<H3PacketDiagnosticsSummary>.NotFound();
        if (BlockoutMotion.Read(manifest.ManifestJson) is not { } follow)
            return RepositoryResult<H3PacketDiagnosticsSummary>.Invalid("This packet does not follow a blockout take, so it has no H3 guide to diagnose.");

        int schemaVersion = 0, shotFrames = 0;
        using (var document = JsonDocument.Parse(manifest.ManifestJson))
        {
            var root = document.RootElement;
            if (root.TryGetProperty("schemaVersion", out var version) && version.TryGetInt32(out var parsed)) schemaVersion = parsed;
            if (root.TryGetProperty("shot", out var shot) && shot.TryGetProperty("durationFrames", out var duration) && duration.TryGetInt32(out var frames)) shotFrames = frames;
        }

        var checks = new List<H3PacketCheck>();
        void Check(string name, bool passed, string detail) => checks.Add(new(name, passed, detail));

        var actualHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifest.ManifestJson))).ToLowerInvariant();
        Check("Packet hash", string.Equals(actualHash, manifest.ManifestHash, StringComparison.OrdinalIgnoreCase),
            "The frozen packet still matches the hash it was prepared with.");
        Check("Packet version", schemaVersion == PacketSchemaVersion,
            schemaVersion == PacketSchemaVersion ? "Version 4, read by its original reader." : $"Version {schemaVersion}; this diagnostic reads version 4 follow packets only.");
        Check("Engine", string.Equals(follow.AdapterId, ComfyUiBlockoutMotionAdapter.AdapterId, StringComparison.Ordinal),
            $"Frozen for {follow.AdapterId}; only the H3 follow engine may send it.");

        // The guide: H3 renders at least the shot's length on its grid and reads at most that many guide frames.
        var output = BlockoutMotion.AlignedLength(shotFrames);
        var read = BlockoutMotion.FramesRead(follow.ReferenceVideo.FrameCount, shotFrames);
        Check("Frames read", read == follow.FramesRead,
            string.Create(CultureInfo.InvariantCulture, $"Frozen as {follow.FramesRead}; the grid gives {read} of {follow.ReferenceVideo.FrameCount} for a {shotFrames}-frame shot."));
        var unread = follow.ReferenceVideo.FrameCount - follow.FramesRead;
        var full = BlockoutMotion.AlignedLength(follow.ReferenceVideo.FrameCount);
        int? hold = unread <= 0 ? 0 : full <= output ? full - follow.ReferenceVideo.FrameCount : null;
        var fps = BlockoutMotion.FramesPerSecond;
        var coverage = unread <= 0
            ? string.Create(CultureInfo.InvariantCulture, $"H3 reads every one of the {follow.ReferenceVideo.FrameCount} guide frames.")
            : string.Create(CultureInfo.InvariantCulture,
                $"H3 reads guide frames 0 to {follow.FramesRead - 1} ({follow.FramesRead / (double)fps:0.###} s) and never sees the last {unread}, from {follow.FramesRead / (double)fps:0.###} s on. ")
              + (hold is { } extra
                  ? string.Create(CultureInfo.InvariantCulture, $"Holding the last image for {extra} more frames would let it read all {follow.ReferenceVideo.FrameCount} ({full} with the hold). That would be a new derivative and a new packet; nothing is made here.")
                  : "No hold reaches the next grid step inside this shot's length; only a longer shot would.");

        // The inputs, in the order the prompt names them, against the library now.
        var media = new List<H3PacketMediaCheck>();
        foreach (var picture in follow.Pictures)
            media.Add(await MediaAsync(picture.Tag, picture.Role, picture.AssetId, picture.ContentHash, cancellationToken));
        media.Add(await MediaAsync("<Video 1>", "guide", follow.ReferenceVideo.Asset.Id, follow.ReferenceVideo.Asset.ContentHash, cancellationToken));
        Check("Inputs in the library", media.All(item => item.Present && item.HashMatches),
            media.All(item => item.Present && item.HashMatches) ? "Every frozen input is in the library with its frozen hash." : "An input is missing or changed: " + string.Join(", ", media.Where(item => !item.Present || !item.HashMatches).Select(item => item.Tag)) + ". Prepare the video again.");

        var takes = await motion.TakesAsync(await db.Shots.AsNoTracking().SingleAsync(x => x.Id == shotId, cancellationToken), cancellationToken);
        var take = takes.SingleOrDefault(item => item.Job.Id == follow.Take.JobId);
        Check("Guide take", take is not null && string.Equals(take.Video.ContentHash, follow.Take.ContentHash, StringComparison.OrdinalIgnoreCase),
            take is null ? "The take this packet follows is no longer a finished blockout take of the shot."
            : string.Equals(take.Video.ContentHash, follow.Take.ContentHash, StringComparison.OrdinalIgnoreCase) ? "The take is still the one frozen, byte for byte."
            : "The take's video changed since this packet was frozen.");

        var tags = Tag().Matches(follow.Prompt).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        var expectedTags = media.Select(item => item.Tag).ToArray();
        Check("Prompt tags", tags.OrderBy(tag => tag, StringComparer.Ordinal).SequenceEqual(expectedTags.OrderBy(tag => tag, StringComparer.Ordinal)),
            $"The prompt names {string.Join(", ", tags)}; the packet sends {string.Join(", ", expectedTags)}.");

        // The configured workflow, read from disk only.
        string? workflowHash = null; int? slots = null;
        var workflowPath = ComfyUi.ResolveWorkflowPath(configuration[BlockoutMotion.WorkflowKey]);
        if (workflowPath is null || !File.Exists(workflowPath))
            Check("Workflow", false, "The H3 reference workflow (workflows/h3-video-reference.json) is not configured on this computer.");
        else
        {
            var raw = await File.ReadAllTextAsync(workflowPath, cancellationToken);
            workflowHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
            slots = GenerationReferenceDispatchPlanner.CountComfyVisualSlots(raw);
            var missing = RequiredPlaceholders.Where(item => !raw.Contains(item, StringComparison.Ordinal)).ToArray();
            var cast = follow.Pictures.Count(item => item.ReferenceId is not null);
            Check("Workflow", missing.Length == 0 && cast <= slots,
                missing.Length > 0 ? $"The workflow lacks {string.Join(", ", missing)}."
                : cast > slots ? $"The packet has {cast} cast pictures; the workflow has {slots} slots."
                : string.Create(CultureInfo.InvariantCulture, $"The workflow has every placeholder and {slots} cast slots for {cast} cast pictures."));
        }

        return RepositoryResult<H3PacketDiagnosticsSummary>.Ok(new(
            manifest.Id, schemaVersion, follow.AdapterId, follow.Take.JobId, follow.Take.ContentHash, follow.Take.FramesPerSecond, follow.Take.FrameCount,
            follow.ReferenceVideo.Asset.Id, follow.ReferenceVideo.Asset.ContentHash, follow.ReferenceVideo.FrameCount, follow.Reencoded, shotFrames, output,
            follow.FramesRead, Math.Max(0, unread), Math.Round(follow.FramesRead / (double)fps, 3), unread > 0 ? Math.Round(follow.FramesRead / (double)fps, 3) : null,
            hold, coverage, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(follow.Prompt))).ToLowerInvariant(), tags, [.. media],
            workflowHash, slots, [.. checks], ProviderCallMade: false));
    }

    private async Task<H3PacketMediaCheck> MediaAsync(string tag, string role, Guid assetId, string hash, CancellationToken cancellationToken)
    {
        var asset = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == assetId, cancellationToken);
        var present = asset is not null && assets.StoredFileExists(asset.StoragePath);
        return new(tag, role, assetId, hash, present, present && string.Equals(asset!.ContentHash, hash, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex("<(?:Picture|Video) [0-9]+>")]
    private static partial Regex Tag();
}
