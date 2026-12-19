using Mesa.Core.Clips;
using System.Diagnostics;
using System.Globalization;
using System.IO;
namespace Mesa.App;

static class Exporter
{
    public static string Folder => Path.Combine(Ffmpeg.Folder, "Exported");
    public static string NameFor(string clip, int megabytes, bool video = true)
    {
        string ending = video ? ".mp4" : ".mp3";
        string name = Path.Combine(Folder, Path.GetFileNameWithoutExtension(clip) + (!video ? "" : megabytes == 0 ? " original" : $" {megabytes} MB"));
        string file = name + ending;
        for (int i = 2; File.Exists(file); i++) file = $"{name} ({i}){ending}";
        return file;
    }

    /// <summary>Runs every pass. Tries again with less when a file comes out above the size asked for.</summary>
    /// <param name="progress">From 0 to 1.</param>
    public static void Run(ExportJob job, int sourceHeight, Action<double> progress, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(job.Output)!);
        string log = Path.Combine(Path.GetTempPath(), "mesa-" + Guid.NewGuid().ToString("N")), part = job.Output + ".part" + Path.GetExtension(job.Output);
        double length = job.To - job.From, margin = .95;
        try
        {
            while (true)
            {
                var size = job.Megabytes == 0 ? null : ExportPlan.Fit(job.Megabytes, length, sourceHeight, margin);
                var passes = ExportPlan.Arguments(job with { Output = part }, size, log);
                for (int i = 0; i < passes.Count; i++)
                {
                    using var p = Ffmpeg.Start(passes[i], true);
                    using var stop = cancel.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } });
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { }
                    var errors = p.StandardError.ReadToEndAsync();
                    while (p.StandardOutput.ReadLine() is { } line)
                        if (line.StartsWith("out_time_us=") && double.TryParse(line[12..], CultureInfo.InvariantCulture, out double us)) progress(Math.Clamp((i + us / 1e6 / length) / passes.Count, 0, 1));
                    p.WaitForExit();
                    cancel.ThrowIfCancellationRequested();
                    if (p.ExitCode != 0) throw new IOException(errors.Result.Trim());
                }
                if (size is null || new FileInfo(part).Length <= job.Megabytes * 1_000_000L) break;
                if ((margin -= .08) < .6) throw new IOException("It does not fit in that size");
            }
            File.Move(part, job.Output);
        }
        finally { foreach (var f in new[] { part, log + "-0.log", log + "-0.log.mbtree" }) if (File.Exists(f)) File.Delete(f); }
    }
}
