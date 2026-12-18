namespace Mesa.Core;

public enum HotkeyAction { Mute, Down, Up, NextOutput, ToggleNoise }
public enum HotkeyTarget { None, Game, Chat, Media, Mic, Master }
public record struct HotkeyCommand(HotkeyAction Action, HotkeyTarget Target)
{
    public string Id => $"{Action}.{Target}";
    public static HotkeyCommand? FromId(string? id) => Hotkeys.Default.Values.Where(c => c.Id == id).Select(c => (HotkeyCommand?)c).FirstOrDefault();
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

public sealed class Hotkeys
{
    public static IReadOnlyDictionary<Hotkey, HotkeyCommand> Default { get; } = Build();
    readonly Dictionary<Hotkey, HotkeyCommand> map;
    public Hotkeys() => map = new(Default);

    /// <summary>Applies saved keys over the defaults. Empty text means the command has no key.</summary>
    public Hotkeys(IReadOnlyDictionary<string, string> saved)
    {
        map = Default.Where(p => !saved.ContainsKey(p.Value.Id)).ToDictionary(p => p.Key, p => p.Value);
        foreach (var (id, text) in saved)
            if (HotkeyCommand.FromId(id) is { } command && text != "")
                try { map.TryAdd(Hotkey.Parse(text), command); } catch (FormatException) { }
    }

    /// <summary>Every command and its key, ready to save or show.</summary>
    public Dictionary<string, string> ToSaved() => Default.Values.ToDictionary(c => c.Id, c => map.Where(p => p.Value == c).Select(p => p.Key.ToString()).FirstOrDefault(""));
    public void Remove(HotkeyCommand command) { foreach (var k in map.Where(p => p.Value == command).Select(p => p.Key).ToList()) map.Remove(k); }
    public IReadOnlyDictionary<Hotkey, HotkeyCommand> Map => map;

    static Dictionary<Hotkey, HotkeyCommand> Build()
    {
        var m = new Dictionary<Hotkey, HotkeyCommand>();
        foreach (var (target, modifiers) in new[] { (HotkeyTarget.Game, "Ctrl"), (HotkeyTarget.Chat, "Shift"), (HotkeyTarget.Media, "Alt"), (HotkeyTarget.Mic, "Ctrl+Shift"), (HotkeyTarget.Master, "Ctrl+Alt") })
            foreach (var (action, key) in new[] { (HotkeyAction.Mute, "F6"), (HotkeyAction.Down, "F7"), (HotkeyAction.Up, "F8") })
                m[Hotkey.Parse($"{modifiers}+{key}")] = new(action, target);
        m[Hotkey.Parse("Alt+Right")] = new(HotkeyAction.NextOutput, HotkeyTarget.None);
        foreach (var (target, modifier) in new[] { (HotkeyTarget.Game, "Ctrl"), (HotkeyTarget.Chat, "Shift"), (HotkeyTarget.Media, "Alt") })
            m[Hotkey.Parse(modifier + "+F9")] = new(HotkeyAction.ToggleNoise, target);
        return m;
    }

    /// <summary>Gives a command a new key. Returns false when another command already uses it.</summary>
    public bool TryChange(HotkeyCommand command, Hotkey key)
    {
        if (map.TryGetValue(key, out var owner)) return owner == command;
        Remove(command);
        map[key] = command;
        return true;
    }
}
