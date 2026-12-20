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
    internal readonly ScrollViewer Scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly MediaElement video = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, IsMuted = true, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
    readonly TimeLine line = new();
    readonly Button play, delete, cancelExport, showFile, picture, mp3;
    readonly TextBlock soundOnly = Look.Label("Sound only", 22, Brushes.White);
    readonly Button[] channels = new Button[4], exports = new Button[Sizes.Length];
    readonly Button[] noises = new Button[4];
    readonly CancellationTokenSource?[] cleaning = new CancellationTokenSource?[4];
    readonly int[] cleaningPercent = new int[4];
    string noiseNote = "";
    readonly Bar[] volumes = new Bar[4];
    readonly TextBlock[] percents = new TextBlock[4];
    readonly TextBlock state = Look.Label("", 15, Look.Soft), time = Look.Label("", 16, null, true), note = Look.Label("", 15, Look.Soft), empty = Look.Label("", 18, Look.Soft);
    readonly DockPanel editor = new() { Visibility = Visibility.Collapsed };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    ClipView? view;
    string? device, open, exported;
    ClipSound? sound;
    CancellationTokenSource? exporting;
    bool playing, surely, withVideo = true;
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
        play = Look.Button("Play", Toggle, Look.Text, Look.Room); play.Width = 84;
        delete = Look.Button("Delete", Delete);
        cancelExport = Look.Button("Cancel", () => exporting?.Cancel()); cancelExport.Visibility = Visibility.Collapsed;
        showFile = Look.Button("Show in folder", () => { if (exported is not null) Process.Start("explorer.exe", $"/select,\"{exported}\"")?.Dispose(); }); showFile.Visibility = Visibility.Collapsed;

        var left = new DockPanel { Margin = new(0, 0, 24, 0) };
        var top = new StackPanel { Margin = new(0, 0, 0, 12) };
        var row = Look.Label("Clips", 18, null, true);
        state.TextWrapping = TextWrapping.Wrap; state.Margin = new(0, 6, 0, 0);
        top.Children.Add(row); top.Children.Add(state);
        DockPanel.SetDock(top, Dock.Top); left.Children.Add(top);
        Scroll.Content = list;
        Scroll.Resources.Add(typeof(ScrollBar), Look.ThinScroll);
        left.Children.Add(Scroll);

        var controls = new StackPanel();
        var first = new DockPanel { Margin = new(0, 10, 0, 0) };
        var mutes = new WrapPanel();
        var names = new StackPanel { Margin = new(0, TimeLine.Top, 0, TimeLine.Top), VerticalAlignment = VerticalAlignment.Center };
        var noiseButtons = new StackPanel { Width = 42, VerticalAlignment = VerticalAlignment.Center };
        var sliders = new StackPanel { Width = 140, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
        {
            int c = i; channels[i] = Look.Button("", () => { if (sound is { } s) { s.Heard[c] = !s.Heard[c]; ShowChannels(); ShowSizes(); } }); channels[i].Padding = new(0); channels[i].Height = TimeLine.Lane - 2; channels[i].Margin = new(0, 1, 0, 1); channels[i].FontSize = 13; channels[i].HorizontalContentAlignment = HorizontalAlignment.Center; names.Children.Add(channels[i]);
            noises[i] = Look.Button("", () => ToggleNoise(c)); noises[i].Padding = new(0); noises[i].Height = TimeLine.Lane - 2; noises[i].Margin = new(5, 1, 3, 1); noises[i].FontSize = 12; noiseButtons.Children.Add(noises[i]);
            volumes[i] = new Bar(Look.Area[i], Look.Felt2, $"{(i == 3 ? "Mic" : Look.Names[i])} volume in this clip") { MaxHeight = TimeLine.Lane - 2, Margin = new(4, 1, 0, 1) }.Setup();
            volumes[i].Changed += x => { if (sound is { } s) { s.Volume[c] = ClipVolume.Snap(x); s.Heard[c] = true; ShowChannels(); ShowSizes(); } };
            percents[i] = Look.Label("", 13, Look.Soft); percents[i].Width = 42;
            var lane = new DockPanel { Height = TimeLine.Lane }; DockPanel.SetDock(percents[i], Dock.Right); lane.Children.Add(percents[i]); lane.Children.Add(volumes[i]); sliders.Children.Add(lane);
        }
        picture = Look.Button("", () => { withVideo = !withVideo; ShowPicture(); }); picture.Margin = new(0, 0, 0, 6); mutes.Children.Add(picture);
        picture.Padding = new(11, 8, 11, 8);
        play.VerticalAlignment = time.VerticalAlignment = VerticalAlignment.Top; time.Margin = new(14, 10, 14, 0);
        first.Children.Add(play); first.Children.Add(time); first.Children.Add(mutes);
        var strip = new DockPanel(); names.Width = 54; DockPanel.SetDock(names, Dock.Left); DockPanel.SetDock(noiseButtons, Dock.Left); DockPanel.SetDock(sliders, Dock.Left); strip.Children.Add(names); strip.Children.Add(noiseButtons); strip.Children.Add(sliders); strip.Children.Add(line);
        controls.Children.Add(strip); controls.Children.Add(first);
        var second = new DockPanel { Margin = new(0, 8, 0, 6) };
        var buttons = new WrapPanel();
        var word = Look.Label("Export", 18, null, true); word.Margin = new(0, 0, 14, 0); word.VerticalAlignment = VerticalAlignment.Center; buttons.Children.Add(word);
        for (int i = 0; i < Sizes.Length; i++) { int mb = Sizes[i]; exports[i] = Look.Button(mb == 0 ? "Original" : $"{mb} MB", () => Export(mb)); exports[i].Margin = new(0, 0, 8, 0); buttons.Children.Add(exports[i]); }
        mp3 = Look.Button("MP3", () => Export(0)); mp3.Margin = new(0, 0, 8, 0); buttons.Children.Add(mp3);
        buttons.Children.Add(cancelExport); buttons.Children.Add(showFile);
        delete.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(delete, Dock.Right); second.Children.Add(delete); second.Children.Add(buttons);
        controls.Children.Add(second);
        note.TextWrapping = TextWrapping.Wrap; note.MinHeight = 40; controls.Children.Add(note);
        DockPanel.SetDock(controls, Dock.Bottom); editor.Children.Add(controls);
        var screen = new Border { Background = Brushes.Black, Child = new Grid { Children = { video, soundOnly } }, Cursor = Cursors.Hand };
        screen.MouseLeftButtonDown += (_, _) => Toggle();
        editor.Children.Add(screen);
        soundOnly.HorizontalAlignment = HorizontalAlignment.Center;
        ShowPicture();
        empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; empty.TextAlignment = TextAlignment.Center;
        SetColumn(editor, 1); SetColumn(empty, 1);
        foreach (var u in new UIElement[] { left, editor, empty }) Children.Add(u);

        video.MediaOpened += (_, _) => { height = video.NaturalVideoHeight; if (video.NaturalDuration.HasTimeSpan) line.Open(video.NaturalDuration.TimeSpan.TotalSeconds); ShowTime(); ShowSizes(); };
        video.MediaFailed += (_, e) => note.Text = "Windows could not open this video.";
        line.CutChanged += () => { ShowTime(); ShowSizes(); };
        line.Seek += t => { bool was = playing; Pause(); Go(t); if (was && !line.IsMouseCaptured) Play(); };
        timer.Tick += (_, _) => Tick();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && e.OriginalSource is not Button) { Toggle(); e.Handled = true; } };
        IsVisibleChanged += (_, _) => { if (IsVisible) { Fill(); aging.Start(); } else { aging.Stop(); Pause(); } };
        aging.Tick += (_, _) => Age();
    }

    public void Show(EngineView v, string key)
    {
        device = v.Headphones?.Id;
        if (v.Clips == view) return;
        bool more = v.Clips?.Saved != view?.Saved;
        view = v.Clips;
        bool on = view?.On == true;
        state.Text = !on ? "Recording is off. Turn it on in Settings." : Ffmpeg.Path is null ? "ffmpeg is missing, so clips cannot be recorded." : view!.Saving ? "Saving a clip. It shows up here in a moment." : view.Recording ? $"Keeping the last {ClipLength.Say(view.Seconds)}. {key} saves a clip." : view.Always ? "Waiting to record the screen." : "Starts when a game is open in the Game area.";
        empty.Text = $"Press {key} to save\nthe last {ClipLength.Say(view?.Seconds ?? ClipLength.Default)}.";
        if (more && IsVisible) Fill();
    }

    /// <summary>Where the list comes from. Replaced only to draw made-up clips.</summary>
    internal Func<IEnumerable<ClipFile>> Saved = () => Directory.Exists(Ffmpeg.Folder) ? new DirectoryInfo(Ffmpeg.Folder).GetFiles("*.mp4").Select(f => new ClipFile(f.FullName, f.LastWriteTime, f.Length)) : [];
    internal FavoriteClips Stars = new();
    ClipFolder Arrange() => ClipFolders.Arrange(Saved().Select(f => f with { Favorite = Stars.Has(f.Path) }), DateTime.Now);
    internal readonly HashSet<string> Unfolded = [ClipFolders.Favorites];
    readonly DispatcherTimer aging = new() { Interval = TimeSpan.FromSeconds(30) };
    string arranged = "";
    string? condemned, exportSource;
    long condemnedAt;
    internal Action<string> Discard = Recycle;
    static string Arrangement(ClipFolder top) => $"{DateTime.Today:d}|{string.Join('|', top.Files.Select(f => f.Path))}";

    public void Fill() => Fill(Arrange());
    void Fill(ClipFolder top, string? condemn = null)
    {
        condemned = condemn; // a confirmation only counts for the list it was asked on
        arranged = Arrangement(top);
        list.Children.Clear();
        AddRows(top, 0);
        empty.Visibility = open is null ? Visibility.Visible : Visibility.Collapsed;
    }
    /// <summary>Moves clips into their folders while the list is being looked at.</summary>
    void Age() { var top = Arrange(); if (Arrangement(top) != arranged) Fill(top); }

    void AddRows(ClipFolder folder, int depth)
    {
        // Favorites go above the loose clips, where they are always found.
        foreach (var f in folder.Folders.Where(f => f.Key == ClipFolders.Favorites)) AddFolder(f);
        foreach (var f in folder.Files) list.Children.Add(ClipRow(f, depth));
        foreach (var f in folder.Folders.Where(f => f.Key != ClipFolders.Favorites)) AddFolder(f);
        void AddFolder(ClipFolder f)
        {
            list.Children.Add(FolderRow(f, depth));
            if (Unfolded.Contains(f.Key)) AddRows(f, depth + 1);
        }
    }
    static Thickness Indent(int depth) => new(depth * 12, 0, 8, 8);

    DockPanel FolderRow(ClipFolder f, int depth)
    {
        bool unfolded = Unfolded.Contains(f.Key), asking = condemned == f.Key;
        int count = f.All.Count();
        var trash = asking ? Look.Button($"Delete {count}?", () => DeleteFolder(f), Look.Pink, Look.Room) : Look.Button("\uE74D", () => Condemn(f), Brushes.Transparent, Look.Soft);
        if (!asking) trash.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        trash.FontSize = 14; trash.Padding = new(8); trash.ToolTip = $"Delete everything in {f.Name}";
        AutomationProperties.SetName(trash, $"{(asking ? "Really delete" : "Delete")} {count} clips in {f.Name}, {f.Size}");

        var row = new DockPanel();
        if (!asking) { var size = Look.Label(f.Size, 14, Look.Soft); size.Margin = new(8, 0, 0, 0); DockPanel.SetDock(size, Dock.Right); row.Children.Add(size); }
        var arrow = Look.Label(unfolded ? "▾" : "▸", 16, Look.Soft); arrow.Width = 18; row.Children.Add(arrow);
        row.Children.Add(Look.Label(f.Name, 16, null, true));
        var b = Look.Button("", () => { if (!Unfolded.Remove(f.Key)) Unfolded.Add(f.Key); Fill(); Focus(f.Key, false); }, Brushes.Transparent);
        b.Content = row; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(6, 8, 4, 8);
        AutomationProperties.SetName(b, $"{(unfolded ? "Close" : "Open")} folder {f.Name}, {f.Size}");

        var both = new DockPanel { Margin = Indent(depth), Tag = f.Key };
        // Favorites are only deleted one by one.
        if (f.Key != ClipFolders.Favorites) { DockPanel.SetDock(trash, Dock.Right); both.Children.Add(trash); }
        both.Children.Add(b);
        return both;
    }
    /// <summary>The rows are new after every change, so the keyboard has to be put back.</summary>
    void Focus(string key, bool trash) => list.Children.OfType<DockPanel>().FirstOrDefault(x => Equals(x.Tag, key))?.Children[^(trash ? 2 : 1)].Focus();

    void Condemn(ClipFolder f)
    {
        condemnedAt = Environment.TickCount64;
        Fill(Arrange(), f.Key);
        Focus(f.Key, true);
    }
    void DeleteFolder(ClipFolder f)
    {
        if (Environment.TickCount64 - condemnedAt < 600) return; // the second half of a double click is not an answer
        // A clip that is being exported stays until that is done.
        foreach (var c in f.All.Where(c => c.Path != exportSource).ToList())
        {
            if (c.Path == open) { Close(); editor.Visibility = Visibility.Collapsed; }
            Discard(c.Path);
        }
        Fill();
    }
    static void Recycle(string file)
    {
        try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException) { }
    }

    void Star(ClipFile f)
    {
        bool saved = Stars.Set(f.Path, !f.Favorite);
        Fill();
        if (!saved) note.Text = "The star could not be saved.";
        // The row may have moved to a folder that is closed.
        list.Children.OfType<Grid>().FirstOrDefault(x => Equals(x.Tag, f.Path))?.Children[1].Focus();
    }

    Grid ClipRow(ClipFile f, int depth)
    {
        bool here = f.Path == open;
        var text = new StackPanel();
        string name = Path.GetFileNameWithoutExtension(f.Path);
        if (name.Length > 20) name = name[..^20].TrimEnd();
        text.Children.Add(Look.Label(name, 16, here ? Look.Room : Look.Text, true));
        text.Children.Add(Look.Label($"{f.When:MMM d, HH:mm}, {Math.Max(1, f.Bytes / 1_000_000)} MB", 14, here ? Look.Room : Look.Soft));
        var b = Look.Button("", () => Open(f.Path), here ? Look.Text : Look.Felt); b.Content = text; b.HorizontalContentAlignment = HorizontalAlignment.Left; text.Margin = new(0, 0, 26, 0);
        AutomationProperties.SetName(b, $"Open clip {name} from {f.When:MMM d HH:mm}");
        var star = Look.Button(f.Favorite ? "\uE735" : "\uE734", () => Star(f), Brushes.Transparent, here ? Look.Room : f.Favorite ? Look.Channel[2] : Look.Soft);
        star.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); star.FontSize = 16; star.Padding = new(8);
        star.HorizontalAlignment = HorizontalAlignment.Right; star.VerticalAlignment = VerticalAlignment.Center; star.Margin = new(0, 0, 4, 0);
        star.ToolTip = f.Favorite ? "Remove from favorites" : "Add to favorites";
        AutomationProperties.SetName(star, $"{star.ToolTip}: {name} from {f.When:MMM d HH:mm}");
        return new Grid { Margin = Indent(depth), Tag = f.Path, Children = { b, star } };
    }

    public async void Open(string file)
    {
        Close();
        int mine = ++opening;
        open = file; surely = false; withVideo = true; ShowPicture(); delete.Content = "Delete"; note.Text = ""; showFile.Visibility = Visibility.Collapsed;
        editor.Visibility = Visibility.Visible; Fill();
        video.Source = new(file); video.Play(); video.Pause(); // shows the first picture
        play.IsEnabled = false; ShowChannels();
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
    /// <summary>The first time a copy without noise is made. After that it only changes which one is heard.</summary>
    async void ToggleNoise(int c)
    {
        if (sound is not { } s) return;
        if (cleaning[c] is { } going) { going.Cancel(); return; }
        noiseNote = "";
        if (!s.Quiet[c] && !s.IsCleaned(c))
        {
            using var stop = cleaning[c] = new(); cleaningPercent[c] = 0;
            ShowChannels(); ShowSizes();
            var progress = new Progress<int>(p => { if (cleaning[c] == stop) { cleaningPercent[c] = p; ShowNoise(c); } });
            int last = 0;
            bool done = false;
            try
            {
                await Task.Run(() => s.RemoveNoise(c, p => { int now = (int)(p * 100); if (now != last) ((IProgress<int>)progress).Report(last = now); }, stop.Token));
                done = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or InvalidOperationException or DllNotFoundException or UnauthorizedAccessException) { if (sound == s) noiseNote = "The noise filter did not work on this clip. Try again, or reinstall Roundtable."; }
            if (cleaning[c] == stop) cleaning[c] = null;
            if (sound != s) return;
            if (!done) { ShowChannels(); ShowSizes(); return; }
        }
        s.Quiet[c] = !s.Quiet[c];
        ShowChannels(); ShowSizes();
    }
    static string NameOf(int c) => c == 3 ? "Mic" : Look.Names[c];
    void ShowNoise(int c)
    {
        var b = noises[c];
        bool on = sound?.Quiet[c] == true, busy = cleaning[c] is not null;
        b.Background = on ? Look.Area[c] : Look.Felt; b.Foreground = on ? Look.Room : Look.Soft;
        b.Content = busy ? $"{cleaningPercent[c]}%" : Look.NoiseIcon(b.Foreground);
        string what = busy ? $"Stop removing noise from {NameOf(c)}" : on ? $"Bring back the noise of {NameOf(c)}" : $"Remove noise from {NameOf(c)}";
        b.ToolTip = c is 1 or 3 ? what : what + ". Only voices stay: music and effects go away too.";
        AutomationProperties.SetName(b, what);
    }
    void Close() { foreach (var c in cleaning) c?.Cancel(); Array.Clear(cleaning); noiseNote = ""; Pause(); opening++; video.Close(); video.Source = null; sound?.Dispose(); sound = null; open = null; }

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
    internal void Unmute() { Array.Fill(sound!.Heard, true); ShowChannels(); ShowSizes(); }
    /// <summary>Presses the noise button of a channel, as a person would.</summary>
    internal void PressNoise(int c) => noises[c].RaiseEvent(new(ButtonBase.ClickEvent));
    internal string NoiseState => string.Join(", ", noises.Select((b, i) => $"{NameOf(i)} {(b.Content as string ?? (sound?.Quiet[i] == true ? "on" : "off"))}")) + $"; export {exports[0].IsEnabled}; {note.Text}";
    internal void SoundOnly() { withVideo = false; if (sound is { } s) { s.Heard[0] = true; s.Volume[0] = .7; } ShowChannels(); ShowPicture(); }
    public double Drift => sound is { } s ? video.Position.TotalSeconds - s.Position : 0;

    static string Clock(double s) => $"{(int)s / 60}:{(int)s % 60:00}";
    void ShowTime() => time.Text = $"{Clock(line.At)}   cut of {Clock(line.To - line.From)}";
    void ShowChannels()
    {
        var lanes = new List<(Brush, float[], float, bool)>();
        for (int i = 0; i < 4; i++)
        {
            // A channel without any sound in this clip takes no room.
            bool there = sound is { } s && i < s.Levels.Length && s.Levels[i].Length > 0, on = sound is { } x && i < x.Heard.Length && x.Heard[i];
            channels[i].Visibility = noises[i].Visibility = ((UIElement)volumes[i].Parent).Visibility = there ? Visibility.Visible : Visibility.Collapsed;
            if (!there) continue;
            double volume = sound!.Volume[i];
            ShowNoise(i);
            lanes.Add((Look.Area[i], sound.LevelsNow(i), ClipVolume.Gain(volume), on));
            volumes[i].Value = volume; volumes[i].Opacity = on ? 1 : .45;
            volumes[i].ToolTip = $"{ClipVolume.Percent(volume)}%. The middle is the volume it was recorded at.";
            string name = NameOf(i);
            channels[i].Content = name; percents[i].Text = on ? $"{ClipVolume.Percent(volume)}%" : "muted"; channels[i].Background = on ? Look.Area[i] : Look.Felt; channels[i].Foreground = on ? Look.Room : Look.Soft;
            channels[i].ToolTip = on ? $"Mute {name}" : $"Unmute {name}";
        }
        line.Show(lanes);
    }
    void ShowPicture()
    {
        picture.Content = withVideo ? "Video" : "No video"; picture.Background = withVideo ? Look.Text : Look.Felt; picture.Foreground = withVideo ? Look.Room : Look.Soft;
        video.Opacity = withVideo ? 1 : 0; soundOnly.Visibility = withVideo ? Visibility.Collapsed : Visibility.Visible;
        foreach (var b in exports) b.Visibility = withVideo ? Visibility.Visible : Visibility.Collapsed;
        mp3.Visibility = withVideo ? Visibility.Collapsed : Visibility.Visible;
        ShowSizes();
    }
    void ShowSizes()
    {
        if (exporting is not null) return;
        bool silent = sound is { } heard && !heard.Heard.Where((on, i) => on && heard.Volume[i] > 0).Any();
        // What is exported is what was asked for, so it waits for the filter.
        bool busy = cleaning.Any(c => c is not null);
        foreach (var b in exports) b.IsEnabled = !busy;
        mp3.IsEnabled = !silent && !busy;
        if (noiseNote != "") { note.Text = noiseNote; return; }
        if (busy) { note.Text = "Removing noise. You can export when it is done."; return; }
        string voices = string.Join(" and ", new[] { 0, 2 }.Where(c => sound is { } s && c < s.Quiet.Length && s.Quiet[c] && s.Heard[c]).Select(NameOf));
        if (voices != "") voices = $" Without noise, {voices} keeps only voices: music and effects go away too.";
        if (!withVideo) { note.Text = silent ? "Every channel is muted. Turn one on to export the sound." : $"Only the sound, about {Math.Max(.1, (line.To - line.From) * .024):F1} MB." + voices; return; }
        double seconds = Math.Max(.5, line.To - line.From);
        note.Text = string.Join(", ", Sizes[1..].Select(mb => { var s = ExportPlan.Fit(mb, seconds, height); return $"{mb} MB gives {s.Height}p"; })) + ". Shorter cut, better picture." + voices;
    }

    async void Export(int mb)
    {
        if (open is null || sound is not { } s || exporting is not null) return;
        var job = new ExportJob(open, Exporter.NameFor(open, mb, withVideo), line.From, line.To, [.. s.Heard], mb, withVideo, s.Gains, s.CleanFiles);
        s.Hold();
        using var stop = exporting = new(); exportSource = job.Input;
        foreach (var b in exports.Append(mp3).Append(picture)) b.IsEnabled = false;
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
        s.LetGo();
        exporting = null; exportSource = null; picture.IsEnabled = true;
        ShowSizes(); note.Text = result;
        cancelExport.Visibility = Visibility.Collapsed;
    }

    void Delete()
    {
        if (open is not { } file) return;
        if (!surely) { surely = true; delete.Content = "Really delete?"; return; }
        Close(); editor.Visibility = Visibility.Collapsed;
        Discard(file);
        Fill();
    }
    public void Dispose() { aging.Stop(); exporting?.Cancel(); Close(); }
}
