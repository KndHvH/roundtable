using Mesa.Core.Clips;
namespace Mesa.Tests;

public sealed class FavoriteClipTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("mesa-test").FullName;
    string Saved => Path.Combine(dir, "new", "favorites.txt");
    public void Dispose() => Directory.Delete(dir, true);
    static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0);
    static ClipFile Clip(string name, double hours, bool star = false) => new(name, Now.AddHours(-hours), 500_000_000, star);

    [Fact] public void Stars_are_kept_after_closing_and_can_be_taken_back()
    {
        var f = new FavoriteClips(Saved); Assert.False(f.Has(@"C:\clips\a.mp4"));
        Assert.True(f.Set(@"C:\clips\a.mp4", true)); Assert.True(f.Set(@"C:\clips\jogo ção.mp4", true));
        var again = new FavoriteClips(Saved); Assert.True(again.Has(@"D:\moved\A.mp4")); Assert.True(again.Has("jogo ção.mp4")); Assert.False(again.Has("b.mp4"));
        again.Set("a.mp4", false); Assert.False(new FavoriteClips(Saved).Has("a.mp4")); Assert.True(new FavoriteClips(Saved).Has("jogo ção.mp4"));
    }
    [Fact] public void A_star_that_cannot_be_saved_is_not_shown()
    {
        Directory.CreateDirectory(Saved); // a folder where the file should be
        var f = new FavoriteClips(Saved); Assert.False(f.Set("a.mp4", true)); Assert.False(f.Has("a.mp4"));
    }
    [Fact] public void Favorites_come_first_and_are_in_no_other_folder()
    {
        var top = ClipFolders.Arrange([Clip("old", 24 * 400, true), Clip("new", .2, true), Clip("loose", .3), Clip("today", 5), Clip("yesterday", 24), Clip("kept", 25, true)], Now);
        Assert.Equal(["Favorites", "Today", "Yesterday"], top.Folders.Select(f => f.Name));
        Assert.Equal(["new", "kept", "old"], top.Folders[0].All.Select(c => c.Path)); Assert.Equal(ClipFolders.Favorites, top.Folders[0].Key);
        Assert.Equal(["loose"], top.Files.Select(c => c.Path)); Assert.Equal(["yesterday"], top.Folders[2].All.Select(c => c.Path));
    }
    [Fact] public void Without_stars_there_is_no_folder_for_them() => Assert.Equal(["Today"], ClipFolders.Arrange([Clip("today", 5)], Now).Folders.Select(f => f.Name));
}
