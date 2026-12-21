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
    const int Parts = 1200;
    readonly FileStream[] tracks;
    readonly FileStream?[] cleaned;
    readonly float[]?[] cleanLevels;
    readonly string[] files;
    readonly double top;
    int held;
    bool closed;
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
    /// <summary>Which channels are heard without noise. Only once <see cref="IsCleaned"/>.</summary>
    public bool[] Quiet { get; }
    public bool IsCleaned(int c) => cleaned[c] is not null;
    public float[] LevelsNow(int c) => Quiet[c] ? cleanLevels[c]! : Levels[c];
    string CleanFile(int c) => Path.Combine(folder, c + ".clean.raw");
    public string?[] CleanFiles => [.. Quiet.Select((on, c) => on ? CleanFile(c) : null)];
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    /// <summary>Unpacks the sound first, so call it away from the window's thread.</summary>
    public ClipSound(string clip)
    {
        Heard = [.. Enumerable.Repeat(true, Math.Min(4, Ffmpeg.SoundTracks(clip)))];
        if (Heard.Length == 0) throw new IOException("no sound");
        Volume = [.. Heard.Select(_ => ClipVolume.Normal)]; playing = new float[Heard.Length];
        Quiet = new bool[Heard.Length]; cleaned = new FileStream?[Heard.Length]; cleanLevels = new float[]?[Heard.Length];
        Directory.CreateDirectory(folder);
        files = [.. Enumerable.Range(0, Heard.Length).Select(i => Path.Combine(folder, i + ".raw"))];
        using (var p = Ffmpeg.Start(["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", clip, .. files.SelectMany((f, i) => new[] { "-map", $"0:a:{i}", "-f", "s16le", "-ar", "48000", "-ac", "2", f })]))
        {
            string errors = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) { Directory.Delete(folder, true); throw new IOException(errors); }
        }
        tracks = [.. files.Select(f => new FileStream(f, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.DeleteOnClose))];
        Levels = ClipLevels.Of(tracks, Parts, out top);
        foreach (var t in tracks) t.Position = 0;
    }

    /// <summary>Makes a copy of a channel without noise. Takes a while, so call it away from the window's thread.</summary>
    public void RemoveNoise(int c, Action<double> progress, CancellationToken stop)
    {
        string file = CleanFile(c);
        try
        {
            // The first handle deletes the file when it closes, which others have to agree with.
            using (var from = new FileStream(files[c], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var to = File.Create(file))
                Mesa.Engine.ClipCleaner.Run(from, to, c is 1 or 3, c == 3, progress, stop);
            var track = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            var levels = ClipLevels.Of(track, Parts, top);
            lock (gate)
            {
                if (closed) { track.Dispose(); throw new OperationCanceledException(); }
                cleanLevels[c] = levels; track.Position = Math.Min(track.Length, frame * Bytes); cleaned[c] = track;
            }
        }
        catch { try { File.Delete(file); } catch (IOException) { } throw; }
    }
    /// <summary>Keeps the files while an export reads them, even if another clip is opened.</summary>
    public void Hold() => held++;
    public void LetGo() { if (--held == 0 && closed) RemoveFiles(); }
    void RemoveFiles() { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    public double Position
    {
        get { lock (gate) return Math.Max(0, frame / 48000.0 - (output?.PlaybackState == PlaybackState.Playing ? Latency / 1000.0 : 0)); }
        set { lock (gate) { frame = (long)(Math.Max(0, value) * 48000); foreach (var t in tracks.Concat(cleaned.OfType<FileStream>())) t.Position = Math.Min(t.Length, frame * Bytes); } }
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
                // Both move along, so that changing between them keeps the place.
                var (track, other) = Quiet[c] ? (cleaned[c]!, tracks[c]) : (tracks[c], cleaned[c]);
                float gain = Heard[c] ? ClipVolume.Gain(Volume[c]) : 0;
                for (int done = 0; done < mix.Length;)
                {
                    int n = track.ReadAtLeast(buffer.AsSpan(0, Math.Min(buffer.Length, (mix.Length - done) * 2)), Math.Min(buffer.Length, (mix.Length - done) * 2), false) / 2;
                    if (n == 0) break;
                    ClipVolume.Add(mix[done..], MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, n * 2)), playing[c], gain);
                    playing[c] = gain;
                    done += n;
                }
                if (other is not null) other.Position = Math.Min(other.Length, track.Position);
            }
            frame += mix.Length / 2;
        }
        limiter.Process(mix);
        return count;
    }
    public void Dispose()
    {
        Pause();
        lock (gate) { if (closed) return; closed = true; foreach (var t in tracks.Concat(cleaned.OfType<FileStream>())) t.Dispose(); }
        if (held == 0) RemoveFiles();
    }
}
