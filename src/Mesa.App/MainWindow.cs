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
    readonly Button power, output, mute, micMute;
    readonly Slider mic = new() { Maximum = 100, Width = 220, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
    readonly StackPanel programs = new();
    readonly WrapPanel presets = new() { Margin = new(0, 8, 0, 8) };
    readonly Popup outputs = new() { StaysOpen = false, Placement = PlacementMode.Bottom, AllowsTransparency = true };
    readonly List<(Button Tab, UIElement Page)> tabs = [];
    EngineView? view;
    string programsKey = "", presetsKey = "";
    bool updating;

    public MainWindow(Func<EngineView?> read, Action<Command> send)
    {
        this.read = read; this.send = send;
        Title = "Mesa"; Width = 1180; Height = 780; MinWidth = 900; MinHeight = 660; Background = Look.Room; Foreground = Look.Text; FontFamily = Look.Font; FontSize = 16;
        power = Look.Button("Ligar", () => send(new(view?.On == true ? "stop" : "start")), Look.Text, Look.Room);
        output = Look.Button("", OpenOutputs);
        mute = Look.Button("", () => { if (view is { } v) send(new("mute", (ChannelId)table.Selected, v.Channels[table.Selected].Muted ? 0 : 1)); });
        micMute = Look.Button("", () => { if (view is { } v) send(new("micmute", null, v.MicMuted ? 0 : 1)); }, Look.Room);
        outputs.PlacementTarget = output;
        mic.ValueChanged += (_, e) => { if (!updating) send(new("micvolume", null, (float)e.NewValue / 100)); };
        table.Changed += send;
        table.SelectionChanged += Tick;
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

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 18) };
        var pages = new Grid { MinHeight = 440 };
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
        Grid.SetColumn(scroll, 1); middle.Children.Add(table); middle.Children.Add(scroll);
        var root = new DockPanel { Background = Look.Room };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(micBar, Dock.Bottom);
        root.Children.Add(top); root.Children.Add(micBar); root.Children.Add(middle);
        Content = root;

        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(66) };
        timer.Tick += (_, _) => { if (WindowState != WindowState.Minimized) Tick(); };
        timer.Start();
        Closed += (_, _) => timer.Stop();
        Tick();
    }

    public void OpenTab(int i) { for (int k = 0; k < tabs.Count; k++) { tabs[k].Page.Visibility = k == i ? Visibility.Visible : Visibility.Hidden; tabs[k].Tab.Foreground = k == i ? Look.Text : Look.Soft; tabs[k].Tab.Background = k == i ? Look.Felt : Brushes.Transparent; } }

    StackPanel ChannelPage()
    {
        var p = new StackPanel();
        var head = new DockPanel();
        DockPanel.SetDock(mute, Dock.Right); head.Children.Add(mute); head.Children.Add(title);
        p.Children.Add(head); p.Children.Add(programs);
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
        var note = Look.Label("Funcionam dentro do jogo e com o Mesa fechado na bandeja.", 16, Look.Soft); note.Margin = new(0, 6, 0, 14); p.Children.Add(note);
        var g = new Grid();
        for (int c = 0; c < 4; c++) g.ColumnDefinitions.Add(new() { Width = c == 0 ? new(130) : new(1, GridUnitType.Star) });
        void Put(UIElement u, int r, int c) { while (g.RowDefinitions.Count <= r) g.RowDefinitions.Add(new() { Height = GridLength.Auto }); Grid.SetRow(u, r); Grid.SetColumn(u, c); g.Children.Add(u); }
        string[] heads = ["", "Mudo F6", "Abaixar F7", "Aumentar F8"];
        for (int c = 1; c < 4; c++) Put(Look.Label(heads[c], 15, Look.Soft), 0, c);
        var rows = new[] { (HotkeyTarget.Game, "Jogo", Look.Channel[0]), (HotkeyTarget.Chat, "Conversa", Look.Channel[1]), (HotkeyTarget.Media, "Mídia", Look.Channel[2]), (HotkeyTarget.Mic, "Microfone", Look.Pink), (HotkeyTarget.Master, "Geral", Look.Text) };
        for (int r = 0; r < rows.Length; r++)
        {
            var n = Look.Label(rows[r].Item2, 17, rows[r].Item3, true); n.Margin = new(0, 8, 0, 8); Put(n, r + 1, 0);
            foreach (var a in new[] { HotkeyAction.Mute, HotkeyAction.Down, HotkeyAction.Up })
                Put(Look.Label(Hotkeys.Default.First(k => k.Value == new HotkeyCommand(a, rows[r].Item1)).Key.ToString().Replace("+", " + "), 15), r + 1, 1 + (int)a);
        }
        p.Children.Add(g);
        var o = Look.Label("Alt + seta para a direita troca a saída de som.", 16); o.Margin = new(0, 12, 0, 8); p.Children.Add(o); p.Children.Add(busy);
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

    void OpenOutputs()
    {
        var list = new StackPanel();
        foreach (var d in view?.Outputs ?? []) { var b = Look.Button(d.Name, () => { send(new("output", null, 0, d.Id)); outputs.IsOpen = false; }, d.Id == view?.Headphones?.Id ? Look.Pink : Look.Text, Look.Room); b.HorizontalContentAlignment = HorizontalAlignment.Left; list.Children.Add(b); }
        outputs.Child = new Border { Background = Look.Text, CornerRadius = new(12), Padding = new(6), Child = list };
        outputs.IsOpen = true;
    }

    void Tick()
    {
        view = read();
        table.Show(view);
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
        if (!mic.IsMouseCaptureWithin && !mic.IsKeyboardFocusWithin) { updating = true; mic.Value = v.MicVolume * 100; updating = false; }
        busy.Text = v.BusyKeys.Length == 0 ? "" : "Já usados por outro programa: " + string.Join(", ", v.BusyKeys);

        var key = s + string.Join("|", v.Programs);
        if (key != programsKey && !programs.Children.OfType<DockPanel>().Any(d => d.Children.OfType<ComboBox>().Any(c => c.IsDropDownOpen)))
        {
            programsKey = key; programs.Children.Clear();
            foreach (var p in v.Programs.OrderByDescending(p => p.Channel == (ChannelId)s))
            {
                var row = new DockPanel { Margin = new(0, 10, 0, 0) };
                var c = new ComboBox { Width = 130, Padding = new(8, 5, 8, 5), FontSize = 15 };
                c.Items.Add("Não mexer"); foreach (var n in Look.Names) c.Items.Add(n);
                c.SelectedIndex = p.Channel is { } id ? (int)id + 1 : 0;
                c.SelectionChanged += (_, _) => send(new("assign", c.SelectedIndex == 0 ? null : (ChannelId)(c.SelectedIndex - 1), 0, p.Name));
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
            foreach (var (n, g) in Presets.All) { bool on = g.SequenceEqual(ch.Gains); var b = Look.Button(n, () => send(new("eq", (ChannelId)s, 0, null, g)), on ? Look.Text : Look.Felt, on ? Look.Room : Look.Text); b.Margin = new(0, 0, 8, 8); presets.Children.Add(b); }
        }
    }
}
