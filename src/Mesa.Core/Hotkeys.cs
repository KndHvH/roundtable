namespace Mesa.Core;

public enum HotkeyAction { Mute, Down, Up, NextOutput, SaveClip }
public enum HotkeyTarget { Game, Chat, Media, Mic }
/// <summary>One command for every channel that shares the holding key.</summary>
public record HotkeyCommand(HotkeyAction Action, params HotkeyTarget[] Targets)
{
    /// <summary>A group is muted together: only when all are muted does the key bring them back.</summary>
    public static bool MuteNext(IEnumerable<bool> muted) => muted.Any(m => !m);
}

/// <summary>Values match the Windows RegisterHotKey flags.</summary>
[Flags] public enum KeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4 }

/// <param name="Key">Windows virtual-key code.</param>
public readonly record struct Hotkey(KeyModifiers Modifiers, int Key)
{
    static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
        { ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24, ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
          ["Num0"] = 0x60, ["Num1"] = 0x61, ["Num2"] = 0x62, ["Num3"] = 0x63, ["Num4"] = 0x64, ["Num5"] = 0x65, ["Num6"] = 0x66, ["Num7"] = 0x67, ["Num8"] = 0x68, ["Num9"] = 0x69,
          ["NumMultiply"] = 0x6A, ["NumAdd"] = 0x6B, ["NumSubtract"] = 0x6D, ["NumDivide"] = 0x6F };

    public static Hotkey Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = KeyModifiers.None;
        foreach (var p in parts[..^1])
            modifiers |= p.ToLowerInvariant() switch { "ctrl" => KeyModifiers.Ctrl, "shift" => KeyModifiers.Shift, "alt" => KeyModifiers.Alt, _ => throw new FormatException($"'{p}'") };
        string k = parts[^1].ToUpperInvariant();
        int key = Named.TryGetValue(k, out int named) ? named
            : k.Length is 2 or 3 && k[0] == 'F' && int.TryParse(k[1..], out int f) && f is >= 1 and <= 24 ? 0x6F + f
            : k.Length == 1 && char.IsAsciiLetterOrDigit(k[0]) ? k[0]
            : throw new FormatException($"'{text}'");
        // Plain keys and Shift plus a letter are ordinary typing.
        if (modifiers == KeyModifiers.None || (modifiers == KeyModifiers.Shift && k.Length == 1)) throw new FormatException($"'{text}'");
        // With Shift held, Windows turns the number pad into arrows, so the shortcut would never fire.
        if (modifiers.HasFlag(KeyModifiers.Shift) && key is >= 0x60 and <= 0x69) throw new FormatException($"'{text}'");
        return new(modifiers, key);
    }

    public override string ToString()
    {
        int key = Key;
        var names = new List<string>();
        foreach (var m in new[] { KeyModifiers.Ctrl, KeyModifiers.Alt, KeyModifiers.Shift }) if (Modifiers.HasFlag(m)) names.Add(m.ToString());
        names.Add(key is >= 0x70 and <= 0x87 ? $"F{key - 0x6F}" : Named.FirstOrDefault(n => n.Value == key).Key ?? ((char)key).ToString());
        return string.Join('+', names);
    }
}

/// <summary>One holding key per channel, which channels may share, and three commands shared by all of them.</summary>
public sealed class KeyScheme
{
    static readonly HotkeyTarget[] Channels = [HotkeyTarget.Game, HotkeyTarget.Chat, HotkeyTarget.Media, HotkeyTarget.Mic];
    static readonly HotkeyAction[] Commands = [HotkeyAction.Mute, HotkeyAction.Down, HotkeyAction.Up];
    /// <summary>The microphone is only on or off.</summary>
    static bool Has(HotkeyTarget target, HotkeyAction action) => target != HotkeyTarget.Mic || action == HotkeyAction.Mute;
    readonly Dictionary<string, string> keys = new()
    {
        ["Channel.Game"] = "Ctrl", ["Channel.Chat"] = "Shift", ["Channel.Media"] = "Alt", ["Channel.Mic"] = "Ctrl+Shift",
        ["Key.Mute"] = "F6", ["Key.Down"] = "F7", ["Key.Up"] = "F8", ["Next"] = "Alt+Right", ["Clip"] = "Alt+S"
    };
    public static readonly string[] HoldingKeys = ["Ctrl", "Shift", "Alt", "Ctrl+Shift", "Ctrl+Alt", "Alt+Shift", "Ctrl+Alt+Shift"];

    public KeyScheme() { }
    public KeyScheme(IReadOnlyDictionary<string, string> saved)
    {
        foreach (var (id, text) in saved) if (keys.ContainsKey(id) && Allowed(id, text)) keys[id] = text;
        // A damaged file could give two commands the same key.
        if (Build() is null) { var fresh = new KeyScheme(); foreach (var (id, text) in fresh.keys) keys[id] = text; }
    }

    public Dictionary<string, string> ToSaved() => new(keys);
    public IReadOnlyDictionary<Hotkey, HotkeyCommand> Map => Build()!;

    /// <summary>Changes one key. Channels may share a key. Two commands cannot, so they trade places.</summary>
    public bool TrySet(string id, string text)
    {
        if (!keys.TryGetValue(id, out var old) || !Allowed(id, text)) return false;
        var other = id.StartsWith("Key.") ? keys.FirstOrDefault(k => k.Key != id && k.Key.StartsWith("Key.") && k.Value == text).Key : null;
        keys[id] = text;
        if (other is not null) keys[other] = old;
        if (Build() is not null) return true;
        keys[id] = old;
        if (other is not null) keys[other] = text;
        return false;
    }

    /// <summary>Combinations that Windows itself needs.</summary>
    static readonly Hotkey[] Reserved = [Hotkey.Parse("Ctrl+Alt+Delete"), Hotkey.Parse("Alt+F4"), Hotkey.Parse("Ctrl+Alt+F4")];

    static bool Allowed(string id, string text)
    {
        if (id.StartsWith("Channel.")) return HoldingKeys.Contains(text);
        try
        {
            if (id is "Next" or "Clip") return Hotkey.Parse(text).ToString() == text;
            // Must be safe together with every holding key, so nothing that types text.
            return text.Length > 1 && Hotkey.Parse("Shift+" + text).ToString() == "Shift+" + text;
        }
        catch (FormatException) { return false; }
    }

    Dictionary<Hotkey, HotkeyCommand>? Build()
    {
        var map = new Dictionary<Hotkey, HotkeyCommand>();
        foreach (var group in Channels.GroupBy(c => keys["Channel." + c]))
            foreach (var a in Commands)
            {
                HotkeyTarget[] targets = [.. group.Where(c => Has(c, a))];
                if (targets.Length > 0 && !map.TryAdd(Hotkey.Parse($"{group.Key}+{keys["Key." + a]}"), new(a, targets))) return null;
            }
        if (Reserved.Any(r => map.ContainsKey(r) || Hotkey.Parse(keys["Next"]) == r || Hotkey.Parse(keys["Clip"]) == r)) return null;
        return map.TryAdd(Hotkey.Parse(keys["Next"]), new(HotkeyAction.NextOutput)) && map.TryAdd(Hotkey.Parse(keys["Clip"]), new(HotkeyAction.SaveClip)) ? map : null;
    }
}
