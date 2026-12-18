using Mesa.Core;
using System.Windows;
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
    readonly TableView table = new();
    readonly EqView eq = new();
    readonly TextBlock status = Look.Label("", 16, Look.Soft), title = Look.Label("", 34, null, true), micText = Look.Label("", 16, Look.Room, true), busy = Look.Label("", 15, Look.Channel[2]);
    readonly Button power, output, mute, micMute, noiseToggle;
    readonly Bar mic = new Bar(Look.Room, Look.Edge, "Volume do microfone") { Width = 220 }.Setup(), noise = new Bar(Look.Text, Look.Felt2, "Força do filtro de ruído") { MinWidth = 160, Margin = new(12, 0, 0, 0) }.Setup();
    readonly TextBlock noiseNote = Look.Label("", 14, Look.Soft);
    readonly float[] lastNoise = [.8f, .8f, .8f];
    readonly StackPanel programs = new();
    readonly WrapPanel presets = new() { Margin = new(0, 8, 0, 8) };
    Popup? programMenu;
    readonly List<(Button Tab, UIElement Page)> tabs = [];
    EngineView? view;
    string programsKey = "", presetsKey = "";
    readonly Dictionary<string, Button> keyButtons = [];
    string? recording;
    EngineView? last;
    bool animating;
    TimeSpan lastFrame;
    long lastStep = Environment.TickCount64;
    public int RingFrames => table.Rings.Frames;

    public MainWindow(Func<EngineView?> read, Action<Command> send, bool forceFront = false)
    {
        this.read = read; this.send = send; ForceFront = forceFront;
        Title = "Mesa"; Width = 1180; Height = 780; MinWidth = 900; MinHeight = 660; Background = Look.Room; Foreground = Look.Text; FontFamily = Look.Font; FontSize = 16;
        power = Look.Button("Ligar", () => send(new(view?.On == true ? "stop" : "start")), Look.Text, Look.Room);
        output = Look.Button("", OpenOutputs);
        mute = Look.Button("", () => { if (view is { } v) send(new("mute", (ChannelId)table.Selected, v.Channels[table.Selected].Muted ? 0 : 1)); });
        micMute = Look.Button("", () => { if (view is { } v) send(new("micmute", null, v.MicMuted ? 0 : 1)); }, Look.Room);
        noiseToggle = Look.Button("", () => { if (view is { } v) { int i = table.Selected; send(new("noise", (ChannelId)i, v.Channels[i].Noise > 0 ? 0 : lastNoise[i])); } });
        mic.Changed += v => send(new("micvolume", null, (float)v));
        noise.Changed += v => { int i = table.Selected; lastNoise[i] = Math.Max(.05f, (float)v); send(new("noise", (ChannelId)i, lastNoise[i])); };
        table.Changed += send;
        table.SelectionChanged += () => { picked = true; Tick(); };
        eq.Changed += g => { send(new("eq", (ChannelId)table.Selected, 0, null, g)); };

        var top = new DockPanel { Margin = new(30, 20, 30, 0) };
        var brand = Look.Label("Mesa", 28, null, true);
        DockPanel.SetDock(brand, Dock.Left); DockPanel.SetDock(power, Dock.Right); DockPanel.SetDock(output, Dock.Right);
        power.Margin = new(12, 0, 0, 0); status.Margin = new(28, 0, 20, 0);
        foreach (UIElement u in new UIElement[] { brand, power, output, status }) top.Children.Add(u);

        var micRow = new DockPanel { LastChildFill = false };
        foreach (FrameworkElement u in new FrameworkElement[] { micText, micMute }) { u.Margin = new(0, 0, 18, 0); micRow.Children.Add(u); }
        DockPanel.SetDock(mic, Dock.Right); micRow.Children.Add(mic);
        var micBar = new Border { Background = Look.Pink, CornerRadius = new(28), Padding = new(26, 9, 26, 9), Margin = new(30, 0, 30, 22), Child = micRow };

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 12) };
        var pages = new Grid { MinHeight = 470 };
        foreach (var (name, page) in new (string, UIElement)[] { ("Canal", ChannelPage()), ("Atalhos", KeysPage()), ("Automático", AutoPage()) })
        {
            int index = tabs.Count;
            var b = Look.Button(name, () => OpenTab(index), Brushes.Transparent);
            b.Margin = new(0, 0, 8, 0); b.FontSize = 18;
            tabs.Add((b, page)); tabRow.Children.Add(b); pages.Children.Add(page);
        }
        OpenTab(0);
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(34, 0, 0, 0) };
        side.Children.Add(tabRow); side.Children.Add(pages);
        var middle = new Grid { Margin = new(30, 10, 30, 14) };
        middle.ColumnDefinitions.Add(new() { Width = new(1.15, GridUnitType.Star) }); middle.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        scroll.Resources.Add(typeof(ScrollBar), Look.ThinScroll);
        Grid.SetColumn(scroll, 1); middle.Children.Add(table); middle.Children.Add(table.Rings); middle.Children.Add(scroll);
        var root = new DockPanel { Background = Look.Room };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(micBar, Dock.Bottom);
        root.Children.Add(top); root.Children.Add(micBar); root.Children.Add(middle);
        Content = root;

        var timer = new DispatcherTimer(DispatcherPriority.Background) { };
        void Pace()
        {
            // In use: news 30 times a second, drawn at the monitor's rate. Background: 10. Minimized: nothing to draw.
            bool front = IsActive || ForceFront, hidden = WindowState == WindowState.Minimized;
            timer.Interval = TimeSpan.FromMilliseconds(hidden ? 1000 : front ? 33 : 100);
            if (!front) { StopFrames(); StopRecording(); }
            send(new("rate", null, hidden ? 1 : front ? 30 : 10));
        }
        timer.Tick += (_, _) =>
        {
            if (WindowState == WindowState.Minimized) return;
            var before = last;
            Tick();
            if (before is null && last is not null) Pace();
            if (IsActive || ForceFront) { if (!animating) { animating = true; lastFrame = default; CompositionTarget.Rendering += Frame; } }
            else { long now = Environment.TickCount64; table.Animate((now - lastStep) / 1000.0); lastStep = now; }
        };
        Activated += (_, _) => Pace(); Deactivated += (_, _) => Pace(); StateChanged += (_, _) => Pace();
        PreviewKeyDown += RecordKey;
        Pace();
        timer.Start();
        Closed += (_, _) => { timer.Stop(); StopFrames(); };
        Tick();
    }

    bool ForceFront { get; }
    void StopFrames() { if (animating) { animating = false; CompositionTarget.Rendering -= Frame; lastStep = Environment.TickCount64; } }
    void Frame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == lastFrame) return;
        double dt = lastFrame == default ? 1 / 60.0 : Math.Min(.1, (now - lastFrame).TotalSeconds);
        lastFrame = now;
        // Nothing left to move: stop until the next news, so a silent window costs almost nothing.
        if (!table.Animate(dt)) StopFrames();
    }

    void StartRecording(string id) { StopRecording(); recording = id; keyButtons[id].Content = "Aperte a tecla"; send(new("pausekeys", null, 1)); }
    void StopRecording() { if (recording is null) return; recording = null; send(new("pausekeys", null, 0)); ShowKeys(); }
    void RecordKey(object sender, KeyEventArgs e)
    {
        if (recording is not { } id) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        var held = Keyboard.Modifiers;
        if (key == Key.Escape) { StopRecording(); return; }
        string text = key is Key.Back or Key.Delete && held == ModifierKeys.None ? "" : new Hotkey((KeyModifiers)((int)held & 7), KeyInterop.VirtualKeyFromKey(key)).ToString();
        recording = null;
        send(new("bind", Text: text, Target: id));
    }
    void ShowKeys()
    {
        foreach (var (id, b) in keyButtons)
            if (id != recording) b.Content = view?.Keys.GetValueOrDefault(id) is { Length: > 0 } t ? (t.Count(x => x == '+') > 1 ? t : t.Replace("+", " + ")).Replace("Right", "→").Replace("Left", "←") : "Nenhum";
    }
    Button KeyButton(HotkeyCommand c)
    {
        var b = Look.Button("", () => StartRecording(c.Id));
        b.Padding = new(2, 6, 2, 6); b.Margin = new(0, 3, 4, 3); b.FontSize = 13;
        System.Windows.Automation.AutomationProperties.SetName(b, $"Trocar atalho {c.Id}");
        return keyButtons[c.Id] = b;
    }

    public void OpenTab(int i) { for (int k = 0; k < tabs.Count; k++) { tabs[k].Page.Visibility = k == i ? Visibility.Visible : Visibility.Collapsed; tabs[k].Tab.Foreground = k == i ? Look.Text : Look.Soft; tabs[k].Tab.Background = k == i ? Look.Felt : Brushes.Transparent; } }

    StackPanel ChannelPage()
    {
        var p = new StackPanel();
        var head = new DockPanel();
        DockPanel.SetDock(mute, Dock.Right); head.Children.Add(mute); head.Children.Add(title);
        p.Children.Add(head); p.Children.Add(programs);
        var clean = new DockPanel { Margin = new(0, 18, 0, 2) };
        clean.Children.Add(noiseToggle); clean.Children.Add(noise);
        p.Children.Add(clean); p.Children.Add(noiseNote);
        var t = Look.Label("Equalizador", 16, null, true); t.Margin = new(0, 18, 0, 0); p.Children.Add(t);
        p.Children.Add(presets); p.Children.Add(eq);
        var names = new UniformGrid { Rows = 1 };
        foreach (var b in EqView.Bands) { var l = Look.Label(b, 14, Look.Soft); l.HorizontalAlignment = HorizontalAlignment.Center; names.Children.Add(l); }
        p.Children.Add(names);
        return p;
    }

    StackPanel KeysPage()
    {
        var p = new StackPanel();
        p.Children.Add(Look.Label("Uma tecla por canal, três comandos", 26, null, true));
        var note = Look.Label("Clique em um atalho e aperte a tecla nova. Esc cancela, Delete deixa sem atalho.", 16, Look.Soft); note.Margin = new(0, 6, 0, 14); p.Children.Add(note);
        var g = new Grid();
        for (int c = 0; c < 5; c++) g.ColumnDefinitions.Add(new() { Width = c == 0 ? new(100) : new(1, GridUnitType.Star) });
        void Put(UIElement u, int r, int c) { while (g.RowDefinitions.Count <= r) g.RowDefinitions.Add(new() { Height = GridLength.Auto }); Grid.SetRow(u, r); Grid.SetColumn(u, c); g.Children.Add(u); }
        string[] heads = ["", "Mudo", "Abaixar", "Aumentar", "Tirar ruído"];
        for (int c = 1; c < 5; c++) Put(Look.Label(heads[c], 15, Look.Soft), 0, c);
        var rows = new[] { (HotkeyTarget.Game, "Jogo", Look.Channel[0]), (HotkeyTarget.Chat, "Conversa", Look.Channel[1]), (HotkeyTarget.Media, "Mídia", Look.Channel[2]), (HotkeyTarget.Mic, "Microfone", Look.Pink), (HotkeyTarget.Master, "Geral", Look.Text) };
        for (int r = 0; r < rows.Length; r++)
        {
            var n = Look.Label(rows[r].Item2, 17, rows[r].Item3, true); n.Margin = new(0, 8, 0, 8); Put(n, r + 1, 0);
            foreach (var a in new[] { HotkeyAction.Mute, HotkeyAction.Down, HotkeyAction.Up })
                Put(KeyButton(new(a, rows[r].Item1)), r + 1, 1 + (int)a);
            if (r < 3) Put(KeyButton(new(HotkeyAction.ToggleNoise, rows[r].Item1)), r + 1, 4);
        }
        p.Children.Add(g);
        var o = Look.Label("Trocar a saída de som", 16); Put(o, 6, 0); Grid.SetColumnSpan(o, 2); Put(KeyButton(new(HotkeyAction.NextOutput, HotkeyTarget.None)), 6, 2);
        var reset = Look.Button("Voltar aos atalhos originais", () => send(new("resetkeys"))); reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new(0, 14, 0, 10);
        p.Children.Add(reset); p.Children.Add(busy);
        return p;
    }

    static StackPanel AutoPage()
    {
        var p = new StackPanel();
        p.Children.Add(Look.Label("O que o Mesa faz sozinho", 26, null, true));
        foreach (var (h, t) in new[] { ("Fone certo", "Usa o som estéreo e nunca o modo chamada, que derruba a qualidade."), ("Programas no canal certo", "Reconhece jogos, chamadas e navegadores. Se você mudar um, ele lembra."), ("Fone caiu, fone voltou", "Espera e reconecta sozinho."), ("Som sempre devolvido", "Se o Mesa fechar ou falhar, um vigia põe os programas na saída de antes.") })
        { var a = Look.Label(h, 17, null, true); a.Margin = new(0, 16, 0, 0); p.Children.Add(a); p.Children.Add(Look.Label(t, 16, Look.Soft)); }
        return p;
    }

    bool picked = true;
    void OpenOutputs()
    {
        if (view is { } v) Picker.Open(output, v.Outputs.Select(d => (d.Name, d.Id == v.Headphones?.Id, (Action)(() => send(new("output", null, 0, d.Id))))));
    }

    void Tick()
    {
        view = read();
        bool news = !ReferenceEquals(view, last);
        last = view;
        table.Show(view);
        if (!news && !picked) return;
        picked = false;
        power.IsEnabled = output.IsEnabled = mic.IsEnabled = view is not null;
        if (view is not { } v) { status.Text = "Abrindo o motor de som…"; return; }
        status.Text = v.Status switch
        {
            EngineStatus.Playing => v.Programs.Any(p => p.NeedsReopen && p.Channel is not null) ? "Ligado. Reabra os programas marcados para entrarem no canal." : "Ligado. Tudo no lugar.",
            EngineStatus.WaitingForHeadphones => "Fone desconectado. O som volta sozinho quando ele ligar.",
            EngineStatus.NoHeadphones => "Nenhuma saída de som. Conecte um fone ou uma caixa.",
            EngineStatus.NeedsSecondOutput => "Falta uma segunda saída ativa, como o som do monitor. Ative em Configurações do Windows, Som.",
            EngineStatus.SinkLost => "O monitor desligou, então o Mesa parou e devolveu o som. Ligue de novo quando ele voltar.",
            EngineStatus.Failed => "Não consegui ligar e devolvi tudo. Tente de novo.",
            _ => "Desligado. Seu som está como o Windows deixou."
        };
        power.Content = v.On ? "Desligar" : "Ligar";
        output.Content = v.Headphones is { } h ? "Som em " + h.Name : "Escolher saída";
        int s = table.Selected; var ch = v.Channels[s];
        title.Text = $"{Look.Names[s]} {(ch.Muted ? "no mudo" : $"{ch.Volume * 100:F0}")}"; title.Foreground = Look.Channel[s];
        mute.Content = ch.Muted ? "Ligar" : "Deixar mudo";
        eq.Show(ch.Gains, Look.Channel[s]);
        micText.Text = v.Mic is null ? "Nenhum microfone" : $"Microfone {(v.MicMuted ? "no mudo" : $"{v.MicVolume * 100:F0}")}";
        micMute.Content = v.MicMuted ? "Ligar" : "Deixar mudo"; micMute.IsEnabled = v.Mic is not null;
        if (!mic.Dragging) mic.Value = v.MicVolume;
        if (ch.Noise > 0) lastNoise[s] = ch.Noise;
        if (!noise.Dragging) noise.Value = ch.Noise > 0 ? ch.Noise : lastNoise[s];
        noise.Opacity = ch.Noise > 0 ? 1 : .45;
        noiseToggle.Content = ch.Noise > 0 ? "Tirando ruído" : "Tirar ruído"; noiseToggle.Background = ch.Noise > 0 ? Look.Text : Look.Felt; noiseToggle.Foreground = ch.Noise > 0 ? Look.Room : Look.Text;
        noiseNote.Text = ch.NoiseFailed ? "O filtro não abriu. Reinstale o Mesa." : s == (int)ChannelId.Chat ? "Limpa o barulho de quem fala com você." : "Deixa só as vozes: música e efeitos também somem.";
        busy.Text = v.KeyNote != "" ? v.KeyNote : v.BusyKeys.Length == 0 ? "" : "Já usados por outro programa: " + string.Join(", ", v.BusyKeys);
        ShowKeys();

        var key = s + string.Join("|", v.Programs);
        if (key != programsKey && programMenu?.IsOpen != true)
        {
            programsKey = key; programs.Children.Clear();
            foreach (var p in v.Programs.OrderByDescending(p => p.Channel == (ChannelId)s))
            {
                var row = new DockPanel { Margin = new(0, 10, 0, 0) };
                Button c = null!;
                c = Look.Button(p.Channel is { } id ? Look.Names[(int)id] : "Não mexer", () => programMenu = Picker.Open(c, new ChannelId?[] { null, ChannelId.Game, ChannelId.Chat, ChannelId.Media }
                    .Select(o => (o is { } x ? Look.Names[(int)x] : "Não mexer", o == p.Channel, (Action)(() => send(new("assign", o, 0, p.Name)))))));
                c.MinWidth = 120; c.Padding = new(12, 5, 12, 5); c.FontSize = 15;
                System.Windows.Automation.AutomationProperties.SetName(c, $"Canal de {p.Name}");
                DockPanel.SetDock(c, Dock.Right); row.Children.Add(c);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(Look.Label(p.Name, 16, p.Channel is { } pc ? Look.Channel[(int)pc] : Look.Soft));
                if (p.NeedsReopen && p.Channel is not null) text.Children.Add(Look.Label("Reabra para entrar no canal", 14, Look.Channel[2]));
                row.Children.Add(text); programs.Children.Add(row);
            }
            if (v.Programs.Count == 0) programs.Children.Add(Look.Label("Nenhum programa com som. Dê play em alguma coisa.", 16, Look.Soft));
        }
        var pk = s + string.Join(",", ch.Gains);
        if (pk != presetsKey)
        {
            presetsKey = pk; presets.Children.Clear();
            foreach (var (n, g) in Presets.All) { bool on = g.SequenceEqual(ch.Gains); var b = Look.Button(n, () => send(new("eq", (ChannelId)s, 0, null, g)), on ? Look.Text : Look.Felt, on ? Look.Room : Look.Text); b.Margin = new(0, 0, 5, 5); b.Padding = new(9, 5, 9, 5); b.FontSize = 14; presets.Children.Add(b); }
        }
    }
}
