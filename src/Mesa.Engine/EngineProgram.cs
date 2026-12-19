using Mesa.Core;
namespace Mesa.Engine;

/// <summary>The parts of Mesa without a window. The same program file is started again for each of them.</summary>
public static class EngineProgram
{
    public const string Engine = "--engine";

    /// <summary>Returns null when the arguments are not for the engine.</summary>
    public static int? Run(string[] args)
    {
        string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mesa", "state.json");
        int? code = null;
        // Windows audio objects are used from this one multithreaded-apartment thread.
        Func<int>? work = args switch
        {
            [Engine] => () => new Host(state).Run(),
            ["--guard", var pid, var path] => () => Guard.WaitThenRestore(int.Parse(pid), path),
            ["--restore"] => () => Guard.Restore(state),
#if DEBUG
            ["--speakertest", var report] => () => SpeakerTest(report),
            ["--noisetest", var report] => () => NoiseTest.Run(report),
            ["--selftest", var process, var path, var seconds] => () => SelfTest.Run(process, path, int.Parse(seconds)),
#endif
            _ => null,
        };
        if (work is null) return null;
        var main = new Thread(() => code = work());
        main.SetApartmentState(ApartmentState.MTA);
        main.Start();
        main.Join();
        return code;
    }
#if DEBUG
    // Writes back the volume that is already there, so nothing is heard.
    static int SpeakerTest(string report)
    {
        var id = new AudioSystem(_ => { }).DefaultOutputId();
        var before = Speaker.Read(id);
        if (before is { } b) { Speaker.SetVolume(id, b.Volume); Speaker.SetMuted(id, b.Muted); }
        var after = Speaker.Read(id);
        File.WriteAllText(report, $"before {before}, after {after}, missing device {Speaker.Read("nope") is null}");
        return before is not null && before == after ? 0 : 1;
    }
#endif
}
