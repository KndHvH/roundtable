using System.Runtime.InteropServices;
namespace Mesa.Core.Clips;

/// <summary>How loud each channel of a clip is along its length, to be drawn.</summary>
public static class ClipLevels
{
    const double Range = 45; // decibels below the loudest moment that still show
    /// <summary>A level as it is drawn after the channel's volume.</summary>
    public static float At(float level, float gain) => level <= 0 || gain <= 0 ? 0 : (float)Math.Clamp(level + 20 * Math.Log10(gain) / Range, 0, 1);
    /// <param name="tracks">16 bit stereo. Read from the start to the end.</param>
    /// <returns>For each track, values from 0 to 1 relative to the loudest moment of the clip. Empty when the track is silent.</returns>
    public static float[][] Of(IReadOnlyList<Stream> tracks, int parts) => Of(tracks, parts, out _);
    /// <param name="top">The loudest moment, to draw another track to the same scale.</param>
    public static float[][] Of(IReadOnlyList<Stream> tracks, int parts, out double top)
    {
        var loud = Loudness(tracks, parts);
        double most = top = loud.Max(l => l.Max());
        return [.. loud.Select(l => l.Max() < .0005 ? [] : Scale(l, most))];
    }
    /// <summary>One track to the scale of others. Never empty, even when nothing is left to hear.</summary>
    public static float[] Of(Stream track, int parts, double top) => Scale(Loudness([track], parts)[0], top);
    static float[] Scale(double[] loud, double top) => [.. loud.Select(v => v <= 0 || top <= 0 ? 0f : (float)Math.Clamp(1 + 20 * Math.Log10(v / top) / Range, 0, 1))];

    static double[][] Loudness(IReadOnlyList<Stream> tracks, int parts)
    {
        long frames = Math.Max(1, tracks.Max(t => t.Length) / 4);
        var buffer = new byte[1 << 18];
        var loud = new double[tracks.Count][];
        for (int t = 0; t < tracks.Count; t++)
        {
            var sum = new double[parts];
            long frame = 0;
            tracks[t].Position = 0;
            for (int n; (n = tracks[t].ReadAtLeast(buffer, buffer.Length, false) / 4 * 2) > 0;)
            {
                var s = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, n * 2));
                for (int i = 0; i + 1 < n; i += 2, frame++) { double v = (s[i] + s[i + 1]) / 65536.0; sum[Math.Min(parts - 1, frame * parts / frames)] += v * v; }
            }
            loud[t] = [.. sum.Select(x => Math.Sqrt(x * parts / frames))];
        }
        return loud;
    }
}
