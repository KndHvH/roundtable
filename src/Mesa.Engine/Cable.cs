using Mesa.Core;
using NAudio.CoreAudioApi;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>VB-CABLE, the virtual output that programs are sent to. https://vb-audio.com/Cable/</summary>
public static class Cable
{
    public const int Ready = 0, Failed = 1, Refused = 1223, NeedsRestart = 3010;
    static readonly DataFlow[] Flows = [DataFlow.Render, DataFlow.Capture];
    static readonly Role[] Roles = [Role.Console, Role.Multimedia, Role.Communications];
    static string Setup => Path.Combine(AppContext.BaseDirectory, "cable", "VBCABLE_Setup_x64.exe");
    // Reading a device name costs about 30 ms, so each one is read once.
    static readonly Dictionary<string, string> Names = [];
    static string NameOf(MMDevice d) => Names.TryGetValue(d.ID, out var n) ? n : Names[d.ID] = d.FriendlyName;

    static List<OutputDevice> Active(MMDeviceEnumerator e, DataFlow flow)
    {
        var list = new List<OutputDevice>();
        foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active)) using (d) list.Add(new(d.ID, NameOf(d)));
        return list;
    }
    static bool Present() { using var e = new MMDeviceEnumerator(); return DevicePicker.Cable(Active(e, DataFlow.Render)) is not null; }

    /// <summary>Installs the cable if it is missing, and keeps the outputs and microphones Windows was using.</summary>
    public static int Install() { try { return Run(); } catch (Exception e) when (e is COMException or Win32Exception or IOException) { return Failed; } }
    static int Run()
    {
        if (Present()) return Ready;
        if (!File.Exists(Setup)) return Failed;
        if (!Environment.IsPrivilegedProcess) return AskForPermission();

        using var e = new MMDeviceEnumerator();
        var before = new Dictionary<(DataFlow, Role), string>();
        foreach (var flow in Flows) foreach (var role in Roles)
            if (e.HasDefaultAudioEndpoint(flow, role)) { using var d = e.GetDefaultAudioEndpoint(flow, role); before[(flow, role)] = d.ID; }
        using (var p = Process.Start(new ProcessStartInfo(Setup, "-i -h") { WorkingDirectory = Path.GetDirectoryName(Setup)!, UseShellExecute = false }))
            if (p is null || !p.WaitForExit(120_000)) return Failed;
        var clock = Stopwatch.StartNew();
        while (!Present()) { if (clock.Elapsed.TotalSeconds > 20) return NeedsRestart; Thread.Sleep(500); }
        // Windows moves to a new device shortly after it appears, so look for a while.
        for (int i = 0; i < 10; i++, Thread.Sleep(500)) Leave(e, (flow, role) => before.GetValueOrDefault((flow, role)) is { } id ? [id] : []);
        return Ready;
    }

    static int AskForPermission()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--cable") { UseShellExecute = true, Verb = "runas" });
            if (p is null) return Failed;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Win32Exception) { return Refused; }
    }

    /// <summary>The cable makes no sound, so Windows must never use it by default. Goes to the most wanted device instead.</summary>
    public static void KeepFromDefault(IReadOnlyList<OutputDevice> outputs, IReadOnlyList<OutputDevice> microphones)
    {
        using var e = new MMDeviceEnumerator();
        Leave(e, (flow, _) => (flow == DataFlow.Render ? outputs : microphones).Select(d => d.Id));
    }

    static void Leave(MMDeviceEnumerator e, Func<DataFlow, Role, IEnumerable<string>> wanted)
    {
        foreach (var flow in Flows)
            foreach (var role in Roles)
            {
                if (!e.HasDefaultAudioEndpoint(flow, role)) continue;
                using (var d = e.GetDefaultAudioEndpoint(flow, role)) if (!DevicePicker.IsCable(NameOf(d))) continue;
                var real = Active(e, flow).Where(d => DevicePicker.IsReal(d.Name)).Select(d => d.Id).ToList();
                if ((wanted(flow, role).FirstOrDefault(real.Contains) ?? real.FirstOrDefault()) is { } id) Microphone.SetDefault(id, role);
            }
    }
}
