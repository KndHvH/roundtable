using Mesa.Core;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
namespace Mesa.App;

/// <summary>Looks for a newer version now and then, and installs it when asked.</summary>
static class Updater
{
    // The same as AppId in installer/roundtable.iss.
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8B0C6F0E-5D0B-4E0A-9C58-6A1C7E3F2D41}_is1";
    static readonly HttpClient Web = new() { Timeout = TimeSpan.FromMinutes(15) };
    public static volatile Update? Found;
    /// <summary>What went wrong the last time, if anything.</summary>
    public static volatile string Problem = "";
    /// <summary>How much arrived. 100 while it installs.</summary>
    public static volatile int Percent;
    public static volatile bool Busy;
    /// <summary>Put off until the window is opened again.</summary>
    public static volatile bool Later;
    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new(1, 0);

    public static void Start()
    {
        Web.DefaultRequestHeaders.UserAgent.ParseAdd("Roundtable");
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var answer = await Web.GetAsync(Update.LatestUrl);
                    if (answer.IsSuccessStatusCode && Update.Newer(await answer.Content.ReadAsStringAsync(), Current) is { } newer && !Busy) Found = newer;
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { }
                await Task.Delay(TimeSpan.FromHours(6));
            }
        });
    }

    /// <summary>Downloads, checks and runs the installer, which closes this app and opens the new one.</summary>
    public static void Install()
    {
        if (Busy || Found is not { } update) return;
        Busy = true;
        Problem = ""; Percent = 0;
        _ = Task.Run(async () =>
        {
            DirectoryInfo? folder = null;
            try
            {
                folder = Directory.CreateTempSubdirectory("roundtable-update");
                string file = Path.Combine(folder.FullName, $"Roundtable-Setup-{update.Version}.exe");
                await Download(update, file);
                Percent = 100;
                using var setup = Process.Start(new ProcessStartInfo(file, Arguments()) { UseShellExecute = true });
                if (setup is not null) await setup.WaitForExitAsync();
                // Getting here means the installer never closed this app.
                Problem = "The update was not installed.";
            }
            catch (InvalidDataException) { Problem = "The download arrived damaged, so it was thrown away."; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { Problem = "The download did not finish. Check the internet."; }
            catch (Win32Exception) { Problem = "Windows did not open the installer."; }
            finally
            {
                Busy = false;
                try { folder?.Delete(true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        });
    }

    static async Task Download(Update update, string file)
    {
        using var answer = await Web.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead);
        answer.EnsureSuccessStatusCode();
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var from = await answer.Content.ReadAsStreamAsync())
        using (var to = File.Create(file))
        {
            var block = new byte[1 << 17];
            long done = 0;
            for (int n; (n = await from.ReadAsync(block)) > 0;)
            {
                sum.AppendData(block, 0, n);
                await to.WriteAsync(block.AsMemory(0, n));
                done += n;
                Percent = (int)Math.Min(99, done * 100 / Math.Max(1, update.Size));
            }
        }
        if (Convert.ToHexStringLower(sum.GetHashAndReset()) != update.Sha256) throw new InvalidDataException();
    }

    // Updates the way it was installed. A copy that was never installed gets the full installer instead.
    static string Arguments() => InstalledIn(Registry.CurrentUser) ? "/SILENT /NORESTART /RELAUNCH=1 /CURRENTUSER" : InstalledIn(Registry.LocalMachine) ? "/SILENT /NORESTART /RELAUNCH=1 /ALLUSERS" : "";
    static bool InstalledIn(RegistryKey root)
    {
        using var k = root.OpenSubKey(Uninstall);
        return k?.GetValue("InstallLocation") is string at && Path.TrimEndingDirectorySeparator(at).Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
    }
}
