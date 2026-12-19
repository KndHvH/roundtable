using Mesa.Core;
using Mesa.Core.Audio;
namespace Mesa.Tests;

public class AudioTests
{
    const int Rate = 48000;
    static float[] Tone(double hz, float amp, int frames)
    {
        var b = new float[frames * 2];
        for (int i = 0; i < frames; i++) b[2 * i] = b[2 * i + 1] = amp * (float)Math.Sin(2 * Math.PI * hz * i / Rate);
        return b;
    }
    static float Peak(ReadOnlySpan<float> b) { float p = 0; foreach (var v in b) p = Math.Max(p, Math.Abs(v)); return p; }
    static float[] Run(ChannelStrip s, float[] input) { var o = new float[input.Length]; s.Process(input, o); return o; }

    [Fact] public void Half_volume_is_quarter_gain()
    {
        var o = Run(new ChannelStrip { Volume = .5f }, Tone(1000, .8f, Rate));
        Assert.Equal(.2f, Peak(o.AsSpan(Rate)), .005f);
    }

    [Fact] public void Mute_fades_to_silence_without_a_click()
    {
        var s = new ChannelStrip();
        var ones = Enumerable.Repeat(1f, Rate).ToArray();
        float last = Run(s, ones)[^1];
        s.Muted = true;
        var o = Run(s, ones);
        for (int i = 0; i < o.Length; i += 2) { Assert.True(Math.Abs(o[i] - last) <= .01f); last = o[i]; }
        Assert.Equal(0f, last, .0001f);
    }

    [Fact] public void Flat_eq_changes_nothing()
    {
        var t = Tone(440, .5f, 4800); var o = (float[])t.Clone();
        new ParametricEq().Process(o);
        Assert.Equal(t, o);
    }

    [Theory] [InlineData(0, 80)] [InlineData(1, 250)] [InlineData(2, 1000)] [InlineData(3, 3500)] [InlineData(4, 10000)]
    public void Boost_at_band_centre_measures_12_db(int band, double hz)
    {
        var g = new float[5]; g[band] = 12;
        var eq = new ParametricEq(); eq.SetGains(g);
        var t = Tone(hz, .1f, Rate); eq.Process(t);
        Assert.Equal(12, 20 * Math.Log10(Peak(t.AsSpan(Rate)) / .1), .5);
    }

    [Fact] public void Source_that_still_plays_directly_is_silent()
    {
        var m = new Mixer(); var s = m.AddSource(ChannelId.Game); var o = new float[960];
        s.Live = false; s.Write(Tone(1000, .5f, 2400)); m.Read(o);
        Assert.Equal(0, Peak(o));
        s.Live = true; s.Write(Tone(1000, .5f, 2400)); m.Read(o);
        Assert.True(Peak(o) > .1f);
    }

    [Fact] public void Output_never_exceeds_full_scale()
    {
        var m = new Mixer(); var o = new float[4000];
        foreach (var c in Enum.GetValues<ChannelId>()) { var s = m.AddSource(c); s.Live = true; s.Write(Tone(1000, 1, 4800)); }
        m.Read(o);
        Assert.InRange(Peak(o), .5f, 1f);
    }

    [Fact] public void Removed_source_stops_sounding()
    {
        var m = new Mixer(); var s = m.AddSource(ChannelId.Media); var o = new float[960];
        s.Live = true; s.Write(Tone(1000, .5f, 4800)); m.RemoveSource(s); m.Read(o);
        Assert.Equal(0, Peak(o));
    }

    [Fact] public void Delay_is_capped()
    {
        var r = new RingBuffer();
        for (int i = 0; i < 100; i++) { r.Write(new float[960]); Assert.True(r.Count <= Rate * 2 * 120 / 1000); }
    }

    [Fact] public void Buffer_waits_for_30_ms_and_recovers_after_running_dry()
    {
        var r = new RingBuffer(); var o = new float[2880];
        r.Write(new float[2878]); Assert.Equal(0, r.AddTo(o));
        r.Write(new float[2]); Assert.Equal(2880, r.AddTo(o));
        Assert.Equal(0, r.AddTo(o));
        r.Write(new float[960]); Assert.Equal(0, r.AddTo(o));
    }

    [Fact] public void Each_program_has_its_own_level()
    {
        var m = new Mixer(); var a = m.AddSource(ChannelId.Media, "firefox"); var b = m.AddSource(ChannelId.Media, "spotify"); var o = new float[960];
        a.Live = b.Live = true; a.Write(Tone(1000, .5f, 2400)); m.Read(o);
        Assert.InRange(m.Levels()["firefox"], .45f, .55f); Assert.Equal(0, m.Levels()["spotify"]);
        m[ChannelId.Media].Volume = .5f; Assert.InRange(m.Levels()["firefox"], .11f, .14f);
        m[ChannelId.Media].Muted = true; Assert.Equal(0, m.Levels()["firefox"]);
    }

    [Fact] public void Program_and_channel_levels_move_in_the_same_block()
    {
        var m = new Mixer(); var s = m.AddSource(ChannelId.Media, "firefox"); var o = new float[960]; s.Live = true;
        // 50 ms wait in the buffer, then the sound starts and later stops.
        s.Write(new float[4800]);
        for (int i = 0; i < 40; i++)
        {
            s.Write(i < 10 ? Tone(1000, .5f, 480) : new float[960]); m.Read(o);
            Assert.Equal(m[ChannelId.Media].Level, m.Levels()["firefox"], .02f);
        }
    }

    [Fact] public void Level_of_a_quiet_program_falls_to_nothing()
    {
        var m = new Mixer(); var s = m.AddSource(ChannelId.Media, "firefox"); var o = new float[960];
        s.Live = true; s.Write(Tone(1000, .5f, 2400)); for (int i = 0; i < 80; i++) m.Read(o);
        Assert.Equal(0, m.Levels()["firefox"]);
    }
}
