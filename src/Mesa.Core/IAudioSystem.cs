namespace Mesa.Core;

public record AudioSession(uint Pid, string Process, string? Path, string DeviceId, bool Active, float Volume = 1, bool Muted = false);
public delegate void SamplesHandler(ReadOnlySpan<float> samples);

/// <summary>The parts of Windows audio the mixer depends on.</summary>
public interface IAudioSystem
{
    IReadOnlyList<OutputDevice> Outputs();
    string? DefaultOutputId();
    IReadOnlyList<AudioSession> Sessions();
    /// <summary>Output chosen for a program, one entry per Windows role. Empty text means the default.</summary>
    string[] GetRoutes(uint pid);
    bool SetRoutes(uint pid, string[] routes);
    string[] RoutesTo(string deviceId);
    bool IsMuted(string deviceId);
    void SetMuted(string deviceId, bool muted);
    /// <summary>Volume of one program on one output, the same one the Windows mixer shows.</summary>
    void SetLevel(uint pid, string deviceId, float volume, bool muted);
    /// <summary>Main process of the program that owns this one: its whole tree is captured. Zero when it is gone.</summary>
    uint RootOf(uint pid);
    /// <summary>True when the second process opened the first one, so that capturing it catches both.</summary>
    bool IsInside(uint pid, uint outer);
    bool IsRunning(uint pid, string process);
    IDisposable Capture(uint rootPid, SamplesHandler onSamples);
    /// <summary>Plays the mixer and keeps reconnecting until disposed. Reports true while sound is flowing.</summary>
    IDisposable Play(string deviceId, Audio.Mixer mixer, Action<bool> onConnected);
}
