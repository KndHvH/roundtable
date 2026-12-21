namespace Mesa.Core.Audio;

/// <summary>Chooses how much the noise filter may take away, block by block, so nobody has to set it.</summary>
/// <remarks>The filter sometimes takes voice for noise. While someone speaks it may only take what the room needs, so a mistake is barely heard. In pauses it may take much more.</remarks>
public sealed class NoiseTuner
{
    public const float Pause = 24, MostInVoice = 12;
    /// <summary>Never zero: then the filter gives the sound back sooner than otherwise, and changing between the two is heard as a jump.</summary>
    public const float LeastInVoice = 3;
    // Voice this far above the noise needs no help.
    const float Clear = 34;
    const float Heard = -5;
    const int Hold = 50;
    float noise = -60, voice = -28, limit = MostInVoice;
    int left = Hold;

    /// <summary>The most the filter may take away while someone speaks, in dB.</summary>
    public float InVoice => Math.Clamp(Clear - (voice - noise), LeastInVoice, MostInVoice);

    /// <param name="block">10 ms of sound before the filter.</param>
    /// <param name="snr">How far voice is above noise in it, in dB, as the filter sees it.</param>
    /// <returns>The most the filter may take away from now on, in dB.</returns>
    public float Next(ReadOnlySpan<float> block, float snr)
    {
        float sum = 0;
        foreach (var v in block) sum += v * v;
        float level = Math.Max(-90, 10 * MathF.Log10(sum / Math.Max(1, block.Length) + 1e-12f));
        if (snr > Heard && level > -60) { left = Hold; voice += (level - voice) * .01f; }
        else if (left > 0) left--;
        // A muted microphone says nothing about the room.
        else if (level > -85) noise += (level - noise) * .02f;
        float target = left > 0 ? InVoice : Pause;
        // Opens at once, so no word loses its start, and closes slowly, so the room does not jump away.
        return limit = Math.Min(target, limit + .5f);
    }
}
