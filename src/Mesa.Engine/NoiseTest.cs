#if DEBUG
using System.Diagnostics;
namespace Mesa.Engine;

/// <summary>Runs the real filter on plain noise, without touching any audio device.</summary>
static class NoiseTest
{
    public static int Run(string report)
    {
        var lines = new List<string>();
        bool ok = true;
        foreach (bool mono in new[] { true, false })
        {
            using var stage = DeepFilter.Create(mono);
            var random = new Random(1);
            var block = new float[2 * 441]; // deliberately not a multiple of the filter's block
            double before = 0, after = 0, worst = 0;
            var clock = new Stopwatch();
            for (int i = 0; i < 600; i++)
            {
                for (int k = 0; k < block.Length; k++) block[k] = (float)(random.NextDouble() - .5) * .1f;
                if (i > 200) foreach (var v in block) before += v * v;
                clock.Restart(); stage.Process(block); worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                if (i > 200) foreach (var v in block) after += v * v;
            }
            double drop = 10 * Math.Log10(before / Math.Max(after, 1e-12));
            ok &= drop > 20;
            lines.Add($"{(mono ? "mono" : "stereo")}: noise {drop:F1} dB lower, slowest block {worst:F1} ms");
        }
        // The weakest setting lets the original through, so what comes out can be lined up with what went in.
        foreach (var (mono, auto) in new[] { (true, false), (false, false), (true, true) })
        {
            const int Seconds = 20;
            var random = new Random(2); var pcm = new byte[Seconds * 48000 * 4]; var to = new MemoryStream();
            var a = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
            for (int i = 0; i < a.Length; i += 2) a[i] = a[i + 1] = (short)random.Next(-6000, 6000);
            using var weak = auto ? DeepFilter.CreateAutomatic() : DeepFilter.Create(mono); if (!auto) weak.SetStrength(0);
            var clock = Stopwatch.StartNew(); ClipCleaner.Run(weak, new MemoryStream(pcm), to, _ => { }, default); double took = clock.Elapsed.TotalSeconds;
            var b = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(to.ToArray().AsSpan());
            int best = 0; double top = 0;
            for (int shift = -3000; shift <= 3000; shift++)
            {
                double sum = 0;
                for (int i = 240000; i < 340000; i++) sum += (double)a[2 * i] * b[2 * (i + shift)];
                if (sum > top) { top = sum; best = shift; }
            }
            ok &= best == 0 && to.Length == pcm.Length;
            lines.Add($"clip {(auto ? "automatic" : mono ? "mono" : "stereo")}: {best} frames late, same length {to.Length == pcm.Length}, {Seconds / took:F1} times faster than playing");
        }
        File.WriteAllLines(report, lines);
        return ok ? 0 : 1;
    }

    /// <summary>Plays the real microphone into the sound cable, where nobody hears it, with and without the filter.</summary>
    public static int Hear(string report)
    {
        var lines = new List<string>();
        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        var cable = devices.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.DeviceState.Active).Where(d => Mesa.Core.DevicePicker.IsCable(d.FriendlyName)).MinBy(d => d.FriendlyName.Contains("16"))!;
        bool ok = true;
        using (var m = new MicMonitor(cable.ID, lines.Add))
        {
            m.Start(false);
            // Other programs play into the cable too, so only this one is measured.
            cable.AudioSessionManager.RefreshSessions(); var all = cable.AudioSessionManager.Sessions;
            var mine = Enumerable.Range(0, all.Count).Select(i => all[i]).First(s => s.GetProcessID == Environment.ProcessId);
            foreach (bool clean in new[] { false, true, false, true })
            {
                m.Clean(clean); m.Follow();
                float peak = 0;
                for (int i = 0; i < 100; i++) { Thread.Sleep(15); peak = Math.Max(peak, mine.AudioMeterInformation.MasterPeakValue); }
                ok &= !m.Lost;
                lines.Add($"filter {clean}: lost {m.Lost}, peak {20 * Math.Log10(peak + 1e-9):F0} dB");
            }
        }
        using (var gone = new MicMonitor(cable.ID, lines.Add)) gone.Start(true); // closing at once
        lines.Add(ok ? "ok" : "FAIL");
        File.WriteAllLines(report, lines);
        return ok ? 0 : 1;
    }
}
#endif
