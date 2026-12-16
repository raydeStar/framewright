using System.Net;
using System.Net.Http.Json;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Tests;

public sealed class InkLayerTests
{
    [Fact]
    public async Task SketchLayersRoundTripWithLegacyInkAndRejectOrphanedStrokes()
    {
        using var factory = new StudioApiFactory();
        using var client = factory.CreateClient();
        var shot = (await (await client.PostAsJsonAsync("/api/shots",
            new CreateShotRequest("SH-INK", "Harbor", "Trace the skyline.", 72, "Fixed", "Pan", [], [])))
            .Content.ReadFromJsonAsync<ShotSummary>())!;
        var url = $"/api/shots/{shot.Id}/sketch";
        var ink = new SketchStroke("old", [new SketchPoint(.5, .5, .5)], "#ABCDEF", 4);
        var old = new SketchContent([ink], [], []);
        var saved = await client.PutAsJsonAsync(url, new SaveSketchRequest(0, "Study", old));
        saved.EnsureSuccessStatusCode();
        var plain = (await saved.Content.ReadFromJsonAsync<SketchDocumentSummary>())!;
        Assert.Null(plain.Content.Layers);
        Assert.Null(plain.Content.Strokes[0].Brush);
        var paint = new SketchBrush("wash", 65, true, 1300);
        var layer = new SketchInkLayer("wash", "Upper wash", 80, false, true);
        var layered = old with
        {
            Strokes = [ink, ink with { Id = "soft", Brush = paint }],
            Layers = [new SketchInkLayer("ink", "Base", 100, true, false), layer]
        };
        var updated = new SaveSketchRequest(plain.Revision, "Study", layered);
        var response = await client.PutAsJsonAsync(url, updated);
        response.EnsureSuccessStatusCode();
        var result = (await client.GetFromJsonAsync<SketchDocumentSummary>(url))!;
        Assert.NotEqual(plain.ContentHash, result.ContentHash);
        Assert.Equal(layer, result.Content.Layers![1]);
        Assert.Equal(paint, result.Content.Strokes[1].Brush);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, updated)).StatusCode);
        foreach (var invalid in new[] {
            layered with { Layers = [layer] },
            layered with { Layers = [layered.Layers![0], layer, layer] },
            layered with { Layers = [layered.Layers![0], layer with { Opacity = 101 }] },
            layered with { Strokes = [ink with { Brush = paint with { CanvasWidth = 0 } }] }
        })
        {
            var rejected = await client.PutAsJsonAsync(url, new SaveSketchRequest(result.Revision, "Study", invalid));
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        Assert.Equal(result.ContentHash, (await client.GetFromJsonAsync<SketchDocumentSummary>(url))!.ContentHash);
    }
}
