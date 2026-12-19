namespace Mesa.Core;

/// <param name="Room">Behind everything, and the ink on bright surfaces.</param>
/// <param name="Text">Ink on the room, and the bright surfaces themselves.</param>
/// <param name="Accent">Microphone and cut handles.</param>
public record Theme(string Name, string Room, string Felt, string Felt2, string Edge, string Text, string Soft, string Accent, string Game, string Chat, string Media);

public static class Themes
{
    public static readonly IReadOnlyList<Theme> All =
    [
        new("Plum", "#2a0b24", "#4a1640", "#5b2150", "#7d3a6e", "#fdeef7", "#d3a9c6", "#ff9fc6", "#ff8438", "#a8dcff", "#ffd447"),
        new("Forest", "#0d2b27", "#194540", "#23564f", "#3f8074", "#f0f8ee", "#a6ccbf", "#ffb59a", "#ff7d63", "#93d6ff", "#f2d45c"),
        new("Daylight", "#edf1fa", "#d3dcf1", "#c0cce9", "#8798c8", "#1b2350", "#505a88", "#b32d66", "#bd4310", "#1463b0", "#856000"),
    ];
    static string DefaultFile { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mesa", "theme.txt");

    /// <summary>The chosen theme, or the first one when nothing valid was chosen.</summary>
    public static Theme Load(string? file = null)
    {
        string name = "";
        try { name = File.ReadAllText(file ?? DefaultFile).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return All.FirstOrDefault(t => t.Name == name) ?? All[0];
    }
    public static void Save(Theme theme, string? file = null)
    {
        file ??= DefaultFile;
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, theme.Name); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
