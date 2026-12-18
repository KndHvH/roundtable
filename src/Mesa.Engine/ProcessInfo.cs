using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Asks Windows about one process at a time, which is far cheaper than listing them all.</summary>
static unsafe partial class ProcessInfo
{
    const uint QueryLimited = 0x1000, StillActive = 259;
    const int AccessDenied = 5;
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint h);
    [LibraryImport("kernel32.dll")] private static partial int GetExitCodeProcess(nint h, out uint code);
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")] private static partial int QueryFullProcessImageName(nint h, int flags, char* name, ref int size);

    [LibraryImport("kernel32.dll")] private static partial nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")] private static partial int Process32First(nint h, Entry* e);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")] private static partial int Process32Next(nint h, Entry* e);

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

    /// <summary>True for a running process that refuses questions, as the main Firefox process may.</summary>
    public static bool IsHidden(uint pid)
    {
        nint h = OpenProcess(QueryLimited, 0, pid);
        if (h != 0) { CloseHandle(h); return false; }
        return Marshal.GetLastPInvokeError() == AccessDenied;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Entry { public uint Size, Usage, Pid; public nint Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags; public fixed char Name[260]; }

    /// <summary>Every process with its parent and file name. Works for hidden ones too, but costs about 13 ms.</summary>
    public static Dictionary<uint, (uint Parent, string Name)> All()
    {
        var all = new Dictionary<uint, (uint, string)>();
        nint h = CreateToolhelp32Snapshot(2, 0);
        if (h == -1) return all;
        try
        {
            var e = new Entry { Size = (uint)sizeof(Entry) };
            for (int ok = Process32First(h, &e); ok != 0; ok = Process32Next(h, &e)) all[e.Pid] = (e.Parent, new string(e.Name));
        }
        finally { CloseHandle(h); }
        return all;
    }
}
