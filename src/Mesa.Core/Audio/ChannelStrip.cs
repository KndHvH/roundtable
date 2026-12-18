namespace Mesa.Core.Audio;

public sealed class ChannelStrip
{
    volatile float volume = 1, level;
    volatile bool muted;
    float gain = 1;

    public float Volume { get => volume; set => volume = Math.Clamp(value, 0, 1); }
    public bool Muted { get => muted; set => muted = value; }
    public float Level => level;
    public ParametricEq Eq { get; } = new();
    volatile NoiseStage? noise;
    public NoiseStage? Noise { get => noise; set => noise = value; }

    /// <summary>Applies noise removal, EQ and volume to <paramref name="input"/> in place, then adds it to <paramref name="output"/>.</summary>
    public void Process(Span<float> input, Span<float> output)
    {
        noise?.Process(input);
        Eq.Process(input);
        float target = muted ? 0 : volume * volume, peak = 0;
        for (int i = 0; i < input.Length; i++)
        {
            if ((i & 1) == 0) gain += (target - gain) * .002f;
            float v = input[i] * gain;
            peak = Math.Max(peak, Math.Abs(v));
            output[i] += v;
        }
        level = Math.Max(peak, level * .85f);
    }

    /// <summary>Cheap path for a block with no sound: gain jumps to its target and the meter falls.</summary>
    public void Idle()
    {
        gain = muted ? 0 : volume * volume;
        level = level < .0001f ? 0 : level * .85f;
    }
}
