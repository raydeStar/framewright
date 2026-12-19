using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P00 · Gameplay — SIMULATION ONLY (docs/goals/directed-performance.md, section 7).
///
/// Framewright has no gameplay runtime, so nothing here runs Framewright,
/// Unreal, collision, IK or a playable character. A small test-only replay
/// clock plays HALL-010's action markers (grip 42, knock 48, release 60, rear
/// foot plant 82, at 24 fps source frames) the way the plan says a game must:
/// events are crossed in source time, fire on the first tick at or after the
/// event, exactly once and in order, even across dropped ticks; a repeated
/// sample or a paused scrub emits nothing; a cancel suppresses every later
/// action marker and clears an active grip once, which is not the authored
/// release. The traces are an executable statement of those rules for G01 and
/// G02 to compare a real runtime against. They say nothing about feel.
/// </summary>
public sealed class DirectedPerformanceP00GameplaySimulationTests(ITestOutputHelper output)
{
    public static TheoryData<int, int[]> Rates => new()
    {
        { 30, [53, 60, 75, 103] },
        { 60, [105, 120, 150, 205] },
        { 120, [210, 240, 300, 410] },
    };

    [Theory]
    [MemberData(nameof(Rates))]
    public void SimulationFiresEachMarkerOnItsFirstCrossingOnceAndReleasesTheGripOnce(int hz, int[] expectedTicks)
    {
        var replay = Replay(hz);
        for (var tick = 0; tick <= EndTick(hz); tick++) replay.Play(tick);
        Trace($"uninterrupted {hz} Hz", replay);

        Assert.Equal(["grip", "knock", "release", "rearFootPlant"], replay.Markers.Select(item => item.Name));
        Assert.Equal(expectedTicks, replay.Markers.Select(item => item.Tick));
        Assert.Equal(1, replay.Count("detach:release"));
        Assert.Equal(0, replay.Count("cleanup"));
        replay.AssertNothingHeld();
    }

    [Fact]
    public void SimulationAtSixtyHertzMatchesTheTestVectorsEventSamples()
    {
        var vector = Vector();
        var probe = vector["replayProbe"]!;
        var hz = probe["sampleRateHz"]!.GetValue<int>();
        var replay = Replay(hz);
        for (var tick = 0; tick <= EndTick(hz); tick++) replay.Play(tick);
        Assert.Equal(probe["eventSamples"]!.AsArray().Select(item => item!.GetValue<int>()), replay.Markers.Select(item => item.Tick));
        Assert.Equal(["beforeGrip", "duringGrip", "afterRelease"], probe["interruptions"]!.AsArray().Select(item => item!.GetValue<string>()));
    }

    [Theory]
    [MemberData(nameof(Rates))]
    public void SimulationRepeatedSamplesAndAPausedScrubEmitNothing(int hz, int[] expectedTicks)
    {
        var replay = Replay(hz);
        var beforeGrip = expectedTicks[0] - 1;
        for (var tick = 0; tick <= beforeGrip; tick++) replay.Play(tick);
        // Paused: scrub across every event and back again.
        foreach (var tick in new[] { expectedTicks[0], expectedTicks[1], EndTick(hz), expectedTicks[2], 0, beforeGrip }) replay.Scrub(tick);
        Assert.Empty(replay.Effects);
        replay.AssertNothingHeld();

        // Resume, sampling every tick twice.
        for (var tick = beforeGrip; tick <= EndTick(hz); tick++)
        {
            replay.Play(tick);
            replay.Play(tick);
        }
        Trace($"scrub-and-repeat {hz} Hz", replay);
        Assert.Equal(expectedTicks, replay.Markers.Select(item => item.Tick));
        Assert.Equal(1, replay.Count("detach:release"));
        replay.AssertNothingHeld();
    }

    [Theory]
    [MemberData(nameof(Rates))]
    public void SimulationADroppedTickStillFiresEveryCrossedMarkerOnceInOrder(int hz, int[] expectedTicks)
    {
        var replay = Replay(hz);
        // Drop the grip tick, then a long hitch that spans the knock and the release.
        var dropped = new HashSet<int> { expectedTicks[0] };
        for (var tick = expectedTicks[1] - 2; tick < expectedTicks[2] + 2; tick++) dropped.Add(tick);
        for (var tick = 0; tick <= EndTick(hz); tick++)
            if (!dropped.Contains(tick)) replay.Play(tick);
        Trace($"dropped-ticks {hz} Hz", replay);

        Assert.Equal(["grip", "knock", "release", "rearFootPlant"], replay.Markers.Select(item => item.Name));
        Assert.Equal([expectedTicks[0] + 1, expectedTicks[2] + 2, expectedTicks[2] + 2, expectedTicks[3]], replay.Markers.Select(item => item.Tick));
        Assert.Equal(1, replay.Count("detach:release"));
        replay.AssertNothingHeld();
    }

    public static TheoryData<int, int?, string[], int, int> Cancellations
    {
        get
        {
            var data = new TheoryData<int, int?, string[], int, int>();
            foreach (var hz in new[] { 30, 60, 120 })
            {
                data.Add(hz, null, ["grip", "knock", "release", "rearFootPlant"], 1, 0);
                data.Add(hz, 36, [], 0, 0);
                data.Add(hz, 54, ["grip", "knock"], 0, 1);
                data.Add(hz, 72, ["grip", "knock", "release"], 1, 0);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cancellations))]
    public void SimulationCancellingBeforeDuringOrAfterContactClearsAnActiveGripOnceAndSuppressesLaterMarkers(
        int hz, int? cancelFrame, string[] expectedMarkers, int expectedReleases, int expectedCleanups)
    {
        var replay = Replay(hz);
        var cancelTick = cancelFrame is { } frame ? FirstCrossing(frame, hz) : (int?)null;
        for (var tick = 0; tick <= EndTick(hz); tick++)
        {
            if (tick == cancelTick) replay.Cancel(tick);
            replay.Play(tick);
            // The cancel signal repeats every few ticks after the first one.
            if (cancelTick is { } first && tick > first && (tick - first) % 7 == 0) replay.Cancel(tick);
        }
        Trace($"cancel {(cancelFrame is null ? "none" : $"frame {cancelFrame}")} {hz} Hz", replay);

        Assert.Equal(expectedMarkers, replay.Markers.Select(item => item.Name));
        Assert.Equal(expectedReleases, replay.Count("detach:release"));
        Assert.Equal(expectedCleanups, replay.Count("cleanup"));
        // No duplicate side effect of any kind, and nothing left held.
        Assert.Equal(replay.Effects.Count, replay.Effects.Select(item => item.Name).Distinct().Count());
        replay.AssertNothingHeld();
        // Cancelled actions never deliver the pending plant.
        if (cancelFrame is not null) Assert.DoesNotContain(replay.Effects, item => item.Name == "rearFootPlant");
    }

    // ---------------------------------------------------------------------

    private const int SourceNumerator = 24, SourceDenominator = 1;
    private static int EndTick(int hz) => FirstCrossing(120, hz) + hz / 2;
    private static int FirstCrossing(int frame, int hz) => (int)Math.Ceiling((double)frame * SourceDenominator * hz / SourceNumerator);

    private static GripReplay Replay(int hz)
    {
        var vector = Vector();
        Assert.Equal(SourceNumerator, vector["rate"]!["numerator"]!.GetValue<int>());
        Assert.Equal(SourceDenominator, vector["rate"]!["denominator"]!.GetValue<int>());
        var events = vector["events"]!.AsArray().Select(item => (item!["name"]!.GetValue<string>(), item["frame"]!.GetValue<int>())).ToArray();
        var contact = vector["contacts"]!.AsArray().Single()!;
        Assert.Equal([42, 60], contact["frames"]!.AsArray().Select(item => item!.GetValue<int>()));
        return new GripReplay(events, hz);
    }

    private void Trace(string label, GripReplay replay) =>
        output.WriteLine(JsonSerializer.Serialize(new { p00 = "gameplay-simulation", label, effects = replay.Effects.Select(item => $"{item.Tick}:{item.Name}") }));

    private static JsonNode Vector()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "fixtures", "performance", "hall-010.performance-test.json");
            if (File.Exists(candidate)) return JsonNode.Parse(File.ReadAllText(candidate))!;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("fixtures/performance/hall-010.performance-test.json was not found above the test output directory.");
    }

    /// <summary>
    /// The test-only replay clock. A marker is crossed at tick k when k / hz
    /// reaches its source time, compared in integers so 30 Hz never rounds a
    /// 1.75 s event onto the wrong tick. Continuous play fires what lies in
    /// (previous sample, this sample]; nothing else does.
    /// </summary>
    private sealed class GripReplay((string Name, int Frame)[] events, int hz)
    {
        private static readonly string[] MarkerNames = ["grip", "knock", "release", "rearFootPlant"];
        private int? previous;
        private bool cancelled, grip, attached, ik;

        public List<(int Tick, string Name)> Effects { get; } = [];
        public IEnumerable<(int Tick, string Name)> Markers => Effects.Where(item => MarkerNames.Contains(item.Name));
        public int Count(string name) => Effects.Count(item => item.Name == name);

        private bool Reached(int tick, int frame) => (long)tick * SourceNumerator >= (long)frame * SourceDenominator * hz;

        public void Play(int tick)
        {
            foreach (var (name, frame) in events)
            {
                var already = previous is { } last && Reached(last, frame);
                if (already || !Reached(tick, frame) || cancelled) continue;
                Effects.Add((tick, name));
                switch (name)
                {
                    case "grip":
                        grip = attached = ik = true;
                        break;
                    case "release" when grip:
                        grip = attached = ik = false;
                        Effects.Add((tick, "detach:release"));
                        break;
                }
            }
            previous = previous is { } prior ? Math.Max(prior, tick) : tick;
        }

        /// <summary>A paused scrub moves the clock and emits nothing.</summary>
        public void Scrub(int tick) => previous = tick;

        public void Cancel(int tick)
        {
            if (cancelled) return;
            cancelled = true;
            if (!grip) return;
            grip = attached = ik = false;
            Effects.Add((tick, "cleanup"));
        }

        public void AssertNothingHeld()
        {
            Assert.False(grip, "A grip is still held.");
            Assert.False(attached, "The hand is still attached to the handle.");
            Assert.False(ik, "Hand IK is still active.");
        }
    }
}
