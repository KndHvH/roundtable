using Mesa.Core.Clips;
using System.Runtime.InteropServices;
namespace Mesa.Tests;

public class ClipTests
{
    const int Rate = ReplayTrack.Rate;
    static float[] Tone(int frames, float v) { var b = new float[frames * 2]; Array.Fill(b, v); return b; }
    static short[] Read(ReplayTrack t, long from, long to) { var m = new MemoryStream(); t.CopyTo(m, from, to); return MemoryMarshal.Cast<byte, short>(m.ToArray()).ToArray(); }

    [Fact] public void Sound_lands_at_its_time_and_silence_fills_the_rest()
    {
        using var t = new ReplayTrack(new MemoryStream(), 10);
        for (int i = 1; i <= 100; i++) t.Write("a", 2 * Rate + i * 480, Tone(480, .5f)); // from 2 s to 3 s
        var s = Read(t, Rate, 4 * Rate);
        Assert.Equal(3 * Rate * 2, s.Length); Assert.All(s[..(2 * Rate)], v => Assert.Equal(0, v)); Assert.All(s[(2 * Rate)..(4 * Rate)], v => Assert.InRange(v, 16380, 16385)); Assert.All(s[(4 * Rate)..], v => Assert.Equal(0, v));
    }
    [Fact] public void Two_programs_are_added_even_with_uneven_timing()
    {
        using var t = new ReplayTrack(new MemoryStream(), 10);
        for (int i = 1; i <= 300; i++) { t.Write("a", i * 480 + i % 7 * 30, Tone(480, .25f)); t.Write("b", i * 480, Tone(480, .25f)); }
        Assert.All(Read(t, Rate, 2 * Rate), v => Assert.InRange(v, 16378, 16386));
    }
    [Fact] public void Old_sound_is_replaced_in_a_circle()
    {
        var file = new MemoryStream(); using var t = new ReplayTrack(file, 5);
        for (int i = 1; i <= 2000; i++) t.Write("a", i * 480, Tone(480, i / 4000f)); // 20 s
        Assert.True(file.Length <= 5 * Rate * 4);
        var s = Read(t, 16 * Rate, 19 * Rate); Assert.InRange(s[0] / 32767f, .399f, .402f); Assert.InRange(s[^1] / 32767f, .474f, .476f);
        Assert.All(Read(t, 2 * Rate, 3 * Rate), v => Assert.Equal(0, v));
    }
    [Fact] public void Sound_after_a_long_pause_is_kept()
    {
        using var t = new ReplayTrack(new MemoryStream(), 5); t.Write("a", Rate, Tone(480, .5f)); t.Write("a", 1000L * Rate, Tone(480, .5f));
        var s = Read(t, 1000L * Rate - 480, 1000L * Rate); Assert.All(s, v => Assert.InRange(v, 16380, 16385)); Assert.All(Read(t, 997L * Rate, 998L * Rate), v => Assert.Equal(0, v));
    }

    [Fact] public void Picks_the_pieces_that_cover_the_time()
    {
        var all = Enumerable.Range(0, 100).Select(i => new Piece($"{(i + 40) % 100}", 100 + i * 2.0)).Reverse().ToList();
        var got = ReplayPicker.Last(all, 299, 180); Assert.Equal(118, got[0].Start); Assert.Equal(298, got[^1].Start); Assert.Equal(91, got.Count);
        Assert.Equal(3, ReplayPicker.Last(all.Where(p => p.Start < 106), 106, 180).Count); Assert.Empty(ReplayPicker.Last([], 5, 180));
    }
    [Fact] public void Reads_the_first_picture_time()
    {
        long pts = (long)(1234.5 * 90000) + 126000; var p = new byte[188 * 2]; p[0] = p[188] = 0x47; // a table packet first
        var v = p.AsSpan(188); v[1] = 0x41; v[3] = 0x30; v[4] = 7; var h = v[12..]; h[2] = 1; h[3] = 0xE0; h[7] = 0x80; h[8] = 5;
        h[9] = (byte)(0x21 | (pts >> 30 & 7) << 1); h[10] = (byte)(pts >> 22); h[11] = (byte)(pts >> 14 | 1); h[12] = (byte)(pts >> 7); h[13] = (byte)(pts << 1 | 1);
        Assert.Equal(1234.5, TsClock.Start(p)!.Value, 3); Assert.Null(TsClock.Start([])); Assert.Null(TsClock.Start(new byte[400]));
    }

    [Theory] [InlineData(10, 180)] [InlineData(10, 15)] [InlineData(50, 180)] [InlineData(100, 180)] [InlineData(100, 5)]
    public void Export_fits_the_size(int mb, double seconds) { var s = ExportPlan.Fit(mb, seconds, 1440); Assert.True(s.VideoBits >= 40_000_000 || (s.VideoBits + (double)s.AudioBits) * seconds / 8 <= mb * 1_000_000); Assert.True(s.Height <= 1440); }
    [Fact] public void More_room_means_a_better_picture() { Assert.True(ExportPlan.Fit(100, 180, 1440).Height > ExportPlan.Fit(10, 180, 1440).Height); Assert.Equal(1080, ExportPlan.Fit(100, 10, 1080).Height); }
    [Fact] public void Muted_channels_are_left_out()
    {
        string Join(bool[] c, ExportSize? s = null) => string.Join(' ', ExportPlan.Arguments(new("a.mp4", "b.mp4", 1.5, 4, c, 0), s, "log")[^1]);
        Assert.Contains("[0:a:0][0:a:2]amix=inputs=2", Join([true, false, true])); Assert.Contains("-map 0:a:1", Join([false, true, false])); Assert.Contains("-an", Join([false, false, false]));
        Assert.Contains("[0:a:1][0:a:3]amix=inputs=2", Join([false, true, false, true]));
        string song = string.Join(' ', Assert.Single(ExportPlan.Arguments(new("a.mp4", "b.mp3", 0, 4, [true, false, true], 0, false), null, "log")));
        Assert.Contains("amix=inputs=2", song); Assert.Contains("libmp3lame", song); Assert.DoesNotContain("0:v", song);
        Assert.Contains("-ss 1.5 -t 2.5", Join([true, true, true])); Assert.Contains("-c:v copy", Join([true, true, true])); Assert.Contains("-pass 2", Join([true, true, true], new(1, 1, 480, 30)));
    }
}
