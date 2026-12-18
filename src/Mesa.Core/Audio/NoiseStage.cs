namespace Mesa.Core.Audio;

/// <summary>Cleans 480-sample mono blocks at 48 kHz.</summary>
public interface INoiseFilter : IDisposable
{
    void Process(ReadOnlySpan<float> input, Span<float> output);
    /// <param name="strength">From 0, barely any, to 1, everything that is not voice.</param>
    void SetStrength(float strength);
}

/// <summary>Feeds stereo sound of any length through one filter (as mono) or two (left and right).</summary>
public sealed class NoiseStage(INoiseFilter[] filters) : IDisposable
{
    const int Block = 480;
    readonly float[][] input = [.. filters.Select(_ => new float[Block])], output = [.. filters.Select(_ => new float[Block])];
    readonly Lock gate = new();
    int at;
    bool closed;

    public void SetStrength(float s) { lock (gate) if (!closed) foreach (var f in filters) f.SetStrength(s); }

    public void Process(Span<float> stereo)
    {
        lock (gate)
        {
            if (closed) return;
            for (int i = 0; i + 1 < stereo.Length; i += 2)
            {
                if (filters.Length == 1) input[0][at] = (stereo[i] + stereo[i + 1]) / 2;
                else { input[0][at] = stereo[i]; input[1][at] = stereo[i + 1]; }
                stereo[i] = output[0][at];
                stereo[i + 1] = output[^1][at];
                if (++at < Block) continue;
                at = 0;
                for (int k = 0; k < filters.Length; k++) filters[k].Process(input[k], output[k]);
            }
        }
    }
    public void Dispose() { lock (gate) { if (closed) return; closed = true; foreach (var f in filters) f.Dispose(); } }
}
