using Mesa.Core;
namespace Mesa.Tests;

public class ThemeTests
{
    static double Light(string hex) { double L(int at) { double v = Convert.ToInt32(hex.Substring(at, 2), 16) / 255.0; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); } return .2126 * L(1) + .7152 * L(3) + .0722 * L(5); }
    static double Contrast(string a, string b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

    [Fact] public void Everything_can_be_read_in_every_theme() => Assert.All(Themes.All, t =>
    {
        foreach (var back in new[] { t.Room, t.Felt }) Assert.True(Contrast(t.Text, back) >= 4.5, t.Name);
        foreach (var c in new[] { t.Soft, t.Accent, t.Game, t.Chat, t.Media }) Assert.True(Contrast(c, t.Room) >= 4.5, $"{t.Name} {c} {Contrast(c, t.Room):F1}");
        Assert.True(Contrast(t.Soft, t.Felt) >= 4.5, $"{t.Name} soft on felt {Contrast(t.Soft, t.Felt):F1}");
    });
    [Fact] public void The_choice_is_kept_and_a_bad_file_is_ignored()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        Assert.Equal("Plum", Themes.Load(file).Name);
        try { Themes.Save(Themes.All[2], file); Assert.Equal("Daylight", Themes.Load(file).Name); File.WriteAllText(file, "?"); Assert.Equal("Plum", Themes.Load(file).Name); } finally { File.Delete(file); }
    }
}
