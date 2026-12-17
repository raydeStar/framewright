using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit.Abstractions;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// P00 · 3D playback, server half (docs/goals/directed-performance.md, section 7).
///
/// The 60 cm "Step forward" fixture moves the hips 0, 0.30 and 0.60 m along +Z
/// at 0, 1 and 2 s. These tests record what the motion-sample service says at
/// those times, at the loop seam and at an exact interior STEP key, for an
/// object that holds its root (Hold) and one that takes the travel as an
/// object offset (Offset). Positions in a sample are in the model's own space;
/// with identity rotation and unit scale the documented basis composes them
/// once: world = sampled object position + sampled joint position.
///
/// A test named "...Diverges..." pinned the value observed at P00 and named the
/// value the plan expects. P01 changed that behavior, so those two tests were
/// flipped deliberately: they now hold the seam and the STEP key to the plan
/// and fail against the P00 service (recorded in section 7 of the goal). The
/// bindings here are new, so they play under scene motion (version 2).
/// The browser half is e2e/directed-performance-p01.spec.ts.
/// </summary>
public sealed class DirectedPerformanceP00PlaybackTests(ITestOutputHelper output)
{
    private const double OneFrame = 1d / 24;
    private const double Millimetre = 0.001;
    private const double TravelPerSecond = 0.30;
    private static readonly string[] Landmarks = ["Hips", "LeftHand", "LeftFoot"];

    [Fact]
    public async Task StepForwardHoldStaysPutAndOffsetTravelsThirtyCentimetresASecondWithTheRootLeftAtRest()
    {
        using var studio = await Studio.CreateAsync();
        Guid hold = Guid.NewGuid(), offset = Guid.NewGuid();
        await studio.SaveAsync([
            Instance(hold, studio.Figure, "Hold", [-1, 0, 0], Clip(studio.Clips, "Step forward", loop: false, rootMotion: "Hold")),
            Instance(offset, studio.Figure, "Offset", [1, 0, 0], Clip(studio.Clips, "Step forward", loop: false, rootMotion: "Offset")),
        ]);

        foreach (var time in new[] { 0d, 1d, 2d })
        {
            var held = await studio.SampleAsync(hold, time);
            var moved = await studio.SampleAsync(offset, time);
            Log("step-forward", "Hold", time, held, [-1, 0, 0]);
            Log("step-forward", "Offset", time, moved, [1, 0, 0]);

            // Instance travel: Hold leaves the object where it was put; Offset
            // moves it by the clip's root travel, once.
            Near([-1, 0, 0], held.Position, $"Hold object at {time} s");
            Near([1, 0, TravelPerSecond * time], moved.Position, $"Offset object at {time} s");
            Near([0, 0, 0], held.RootOffset, $"Hold root offset at {time} s");
            Near([0, 0, TravelPerSecond * time], moved.RootOffset, $"Offset root offset at {time} s");

            // Local root: the extracted travel is no longer in the pose.
            Near(held.Rest("Hips"), held.Joint("Hips"), $"Hold local root at {time} s");
            Near(moved.Rest("Hips"), moved.Joint("Hips"), $"Offset local root at {time} s");

            // World landmarks, composed once, and the service's own scene positions agree.
            foreach (var bone in Landmarks)
            {
                Near(Add([-1, 0, 0], held.Rest(bone)), held.World(bone), $"Hold {bone} at {time} s");
                Near(Add([1, 0, TravelPerSecond * time], moved.Rest(bone)), moved.World(bone), $"Offset {bone} at {time} s");
                Near(held.World(bone), held.Scene(bone), $"Hold {bone} scene position at {time} s");
                Near(moved.World(bone), moved.Scene(bone), $"Offset {bone} scene position at {time} s");
            }
        }
    }

    [Fact]
    public async Task TheLoopSeamStartsTheNextCycleAndAMovingLoopKeepsTheDistanceItHasCovered()
    {
        using var studio = await Studio.CreateAsync();
        Guid loop = Guid.NewGuid();
        await studio.SaveAsync([Instance(loop, studio.Figure, "Loop", [0, 0, 0], Clip(studio.Clips, "Step forward", loop: true, rootMotion: "Offset"))]);

        var observed = new Dictionary<double, Sample>();
        foreach (var time in new[] { 2 - OneFrame, 2d, 2 + OneFrame, 1.95, 2.05 })
        {
            var sample = await studio.SampleAsync(loop, time);
            Log("loop-seam", "Loop Offset", time, sample, [0, 0, 0]);
            observed[time] = sample;
        }

        // A moving loop adds one cycle's travel per cycle, so the distance read
        // back from the object (0.30 m a second) is continuous across the seam.
        foreach (var time in observed.Keys)
            Assert.Equal(time, observed[time].RootOffset[2] / TravelPerSecond, 3);

        // The seam belongs to the next cycle, as the viewport's clock always had
        // it. At P00 the service answered the end pose here (clip time 2, travel
        // 0.60 m) and the start pose one frame later: this assertion failed then.
        Assert.Equal(0, observed[2d].ClipTime, 6);
        Assert.Equal(1, observed[2d].Cycle);
        Assert.Equal("Looping", observed[2d].Phase);
        Assert.Equal(2 - OneFrame, observed[2 - OneFrame].ClipTime, 4);
        Assert.Equal(0, observed[2 - OneFrame].Cycle);
        Assert.Equal(OneFrame, observed[2 + OneFrame].ClipTime, 4);
        Near(observed[2d].Rest("Hips"), observed[2d].Joint("Hips"), "the pelvis at the seam, in the skeleton's own space");
    }

    [Fact]
    public async Task ALateQueryOnANonLoopingClipIsRefusedWhileTheEndPoseIsAnsweredOnTheEnd()
    {
        using var studio = await Studio.CreateAsync();
        Guid hold = Guid.NewGuid(), offset = Guid.NewGuid();
        await studio.SaveAsync([
            Instance(hold, studio.Figure, "Hold", [-1, 0, 0], Clip(studio.Clips, "Step forward", loop: false, rootMotion: "Hold")),
            Instance(offset, studio.Figure, "Offset", [1, 0, 0], Clip(studio.Clips, "Step forward", loop: false, rootMotion: "Offset")),
        ]);

        var end = await studio.SampleAsync(offset, 2);
        Near([1, 0, 0.60], end.Position, "Offset object on the last key");
        foreach (var (id, name) in new[] { (hold, "Hold"), (offset, "Offset") })
        {
            // The strict API refuses a time past a non-looping clip. A scene
            // that holds the last pose is a separate evaluation policy (P01);
            // it must not weaken this refusal.
            using var late = await studio.Client.GetAsync(studio.SampleUrl(id, 2 + OneFrame));
            var body = await late.Content.ReadAsStringAsync();
            output.WriteLine(JsonSerializer.Serialize(new { probe = "late-non-loop", instance = name, time = Round(2 + OneFrame), status = (int)late.StatusCode, body }));
            Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
            Assert.Contains("runs for 2 seconds", body);
        }
    }

    [Fact]
    public async Task AtAnExactInteriorStepKeyTheServiceTakesThatKeyAsGltfDoes()
    {
        using var studio = await Studio.CreateAsync();
        var stepClips = await studio.ImportAsync(File.ReadAllBytes(ModelFixtures.Path("clip-step-keys.glb")), "clip-step-keys.glb");
        Guid step = Guid.NewGuid(), arm = Guid.NewGuid();
        await studio.SaveAsync([
            Instance(step, studio.Figure, "Step forward STEP", [0, 0, 0], Clip(stepClips, "Step forward STEP", loop: false, rootMotion: "Offset")),
            Instance(arm, studio.Figure, "Arm raise STEP", [3, 0, 0], Clip(stepClips, "Arm raise STEP", loop: false, rootMotion: "Hold")),
        ]);

        var travel = new Dictionary<double, double>();
        var hand = new Dictionary<double, double[]>();
        foreach (var time in new[] { 1 - OneFrame, 1d, 1 + OneFrame, 0.95, 1.05 })
        {
            var stepped = await studio.SampleAsync(step, time);
            var raised = await studio.SampleAsync(arm, time);
            Log("step-key", "Step forward STEP Offset", time, stepped, [0, 0, 0]);
            Log("step-key", "Arm raise STEP Hold", time, raised, [3, 0, 0]);
            travel[time] = stepped.RootOffset[2];
            hand[time] = raised.Joint("LeftHand");
        }

        // Either side of the key the service holds the right key.
        Assert.Equal(0, travel[1 - OneFrame], 4);
        Assert.Equal(0, travel[0.95], 4);
        Assert.Equal(0.30, travel[1 + OneFrame], 4);
        Assert.Equal(0.30, travel[1.05], 4);

        // Exactly on the interior key glTF requires that key's value: 0.30 m,
        // and the arm at 45 degrees. At P00 ClipSampler.ValueAt selected the
        // previous key (0 m, the arm at rest) and these assertions failed.
        Assert.Equal(0.30, travel[1d], 4);
        Assert.Equal(hand[1 + OneFrame], hand[1d]);
        Assert.NotEqual(hand[1 - OneFrame], hand[1d]);
    }

    // ---------------------------------------------------------------------

    private void Log(string probe, string instance, double time, Sample sample, double[] placed)
    {
        var world = Landmarks.ToDictionary(bone => bone, bone => sample.World(bone).Select(Round).ToArray());
        output.WriteLine(JsonSerializer.Serialize(new
        {
            probe, instance, time = Round(time), units = "m",
            objectTravel = Subtract(sample.Position, placed).Select(Round).ToArray(),
            rootOffset = sample.RootOffset.Select(Round).ToArray(),
            localRoot = Subtract(sample.Joint("Hips"), sample.Rest("Hips")).Select(Round).ToArray(),
            world,
        }));
    }

    private static void Near(double[] expected, double[] actual, string what)
    {
        for (var axis = 0; axis < 3; axis++)
            Assert.True(Math.Abs(expected[axis] - actual[axis]) <= Millimetre,
                $"{what}: axis {"XYZ"[axis]} expected {expected[axis]:0.####} m, observed {actual[axis]:0.####} m, delta {(actual[axis] - expected[axis]) * 1000:0.#} mm.");
    }

    private static double[] Add(double[] a, double[] b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
    private static double[] Subtract(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    private static double Round(double value) => Math.Round(value, 4);

    private static object Clip(Guid clipAssetId, string clipName, bool loop, string rootMotion) =>
        new { clipAssetId, clipName, start = 0d, end = 2d, speed = 1d, time = 0d, loop, rootMotion };

    private static object Instance(Guid id, Guid assetId, string name, double[] position, object clip) =>
        new { id, assetId, name, position, rotation = (double[])[0d, 0d, 0d], scale = (double[])[1d, 1d, 1d], clip };

    private sealed record Sample(
        double[] Position, double[] RootOffset,
        Dictionary<string, (double[] Position, double[] RestPosition, double[] WorldPosition)> Joints,
        double ClipTime, long Cycle, string Phase)
    {
        public double[] Joint(string bone) => Joints[bone].Position;
        public double[] Rest(string bone) => Joints[bone].RestPosition;
        /// <summary>The joint's scene position as the service itself reports it.</summary>
        public double[] Scene(string bone) => Joints[bone].WorldPosition;
        /// <summary>The documented basis for identity rotation and unit scale: object position plus model-space joint.</summary>
        public double[] World(string bone) => Add(Position, Joint(bone));
    }

    private sealed class Studio : IDisposable
    {
        private readonly StudioApiFactory factory;
        private Guid sceneId;
        private int version = 1;
        public HttpClient Client { get; }
        public Guid Figure { get; private set; }
        public Guid Clips { get; private set; }

        private Studio()
        {
            factory = new StudioApiFactory();
            Client = factory.CreateClient();
        }

        public static async Task<Studio> CreateAsync()
        {
            var studio = new Studio();
            studio.Figure = await studio.ImportAsync(ModelFixtures.RiggedFigure(), "rigged-figure.glb");
            studio.Clips = await studio.ImportAsync(ModelFixtures.ClipArmRaise(), "clip-arm-raise.glb");
            using var created = await studio.Client.PostAsJsonAsync("/api/scenes", new { name = "P00 playback" });
            created.EnsureSuccessStatusCode();
            using var scene = await created.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidOperationException();
            studio.sceneId = scene.RootElement.GetProperty("id").GetGuid();
            return studio;
        }

        public async Task SaveAsync(object[] instances)
        {
            using var saved = await Client.PutAsJsonAsync($"/api/scenes/{sceneId}", new
            {
                expectedVersion = version, name = "P00 playback",
                camera = new { yaw = 0.9, pitch = 0.4, distance = 8d, target = (double[])[0d, 1d, 0d], fieldOfView = 38d },
                environment = new { keyIntensity = 2.2, keyYaw = 0.8, keyPitch = 0.9, ambientIntensity = 1.4 },
                instances,
            });
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
            version++;
        }

        public string SampleUrl(Guid instanceId, double time) =>
            $"/api/scenes/{sceneId}/instances/{instanceId}/motion-sample?time={time.ToString("R", CultureInfo.InvariantCulture)}";

        public async Task<Sample> SampleAsync(Guid instanceId, double time)
        {
            using var response = await Client.GetAsync(SampleUrl(instanceId, time));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var document = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidOperationException();
            var root = document.RootElement;
            static double[] Numbers(JsonElement element) => [.. element.EnumerateArray().Select(value => value.GetDouble())];
            return new Sample(
                Numbers(root.GetProperty("position")), Numbers(root.GetProperty("rootOffset")),
                root.GetProperty("joints").EnumerateArray().ToDictionary(
                    joint => joint.GetProperty("bone").GetString()!,
                    joint => (Numbers(joint.GetProperty("position")), Numbers(joint.GetProperty("restPosition")), Numbers(joint.GetProperty("worldPosition")))),
                root.GetProperty("clipTime").GetDouble(), root.GetProperty("cycle").GetInt64(), root.GetProperty("phase").GetString()!);
        }

        public async Task<Guid> ImportAsync(byte[] bytes, string fileName)
        {
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("model/gltf-binary");
            content.Add(file, "file", fileName);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/assets/models") { Content = content };
            request.Headers.Add("X-Storyboard-Studio", "1");
            using var response = await Client.SendAsync(request);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var asset = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidOperationException();
            return asset.RootElement.GetProperty("id").GetGuid();
        }

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
        }
    }
}
