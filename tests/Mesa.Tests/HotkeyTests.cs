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
