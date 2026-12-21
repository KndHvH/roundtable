using Mesa.Core.Audio;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Takes the noise out of one sound track of a clip, away from the original file.</summary>
public static class ClipCleaner
{
    /// <summary>How many frames late the filter gives its sound back. Taken out again, or voices would trail the picture.</summary>
    internal const int Delay = 4 * 480;
    const float Strength = .8f;

    /// <param name="from">16 bit stereo at 48 kHz.</param>
    /// <param name="mono">Enough for a microphone or voice chat, and takes half the work.</param>
    /// <param name="progress">From 0 to 1.</param>
    /// <param name="microphone">Whether it is the voice of the user, which is cleaned as gently as while recording.</param>
    public static void Run(Stream from, Stream to, bool mono, bool microphone, Action<double> progress, CancellationToken stop)
    {
        using var stage = microphone ? DeepFilter.CreateAutomatic() : DeepFilter.Create(mono);
        if (!microphone) stage.SetStrength(Strength);
        Run(stage, from, to, progress, stop);
    }

    internal static void Run(NoiseStage stage, Stream from, Stream to, Action<double> progress, CancellationToken stop)
    {
        const int Frames = 4800;
        var bytes = new byte[Frames * 4];
        var sound = new float[Frames * 2];
        long total = from.Length / 4, read = 0, skip = Delay, left = total;
        while (left > 0)
        {
            stop.ThrowIfCancellationRequested();
            int n = from.ReadAtLeast(bytes, bytes.Length, false);
            Array.Clear(bytes, n, bytes.Length - n); // silence at the end pushes the last of the sound out
            var whole = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
            for (int i = 0; i < whole.Length; i++) sound[i] = whole[i] / 32768f;
            stage.Process(sound);
            for (int i = 0; i < whole.Length; i++) whole[i] = (short)Math.Clamp(MathF.Round(sound[i] * 32768), short.MinValue, short.MaxValue);
            int late = (int)Math.Min(skip, Frames), keep = (int)Math.Min(left, Frames - late);
            skip -= late; left -= keep;
            to.Write(bytes, late * 4, keep * 4);
            read += Frames;
            progress(Math.Min(1, (double)read / Math.Max(1, total)));
        }
        to.Flush();
    }
}
