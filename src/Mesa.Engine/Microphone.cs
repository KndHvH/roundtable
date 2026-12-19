using Mesa.Core;
using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>The microphone Windows uses by default, for every program.</summary>
static class Microphone
{
    // Reading a device name costs about 30 ms, so each one is read once.
    static readonly Dictionary<string, string> Names = [];
    static string NameOf(MMDevice d) => Names.TryGetValue(d.ID, out var n) ? n : Names[d.ID] = d.FriendlyName;
    static T? Use<T>(Func<MMDevice, T> f)
    {
        using var e = new MMDeviceEnumerator();
        if (!e.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)) return default;
        using var d = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        return f(d);
    }
    public static (string? Name, bool Muted) Read() => Use(d => ((string?)NameOf(d), d.AudioEndpointVolume.Mute));
    public static void SetMuted(bool m) => Use(d => d.AudioEndpointVolume.Mute = m);
    public static string? CurrentId() => Use(d => d.ID);
    public static List<OutputDevice> Connected()
    {
        var list = new List<OutputDevice>();
        using var e = new MMDeviceEnumerator();
        foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)) using (d) if (!DevicePicker.IsCable(NameOf(d))) list.Add(new(d.ID, NameOf(d)));
        return list;
    }

    /// <summary>Makes a microphone the Windows default. One that was muted hands its mute over, so nobody is heard by surprise.</summary>
    public static void MakeDefault(string id, bool muted)
    {
        if (muted) { using var e = new MMDeviceEnumerator(); using var d = e.GetDevice(id); d.AudioEndpointVolume.Mute = true; }
        foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications }) SetDefault(id, role);
    }
    public static void SetDefault(string id, Role role)
    {
        var policy = (IPolicyConfig)new PolicyConfig();
        try { Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, (int)role)); }
        finally { Marshal.ReleaseComObject(policy); }
    }

    // Windows has no documented way to do this; its own sound settings use this interface.
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfig;
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        // Only the position of these matters.
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat(); void GetProcessingPeriod();
        void SetProcessingPeriod(); void GetShareMode(); void SetShareMode(); void GetPropertyValue(); void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
