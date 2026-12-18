using Mesa.Core;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
namespace Mesa.Engine;

/// <summary>Runs the engine: every change goes through one queue, handled on one thread.</summary>
sealed class Host(string statePath)
{
    static readonly Color[] Colors = [.. new[] { "#ff8438", "#a8dcff", "#ffd447" }.Select(ColorTranslator.FromHtml)];
    static readonly Color Pink = ColorTranslator.FromHtml("#ff9fc6"), Plum = ColorTranslator.FromHtml("#5b2150");
    static readonly string[] Names = ["Jogo", "Conversa", "Mídia"];
    readonly BlockingCollection<Action> queue = [];
    readonly Log log = new(statePath);
    MixerEngine engine = null!;
    Desktop? desktop;
    (string? Name, float Volume, bool Muted) mic;
    bool quit, dirty, keysPaused;
    Hotkeys keys = new();
    volatile Dictionary<string, string> keysShown = [];
    volatile string keyNote = "";
    PipeServer? pipe;

    public int Run()
    {
        using var one = new Mutex(true, @"Local\MesaEngine", out bool first);
        if (!first) return 3;
        engine = new(new AudioSystem(log.Write), new StateStore(statePath), log.Write, () => Guard.Spawn(statePath));
        foreach (var (id, c) in engine.State.Channels) { var s = engine.Mixer[id]; s.Volume = c.Volume; s.Muted = c.Muted; s.Eq.SetGains(c.Gains); SetNoise(id, c.Noise); }
        engine.Mixer.Master = engine.State.Master;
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
        pipe = new(View, c => queue.Add(() => Handle(c)), () => queue.Add(() => PauseKeys(false)), log.Write);
        pipe.Start();
        Do(() => engine.RestorePending());
        if (engine.State.On) Do(engine.Start);
        var sinceRefresh = Stopwatch.StartNew();
        Do(Poll);
        while (!quit)
        {
            if (queue.TryTake(out var action, 1000)) Do(action);
            if (sinceRefresh.ElapsedMilliseconds < 1000) continue;
            Do(Poll);
            if (dirty) { Do(SaveLevels); dirty = false; }
            sinceRefresh.Restart();
        }
        bool wasOn = engine.State.On;
        engine.Stop();
        engine.State.On = wasOn;
        Do(SaveLevels);
        desktop?.End();
        return 0;
    }

    // Zero means off. The last strength is kept so a shortcut can bring it back.
    readonly ConcurrentDictionary<ChannelId, float> noise = [], lastNoise = [];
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
        if (strength > 0) lastNoise[id] = strength;
    }

    void Do(Action a) { try { a(); } catch (Exception e) { log.Write("error: " + e); } }
    void Poll() { engine.Refresh(); mic = Microphone.Read(); }
    void Toggle() { if (engine.IsOn) engine.Stop(); else engine.Start(); engine.State.On = engine.IsOn; engine.Save(); desktop?.Say(engine.IsOn ? "Mesa ligado" : "Mesa desligado", Plum); }

    void SaveLevels()
    {
        foreach (var id in Enum.GetValues<ChannelId>()) engine.State.Channels[id] = new(engine.Mixer[id].Volume, engine.Mixer[id].Muted, GainsOf(id), noise.GetValueOrDefault(id));
        engine.State.Master = engine.Mixer.Master;
        engine.Save();
    }
    readonly ConcurrentDictionary<ChannelId, float[]> gains = [];
    float[] GainsOf(ChannelId id) => gains.TryGetValue(id, out var g) ? g : engine.State.Channels.GetValueOrDefault(id)?.Gains ?? [0, 0, 0, 0, 0];

    EngineView View()
    {
        var s = engine.Snapshot;
        var m = engine.Mixer;
        return new(s.Status, engine.IsOn, s.Headphones, s.Outputs, s.Programs, [.. Enum.GetValues<ChannelId>().Select(id => new ChannelView(id, m[id].Volume, m[id].Muted, m[id].Level, GainsOf(id), noise.GetValueOrDefault(id), noiseFailed.GetValueOrDefault(id)))],
            m.Master, m.MasterMuted, mic.Name, mic.Volume, mic.Muted, desktop?.BusyKeys ?? [], keysShown, keyNote);
    }

    void PauseKeys(bool pause)
    {
        if (pause == keysPaused) return;
        keysPaused = pause;
        desktop?.SetKeys(pause ? new Dictionary<Hotkey, HotkeyCommand>() : keys.Map);
    }

    void Bind(string? target, string text)
    {
        PauseKeys(false);
        if (HotkeyCommand.FromId(target) is not { } command) return;
        var before = keys.ToSaved();
        if (text == "") { keys.Remove(command); keyNote = ""; }
        else
        {
            Hotkey key;
            try { key = Hotkey.Parse(text); } catch (FormatException) { keyNote = "Use Ctrl, Alt ou Shift junto com outra tecla."; return; }
            if (!keys.TryChange(command, key)) { keyNote = $"{key} já é usado por outro comando do Mesa."; return; }
        }
        desktop?.SetKeys(keys.Map);
        if (text != "" && desktop?.BusyKeys.Contains(Hotkey.Parse(text).ToString()) == true)
        {
            keys = new(before);
            desktop.SetKeys(keys.Map);
            keyNote = $"{text} já é usado por outro programa.";
            return;
        }
        if (text != "") keyNote = "Atalho trocado.";
        StoreKeys(keys.ToSaved());
    }
    void StoreKeys(Dictionary<string, string> saved) { keysShown = keys.ToSaved(); engine.State.Keys = saved; engine.Save(); }

    void Handle(Command c)
    {
        switch (c.Name)
        {
            case "rate": pipe?.SetRate(c.Value); return;
            case "pausekeys": PauseKeys(c.Value > 0); return;
            case "bind": Bind(c.Target, c.Text ?? ""); return;
            case "resetkeys": keys = new(); desktop?.SetKeys(keys.Map); keyNote = "Atalhos originais de volta."; StoreKeys([]); return;
        }
        dirty = true;
        switch (c.Name)
        {
            case "start" when !engine.IsOn: case "stop" when engine.IsOn: Toggle(); break;
            case "quit": quit = true; break;
            case "volume" when c.Channel is { } id: engine.Mixer[id].Volume = c.Value; break;
            case "volume": engine.Mixer.Master = c.Value; break;
            case "mute" when c.Channel is { } id: engine.Mixer[id].Muted = c.Value > 0; break;
            case "mute": engine.Mixer.MasterMuted = c.Value > 0; break;
            case "assign" when c.Text is { } program: engine.Assign(program, c.Channel); break;
            case "output" when c.Text is { } id: engine.UseOutput(id); break;
            case "eq" when c.Channel is { } id && c.Gains is { Length: 5 } g: engine.Mixer[id].Eq.SetGains(g); gains[id] = g; break;
            case "noise" when c.Channel is { } id: SetNoise(id, c.Value); break;
            case "micvolume": Microphone.SetVolume(c.Value); mic = Microphone.Read(); break;
            case "micmute": Microphone.SetMuted(c.Value > 0); mic = Microphone.Read(); break;
        }
    }

    void Press(HotkeyCommand k)
    {
        dirty = true;
        float step = k.Action == HotkeyAction.Up ? .05f : -.05f;
        if (k.Action == HotkeyAction.NextOutput)
        {
            var options = engine.Snapshot.Outputs.Where(d => d.Id != engine.State.SinkId).ToList();
            if (options.Count < 2) { desktop?.Say("Só há uma saída para usar", Plum); return; }
            int at = options.FindIndex(d => d.Id == engine.Snapshot.Headphones?.Id);
            var next = options[(at + 1) % options.Count];
            engine.UseOutput(next.Id);
            desktop?.Say("Som em " + next.Name, Plum);
        }
        else if (k.Target == HotkeyTarget.Mic)
        {
            mic = Microphone.Read();
            if (mic.Name is null) { desktop?.Say("Nenhum microfone", Pink); return; }
            if (k.Action == HotkeyAction.Mute) Microphone.SetMuted(!mic.Muted); else Microphone.SetVolume(mic.Volume + step);
            mic = Microphone.Read();
            desktop?.Say(k.Action != HotkeyAction.Mute ? $"Microfone {mic.Volume * 100:F0}" : mic.Muted ? "Microfone no mudo" : "Microfone ligado", Pink);
        }
        else if (!engine.IsOn) desktop?.Say("Mesa está desligado", Plum);
        else if (k.Target == HotkeyTarget.Master)
        {
            var m = engine.Mixer;
            if (k.Action == HotkeyAction.Mute) m.MasterMuted = !m.MasterMuted; else m.Master += step;
            desktop?.Say(m.MasterMuted ? "Tudo no mudo" : $"Geral {m.Master * 100:F0}", Plum);
        }
        else
        {
            int i = k.Target - HotkeyTarget.Game;
            var s = engine.Mixer[(ChannelId)i];
            if (k.Action == HotkeyAction.ToggleNoise)
            {
                SetNoise((ChannelId)i, s.Noise is null ? lastNoise.GetValueOrDefault((ChannelId)i, .8f) : 0);
                desktop?.Say(noiseFailed.GetValueOrDefault((ChannelId)i) ? "O filtro de ruído não abriu" : s.Noise is null ? $"{Names[i]} sem filtro de ruído" : $"Tirando ruído de {Names[i]}", Colors[i]);
                return;
            }
            if (k.Action == HotkeyAction.Mute) s.Muted = !s.Muted; else s.Volume += step;
            desktop?.Say(s.Muted ? $"{Names[i]} no mudo" : $"{Names[i]} {s.Volume * 100:F0}", Colors[i]);
        }
    }

    void OpenWindow()
    {
        var app = Path.Combine(AppContext.BaseDirectory, "Mesa.exe");
        if (File.Exists(app)) Process.Start(app)?.Dispose(); else log.Write("window not found");
    }
}
