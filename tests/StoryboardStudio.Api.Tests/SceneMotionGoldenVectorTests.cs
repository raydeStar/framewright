using System.Text.Json.Nodes;
using StoryboardStudio.Api.Services;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P01 · the scene-motion rules, held to fixtures/motion/scene-motion.golden.json.
///
/// The browser's unit/sceneMotion.test.ts reads the same file and runs the same
/// cases through sceneMotion.ts, so the service and the viewport are held to one
/// set of hand-worked numbers rather than to each other.
/// </summary>
public sealed class SceneMotionGoldenVectorTests
{
    private static readonly JsonNode Golden = Load();

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var item in Golden["cases"]!.AsArray()) data.Add(item!["name"]!.GetValue<string>());
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheServiceReachesEveryGoldenVector(string name)
    {
        var item = Golden["cases"]!.AsArray().Single(candidate => candidate!["name"]!.GetValue<string>() == name)!;
        var tolerance = Golden["tolerance"]!.GetValue<double>();
        var source = Golden["tracks"]![item["track"]!.GetValue<string>()]!;
        var channel = new GlbClipChannel(
            "Hips", "translation", source["interpolation"]!.GetValue<string>(),
            Doubles(source["times"]!),
            [.. source["values"]!.AsArray().Select(value => Doubles(value!))]);
        var rest = Doubles(source["rest"]!);
        var binding = item["binding"]!;
        var start = binding["start"]!.GetValue<double>();
        var end = binding["end"]!.GetValue<double>();
        var mode = item["mode"]!.GetValue<string>() == "strict" ? SceneMotion.Mode.Strict : SceneMotion.Mode.Scene;

        var clock = SceneMotion.ClockAt(start, end, binding["speed"]!.GetValue<double>(), binding["loop"]!.GetValue<bool>(),
            item["time"]!.GetValue<double>(), mode);
        var expect = item["expect"]!;
        if (expect["error"] is not null)
        {
            Assert.False(clock.Ok);
            return;
        }
        Assert.True(clock.Ok, clock.Error);
        Assert.Equal(expect["clipTime"]!.GetValue<double>(), clock.ClipTime, tolerance);
        Assert.Equal(expect["cycle"]!.GetValue<long>(), clock.Cycle);
        Assert.Equal(expect["phase"]!.GetValue<string>(), clock.Phase);

        var root = SceneMotion.RootAt(channel, rest, start, end, clock,
            binding["motionVersion"]!.GetValue<int>(), binding["rootMotion"]!.GetValue<string>() == "Offset");
        Near(Doubles(expect["rootPose"]!), root.Pose, tolerance);
        var instance = item["instance"]!;
        var position = Doubles(instance["position"]!);
        var rotation = Doubles(instance["rotation"]!);
        var scale = Doubles(instance["scale"]!);
        Near(Doubles(expect["objectPosition"]!), SceneMotion.Place(position, rotation, scale, root.Offset), tolerance);
        Near(Doubles(expect["pelvis"]!), SceneMotion.Place(position, rotation, scale,
            [root.Pose[0] + root.Offset[0], root.Pose[1] + root.Offset[1], root.Pose[2] + root.Offset[2]]), tolerance);
    }

    [Fact]
    public void TheGoldenVectorsCoverEveryRuleTheyAreMeantToHold()
    {
        var names = Golden["cases"]!.AsArray().Select(item => item!["name"]!.GetValue<string>()).ToArray();
        Assert.True(names.Length >= 25);
        foreach (var needed in new[] { "loop seam", "nonzero trim", "turned and doubled", "STEP: exactly on a key", "shortened clip", "legacy:", "strict:" })
            Assert.Contains(names, name => name.Contains(needed, StringComparison.Ordinal));
    }

    private static void Near(double[] expected, double[] actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++) Assert.Equal(expected[index], actual[index], tolerance);
    }

    private static double[] Doubles(JsonNode node) => [.. node.AsArray().Select(value => value!.GetValue<double>())];

    private static JsonNode Load()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "fixtures", "motion", "scene-motion.golden.json");
            if (File.Exists(candidate)) return JsonNode.Parse(File.ReadAllText(candidate))!;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("fixtures/motion/scene-motion.golden.json was not found above the test output directory.");
    }
}
