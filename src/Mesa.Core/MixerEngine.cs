using Mesa.Core.Audio;
namespace Mesa.Core;

public enum EngineStatus { Off, Playing, WaitingForHeadphones, NoHeadphones, NeedsCable, Failed }
/// <param name="NeedsReopen">The program still plays straight to the headphones until it is reopened.</param>
public record ProgramInfo(string Name, ChannelId? Channel, bool NeedsReopen, string? Path = null);
public record EngineSnapshot(EngineStatus Status, OutputDevice? Headphones, IReadOnlyList<OutputDevice> Outputs, IReadOnlyList<ProgramInfo> Programs);

/// <summary>Moves programs to a virtual cable, which makes no sound, and plays them mixed on the chosen output. Call every method from one thread.</summary>
/// <param name="beforeChanges">Runs before Windows is touched. The guard process starts here.</param>
public sealed class MixerEngine(IAudioSystem audio, StateStore store, Action<string> log, Action beforeChanges)
{
    sealed class Captured { public required uint Root; public required MixerSource Source; public required IDisposable Capture; public HashSet<uint> Routed = [], Family = []; }
    readonly MesaState state = store.Load();
    readonly Dictionary<string, Captured> captured = [];
    // A capture always includes the programs opened by that one, as a game opened by Steam. Such a launcher plays
    // outside the mixer while the process noted here is captured, or the game would be heard twice.
    readonly Dictionary<string, uint> launchers = [];
    IDisposable? player;
    OutputDevice? headphones, cable;
    volatile bool connected;
    EngineStatus offReason = EngineStatus.Off;

    public Mixer Mixer { get; } = new();
    /// <summary>The running program of the game channel, if any.</summary>
    public (uint Pid, string Name)? Game => captured.Where(c => c.Value.Source.Channel == ChannelId.Game).Select(c => ((uint, string)?)(c.Value.Root, c.Key)).FirstOrDefault();
    public bool IsOn { get; private set; }
    /// <summary>Another Windows user is in front. Only the one in front mixes, as they share the same devices.</summary>
    public bool Away { get; private set; }
    /// <summary>Cannot run without an output or the cable, and starts by itself when they appear.</summary>
    public bool Waiting => !IsOn && offReason is (EngineStatus.NeedsCable or EngineStatus.NoHeadphones);
    public bool NeedsRestore => state.NeedsRestore;
    public MesaState State => state;
    public void Save() => store.Save(state);
    public EngineSnapshot Snapshot { get; private set; } = new(EngineStatus.Off, null, [], []);

    /// <summary>Stops when this user goes to the background, and comes back with fresh captures if it was on.</summary>
    /// <returns>True at the moment this user is back.</returns>
    public bool SetHere(bool here)
    {
        if (here != Away) return false;
        if (!here) { if (IsOn) Stop(EngineStatus.Off); Away = true; log("another user is in front"); return false; }
        Away = false;
        log("this user is back");
        if (state.On) Start();
        return true;
    }

    public void Start()
    {
        if (IsOn || Away) return;
        RestorePending();
        var outputs = audio.Outputs();
        UpdateOrder(outputs);
        headphones = Best(outputs);
        cable = DevicePicker.Cable(outputs);
        if (headphones is null || cable is null)
        {
            offReason = headphones is null ? EngineStatus.NoHeadphones : EngineStatus.NeedsCable;
            log($"cannot start, {offReason}. Windows shows {outputs.Count} outputs");
            Refresh();
            return;
        }
        try
        {
            beforeChanges();
            IsOn = true;
            LoadVolumes();
            arrived.Clear();
            seen.Clear();
            foreach (var d in outputs) seen[d.Id] = Settled;
            PlayOn(headphones.Id);
            log("on, through " + cable.Name);
            Refresh();
        }
        catch (Exception e) { log("start failed: " + e); Stop(EngineStatus.Failed); }
    }

    public void Stop() => Stop(EngineStatus.Off);

    void Stop(EngineStatus reason)
    {
        IsOn = connected = false;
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
        arrived.Clear(); // a choice made by hand stays until something is plugged or unplugged
        if (device is null || !DevicePicker.IsReal(device.Name) || (IsOn && deviceId == headphones?.Id)) return;
        SwitchTo(device);
        Refresh();
    }

    void SwitchTo(OutputDevice device)
    {
        string deviceId = device.Id;
        bool muted = false;
        if (IsOn && headphones is { } old) Try(() => muted = audio.Outputs().Any(d => d.Id == old.Id) && audio.IsMuted(old.Id));
        KeepVolumes();
        store.Save(state);
        headphones = device;
        LoadVolumes();
        if (IsOn)
        {
            player?.Dispose();
            player = null;
            connected = false;
            Try(() => audio.SetMuted(deviceId, muted));
            PlayOn(deviceId);
            log("output " + device.Name);
        }
    }

    const int Settled = 3;
    readonly Dictionary<string, int> seen = [];
    readonly HashSet<string> arrived = [];

    int Rank(OutputDevice d) => state.OutputOrder.FindIndex(o => o.Id == d.Id) is >= 0 and var i ? i : int.MaxValue;
    OutputDevice? Best(IEnumerable<OutputDevice> outputs) => outputs.Where(d => DevicePicker.IsReal(d.Name)).MinBy(Rank);

    /// <summary>New outputs go to the end. The first time, the one in use comes first.</summary>
    void UpdateOrder(IReadOnlyList<OutputDevice> outputs)
    {
        bool tidied = state.OutputOrder.RemoveAll(d => DevicePicker.IsCable(d.Name)) > 0;
        var fresh = outputs.Where(d => DevicePicker.IsReal(d.Name) && state.OutputOrder.All(o => o.Id != d.Id)).ToList();
        if (fresh.Count == 0 && !tidied) return;
        if (state.OutputOrder.Count == 0)
        {
            string? usual = audio.DefaultOutputId();
            fresh = [.. fresh.OrderBy(d => d.Id == state.PreferredOutputId ? 0 : d.Id == usual ? 1 : 2)];
        }
        state.OutputOrder = [.. state.OutputOrder, .. fresh];
        store.Save(state);
    }

    /// <summary>Makes an output more wanted than the one above it, then uses the most wanted one.</summary>
    public void RaiseOutput(string deviceId)
    {
        var order = state.OutputOrder.ToList();
        int i = order.FindIndex(d => d.Id == deviceId);
        if (i < 1) return;
        (order[i - 1], order[i]) = (order[i], order[i - 1]);
        state.OutputOrder = order;
        store.Save(state);
        if (IsOn && Best(audio.Outputs()) is { } best) UseOutput(best.Id);
    }

    /// <summary>Leaves an output that is gone, and goes to a more wanted one once it has been back for a moment.</summary>
    void FollowOrder(IReadOnlyList<OutputDevice> outputs)
    {
        foreach (var id in seen.Keys.Where(id => outputs.All(d => d.Id != id)).ToList()) { seen.Remove(id); arrived.Remove(id); }
        foreach (var d in outputs) if ((seen[d.Id] = seen.GetValueOrDefault(d.Id) + 1) == Settled) arrived.Add(d.Id);
        if (headphones is not { } current) return;
        bool gone = outputs.All(d => d.Id != current.Id);
        var next = Best(gone ? outputs : outputs.Where(d => arrived.Contains(d.Id) && Rank(d) < Rank(current)));
        if (next is null) return;
        arrived.Clear();
        SwitchTo(next);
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

    void PlayOn(string deviceId) => player = audio.Play(deviceId, Mixer, c => connected = c);

    // Versions before the cable changed the volume of programs and muted an output. These put that back after an update.
    void RestoreLevels(IReadOnlyList<AudioSession> sessions)
    {
        if (state.PreviousLevels.Count == 0) return;
        bool any = false;
        foreach (var program in sessions.GroupBy(s => s.Process))
        {
            if (!state.PreviousLevels.TryGetValue(program.Key, out var before)) continue;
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

    void RestoreOld()
    {
        Try(() => RestoreLevels(audio.Sessions()));
        if (state.SinkId is { } muted)
            Try(() =>
            {
                if (audio.Outputs().All(d => d.Id != muted)) return;
                audio.SetMuted(muted, state.SinkWasMuted);
                state.SinkId = null;
                store.Save(state);
            });
    }

    /// <summary>Puts back whatever can be put back now. Closed programs stay pending until they are seen again.</summary>
    public bool RestorePending()
    {
        if (!state.NeedsRestore) return true;
        RestoreOld();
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
        if (Away) { RestorePending(); return; }
        var outputs = audio.Outputs();
        UpdateOrder(outputs);
        if (IsOn && outputs.All(d => d.Id != cable?.Id)) { Stop(Best(outputs) is null ? EngineStatus.NoHeadphones : EngineStatus.NeedsCable); return; }
        if (IsOn) FollowOrder(outputs);
        // The user left it on, so it comes back by itself when the outputs allow.
        if (Waiting && state.On && Best(outputs) is not null && DevicePicker.Cable(outputs) is not null) { Start(); return; }
        if (!IsOn && state.NeedsRestore) RestorePending(); else if (state.SinkId is not null || state.PreviousLevels.Count > 0) RestoreOld();
        var programs = new List<ProgramInfo>();
        var all = audio.Sessions();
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
        var status = !IsOn ? offReason : connected ? EngineStatus.Playing : EngineStatus.WaitingForHeadphones;
        Snapshot = new(status, headphones, outputs.Where(d => DevicePicker.IsReal(d.Name)).ToList(), programs);
    }

    bool Follow(string name, List<AudioSession> sessions, ChannelId? channel)
    {
        if (channel is null)
        {
            Release(name);
            if (state.PreviousRoutes.ContainsKey(name)) { RestoreRoutes(name, sessions.Select(s => s.Pid)); store.Save(state); }
            return false;
        }
        if (StaysOutside(name, sessions)) return false;
        if (!state.PreviousRoutes.ContainsKey(name)) { state.PreviousRoutes[name] = audio.GetRoutes(sessions[0].Pid); store.Save(state); }
        // The process making sound decides which tree to capture.
        uint speaker = (sessions.Find(s => s.Active) ?? sessions[0]).Pid;
        if (captured.TryGetValue(name, out var c) && (!audio.IsRunning(c.Root, name) || (!c.Family.Contains(speaker) && audio.RootOf(speaker) != c.Root))) { Release(name); c = null; }
        if (c is null)
        {
            uint root = audio.RootOf(speaker);
            if (root == 0) return true;
            if (captured.Values.FirstOrDefault(o => audio.IsInside(o.Root, root)) is { } inner) { launchers[name] = inner.Root; return !StaysOutside(name, sessions); }
            // Its own launcher goes out before this one comes in.
            foreach (var (other, o) in captured.ToList()) if (audio.IsInside(root, o.Root)) { Release(other); launchers[other] = root; }
            var source = Mixer.AddSource(channel.Value, name);
            try { captured[name] = c = new() { Root = root, Source = source, Capture = audio.Capture(root, source.Write) }; }
            catch { Mixer.RemoveSource(source); throw; }
            log($"{name}: capturing {root}");
        }
        c.Family.Add(speaker);
        c.Source.Channel = channel.Value;
        foreach (var pid in sessions.Select(s => s.Pid).Distinct())
            if (!c.Routed.Contains(pid) && audio.SetRoutes(pid, audio.RoutesTo(cable!.Id))) { c.Routed.Add(pid); log($"{name} {pid} to {channel}"); }
        bool direct = sessions.Any(s => s.Active && s.DeviceId != cable!.Id);
        c.Source.Live = !direct;
        return direct;
    }

    bool StaysOutside(string name, List<AudioSession> sessions)
    {
        if (!launchers.TryGetValue(name, out uint inner)) return false;
        if (captured.Values.All(c => c.Root != inner)) { launchers.Remove(name); return false; }
        if (state.PreviousRoutes.ContainsKey(name)) { log($"{name} opened a captured program, so it plays outside"); RestoreRoutes(name, sessions.Select(s => s.Pid)); store.Save(state); }
        return true;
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
