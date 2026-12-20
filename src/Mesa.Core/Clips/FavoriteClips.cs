namespace Mesa.Core.Clips;

/// <summary>Remembers the clips with a star, by file name, so they keep it when the folder moves or a clip returns from the recycle bin.</summary>
public sealed class FavoriteClips(string? file = null)
{
    readonly string file = file ?? System.IO.Path.Combine(AppFolder.Path, "favorites.txt");
    HashSet<string>? names;
    HashSet<string> Names => names ??= Read();
    HashSet<string> Read() => new(File.Exists(file) ? File.ReadAllLines(file).Where(l => l != "") : [], StringComparer.OrdinalIgnoreCase);
    static string NameOf(string clip) => System.IO.Path.GetFileName(clip);

    public bool Has(string clip) { try { return Names.Contains(NameOf(clip)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }

    /// <summary>Gives or takes the star. Nothing changes when it cannot be saved.</summary>
    /// <returns>False when it could not be saved.</returns>
    public bool Set(string clip, bool star)
    {
        try
        {
            var next = new HashSet<string>(Names, StringComparer.OrdinalIgnoreCase);
            if (star) next.Add(NameOf(clip)); else next.Remove(NameOf(clip));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file))!);
            // Written aside first, so a crash midway cannot lose the others.
            File.WriteAllLines(file + ".tmp", next);
            File.Move(file + ".tmp", file, true);
            names = next;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
