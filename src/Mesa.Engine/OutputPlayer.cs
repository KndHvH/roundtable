using Mesa.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Plays the mixer on one output and reconnects whenever it goes away.</summary>
sealed class OutputPlayer : IDisposable
{
    sealed class Provider(Mixer mixer) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        long reads;
        float peak;
        public long Reads => Interlocked.Read(ref reads);
        /// <summary>The loudest sound given since the last call.</summary>
        public float TakePeak() => Interlocked.Exchange(ref peak, 0);
        public int Read(byte[] b, int offset, int count)
        {
            var samples = MemoryMarshal.Cast<byte, float>(b.AsSpan(offset, count));
            mixer.Read(samples);
            float top = 0;
            foreach (var s in samples) top = Math.Max(top, Math.Abs(s));
            if (top > peak) peak = top;
            Interlocked.Increment(ref reads);
            return count;
        }
    }

    /// <summary>The sound of Windows stands still. Raised on the playback thread.</summary>
    public static event Action? Stuck;
    readonly ManualResetEventSlim stop = new();
    readonly Thread thread;

    public OutputPlayer(string deviceId, Mixer mixer, Action<bool> onConnected, Action<string> log)
    {
        thread = new(() => Run(deviceId, new(mixer), onConnected, log)) { IsBackground = true, Name = "playback" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    void Run(string id, Provider provider, Action<bool> onConnected, Action<string> log)
    {
        bool absent = false;
        while (!stop.IsSet)
        {
            try
            {
                using var devices = new MMDeviceEnumerator();
                using var device = devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(d => d.ID == id);
                if (device is null)
                {
                    if (!absent) log("headphones absent");
                    absent = true;
                    stop.Wait(500);
                    continue;
                }
                using var output = new WasapiOut(device, AudioClientShareMode.Shared, true, 30);
                using var ended = new ManualResetEventSlim();
                output.PlaybackStopped += (_, e) => { if (e.Exception is { } x) log("output lost: " + x.Message); try { ended.Set(); } catch (ObjectDisposedException) { } };
                output.Init(provider);
                output.Play();
                absent = false;
                onConnected(true);
                log("playing");
                var watch = new StuckSound();
                long taken = provider.Reads;
                float played = 0;
                for (int tick = 1; !stop.Wait(200) && !ended.IsSet && device.State == DeviceState.Active; tick++)
                {
                    played = Math.Max(played, Meter(device));
                    if (tick % 5 != 0) continue;
                    long reads = provider.Reads;
                    bool stuck = watch.Add(reads != taken && !Pretending, provider.TakePeak(), played, EngineTime);
                    (taken, played) = (reads, 0);
                    if (!stuck) continue;
                    log("the sound of Windows stands still");
                    Stuck?.Invoke();
                }
            }
            catch (Exception e) { log("output error: " + e.Message); stop.Wait(1000); }
            finally { if (!stop.IsSet) onConnected(false); }
        }
    }

    static float Meter(MMDevice device) { try { return device.AudioMeterInformation.MasterPeakValue; } catch (COMException) { return 0; } }

    /// <summary>Processor time of the sound engine of Windows, or null when it cannot be read.</summary>
    static TimeSpan? EngineTime()
    {
        var all = Process.GetProcessesByName("audiodg");
        try
        {
            if (all.Length == 0) return null;
            var sum = TimeSpan.Zero;
            foreach (var p in all) sum += p.TotalProcessorTime;
#if DEBUG
            if (File.Exists(PretendFile)) return TimeSpan.FromSeconds(1);
#endif
            return sum;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return null; }
        finally { foreach (var p in all) p.Dispose(); }
    }

#if DEBUG
    // For tests only: while this file exists, the sound looks stuck. Taken away once it was seen.
    static readonly string PretendFile = Path.Combine(Mesa.Core.AppFolder.Path, "pretend-stuck");
    static bool Pretending => File.Exists(PretendFile);
#else
    const bool Pretending = false;
#endif

    public void Dispose() { stop.Set(); thread.Join(3000); }
}
