using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Mesa.App;

/// <summary>Each program's own icon, read once from its file.</summary>
static class AppIcons
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo { public nint Icon; public int Index; public uint Attributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfo(string path, uint attributes, ref FileInfo info, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    static readonly Dictionary<string, ImageSource?> Cache = [];

    public static ImageSource? Get(string? path)
    {
        if (path is null) return null;
        if (Cache.TryGetValue(path, out var known)) return known;
        var info = new FileInfo();
        ImageSource? image = null;
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<FileInfo>(), 0x100) != 0 && info.Icon != 0)
            try { image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); image.Freeze(); }
            catch (COMException) { }
            finally { DestroyIcon(info.Icon); }
        return Cache[path] = image;
    }
}
