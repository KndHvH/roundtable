using Mesa.Core;
namespace Mesa.Tests;

/// <summary>Capturing Steam also catches the games it opened, so both at once would make the game sound doubled.</summary>
public sealed class LauncherTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("mesa-test").FullName;
    readonly FakeAudio audio = new();
    readonly AudioSession steam = new(37, "steam", null, "c", false);
    public void Dispose() => Directory.Delete(dir, true);
    MixerEngine Start(params AudioSession[] open)
    {
        audio.Open = [.. open];
        audio.OpenedBy = new() { [45] = 37, [46] = 37 };
        var e = new MixerEngine(audio, new StateStore(Path.Combine(dir, "state.json")), _ => { }, () => { });
        foreach (var name in new[] { "steam", "poe", "zgame" }) e.State.Choices[name] = ChannelId.Game;
        e.Start();
        return e;
    }
    void AssertOnlyTheGame(MixerEngine e, uint pid, string name)
    {
        Assert.Equal(1, audio.Captures); Assert.Equal((pid, name), e.Game);
        Assert.Equal(["", "", ""], audio.GetRoutes(37)); Assert.Equal(["c", "c", "c"], audio.GetRoutes(pid));
    }

    // Programs are visited by name, so the game comes before Steam in one case and after it in the other.
    [Theory, InlineData("poe"), InlineData("zgame")] public void A_game_opened_later_takes_the_place_of_its_launcher(string name)
    {
        var e = Start(steam); Assert.Equal([37u], audio.Captured); Assert.Equal(["c", "c", "c"], audio.GetRoutes(37));
        audio.Open.Add(new(45, name, null, "c", true)); e.Refresh(); Assert.Equal(1, audio.Captures); e.Refresh();
        AssertOnlyTheGame(e, 45, name);
        for (int i = 0; i < 5; i++) e.Refresh();
        Assert.Equal([37u, 45u], audio.Captured); Assert.DoesNotContain(e.Snapshot.Programs, p => p.NeedsReopen);
    }
    [Theory, InlineData("poe"), InlineData("zgame")] public void Both_already_open_captures_only_the_game(string name)
    {
        var e = Start(steam, new(45, name, null, "c", true)); e.Refresh(); AssertOnlyTheGame(e, 45, name);
    }
    [Fact] public void The_launcher_comes_back_when_the_game_closes()
    {
        var e = Start(steam, new(45, "poe", null, "c", true)); audio.Open.RemoveAll(s => s.Pid == 45); e.Refresh(); e.Refresh();
        Assert.Equal(1, audio.Captures); Assert.Equal((37u, "steam"), e.Game); Assert.Equal(["c", "c", "c"], audio.GetRoutes(37));
    }
    [Fact] public void A_game_that_restarts_is_still_captured_alone()
    {
        var e = Start(steam, new(45, "poe", null, "c", true)); audio.Open = [steam, new(46, "poe", null, "c", true)]; e.Refresh(); e.Refresh();
        AssertOnlyTheGame(e, 46, "poe");
    }
    [Fact] public void Turning_off_and_on_never_brings_both()
    {
        var e = Start(steam, new(45, "poe", null, "c", true)); e.Stop(); Assert.Equal(0, audio.Captures); Assert.Equal(["", "", ""], audio.GetRoutes(45));
        e.Start(); e.Refresh(); AssertOnlyTheGame(e, 45, "poe");
    }
    [Fact] public void Programs_that_did_not_open_each_other_are_both_captured()
    {
        Start(steam, new(50, "poe", null, "c", true)); Assert.Equal(2, audio.Captures);
    }
}
