using Microsoft.Win32;
namespace Mesa.Engine;

/// <summary>Starts the app, without its window, when a Windows user signs in.</summary>
/// <remarks>An install for everyone starts it for every user, and each of them can still refuse.</remarks>
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Roundtable", Own = @"Software\Roundtable", No = "NoAutostart";
    static string Line => $"\"{Environment.ProcessPath}\" {EngineProgram.Engine}";

    static bool Has(RegistryKey root) { using var k = root.OpenSubKey(Key); return k?.GetValue(Name) is string; }
    /// <summary>This user turned off what was installed for everyone.</summary>
    public static bool Refused { get { using var k = Registry.CurrentUser.OpenSubKey(Own); return k?.GetValue(No) is 1; } }
    public static bool Enabled => Has(Registry.CurrentUser) || (Has(Registry.LocalMachine) && !Refused);
    public static void Set(bool on)
    {
        bool everyone = Has(Registry.LocalMachine);
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (on && !everyone) k.SetValue(Name, Line); else k.DeleteValue(Name, false);
        using var own = Registry.CurrentUser.CreateSubKey(Own);
        if (!on && everyone) own.SetValue(No, 1); else own.DeleteValue(No, false);
    }
    /// <summary>Follows the program file when it was moved to another folder.</summary>
    public static void Repair()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        if (k?.GetValue(Name) is string line && line.Split('"') is [_, var path, ..] && !File.Exists(path)) Set(true);
    }
    /// <summary>Takes over the entry from when the app was called Mesa.</summary>
    public static void FromLegacy()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (k.GetValue("Mesa") is not string line || !line.EndsWith("Mesa.exe\" --engine", StringComparison.OrdinalIgnoreCase)) return;
        k.DeleteValue("Mesa", false);
        if (!Enabled) Set(true);
    }
}
