using System.Text.Json;
using StoryboardStudio.Api.Services;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// A rigid part's pivot and axis are the object's own. However the object is
/// placed, turned, or scaled, its own hinge stays exactly where it was and the
/// rest swings about its own axis. The viewport's rigidMotion.ts is held to
/// the same shared cases, so the service and the screen give the same numbers.
/// </summary>
public sealed class RigidMotionPivotTests
{
    [Fact]
    public void APivotOnATurnedObjectStaysAtTheObjectsOwnPoint()
    {
        // Turned a quarter about Y, hinged one metre along its own X.
        var motion = new RigidMotionSampler.Motion([1, 0, 0], "Y", 0, Math.PI / 2, 2, false, RigidMotionSampler.CurrentVersion);
        double[] position = [0, 0, 0], rotation = [0, Math.PI / 2, 0], scale = [1, 1, 1];
        foreach (var time in (double[])[0, 0.5, 1, 2])
        {
            var sampled = RigidMotionSampler.Sample(motion, position, rotation, scale, time);
            Assert.True(sampled.Ok, sampled.Error);
            AssertNear([0, 0, -1], Placed(motion.Pivot, sampled.Position, sampled.Rotation, scale));
        }
    }

    [Fact]
    public void TheServiceGivesTheSharedCasesNumbers()
    {
        foreach (var item in Cases())
        {
            var sampled = RigidMotionSampler.Sample(item.Motion, item.Position, item.Rotation, item.Scale, item.Time);
            Assert.True(sampled.Ok, $"{item.Name}: {sampled.Error}");
            Assert.True(item.ExpectedPosition.SequenceEqual(sampled.Position), $"{item.Name}: position [{string.Join(", ", sampled.Position)}]");
            Assert.True(item.ExpectedRotation.SequenceEqual(sampled.Rotation), $"{item.Name}: rotation [{string.Join(", ", sampled.Rotation)}]");
            Assert.Equal(item.ExpectedAngle, sampled.Angle);
        }
    }

    /// <summary>
    /// Checked against geometry rather than the sampler's own arithmetic: at
    /// every time the drawn object is its resting self turned by the swing
    /// angle about the line through its own hinge along its own axis.
    /// </summary>
    [Fact]
    public void EverySharedCaseIsItsRestingSelfTurnedAboutItsOwnHingeLine()
    {
        foreach (var item in Cases())
        {
            var hinge = Placed(item.Motion.Pivot, item.Position, item.Rotation, item.Scale);
            double[] along = [.. item.Motion.Pivot];
            along[Array.IndexOf(RigidMotionSampler.Axes, item.Motion.Axis)] += 1;
            var direction = Normalize(Subtract(Placed(along, item.Position, item.Rotation, item.Scale), hinge));

            for (var step = 0; step <= 4; step++)
            {
                var time = item.Motion.Seconds * step / 4;
                var sampled = RigidMotionSampler.Sample(item.Motion, item.Position, item.Rotation, item.Scale, time);
                Assert.True(sampled.Ok, $"{item.Name}: {sampled.Error}");
                foreach (var corner in (double[][])[[0, 0, 0], [0.5, -0.5, 0.5], [-0.5, 0.5, -0.5], [1, 1, 0], [0, -1, 1]])
                {
                    var rest = Placed(corner, item.Position, item.Rotation, item.Scale);
                    var expected = Add(hinge, TurnAbout(direction, sampled.Angle, Subtract(rest, hinge)));
                    AssertNear(expected, Placed(corner, sampled.Position, sampled.Rotation, item.Scale), $"{item.Name} at {time} s");
                }
            }
        }
    }

    [Fact]
    public void AnObjectWithNoTurnAndUnitScaleSwingsExactlyAsBefore()
    {
        // Before the pivot was read in the object's own space it was an offset
        // in scene axes. With no turn and no scale the two readings are the
        // same point, so these motions are unchanged.
        var motion = new RigidMotionSampler.Motion([-1, 0.5, 0.25], "Z", 0.2, 1.4, 3, true, RigidMotionSampler.CurrentVersion);
        var sampled = RigidMotionSampler.Sample(motion, [4, 1, -2], [0, 0, 0], [1, 1, 1], 1.2);
        var angle = 0.2 + 1.2 * 0.8;
        double[] before =
        [
            4 + -1 - (-1 * Math.Cos(angle) - 0.5 * Math.Sin(angle)),
            1 + 0.5 - (-1 * Math.Sin(angle) + 0.5 * Math.Cos(angle)),
            -2,
        ];
        AssertNear(before, sampled.Position);
        AssertNear([0, 0, angle], sampled.Rotation);
    }

    /// <summary>
    /// A finished still names no version, and is described from these numbers.
    /// They were recorded from the arithmetic that drew it, so they are held
    /// exactly, not nearly.
    /// </summary>
    [Fact]
    public void ASwingSavedBeforeItsHingeWasItsOwnPlaysExactlyAsItWasDrawn()
    {
        foreach (var item in LegacyCases())
            foreach (var (time, position, rotation, angle) in item.Samples)
            {
                var sampled = RigidMotionSampler.Sample(item.Motion, item.Position, item.Rotation, item.Scale, time);
                Assert.True(sampled.Ok, $"{item.Name}: {sampled.Error}");
                Assert.True(position.SequenceEqual(sampled.Position), $"{item.Name} at {time} s: position [{string.Join(", ", sampled.Position)}]");
                Assert.True(rotation.SequenceEqual(sampled.Rotation), $"{item.Name} at {time} s: rotation [{string.Join(", ", sampled.Rotation)}]");
                Assert.Equal(angle, sampled.Angle);
            }
    }

    [Fact]
    public void AnOldSwingMovesToItsOwnHingeOnlyWhereThatPlaysTheSameSwing()
    {
        foreach (var item in LegacyCases())
        {
            var own = RigidMotionSampler.OwnHinge(item.Motion, item.Position, item.Rotation, item.Scale);
            if (item.OwnHinge is null)
            {
                Assert.True(own is null, $"{item.Name}: no pivot plays this, but [{string.Join(", ", own ?? [])}] was offered.");
                continue;
            }
            Assert.True(own is not null, $"{item.Name}: it has a hinge of its own, but none was offered.");
            Assert.True(item.OwnHinge.SequenceEqual(own), $"{item.Name}: hinge [{string.Join(", ", own)}]");
            // Across the whole swing, at times the conversion itself never tried.
            var carried = item.Motion with { Pivot = own, Version = RigidMotionSampler.CurrentVersion };
            for (var step = 0; step <= 97; step++)
            {
                var time = item.Motion.Seconds * step / 97;
                var before = RigidMotionSampler.Sample(item.Motion, item.Position, item.Rotation, item.Scale, time);
                var after = RigidMotionSampler.Sample(carried, item.Position, item.Rotation, item.Scale, time);
                for (var axis = 0; axis < 3; axis++)
                {
                    Assert.True(Math.Abs(before.Position[axis] - after.Position[axis]) < 0.00015, $"{item.Name} at {time} s: [{string.Join(", ", before.Position)}] became [{string.Join(", ", after.Position)}]");
                    Assert.True(Math.Abs(before.Rotation[axis] - after.Rotation[axis]) < 0.00015, $"{item.Name} at {time} s: turned [{string.Join(", ", before.Rotation)}] became [{string.Join(", ", after.Rotation)}]");
                }
            }
        }
    }

    [Fact]
    public void AnObjectWithNoThreeAxisScaleIsRefused()
    {
        var motion = new RigidMotionSampler.Motion([0, 0, 0], "Y", 0, 1, 1, false, RigidMotionSampler.CurrentVersion);
        Assert.False(RigidMotionSampler.Sample(motion, [0, 0, 0], [0, 0, 0], [1, 1], 0.5).Ok);
    }

    private sealed record Case(string Name, double[] Position, double[] Rotation, double[] Scale, RigidMotionSampler.Motion Motion, double Time,
        double[] ExpectedPosition, double[] ExpectedRotation, double ExpectedAngle);

    private sealed record LegacyCase(string Name, double[] Position, double[] Rotation, double[] Scale, RigidMotionSampler.Motion Motion, double[]? OwnHinge,
        (double Time, double[] Position, double[] Rotation, double Angle)[] Samples);

    private static List<LegacyCase> LegacyCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture("legacy-cases.json")));
        var cases = document.RootElement.GetProperty("cases").EnumerateArray().Select(item =>
        {
            var motion = item.GetProperty("motion");
            return new LegacyCase(item.GetProperty("name").GetString()!, Numbers(item, "position"), Numbers(item, "rotation"), Numbers(item, "scale"),
                new RigidMotionSampler.Motion(Numbers(motion, "pivot"), motion.GetProperty("axis").GetString()!, motion.GetProperty("fromRadians").GetDouble(),
                    motion.GetProperty("toRadians").GetDouble(), motion.GetProperty("seconds").GetDouble(), motion.GetProperty("pingPong").GetBoolean(), RigidMotionSampler.LegacyVersion),
                item.GetProperty("ownHinge").ValueKind == JsonValueKind.Null ? null : Numbers(item, "ownHinge"),
                [.. item.GetProperty("samples").EnumerateArray().Select(sample => (sample.GetProperty("time").GetDouble(),
                    Numbers(sample, "position"), Numbers(sample, "rotation"), sample.GetProperty("angle").GetDouble()))]);
        }).ToList();
        Assert.Contains(cases, item => item.OwnHinge is null);
        Assert.Contains(cases, item => item.OwnHinge is not null);
        return cases;
    }

    private static double[] Numbers(JsonElement element, string name) => [.. element.GetProperty(name).EnumerateArray().Select(x => x.GetDouble())];

    private static string Fixture(string name)
    {
        var probe = new DirectoryInfo(AppContext.BaseDirectory);
        while (probe is not null && !File.Exists(Path.Combine(probe.FullName, "fixtures", "rigid-motion", name))) probe = probe.Parent;
        return Path.Combine(probe?.FullName ?? throw new InvalidOperationException("The shared rigid-motion cases were not found."), "fixtures", "rigid-motion", name);
    }

    private static List<Case> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixture("cases.json")));
        var cases = document.RootElement.GetProperty("cases").EnumerateArray().Select(item =>
        {
            var motion = item.GetProperty("motion");
            var expected = item.GetProperty("expected");
            return new Case(item.GetProperty("name").GetString()!, Numbers(item, "position"), Numbers(item, "rotation"), Numbers(item, "scale"),
                new RigidMotionSampler.Motion(Numbers(motion, "pivot"), motion.GetProperty("axis").GetString()!, motion.GetProperty("fromRadians").GetDouble(),
                    motion.GetProperty("toRadians").GetDouble(), motion.GetProperty("seconds").GetDouble(), motion.GetProperty("pingPong").GetBoolean(), motion.GetProperty("motionVersion").GetInt32()),
                item.GetProperty("time").GetDouble(), Numbers(expected, "position"), Numbers(expected, "rotation"), expected.GetProperty("angle").GetDouble());
        }).ToList();
        Assert.NotEmpty(cases);
        return cases;
    }

    /// <summary>An object's own point in the scene, as three.js draws it: scaled, turned Rz then Ry then Rx, then moved.</summary>
    private static double[] Placed(double[] local, double[] position, double[] rotation, double[] scale)
    {
        var (x, y, z) = (local[0] * scale[0], local[1] * scale[1], local[2] * scale[2]);
        (x, y) = (x * Math.Cos(rotation[2]) - y * Math.Sin(rotation[2]), x * Math.Sin(rotation[2]) + y * Math.Cos(rotation[2]));
        (x, z) = (x * Math.Cos(rotation[1]) + z * Math.Sin(rotation[1]), -x * Math.Sin(rotation[1]) + z * Math.Cos(rotation[1]));
        (y, z) = (y * Math.Cos(rotation[0]) - z * Math.Sin(rotation[0]), y * Math.Sin(rotation[0]) + z * Math.Cos(rotation[0]));
        return [x + position[0], y + position[1], z + position[2]];
    }

    /// <summary>Rodrigues' turn of <paramref name="v"/> about the unit <paramref name="k"/>.</summary>
    private static double[] TurnAbout(double[] k, double angle, double[] v)
    {
        double c = Math.Cos(angle), s = Math.Sin(angle);
        var dot = k[0] * v[0] + k[1] * v[1] + k[2] * v[2];
        double[] cross = [k[1] * v[2] - k[2] * v[1], k[2] * v[0] - k[0] * v[2], k[0] * v[1] - k[1] * v[0]];
        return [.. Enumerable.Range(0, 3).Select(i => v[i] * c + cross[i] * s + k[i] * dot * (1 - c))];
    }

    private static double[] Add(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
    private static double[] Subtract(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    private static double[] Normalize(double[] v)
    {
        var length = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        return [v[0] / length, v[1] / length, v[2] / length];
    }

    // The service rounds to ten-thousandths, so a point a few metres out can
    // land a few ten-thousandths of a metre from the exact answer.
    private static void AssertNear(double[] expected, double[] actual, string because = "")
    {
        for (var axis = 0; axis < 3; axis++)
            Assert.True(Math.Abs(expected[axis] - actual[axis]) < 0.002,
                $"{because} expected [{string.Join(", ", expected.Select(v => v.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)))}], got [{string.Join(", ", actual.Select(v => v.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)))}]");
    }
}
