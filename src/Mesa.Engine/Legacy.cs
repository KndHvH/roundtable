using Mesa.Core;
using System.Diagnostics;
using System.IO.Pipes;
namespace Mesa.Engine;

/// <summary>Takes the place of the app from when it was called Mesa.</summary>
public static class Legacy
{
    /// <summary>Closes the old app, then brings its settings. False when it did not close: two engines must never run together.</summary>
    public static bool TakeOver()
    {
        var clock = Stopwatch.StartNew();
        while (Alive(@"Local\MesaWindow") || Alive(@"Local\MesaEngine"))
        {
            if (clock.Elapsed.TotalSeconds > 45) return false;
            // The window goes first, or it would start its engine again.
            if (Alive(@"Local\MesaWindow")) CloseWindows(); else AskToQuit();
            Thread.Sleep(250);
        }
        try { AppFolder.BringOver(AppFolder.Legacy, AppFolder.Path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Autostart.FromLegacy();
        return true;
    }

    static bool Alive(string mutex)
    {
        if (!Mutex.TryOpenExisting(mutex, out var m)) return false;
        m.Dispose();
        return true;
    }
    static void CloseWindows()
    {
        using var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName("Mesa")) using (p) if (p.SessionId == me.SessionId) p.CloseMainWindow();
    }
    static void AskToQuit()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Wire.LegacyPipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(1000);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(Wire.Write(new Command("quit")));
            // Leaving at once could lose the message.
            using var reader = new StreamReader(pipe, leaveOpen: true);
            for (int i = 0; i < 10 && reader.ReadLine() is not null; i++) { }
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
    }
}
