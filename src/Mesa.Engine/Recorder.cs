using Mesa.Core;
using Mesa.Core.Audio;
using Mesa.Core.Clips;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Keeps the last minutes of the game's screen and of each channel on disk, and turns them into a clip on request.</summary>
sealed class Recorder(string statePath, Action<string> log) : IChannelTap, IDisposable
{
    /// <summary>Seconds a clip holds from after the key press.</summary>
    public const int After = 15;
    // Room for the longest clip plus the time it takes to put it together, so another length counts at once.
    static readonly int Kept = ClipLength.Choices[^1] + After + 45;
    const int Mic = 3;
    // The graphics card's own encoder does the work. The last entry is the one Windows offers for any card.
    static readonly string[][] Encoders =
    [
        ["h264_nvenc", "-preset", "p1", "-tune", "ull", "-rc", "cbr"],
        ["h264_amf", "-usage", "ultralowlatency", "-quality", "speed", "-rc", "cbr"],
        ["h264_mf", "-hw_encoding", "1"],
    ];
    readonly string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(statePath))!, "replay");
    readonly Lock gate = new();
    volatile ReplayTrack[]? tracks;
    Process? video;
    string folder = "", game = "";
    double zero;
    readonly ManualResetEventSlim cut = new();
    Thread? saver;
    MicCapture? mic;
    readonly RecordTargets targets = new();
    readonly EncoderPlan plan = new(Encoders.Length);
    int saving, screen;
    uint followed;
    bool always;
    long startedAt;

    public bool Recording => video is { HasExited: false };
    public bool Saving => Volatile.Read(ref saving) != 0;
    static double Unix => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;
    double Now => Unix - zero;

    public void Write(ChannelId channel, object source, ReadOnlySpan<float> samples)
    {
        if (tracks is { } t) t[(int)channel].Write(source, (long)(Now * ReplayTrack.Rate), samples);
    }

    /// <summary>Call about once a second with the running game, or null.</summary>
    /// <param name="always">Records the main screen when there is no game.</param>
    public void Follow((uint Pid, string Name)? running, bool always = false)
    {
        this.always = always;
        if (targets.Next(running, always) is not { } g) { End(); return; }
        long now = Environment.TickCount64;
        if (video is { HasExited: true } ended)
        {
            string why = ended.StandardError.ReadToEnd().Trim();
            bool known = plan.Blocked;
            plan.Ended(why, now - startedAt, now);
            if (!known) log($"recorder ended: {why[..Math.Min(300, why.Length)]}");
            Stop();
        }
        // Another program is in front of the recording. Only another screen needs a new one, and not while a clip is being made.
        if (video is not null && g.Pid != followed && !Saving)
        {
            followed = g.Pid; game = g.Name;
            if (Screens.IndexFor(g.Pid) != screen) Stop();
        }
        // A clip that is still being put together needs the old files.
        if (video is null && !Saving && plan.CanStart(now) && Ffmpeg.Path is not null) Start(g.Pid, g.Name);
        if (video is null) return;
        if (plan.Running(now - startedAt)) log("recording again");
        if (!plan.Blocked) (mic ??= new(WriteMic, log)).Follow();
    }
    /// <summary>Recording is turned off.</summary>
    public void Idle() { targets.Forget(); End(); }
    void End() { if (video is not null) Stop(); else if (tracks is not null) Clean(); }

    volatile Mesa.Core.Audio.NoiseStage? micNoise;
    /// <summary>Cleans the microphone before it goes into clips. Null leaves it as it is.</summary>
    public Mesa.Core.Audio.NoiseStage? MicNoise { get => micNoise; set => micNoise = value; }
    float[] clean = [];
    void WriteMic(ReadOnlySpan<float> samples)
    {
        if (tracks is not { } t) return;
        if (micNoise is { } noise)
        {
            if (clean.Length < samples.Length) clean = new float[samples.Length];
            var copy = clean.AsSpan(0, samples.Length);
            samples.CopyTo(copy);
            noise.Process(copy);
            samples = copy;
        }
        t[Mic].Write(this, (long)(Now * ReplayTrack.Rate), samples);
    }

    void Start(uint pid, string name)
    {
        Clean();
        game = name; followed = pid;
        folder = Path.Combine(root, DateTime.Now.Ticks.ToString());
        Directory.CreateDirectory(folder);
        zero = Math.Floor(Unix);
        screen = Screens.IndexFor(pid);
        // Picture times are shifted to the clock the sound uses.
        string picture = $"ddagrab=output_idx={screen}:framerate=60,setpts='PTS+if(eq(N\\,0)\\,st(0\\,time(0)-{zero.ToString("F0", CultureInfo.InvariantCulture)})\\,ld(0))/TB',fps=60";
        string[] e = Encoders[plan.Encoder];
        lock (gate) tracks = [.. Enumerable.Range(0, 4).Select(i => new ReplayTrack(new FileStream(Path.Combine(folder, i + ".pcm"), FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1), Kept))];
        video = Ffmpeg.Start(["-hide_banner", "-loglevel", "error", "-nostdin", "-init_hw_device", "d3d11va", "-filter_complex", picture, "-c:v", .. e, "-b:v", "20M", "-g", "60", "-bf", "0",
            "-fps_mode", "passthrough", "-flush_packets", "1", "-f", "segment", "-segment_time", "2", "-segment_wrap", (Kept / 2).ToString(), "-segment_format", "mpegts", Path.Combine(folder, "v%03d.ts")]);
        ChildProcesses.Add(video);
        startedAt = Environment.TickCount64;
        if (!plan.Blocked) log($"recording {name} on screen {screen} with {e[0]}");
    }

    public void Stop()
    {
        cut.Set(); // a clip waiting for its last seconds takes what there is
        mic?.Dispose();
        mic = null;
        if (video is { } v)
        {
            try { if (!v.HasExited) { v.Kill(); v.WaitForExit(2000); } } catch (InvalidOperationException) { }
            v.Dispose();
            video = null;
            if (!plan.Blocked) log("recording stopped");
        }
        // A clip being saved still reads these files; they are cleaned at the next start.
        Clean();
    }
    /// <summary>Stops, and waits for a clip that is being saved.</summary>
    public void Finish() { Stop(); saver?.Join(20000); Stop(); }
    /// <summary>Removes clips that a crash or a power cut left half written.</summary>
    public void CleanUnfinished()
    {
        if (Directory.Exists(Ffmpeg.Folder)) foreach (var f in Directory.GetFiles(Ffmpeg.Folder, "*.mp4.part")) File.Delete(f);
    }
    /// <summary>Lets every encoder be tried again.</summary>
    public void Retry() => plan.Reset();

    void Clean()
    {
        if (Saving) return;
        ReplayTrack[]? old;
        lock (gate) { old = tracks; tracks = null; }
        foreach (var t in old ?? []) t.Dispose();
        // Windows can take a moment to let go of the last file.
        for (int i = 0; Directory.Exists(root); i++)
            try { Directory.Delete(root, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i == 8) { log("replay folder: " + e.Message); return; } Thread.Sleep(150); }
    }

    /// <summary>Waits for the seconds after the key press and saves, all in the background. Answers the file, or null with the reason.</summary>
    /// <returns>Whether a clip is on its way.</returns>
    public bool Save(int seconds, Action<string?, string> done)
    {
        if (!Recording || tracks is not { } t) { done(null, always ? "The screen is not being recorded right now" : "Nothing is recording. Open a game in the Game area."); return false; }
        if (Interlocked.Exchange(ref saving, 1) != 0) { done(null, "Still saving the previous clip"); return false; }
        double end = Now + After;
        cut.Reset();
        string from = folder, name = game;
        saver = new(() =>
        {
            // A little longer, so that the last pictures are on disk.
            cut.Wait(After * 1000 + 300);
            double now = Math.Min(end, Now);
            string? file = null;
            string why = "";
            try { file = Build(from, name, now, seconds, t); }
            catch (Exception e) { log("clip failed: " + e); why = "Could not save the clip"; }
            finally { Volatile.Write(ref saving, 0); }
            done(file, why);
        }) { IsBackground = true, Name = "clip", Priority = ThreadPriority.BelowNormal };
        saver.Start();
        return true;
    }

    string Build(string from, string name, double now, int seconds, ReplayTrack[] sound)
    {
        var watch = Stopwatch.StartNew();
        var head = new byte[188 * 40];
        var pieces = new List<Piece>();
        foreach (var path in Directory.GetFiles(from, "v*.ts"))
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                if (TsClock.Start(head.AsSpan(0, f.ReadAtLeast(head, head.Length, false))) is { } start) pieces.Add(new(path, start));
        var used = ReplayPicker.Last(pieces, now, seconds + After);
        if (used.Count == 0) throw new InvalidOperationException("no picture yet");
        long a = (long)(used[0].Start * ReplayTrack.Rate), b = (long)(now * ReplayTrack.Rate);
        var raw = new List<string>();
        foreach (var t in sound)
        {
            raw.Add(Path.Combine(from, $"clip{raw.Count}.raw"));
            using var f = File.Create(raw[^1]);
            t.CopyTo(f, a, b);
        }
        Directory.CreateDirectory(Ffmpeg.Folder);
        string file = Path.Combine(Ffmpeg.Folder, $"{string.Concat(name.Split(Path.GetInvalidFileNameChars()))} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.mp4"), part = file + ".part";
        using var p = Ffmpeg.Start(["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", "concat:" + string.Join('|', used.Select(x => x.Path.Replace('\\', '/'))),
            .. raw.SelectMany(r => new[] { "-f", "s16le", "-ar", "48000", "-ac", "2", "-i", r }), "-map", "0:v", "-map", "1", "-map", "2", "-map", "3", "-map", "4", "-c:v", "copy", "-c:a", "aac", "-aac_coder", "fast", "-b:a", "160k",
            "-metadata:s:a:0", "title=Game", "-metadata:s:a:1", "title=Chat", "-metadata:s:a:2", "title=Media", "-metadata:s:a:3", "title=Microphone", "-t", (now - used[0].Start).ToString("F3", CultureInfo.InvariantCulture), "-f", "mp4", part]);
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { }
        ChildProcesses.Add(p);
        string errors = p.StandardError.ReadToEnd();
        p.WaitForExit();
        foreach (var r in raw) File.Delete(r);
        if (p.ExitCode != 0) { File.Delete(part); throw new InvalidOperationException(errors.Trim()); }
        File.Move(part, file);
        log($"clip saved in {watch.ElapsedMilliseconds} ms, {now - used[0].Start:F0} s, {new FileInfo(file).Length / 1_000_000} MB");
        return file;
    }
    public void Dispose() => Finish();
}

/// <summary>Programs started here end together with this process, however it ends.</summary>
static class ChildProcesses
{
    [StructLayout(LayoutKind.Sequential)] struct Limits { public long A, B; public uint Flags; public nuint C, D; public uint E; public nint F; public uint G, H; public ulong I1, I2, I3, I4, I5, I6; public nuint J1, J2, J3, J4; }
    [DllImport("kernel32.dll")] static extern nint CreateJobObject(nint security, nint name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int kind, ref Limits limits, int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);
    static readonly nint Job = Make();
    static nint Make() { var j = CreateJobObject(0, 0); var l = new Limits { Flags = 0x2000 }; SetInformationJobObject(j, 9, ref l, Marshal.SizeOf<Limits>()); return j; }
    public static void Add(Process p) { try { AssignProcessToJobObject(Job, p.Handle); } catch (InvalidOperationException) { } }
}

/// <summary>Finds which screen a game is on, counted the way the recorder counts them.</summary>
static unsafe class Screens
{
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(in Guid iid, out nint factory);
    public static int IndexFor(uint pid)
    {
        try
        {
            using var p = pid == 0 ? null : Process.GetProcessById((int)pid);
            string wanted = (p is not null && p.MainWindowHandle != 0 ? System.Windows.Forms.Screen.FromHandle(p.MainWindowHandle) : System.Windows.Forms.Screen.PrimaryScreen!).DeviceName.TrimEnd('\0');
            if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out nint factory) < 0) return 0;
            nint adapter = 0;
            try
            {
                if (((delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)factory)[7])(factory, 0, &adapter) < 0) return 0;
                char* desc = stackalloc char[64]; // name in the first 32 characters
                for (uint i = 0; ; i++)
                {
                    nint output;
                    if (((delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)adapter)[7])(adapter, i, &output) < 0) return 0;
                    int hr = ((delegate* unmanaged<nint, char*, int>)(*(nint**)output)[7])(output, desc);
                    Marshal.Release(output);
                    if (hr >= 0 && new string(desc) == wanted) return (int)i;
                }
            }
            finally { if (adapter != 0) Marshal.Release(adapter); Marshal.Release(factory); }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return 0; }
    }
}

/// <summary>Two short notes, played on the current output.</summary>
static class Chime
{
    public static void Play(string? deviceId, Action<string> log) => new Thread(() =>
    {
        try
        {
            using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            using var device = deviceId is null ? devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia) : devices.GetDevice(deviceId);
            var sound = new byte[48000 * 8 * 45 / 100];
            var f = MemoryMarshal.Cast<byte, float>(sound.AsSpan());
            for (int i = 0; i < f.Length / 2; i++)
            {
                double t = i / 48000.0, v = 0;
                foreach (var (at, hz) in new[] { (0.0, 659.3), (.11, 987.8) }) if (t >= at) v += Math.Sin(2 * Math.PI * hz * (t - at)) * Math.Exp(-(t - at) * 14) * Math.Min(1, (t - at) * 400);
                f[2 * i] = f[2 * i + 1] = (float)(v * .18);
            }
            using var output = new NAudio.Wave.WasapiOut(device, NAudio.CoreAudioApi.AudioClientShareMode.Shared, true, 50);
            output.Init(new NAudio.Wave.RawSourceWaveStream(new MemoryStream(sound), NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)));
            output.Play();
            Thread.Sleep(600);
        }
        catch (Exception e) { log("chime: " + e.Message); }
    }) { IsBackground = true }.Start();
}
