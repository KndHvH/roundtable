using Mesa.Core;
using System.Diagnostics;
namespace Mesa.Engine;

/// <summary>A second process that puts Windows back if the engine disappears for any reason.</summary>
static class Guard
{
    static Process? running;
    /// <summary>One guard lasts as long as this process, however often the mixer is turned off and on.</summary>
    public static void Spawn(string statePath)
    {
        if (running is { HasExited: false }) return;
        running?.Dispose();
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "--guard", Environment.ProcessId.ToString(), statePath }) info.ArgumentList.Add(a);
        running = Process.Start(info) ?? throw new InvalidOperationException("guard did not start");
    }

    public static int WaitThenRestore(int pid, string statePath)
    {
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(); } catch (ArgumentException) { }
        return Restore(statePath);
    }

    public static int Restore(string statePath)
    {
        var log = new Log(statePath);
        var engine = new MixerEngine(new AudioSystem(log.Write), new StateStore(statePath), log.Write, () => { });
        // Windows audio may itself be restarting, so keep trying for a while.
        for (int i = 0; i < 40 && !engine.RestorePending(); i++) Thread.Sleep(250);
        log.Write(engine.NeedsRestore ? "guard: some programs still pending" : "guard: all restored");
        return engine.NeedsRestore ? 1 : 0;
    }
}

sealed class Log(string statePath)
{
    static readonly Lock Gate = new();
    readonly string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(statePath))!, "roundtable.log");
    public void Write(string text)
    {
        lock (Gate)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", true);
                File.AppendAllText(path, $"{DateTime.Now:MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {text}\n");
            }
            catch (IOException) { }
    }
}
