using System.Globalization;
namespace Mesa.Core.Clips;

/// <param name="Megabytes">Zero keeps the original picture.</param>
/// <param name="Channels">Which of the clip's sound tracks are heard: game, chat, media, microphone.</param>
/// <param name="Video">Without it the result is an MP3 with only the sound.</param>
/// <param name="Gains">How much louder or quieter each sound track gets. Null leaves them as they are.</param>
/// <param name="Cleaned">Files with the whole track without noise, as 16 bit stereo at 48 kHz, that take the place of the clip's own.</param>
public record ExportJob(string Input, string Output, double From, double To, bool[] Channels, int Megabytes, bool Video = true, float[]? Gains = null, string?[]? Cleaned = null);
public record ExportSize(int VideoBits, int AudioBits, int Height, int Fps);

public static class ExportPlan
{
    static readonly (int Height, int Fps)[] Steps = [(1440, 60), (1080, 60), (720, 60), (720, 30), (540, 30), (480, 30), (360, 30)];

    /// <summary>Splits the size over the length, and picks the largest picture that still looks clean at that rate.</summary>
    public static ExportSize Fit(int megabytes, double seconds, int sourceHeight, double margin = .95)
    {
        double total = megabytes * 8_000_000.0 * margin / Math.Max(seconds, .5);
        int audio = total > 1_500_000 ? 160_000 : total > 600_000 ? 96_000 : 64_000;
        int video = (int)Math.Clamp(total - audio, 60_000, 40_000_000);
        var pick = Steps.FirstOrDefault(s => s.Height <= sourceHeight && video >= s.Height * (s.Height * 16 / 9) * (double)s.Fps * .045, Steps[^1]);
        return new(video, audio, Math.Min(pick.Height, sourceHeight), pick.Fps);
    }

    /// <summary>Arguments for each pass, in order.</summary>
    public static IReadOnlyList<string[]> Arguments(ExportJob job, ExportSize? size, string passLog)
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        string[] input = ["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-progress", "pipe:1", "-ss", N(job.From), "-t", N(job.To - job.From), "-i", job.Input];
        var source = new Dictionary<int, string>();
        for (int i = 0, n = 1; i < job.Channels.Length; i++)
        {
            source[i] = $"0:a:{i}";
            if (!job.Channels[i] || job.Cleaned is not { } c || i >= c.Length || c[i] is not { } file) continue;
            input = [.. input, "-ss", N(job.From), "-t", N(job.To - job.From), "-f", "s16le", "-ar", "48000", "-ac", "2", "-i", file];
            source[i] = $"{n++}:a:0";
        }
        var heard = Enumerable.Range(0, job.Channels.Length).Where(i => job.Channels[i]).ToList();
        bool Changed(int i) => job.Gains is { } g && i < g.Length && g[i] != 1;
        string Name(int i) => Changed(i) ? $"[v{i}]" : $"[{source[i]}]";
        string volumes = string.Concat(heard.Where(Changed).Select(i => $"[{source[i]}]volume={N(job.Gains![i])}[v{i}];"));
        const string Limit = "alimiter=limit=0.97:level=0[mix]";
        string[] sound = heard.Count switch
        {
            0 => ["-an"],
            1 when volumes == "" => ["-map", source[heard[0]]],
            1 => ["-filter_complex", volumes + Name(heard[0]) + Limit, "-map", "[mix]"],
            // Plain sum, as it was heard, with a limiter against clipping.
            _ => ["-filter_complex", volumes + string.Concat(heard.Select(Name)) + $"amix=inputs={heard.Count}:normalize=0," + Limit, "-map", "[mix]"],
        };
        if (!job.Video) return [[.. input, .. sound, "-vn", "-c:a", "libmp3lame", "-b:a", "192k", "-f", "mp3", job.Output]];
        if (heard.Count > 0) sound = [.. sound, "-c:a", "aac", "-b:a", (size?.AudioBits ?? 192_000).ToString()];
        if (size is null) return [[.. input, "-map", "0:v:0", .. sound, "-c:v", "copy", "-movflags", "+faststart", job.Output]];
        string[] picture = ["-map", "0:v:0", "-vf", $"scale=-2:{size.Height},fps={size.Fps}", "-c:v", "libx264", "-preset", "medium", "-pix_fmt", "yuv420p", "-b:v", size.VideoBits.ToString(), "-passlogfile", passLog];
        return [[.. input, .. picture, "-pass", "1", "-an", "-f", "null", "-"], [.. input, .. picture, "-pass", "2", .. sound, "-movflags", "+faststart", job.Output]];
    }
}
