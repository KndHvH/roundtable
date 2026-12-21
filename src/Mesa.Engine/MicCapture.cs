using Mesa.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Records the default microphone, and moves along when the default changes.</summary>
/// <param name="use">What it is for, in the log.</param>
sealed class MicCapture(SamplesHandler onSamples, Action<string> log, string use = "in clips") : IDisposable
{
    static readonly PropertyKey Bus = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
    WasapiCapture? capture;
    string? id, lastNote;
    volatile bool ended;
    public bool Open => capture is not null && !ended;

    /// <summary>Call about once a second.</summary>
    public void Follow()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)) { Close(); return; }
            var device = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            if (device.ID == id && !ended) { device.Dispose(); return; }
            Close();
            id = device.ID;
            // Opening a Bluetooth microphone makes the headset drop to phone call quality.
            if (device.Properties.Contains(Bus) && device.Properties[Bus].Value is string bus && bus.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) { Note($"microphone not {use}: Bluetooth"); device.Dispose(); return; }
            var c = new WasapiCapture(device, true, 50) { WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2) };
            c.DataAvailable += (_, e) => onSamples(MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded)));
            c.RecordingStopped += (_, _) => { if (ReferenceEquals(capture, c)) ended = true; };
            capture = c;
            c.StartRecording();
            Note($"microphone {use}: " + device.FriendlyName);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException) { ended = true; Note($"microphone {use}: " + e.Message); }
    }
    void Note(string text) { if (text != lastNote) log(lastNote = text); }
    void Close()
    {
        var c = capture;
        capture = null; id = null; ended = false;
        try { c?.Dispose(); } catch (COMException) { }
    }
    public void Dispose() => Close();
}
