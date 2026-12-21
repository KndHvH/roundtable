using Mesa.Core;
namespace Mesa.Engine;

/// <summary>The parts of the app without a window. The same program file is started again for each of them.</summary>
public static class EngineProgram
{
    // SignIn is what Windows runs for every user after an install for everyone.
    public const string Engine = "--engine", SignIn = "--signin";

    /// <summary>Returns null when the arguments are not for the engine.</summary>
    public static int? Run(string[] args)
    {
        string state = Path.Combine(AppFolder.Path, "state.json");
        int? code = null;
        // Windows audio objects are used from this one multithreaded-apartment thread.
        Func<int>? work = args switch
        {
            [Engine] => () => new Host(state).Run(),
            [SignIn] => () => Autostart.Refused ? 0 : new Host(state).Run(),
            ["--quit"] => QuitSignal.Send,
            ["--cable"] => Cable.Install,
            ["--fixsound"] => SoundService.SetUpAndRun,
            ["--guard", var pid, var path] => () => Guard.WaitThenRestore(int.Parse(pid), path),
            ["--restore"] => () => Guard.Restore(state),
#if DEBUG
            ["--cliptest", var folder, var report] => () => ClipTest(folder, report),
            ["--speakertest", var report] => () => SpeakerTest(report),
            ["--mictest", var report] => () => MicTest(report),
            ["--noisetest", var report] => () => NoiseTest.Run(report),
            ["--heartest", var report] => () => NoiseTest.Hear(report),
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
    // Records the main screen for a few seconds with a known tone per channel, saves a clip, and reports where it is.
    static int ClipTest(string folder, string report)
    {
        var lines = new List<string>();
        void Note(string s) { lock (lines) lines.Add(s); }
        using var r = new Recorder(Path.Combine(folder, "state.json"), Note);
        var tone = new float[960];
        long n = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string? file = null;
        bool asked = false, done = false;
        r.Follow(null, true); // no game
        bool joined = false;
        while (!done && clock.Elapsed.TotalSeconds < 60)
        {
            while (n * 480 / 48000.0 < clock.Elapsed.TotalSeconds)
            {
                for (int c = 0; c < 3; c++)
                {
                    for (int i = 0; i < 480; i++) tone[2 * i] = tone[2 * i + 1] = (float)Math.Sin(2 * Math.PI * (c + 1) * 300 * (n * 480 + i) / 48000) * .2f;
                    r.Write((ChannelId)c, "t" + c, tone);
                }
                n++;
            }
            if (!joined && clock.Elapsed.TotalSeconds > 10) { joined = true; r.Follow(((uint)Environment.ProcessId, "Roundtable test"), true); }
            if (!asked && clock.Elapsed.TotalSeconds > 25) { asked = true; r.Save(15, (f, why) => { file = f; Note($"file {f} {why}"); done = true; }); }
            Thread.Sleep(5);
        }
        Note($"still recording after saving: {r.Recording}");
        // Closing right after the key press must still give a clip.
        var quick = new ManualResetEventSlim();
        r.Save(180, (f, why) => { Note($"closed early: file {f} {why}"); quick.Set(); });
        Thread.Sleep(1000);
        r.Finish();
        Note($"early clip answered: {quick.Wait(2000)}");
        Note($"replay files left: {Directory.Exists(Path.Combine(folder, "replay"))}");
        File.WriteAllLines(report, lines);
        return file is null ? 1 : 0;
    }

    // Chooses again the microphone that is already chosen, so nothing changes.
    static int MicTest(string report)
    {
        var before = Microphone.CurrentId();
        if (before is not null) Microphone.SetDefault(before, NAudio.CoreAudioApi.Role.Communications);
        var after = Microphone.CurrentId();
        File.WriteAllText(report, $"same {before == after}, any {before is not null}, connected {Microphone.Connected().Count}");
        return before is not null && before == after ? 0 : 1;
    }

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
