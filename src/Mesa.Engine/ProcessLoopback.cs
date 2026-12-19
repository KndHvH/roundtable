#nullable disable
using System.Runtime.InteropServices;
namespace Mesa.Engine;
// Captures the sound of one process tree as 48 kHz float stereo.
[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAC {
  [PreserveSig] int Initialize(int mode, uint flags, long dur, long period, IntPtr fmt, IntPtr session);
  [PreserveSig] int GetBufferSize(out uint n);
  [PreserveSig] int GetStreamLatency(out long l);
  [PreserveSig] int GetCurrentPadding(out uint n);
  [PreserveSig] int IsFormatSupported(int mode, IntPtr f, IntPtr closest);
  [PreserveSig] int GetMixFormat(out IntPtr f);
  [PreserveSig] int GetDevicePeriod(out long d, out long m);
  [PreserveSig] int Start();
  [PreserveSig] int Stop();
  [PreserveSig] int Reset();
  [PreserveSig] int SetEventHandle(IntPtr h);
  [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ICap {
  [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpc);
  [PreserveSig] int ReleaseBuffer(uint frames);
  [PreserveSig] int GetNextPacketSize(out uint frames);
}
[ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IOp { [PreserveSig] int GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDone { void ActivateCompleted(IOp op); }
[ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAgile { }
[StructLayout(LayoutKind.Sequential)] struct ActParams { public int Type; public uint Pid; public int Mode; }
[StructLayout(LayoutKind.Sequential)] struct PVBlob { public ushort vt, r1, r2, r3; public uint cb; public IntPtr p; }
[StructLayout(LayoutKind.Sequential, Pack = 1)] struct WFX { public ushort tag, ch; public uint rate, bps; public ushort align, bits, cb; }
class Done : IDone, IAgile {
  public readonly ManualResetEventSlim Ev = new(); public int Hr; public object Obj;
  public void ActivateCompleted(IOp op) { int h = op.GetActivateResult(out Hr, out Obj); if (h < 0) Hr = h; Ev.Set(); }
}
unsafe class ProcLoopback {
  [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode)]
  static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, IntPtr prm, IDone h, out IOp op);
  static void Ck(int hr, string w) { if (hr < 0) throw new Exception($"{w} failed 0x{hr:X8}"); }
  // Calls back with interleaved stereo samples until stop() is true. Must run on an MTA thread.
  public static void Run(uint pid, Func<bool> stop, Mesa.Core.SamplesHandler onData) {
    var ap = new ActParams { Type = 1, Pid = pid, Mode = 0 };
    var pv = new PVBlob { vt = 65, cb = (uint)sizeof(ActParams), p = (IntPtr)(&ap) };
    var iid = typeof(IAC).GUID; var done = new Done();
    Ck(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, (IntPtr)(&pv), done, out _), "Activate");
    if (!done.Ev.Wait(5000)) throw new Exception("Activate timed out");
    Ck(done.Hr, "ActivateResult");
    var ac = (IAC)done.Obj;
    var wf = new WFX { tag = 3, ch = 2, rate = 48000, bps = 384000, align = 8, bits = 32 };
    Ck(ac.Initialize(0, 0x20000u | 0x40000u | 0x80000000u, 200000, 0, (IntPtr)(&wf), IntPtr.Zero), "Initialize");
    using var ev = new AutoResetEvent(false);
    Ck(ac.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle()), "SetEventHandle");
    var cid = typeof(ICap).GUID; Ck(ac.GetService(ref cid, out var o), "GetService"); var cap = (ICap)o;
    Ck(ac.Start(), "Start");
    var buf = new float[96000];
    try {
      while (!stop()) {
        ev.WaitOne(50);
        while (true) {
          // Windows ends captures when another user signs in or its sound restarts. The error has to get out, so that a new one is opened.
          Ck(cap.GetNextPacketSize(out uint n), "GetNextPacketSize");
          if (n == 0) break;
          Ck(cap.GetBuffer(out var d, out uint f, out uint fl, out _, out _), "GetBuffer");
          if (f == 0) break; // Windows can announce a packet and then have nothing to give
          int c = (int)f * 2;
          if ((fl & 2) != 0 || d == IntPtr.Zero) Array.Clear(buf, 0, c); else Marshal.Copy(d, buf, 0, c);
          cap.ReleaseBuffer(f); onData(buf.AsSpan(0, c));
        }
      }
    } finally { ac.Stop(); }
  }
}
