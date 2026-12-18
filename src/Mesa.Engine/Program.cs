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
    ["--noisetest", var report] => NoiseTest.Run(report),
    ["--selftest", var process, var path, var seconds] => SelfTest.Run(process, path, int.Parse(seconds)),
#endif
    _ => 2,
});
main.SetApartmentState(ApartmentState.MTA);
main.Start();
main.Join();
return code;
