using Mesa.Core;
namespace Mesa.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+F6", HotkeyAction.Mute, HotkeyTarget.Game)]
    [InlineData("Shift+F7", HotkeyAction.Down, HotkeyTarget.Chat)]
    [InlineData("Alt+F8", HotkeyAction.Up, HotkeyTarget.Media)]
    [InlineData("Ctrl+Shift+F6", HotkeyAction.Mute, HotkeyTarget.Mic)]
    [InlineData("Ctrl+Alt+F8", HotkeyAction.Up, HotkeyTarget.Master)]
    [InlineData("Alt+Right", HotkeyAction.NextOutput, HotkeyTarget.None)]
    [InlineData("Ctrl+Shift+F9", HotkeyAction.ToggleNoise, HotkeyTarget.Mic)]
    public void Default_keys(string text, HotkeyAction action, HotkeyTarget target) =>
        Assert.Equal(new HotkeyCommand(action, target), Hotkeys.Default[Hotkey.Parse(text)]);

    [Fact] public void Defaults_cover_every_command_once()
    {
        Assert.Equal(17, Hotkeys.Default.Count);
        Assert.Equal(17, Hotkeys.Default.Values.Distinct().Count());
    }

    [Fact] public void Text_round_trips() { foreach (var k in Hotkeys.Default.Keys) Assert.Equal(k, Hotkey.Parse(k.ToString())); }

    [Theory] [InlineData("")] [InlineData("Ctrl")] [InlineData("F6")] [InlineData("Shift+A")] [InlineData("Ctrl+Nope")]
    public void Unsafe_or_invalid_keys_are_refused(string text) => Assert.Throws<FormatException>(() => Hotkey.Parse(text));

    [Fact] public void Duplicate_is_refused_and_the_old_map_is_kept()
    {
        var map = new Hotkeys();
        Assert.False(map.TryChange(new(HotkeyAction.Up, HotkeyTarget.Game), Hotkey.Parse("Shift+F8")));
        Assert.True(map.TryChange(new(HotkeyAction.Up, HotkeyTarget.Game), Hotkey.Parse("Ctrl+F10")));
        Assert.Equal(new HotkeyCommand(HotkeyAction.Up, HotkeyTarget.Game), map.Map[Hotkey.Parse("Ctrl+F10")]);
        Assert.False(map.Map.ContainsKey(Hotkey.Parse("Ctrl+F8")));
        Assert.Equal(17, map.Map.Count);
    }
}

public class HotkeySavingTests
{
    static readonly HotkeyCommand GameUp = new(HotkeyAction.Up, HotkeyTarget.Game);

    [Fact] public void Changed_and_removed_keys_survive_a_restart()
    {
        var a = new Hotkeys();
        Assert.True(a.TryChange(GameUp, Hotkey.Parse("Ctrl+Num8")));
        a.Remove(new(HotkeyAction.Mute, HotkeyTarget.Chat));
        var b = new Hotkeys(a.ToSaved());
        Assert.Equal(GameUp, b.Map[Hotkey.Parse("Ctrl+Num8")]);
        Assert.False(b.Map.ContainsKey(Hotkey.Parse("Ctrl+F8")));
        Assert.False(b.Map.ContainsKey(Hotkey.Parse("Shift+F6")));
        Assert.Equal(16, b.Map.Count);
    }

    [Fact] public void Nothing_saved_means_defaults() => Assert.Equal(17, new Hotkeys(new Dictionary<string, string>()).Map.Count);
    [Fact] public void Damaged_entries_are_skipped() => Assert.Equal(16, new Hotkeys(new Dictionary<string, string> { [GameUp.Id] = "???", ["nope"] = "Ctrl+F1" }).Map.Count);
    [Fact] public void Shift_with_number_pad_is_refused() => Assert.Throws<FormatException>(() => Hotkey.Parse("Shift+Num8"));
}
