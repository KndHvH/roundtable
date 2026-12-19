using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>The volume of the headphones themselves, the same one Windows shows.</summary>
static class Speaker
{
    static T? Use<T>(string? id, Func<AudioEndpointVolume, T> f)
    {
        if (id is null) return default;
        try { using var e = new MMDeviceEnumerator(); using var d = e.GetDevice(id); return d.State == DeviceState.Active ? f(d.AudioEndpointVolume) : default; }
        catch (Exception e) when (e is COMException or ArgumentException) { return default; } // unplugged in between, or an id Windows no longer knows
    }
    public static (float Volume, bool Muted)? Read(string? id) => Use<(float, bool)?>(id, v => (v.MasterVolumeLevelScalar, v.Mute));
    public static void SetVolume(string? id, float value) => Use(id, v => v.MasterVolumeLevelScalar = Math.Clamp(value, 0, 1));
    public static void SetMuted(string? id, bool muted) => Use(id, v => v.Mute = muted);
}
