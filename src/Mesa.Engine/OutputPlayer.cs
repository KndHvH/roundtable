using Mesa.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

/// <summary>Plays the mixer on one output and reconnects whenever it goes away.</summary>
sealed class OutputPlayer : IDisposable
{
    sealed class Provider(Mixer mixer) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        public int Read(byte[] b, int offset, int count) { mixer.Read(MemoryMarshal.Cast<byte, float>(b.AsSpan(offset, count))); return count; }
    }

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
                while (!stop.Wait(200) && !ended.IsSet && device.State == DeviceState.Active) { }
            }
            catch (Exception e) { log("output error: " + e.Message); stop.Wait(1000); }
            finally { if (!stop.IsSet) onConnected(false); }
        }
    }

    public void Dispose() { stop.Set(); thread.Join(3000); }
}
