using Mesa.Core;
using Mesa.Core.Clips;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Mesa.App;

sealed class MainWindow : Window
{
    readonly Func<EngineView?> read;
    readonly Action<Command> send;
    readonly bool forceFront;
    readonly TableView table = new();
    readonly EqView eq = new();
    readonly TextBlock status = Look.Label("", 16, Look.Soft), title = Look.Label("", 34, null, true), keyNote = Look.Label("", 15, Look.Channel[2]), example = Look.Label("", 16, Look.Soft), noiseNote = Look.Label("", 14, Look.Soft);
    readonly Button power, output, mute, micButton, noiseToggle, micNoiseToggle, micHear, autostart;
    readonly Bar noise = new Bar(Look.Text, Look.Felt2, "Noise filter strength") { MinWidth = 160, Margin = new(12, 0, 0, 0) }.Setup();
    readonly TextBlock micNoiseNote = Look.Label("", 14, Look.Soft);
    readonly float[] lastNoise = [.8f, .8f, .8f];
    readonly StackPanel programs = new(), effects = new(), order = new() { Margin = new(0, 8, 0, 0) }, micOrder = new() { Margin = new(0, 8, 0, 0) };
    readonly TextBlock updateTitle = Look.Label("", 18, Look.Room, true), updateNote = Look.Label("", 15, Look.Room);
    readonly Button updateNow, updateLater;
    readonly Border updateFill = new() { Background = Look.Room, Opacity = .18 };
    readonly Grid updateBar = new() { Background = Look.Pink, Visibility = Visibility.Collapsed };
    readonly WrapPanel presets = new() { Margin = new(0, 8, 0, 8) }, themes = new();
    readonly Button[] clipModes = new Button[3], clipLengths = new Button[ClipLength.Choices.Length];
    readonly TextBlock clipNote = Look.Label("", 14, Look.Soft), lengthNote = Look.Label("", 14, Look.Soft);
    readonly List<(Button Tab, UIElement Page)> tabs = [];
    readonly Dictionary<string, Button> keyButtons = [];
    readonly ClipsView clips;
    readonly Button clipsButton;
    readonly Grid middle = new() { Margin = new(30, 12, 30, 20) };
    readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    Popup? programMenu;
    EngineView? view;
    string micKey = "", orderKey = "", programsKey = "", presetsKey = "";
    string? recording;
    bool animating, picked = true;
    TimeSpan lastFrame;
    long lastStep = Environment.TickCount64;
    public int RingFrames => table.Rings.Frames;

    public MainWindow(Func<EngineView?> read, Action<Command> send, bool forceFront = false)
    {
        this.read = read; this.send = send; this.forceFront = forceFront;
        Title = "Roundtable"; Width = 1180; Height = 780; MinWidth = 900; MinHeight = 640; Background = Look.Room; Foreground = Look.Text; FontFamily = Look.Font; FontSize = 16;
        power = Look.Button("Turn on", () => { if (view?.Status == EngineStatus.NeedsCable) InstallCable(); else send(new(view?.On == true ? "stop" : "start")); }, Look.Text, Look.Room);
        output = Look.Button("", () => { if (view is { } v) Picker.Open(output!, v.Outputs.Select(d => (d.Name, d.Id == v.Headphones?.Id, (Action)(() => send(new("output", null, 0, d.Id)))))); });
        mute = Look.Button("", () => { if (view is { } v) send(new("mute", (ChannelId)table.Selected, v.Channels[table.Selected].Muted ? 0 : 1)); });
        micButton = Look.Button("", () => { if (view is { } v) send(new("micmute", null, v.MicMuted ? 0 : 1)); });
        autostart = Look.Button("", () => { if (view is { } v) send(new("autostart", null, v.Autostart ? 0 : 1)); });
        noiseToggle = Look.Button("", () => { if (view is { } v && table.Selected is var i) send(new("noise", (ChannelId)i, v.Channels[i].Noise > 0 ? 0 : lastNoise[i])); });
        noise.Changed += x => { if (table.Selected is var i) { lastNoise[i] = Math.Max(.05f, (float)x); send(new("noise", (ChannelId)i, lastNoise[i])); } };
        micNoiseToggle = Look.Button("", () => { if (view is { } v) send(new("micnoise", null, v.MicNoise > 0 ? 0 : 1)); });
        micHear = Look.Button("", () => { if (view is { } v) send(new("michear", null, v.MicHeard ? 0 : 1)); }); micHear.Margin = new(12, 0, 0, 0);
        eq.Changed += g => { send(new("eq", (ChannelId)table.Selected, 0, null, g)); };
        table.Changed += send;
        table.SelectionChanged += () => { picked = true; OpenTab(0); Tick(); };

        updateNow = Look.Button("Update now", () => { Updater.Install(); ShowUpdate(); }, Look.Room, Look.Text);
        updateLater = Look.Button("Later", () => { Updater.Later = true; ShowUpdate(); }, Brushes.Transparent, Look.Room);
        FillUpdateBar();

        clips = new(send) { Visibility = Visibility.Collapsed };
        clipsButton = Look.Button("Clips", () => OpenClips(clips.Visibility != Visibility.Visible)); clipsButton.Margin = new(24, 0, 0, 0);
        var top = new DockPanel { Margin = new(30, 20, 30, 0) };
        var brand = Look.Label("Roundtable", 28, null, true);
        DockPanel.SetDock(power, Dock.Right); DockPanel.SetDock(output, Dock.Right); DockPanel.SetDock(micButton, Dock.Right);
        power.Margin = output.Margin = new(12, 0, 0, 0); status.Margin = new(28, 0, 20, 0);
        foreach (var u in new UIElement[] { brand, power, output, micButton, clipsButton, status }) top.Children.Add(u);

        var tabRow = new WrapPanel { Margin = new(0, 0, 0, 12) };
        var pages = new Grid { MinHeight = 480 };
        foreach (var (name, page) in new (string, UIElement)[] { ("Channel", ChannelPage()), ("Shortcuts", KeysPage()), ("Input", InputPage()), ("Output", OutputPage()), ("Settings", SettingsPage()) })
        {
            int index = tabs.Count;
            var b = Look.Button(name, () => OpenTab(index), Brushes.Transparent);
            b.Margin = new(0, 0, 4, 0); b.FontSize = 17; b.Padding = new(11, 8, 11, 8);
            tabs.Add((b, page)); tabRow.Children.Add(b); pages.Children.Add(page);
        }
        ShowUpdate();
        OpenTab(0);
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(34, 0, 0, 0) };
        side.Children.Add(tabRow); side.Children.Add(pages);
        var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        scroll.Resources.Add(typeof(ScrollBar), Look.ThinScroll);
        middle.ColumnDefinitions.Add(new() { Width = new(1.2, GridUnitType.Star) }); middle.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        Grid.SetColumn(scroll, 1);
        foreach (var u in new UIElement[] { table, table.Rings, scroll }) middle.Children.Add(u);
        var root = new DockPanel { Background = Look.Room };
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top); DockPanel.SetDock(updateBar, Dock.Bottom); root.Children.Add(updateBar); var body = new Grid(); body.Children.Add(middle); body.Children.Add(clips); root.Children.Add(body);
        Content = root;

        timer.Tick += (_, _) => OnTimer();
        Activated += (_, _) => Pace(); Deactivated += (_, _) => Pace(); StateChanged += (_, _) => Pace();
        PreviewKeyDown += RecordKey;
        Closed += (_, _) => { timer.Stop(); StopFrames(); clips.Dispose(); };
        Pace();
        timer.Start();
        Tick();
    }

    // In use: news 30 times a second, drawn at the monitor's rate. Background: 10. Minimized: nothing to draw.
    bool Front => IsActive || forceFront;
    void Pace()
    {
        bool hidden = WindowState == WindowState.Minimized;
        timer.Interval = TimeSpan.FromMilliseconds(hidden ? 1000 : Front ? 33 : 100);
        if (!Front) { StopFrames(); StopRecording(); }
        send(new("rate", null, hidden ? 1 : Front ? 30 : 10));
    }
    void OnTimer()
    {
        if (WindowState == WindowState.Minimized) return;
        ShowUpdate();
        bool wasAway = view is null;
        Tick();
        if (wasAway && view is not null) Pace(); // a new engine does not know our rate yet
        if (!Front) { long now = Environment.TickCount64; table.Animate((now - lastStep) / 1000.0); lastStep = now; }
        else if (!animating) { animating = true; lastFrame = default; CompositionTarget.Rendering += Frame; }
    }
    void StopFrames() { if (!animating) return; animating = false; CompositionTarget.Rendering -= Frame; lastStep = Environment.TickCount64; }
    void Frame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == lastFrame) return;
        double dt = lastFrame == default ? 1 / 60.0 : Math.Min(.1, (now - lastFrame).TotalSeconds);
        lastFrame = now;
        if (!table.Animate(dt)) StopFrames(); // nothing moves until the next news
    }

    public ClipsView OpenClips(bool show)
    {
        StopRecording(); StopHearing();
        clips.Visibility = show ? Visibility.Visible : Visibility.Collapsed; middle.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        clipsButton.Content = show ? "Back to the table" : "Clips";
        return clips;
    }

    public void OpenTab(int i) { StopRecording(); StopHearing(); for (int k = 0; k < tabs.Count; k++) { tabs[k].Page.Visibility = k == i ? Visibility.Visible : Visibility.Collapsed; tabs[k].Tab.Foreground = k == i ? Look.Text : Look.Soft; tabs[k].Tab.Background = k == i ? Look.Felt : Brushes.Transparent; } }

    StackPanel ChannelPage()
    {
        var p = new StackPanel();
        var head = new DockPanel();
        DockPanel.SetDock(mute, Dock.Right); head.Children.Add(mute); head.Children.Add(title);
        p.Children.Add(head); p.Children.Add(programs);
        var clean = new DockPanel { Margin = new(0, 18, 0, 2) };
        clean.Children.Add(noiseToggle); clean.Children.Add(noise);
        var t = Look.Label("Equalizer", 16, null, true); t.Margin = new(0, 18, 0, 0);
        var names = new UniformGrid { Rows = 1 };
        foreach (var b in EqView.Bands) { var l = Look.Label(b, 14, Look.Soft); l.HorizontalAlignment = HorizontalAlignment.Center; names.Children.Add(l); }
        foreach (var u in new UIElement[] { clean, noiseNote, t, presets, eq, names }) effects.Children.Add(u);
        p.Children.Add(effects);
        return p;
    }

    StackPanel KeysPage()
    {
        var p = new StackPanel();
        UIElement Row(string text, Brush color, Button b) { var d = new DockPanel { Margin = new(0, 3, 0, 3) }; b.Width = 170; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(Look.Label(text, 17, color, true)); return d; }
        Button Key(string id, string name, Action click) { var b = keyButtons[id] = Look.Button("", click); b.Padding = new(8, 6, 8, 6); AutomationProperties.SetName(b, name); return b; }
        p.Children.Add(Look.Label("Hold the channel key", 24, null, true));
        foreach (var (id, name, color) in new[] { ("Game", "Game", Look.Area[0]), ("Chat", "Chat", Look.Area[1]), ("Media", "Media", Look.Area[2]), ("Mic", "Microphone", Look.Area[3]) })
        {
            string key = "Channel." + id;
            p.Children.Add(Row(name, color, Key(key, "Key for " + name, () => Picker.Open(keyButtons[key], KeyScheme.HoldingKeys.Select(k => (Pretty(k), view?.Keys.GetValueOrDefault(key) == k, (Action)(() => send(new("bind", Text: k, Target: key)))))))));
        }
        p.Children.Add(Look.Label("Channels with the same key change together. The microphone only mutes.", 14, Look.Soft));
        var h = Look.Label("and press the command", 24, null, true); h.Margin = new(0, 14, 0, 0); p.Children.Add(h);
        foreach (var (id, name) in new[] { ("Key.Mute", "Mute"), ("Key.Down", "Volume down"), ("Key.Up", "Volume up") }) p.Children.Add(Row(name, Look.Text, Key(id, "Key to " + name, () => StartRecording(id))));
        example.Margin = new(0, 6, 0, 14); p.Children.Add(example);
        p.Children.Add(Row("Switch sound output", Look.Text, Key("Next", "Shortcut to switch the output", () => StartRecording("Next"))));
        p.Children.Add(Row("Save clip", Look.Text, Key("Clip", "Shortcut to save a clip", () => StartRecording("Clip"))));
        var reset = Look.Button("Restore defaults", () => send(new("resetkeys"))); reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new(0, 10, 0, 8);
        p.Children.Add(reset); p.Children.Add(keyNote);
        return p;
    }

    void FillUpdateBar()
    {
        // Fills up from the left with the download.
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(updateTitle); words.Children.Add(updateNote);
        var row = new DockPanel { Margin = new(30, 12, 30, 12) };
        updateLater.Margin = new(20, 0, 8, 0);
        updateNow.VerticalAlignment = updateLater.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(updateNow, Dock.Right); DockPanel.SetDock(updateLater, Dock.Right);
        foreach (var u in new UIElement[] { updateNow, updateLater, words }) row.Children.Add(u);
        updateFill.HorizontalAlignment = HorizontalAlignment.Left; updateFill.Width = 0;
        updateBar.SizeChanged += (_, _) => ShowUpdate();
        AutomationProperties.SetLiveSetting(updateTitle, AutomationLiveSetting.Polite);
        updateBar.Children.Add(updateFill); updateBar.Children.Add(row);
    }
    /// <summary>The strip at the bottom only exists while there is something newer to install.</summary>
    void ShowUpdate()
    {
        bool busy = Updater.Busy, exporting = clips.Exporting;
        updateBar.Visibility = Updater.Found is not null && (busy || !Updater.Later) ? Visibility.Visible : Visibility.Collapsed;
        if (Updater.Found is not { } found) return;
        int percent = Updater.Percent; string problem = Updater.Problem;
        updateTitle.Text = busy ? $"{(percent == 100 ? "Installing" : "Downloading")} {found.Version}" : problem != "" ? problem : $"Version {found.Version} is here";
        updateNote.Text = busy ? percent == 100 ? "Roundtable closes and opens again by itself." : $"{percent}%"
            : exporting ? "Wait for the clip that is being exported." : problem != "" ? "You can try again." : $"You have {Updater.Current.ToString(2)}. Roundtable closes, updates and opens again.";
        updateNow.Content = problem != "" ? "Try again" : "Update now";
        updateNow.IsEnabled = !exporting;
        updateNow.Visibility = updateLater.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        updateFill.Width = busy ? updateBar.ActualWidth * percent / 100 : 0;
    }

    StackPanel InputPage()
    {
        var p = new StackPanel();
        p.Children.Add(Look.Label("Microphone priority", 24, null, true));
        p.Children.Add(Look.Label("Windows uses the first one that is connected. Programs set to the default microphone follow it.", 15, Look.Soft)); p.Children.Add(micOrder);
        var t = Look.Label("Noise", 24, null, true); t.Margin = new(0, 26, 0, 6); p.Children.Add(t);
        var clean = new StackPanel { Orientation = Orientation.Horizontal }; clean.Children.Add(micNoiseToggle); clean.Children.Add(micHear); p.Children.Add(clean);
        micNoiseNote.Margin = new(0, 6, 0, 0); p.Children.Add(micNoiseNote);
        return p;
    }

    StackPanel OutputPage()
    {
        var p = new StackPanel();
        p.Children.Add(Look.Label("Sound output priority", 24, null, true));
        p.Children.Add(Look.Label("If the first one drops, sound moves to the next. When it returns, so does the sound.", 15, Look.Soft)); p.Children.Add(order);
        var cable = Look.Label("Programs are separated with VB-CABLE, from www.vb-cable.com. VB-CABLE is a donationware, all participations are welcome.", 14, Look.Soft); cable.Margin = new(0, 26, 0, 0); p.Children.Add(cable);
        return p;
    }

    StackPanel SettingsPage()
    {
        var p = new StackPanel();
        var row = new DockPanel();
        DockPanel.SetDock(autostart, Dock.Right); row.Children.Add(autostart); row.Children.Add(Look.Label("Start with Windows", 17, null, true));
        p.Children.Add(row);
        p.Children.Add(Look.Label("Starts without a window, just the icon near the clock.", 14, Look.Soft));
        WrapPanel Choices(string title, Button[] into, IEnumerable<(string Text, Command Send)> all)
        {
            var t = Look.Label(title, 17, null, true); t.Margin = new(0, 22, 0, 8); p.Children.Add(t);
            var w = new WrapPanel(); int n = 0;
            foreach (var (text, command) in all) { var b = into[n++] = Look.Button(text, () => send(command)); b.Margin = new(0, 0, 6, 6); b.Padding = new(12, 6, 12, 6); w.Children.Add(b); }
            p.Children.Add(w); return w;
        }
        Choices("Record clips", clipModes, [("Off", new("clips", null, 0)), ("Games", new("clips", null, 1)), ("Always", new("clips", null, 2))]); p.Children.Add(clipNote);
        Choices("Clip length", clipLengths, ClipLength.Choices.Select(s => (s < 60 ? $"{s} s" : $"{s / 60} min", new Command("cliplength", null, s)))); p.Children.Add(lengthNote);
        p.Children.Add(Look.Label("Theme", 17, null, true)); ((FrameworkElement)p.Children[^1]).Margin = new(0, 22, 0, 8);
        foreach (var t in Themes.All)
        {
            bool on = t == Look.Theme;
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in new[] { t.Room, t.Game, t.Chat, t.Media }) face.Children.Add(new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Margin = new(0, 0, 4, 0), Stroke = Look.Edge, StrokeThickness = 1, Fill = (Brush)new BrushConverter().ConvertFromString(hex)! });
            var name = Look.Label(t.Name, 16, on ? Look.Room : Look.Text); name.Margin = new(6, 0, 0, 0); face.Children.Add(name);
            var b = Look.Button("", () => ChangeTheme(t), on ? Look.Text : Look.Felt); b.Content = face; b.Margin = new(0, 0, 8, 8);
            System.Windows.Automation.AutomationProperties.SetName(b, $"Theme {t.Name}" + (on ? ", in use" : ""));
            themes.Children.Add(b);
        }
        p.Children.Add(themes);
        return p;
    }

    /// <summary>Opens the same window again in the new colours.</summary>
    public MainWindow? ChangeTheme(Theme t)
    {
        if (t == Look.Theme || clips.Exporting) return null;
        Themes.Save(t); Look.Use(t); send(new("theme"));
        var at = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        var w = new MainWindow(read, send, forceFront) { WindowStartupLocation = WindowStartupLocation.Manual, Left = at.Left, Top = at.Top, Width = at.Width, Height = at.Height, ShowInTaskbar = ShowInTaskbar, ShowActivated = ShowActivated };
        w.OpenTab(4); w.table.Choose(table.Selected);
        w.Show();
        w.WindowState = WindowState;
        Close();
        return w;
    }
    void ShowOrder(EngineView v)
    {
        autostart.Content = v.Autostart ? "On" : "Off"; autostart.Background = v.Autostart ? Look.Text : Look.Felt; autostart.Foreground = v.Autostart ? Look.Room : Look.Text;
        FillOrder(order, ref orderKey, v.Order ?? [], [.. v.Outputs.Select(o => o.Id)], v.On ? v.Headphones?.Id : null, "Playing now", "outputup");
        if (v.Mics is { } m) FillOrder(micOrder, ref micKey, m.Order, m.Connected, m.Current, "In use", "micup");
    }
    void FillOrder(StackPanel panel, ref string shown, IReadOnlyList<OutputDevice> list, string[] connected, string? current, string inUse, string raise)
    {
        var key = current + "/" + string.Join("|", list) + "/" + string.Join("|", connected);
        if (key == shown) return;
        shown = key; panel.Children.Clear();
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            bool here = connected.Contains(d.Id), playing = d.Id == current;
            var row = new DockPanel { Margin = new(0, 8, 0, 0), MinHeight = 44 };
            var up = Look.Button("Move up", () => send(new(raise, null, 0, d.Id))); up.Padding = new(12, 5, 12, 5); up.FontSize = 15;
            AutomationProperties.SetName(up, "Move up " + d.Name);
            if (i > 0) { DockPanel.SetDock(up, Dock.Right); row.Children.Add(up); }
            var number = Look.Label($"{i + 1}", 26, here ? Look.Text : Look.Soft, true); number.Width = 34; DockPanel.SetDock(number, Dock.Left); row.Children.Add(number);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Look.Label(d.Name, 16, here ? Look.Text : Look.Soft));
            text.Children.Add(Look.Label(playing ? inUse : here ? "Ready" : "Disconnected", 14, playing ? Look.Channel[2] : Look.Soft));
            row.Children.Add(text); panel.Children.Add(row);
        }
    }

    string cableNote = "Roundtable needs its sound cable, a small driver that separates the programs.";
    bool cableBusy;
    /// <summary>Normally the installer did this. Windows asks for permission.</summary>
    async void InstallCable()
    {
        if (cableBusy) return;
        cableBusy = picked = true; cableNote = "Installing the sound cable…";
        int code = Mesa.Engine.Cable.Failed;
        try
        {
            using var p = System.Diagnostics.Process.Start(Environment.ProcessPath!, "--cable");
            await p.WaitForExitAsync();
            code = p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception) { }
        cableBusy = false; picked = true;
        cableNote = code switch
        {
            Mesa.Engine.Cable.Ready => "Sound cable installed. Turning on…",
            Mesa.Engine.Cable.NeedsRestart => "Restart Windows to finish installing the sound cable.",
            Mesa.Engine.Cable.Refused => "The sound cable needs your permission to be installed.",
            _ => "The sound cable was not installed. Try again, or get it at vb-cable.com."
        };
        if (code == Mesa.Engine.Cable.Ready) send(new("start"));
    }

    static string Pretty(string key) => key.Replace("+", " + ").Replace("Right", "→").Replace("Left", "←");
    void StartRecording(string id) { StopRecording(); recording = id; keyButtons[id].Content = "Press a key"; send(new("pausekeys", null, 1)); }
    // Nobody wants to go on hearing themselves after leaving the page.
    void StopHearing() { if (view?.MicHeard == true) send(new("michear")); }
    void StopRecording() { if (recording is null) return; recording = null; send(new("pausekeys", null, 0)); ShowKeys(); }
    void RecordKey(object sender, KeyEventArgs e)
    {
        if (recording is not { } id) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        if (key == Key.Escape) { StopRecording(); return; }
        // Commands are a single key: the channel's own key is added by the engine.
        var held = id is "Next" or "Clip" ? (KeyModifiers)((int)Keyboard.Modifiers & 7) : KeyModifiers.None;
        recording = null;
        send(new("bind", Text: new Hotkey(held, KeyInterop.VirtualKeyFromKey(key)).ToString(), Target: id));
    }
    void ShowKeys()
    {
        if (view is not { } v) return;
        foreach (var (id, b) in keyButtons) if (id != recording) b.Content = Pretty(v.Keys.GetValueOrDefault(id, ""));
        example.Text = $"{Pretty(v.Keys.GetValueOrDefault("Channel.Game", ""))} + {v.Keys.GetValueOrDefault("Key.Up")} turns Game up.";
        keyNote.Text = v.KeyNote != "" ? v.KeyNote : v.BusyKeys.Length == 0 ? "" : "Already used by another program: " + string.Join(", ", v.BusyKeys);
    }

    void Tick()
    {
        var latest = read();
        bool news = !ReferenceEquals(latest, view);
        view = latest;
        table.Show(view);
        if (!news && !picked) return;
        picked = false;
        power.IsEnabled = output.IsEnabled = mute.IsEnabled = view is not null;
        if (view is not { } v) { status.Text = "Starting the sound engine…"; return; }
        status.Text = v.Status switch
        {
            EngineStatus.Playing => v.Programs.Any(p => p.NeedsReopen && p.Channel is not null) ? "Reopen the programs with a ring that stays still." : "",
            EngineStatus.WaitingForHeadphones => "Headphones disconnected. Sound returns when they connect.",
            EngineStatus.NoHeadphones => "No sound output. Connect headphones or speakers.",
            EngineStatus.NeedsCable => cableNote,
            EngineStatus.Failed => "Could not turn on, and everything was put back. Try again.",
            _ => "Off. Your sound is as Windows left it."
        };
        power.Content = v.Status == EngineStatus.NeedsCable ? "Install sound cable" : v.On ? "Turn off" : "Turn on"; power.IsEnabled = !cableBusy;
        output.Content = v.Headphones is { } h ? "Sound on " + h.Name : "Choose output";
        ShowKeys();
        themes.IsEnabled = !clips.Exporting; // a new window would cancel it
        ShowOrder(v);
        if (v.Clips is { } c)
        {
            static void Mark(Button b, bool on) { b.Background = on ? Look.Text : Look.Felt; b.Foreground = on ? Look.Room : Look.Text; }
            int mode = !c.On ? 0 : c.Always ? 2 : 1;
            for (int i = 0; i < 3; i++) Mark(clipModes[i], i == mode);
            for (int i = 0; i < clipLengths.Length; i++) Mark(clipLengths[i], ClipLength.Choices[i] == c.Seconds);
            clipNote.Text = mode switch { 0 => "Nothing is recorded.", 1 => "Records the screen while a game is open in the Game area.", _ => "Records the game's screen, or the main one without a game. Anything on it can end up in a clip, and the microphone stays in use." };
            lengthNote.Text = $"How far back a clip goes. It also gets the 15 seconds after you press {Pretty(v.Keys.GetValueOrDefault("Clip", ""))}.";
        }
        micHear.IsEnabled = v.Mic is not null;
        micHear.Content = v.MicHeard ? "Stop hearing yourself" : "Hear yourself"; micHear.Background = v.MicHeard ? Look.Pink : Look.Felt; micHear.Foreground = v.MicHeard ? Look.Room : Look.Text;
        micNoiseToggle.Content = v.MicNoise > 0 ? "Removing noise" : "Remove noise"; micNoiseToggle.Background = v.MicNoise > 0 ? Look.Text : Look.Felt; micNoiseToggle.Foreground = v.MicNoise > 0 ? Look.Room : Look.Text;
        micNoiseNote.Text = v.MicNoiseFailed ? "The filter did not open. Reinstall Roundtable." : v.MicHearNote != "" ? v.MicHearNote : v.MicHeard ? (v.MicMuted ? "The microphone is muted, so there is nothing to hear." : "This is how you sound in clips. Turn the noise filter on and off to compare. Use headphones, or it whistles.") : "Cleans your voice in clips, and adjusts by itself to your room. Discord and games still get the microphone as it is, so use their own noise filter there.";
        clips.Show(v, Pretty(v.Keys.GetValueOrDefault("Clip", "")));
        int s = table.Selected;
        bool muted = v.Channels[s].Muted;
        micButton.IsEnabled = v.Mic is not null;
        micButton.Content = v.Mic is null ? "No microphone" : v.MicMuted ? "Microphone muted" : "Microphone on";
        micButton.Background = v.MicMuted || v.Mic is null ? Look.Felt : Look.Pink; micButton.Foreground = v.MicMuted || v.Mic is null ? Look.Text : Look.Room;
        title.Text = $"{Look.Names[s]} {(muted ? "muted" : $"{v.Channels[s].Volume * 100:F0}")}"; title.Foreground = Look.Channel[s];
        mute.Content = muted ? "Unmute" : "Mute";
        ShowPrograms(v, s);
        var ch = v.Channels[s];
        eq.Show(ch.Gains, Look.Channel[s]);
        if (ch.Noise > 0) lastNoise[s] = ch.Noise;
        if (!noise.Dragging) noise.Value = lastNoise[s];
        noise.Opacity = ch.Noise > 0 ? 1 : .45;
        noiseToggle.Content = ch.Noise > 0 ? "Removing noise" : "Remove noise"; noiseToggle.Background = ch.Noise > 0 ? Look.Text : Look.Felt; noiseToggle.Foreground = ch.Noise > 0 ? Look.Room : Look.Text;
        noiseNote.Text = ch.NoiseFailed ? "The filter did not open. Reinstall Roundtable." : s == (int)ChannelId.Chat ? "Cleans up the noise of people talking to you." : "Keeps only voices: music and effects go away too.";
        var pk = s + string.Join(",", ch.Gains);
        if (pk == presetsKey) return;
        presetsKey = pk; presets.Children.Clear();
        foreach (var (n, g) in Presets.All) { bool on = g.SequenceEqual(ch.Gains); var b = Look.Button(n, () => send(new("eq", (ChannelId)s, 0, null, g)), on ? Look.Text : Look.Felt, on ? Look.Room : Look.Text); b.Margin = new(0, 0, 5, 5); b.Padding = new(9, 5, 9, 5); b.FontSize = 14; presets.Children.Add(b); }
    }

    // The same moves as dragging, for the keyboard and for programs that did not fit on the table.
    void ShowPrograms(EngineView v, int s)
    {
        var key = s + string.Join("|", v.Programs);
        if (key == programsKey || programMenu?.IsOpen == true) return;
        programsKey = key; programs.Children.Clear();
        var here = v.Programs.Where(p => p.Channel == (ChannelId)s).ToList();
        if (here.Count == 0) programs.Children.Add(Look.Label("Drag a program to this area.", 16, Look.Soft));
        foreach (var p in here)
        {
            var row = new DockPanel { Margin = new(0, 8, 0, 0) };
            Button c = null!;
            c = Look.Button("Move", () => programMenu = Picker.Open(c, new ChannelId?[] { ChannelId.Game, ChannelId.Chat, ChannelId.Media, null }
                .Select(o => (o is { } x ? Look.Names[(int)x] : "Off the table", o == p.Channel, (Action)(() => send(new("assign", o, 0, p.Name)))))));
            c.Padding = new(12, 5, 12, 5); c.FontSize = 15;
            AutomationProperties.SetName(c, $"Move {p.Name} to another area");
            DockPanel.SetDock(c, Dock.Right); row.Children.Add(c);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Look.Label(p.Name));
            if (p.NeedsReopen) text.Children.Add(Look.Label("Reopen it to join the channel", 14, Look.Channel[2]));
            row.Children.Add(text); programs.Children.Add(row);
        }
    }
}
