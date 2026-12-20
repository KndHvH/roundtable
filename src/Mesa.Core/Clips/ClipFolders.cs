using System.Globalization;
namespace Mesa.Core.Clips;

public record ClipFile(string Path, DateTime When, long Bytes, bool Favorite = false);

/// <summary>A folder of the clip list. It only exists on screen; the files stay where they are.</summary>
/// <param name="Key">Stays the same while the folder exists, so an open one can stay open.</param>
public record ClipFolder(string Key, string Name, IReadOnlyList<ClipFolder> Folders, IReadOnlyList<ClipFile> Files)
{
    /// <summary>Every clip inside, at any depth.</summary>
    public IEnumerable<ClipFile> All => Files.Concat(Folders.SelectMany(f => f.All));
    public long Bytes => Folders.Sum(f => f.Bytes) + Files.Sum(f => f.Bytes);
    public string Size => (Bytes / 1e9).ToString(Bytes < 100_000_000 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + " GB";
}

/// <summary>Sorts clips by age: loose for an hour, then by day, after a week by week, after a month by month, after a year by year. Favorites stay together at the top, whatever their age.</summary>
public static class ClipFolders
{
    /// <summary>Key of the folder with the favorites.</summary>
    public const string Favorites = "/favorites";
    static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    /// <returns>The top of the list: the loose clips and the folders, newest first.</returns>
    public static ClipFolder Arrange(IEnumerable<ClipFile> clips, DateTime now)
    {
        var all = clips.OrderByDescending(c => c.When).ToLookup(c => c.Favorite);
        var top = Build("", "", all[false].Select(c => (c, PathOf(c.When, now))), 0);
        return all[true].Any() ? top with { Folders = [new(Favorites, "Favorites", [], [.. all[true]]), .. top.Folders] } : top;
    }

    static ClipFolder Build(string key, string name, IEnumerable<(ClipFile Clip, (string Key, string Name)[] Path)> clips, int depth)
    {
        var all = clips.ToList();
        return new(key, name,
            [.. all.Where(c => c.Path.Length > depth).GroupBy(c => c.Path[depth]).Select(g => Build($"{key}/{g.Key.Key}", g.Key.Name, g, depth + 1))],
            [.. all.Where(c => c.Path.Length == depth).Select(c => c.Clip)]);
    }

    static (string Key, string Name)[] PathOf(DateTime when, DateTime now)
    {
        if (now - when < TimeSpan.FromHours(1)) return [];
        DateTime date = when.Date, today = now.Date;
        int age = (today - date).Days;
        var day = ($"{date:yyyy-MM-dd}", age <= 0 ? "Today" : age == 1 ? "Yesterday" : date.ToString("ddd, MMM d", English));
        if (age < 7) return [day];

        DateTime first = date.AddDays(-(((int)date.DayOfWeek + 6) % 7)), last = first.AddDays(6);
        bool inMonth = date <= today.AddMonths(-1), inYear = date <= today.AddYears(-1);
        if (inMonth)
        {
            // Inside a month, a week only shows the days that belong to it.
            DateTime start = new(date.Year, date.Month, 1), end = start.AddMonths(1).AddDays(-1);
            if (first < start) first = start;
            if (last > end) last = end;
        }
        string range = first.ToString("MMM d", English) + (first == last ? "" : " – " + last.ToString(first.Month == last.Month ? "%d" : "MMM d", English));
        var week = ($"week {first:yyyy-MM-dd}", range);
        if (!inMonth) return [week, day];
        var month = ($"{date:yyyy-MM}", date.ToString(inYear || date.Year == today.Year ? "MMMM" : "MMMM yyyy", English));
        return inYear ? [($"{date:yyyy}", $"{date:yyyy}"), month, week, day] : [month, week, day];
    }
}
