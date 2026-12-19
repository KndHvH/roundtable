using Mesa.Core;
using Mesa.Core.Audio;
using Mesa.Core.Clips;
using System.Runtime.InteropServices;
namespace Mesa.Tests;

public class LimiterTests
{
    static float[] Tones(int frames, params (double Hz, double Amp)[] all)
    {
        var b = new float[frames * 2];
        for (int i = 0; i < frames; i++) b[2 * i] = b[2 * i + 1] = (float)all.Sum(t => t.Amp * Math.Sin(2 * Math.PI * t.Hz * i / 48000));
        return b;
    }
    static double Amp(float[] x, double hz, int from, int n)
    {
        double a = 0, b = 0;
        for (int i = 0; i < n; i++) { double w = 2 * Math.PI * hz * i / 48000; a += x[2 * (from + i)] * Math.Cos(w); b += x[2 * (from + i)] * Math.Sin(w); }
        return 2 * Math.Sqrt(a * a + b * b) / n;
    }

    [Fact] public void Two_loud_programs_do_not_distort_each_other()
    {
        var m = new Mixer(); var a = m.AddSource(ChannelId.Media); var b = m.AddSource(ChannelId.Chat); a.Live = b.Live = true;
        float[] x = Tones(96000, (1000, .8)), y = Tones(96000, (3100, .8)), o = new float[192000];
        for (int i = 0; i < o.Length; i += 960) { a.Write(x.AsSpan(i, 960)); b.Write(y.AsSpan(i, 960)); m.Read(o.AsSpan(i, 960)); }
        Assert.True(o.Max(Math.Abs) <= 1);
        // What was never played: the mixtures that cutting the tops makes.
        foreach (double hz in new[] { 5200.0, 7200, 900, 9300 }) Assert.InRange(Amp(o, hz, 48000, 48000), 0, .004);
        Assert.InRange(Amp(o, 1000, 48000, 48000), .45, .55);
    }

    [Fact] public void Sound_below_full_scale_is_not_touched()
    {
        var l = new Limiter(); var x = Tones(9600, (440, .99)); var o = (float[])x.Clone(); l.Process(o);
        for (int i = Limiter.Delay * 2; i < o.Length; i++) Assert.Equal(x[i - Limiter.Delay * 2], o[i]);
    }

    [Fact] public void A_sudden_peak_is_held_and_then_let_go()
    {
        var l = new Limiter(); var x = new float[96000 * 2]; Array.Fill(x, .5f); x[20000] = x[20001] = 3; l.Process(x);
        Assert.True(x.Max(Math.Abs) <= 1); Assert.Equal(.5f, x[^1], .001f);
    }

    [Fact] public void Clip_levels_follow_the_loudest_channel_and_leave_out_silence()
    {
        static MemoryStream Track(Func<int, double> amp) { var s = new short[96000 * 2]; for (int i = 0; i < 96000; i++) s[2 * i] = s[2 * i + 1] = (short)(32767 * amp(i) * Math.Sin(i * .1)); return new(MemoryMarshal.AsBytes<short>(s).ToArray()); }
        var l = ClipLevels.Of([Track(i => i < 48000 ? .5 : 0), Track(_ => .05), Track(_ => 0)], 10);
        Assert.Equal([10, 10, 0], l.Select(t => t.Length));
        Assert.Equal(1, l[0][2], .02f); Assert.Equal(0, l[0][8]); Assert.InRange(l[1][5], .4f, .7f);
    }
}
