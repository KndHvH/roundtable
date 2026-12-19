namespace Mesa.Core.Clips;

/// <summary>The volume of one channel in the clip editor. The slider goes from 0 to 1, and the middle leaves the sound as it was recorded.</summary>
public static class ClipVolume
{
    public const double Normal = .5;
    /// <summary>Same curve as the table: half the way down is a quarter of the gain. All the way up is four times, or 12 dB.</summary>
    public static float Gain(double slider) { double x = 2 * Math.Clamp(slider, 0, 1); return (float)(x * x); }
    public static int Percent(double slider) => (int)Math.Round(Math.Clamp(slider, 0, 1) * 200);
    /// <summary>Makes the middle easy to hit.</summary>
    public static double Snap(double slider) => Math.Abs(slider - Normal) < .03 ? Normal : slider;

    /// <summary>Adds 16 bit sound to a mix, moving the gain evenly from one value to the other so a change makes no click.</summary>
    public static void Add(Span<float> mix, ReadOnlySpan<short> sound, float from, float to)
    {
        if (from == 0 && to == 0) return;
        float step = (to - from) / Math.Max(1, sound.Length);
        for (int i = 0; i < sound.Length; i++) mix[i] += sound[i] / 32768f * (from + step * (i + 1));
    }
}
