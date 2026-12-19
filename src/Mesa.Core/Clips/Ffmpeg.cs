using System.Diagnostics;
namespace Mesa.Core.Clips;

/// <summary>The video program used for recording and exporting. It always runs as a separate process.</summary>
public static class Ffmpeg
{
    public static string Folder { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Mesa");
    public static string? Path { get; } = new[] { AppContext.BaseDirectory }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        .Select(d => { try { return System.IO.Path.Combine(d.Trim('"'), "ffmpeg.exe"); } catch (ArgumentException) { return ""; } }).FirstOrDefault(File.Exists);

    public static Process Start(IEnumerable<string> arguments, bool readOutput = false)
    {
        var info = new ProcessStartInfo(Path ?? throw new FileNotFoundException("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = readOutput, RedirectStandardInput = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        return Process.Start(info)!;
    }
}
