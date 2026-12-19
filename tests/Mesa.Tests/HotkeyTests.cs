using Mesa.Core;
namespace Mesa.Tests;

public class HotkeyTests
{
    static HotkeyCommand? Find(KeyScheme s, string key) => s.Map.TryGetValue(Hotkey.Parse(key), out var c) ? c : null;

    [Theory]
    [InlineData("Ctrl+F6", HotkeyAction.Mute, HotkeyTarget.Game)]
    [InlineData("Shift+F7", HotkeyAction.Down, HotkeyTarget.Chat)]
    [InlineData("Alt+F8", HotkeyAction.Up, HotkeyTarget.Media)]
    [InlineData("Ctrl+Shift+F6", HotkeyAction.Mute, HotkeyTarget.Mic)]
    [InlineData("Ctrl+Alt+F8", HotkeyAction.Up, HotkeyTarget.Master)]
    [InlineData("Alt+Right", HotkeyAction.NextOutput, HotkeyTarget.None)]
    public void Default_keys(string key, HotkeyAction action, HotkeyTarget target) => Assert.Equal(new HotkeyCommand(action, target), Find(new(), key));

    [Fact] public void Five_channels_three_commands_and_the_output() => Assert.Equal(16, new KeyScheme().Map.Count);

    [Fact] public void One_command_key_changes_every_channel()
    {
        var s = new KeyScheme(); Assert.True(s.TrySet("Key.Up", "F10"));
        Assert.Equal(HotkeyTarget.Game, Find(s, "Ctrl+F10")!.Value.Target); Assert.Equal(HotkeyTarget.Mic, Find(s, "Ctrl+Shift+F10")!.Value.Target); Assert.Null(Find(s, "Ctrl+F8"));
    }

    [Fact] public void Taking_a_used_key_trades_places()
    {
        var s = new KeyScheme(); Assert.True(s.TrySet("Channel.Game", "Alt"));
        Assert.Equal(HotkeyTarget.Game, Find(s, "Alt+F6")!.Value.Target); Assert.Equal(HotkeyTarget.Media, Find(s, "Ctrl+F6")!.Value.Target); Assert.Equal(16, s.Map.Count);
    }

    [Theory] [InlineData("Key.Up", "A")] [InlineData("Key.Up", "Num8")] [InlineData("Key.Up", "")] [InlineData("Channel.Game", "Win")] [InlineData("Next", "F9")] [InlineData("Next", "Ctrl+F6")] [InlineData("Nope", "F9")] [InlineData("Key.Mute", "Delete")] [InlineData("Key.Mute", "F4")] [InlineData("Next", "Alt+F4")]
    public void Unsafe_or_clashing_keys_are_refused_and_nothing_changes(string id, string key) { var s = new KeyScheme(); var before = s.ToSaved(); Assert.False(s.TrySet(id, key)); Assert.Equal(before, s.ToSaved()); }

    [Fact] public void Delete_works_once_master_leaves_ctrl_alt() { var s = new KeyScheme(); Assert.True(s.TrySet("Channel.Master", "Alt+Shift")); Assert.True(s.TrySet("Key.Mute", "Delete")); Assert.Equal(HotkeyTarget.Chat, Find(s, "Shift+Delete")!.Value.Target); Assert.False(s.TrySet("Channel.Master", "Ctrl+Alt")); }
    [Fact] public void Changes_survive_a_restart() { var s = new KeyScheme(); s.TrySet("Key.Mute", "Home"); Assert.Equal(s.ToSaved(), new KeyScheme(s.ToSaved()).ToSaved()); }
    [Fact] public void Old_or_damaged_settings_fall_back() { var d = new KeyScheme().ToSaved(); Assert.Equal(d, new KeyScheme(new Dictionary<string, string> { ["Up.Game"] = "Ctrl+F8", ["Key.Up"] = "?", ["Channel.Chat"] = "Ctrl" }).ToSaved()); }
    [Theory] [InlineData("")] [InlineData("Ctrl")] [InlineData("F6")] [InlineData("Shift+A")] [InlineData("Shift+Num8")] public void Parser_refuses(string t) => Assert.Throws<FormatException>(() => Hotkey.Parse(t));
}
