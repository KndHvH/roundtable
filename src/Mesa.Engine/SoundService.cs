using System.ComponentModel;
using System.Diagnostics;
namespace Mesa.Engine;

/// <summary>
/// Restarts the sound service of Windows when it gets stuck, as it sometimes does after sleep. That needs an
/// administrator, so the first time Windows asks for permission once, and a task of Windows does it from then on.
/// </summary>
static class SoundService
{
    public enum Outcome { Restarted, Refused, Failed }
    public const string Task = "Roundtable restarts the Windows sound";
    // The task runs as the system, so it only starts a program of Windows itself, with fixed words: nothing a user can change.
    static readonly string Shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    const string Command = "-NoProfile -NonInteractive -Command Restart-Service -Name Audiosrv -Force";
    // The system and administrators own it. People signed in on this PC may read and run it, and delete it on uninstall, but never change it.
    const string Access = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGXSD;;;IU)";

    /// <summary>Blocks for up to half a minute.</summary>
    public static Outcome Restart(Action<string> log)
    {
        int? before = ServiceId();
        if (Exists())
        {
            if (Run("schtasks.exe", "/run", "/tn", Task) != 0) return Failed("the task did not start");
        }
        else
        {
            log("sound service: asking for permission once");
            try
            {
                using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--fixsound") { UseShellExecute = true, Verb = "runas" });
                if (p is null || !p.WaitForExit(60_000) || p.ExitCode != 0) return Failed("setting up the task failed");
            }
            catch (Win32Exception) { return Outcome.Refused; }
        }
        // Back when the service runs again, as a new process.
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 25; Thread.Sleep(500))
            if (ServiceId() is { } now && now != before) { Thread.Sleep(1000); return Outcome.Restarted; }
        return Failed("the service did not come back");

        Outcome Failed(string why) { log("sound service: " + why); return Outcome.Failed; }
    }

    /// <summary>Run as administrator, after Windows asked: sets up the task and runs it.</summary>
    public static int SetUpAndRun()
    {
        try
        {
            Register();
            return Run("schtasks.exe", "/run", "/tn", Task);
        }
        catch (Exception) { return 1; }
    }

    static void Register()
    {
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Roundtable runs this when the sound of Windows gets stuck, as it sometimes does after sleep. It only restarts the Windows Audio service.</Description></RegistrationInfo>
              <Principals><Principal id="System"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="System"><Exec><Command>{Shell}</Command><Arguments>{Command}</Arguments></Exec></Actions>
            </Task>
            """;
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        scheduler.Connect();
        // 6: create or replace. 5: runs as a service account, here the system.
        scheduler.GetFolder(@"\").RegisterTask(Task, xml, 6, "SYSTEM", null, 5, Access);
    }

    static bool Exists() => Run("schtasks.exe", "/query", "/tn", Task) == 0;

    /// <summary>The process of the service, which changes when it restarts.</summary>
    static int? ServiceId()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("sc.exe", "queryex Audiosrv") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
            string text = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            if (!text.Contains("RUNNING")) return null;
            var line = text.Split('\n').FirstOrDefault(l => l.Trim().StartsWith("PID"));
            return line is not null && int.TryParse(line[(line.IndexOf(':') + 1)..].Trim(), out int id) && id > 0 ? id : null;
        }
        catch (Win32Exception) { return null; }
    }

    static int Run(string program, params string[] args)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
    }
}
