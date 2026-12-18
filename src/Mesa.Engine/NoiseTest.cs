#if DEBUG
using System.Diagnostics;
namespace Mesa.Engine;

/// <summary>Runs the real filter on plain noise, without touching any audio device.</summary>
static class NoiseTest
{
    public static int Run(string report)
    {
        var lines = new List<string>();
        bool ok = true;
        foreach (bool mono in new[] { true, false })
        {
            using var stage = DeepFilter.Create(mono);
            var random = new Random(1);
            var block = new float[2 * 441]; // deliberately not a multiple of the filter's block
            double before = 0, after = 0, worst = 0;
            var clock = new Stopwatch();
            for (int i = 0; i < 600; i++)
            {
                for (int k = 0; k < block.Length; k++) block[k] = (float)(random.NextDouble() - .5) * .1f;
                if (i > 200) foreach (var v in block) before += v * v;
                clock.Restart(); stage.Process(block); worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                if (i > 200) foreach (var v in block) after += v * v;
            }
            double drop = 10 * Math.Log10(before / Math.Max(after, 1e-12));
            ok &= drop > 20;
            lines.Add($"{(mono ? "mono" : "stereo")}: noise {drop:F1} dB lower, slowest block {worst:F1} ms");
        }
        File.WriteAllLines(report, lines);
        return ok ? 0 : 1;
    }
}
#endif
