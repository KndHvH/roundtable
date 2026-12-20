namespace Mesa.Core;

public static class ProcessFamily
{
    /// <summary>Climbs from a process to the topmost ancestor of the same program. Capturing that one catches every helper process.</summary>
    /// <param name="all">Process id to its parent id and program file name.</param>
    public static uint Root(uint pid, IReadOnlyDictionary<uint, (uint Parent, string Name)> all)
    {
        if (!all.TryGetValue(pid, out var self)) return 0;
        var seen = new HashSet<uint> { pid };
        // Windows reuses ids, so a chain of parents can loop.
        while (all.TryGetValue(pid, out var p) && all.TryGetValue(p.Parent, out var up) && string.Equals(up.Name, self.Name, StringComparison.OrdinalIgnoreCase) && seen.Add(p.Parent)) pid = p.Parent;
        return pid;
    }

    /// <summary>True when a process was opened by another one, directly or through others. Capturing that one catches this one too.</summary>
    public static bool IsInside(uint pid, uint outer, IReadOnlyDictionary<uint, (uint Parent, string Name)> all)
    {
        var seen = new HashSet<uint>();
        while (seen.Add(pid) && all.TryGetValue(pid, out var p)) { if (p.Parent == outer) return pid != outer; pid = p.Parent; }
        return false;
    }
}
