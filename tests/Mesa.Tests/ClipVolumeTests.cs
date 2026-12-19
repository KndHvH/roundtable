using Mesa.Core.Clips;
namespace Mesa.Tests;

public class ClipVolumeTests
{
    static ExportJob Job(bool[] heard, float[]? gains, bool video = true) => new("in.mp4", "out.mp4", 0, 10, heard, 0, video, gains);
    static string Args(ExportJob j) => string.Join(' ', ExportPlan.Arguments(j, null, "log")[0]);

    [Fact] public void Middle_of_the_slider_changes_nothing()
    {
        Assert.Equal(1, ClipVolume.Gain(.5)); Assert.Equal(0, ClipVolume.Gain(0)); Assert.Equal(4, ClipVolume.Gain(1));
        Assert.Equal(100, ClipVolume.Percent(.5)); Assert.Equal(.5, ClipVolume.Snap(.52)); Assert.Equal(.6, ClipVolume.Snap(.6));
        Assert.Equal(Args(Job([true, true, false, false], null)), Args(Job([true, true, false, false], [1, 1, 1, 1])));
        Assert.Equal(Args(Job([true, false], null)), Args(Job([true, false], [1, 3])));
    }
    [Fact] public void Export_uses_each_channels_own_volume()
    {
        Assert.Contains("[0:a:0]volume=0.25[v0];[0:a:2]volume=4[v2];[v0][v2]amix=inputs=2:normalize=0,alimiter", Args(Job([true, false, true], [.25f, 1, 4])));
        Assert.Contains("[0:a:0][v1]amix", Args(Job([true, true], [1, 2])));
    }
    [Fact] public void One_louder_channel_is_limited_too() =>
        Assert.Contains("[0:a:1]volume=4[v1];[v1]alimiter=limit=0.97:level=0[mix] -map [mix]", Args(Job([false, true], [1, 4], false)));

    [Fact] public void Preview_moves_the_volume_without_a_jump()
    {
        var s = new short[1000]; Array.Fill(s, (short)16384); var mix = new float[1000];
        ClipVolume.Add(mix, s, 1, 2);
        Assert.Equal(.5f, mix[0], .001f); Assert.Equal(1f, mix[^1], .001f);
        for (int i = 1; i < mix.Length; i++) Assert.InRange(mix[i] - mix[i - 1], 0, .001f);
    }
    [Fact] public void Drawn_level_follows_the_volume()
    {
        Assert.Equal(.6f, ClipLevels.At(.6f, 1), .0001f); Assert.Equal(0, ClipLevels.At(.6f, 0)); Assert.Equal(0, ClipLevels.At(0, 4));
        Assert.True(ClipLevels.At(.6f, 4) > .8f); Assert.True(ClipLevels.At(.6f, .25f) < .4f); Assert.Equal(1, ClipLevels.At(1, 4));
    }
}
