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
    public void Default_keys(string key, HotkeyAction action, HotkeyTarget target) { var c = Find(new(), key)!; Assert.Equal(action, c.Action); Assert.Equal([target], c.Targets); }
    [Fact] public void Default_output_key() => Assert.Equal(HotkeyAction.NextOutput, Find(new(), "Alt+Right")!.Action);

    [Fact] public void Every_key_is_registered_once() => Assert.Equal(12, new KeyScheme().Map.Count);

    [Fact] public void One_command_key_changes_every_channel()
    {
        var s = new KeyScheme(); Assert.True(s.TrySet("Key.Up", "F10"));
        Assert.Equal(HotkeyTarget.Game, Find(s, "Ctrl+F10")!.Targets[0]); Assert.Equal(HotkeyTarget.Mic, Find(s, "Ctrl+Shift+F6")!.Targets[0]); Assert.Null(Find(s, "Ctrl+F8"));
    }

    [Fact] public void Channels_can_share_a_key_and_part_again()
    {
        var s = new KeyScheme(); Assert.True(s.TrySet("Channel.Mic", "Shift"));
        Assert.Equal([HotkeyTarget.Chat, HotkeyTarget.Mic], Find(s, "Shift+F6")!.Targets); Assert.Null(Find(s, "Ctrl+Shift+F6")); Assert.Equal(11, s.Map.Count); Assert.Equal([HotkeyTarget.Chat], Find(s, "Shift+F8")!.Targets);
        s = new(s.ToSaved()); Assert.Equal(2, Find(s, "Shift+F6")!.Targets.Length);
        Assert.True(s.TrySet("Channel.Mic", "Ctrl+Shift")); Assert.Equal([HotkeyTarget.Chat], Find(s, "Shift+F6")!.Targets); Assert.Equal(12, s.Map.Count);
    }
    [Fact] public void Commands_trade_places() { var s = new KeyScheme(); Assert.True(s.TrySet("Key.Up", "F7")); Assert.Equal(HotkeyAction.Up, Find(s, "Ctrl+F7")!.Action); Assert.Equal(HotkeyAction.Down, Find(s, "Ctrl+F8")!.Action); }
    [Theory] [InlineData(false, false, true)] [InlineData(true, false, true)] [InlineData(true, true, false)] public void A_group_is_muted_together(bool a, bool b, bool next) => Assert.Equal(next, HotkeyCommand.MuteNext([a, b]));

    [Theory] [InlineData("Key.Up", "A")] [InlineData("Key.Up", "Num8")] [InlineData("Key.Up", "")] [InlineData("Channel.Game", "Win")] [InlineData("Next", "F9")] [InlineData("Next", "Ctrl+F6")] [InlineData("Nope", "F9")] [InlineData("Key.Mute", "F4")] [InlineData("Next", "Alt+F4")]
    public void Unsafe_or_clashing_keys_are_refused_and_nothing_changes(string id, string key) { var s = new KeyScheme(); var before = s.ToSaved(); Assert.False(s.TrySet(id, key)); Assert.Equal(before, s.ToSaved()); }

    [Fact] public void Delete_never_lands_on_ctrl_alt_delete() { var s = new KeyScheme(); Assert.True(s.TrySet("Key.Mute", "Delete")); Assert.False(s.TrySet("Channel.Media", "Ctrl+Alt")); Assert.Equal(HotkeyTarget.Media, Find(s, "Alt+Delete")!.Targets[0]); }
    [Fact] public void Windows_volume_has_no_shortcut() { var s = new KeyScheme(new Dictionary<string, string> { ["Channel.Master"] = "Ctrl+Alt" }); Assert.Null(Find(s, "Ctrl+Alt+F8")); Assert.False(s.TrySet("Channel.Master", "Ctrl+Alt")); }
    [Fact] public void Changes_survive_a_restart() { var s = new KeyScheme(); s.TrySet("Key.Mute", "Home"); Assert.Equal(s.ToSaved(), new KeyScheme(s.ToSaved()).ToSaved()); }
    [Fact] public void Old_or_damaged_settings_fall_back() { var d = new KeyScheme().ToSaved(); Assert.Equal(d, new KeyScheme(new Dictionary<string, string> { ["Up.Game"] = "Ctrl+F8", ["Key.Up"] = "?", ["Channel.Chat"] = "Win" }).ToSaved()); }
    [Theory] [InlineData("")] [InlineData("Ctrl")] [InlineData("F6")] [InlineData("Shift+A")] [InlineData("Shift+Num8")] public void Parser_refuses(string t) => Assert.Throws<FormatException>(() => Hotkey.Parse(t));
}
