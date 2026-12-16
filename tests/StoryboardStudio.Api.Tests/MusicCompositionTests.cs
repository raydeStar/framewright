using StoryboardStudio.Api.Services;
using System.Net;
using System.Net.Http.Json;

namespace StoryboardStudio.Api.Tests;

public sealed class MusicCompositionTests(StudioApiFactory factory) : IClassFixture<StudioApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    [Fact]
    public async Task ReferenceMeasurementIsProtectedAndTheStudioDefaultsMatchTheRenderer()
    {
        var opts = System.Text.Json.JsonSerializer.Deserialize<LocalScoreOptions>(
            """{"seed":1729,"room":0.41,"gains":{}}""", System.Text.Json.JsonSerializerOptions.Web)!;
        Assert.True(opts.Glue);
        Assert.Equal(.78, opts.Feeling);
        Assert.Equal("studio", opts.Ensemble);
        Assert.Equal("synth", opts.GuitarTone);
        Assert.Null(opts.BankId);
        var sketch = $"/api/music/local/references/{Guid.NewGuid()}/sketch";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(sketch, new SketchRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(HttpMethod.Post, sketch, new SketchRequest())).StatusCode);
        var path = $"/api/music/local/references/{Guid.NewGuid()}/measure";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(path, new ReferenceWindow(48000))).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(HttpMethod.Post, path, new ReferenceWindow(48000))).StatusCode);
    }

    [Fact]
    public void AQueuedPerformanceCannotSilentlySwitchOrDropItsRecordedPlayers()
    {
        var drive = new LocalScoreOptions(1729, .4, new(), GuitarTone: "drive", BankId: "one");
        Assert.Null(LocalScoreService.CheckPlayers(drive, "one", ["electric"]));
        Assert.NotNull(LocalScoreService.CheckPlayers(drive, "two", ["electric"]));
        Assert.NotNull(LocalScoreService.CheckPlayers(drive, "one", ["chamber"]));
        Assert.NotNull(LocalScoreService.CheckPlayers(drive with { Ensemble = "concert" }, "one", ["electric", "orchestra"]));
        Assert.Null(LocalScoreService.CheckPlayers(drive with { Ensemble = "flight" }, "one", ["electric", "orchestra"]));
    }

    [Fact]
    public async Task ManualCompositionCreatesImmutableEditableRevisions()
    {
        var createdResponse = await SendAsync(HttpMethod.Post, "/api/music/compositions", new CreateMusicCompositionRequest(
            "Signal Fire",
            "A dark synthwave escape song.",
            "dark cinematic synthwave, female vocal",
            "We run beneath a failing sun.",
            108,
            "4/4",
            "A minor",
            [
                new MusicSection("verse-1", "verse", 8, "We run beneath a failing sun.", ["Am", "F", "C", "G"], "Low, descending phrase"),
                new MusicSection("chorus-1", "chorus", 8, "Carry the signal home.", ["F", "G", "Am", "C"], "Rising octave hook")
            ],
            "wide synths and huge live drums",
            Score(108, "Am", "Am", "F", "C", "G")));
        var created = await createdResponse.Content.ReadFromJsonAsync<MusicCompositionSummary>();

        Assert.True(createdResponse.StatusCode == HttpStatusCode.OK,
            $"Expected 200 OK, received {(int)createdResponse.StatusCode}: {await createdResponse.Content.ReadAsStringAsync()}");
        Assert.NotNull(created);
        Assert.Equal(1, created.CurrentRevisionNumber);
        var first = Assert.Single(created.Revisions);

        var changed = first.Composition with
        {
            Tempo = 105,
            Sections = first.Composition.Sections.Select(section => section.Type == "chorus"
                ? section with { Chords = ["Dm", "F", "Am", "G"] }
                : section)
                .Append(new MusicSection("bridge-1", "bridge", 8, "Instrumental signal break.", ["F", "G", "Em", "Am"], "Reuse the established motif with a higher ending."))
                .ToArray()
        };
        var revisedResponse = await SendAsync(HttpMethod.Post, $"/api/music/compositions/{created.Id}/revisions", new CreateMusicRevisionRequest(
            first.Id,
            "Slow to 105 BPM, reharmonize the chorus, and add a bridge",
            changed,
            first.AbcNotation));
        var revised = await revisedResponse.Content.ReadFromJsonAsync<MusicCompositionSummary>();

        Assert.Equal(HttpStatusCode.OK, revisedResponse.StatusCode);
        Assert.NotNull(revised);
        Assert.Equal(2, revised.CurrentRevisionNumber);
        Assert.Equal(2, revised.Revisions.Count);
        Assert.Contains(revised.Revisions, item => item.Id == first.Id && item.Composition.Tempo == 108);
        var current = Assert.Single(revised.Revisions, item => item.Id == revised.CurrentRevisionId);
        Assert.Equal(105, current.Composition.Tempo);
        Assert.Equal(["Dm", "F", "Am", "G"], current.Composition.Sections.Single(section => section.Type == "chorus").Chords);
        Assert.Contains("Q:1/4=105", current.AbcNotation, StringComparison.Ordinal);
        Assert.Contains("\"Dm\"", current.AbcNotation, StringComparison.Ordinal);
        Assert.Contains("% bridge [fw:bridge-1]", current.AbcNotation, StringComparison.Ordinal);

        var stale = await SendAsync(HttpMethod.Post, $"/api/music/compositions/{created.Id}/revisions", new CreateMusicRevisionRequest(
            first.Id,
            "A stale overwrite attempt",
            first.Composition,
            first.AbcNotation));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task LocalInstrumentsAreIndependentAndOptIn()
    {
        var status = await client.GetFromJsonAsync<LocalScoreStatus>("/api/music/local/status");
        Assert.False(status!.Ready);
        var before = await client.GetFromJsonAsync<MusicCompositionSummary[]>("/api/music/compositions");
        var body = new LocalPlanRequest(new("Local test", "Check opt in", "Duet", 96, "4/4", "Dm",
            [new MusicSection("a", "duet", 1, "", ["Dm"], "D4 F4 A4 R")], ""));
        var noHeader = await client.PostAsJsonAsync("/api/music/local/plan", body);
        Assert.Equal(HttpStatusCode.Forbidden, noHeader.StatusCode);
        var disabled = await SendAsync(HttpMethod.Post, "/api/music/local/plan", body);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, disabled.StatusCode);
        var after = await client.GetFromJsonAsync<MusicCompositionSummary[]>("/api/music/compositions");
        Assert.Equal(before!.Length, after!.Length);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/music/local/{Guid.NewGuid()}/files/score.mid")).StatusCode);
    }

    [Fact]
    public async Task CompositionRejectsIncompleteAbcWithoutWritingAnything()
    {
        var before = await client.GetFromJsonAsync<MusicCompositionSummary[]>("/api/music/compositions");
        var response = await SendAsync(HttpMethod.Post, "/api/music/compositions", new CreateMusicCompositionRequest(
            "Broken score", "A deliberately incomplete score.", "minimal", "[Instrumental]", AbcNotation: "X:1\nK:C\nCDEF"));
        var after = await client.GetFromJsonAsync<MusicCompositionSummary[]>("/api/music/compositions");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before!.Length, after!.Length);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Storyboard-Studio", "1");
        return await client.SendAsync(request);
    }

    private static string Score(int tempo, string key, params string[] chords) => $"""
        X:1
        T:Signal Fire
        M:4/4
        L:1/8
        Q:1/4={tempo}
        K:{key}
        V:Vocal
        V:Ins
        [V:Vocal] A2 B2 c2 e2 | e2 d2 c2 B2 |
        [V:Ins] "{chords[0]}"A2 C2 E2 A2 | "{chords[1]}"F2 A2 c2 f2 | "{chords[2]}"C2 E2 G2 c2 | "{chords[3]}"G2 B2 d2 g2 |
        """;
}
