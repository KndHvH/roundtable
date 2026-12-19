using Mesa.Core.Clips;
namespace Mesa.Tests;

public class ClipFolderTests
{
    static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0); // a Saturday
    static ClipFile Clip(string when, long bytes = 500_000_000) => new(when, DateTime.Parse(when, System.Globalization.CultureInfo.InvariantCulture), bytes);
    static string Where(string when, DateTime? now = null)
    {
        var names = new List<string>();
        for (var f = ClipFolders.Arrange([Clip(when)], now ?? Now); f.Folders.Count > 0;) { f = f.Folders[0]; names.Add(f.Name); }
        return string.Join(" > ", names);
    }

    [Theory]
    [InlineData("2026-12-19 14:01", "")]
    [InlineData("2026-12-19 14:00", "Today")]
    [InlineData("2026-12-18 23:59", "Yesterday")]
    [InlineData("2026-12-13 12:00", "Sun, Dec 13")]
    [InlineData("2026-12-12 12:00", "Dec 7 – 13 > Sat, Dec 12")]
    [InlineData("2026-12-01 12:00", "Nov 30 – Dec 6 > Tue, Dec 1")]
    [InlineData("2026-11-20 12:00", "Nov 16 – 22 > Fri, Nov 20")]
    [InlineData("2026-11-19 12:00", "November > Nov 16 – 22 > Thu, Nov 19")]
    [InlineData("2026-10-01 12:00", "October > Oct 1 – 4 > Thu, Oct 1")]
    [InlineData("2025-12-20 12:00", "December 2025 > Dec 15 – 21 > Sat, Dec 20")]
    [InlineData("2025-12-19 12:00", "2025 > December > Dec 15 – 21 > Fri, Dec 19")]
    public void A_clip_moves_to_larger_folders_as_it_ages(string when, string folders) => Assert.Equal(folders, Where(when));

    [Fact] public void A_clip_from_before_midnight_stays_loose_for_its_hour()
    {
        Assert.Equal("", Where("2026-12-18 23:40", new(2026, 12, 19, 0, 20, 0)));
        Assert.Equal("Yesterday", Where("2026-12-18 23:40", new(2026, 12, 19, 0, 40, 0)));
    }

    [Fact] public void Newest_comes_first_and_every_folder_adds_up_what_is_inside()
    {
        var top = ClipFolders.Arrange([Clip("2025-03-04 10:00"), Clip("2025-07-01 10:00"), Clip("2025-07-02 10:00"), Clip("2026-12-19 10:00"), Clip("2026-12-19 14:30"), Clip("2026-12-19 14:50"), Clip("2026-12-18 10:00", 20_000_000)], Now);
        Assert.Equal(["2026-12-19 14:50", "2026-12-19 14:30"], top.Files.Select(f => f.Path));
        Assert.Equal(["Today 0.5 GB", "Yesterday 0.02 GB", "2025 1.5 GB"], top.Folders.Select(f => $"{f.Name} {f.Size}"));
        Assert.Equal(["July 1.0 GB", "March 0.5 GB"], top.Folders[2].Folders.Select(f => $"{f.Name} {f.Size}"));
        Assert.Equal(["Wed, Jul 2", "Tue, Jul 1"], top.Folders[2].Folders[0].Folders[0].Folders.Select(f => f.Name));
    }

    [Fact] public void A_folder_knows_every_clip_inside_and_no_other()
    {
        var top = ClipFolders.Arrange([Clip("2025-03-04 10:00"), Clip("2025-07-01 10:00"), Clip("2026-12-18 10:00"), Clip("2026-12-19 14:30")], Now);
        Assert.Equal(["2025-07-01 10:00", "2025-03-04 10:00"], top.Folders[1].All.Select(f => f.Path));
        Assert.Equal(4, top.All.Count());
    }

    [Fact] public void Today_keeps_its_key_when_it_becomes_yesterday() =>
        Assert.Equal(ClipFolders.Arrange([Clip("2026-12-19 10:00")], Now).Folders[0].Key, ClipFolders.Arrange([Clip("2026-12-19 10:00")], Now.AddDays(1)).Folders[0].Key);
}
