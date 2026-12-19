using Mesa.Core;
namespace Mesa.Tests;

public sealed class UserSwitchTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("mesa-test").FullName;
    readonly FakeAudio audio = new();
    MixerEngine New() => new(audio, new StateStore(Path.Combine(dir, "state.json")), _ => { }, () => { });
    public void Dispose() => Directory.Delete(dir, true);

    [Fact] public void Going_to_the_background_gives_everything_back_and_returning_captures_again()
    {
        var e = New(); e.State.On = true; e.Start(); int before = audio.Captured.Count;
        Assert.False(e.SetHere(true)); Assert.True(e.IsOn);
        Assert.False(e.SetHere(false));
        Assert.False(e.IsOn); Assert.True(e.State.On); Assert.Equal(0, audio.Captures); Assert.Equal(0, audio.Plays); Assert.Equal(["", "", ""], audio.GetRoutes(7));
        for (int i = 0; i < 5; i++) { e.SetHere(false); e.Refresh(); e.Start(); }
        Assert.False(e.IsOn); Assert.Equal(["", "", ""], audio.GetRoutes(7));
        Assert.True(e.SetHere(true));
        Assert.True(e.IsOn); Assert.Equal(EngineStatus.Playing, e.Snapshot.Status); Assert.Equal(before + 1, audio.Captured.Count); Assert.Equal(["c", "c", "c"], audio.GetRoutes(7));
    }
    [Fact] public void Turned_off_stays_off_after_a_switch()
    {
        var e = New(); e.Start(); e.Stop(); e.SetHere(false); e.SetHere(true); Assert.False(e.IsOn);
    }
    [Fact] public void Waiting_for_the_cable_does_not_start_in_the_background()
    {
        var c = audio.Devices[2]; audio.Devices.Remove(c); var e = New(); e.State.On = true; e.Start(); e.SetHere(false);
        audio.Devices.Add(c); e.Refresh(); Assert.False(e.IsOn); e.SetHere(true); Assert.True(e.IsOn);
    }
    [Fact] public void Without_any_output_it_waits_and_then_starts_by_itself()
    {
        var all = audio.Devices.ToList(); var e = New(); e.State.On = true; e.Start(); Assert.False(e.Waiting);
        audio.Devices.Clear(); e.Refresh();
        Assert.Equal(EngineStatus.NoHeadphones, e.Snapshot.Status); Assert.True(e.Waiting);
        e.Start(); Assert.True(e.Waiting);
        audio.Devices.AddRange(all); e.Refresh(); Assert.True(e.IsOn); Assert.False(e.Waiting);
    }
    [Fact] public void Started_behind_another_user_it_touches_nothing()
    {
        var e = New(); e.State.On = true; e.SetHere(false); e.Start(); Assert.Empty(audio.Captured); Assert.False(e.IsOn); e.SetHere(true); Assert.True(e.IsOn);
    }
}
