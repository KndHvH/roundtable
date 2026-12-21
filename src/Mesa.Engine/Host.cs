using Mesa.Core;
using Mesa.Core.Clips;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
namespace Mesa.Engine;

/// <summary>Runs the engine: every change goes through one queue, handled on one thread.</summary>
sealed class Host(string statePath)
{
    static Color[] Colors = [];
    static Color Pink, Plum;
    static void UseTheme()
    {
        var t = Themes.Load();
        Colors = [.. new[] { t.Game, t.Chat, t.Media }.Select(ColorTranslator.FromHtml)];
        Pink = ColorTranslator.FromHtml(t.Accent); Plum = ColorTranslator.FromHtml(t.Edge);
    }
    static readonly string[] Names = ["Game", "Chat", "Media"];
    readonly BlockingCollection<Action> queue = [];
    readonly Log log = new(statePath);
    MixerEngine engine = null!;
    Desktop? desktop;
    (string? Name, bool Muted) mic;
    bool quit, dirty, keysPaused;
    KeyScheme keys = new();
    AudioSystem audio = null!;
    (float Volume, bool Muted)? speaker;
    volatile Dictionary<string, string> keysShown = [];
    volatile string keyNote = "";
    PipeServer? pipe;

    public int Run()
    {
        using var one = new Mutex(true, @"Local\RoundtableEngine", out bool first);
        if (!first) return 3;
        QuitSignal.Listen(() => queue.Add(() => quit = true));
        UseTheme();
        audio = new(log.Write);
        recorder = new(statePath, log.Write);
        engine = new(audio, new StateStore(statePath), log.Write, () => Guard.Spawn(statePath));
        micOrder = new(engine.State, engine.Save);
        foreach (var (id, c) in engine.State.Channels) { var s = engine.Mixer[id]; s.Volume = c.Volume; s.Muted = c.Muted; s.Eq.SetGains(c.Gains); SetNoise(id, c.Noise); }
        SetMicNoise(engine.State.MicNoise);
        keys = new(engine.State.Keys);
        keysShown = keys.ToSaved();
        using var ready = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            try { desktop = new(keys.Map, k => queue.Add(() => Press(k)), OpenWindow, () => queue.Add(Toggle), () => queue.Add(() => quit = true)); }
            catch (Exception e) { log.Write("desktop: " + e); }
            ready.Set();
            if (desktop is not null) Application.Run();
        }) { Name = "desktop", IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ready.Wait();
        if (desktop?.BusyKeys.Length > 0) log.Write("shortcuts in use elsewhere: " + string.Join(", ", desktop.BusyKeys));
        Microsoft.Win32.SystemEvents.SessionEnding += (_, _) => { using var done = new ManualResetEventSlim(); queue.Add(() => { engine.Stop(); quit = true; done.Set(); }); done.Wait(4000); };
        pipe = new(View, c => queue.Add(() => Handle(c)), () => queue.Add(() => { PauseKeys(false); Hear(false); }), log.Write);
        pipe.Start();
        Do(() => engine.RestorePending());
        Do(recorder.CleanUnfinished);
        engine.Mixer.Tap = recorder;
        OutputPlayer.Stuck += () => queue.Add(Unstick);
        engine.SetHere(UserSession.InFront()); // after an update it may start behind another user
        if (engine.State.On) Do(engine.Start);
        Do(Autostart.Repair);
        Do(() => autostart = Autostart.Enabled);
        var sinceRefresh = Stopwatch.StartNew();
        Do(Poll);
        while (!quit)
        {
            if (queue.TryTake(out var action, 1000)) Do(action);
            if (unsettled && queue.Count == 0) { unsettled = false; Do(Settle); }
            if (sinceRefresh.ElapsedMilliseconds < 1000) continue;
            Do(Poll);
            if (dirty) { Do(SaveLevels); dirty = false; }
            sinceRefresh.Restart();
        }
        Do(() => Hear(false));
        bool wasOn = engine.State.On;
        engine.Stop();
        engine.State.On = wasOn;
        Do(SaveLevels);
        desktop?.End();
        // Sound is already back to normal, so a clip on its way can take its time.
        Do(recorder.Finish);
        return 0;
    }

    // Zero means off.
    readonly ConcurrentDictionary<ChannelId, float> noise = [];
    readonly ConcurrentDictionary<ChannelId, bool> noiseFailed = [];
    void SetNoise(ChannelId id, float strength)
    {
        var strip = engine.Mixer[id];
        strength = Math.Clamp(strength, 0, 1);
        if (strength > 0 && strip.Noise is null)
            try { var stage = DeepFilter.Create(id == ChannelId.Chat); stage.SetStrength(strength); strip.Noise = stage; noiseFailed[id] = false; }
            catch (Exception e) { log.Write("noise filter: " + e.Message); noiseFailed[id] = true; strength = 0; }
        else if (strength > 0) strip.Noise!.SetStrength(strength);
        else if (strip.Noise is { } old) { strip.Noise = null; old.Dispose(); }
        noise[id] = strength;
    }

    volatile bool micNoiseFailed;
    void SetMicNoise(float strength)
    {
        strength = strength > 0 ? 1 : 0;
        if (strength > 0 && recorder.MicNoise is null)
            try { recorder.MicNoise = DeepFilter.CreateAutomatic(); micNoiseFailed = false; }
            catch (Exception e) { log.Write("microphone noise filter: " + e.Message); micNoiseFailed = true; strength = 0; }
        if (strength == 0 && recorder.MicNoise is { } old) { recorder.MicNoise = null; old.Dispose(); }
        engine.State.MicNoise = strength;
        hearing?.Clean(strength > 0);
    }

    // The microphone played back to the user, only while the window asks for it.
    volatile MicMonitor? hearing;
    volatile string hearNote = "";
    void Hear(bool on)
    {
        hearNote = "";
        var old = hearing;
        hearing = null;
        old?.Dispose();
        if (!on) return;
        if (OutputId is not { } id) { hearNote = "There is no sound output to hear it on."; return; }
        var m = new MicMonitor(id, log.Write);
        try { m.Start(engine.State.MicNoise > 0); }
        catch (Exception e) { log.Write("hearing the microphone: " + e.Message); m.Dispose(); hearNote = "Could not play the microphone. Try again."; return; }
        if (m.Lost) { m.Dispose(); hearNote = "This microphone could not be opened. Bluetooth ones are left alone, because they make the headphones sound like a phone call."; return; }
        hearing = m;
    }
    void FollowHearing()
    {
        if (hearing is not { } h) return;
        h.Follow();
        if (h.Lost || h.OutputId != OutputId) Hear(true);
    }

    // Windows volumes are slow to set, so a drag only applies its newest value once the queue is empty.
    bool unsettled;
    float? wantedVolume;
    void Settle()
    {
        if (wantedVolume is { } v) { wantedVolume = null; Speaker.SetVolume(OutputId, v); speaker = Speaker.Read(OutputId); }
    }

    void Do(Action a) { try { a(); } catch (Exception e) { log.Write("error: " + e); } }
    // While off there may be no chosen output yet, so follow the Windows default.
    string? OutputId => engine.Snapshot.Headphones?.Id ?? audio.DefaultOutputId();
    bool autostart;
    Recorder recorder = null!;
    int clipsSaved;
    void SaveClip()
    {
        if (!engine.State.Clips) { desktop?.Say("Clips are off", Plum); return; }
        if (!engine.IsOn) { desktop?.Say("Roundtable is off", Plum); return; }
        bool taken = recorder.Save(ClipLength.Valid(engine.State.ClipSeconds), (file, why) => queue.Add(() =>
        {
            // The sound already told that it was clipped, so only a failure is worth a notice.
            if (file is null) desktop?.Say(why, Plum); else clipsSaved++;
        }));
        if (!taken) return;
        Chime.Play(OutputId, log.Write);
        desktop?.Say("Clipped", Pink);
    }
    readonly Stopwatch sinceLaunch = Stopwatch.StartNew();
    void Poll()
    {
        // Right after coming back, the sound of Windows may take a moment, as after a start.
        if (engine.SetHere(UserSession.InFront())) sinceLaunch.Restart();
        if (engine.Away) { Hear(false); engine.Refresh(); Do(recorder.Idle); return; }
        Do(() => Cable.KeepFromDefault(engine.State.OutputOrder, engine.State.MicOrder));
        // Right after Windows starts, its sound service may not be ready.
        if (!engine.IsOn && engine.State.On && sinceLaunch.Elapsed.TotalSeconds < 60) Do(engine.Start);
        var before = engine.Snapshot.Headphones;
        engine.Refresh();
        Do(() => { if (engine.IsOn && engine.State.Clips) recorder.Follow(engine.Game, engine.State.ClipsAlways); else recorder.Idle(); });
        if (engine.IsOn && before is not null && engine.Snapshot.Headphones is { } now && now.Id != before.Id) desktop?.Say("Sound on " + now.Name, Plum);
        Do(FollowMics);
        Do(FollowHearing);
        mic = Microphone.Read(); speaker = Speaker.Read(OutputId);
    }
    MicPriority micOrder = null!;
    volatile MicList? mics;
    void FollowMics()
    {
        var connected = Microphone.Connected();
        string? current = Microphone.CurrentId();
        if (micOrder.Follow(connected, current) is { } wanted)
        {
            // An unplugged microphone can no longer tell, so the last known mute counts too.
            Microphone.MakeDefault(wanted, mic.Muted || Microphone.Read().Muted);
            log.Write("microphone " + connected.Find(d => d.Id == wanted)?.Name);
            current = wanted;
        }
        mics = new(engine.State.MicOrder, [.. connected.Select(d => d.Id)], current);
    }
    DateTime unstuckAt = DateTime.MinValue;
    bool unsticking;
    /// <summary>Restarts the sound of Windows, at most once in ten minutes, then the mixer on top of it.</summary>
    void Unstick()
    {
        if (unsticking || DateTime.UtcNow - unstuckAt < TimeSpan.FromMinutes(10)) return;
        unsticking = true; unstuckAt = DateTime.UtcNow;
#if DEBUG
        try { File.Delete(Path.Combine(AppFolder.Path, "pretend-stuck")); } catch (IOException) { }
#endif
        desktop?.Say("The sound of Windows got stuck. Restarting it", Plum);
        System.Threading.Tasks.Task.Run(() =>
        {
            var outcome = SoundService.Restart(log.Write);
            queue.Add(() =>
            {
                unsticking = false;
                log.Write("sound service: " + outcome);
                if (outcome == SoundService.Outcome.Restarted && engine.IsOn) { engine.Stop(); engine.Start(); }
                // If the sound needs a moment longer, turning on is tried again for a minute.
                sinceLaunch.Restart();
                desktop?.Say(outcome switch
                {
                    SoundService.Outcome.Restarted => "The sound is back",
                    SoundService.Outcome.Refused => "Without permission the sound stays stuck. Restarting the PC brings it back",
                    _ => "The sound of Windows could not be restarted. Restarting the PC brings it back",
                }, Plum);
            });
        });
    }

    void Toggle() { bool was = engine.IsOn; if (was) engine.Stop(); else engine.Start(); engine.State.On = engine.IsOn || (!was && engine.Waiting); engine.Save(); desktop?.Say(engine.IsOn ? "Roundtable is on" : engine.State.On ? "Roundtable turns on when there is a sound output" : "Roundtable is off", Plum); }

    void SaveLevels()
    {
        engine.KeepVolumes();
        foreach (var id in Enum.GetValues<ChannelId>()) engine.State.Channels[id] = new(engine.Mixer[id].Volume, engine.Mixer[id].Muted, GainsOf(id), noise.GetValueOrDefault(id));
        engine.Save();
    }
    readonly ConcurrentDictionary<ChannelId, float[]> gains = [];
    float[] GainsOf(ChannelId id) => gains.TryGetValue(id, out var g) ? g : engine.State.Channels.GetValueOrDefault(id)?.Gains ?? [0, 0, 0, 0, 0];

    EngineView View()
    {
        var s = engine.Snapshot;
        var m = engine.Mixer;
        return new(s.Status, engine.IsOn, s.Headphones, s.Outputs, s.Programs, [.. Enum.GetValues<ChannelId>().Select(id => new ChannelView(id, m[id].Volume, m[id].Muted, m[id].Level, GainsOf(id), noise.GetValueOrDefault(id), noiseFailed.GetValueOrDefault(id)))],
            speaker?.Volume ?? 0, speaker?.Muted ?? false, mic.Name, mic.Muted, desktop?.BusyKeys ?? [], keysShown, keyNote, engine.State.OutputOrder, autostart, new(engine.State.Clips, recorder.Recording, clipsSaved, recorder.Saving, engine.State.ClipsAlways, ClipLength.Valid(engine.State.ClipSeconds)), m.Levels(), mics, engine.State.MicNoise, micNoiseFailed, hearing is not null, hearNote);
    }

    void PauseKeys(bool pause)
    {
        if (pause == keysPaused) return;
        keysPaused = pause;
        desktop?.SetKeys(pause ? new Dictionary<Hotkey, HotkeyCommand>() : keys.Map);
    }

    void Bind(string? id, string text)
    {
        PauseKeys(false);
        var before = keys.ToSaved();
        if (id is null || !keys.TrySet(id, text)) { keyNote = id is "Next" or "Clip" ? "Use Ctrl, Alt or Shift with another key that is not in use yet." : text == "Delete" ? "Ctrl + Alt + Delete belongs to Windows. Change the channel that uses Ctrl + Alt first." : "That key does not work here. Use F1 to F12, arrows, Home, End, Insert, Page Up or Page Down."; return; }
        desktop?.SetKeys(keys.Map);
        if (desktop?.BusyKeys.Length > 0)
        {
            keyNote = $"{string.Join(", ", desktop.BusyKeys)} is already used by another program. The previous one is back.";
            keys = new(before);
            desktop.SetKeys(keys.Map);
            return;
        }
        keyNote = "Shortcut changed.";
        StoreKeys(keys.ToSaved());
    }
    void StoreKeys(Dictionary<string, string> saved) { keysShown = keys.ToSaved(); engine.State.Keys = saved; engine.Save(); }

    void Handle(Command c)
    {
        switch (c.Name)
        {
            case "theme": UseTheme(); desktop?.UseTheme(); return;
            case "rate": pipe?.SetRate(c.Value); return;
            case "pausekeys": PauseKeys(c.Value > 0); return;
            case "bind": Bind(c.Target, c.Text ?? ""); return;
            case "michear": Hear(c.Value > 0); return;
            case "resetkeys": keys = new(); desktop?.SetKeys(keys.Map); keyNote = "Default shortcuts restored."; StoreKeys([]); return;
        }
        dirty = unsettled = true;
        switch (c.Name)
        {
            case "start" when !engine.IsOn: case "stop" when engine.IsOn: Toggle(); break;
            case "quit": quit = true; break;
            case "volume" when c.Channel is { } id: engine.Mixer[id].Volume = c.Value; break;
            case "volume": wantedVolume = Math.Clamp(c.Value, 0, 1); if (speaker is { } was) speaker = (wantedVolume.Value, was.Muted); break;
            case "mute" when c.Channel is { } id: engine.Mixer[id].Muted = c.Value > 0; break;
            case "mute": Speaker.SetMuted(OutputId, c.Value > 0); speaker = Speaker.Read(OutputId); break;
            case "assign" when c.Text is { } program: engine.Assign(program, c.Channel); break;
            case "output" when c.Text is { } id: engine.UseOutput(id); break;
            case "outputup" when c.Text is { } id: engine.RaiseOutput(id); break;
            case "micup" when c.Text is { } id: micOrder.Raise(id); Do(FollowMics); mic = Microphone.Read(); break;
            case "autostart": Autostart.Set(c.Value > 0); autostart = Autostart.Enabled; break;
            case "clip": SaveClip(); break;
            case "clips": engine.State.Clips = c.Value > 0; engine.State.ClipsAlways = c.Value > 1; engine.Save(); recorder.Retry(); if (!engine.State.Clips) recorder.Idle(); break;
            case "cliplength": engine.State.ClipSeconds = ClipLength.Valid((int)c.Value); engine.Save(); break;
            case "eq" when c.Channel is { } id && c.Gains is { Length: 5 } g: engine.Mixer[id].Eq.SetGains(g); gains[id] = g; break;
            case "noise" when c.Channel is { } id: SetNoise(id, c.Value); break;
            case "micnoise": SetMicNoise(c.Value); break;
            case "micmute": Microphone.SetMuted(c.Value > 0); mic = Microphone.Read(); break;
        }
    }

    void Press(HotkeyCommand k)
    {
        dirty = unsettled = true;
        float step = k.Action == HotkeyAction.Up ? .05f : -.05f;
        if (k.Action == HotkeyAction.SaveClip) SaveClip();
        else if (k.Action == HotkeyAction.NextOutput)
        {
            if (!engine.IsOn) { desktop?.Say("Roundtable is off", Plum); return; }
            var options = engine.Snapshot.Outputs.ToList();
            if (options.Count < 2) { desktop?.Say("There is only one output to use", Plum); return; }
            int at = options.FindIndex(d => d.Id == engine.Snapshot.Headphones?.Id);
            var next = options[(at + 1) % options.Count];
            engine.UseOutput(next.Id);
            desktop?.Say("Sound on " + next.Name, Plum);
        }
        else
        {
            mic = Microphone.Read();
            var ready = k.Targets.Where(t => WhyNot(t) is null).ToList();
            if (ready.Count == 0) { desktop?.Say(WhyNot(k.Targets[0])!, ColorOf(k.Targets[0])); return; }
            bool mute = HotkeyCommand.MuteNext(ready.Select(t => Read(t).Muted));
            foreach (var t in ready)
                if (k.Action == HotkeyAction.Mute) SetMuted(t, mute); else SetVolume(t, Read(t).Volume + step);
            mic = Microphone.Read();
            desktop?.Say(string.Join(", ", ready.Select(t => NameOf(t) + (Read(t).Muted ? " muted" : t == HotkeyTarget.Mic ? " on" : $" {Read(t).Volume * 100:F0}"))), ColorOf(ready[0]));
        }
    }

    static string NameOf(HotkeyTarget t) => t switch { HotkeyTarget.Mic => "Microphone", _ => Names[(int)t] };
    static Color ColorOf(HotkeyTarget t) => t switch { HotkeyTarget.Mic => Pink, _ => Colors[(int)t] };
    string? WhyNot(HotkeyTarget t) => t switch
    {
        HotkeyTarget.Mic => mic.Name is null ? "No microphone" : null,
        _ => engine.IsOn ? null : "Roundtable is off"
    };
    (float Volume, bool Muted) Read(HotkeyTarget t) => t switch
    {
        HotkeyTarget.Mic => (1, mic.Muted),
        _ => (engine.Mixer[(ChannelId)t].Volume, engine.Mixer[(ChannelId)t].Muted)
    };
    void SetMuted(HotkeyTarget t, bool muted)
    {
        if (t == HotkeyTarget.Mic) Microphone.SetMuted(muted); else engine.Mixer[(ChannelId)t].Muted = muted;
    }
    void SetVolume(HotkeyTarget t, float volume)
    {
        if (t != HotkeyTarget.Mic) engine.Mixer[(ChannelId)t].Volume = volume;
    }

    static void OpenWindow() => Process.Start(Environment.ProcessPath!)?.Dispose();
}
