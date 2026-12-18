using Mesa.Core;
using Mesa.Core.Audio;
namespace Mesa.Tests;

sealed class FakeAudio : IAudioSystem
{
    public List<OutputDevice> Devices = [new("p", "Headphones"), new("m", "Monitor")];
    public List<AudioSession> Open = [new(7, "firefox", null, "p", false)];
    public Dictionary<string, bool> Muted = new() { ["p"] = false, ["m"] = false };
    public Dictionary<uint, string[]> Routes = [];
    public bool FailPlay, FailRoutes; public Action? OnChange, OnSessions; public Action<bool>? Connected; public int Captures, Plays;
    sealed class End(Action a) : IDisposable { public void Dispose() => a(); }
    public IReadOnlyList<OutputDevice> Outputs() => [.. Devices];
    public string? DefaultOutputId() => "p";
    public IReadOnlyList<AudioSession> Sessions() { OnSessions?.Invoke(); return [.. Open]; }
    public string[] GetRoutes(uint pid) => Routes.GetValueOrDefault(pid, ["", "", ""]);
    public bool SetRoutes(uint pid, string[] r) { if (FailRoutes) return false; OnChange?.Invoke(); Routes[pid] = r; return true; }
    public string[] RoutesTo(string id) => [id, id, id];
    public bool IsMuted(string id) => Muted[id];
    public void SetMuted(string id, bool m) { OnChange?.Invoke(); Muted[id] = m; }
    public Dictionary<uint, uint> Roots = []; public List<uint> Captured = [];
    public uint RootOf(uint pid) => Roots.GetValueOrDefault(pid, Open.Any(s => s.Pid == pid) ? pid : 0);
    public bool IsRunning(uint pid, string p) => Open.Any(s => s.Pid == pid) || Roots.ContainsValue(pid);
    public IDisposable Capture(uint pid, SamplesHandler h) { Captures++; Captured.Add(pid); return new End(() => Captures--); }
    public IDisposable Play(string id, Mixer m, Action<bool> c) { if (FailPlay) throw new InvalidOperationException("no device"); Plays++; Connected = c; c(true); return new End(() => Plays--); }
}

public sealed class RestoreTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("mesa-test").FullName;
    readonly FakeAudio audio = new();
    StateStore Store => new(Path.Combine(dir, "state.json"));
    MixerEngine New(Action? before = null) => new(audio, Store, _ => { }, before ?? (() => { }));
    public void Dispose() => Directory.Delete(dir, true);
    void AssertRestored() { Assert.False(audio.Muted["m"]); Assert.Equal(["", "", ""], audio.GetRoutes(7)); Assert.False(Store.Load().NeedsRestore); Assert.Equal(0, audio.Captures); Assert.Equal(0, audio.Plays); }

    [Fact] public void Start_then_stop_restores_everything()
    {
        var e = New(); e.Start();
        Assert.Equal(EngineStatus.Playing, e.Snapshot.Status);
        Assert.True(audio.Muted["m"]); Assert.Equal(["m", "m", "m"], audio.GetRoutes(7)); Assert.Equal(1, audio.Captures);
        e.Stop(); AssertRestored();
    }

    [Fact] public void Guard_and_saved_state_come_before_any_change()
    {
        bool guard = false; audio.OnChange = () => { Assert.True(guard); Assert.True(Store.Load().NeedsRestore); };
        New(() => guard = true).Start();
        Assert.True(audio.Muted["m"]);
    }

    [Fact] public void New_process_restores_after_a_kill() { New().Start(); audio.Captures = audio.Plays = 0; Assert.True(New().RestorePending()); AssertRestored(); }

    [Fact] public void Restart_after_a_kill_keeps_the_original_values()
    {
        New().Start(); audio.Captures = audio.Plays = 0;
        var e = New(); e.Start(); e.Stop(); AssertRestored();
    }

    [Fact] public void Failure_while_starting_restores_everything() { audio.FailPlay = true; var e = New(); e.Start(); Assert.Equal(EngineStatus.Failed, e.Snapshot.Status); AssertRestored(); }

    [Fact] public void Losing_the_sink_stops_the_engine_and_unmutes_it_when_it_returns()
    {
        var e = New(); e.Start(); var m = audio.Devices[1]; audio.Devices.Remove(m); e.Refresh();
        Assert.Equal(EngineStatus.SinkLost, e.Snapshot.Status); Assert.False(e.IsOn); Assert.Equal(["", "", ""], audio.GetRoutes(7));
        audio.Devices.Add(m); e.Refresh(); AssertRestored();
    }

    [Fact] public void Headphones_dropping_during_restore_do_not_stop_it()
    {
        var e = New(); e.Start(); audio.OnSessions = () => audio.Devices.RemoveAll(d => d.Id == "p");
        e.Stop(); AssertRestored();
    }

    [Fact] public void Headphones_dropping_keeps_the_engine_on()
    {
        var e = New(); e.Start(); audio.Devices.RemoveAt(0); audio.Connected!(false); e.Refresh();
        Assert.True(e.IsOn); Assert.Equal(EngineStatus.WaitingForHeadphones, e.Snapshot.Status);
        audio.Connected!(true); e.Refresh(); Assert.Equal(EngineStatus.Playing, e.Snapshot.Status);
    }

    [Fact] public void Closed_program_is_restored_when_it_comes_back()
    {
        var e = New(); e.Start(); var s = audio.Open[0]; audio.Open.Clear(); e.Refresh(); e.Stop();
        Assert.True(Store.Load().NeedsRestore);
        audio.Open.Add(s); e.Refresh(); AssertRestored();
    }

    [Fact] public void Refused_route_stays_pending() { var e = New(); e.Start(); audio.FailRoutes = true; e.Stop(); Assert.True(e.NeedsRestore); audio.FailRoutes = false; e.Refresh(); AssertRestored(); }

    [Fact] public void Program_still_playing_directly_is_flagged()
    {
        audio.Open[0] = audio.Open[0] with { Active = true }; var e = New(); e.Start();
        Assert.True(Assert.Single(e.Snapshot.Programs).NeedsReopen);
        audio.Open[0] = audio.Open[0] with { DeviceId = "m" }; e.Refresh();
        Assert.False(Assert.Single(e.Snapshot.Programs).NeedsReopen);
    }

    [Fact] public void Leaving_a_program_alone_gives_its_route_back()
    {
        var e = New(); e.Start(); e.Assign("firefox", null);
        Assert.Equal(["", "", ""], audio.GetRoutes(7)); Assert.Equal(0, audio.Captures); Assert.True(audio.Muted["m"]);
    }

    [Fact] public void Captures_the_main_process_of_the_one_making_sound()
    {
        audio.Open = [new(7, "firefox", null, "m", false), new(8, "firefox", null, "m", true)]; audio.Roots = new() { [7] = 70, [8] = 80 };
        New().Start(); Assert.Equal([80u], audio.Captured);
    }

    [Fact] public void Follows_a_program_that_was_restarted()
    {
        var e = New(); e.Start(); audio.Open = [new(9, "firefox", null, "m", true)]; e.Refresh();
        Assert.Equal([7u, 9u], audio.Captured); Assert.Equal(1, audio.Captures); Assert.Equal(["m", "m", "m"], audio.GetRoutes(9));
    }

    [Fact] public void New_helper_of_the_same_program_keeps_the_capture()
    {
        audio.Roots = new() { [7] = 70, [8] = 70 }; var e = New(); e.Start(); audio.Open.Add(new(8, "firefox", null, "m", true)); e.Refresh();
        Assert.Equal([70u], audio.Captured);
    }

    [Fact] public void One_output_changes_nothing() { audio.Devices.RemoveAt(1); audio.OnChange = () => Assert.Fail("changed Windows"); var e = New(); e.Start(); Assert.Equal(EngineStatus.NeedsSecondOutput, e.Snapshot.Status); Assert.False(Store.Load().NeedsRestore); }

    [Fact] public void Switching_headphones_keeps_captures_and_refuses_the_sink()
    {
        audio.Devices.Add(new("s", "Speakers")); var e = New(); e.Start();
        e.UseOutput("s"); Assert.Equal("s", e.Snapshot.Headphones!.Id); Assert.Equal(1, audio.Captures); Assert.Equal(1, audio.Plays);
        e.UseOutput("m"); Assert.Equal("s", e.Snapshot.Headphones!.Id);
    }
}
