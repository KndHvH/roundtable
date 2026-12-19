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
    public string? Default = "p";
    public string? DefaultOutputId() => Default;
    public IReadOnlyList<AudioSession> Sessions() { OnSessions?.Invoke(); return [.. Open]; }
    public string[] GetRoutes(uint pid) => Routes.GetValueOrDefault(pid, ["", "", ""]);
    public bool SetRoutes(uint pid, string[] r) { if (FailRoutes) return false; OnChange?.Invoke(); Routes[pid] = r; return true; }
    public string[] RoutesTo(string id) => [id, id, id];
    public bool IsMuted(string id) => Muted[id];
    public void SetMuted(string id, bool m) { OnChange?.Invoke(); Muted[id] = m; }
    public void SetLevel(uint pid, string id, float v, bool m) { OnChange?.Invoke(); Open = [.. Open.Select(s => s.Pid == pid && s.DeviceId == id ? s with { Volume = v, Muted = m } : s)]; }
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

    [Fact] public void Waits_while_the_headphones_do_not_answer()
    {
        var e = New(); e.Start(); audio.Connected!(false); e.Refresh();
        Assert.True(e.IsOn); Assert.Equal(EngineStatus.WaitingForHeadphones, e.Snapshot.Status);
        audio.Connected!(true); e.Refresh(); Assert.Equal(EngineStatus.Playing, e.Snapshot.Status);
    }

    readonly OutputDevice phones = new("p", "Headphones"), monitor = new("m", "Monitor");
    static void Seconds(MixerEngine e, int n) { for (int i = 0; i < n; i++) e.Refresh(); }

    [Fact] public void Falls_to_the_next_output_and_comes_back()
    {
        audio.Open = [new(7, "firefox", null, "m", true)]; var e = New(); e.Start();
        audio.Devices.Remove(phones); audio.Default = "m"; e.Refresh();
        Assert.Equal(monitor, e.Snapshot.Headphones); Assert.Equal(EngineStatus.Playing, e.Snapshot.Status); Assert.False(audio.Muted["m"]); Assert.Equal(1, audio.Captures);
        audio.Devices.Add(phones); Seconds(e, 5); Assert.Equal(monitor, e.Snapshot.Headphones); // Windows has not moved its default yet
        audio.Default = "p"; e.Refresh();
        Assert.Equal(phones, e.Snapshot.Headphones); Assert.True(audio.Muted["m"]);
        e.Stop(); AssertRestored();
    }

    [Fact] public void A_flickering_output_is_not_followed()
    {
        var e = New(); e.Start(); audio.Devices.Remove(phones); e.Refresh();
        for (int i = 0; i < 5; i++) { audio.Devices.Add(phones); Seconds(e, 2); audio.Devices.Remove(phones); e.Refresh(); }
        Assert.Equal(monitor, e.Snapshot.Headphones);
    }

    [Fact] public void A_choice_made_by_hand_stays() { var e = New(); e.Start(); e.UseOutput("m"); Seconds(e, 10); Assert.Equal(monitor, e.Snapshot.Headphones); }

    [Fact] public void A_less_wanted_output_does_not_take_over()
    {
        var e = New(); e.Start(); audio.Devices.Insert(0, new("s", "Speakers")); audio.Muted["s"] = false; Seconds(e, 10);
        Assert.Equal(phones, e.Snapshot.Headphones); Assert.Equal(["p", "m", "s"], e.State.OutputOrder.Select(d => d.Id));
        e.RaiseOutput("s"); e.RaiseOutput("s"); Assert.Equal("s", e.Snapshot.Headphones!.Id); Assert.Equal(["s", "p", "m"], Store.Load().OutputOrder.Select(d => d.Id));
        audio.Devices.RemoveAll(d => d.Id == "s"); e.Refresh(); Assert.Equal(phones, e.Snapshot.Headphones);
    }

    [Fact] public void Starts_on_the_usual_sink_until_the_headphones_connect()
    {
        var first = New(); first.Start(); first.Stop();
        audio.Devices.Remove(phones); audio.Default = "m"; var e = New(); e.State.On = true; e.Start();
        Assert.True(e.IsOn); Assert.Equal(monitor, e.Snapshot.Headphones);
        audio.Devices.Add(phones); audio.Default = "p"; Seconds(e, 4);
        Assert.Equal(phones, e.Snapshot.Headphones); Assert.False(e.Simple); Assert.True(audio.Muted["m"]);
    }

    [Fact] public void Comes_back_after_the_monitor_was_off()
    {
        var e = New(); e.State.On = true; e.Start(); audio.Devices.Remove(monitor); Seconds(e, 3);
        Assert.False(e.IsOn); Assert.Equal(EngineStatus.SinkLost, e.Snapshot.Status);
        audio.Devices.Add(monitor); e.Refresh(); Assert.True(e.IsOn); Assert.Equal(phones, e.Snapshot.Headphones); Assert.False(e.Simple);
        e.Stop(); e.State.On = false; Seconds(e, 3); Assert.False(e.IsOn); AssertRestored();
    }

    [Fact] public void Moves_to_the_usual_sink_when_it_was_the_default_at_first()
    {
        var first = New(); first.Start(); first.Stop(); audio.Default = "m"; var e = New(); e.Start(); Assert.True(e.Simple);
        audio.Default = "p"; e.Refresh(); Assert.False(e.Simple); Assert.True(audio.Muted["m"]); e.Stop(); AssertRestored();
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

    [Fact] public void Switching_headphones_keeps_captures()
    {
        audio.Devices.Insert(1, new("s", "Speakers")); var e = New(); e.Start();
        e.UseOutput("s"); Assert.Equal("s", e.Snapshot.Headphones!.Id); Assert.Equal(1, audio.Captures); Assert.Equal(1, audio.Plays);
    }

    MixerEngine OnMonitor()
    {
        audio.Open = [new(7, "firefox", null, "m", true, .8f)];
        var e = New(); e.Start(); e.Mixer[ChannelId.Media].Volume = .5f; e.UseOutput("m"); return e;
    }

    [Fact] public void Two_outputs_switch_back_and_forth()
    {
        var e = OnMonitor();
        Assert.Equal("m", e.Snapshot.Headphones!.Id); Assert.Equal(EngineStatus.Playing, e.Snapshot.Status); Assert.True(e.Simple);
        Assert.False(audio.Muted["m"]); Assert.Equal(0, audio.Plays); Assert.Equal(.2f, audio.Open[0].Volume, 3);
        e.Mixer[ChannelId.Media].Muted = true; e.ApplyLevels(); Assert.True(audio.Open[0].Muted);
        e.UseOutput("p");
        Assert.False(e.Simple); Assert.True(audio.Muted["m"]); Assert.Equal(1, audio.Plays); Assert.Equal(.8f, audio.Open[0].Volume); Assert.False(audio.Open[0].Muted); Assert.Equal(["m", "m", "m"], audio.GetRoutes(7));
        e.Stop(); AssertRestored();
    }

    [Fact] public void Each_output_remembers_its_volumes_but_mutes_are_shared()
    {
        var e = OnMonitor(); var media = e.Mixer[ChannelId.Media]; // both at .5 so far
        media.Volume = .2f; media.Muted = true; e.UseOutput("p");
        Assert.Equal(.5f, media.Volume); Assert.True(media.Muted);
        media.Volume = .9f; media.Muted = false; e.UseOutput("m");
        Assert.Equal(.2f, media.Volume); Assert.False(media.Muted); Assert.Equal(.8f * .04f, audio.Open[0].Volume, 3);
        e.KeepVolumes(); e.Save(); e.Stop();
        var again = New(); again.Start(); Assert.Equal(.9f, again.Mixer[ChannelId.Media].Volume); again.UseOutput("m"); Assert.Equal(.2f, again.Mixer[ChannelId.Media].Volume);
    }

    [Fact] public void Muting_the_whole_output_follows_the_switch()
    {
        var e = New(); e.Start(); audio.Muted["p"] = true;
        e.UseOutput("m"); Assert.True(audio.Muted["m"]);
        audio.Muted["m"] = false; e.UseOutput("p"); Assert.False(audio.Muted["p"]); Assert.True(audio.Muted["m"]);
    }

    [Fact] public void Monitor_is_never_loud_before_the_volume_is_set()
    {
        audio.Open = [new(7, "firefox", null, "m", true)]; var e = New(); e.Start(); e.Mixer[ChannelId.Media].Volume = .1f;
        audio.OnChange = () => { if (audio.Open[0].Volume > .5f) Assert.True(audio.Muted["m"]); };
        e.UseOutput("m"); e.UseOutput("p");
    }

    [Fact] public void Stopping_on_the_monitor_restores_volumes() { OnMonitor().Stop(); Assert.Equal(.8f, audio.Open[0].Volume); AssertRestored(); }
    [Fact] public void A_kill_on_the_monitor_restores_volumes() { OnMonitor(); audio.Captures = audio.Plays = 0; Assert.True(New().RestorePending()); Assert.Equal(.8f, audio.Open[0].Volume); AssertRestored(); }
    [Fact] public void Starts_again_on_the_monitor() { var e = OnMonitor(); e.Stop(); e.RaiseOutput("m"); e.Start(); Assert.True(e.Simple); Assert.False(audio.Muted["m"]); Assert.Equal(.2f, audio.Open[0].Volume, 3); e.Stop(); AssertRestored(); }
    [Fact] public void Leaving_a_program_alone_on_the_monitor_gives_its_volume_back() { var e = OnMonitor(); e.Assign("firefox", null); Assert.Equal(.8f, audio.Open[0].Volume); }
}
