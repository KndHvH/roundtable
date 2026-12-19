using System.Diagnostics;
namespace Mesa.Engine;

/// <summary>Lets the installer close the window and the engine together. Alone, the window would start the engine again.</summary>
public static class QuitSignal
{
    const string Name = @"Local\RoundtableQuit";
    static EventWaitHandle? mine;

    /// <summary>Calls back once, on another thread, when this user's app has to close.</summary>
    public static void Listen(Action quit)
    {
        mine = new(false, EventResetMode.ManualReset, Name);
        ThreadPool.RegisterWaitForSingleObject(mine, (_, _) => quit(), null, Timeout.Infinite, true);
    }

    /// <summary>Asks, then waits until every part is gone. Sound goes back to normal and a clip on its way is finished first.</summary>
    public static int Send()
    {
        var clock = Stopwatch.StartNew();
        using var signal = EventWaitHandle.TryOpenExisting(Name, out var open) ? open : null;
        signal?.Set();
        while (Running()) { if (clock.Elapsed.TotalSeconds > 60) return 1; Thread.Sleep(100); }
        return 0;
    }

    static bool Running()
    {
        using var me = Process.GetCurrentProcess();
        bool any = false;
        foreach (var p in Process.GetProcessesByName(me.ProcessName)) using (p) any |= p.Id != me.Id && p.SessionId == me.SessionId;
        return any;
    }
}
