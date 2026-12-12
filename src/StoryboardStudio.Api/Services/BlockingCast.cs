namespace StoryboardStudio.Api.Services;

/// <summary>
/// Who a blocked figure is. A Sketch person blocker and a 3D person stand-in
/// share this one rule, so "Exact character" means the same thing in both:
/// the figure must name the character authority whose identity it carries.
/// The appearance or role authority only lends clothing, equipment, and
/// demeanor, never a face, and may accompany any identity mode.
/// </summary>
internal static class BlockingCast
{
    internal const string UniquePerson = "Unique person";
    internal const string ExactCharacter = "Exact character";
    internal const string Anonymous = "Anonymous";

    internal static readonly HashSet<string> IdentityModes = new([UniquePerson, ExactCharacter, Anonymous], StringComparer.Ordinal);

    internal const int MaxReferenceIdLength = 100;

    /// <summary>
    /// The shared identity rule. <paramref name="figure"/> names the thing being
    /// checked in the message ("blocker" in Sketch, "stand-in" in a scene).
    /// </summary>
    internal static string? Validate(string figure, string identityMode, string? characterReferenceId, string? wardrobeReferenceId)
    {
        if (characterReferenceId?.Length > MaxReferenceIdLength || wardrobeReferenceId?.Length > MaxReferenceIdLength)
            return $"Blocking object authority ids must be {MaxReferenceIdLength} characters or fewer.";
        if (!IdentityModes.Contains(identityMode)) return $"Unsupported human identity mode: {identityMode}.";
        if (identityMode == ExactCharacter && string.IsNullOrWhiteSpace(characterReferenceId))
            return $"An exact-character {figure} requires a character authority.";
        return null;
    }

    /// <summary>
    /// What the generator is told about who a figure is. An exact character
    /// whose authority is not known falls back to a distinct original person
    /// rather than an invented face.
    /// </summary>
    internal static string IdentityDirection(string? identityMode, string? characterName) => identityMode switch
    {
        ExactCharacter when characterName is not null => $"preserve the exact identity from {characterName}",
        Anonymous => "keep the face unreadable or anonymous",
        _ => "create a distinct original person; do not copy a face from wardrobe, role, pose, or style references"
    };

    /// <summary>What the generator is told a figure wears: an appearance authority lends everything but the face.</summary>
    internal static string ClothingDirection(string? wardrobeName) => wardrobeName is null
        ? "use wardrobe described by the shot"
        : $"use {wardrobeName} for clothing, equipment, insignia, and demeanor only";
}
