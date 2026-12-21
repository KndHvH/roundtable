using Mesa.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Plays the microphone back to its owner, the way it goes into clips. Has its own filter, because one filter cannot follow two recordings.</summary>
sealed class MicMonitor(string outputId, Action<string> log) : IDisposable
{
    sealed class Provider(RingBuffer sound) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        public int Read(byte[] b, int offset, int count) { var to = b.AsSpan(offset, count); to.Clear(); sound.AddTo(MemoryMarshal.Cast<byte, float>(to)); return count; }
    }

    readonly RingBuffer sound = new();
    MicCapture? mic;
    MMDevice? device;
    WasapiOut? output;
    volatile NoiseStage? noise;
    volatile bool lost;
    float[] copy = [];
    public string OutputId => outputId;
    /// <summary>The output went away, or the microphone cannot be opened.</summary>
    public bool Lost => lost || mic is { Open: false };

    public void Start(bool clean)
    {
        Clean(clean);
        using var devices = new MMDeviceEnumerator();
        device = devices.GetDevice(outputId);
        output = new(device, AudioClientShareMode.Shared, true, 30);
        output.PlaybackStopped += (_, _) => lost = true;
        output.Init(new Provider(sound));
        output.Play();
        mic = new(Write, log, "heard");
        mic.Follow();
    }
    /// <summary>Follows the default microphone. Call about once a second.</summary>
    public void Follow() => mic?.Follow();
    public void Clean(bool on)
    {
        if (on == noise is not null) return;
        var old = noise;
        noise = on ? DeepFilter.CreateAutomatic() : null;
        old?.Dispose();
    }
    void Write(ReadOnlySpan<float> samples)
    {
        if (noise is not { } n) { sound.Write(samples); return; }
        if (copy.Length < samples.Length) copy = new float[samples.Length];
        var s = copy.AsSpan(0, samples.Length);
        samples.CopyTo(s);
        n.Process(s);
        sound.Write(s);
    }
    public void Dispose()
    {
        mic?.Dispose();
        try { output?.Dispose(); } catch (COMException) { }
        device?.Dispose();
        noise?.Dispose();
    }
}
