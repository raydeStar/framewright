using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// One cleared motion library, as the workstation's configuration names it
/// (<c>Integrations:ReferenceAssetCompiler:MotionLibraries</c>). The paths stay
/// on the server: the browser sees the id, the name and the licence.
/// </summary>
public sealed class MotionLibraryOptions
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The character the library animates, in words, as the compiler's recipe records it.</summary>
    public string Asset { get; set; } = "";
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string LicenseId { get; set; } = "";
    public string LicenseEvidencePath { get; set; } = "";
    public string LicenseEvidenceSha256 { get; set; } = "";
    /// <summary>The rate the library's clips are sampled at, in whole frames per second.</summary>
    public int SampleRate { get; set; } = 30;
    /// <summary>Which row of the effector table the library's skeleton uses.</summary>
    public string Rig { get; set; } = "";
    /// <summary>Per-action coverage, keyed by action id.</summary>
    public Dictionary<string, MotionActionCoverageOptions> Actions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Where a library covers one action: a clip, the seconds of it the action
/// plays, and what the library declares about it. Declared, not measured.
/// </summary>
public sealed class MotionActionCoverageOptions
{
    public string Clip { get; set; } = "";
    public double SourceIn { get; set; }
    public double SourceOut { get; set; }
    public string EntryFoot { get; set; } = "both";
    public string ExitFoot { get; set; } = "both";
    public double SpeedCmPerSecond { get; set; }
    /// <summary>A looping source may play longer than its seconds; any other may not.</summary>
    public bool Loop { get; set; }
    public List<MotionDeclaredEventOptions> Events { get; set; } = [];
}

public sealed class MotionDeclaredEventOptions
{
    public string Name { get; set; } = "";
    public double SourceSeconds { get; set; }
}

/// <summary>One of the nine actions: what it aims at and what the artist may vary.</summary>
internal sealed record MotionActionDefinition(string Id, string Label, string TargetKind, string[] Variations);

/// <summary>One effector a rig offers the compiler: its name there, its three-bone chain and the contact point's offset.</summary>
internal sealed record MotionEffector(string Name, string[] Chain, double[] OffsetCm, string Basis);

/// <summary>
/// The fixed vocabulary of P04: nine parameterized actions, and the small
/// effector table that says which bones hold a contact on each known rig.
/// </summary>
internal static class MotionCandidateCatalog
{
    public const string None = "None";
    public const string Point = "Point";
    public const string Anchor = "Anchor";
    public const int MaxSpans = 4;

    public static readonly MotionActionDefinition[] Actions =
    [
        new("idle", "Idle", None, ["duration"]),
        new("approach", "Approach", Point, ["distance", "speed"]),
        new("stop", "Stop", None, ["foot"]),
        new("look", "Look", Point, ["target"]),
        new("reach", "Reach", Anchor, ["effector", "anchor nudge"]),
        new("grip", "Grip", Anchor, ["effector", "hold"]),
        new("release", "Release", Anchor, ["effector"]),
        new("step-back", "Step back", None, ["distance"]),
        new("pivot", "Pivot", None, ["angle", "foot"]),
    ];

    public static MotionActionDefinition? Action(string? id) =>
        Actions.FirstOrDefault(action => string.Equals(action.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Effectors per rig. The UAL1 left palm is the one P03 measured against
    /// the compiler (offset from DEF-hand.L to the palm, in the bone's own
    /// centimetres); its right palm mirrors that across the bone's X. The
    /// Framewright figure is the fixture rig the tests and journeys use.
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, MotionEffector>> Rigs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ual1-rigify"] = new(StringComparer.Ordinal)
        {
            ["LeftHand"] = new("left_palm", ["DEF-upper_arm.L", "DEF-forearm.L", "DEF-hand.L"], [-0.02, -6.08, 0.26], "measured in P03"),
            ["RightHand"] = new("right_palm", ["DEF-upper_arm.R", "DEF-forearm.R", "DEF-hand.R"], [0.02, -6.08, 0.26], "mirrored from the left palm; not measured"),
        },
        ["framewright-figure"] = new(StringComparer.Ordinal)
        {
            ["LeftHand"] = new("left_hand", ["LeftUpperArm", "LeftLowerArm", "LeftHand"], [0, 0, 0], "the hand joint itself"),
            ["RightHand"] = new("right_hand", ["RightUpperArm", "RightLowerArm", "RightHand"], [0, 0, 0], "the hand joint itself"),
        },
    };

    public static IReadOnlyDictionary<string, MotionEffector>? Rig(string? rig) =>
        rig is not null && Rigs.TryGetValue(rig.Trim(), out var effectors) ? effectors : null;

    /// <summary>
    /// The bones whose slide the compiler measures in every blend of an assembled
    /// clip, per rig: on UAL1 the feet and the toes, on the Framewright figure its feet.
    /// </summary>
    private static readonly Dictionary<string, (string Name, string Bone)[]> RigFeet = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ual1-rigify"] = [("left_foot", "DEF-foot.L"), ("right_foot", "DEF-foot.R"), ("left_toe", "DEF-toe.L"), ("right_toe", "DEF-toe.R")],
        ["framewright-figure"] = [("left_foot", "LeftFoot"), ("right_foot", "RightFoot")],
    };

    public static (string Name, string Bone)[] Feet(string? rig) =>
        rig is not null && RigFeet.TryGetValue(rig.Trim(), out var feet) ? feet : [];

    public static string Foot(string? foot) => (foot ?? "").Trim().ToLowerInvariant() switch
    {
        "left" => "left",
        "right" => "right",
        "both" or "either" or "" => "both",
        _ => "",
    };

    /// <summary>The longest transition at this rate: half a second, in whole frames.</summary>
    public static int MaxOverlapFrames(int fps) => Math.Max(1, (int)Math.Round(fps * 0.5, MidpointRounding.AwayFromZero));

    public const string AssemblyNote =
        "The compiler makes one clip per attempt: the span that holds the contact. The other spans are checked "
        + "and kept with the attempt, but this build does not assemble them into one motion.";

    /// <summary>What an attempt makes when the compiler offers animation-sequence.</summary>
    public const string SequenceNote =
        "The compiler assembles the whole plan into one clip that plays from frame 0: each action's own frames, "
        + "blended where actions overlap, with every hand-over measured. The contact is held on that clip, so each beat "
        + "lands on its own frame.";

    /// <summary>The note for an overview or an attempt: the whole plan, or only the span that holds the contact, and why.</summary>
    public static string Note(bool assembles, string? assemblyUnavailable) =>
        assembles ? SequenceNote : assemblyUnavailable is null ? AssemblyNote : $"{assemblyUnavailable} {AssemblyNote}";

    public static string Seconds(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    // Hashing a large library on every look would be slow, so a hash is kept
    // for exactly the file it was taken from: same path, length and write time.
    private static readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Hash)> Hashes = new(StringComparer.OrdinalIgnoreCase);

    public static string? FileSha256(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            if (Hashes.TryGetValue(info.FullName, out var known) && known.Length == info.Length && known.Written == info.LastWriteTimeUtc)
                return known.Hash;
            using var stream = info.OpenRead();
            var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            Hashes[info.FullName] = (info.Length, info.LastWriteTimeUtc, hash);
            return hash;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Hashes a file without the cache, for outputs that must be read as they are now.</summary>
    public static string? FreshSha256(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>What is wrong with a configured library, in words; empty when it is cleared and intact.</summary>
    public static string[] Problems(MotionLibraryOptions library)
    {
        var problems = new List<string>();
        var name = string.IsNullOrWhiteSpace(library.Name) ? library.Id : library.Name;
        if (string.IsNullOrWhiteSpace(library.Id)) problems.Add("The library has no id.");
        if (string.IsNullOrWhiteSpace(library.LicenseId) || string.IsNullOrWhiteSpace(library.LicenseEvidencePath))
            problems.Add($"{name} names no licence and licence evidence, so it is not cleared.");
        if (library.SampleRate is < 1 or > 240) problems.Add($"{name}'s sample rate must be 1 to 240 frames per second.");
        if (Rig(library.Rig) is null) problems.Add($"{name}'s rig \"{library.Rig}\" is not in this build's effector table.");
        if (string.IsNullOrWhiteSpace(library.Path) || !library.Path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            problems.Add($"{name} must be a .glb library.");
        else if (FileSha256(library.Path) is not { } hash)
            problems.Add($"{name}'s library file is missing.");
        else if (!string.Equals(hash, library.Sha256?.Trim(), StringComparison.OrdinalIgnoreCase))
            problems.Add($"{name}'s library file has changed since it was cleared: its hash no longer matches.");
        if (!string.IsNullOrWhiteSpace(library.LicenseEvidencePath))
        {
            if (FileSha256(library.LicenseEvidencePath) is not { } evidence)
                problems.Add($"{name}'s licence evidence is missing.");
            else if (!string.Equals(evidence, library.LicenseEvidenceSha256?.Trim(), StringComparison.OrdinalIgnoreCase))
                problems.Add($"{name}'s licence evidence has changed since it was cleared: its hash no longer matches.");
        }
        return [.. problems];
    }

    /// <summary>What is wrong with one action's coverage; null when it can be used.</summary>
    public static string? CoverageProblem(MotionActionDefinition action, MotionActionCoverageOptions coverage)
    {
        if (string.IsNullOrWhiteSpace(coverage.Clip)) return $"{action.Label} names no clip.";
        if (!double.IsFinite(coverage.SourceIn) || !double.IsFinite(coverage.SourceOut) || coverage.SourceIn < 0 || coverage.SourceOut <= coverage.SourceIn)
            return $"{action.Label}'s source seconds must run forwards from zero or later.";
        if (Foot(coverage.EntryFoot).Length == 0 || Foot(coverage.ExitFoot).Length == 0)
            return $"{action.Label}'s feet must be left, right or both.";
        if (!double.IsFinite(coverage.SpeedCmPerSecond) || coverage.SpeedCmPerSecond < 0)
            return $"{action.Label}'s declared speed must be zero or more.";
        var names = coverage.Events.Select(x => x.Name?.Trim() ?? "").ToArray();
        if (names.Any(x => x.Length == 0) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            return $"{action.Label}'s declared events need unique names.";
        if (coverage.Events.Any(x => !double.IsFinite(x.SourceSeconds) || x.SourceSeconds < coverage.SourceIn - 1e-9 || x.SourceSeconds > coverage.SourceOut + 1e-9))
            return $"{action.Label}'s declared events must lie inside its source seconds.";
        return null;
    }

    public static MotionActionSourceSummary Source(MotionLibraryOptions library, MotionActionDefinition action, MotionActionCoverageOptions coverage, string[] libraryProblems)
    {
        var problem = libraryProblems.FirstOrDefault() ?? CoverageProblem(action, coverage);
        return new MotionActionSourceSummary(
            library.Id, coverage.Clip, coverage.SourceIn, coverage.SourceOut,
            Foot(coverage.EntryFoot), Foot(coverage.ExitFoot), coverage.SpeedCmPerSecond,
            [.. coverage.Events.OrderBy(x => x.SourceSeconds).Select(x => new MotionDeclaredEventSummary(x.Name.Trim(), x.SourceSeconds))],
            problem is null, problem);
    }
}
