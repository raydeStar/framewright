using System.Net;
using System.Net.Http.Json;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// The exact words a Sketch blocking plan gives the generator. Scene stills
/// share this contract's identity and clothing wording (BlockingCast), so this
/// pins the Sketch text: sharing must never change what Sketch already says.
/// </summary>
public sealed class SketchBlockingContractTests
{
    [Fact]
    public async Task ASketchBlockingPlanStillCompilesToTheSameWords()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var shotResponse = await client.PostAsJsonAsync("/api/shots", new CreateShotRequest(
            "SH-PIN", "Pinned contract", "Two figures and a chair.", 48,
            "35mm equivalent · two-shot · locked", "Hold.", ["ennix", "wardrobe"], ["Both figures stay visible."]));
        var shot = (await shotResponse.Content.ReadFromJsonAsync<ShotSummary>())!;
        var joints = new[] { new SketchJoint("head", .5, .1), new SketchJoint("neck", .5, .2), new SketchJoint("pelvis", .5, .55) };
        var content = new SketchContent([], [],
        [
            new SketchObject("a", "Human", .3, .55, .12, .48, 0, "#302b27", "Ennix", "Pointing", "Three-quarter left", "Neutral", "Exact character", true, "ennix", "wardrobe", joints),
            new SketchObject("b", "Human", .62, .5, .1, .4, 0, "#302b27", "", "Walking", "Profile right", "Slender", "Anonymous", false, null, null, joints),
            new SketchObject("c", "Human", .8, .52, .1, .42, 0, "#302b27", "Clerk", "Neutral", "Front", "Compact", "Unique person", true, null, "wardrobe", joints),
            new SketchObject("d", "Chair", .45, .8, .1, .12, 15, "#302b27", "Bench", "", "", "", "", false, null, null, []),
        ]);
        var saved = await client.PutAsJsonAsync($"/api/shots/{shot.Id}/sketch", new SaveSketchRequest(0, "Pinned.", content));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var sketch = (await saved.Content.ReadFromJsonAsync<SketchDocumentSummary>())!;

        var prepared = await client.PostAsJsonAsync($"/api/shots/{shot.Id}/manifests/prepare",
            new PrepareGenerationManifestRequest(shot.Version, sketch.Revision, GenerationRoute.FastDraft));
        Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        var brief = (await prepared.Content.ReadFromJsonAsync<GenerationManifestSummary>())!.CreativeBrief.Replace("\r\n", "\n");
        var start = brief.IndexOf("BLOCKING OBJECT CONTRACT:", StringComparison.Ordinal);
        Assert.True(start >= 0, brief);
        var contract = string.Join("\n", brief[start..].Split('\n').TakeWhile((line, index) => index == 0 || line.StartsWith("- ", StringComparison.Ordinal)));

        Assert.Equal(PinnedContract.Replace("\r\n", "\n"), contract);
    }

    private const string PinnedContract = """
        BLOCKING OBJECT CONTRACT:
        - The attached composition is a spatial plan, not finished anatomy or literal flat artwork. Convert every blocker into one coherent cinematic scene.
        - Render exactly one subject or prop for every object below. Do not omit, merge, duplicate, collage, ghost, or turn a blocker into a floating portrait.
        - Preserve each object's position, relative scale, facing, pose, and full-body requirement. Empty space in the plan is intentional.
        - Human 1 'Ennix': centered at 30% across and 55% down; occupies about 12% of frame width by 48% of frame height; pointing pose; facing three-quarter left; neutral build; preserve the exact identity from Ennix; use Magistrate formal for clothing, equipment, insignia, and demeanor only; REQUIRED: keep the entire figure visible from head to toe with no cropped limbs. Match the articulated silhouette and limb directions in the composition guide.
        - Human 2: centered at 62% across and 50% down; occupies about 10% of frame width by 40% of frame height; walking pose; facing profile right; slender build; keep the face unreadable or anonymous; use wardrobe described by the shot; the figure may be cropped only as implied by the blocker. Match the articulated silhouette and limb directions in the composition guide.
        - Human 3 'Clerk': centered at 80% across and 52% down; occupies about 10% of frame width by 42% of frame height; neutral pose; facing front; compact build; create a distinct original person; do not copy a face from wardrobe, role, pose, or style references; use Magistrate formal for clothing, equipment, insignia, and demeanor only; REQUIRED: keep the entire figure visible from head to toe with no cropped limbs. Match the articulated silhouette and limb directions in the composition guide.
        - Object 4, Chair 'Bench': centered at 45% across and 80% down; occupies about 10% of frame width by 12% of frame height; rotation 15 degrees. Preserve this object's placement, scale, and orientation.
        """;
}
