#if DEBUG
using Mesa.Core;
using Mesa.Core.Audio;
namespace Mesa.Engine;

/// <summary>Runs the real engine on a single named program. It sees no other program and never mutes an output.</summary>
static class SelfTest
{
    sealed class Only(IAudioSystem a, string process, Action<string> log) : IAudioSystem
    {
        public IReadOnlyList<OutputDevice> Outputs() => a.Outputs();
        public string? DefaultOutputId() => a.DefaultOutputId();
        public IReadOnlyList<AudioSession> Sessions() => [.. a.Sessions().Where(s => s.Process == process)];
        public string[] GetRoutes(uint pid) => a.GetRoutes(pid);
        public bool SetRoutes(uint pid, string[] r) => a.SetRoutes(pid, r);
        public string[] RoutesTo(string id) => a.RoutesTo(id);
        public bool IsMuted(string id) => a.IsMuted(id);
        public void SetMuted(string id, bool m) => log($"test: would set mute={m}");
        public void SetLevel(uint pid, string id, float v, bool m) => a.SetLevel(pid, id, v, m);
        public uint RootOf(uint p) => a.RootOf(p);
        public bool IsInside(uint pid, uint outer) => a.IsInside(pid, outer);
        public bool IsRunning(uint pid, string p) => a.IsRunning(pid, p);
        public IDisposable Capture(uint pid, SamplesHandler h) => a.Capture(pid, h);
        public IDisposable Play(string id, Mixer m, Action<bool> c) => a.Play(id, m, c);
    }

    public static int Run(string process, string statePath, int seconds)
    {
        var log = new Log(statePath);
        var e = new MixerEngine(new Only(new AudioSystem(log.Write), process, log.Write), new StateStore(statePath), log.Write, () => Guard.Spawn(statePath));
        e.Assign(process, ChannelId.Media);
        e.Start();
        for (int s = 0; s < seconds; s++)
        {
            float peak = 0;
            for (int i = 0; i < 20; i++) { peak = Math.Max(peak, e.Mixer[ChannelId.Media].Level); Thread.Sleep(50); }
            e.Refresh();
            log.Write($"test: {e.Snapshot.Status} level {peak:F6} reopen {e.Snapshot.Programs.FirstOrDefault()?.NeedsReopen}");
        }
        e.Stop();
        return e.NeedsRestore ? 1 : 0;
    }
}
#endif
