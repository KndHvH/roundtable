namespace Mesa.Core.Audio;

/// <summary>Hears every channel before volume and effects.</summary>
public interface IChannelTap { void Write(ChannelId channel, object source, ReadOnlySpan<float> samples); }

public sealed class MixerSource(ChannelId channel, Mixer? owner = null, string name = "")
{
    public string Name => name;
    readonly RingBuffer buffer = new();
    volatile bool live;
    volatile int channel = (int)channel;
    public ChannelId Channel { get => (ChannelId)channel; set => channel = (int)value; }

    /// <summary>False while the program still plays straight to the headphones, so it is never heard twice.</summary>
    public bool Live { get => live; set { if (value && !live) buffer.Clear(); live = value; } }
    volatile float peak, level;
    /// <summary>How loud the program is before the volume of its channel.</summary>
    public float Level => level;
    /// <summary>Moves the meter by one played block.</summary>
    internal void Measure() { level = Math.Max(peak, level < .0001f ? 0 : level * .85f); peak = 0; }
    public void Write(ReadOnlySpan<float> samples)
    {
        if (live)
        {
            buffer.Write(samples);
            float top = peak;
            foreach (float v in samples) top = Math.Max(top, Math.Abs(v));
            peak = top;
        }
        else peak = 0;
        owner?.Tap?.Write(Channel, this, samples);
    }
    internal bool AddTo(Span<float> output) => live && buffer.AddTo(output) > 0;
}

public sealed class Mixer
{
    readonly ChannelStrip[] strips = [new(), new(), new()];
    readonly Lock gate = new();
    volatile MixerSource[] sources = [];
    volatile float master = 1;
    volatile bool masterMuted;
    volatile IChannelTap? tap;
    public IChannelTap? Tap { get => tap; set => tap = value; }
    float gain = 1;
    float[] scratch = [];

    public ChannelStrip this[ChannelId id] => strips[(int)id];
    public float Master { get => master; set => master = Math.Clamp(value, 0, 1); }
    public bool MasterMuted { get => masterMuted; set => masterMuted = value; }

    public MixerSource AddSource(ChannelId channel, string name = "")
    {
        var s = new MixerSource(channel, this, name);
        lock (gate) sources = [.. sources, s];
        return s;
    }
    public void RemoveSource(MixerSource source) { lock (gate) sources = [.. sources.Where(s => s != source)]; }

    /// <summary>How loud each program is heard, by name. Safe from any thread.</summary>
    public Dictionary<string, float> Levels()
    {
        var all = new Dictionary<string, float>();
        foreach (var s in sources) { var strip = this[s.Channel]; all[s.Name] = strip.Muted ? 0 : Math.Min(1, s.Level * strip.Volume * strip.Volume); }
        return all;
    }

    /// <summary>Fills the whole span. Called only from the playback thread.</summary>
    public void Read(Span<float> output)
    {
        output.Clear();
        if (scratch.Length < output.Length) scratch = new float[output.Length];
        var block = scratch.AsSpan(0, output.Length);
        var current = sources;
        foreach (var s in current) s.Measure();
        for (int c = 0; c < strips.Length; c++)
        {
            block.Clear();
            bool any = false;
            foreach (var s in current) if ((int)s.Channel == c) any |= s.AddTo(block);
            if (any) strips[c].Process(block, output); else strips[c].Idle();
        }
        float target = masterMuted ? 0 : master * master;
        for (int i = 0; i < output.Length; i++)
        {
            if ((i & 1) == 0) gain += (target - gain) * .002f;
            output[i] = Math.Clamp(output[i] * gain, -1, 1);
        }
    }
}
