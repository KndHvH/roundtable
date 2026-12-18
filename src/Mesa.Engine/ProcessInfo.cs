using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Asks Windows about one process at a time, which is far cheaper than listing them all.</summary>
static unsafe partial class ProcessInfo
{
    const uint QueryLimited = 0x1000, StillActive = 259;
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint h);
    [LibraryImport("kernel32.dll")] private static partial int GetExitCodeProcess(nint h, out uint code);
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")] private static partial int QueryFullProcessImageName(nint h, int flags, char* name, ref int size);

    public static string? PathOf(uint pid)
    {
        nint h = OpenProcess(QueryLimited, 0, pid);
        if (h == 0) return null;
        try
        {
            if (GetExitCodeProcess(h, out uint code) == 0 || code != StillActive) return null;
            char* buffer = stackalloc char[1024];
            int size = 1024;
            return QueryFullProcessImageName(h, 0, buffer, ref size) != 0 ? new string(buffer, 0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    public static uint OldestNamed(string name)
    {
        uint best = 0;
        var oldest = DateTime.MaxValue;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                try { if (p.StartTime < oldest) { oldest = p.StartTime; best = (uint)p.Id; } }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return best;
    }
}
