namespace Mesa.Core.Audio;

/// <summary>Five peaking bands for 48 kHz stereo. Flat bands are skipped.</summary>
public sealed class ParametricEq
{
    public static readonly double[] Frequencies = [80, 250, 1000, 3500, 10000];
    sealed record Band(double B0, double B1, double B2, double A1, double A2);
    volatile Band?[] bands = new Band?[5];
    readonly double[,,] z = new double[5, 2, 2];

    public void SetGains(ReadOnlySpan<float> db)
    {
        var next = new Band?[5];
        for (int i = 0; i < 5 && i < db.Length; i++)
        {
            double g = Math.Clamp(db[i], -12, 12);
            if (Math.Abs(g) < .05) continue;
            double a = Math.Pow(10, g / 40), w = 2 * Math.PI * Frequencies[i] / 48000, alpha = Math.Sin(w) / 2, c = -2 * Math.Cos(w), n = 1 + alpha / a;
            next[i] = new((1 + alpha * a) / n, c / n, (1 - alpha * a) / n, c / n, (1 - alpha / a) / n);
        }
        bands = next;
    }

    public void Process(Span<float> s)
    {
        var current = bands;
        for (int k = 0; k < 5; k++)
        {
            if (current[k] is not { } b) { z[k, 0, 0] = z[k, 0, 1] = z[k, 1, 0] = z[k, 1, 1] = 0; continue; }
            for (int ch = 0; ch < 2; ch++)
            {
                double z1 = z[k, ch, 0], z2 = z[k, ch, 1];
                for (int i = ch; i < s.Length; i += 2)
                {
                    double x = s[i], y = b.B0 * x + z1;
                    z1 = b.B1 * x - b.A1 * y + z2;
                    z2 = b.B2 * x - b.A2 * y;
                    s[i] = (float)y;
                }
                // Values this small are inaudible and slow the processor down.
                z[k, ch, 0] = Math.Abs(z1) < 1e-15 ? 0 : z1;
                z[k, ch, 1] = Math.Abs(z2) < 1e-15 ? 0 : z2;
            }
        }
    }
}
