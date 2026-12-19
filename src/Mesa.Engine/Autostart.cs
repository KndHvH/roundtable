using Microsoft.Win32;
namespace Mesa.Engine;

/// <summary>Starts Mesa, without its window, when this Windows user signs in.</summary>
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Mesa";
    static string Line => $"\"{Environment.ProcessPath}\" {EngineProgram.Engine}";

    public static bool Enabled { get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) is string; } }
    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (on) k.SetValue(Name, Line); else k.DeleteValue(Name, false);
    }
    /// <summary>Follows the program file when it was moved to another folder.</summary>
    public static void Repair()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        if (k?.GetValue(Name) is string line && line.Split('"') is [_, var path, ..] && !File.Exists(path)) Set(true);
    }
}
