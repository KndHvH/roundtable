using System.Diagnostics;
namespace Mesa.Core.Clips;

/// <summary>The video program used for recording and exporting. It always runs as a separate process.</summary>
public static class Ffmpeg
{
    public static string Folder { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Roundtable");
    /// <summary>Clips saved while the app was called Mesa stay where they are.</summary>
    static string LegacyFolder { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Mesa");
    /// <summary>Every saved clip.</summary>
    public static IEnumerable<FileInfo> Clips() => new[] { Folder, LegacyFolder }.Where(Directory.Exists).SelectMany(f => new DirectoryInfo(f).GetFiles("*.mp4"));
    public static string? Path { get; } = new[] { AppContext.BaseDirectory }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        .Select(d => { try { return System.IO.Path.Combine(d.Trim('"'), "ffmpeg.exe"); } catch (ArgumentException) { return ""; } }).FirstOrDefault(File.Exists);

    /// <summary>How many sound tracks a clip has. Older clips have no microphone.</summary>
    public static int SoundTracks(string clip)
    {
        using var p = Start(["-hide_banner", "-nostdin", "-i", clip]);
        string about = p.StandardError.ReadToEnd();
        p.WaitForExit();
        return about.Split('\n').Count(l => l.Contains("Stream #") && l.Contains("Audio:"));
    }

    public static Process Start(IEnumerable<string> arguments, bool readOutput = false)
    {
        var info = new ProcessStartInfo(Path ?? throw new FileNotFoundException("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = readOutput, RedirectStandardInput = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        return Process.Start(info)!;
    }
}
