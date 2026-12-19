namespace Mesa.Core.Audio;

/// <summary>Turns the sound down for a moment when programs together are too loud, instead of cutting the tops off, which is heard as distortion.</summary>
/// <remarks>Looks 2 ms ahead, so it is already down when the peak comes. Stereo, both sides together.</remarks>
public sealed class Limiter
{
    public const int Delay = 96;
    static readonly float Back = 1 - MathF.Exp(-1 / (48000 * .15f));
    readonly float[] left = new float[Delay], right = new float[Delay], needed = Filled(), gains = Filled();
    float gain = 1;
    int at, quiet = 2 * Delay;
    static float[] Filled() { var a = new float[Delay]; Array.Fill(a, 1f); return a; }

    public void Process(Span<float> s)
    {
        for (int i = 0; i + 1 < s.Length; i += 2)
        {
            float l = s[i], r = s[i + 1], peak = Math.Max(Math.Abs(l), Math.Abs(r)), need = peak > 1 ? 1 / peak : 1;
            (s[i], s[i + 1]) = (left[at], right[at]);
            (left[at], right[at]) = (l, r);
            // After a while without peaks there is nothing to do, and the sound passes as it is.
            quiet = need < 1 ? 0 : quiet + 1;
            needed[at] = need;
            if (quiet > 2 * Delay && gain == 1) { gains[at] = 1; }
            else
            {
                float low = 1;
                foreach (var n in needed) low = Math.Min(low, n);
                gain = low <= gain ? low : gain + (low - gain) * Back;
                if (gain > .9999f && low == 1) gain = 1; else quiet = Math.Min(quiet, Delay);
                gains[at] = gain;
                float sum = 0;
                foreach (var g in gains) sum += g;
                float k = sum / Delay;
                s[i] = Math.Clamp(s[i] * k, -1, 1);
                s[i + 1] = Math.Clamp(s[i + 1] * k, -1, 1);
            }
            if (++at == Delay) at = 0;
        }
    }
}
