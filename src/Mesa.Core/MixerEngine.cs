using Mesa.Core.Audio;
namespace Mesa.Core;

public enum EngineStatus { Off, Playing, WaitingForHeadphones, NoHeadphones, NeedsSecondOutput, SinkLost, Failed }
/// <param name="NeedsReopen">The program still plays straight to the headphones until it is reopened.</param>
public record ProgramInfo(string Name, ChannelId? Channel, bool NeedsReopen, string? Path = null);
public record EngineSnapshot(EngineStatus Status, OutputDevice? Headphones, IReadOnlyList<OutputDevice> Outputs, IReadOnlyList<ProgramInfo> Programs);

/// <summary>Moves programs to a muted output and plays them mixed. Call every method from one thread.</summary>
/// <param name="beforeChanges">Runs before Windows is touched. The guard process starts here.</param>
public sealed class MixerEngine(IAudioSystem audio, StateStore store, Action<string> log, Action beforeChanges)
{
    sealed class Captured { public required uint Root; public required MixerSource Source; public required IDisposable Capture; public HashSet<uint> Routed = [], Family = []; }
    readonly MesaState state = store.Load();
    readonly Dictionary<string, Captured> captured = [];
    IDisposable? player;
    OutputDevice? headphones;
    volatile bool connected;
    EngineStatus offReason = EngineStatus.Off;

    public Mixer Mixer { get; } = new();
    public bool IsOn { get; private set; }
    /// <summary>Programs play straight to the sink, unmuted, and only their Windows volume is controlled.</summary>
    public bool Simple { get; private set; }
    public bool NeedsRestore => state.NeedsRestore;
    public MesaState State => state;
    public void Save() => store.Save(state);
    public EngineSnapshot Snapshot { get; private set; } = new(EngineStatus.Off, null, [], []);

    public void Start()
    {
        if (IsOn) return;
        RestorePending();
        var plan = DevicePicker.Pick(audio.Outputs(), audio.DefaultOutputId(), state.PreferredOutputId);
        headphones = plan.Headphones;
        if (plan.Headphones is null || plan.Sink is null)
        {
            offReason = plan.Headphones is null ? EngineStatus.NoHeadphones : EngineStatus.NeedsSecondOutput;
            Refresh();
            return;
        }
        try
        {
            beforeChanges();
            // A sink still waiting to be restored already holds the original mute value.
            if (state.SinkId != plan.Sink.Id) { state.SinkWasMuted = audio.IsMuted(plan.Sink.Id); state.SinkId = plan.Sink.Id; }
            store.Save(state);
            IsOn = true;
            Simple = plan.Simple;
            LoadVolumes();
            if (Simple) PlayStraight(); else PlayMixed(plan.Headphones.Id);
            log($"on, sink {plan.Sink.Name}");
            Refresh();
        }
        catch (Exception e) { log("start failed: " + e); Stop(EngineStatus.Failed); }
    }

    public void Stop() => Stop(EngineStatus.Off);

    void Stop(EngineStatus reason)
    {
        IsOn = connected = Simple = false;
        offReason = reason;
        foreach (var name in captured.Keys.ToList()) Release(name);
        Try(() => player?.Dispose());
        player = null;
        RestorePending();
        log("off, " + reason);
        Try(Refresh);
    }

    public void Assign(string program, ChannelId? channel)
    {
        state.Choices[program] = channel;
        store.Save(state);
        Refresh();
    }

    /// <summary>Changes the headphones without interrupting the captures.</summary>
    public void UseOutput(string deviceId)
    {
        var device = audio.Outputs().FirstOrDefault(d => d.Id == deviceId);
        if (device is null || DevicePicker.IsCallMode(device.Name) || (IsOn && deviceId == headphones?.Id)) return;
        bool muted = false;
        if (IsOn && headphones is { } old) Try(() => muted = audio.Outputs().Any(d => d.Id == old.Id) && audio.IsMuted(old.Id));
        KeepVolumes();
        state.PreferredOutputId = deviceId;
        store.Save(state);
        headphones = device;
        LoadVolumes();
        if (IsOn)
        {
            player?.Dispose();
            player = null;
            connected = false;
            Simple = deviceId == state.SinkId;
            if (Simple) PlayStraight(muted); else { Try(() => audio.SetMuted(deviceId, muted)); PlayMixed(deviceId); }
        }
        Refresh();
    }

    /// <summary>Notes the channel volumes as those of the current output.</summary>
    public void KeepVolumes()
    {
        if (headphones is { } h) state.OutputVolumes[h.Id] = Enum.GetValues<ChannelId>().ToDictionary(id => id, id => Mixer[id].Volume);
    }

    // An output used for the first time starts with the volumes of the one before it.
    void LoadVolumes()
    {
        if (headphones is { } h && state.OutputVolumes.TryGetValue(h.Id, out var volumes))
            foreach (var (id, volume) in volumes) Mixer[id].Volume = volume;
    }

    void PlayMixed(string deviceId)
    {
        // Silence the sink before the volumes go back up.
        audio.SetMuted(state.SinkId!, true);
        RestoreLevels(audio.Sessions());
        player = audio.Play(deviceId, Mixer, c => connected = c);
    }

    void PlayStraight(bool muted = false)
    {
        ApplyLevels();
        audio.SetMuted(state.SinkId!, muted);
    }

    /// <summary>In simple mode, gives each program the volume of its channel. Does nothing otherwise.</summary>
    public void ApplyLevels() { if (IsOn && Simple) ApplyLevels(audio.Sessions()); }

    void ApplyLevels(IReadOnlyList<AudioSession> sessions)
    {
        var wanted = new List<(AudioSession Session, float Volume, bool Muted)>();
        bool added = false;
        foreach (var s in sessions.Where(s => s.DeviceId == state.SinkId))
        {
            if (ChannelOf(s.Process, s.Path) is not { } id) continue;
            if (!state.PreviousLevels.TryGetValue(s.Process, out var before))
            {
                state.PreviousLevels[s.Process] = before = new(s.DeviceId, s.Volume, s.Muted);
                added = true;
            }
            var strip = Mixer[id];
            wanted.Add((s, before.Volume * strip.Volume * strip.Volume, before.Muted || strip.Muted));
        }
        if (added) store.Save(state);
        foreach (var (s, volume, muted) in wanted)
            if (Math.Abs(s.Volume - volume) > .002f || s.Muted != muted) Try(() => audio.SetLevel(s.Pid, s.DeviceId, volume, muted));
    }

    void RestoreLevels(IReadOnlyList<AudioSession> sessions, string? only = null)
    {
        if (state.PreviousLevels.Count == 0) return;
        bool any = false;
        foreach (var program in sessions.GroupBy(s => s.Process))
        {
            if ((only is not null && program.Key != only) || !state.PreviousLevels.TryGetValue(program.Key, out var before)) continue;
            var there = program.Where(s => s.DeviceId == before.DeviceId).ToList();
            if (there.Count == 0) continue;
            Try(() =>
            {
                foreach (var s in there) audio.SetLevel(s.Pid, s.DeviceId, before.Volume, before.Muted);
                state.PreviousLevels.Remove(program.Key);
                any = true;
            });
        }
        if (any) store.Save(state);
    }

    ChannelId? ChannelOf(string name, string? path) => state.Choices.TryGetValue(name, out var chosen) ? chosen : AppClassifier.Suggest(name, path);

    /// <summary>Puts back whatever can be put back now. Closed programs stay pending until they are seen again.</summary>
    public bool RestorePending()
    {
        if (!state.NeedsRestore) return true;
        Try(() => RestoreLevels(audio.Sessions()));
        if (state.SinkId is { } sink)
            Try(() =>
            {
                if (audio.Outputs().All(d => d.Id != sink)) return;
                audio.SetMuted(sink, state.SinkWasMuted);
                state.SinkId = null;
            });
        Try(() =>
        {
            foreach (var program in audio.Sessions().GroupBy(s => s.Process))
                if (state.PreviousRoutes.ContainsKey(program.Key)) RestoreRoutes(program.Key, program.Select(s => s.Pid));
        });
        Try(() => store.Save(state));
        return !state.NeedsRestore;
    }

    /// <summary>Follows programs and devices that come and go. Meant to run about once a second.</summary>
    public void Refresh()
    {
        var outputs = audio.Outputs();
        if (IsOn && outputs.All(d => d.Id != state.SinkId)) { Stop(EngineStatus.SinkLost); return; }
        if (!IsOn && state.NeedsRestore) RestorePending();
        var programs = new List<ProgramInfo>();
        var all = audio.Sessions();
        if (IsOn && Simple) ApplyLevels(all); else if (IsOn) RestoreLevels(all);
        var sessions = all.GroupBy(s => s.Process).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (name, list) in sessions.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var channel = ChannelOf(name, list[0].Path);
            bool direct = false;
            if (IsOn)
                try { direct = Follow(name, list, channel); }
                catch (Exception e) { log($"{name}: {e.Message}"); direct = true; }
            programs.Add(new(name, channel, direct, list[0].Path));
        }
        foreach (var (name, c) in captured.ToList())
            if (!sessions.ContainsKey(name) && !audio.IsRunning(c.Root, name)) Release(name);
        var status = !IsOn ? offReason : Simple || connected ? EngineStatus.Playing : EngineStatus.WaitingForHeadphones;
        Snapshot = new(status, headphones, outputs.Where(d => !DevicePicker.IsCallMode(d.Name)).ToList(), programs);
    }

    bool Follow(string name, List<AudioSession> sessions, ChannelId? channel)
    {
        if (channel is null)
        {
            Release(name);
            RestoreLevels(sessions, name);
            if (state.PreviousRoutes.ContainsKey(name)) { RestoreRoutes(name, sessions.Select(s => s.Pid)); store.Save(state); }
            return false;
        }
        if (!state.PreviousRoutes.ContainsKey(name)) { state.PreviousRoutes[name] = audio.GetRoutes(sessions[0].Pid); store.Save(state); }
        // The process making sound decides which tree to capture.
        uint speaker = (sessions.Find(s => s.Active) ?? sessions[0]).Pid;
        if (captured.TryGetValue(name, out var c) && (!audio.IsRunning(c.Root, name) || (!c.Family.Contains(speaker) && audio.RootOf(speaker) != c.Root))) { Release(name); c = null; }
        if (c is null)
        {
            uint root = audio.RootOf(speaker);
            if (root == 0) return true;
            var source = Mixer.AddSource(channel.Value);
            try { captured[name] = c = new() { Root = root, Source = source, Capture = audio.Capture(root, source.Write) }; }
            catch { Mixer.RemoveSource(source); throw; }
            log($"{name}: capturing {root}");
        }
        c.Family.Add(speaker);
        c.Source.Channel = channel.Value;
        foreach (var pid in sessions.Select(s => s.Pid).Distinct())
            if (!c.Routed.Contains(pid) && audio.SetRoutes(pid, audio.RoutesTo(state.SinkId!))) { c.Routed.Add(pid); log($"{name} {pid} to {channel}"); }
        bool direct = sessions.Any(s => s.Active && s.DeviceId != state.SinkId);
        c.Source.Live = !direct && !Simple;
        return direct;
    }

    void RestoreRoutes(string name, IEnumerable<uint> pids)
    {
        var previous = state.PreviousRoutes[name];
        bool ok = true;
        foreach (var pid in pids.Distinct()) ok &= audio.SetRoutes(pid, previous);
        if (ok) state.PreviousRoutes.Remove(name);
        log($"{name} route {(ok ? "restored" : "still pending")}");
    }

    void Release(string name)
    {
        if (!captured.Remove(name, out var c)) return;
        Mixer.RemoveSource(c.Source);
        Try(c.Capture.Dispose);
    }

    void Try(Action a) { try { a(); } catch (Exception e) { log(e.Message); } }
}
