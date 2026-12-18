using Mesa.Core.Audio;
namespace Mesa.Tests;
public class NoiseTests
{
    sealed class Copy : INoiseFilter { public int Blocks; public bool Closed; public void Process(ReadOnlySpan<float> i, Span<float> o) { Assert.False(Closed); Blocks++; i.CopyTo(o); } public void SetStrength(float s) { } public void Dispose() => Closed = true; }
    static float[] Ramp(int frames) { var b = new float[frames * 2]; for (int i = 0; i < frames; i++) { b[2 * i] = i + 1; b[2 * i + 1] = -(i + 1); } return b; }

    [Fact] public void Odd_sizes_come_out_whole_and_exactly_10_ms_late()
    {
        var stage = new NoiseStage([new Copy(), new Copy()]); var all = Ramp(5000); var expected = Ramp(5000);
        for (int at = 0, n = 1; at < all.Length; at += n * 2, n = n * 7 % 611 + 1) stage.Process(all.AsSpan(at, Math.Min(n * 2, all.Length - at)));
        Assert.All(all[..960], v => Assert.Equal(0, v));
        Assert.Equal(expected[..^960], all[960..]);
    }
    [Fact] public void One_filter_means_mono() { var f = new Copy(); var b = Ramp(960); new NoiseStage([f]).Process(b); Assert.Equal(2, f.Blocks); Assert.All(b, v => Assert.Equal(0, v)); }
    [Fact] public void Closed_stage_leaves_sound_alone() { var f = new Copy(); var s = new NoiseStage([f]); s.Dispose(); s.Dispose(); var b = Ramp(960); s.Process(b); Assert.Equal(Ramp(960), b); Assert.True(f.Closed); }
}
