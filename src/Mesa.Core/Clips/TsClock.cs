namespace Mesa.Core.Clips;

/// <summary>Reads when a recorded piece starts, from its first picture.</summary>
public static class TsClock
{
    // The recorder's file format starts counting here instead of at zero.
    const double Offset = 1.4;

    /// <summary>Seconds on the recording clock, or null when nothing was written yet.</summary>
    public static double? Start(ReadOnlySpan<byte> file)
    {
        for (int at = 0; at + 188 <= file.Length; at += 188)
        {
            var p = file.Slice(at, 188);
            if (p[0] != 0x47) return null;
            if ((p[1] & 0x40) == 0 || (p[3] & 0x10) == 0) continue;
            int i = 4 + ((p[3] & 0x20) != 0 ? 1 + p[4] : 0);
            if (i + 14 > 188 || p[i] != 0 || p[i + 1] != 0 || p[i + 2] != 1 || (p[i + 3] & 0xF0) != 0xE0 || (p[i + 7] & 0x80) == 0) continue;
            var t = p.Slice(i + 9, 5);
            long ticks = ((long)(t[0] >> 1 & 7) << 30) | ((long)t[1] << 22) | ((long)(t[2] >> 1) << 15) | ((long)t[3] << 7) | (long)(t[4] >> 1);
            return ticks / 90000.0 - Offset;
        }
        return null;
    }
}

public record Piece(string Path, double Start);
public static class ReplayPicker
{
    /// <summary>The pieces, in order, that cover the last <paramref name="seconds"/> before <paramref name="now"/>.</summary>
    public static IReadOnlyList<Piece> Last(IEnumerable<Piece> pieces, double now, double seconds)
    {
        var list = pieces.Where(p => p.Start <= now).OrderBy(p => p.Start).ToList();
        int first = list.FindLastIndex(p => p.Start <= now - seconds);
        return first <= 0 ? list : list[first..];
    }
}
