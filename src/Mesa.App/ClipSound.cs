using Mesa.Core.Clips;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.IO;
using System.Runtime.InteropServices;
namespace Mesa.App;

/// <summary>Plays the channels of a clip together. Any of them can be muted while it plays.</summary>
sealed class ClipSound : IWaveProvider, IDisposable
{
    const int Bytes = 4, Latency = 80;
    static readonly string Root = Path.Combine(Mesa.Core.AppFolder.Path, "preview");
    /// <summary>Removes what a crash may have left behind.</summary>
    public static void Clean() { try { if (Directory.Exists(Root)) Directory.Delete(Root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    readonly string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
    readonly FileStream[] tracks;
    readonly Lock gate = new();
    readonly byte[] buffer = new byte[48000];
    WasapiOut? output;
    long frame;
    public bool[] Heard { get; }
    /// <summary>Slider position of each channel. See <see cref="ClipVolume"/>.</summary>
    public double[] Volume { get; }
    public float[] Gains => [.. Volume.Select(ClipVolume.Gain)];
    readonly float[] playing;
    readonly Mesa.Core.Audio.Limiter limiter = new();
    /// <summary>How loud each channel is along the clip. Empty for a silent one.</summary>
    public float[][] Levels { get; }
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    /// <summary>Unpacks the sound first, so call it away from the window's thread.</summary>
    public ClipSound(string clip)
    {
        Heard = [.. Enumerable.Repeat(true, Math.Min(4, Ffmpeg.SoundTracks(clip)))];
        if (Heard.Length == 0) throw new IOException("no sound");
        Volume = [.. Heard.Select(_ => ClipVolume.Normal)]; playing = new float[Heard.Length];
        Directory.CreateDirectory(folder);
        string[] files = [.. Enumerable.Range(0, Heard.Length).Select(i => Path.Combine(folder, i + ".raw"))];
        using (var p = Ffmpeg.Start(["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", clip, .. files.SelectMany((f, i) => new[] { "-map", $"0:a:{i}", "-f", "s16le", "-ar", "48000", "-ac", "2", f })]))
        {
            string errors = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) { Directory.Delete(folder, true); throw new IOException(errors); }
        }
        tracks = [.. files.Select(f => new FileStream(f, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.DeleteOnClose))];
        Levels = ClipLevels.Of(tracks, 1200);
        foreach (var t in tracks) t.Position = 0;
    }

    public double Position
    {
        get { lock (gate) return Math.Max(0, frame / 48000.0 - (output?.PlaybackState == PlaybackState.Playing ? Latency / 1000.0 : 0)); }
        set { lock (gate) { frame = (long)(Math.Max(0, value) * 48000); foreach (var t in tracks) t.Position = Math.Min(t.Length, frame * Bytes); } }
    }
    public void Play(string? deviceId)
    {
        Pause();
        using var devices = new MMDeviceEnumerator();
        MMDevice device;
        try { device = deviceId is null ? devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : devices.GetDevice(deviceId); }
        catch (Exception e) when (e is COMException or ArgumentException) { return; }
        output = new(device, AudioClientShareMode.Shared, true, Latency);
        output.Init(this);
        output.Play();
    }
    public void Pause() { var o = output; output = null; o?.Dispose(); }

    public int Read(byte[] target, int offset, int count)
    {
        var mix = MemoryMarshal.Cast<byte, float>(target.AsSpan(offset, count));
        mix.Clear();
        lock (gate)
        {
            for (int c = 0; c < tracks.Length; c++)
            {
                float gain = Heard[c] ? ClipVolume.Gain(Volume[c]) : 0;
                for (int done = 0; done < mix.Length;)
                {
                    int n = tracks[c].ReadAtLeast(buffer.AsSpan(0, Math.Min(buffer.Length, (mix.Length - done) * 2)), Math.Min(buffer.Length, (mix.Length - done) * 2), false) / 2;
                    if (n == 0) break;
                    ClipVolume.Add(mix[done..], MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, n * 2)), playing[c], gain);
                    playing[c] = gain;
                    done += n;
                }
            }
            frame += mix.Length / 2;
        }
        limiter.Process(mix);
        return count;
    }
    public void Dispose()
    {
        Pause();
        lock (gate) foreach (var t in tracks) t.Dispose();
        try { Directory.Delete(folder, true); } catch (IOException) { }
    }
}
