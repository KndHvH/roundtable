using NAudio.CoreAudioApi;
namespace Mesa.Engine;

/// <summary>Volume and mute of the default microphone, for every program.</summary>
static class Microphone
{
    static string? lastId, lastName;
    static T? Use<T>(Func<MMDevice, T> f)
    {
        using var e = new MMDeviceEnumerator();
        if (!e.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)) return default;
        using var d = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        return f(d);
    }
    public static (string? Name, float Volume, bool Muted) Read() => Use(d =>
    {
        if (lastId != d.ID) { lastName = d.FriendlyName; lastId = d.ID; }
        return (lastName, d.AudioEndpointVolume.MasterVolumeLevelScalar, d.AudioEndpointVolume.Mute);
    });
    public static void SetVolume(float v) => Use(d => d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(v, 0, 1));
    public static void SetMuted(bool m) => Use(d => d.AudioEndpointVolume.Mute = m);
}
