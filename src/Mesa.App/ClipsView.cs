using Mesa.Core;
using Mesa.Core.Clips;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Mesa.App;

/// <summary>The saved clips on the left; the open one, its cut, channels and export on the right.</summary>
sealed class ClipsView : Grid, IDisposable
{
    static readonly int[] Sizes = [0, 10, 50, 100];
    readonly Action<Command> send;
    readonly StackPanel list = new();
    readonly MediaElement video = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, IsMuted = true, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
    readonly TimeLine line = new();
    readonly Button record, play, delete, cancelExport, showFile;
    readonly Button[] channels = new Button[4], exports = new Button[Sizes.Length];
    readonly TextBlock state = Look.Label("", 15, Look.Soft), time = Look.Label("", 16, null, true), note = Look.Label("", 15, Look.Soft), empty = Look.Label("", 18, Look.Soft);
    readonly DockPanel editor = new() { Visibility = Visibility.Collapsed };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    ClipView? view;
    string? device, open, exported;
    ClipSound? sound;
    CancellationTokenSource? exporting;
    bool playing, surely;
    int height = 1440, opening;
    long corrected;
    public bool Exporting => exporting is not null;
    public bool Ready => sound is not null && video.NaturalDuration.HasTimeSpan;

    public ClipsView(Action<Command> send)
    {
        this.send = send;
        ClipSound.Clean();
        Margin = new(30, 16, 30, 20);
        ColumnDefinitions.Add(new() { Width = new(290) }); ColumnDefinitions.Add(new());
        record = Look.Button("", () => send(new("clips", null, view?.On == true ? 0 : 1)));
        play = Look.Button("Play", Toggle, Look.Text, Look.Room); play.Width = 84;
        delete = Look.Button("Delete", Delete);
        cancelExport = Look.Button("Cancel", () => exporting?.Cancel()); cancelExport.Visibility = Visibility.Collapsed;
        showFile = Look.Button("Show in folder", () => { if (exported is not null) Process.Start("explorer.exe", $"/select,\"{exported}\"")?.Dispose(); }); showFile.Visibility = Visibility.Collapsed;

        var left = new DockPanel { Margin = new(0, 0, 24, 0) };
        var top = new StackPanel { Margin = new(0, 0, 0, 12) };
        var row = new DockPanel(); DockPanel.SetDock(record, Dock.Right); row.Children.Add(record); row.Children.Add(Look.Label("Record games", 18, null, true));
        state.TextWrapping = TextWrapping.Wrap; state.Margin = new(0, 6, 0, 0);
        top.Children.Add(row); top.Children.Add(state);
        DockPanel.SetDock(top, Dock.Top); left.Children.Add(top);
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        scroll.Resources.Add(typeof(ScrollBar), Look.ThinScroll);
        left.Children.Add(scroll);

        var controls = new StackPanel();
        var first = new DockPanel { Margin = new(0, 10, 0, 0) };
        DockPanel.SetDock(delete, Dock.Right); first.Children.Add(delete);
        time.Margin = new(14, 0, 14, 0); time.VerticalAlignment = VerticalAlignment.Center;
        var mutes = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < 4; i++) { int c = i; channels[i] = Look.Button("", () => { if (sound is { } s) { s.Heard[c] = !s.Heard[c]; ShowChannels(); } }); channels[i].Margin = new(0, 0, 8, 0); channels[i].MinWidth = i == 3 ? 96 : 112; mutes.Children.Add(channels[i]); }
        first.Children.Add(play); first.Children.Add(time); first.Children.Add(mutes);
        controls.Children.Add(line); controls.Children.Add(first);
        var second = new DockPanel { Margin = new(0, 14, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var word = Look.Label("Export", 18, null, true); word.Margin = new(0, 0, 14, 0); word.VerticalAlignment = VerticalAlignment.Center; buttons.Children.Add(word);
        for (int i = 0; i < Sizes.Length; i++) { int mb = Sizes[i]; exports[i] = Look.Button(mb == 0 ? "Original" : $"{mb} MB", () => Export(mb)); exports[i].Margin = new(0, 0, 8, 0); buttons.Children.Add(exports[i]); }
        buttons.Children.Add(cancelExport); buttons.Children.Add(showFile);
        controls.Children.Add(buttons); buttons.Margin = new(0, 14, 0, 6);
        note.TextWrapping = TextWrapping.Wrap; note.MinHeight = 40; controls.Children.Add(note);
        DockPanel.SetDock(controls, Dock.Bottom); editor.Children.Add(controls);
        var screen = new Border { Background = Brushes.Black, Child = video, Cursor = Cursors.Hand };
        screen.MouseLeftButtonDown += (_, _) => Toggle();
        editor.Children.Add(screen);
        empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; empty.TextAlignment = TextAlignment.Center;
        SetColumn(editor, 1); SetColumn(empty, 1);
        foreach (var u in new UIElement[] { left, editor, empty }) Children.Add(u);

        video.MediaOpened += (_, _) => { height = video.NaturalVideoHeight; if (video.NaturalDuration.HasTimeSpan) line.Open(video.NaturalDuration.TimeSpan.TotalSeconds); ShowTime(); ShowSizes(); };
        video.MediaFailed += (_, e) => note.Text = "Windows could not open this video.";
        line.CutChanged += () => { ShowTime(); ShowSizes(); };
        line.Seek += t => { bool was = playing; Pause(); Go(t); if (was && !line.IsMouseCaptured) Play(); };
        timer.Tick += (_, _) => Tick();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && e.OriginalSource is not Button) { Toggle(); e.Handled = true; } };
        IsVisibleChanged += (_, _) => { if (IsVisible) Fill(); else Pause(); };
    }

    public void Show(EngineView v, string key)
    {
        device = v.Headphones?.Id;
        if (v.Clips == view) return;
        bool more = v.Clips?.Saved != view?.Saved;
        view = v.Clips;
        bool on = view?.On == true;
        record.Content = on ? "On" : "Off"; record.Background = on ? Look.Text : Look.Felt; record.Foreground = on ? Look.Room : Look.Text;
        state.Text = !on ? "Nothing is being recorded." : Ffmpeg.Path is null ? "ffmpeg is missing, so clips cannot be recorded." : view!.Saving ? "Saving a clip. It shows up here in a moment." : view.Recording ? $"Keeping the last 3 minutes. {key} saves them." : "Starts when a game is open in the Game area.";
        empty.Text = $"Press {key} while playing\nto save the last 3 minutes.";
        if (more && IsVisible) Fill();
    }

    public void Fill()
    {
        list.Children.Clear();
        var files = Directory.Exists(Ffmpeg.Folder) ? new DirectoryInfo(Ffmpeg.Folder).GetFiles("*.mp4").OrderByDescending(f => f.LastWriteTime).ToList() : [];
        foreach (var f in files)
        {
            bool here = f.FullName == open;
            var text = new StackPanel();
            string name = f.Name.Length > 24 ? Path.GetFileNameWithoutExtension(f.Name)[..^20].TrimEnd() : Path.GetFileNameWithoutExtension(f.Name);
            text.Children.Add(Look.Label(name, 16, here ? Look.Room : Look.Text, true));
            text.Children.Add(Look.Label($"{f.LastWriteTime:MMM d, HH:mm}, {Math.Max(1, f.Length / 1_000_000)} MB", 14, here ? Look.Room : Look.Soft));
            var b = Look.Button("", () => Open(f.FullName), here ? Look.Text : Look.Felt); b.Content = text; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new(0, 0, 8, 8);
            AutomationProperties.SetName(b, $"Open clip {name} from {f.LastWriteTime:MMM d HH:mm}");
            list.Children.Add(b);
        }
        empty.Visibility = open is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public async void Open(string file)
    {
        Close();
        int mine = ++opening;
        open = file; surely = false; delete.Content = "Delete"; note.Text = ""; showFile.Visibility = Visibility.Collapsed;
        editor.Visibility = Visibility.Visible; Fill();
        video.Source = new(file); video.Play(); video.Pause(); // shows the first picture
        play.IsEnabled = false;
        try
        {
            var s = await Task.Run(() => new ClipSound(file));
            if (mine != opening) { s.Dispose(); return; }
            sound = s;
        }
        catch (Exception e) when (e is IOException or FileNotFoundException) { note.Text = "Could not open the sound of this clip."; return; }
        if (quiet) Array.Clear(sound.Heard);
        play.IsEnabled = true; ShowChannels();
    }
    void Close() { Pause(); opening++; video.Close(); video.Source = null; sound?.Dispose(); sound = null; open = null; }

    void Toggle() { if (playing) Pause(); else Play(); }
    public void Play()
    {
        if (sound is null) return;
        if (line.At < line.From || line.At >= line.To - .1) Go(line.From);
        playing = true; play.Content = "Pause";
        video.Play(); sound.Play(device); timer.Start();
    }
    void Pause() { if (!playing) return; playing = false; play.Content = "Play"; timer.Stop(); video.Pause(); sound?.Pause(); }
    void Go(double t) { line.At = t; video.Position = TimeSpan.FromSeconds(t); if (sound is { } s) s.Position = t; ShowTime(); }
    void Tick()
    {
        if (sound is not { } s) return;
        double t = s.Position;
        if (t >= line.To) { Pause(); Go(line.From); return; }
        line.At = t; ShowTime();
        // The sound leads. The picture is only moved when it really drifted.
        long now = Environment.TickCount64;
        if (Math.Abs(video.Position.TotalSeconds - t) > .12 && now - corrected > 1500) { corrected = now; video.Position = TimeSpan.FromSeconds(t); }
    }
    /// <summary>Plays without being heard.</summary>
    public void Quiet() => quiet = true;
    bool quiet;
    public double Drift => sound is { } s ? video.Position.TotalSeconds - s.Position : 0;

    static string Clock(double s) => $"{(int)s / 60}:{(int)s % 60:00}";
    void ShowTime() => time.Text = $"{Clock(line.At)}   cut of {Clock(line.To - line.From)}";
    void ShowChannels()
    {
        for (int i = 0; i < 4; i++)
        {
            channels[i].Visibility = i < (sound?.Heard.Length ?? 4) ? Visibility.Visible : Visibility.Collapsed;
            if (i >= (sound?.Heard.Length ?? 4)) continue;
            string name = i == 3 ? "Mic" : Look.Names[i];
            bool on = sound?.Heard[i] != false;
            channels[i].Content = on ? name : name + " muted"; channels[i].Background = on ? Look.Area[i] : Look.Felt; channels[i].Foreground = on ? Look.Room : Look.Soft;
        }
    }
    void ShowSizes()
    {
        if (exporting is not null) return;
        double seconds = Math.Max(.5, line.To - line.From);
        note.Text = string.Join(", ", Sizes[1..].Select(mb => { var s = ExportPlan.Fit(mb, seconds, height); return $"{mb} MB gives {s.Height}p"; })) + ". Shorter cut, better picture.";
    }

    async void Export(int mb)
    {
        if (open is null || sound is not { } s || exporting is not null) return;
        var job = new ExportJob(open, Exporter.NameFor(open, mb), line.From, line.To, [.. s.Heard], mb);
        using var stop = exporting = new();
        foreach (var b in exports) b.IsEnabled = false;
        cancelExport.Visibility = Visibility.Visible; showFile.Visibility = Visibility.Collapsed; note.Text = "Exporting…";
        var progress = new Progress<double>(p => { if (exporting is not null) note.Text = $"Exporting, {p * 100:F0}%"; });
        string result;
        try
        {
            await Task.Run(() => Exporter.Run(job, height, ((IProgress<double>)progress).Report, stop.Token));
            exported = job.Output; showFile.Visibility = Visibility.Visible;
            result = $"Done: {Path.GetFileName(job.Output)}, {new FileInfo(job.Output).Length / 1e6:F1} MB";
        }
        catch (OperationCanceledException) { result = "Export cancelled."; }
        catch (Exception e) { result = "Could not export. " + e.Message; }
        exporting = null; note.Text = result;
        foreach (var b in exports) b.IsEnabled = true;
        cancelExport.Visibility = Visibility.Collapsed;
    }

    void Delete()
    {
        if (open is not { } file) return;
        if (!surely) { surely = true; delete.Content = "Really delete?"; return; }
        Close(); editor.Visibility = Visibility.Collapsed;
        try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception e) when (e is IOException or OperationCanceledException) { }
        Fill();
    }
    public void Dispose() { exporting?.Cancel(); Close(); }
}
