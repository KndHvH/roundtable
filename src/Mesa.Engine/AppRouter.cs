#nullable disable
using System.Runtime.InteropServices;
namespace Mesa.Engine;
// Per-app default output, the same setting as Windows' volume mixer (undocumented interface, Windows 11).
static unsafe class AppRouter {
  [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid iid, out IntPtr f);
  [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out IntPtr h);
  [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
  [DllImport("combase.dll")] static extern char* WindowsGetStringRawBuffer(IntPtr h, out uint n);
  static IntPtr fac;
  static IntPtr F() {
    if (fac != 0) return fac; var iid = new Guid("ab3d4648-e242-459f-b02f-541c70306324"); var n = "Windows.Media.Internal.AudioPolicyConfig";
    WindowsCreateString(n, n.Length, out var h); int hr = RoGetActivationFactory(h, ref iid, out fac); WindowsDeleteString(h);
    if (hr < 0) throw new Exception($"app routing unavailable 0x{hr:X8}"); return fac;
  }
  public static string Pack(string id) => @"\\?\SWD#MMDEVAPI#" + id + "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
  public static string Get(uint pid, int role) {
    var f = F(); IntPtr h = 0; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr*, int>)(*(void***)f)[26])(f, pid, 0, role, &h);
    if (hr < 0 || h == 0) return ""; var p = WindowsGetStringRawBuffer(h, out uint n); var s = new string(p, 0, (int)n); WindowsDeleteString(h); return s;
  }
  public static int Set(uint pid, int role, string packed) {
    var f = F(); IntPtr h = 0; if (!string.IsNullOrEmpty(packed)) WindowsCreateString(packed, packed.Length, out h);
    int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr, int>)(*(void***)f)[25])(f, pid, 0, role, h); if (h != 0) WindowsDeleteString(h); return hr;
  }
}
