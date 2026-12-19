using Mesa.Core;
using Mesa.Engine;

string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mesa", "state.json");
int code = 0;
// Windows audio objects are used from this one multithreaded-apartment thread.
var main = new Thread(() => code = args switch
{
    ["--guard", var pid, var path] => Guard.WaitThenRestore(int.Parse(pid), path),
    [] => new Host(state).Run(),
    ["--restore"] => Guard.Restore(state),
#if DEBUG
    ["--speakertest", var report] => SpeakerTest(report),
    ["--noisetest", var report] => NoiseTest.Run(report),
    ["--selftest", var process, var path, var seconds] => SelfTest.Run(process, path, int.Parse(seconds)),
#endif
    _ => 2,
});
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
main.SetApartmentState(ApartmentState.MTA);
main.Start();
main.Join();
return code;
