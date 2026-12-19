namespace Mesa.Core;

/// <summary>Where settings live, and how they come from the folder used while the app was called Mesa.</summary>
public static class AppFolder
{
    static string Named(string name) => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
    public static string Path { get; } = Named("Roundtable");
    public static string Legacy { get; } = Named("Mesa");

    /// <summary>Copies settings that are not there yet. The old ones stay as they were.</summary>
    public static void BringOver(string from, string to)
    {
        foreach (var name in new[] { "state.json", "theme.txt" })
        {
            string old = System.IO.Path.Combine(from, name), now = System.IO.Path.Combine(to, name);
            if (!File.Exists(old) || File.Exists(now)) continue;
            Directory.CreateDirectory(to);
            File.Copy(old, now);
        }
    }
}
