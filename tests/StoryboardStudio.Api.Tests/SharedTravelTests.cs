using Microsoft.Extensions.Configuration;
using StoryboardStudio.Api.Services;

namespace StoryboardStudio.Api.Tests;

public sealed class VideoTakeFactAttribute : FactAttribute
{
    public VideoTakeFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FRAMEWRIGHT_VIDEO_TAKE")))
            Skip = "Set FRAMEWRIGHT_VIDEO_TAKE and FRAMEWRIGHT_P04_RAC_CHECKOUT to exercise a real compiler export.";
    }
}

public sealed class SharedTravelTests
{
    [VideoTakeFact]
    public void RealTakeCarriesItsPelvisOnceAndRecoversAtRest()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Integrations:ReferenceAssetCompiler:CheckoutPath"] = Environment.GetEnvironmentVariable("FRAMEWRIGHT_P04_RAC_CHECKOUT")
        }).Build();
        var inspected = GlbModelInspector.Inspect(File.ReadAllBytes(Environment.GetEnvironmentVariable("FRAMEWRIGHT_VIDEO_TAKE")!),
            skeletonProfiles: new CompilerSkeletonProfiles(config).Load());
        Assert.True(inspected.Ok, inspected.Error);
        var profile = inspected.Profile!;
        var rig = profile.Rig;
        Assert.True(rig.AnimationReady, string.Join(" ", rig.Findings));
        Assert.Equal("coat_hero_video", rig.ProfileId);
        Assert.Equal("center_of_mass", rig.Bones.First(b => b.Parent is null).Name);
        Assert.NotEmpty(profile.Clips);
        foreach (var clip in profile.Clips)
        {
            Assert.True(clip.Supported, string.Join(" ", clip.Findings));
            Assert.True(clip.MovesRoot);
            SceneMotion.Evaluation At(double time, bool travel) => SceneMotion.Evaluate(rig, clip,
                new SceneMotion.Binding(0, clip.Duration, 1, false, travel, 3),
                [0,0,0], [0,0,0], [1,1,1], time, SceneMotion.Mode.Scene);
            var end = At(clip.Duration, true);
            var earlier = At(clip.Duration - 3, true);
            var held = At(clip.Duration + 1, true);
            Assert.True(end.Ok, end.Error);
            Assert.Equal(end.ObjectPosition, held.ObjectPosition);
            Assert.Equal(end.ObjectPosition, earlier.ObjectPosition);
            Assert.Equal(SceneMotion.Holding, held.Clock.Phase);
            var pelvis = Array.FindIndex(end.Joints, j => j.Bone == "pelvis");
            var chest = Array.FindIndex(end.Joints, j => j.Bone == "neck_01");
            Assert.True(pelvis >= 0 && chest >= 0);
            Assert.NotEqual(earlier.WorldJoints[chest], end.WorldJoints[chest]);
            var moving = At(1.5, true);
            var stationary = At(1.5, false);
            Assert.True(moving.Ok, moving.Error);
            Assert.InRange(Math.Abs(stationary.WorldJoints[pelvis][2]), 0, 0.6);
            Assert.InRange(Math.Abs(moving.WorldJoints[pelvis][2] - moving.ObjectPosition[2]), 0, 0.6);
            if (clip.Name.EndsWith("_baked", StringComparison.Ordinal))
                Assert.True(moving.ObjectPosition.Sum(Math.Abs) > 2);
        }
    }

    [Theory]
    [InlineData(2, true, 15)]
    [InlineData(3, true, 7)]
    [InlineData(3, false, 1)]
    public void TrimAndSeekMoveSiblingRootsOnlyOnce(int version, bool advancing, int worldX)
    {
        static GlbBoneSummary Joint(string name) => new(name, null, 0, [0,0,0], [0,0,0,1], [1,1,1], [0,0,0]);
        var rig = new GlbRigProfile(true, "test","test",true, [],[],1,2,0,1,
            [Joint("carrier"),Joint("body")],true,true,true,0,[],true);
        static GlbClipChannel Track(string name, int x) =>
            new(name, "translation","LINEAR",[0,1], [[x,0,0],[x+10,2,0]]);
        var clip = new GlbClipSummary("travel",1,2,["carrier","body"],["translation"],true,true,[],
            [Track("carrier",0),Track("body",1)]);
        var sample = SceneMotion.Evaluate(rig,clip,new SceneMotion.Binding(.2,1,1,false,advancing,version),
            [0,0,0],[0,0,0],[1,1,1],.6,SceneMotion.Mode.Scene);
        Assert.True(sample.Ok, sample.Error);
        Assert.Equal(worldX,sample.WorldJoints[1][0],4);
        Assert.Equal(1.6,sample.WorldJoints[1][1],4);
    }
}
