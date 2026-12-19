namespace Mesa.Core.Audio;

/// <summary>Carries samples from the capture thread to the playback thread with a bounded delay.</summary>
public sealed class RingBuffer
{
    const int SamplesPerMs = 48 * 2, Prefill = 30 * SamplesPerMs, Max = 120 * SamplesPerMs;
    readonly float[] data = new float[Max];
    readonly Lock gate = new();
    int start, count;
    bool primed;

    public int Count { get { lock (gate) return count; } }
    public void Clear() { lock (gate) { start = count = 0; primed = false; } }

    public void Write(ReadOnlySpan<float> s)
    {
        lock (gate)
        {
            if (s.Length > Max) s = s[^Max..];
            // Too far behind: jump ahead instead of letting the delay grow.
            if (count + s.Length > Max)
            {
                int keep = Math.Min(count, Math.Max(0, Prefill - s.Length)) & ~1;
                start = (start + count - keep) % Max;
                count = keep;
            }
            foreach (var v in s) { data[(start + count) % Max] = v; count++; }
        }
    }

    /// <summary>Adds buffered samples to <paramref name="output"/> and returns how many were added.</summary>
    public int AddTo(Span<float> output) => AddTo(output, out _);
    /// <param name="peak">The loudest of the samples added.</param>
    public int AddTo(Span<float> output, out float peak)
    {
        peak = 0;
        lock (gate)
        {
            if (!primed && count < Prefill) return 0;
            primed = true;
            int n = Math.Min(count, output.Length);
            for (int i = 0; i < n; i++) { float v = data[(start + i) % Max]; output[i] += v; peak = Math.Max(peak, Math.Abs(v)); }
            start = (start + n) % Max;
            count -= n;
            if (n < output.Length) primed = false;
            return n;
        }
    }
}
