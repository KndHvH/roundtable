using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Tells whether the Windows user running this is the one in front. A locked screen still counts.</summary>
static partial class UserSession
{
    const int Current = -1, ConnectState = 8, Active = 0;
    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")] private static partial int Query(nint server, int session, int what, out nint value, out int size);
    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")] private static partial void Free(nint memory);
    public static bool InFront()
    {
        if (Query(0, Current, ConnectState, out nint value, out _) == 0) return true;
        int state = Marshal.ReadInt32(value);
        Free(value);
        return state == Active;
    }
}
