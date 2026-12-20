using Mesa.Core;
using Mesa.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
namespace Mesa.Engine;

sealed class AudioSystem(Action<string> log) : IAudioSystem
{
    const int Roles = 3;
    readonly MMDeviceEnumerator devices = new();
    // Reading a device name costs about 30 ms, so each one is read once.
    readonly Dictionary<string, string> names = [];

    List<MMDevice> Active() => [.. devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)];
    T With<T>(string id, Func<MMDevice, T> use) { using var d = devices.GetDevice(id); return use(d); }

    public IReadOnlyList<OutputDevice> Outputs()
    {
        var list = new List<OutputDevice>();
        foreach (var d in Active())
            using (d)
            {
                if (!names.TryGetValue(d.ID, out var name)) names[d.ID] = name = d.FriendlyName;
                list.Add(new(d.ID, name));
            }
        return list;
    }

    public string? DefaultOutputId()
    {
        if (!devices.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return null;
        using var d = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return d.ID;
    }

    public IReadOnlyList<AudioSession> Sessions()
    {
        var list = new List<AudioSession>();
        foreach (var d in Active())
            using (d)
            {
                var sessions = d.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    using var s = sessions[i];
                    uint pid = s.GetProcessID;
                    if (pid == 0 || pid == Environment.ProcessId || s.State == AudioSessionState.AudioSessionStateExpired) continue;
                    // The app's own window plays clips and is not a program to move.
                    if (ProcessInfo.PathOf(pid) is { } path && !path.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) list.Add(new(pid, Path.GetFileNameWithoutExtension(path), path, d.ID, s.State == AudioSessionState.AudioSessionStateActive, s.SimpleAudioVolume.Volume, s.SimpleAudioVolume.Mute));
                }
            }
        return list;
    }

    public void SetLevel(uint pid, string deviceId, float volume, bool muted) => With(deviceId, d =>
    {
        var sessions = d.AudioSessionManager.Sessions;
        for (int i = 0; i < sessions.Count; i++)
        {
            using var s = sessions[i];
            if (s.GetProcessID != pid) continue;
            s.SimpleAudioVolume.Volume = Math.Clamp(volume, 0, 1);
            s.SimpleAudioVolume.Mute = muted;
        }
        return true;
    });

    public string[] GetRoutes(uint pid) => [.. Enumerable.Range(0, Roles).Select(r => AppRouter.Get(pid, r))];
    public bool SetRoutes(uint pid, string[] routes)
    {
        bool ok = true;
        for (int r = 0; r < Roles && r < routes.Length; r++) ok &= AppRouter.Set(pid, r, routes[r]) >= 0;
        return ok;
    }
    public string[] RoutesTo(string deviceId) => [.. Enumerable.Repeat(AppRouter.Pack(deviceId), Roles)];
    public bool IsMuted(string id) => With(id, d => d.AudioEndpointVolume.Mute);
    public void SetMuted(string id, bool muted) => With(id, d => d.AudioEndpointVolume.Mute = muted);
    public uint RootOf(uint pid) => ProcessFamily.Root(pid, ProcessInfo.All());
    public bool IsInside(uint pid, uint outer) => ProcessFamily.IsInside(pid, outer, ProcessInfo.All());
    public bool IsRunning(uint pid, string process) => ProcessInfo.IsHidden(pid) || Path.GetFileNameWithoutExtension(ProcessInfo.PathOf(pid)) == process;
    public IDisposable Play(string id, Mixer mixer, Action<bool> onConnected) => new OutputPlayer(id, mixer, onConnected, log);
    public IDisposable Capture(uint pid, SamplesHandler onSamples) => new CaptureThread(pid, onSamples, log);

    sealed class CaptureThread : IDisposable
    {
        readonly ManualResetEventSlim stop = new();
        public CaptureThread(uint pid, SamplesHandler onSamples, Action<string> log)
        {
            var t = new Thread(() =>
            {
                while (!stop.IsSet)
                    try { ProcLoopback.Run(pid, () => stop.IsSet, onSamples); }
                    catch (Exception e) { log($"capture {pid}: {e.Message}"); stop.Wait(1000); }
            }) { IsBackground = true, Name = "capture" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
        public void Dispose() => stop.Set();
    }
}
