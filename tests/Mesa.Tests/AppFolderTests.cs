using Mesa.Core;
namespace Mesa.Tests;

public sealed class AppFolderTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("roundtable-test").FullName;
    string Old => Path.Combine(root, "old");
    string Now => Path.Combine(root, "now");
    public void Dispose() => Directory.Delete(root, true);
    void Write(string folder, string name, string text) { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, name), text); }

    [Fact] public void Settings_come_over_and_the_old_ones_stay()
    {
        Write(Old, "state.json", "s"); Write(Old, "theme.txt", "Forest"); Write(Old, "mesa.log", "log");
        AppFolder.BringOver(Old, Now);
        Assert.Equal("s", File.ReadAllText(Path.Combine(Now, "state.json")));
        Assert.Equal("Forest", File.ReadAllText(Path.Combine(Now, "theme.txt")));
        Assert.False(File.Exists(Path.Combine(Now, "mesa.log")));
        Assert.True(File.Exists(Path.Combine(Old, "state.json")));
    }

    [Fact] public void Newer_settings_are_never_replaced()
    {
        Write(Old, "state.json", "old"); Write(Now, "state.json", "new");
        AppFolder.BringOver(Old, Now);
        Assert.Equal("new", File.ReadAllText(Path.Combine(Now, "state.json")));
    }

    [Fact] public void Nothing_to_bring_makes_no_folder() { AppFolder.BringOver(Old, Now); Assert.False(Directory.Exists(Now)); }
}
