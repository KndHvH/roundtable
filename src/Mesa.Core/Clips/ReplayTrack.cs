using System.Runtime.InteropServices;
namespace Mesa.Core.Clips;

/// <summary>Keeps the latest minutes of one channel in a file that is reused in a circle, so it needs little memory.</summary>
/// <remarks>Positions are 48 kHz frames on the recording clock. Programs of the same channel are added together.</remarks>
public sealed class ReplayTrack(Stream file, int seconds) : IDisposable
{
    public const int Rate = 48000;
    const int Window = 2 * Rate, Behind = Rate, Slip = Rate / 10;
    readonly long capacity = (long)seconds * Rate;
    readonly float[] window = new float[Window * 2];
    readonly short[] block = new short[Rate / 2];
    readonly Dictionary<object, long> next = [];
    readonly Lock gate = new();
    long written;
    bool closed;

    /// <param name="now">Clock position at which these samples finished playing.</param>
    public void Write(object source, long now, ReadOnlySpan<float> stereo)
    {
        lock (gate)
        {
            if (closed) return;
            int frames = Math.Min(stereo.Length / 2, Rate / 2);
            long at = next.TryGetValue(source, out long expected) && Math.Abs(expected + frames - now) <= Slip ? expected : now - frames;
            Flush(now - Behind);
            at = Math.Max(at, written);
            for (int i = 0; i < frames; i++)
            {
                int w = (int)((at + i) % Window) * 2;
                window[w] += stereo[2 * i];
                window[w + 1] += stereo[2 * i + 1];
            }
            next[source] = at + frames;
        }
    }
    public void Forget(object source) { lock (gate) next.Remove(source); }

    void Flush(long until)
    {
        // After a long silence only the part that still fits matters.
        if (until - written > capacity) { Array.Clear(window); written = until - capacity; }
        while (written < until)
        {
            int n = (int)Math.Min(Math.Min(until - written, block.Length / 2), capacity - written % capacity);
            for (int i = 0; i < n; i++)
            {
                int w = (int)((written + i) % Window) * 2;
                for (int c = 0; c < 2; c++) { block[2 * i + c] = (short)(Math.Clamp(window[w + c], -1, 1) * short.MaxValue); window[w + c] = 0; }
            }
            file.Position = written % capacity * 4;
            file.Write(MemoryMarshal.AsBytes(block.AsSpan(0, 2 * n)));
            written += n;
        }
    }

    /// <summary>Copies 16-bit stereo from one position to another. Parts that were never recorded are silent.</summary>
    public void CopyTo(Stream output, long from, long to)
    {
        var bytes = new byte[Rate];
        while (from < to)
        {
            int n = (int)Math.Min(to - from, bytes.Length / 4);
            var part = bytes.AsSpan(0, n * 4);
            part.Clear();
            lock (gate)
            {
                if (closed) return;
                Flush(Math.Max(written, Math.Min(to, written + Window - 1)));
                long a = Math.Max(Math.Max(from, 0), written - capacity), b = Math.Min(from + n, written);
                while (a < b)
                {
                    int m = (int)Math.Min(b - a, capacity - a % capacity);
                    file.Position = a % capacity * 4;
                    file.ReadAtLeast(part.Slice((int)(a - from) * 4, m * 4), m * 4, false);
                    a += m;
                }
            }
            output.Write(part);
            from += n;
        }
    }
    public void Dispose() { lock (gate) { if (closed) return; closed = true; file.Dispose(); } }
}
