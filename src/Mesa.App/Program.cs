using Mesa.App;
using Mesa.Core;
using System.Windows;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool ready = args is not ([] or [Mesa.Engine.EngineProgram.Engine] or [Mesa.Engine.EngineProgram.SignIn]) || Mesa.Engine.Legacy.TakeOver();
        if (!ready && args is not []) return 3;
        if (Mesa.Engine.EngineProgram.Run(args) is { } code) return code;
        if (ready) Window(args); else OldOneIsOpen();
        return 0;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void OldOneIsOpen() => MessageBox.Show("Mesa, the old version, is still open. Quit it with the icon near the clock, then open Roundtable again.", "Roundtable");

    // Kept apart so the engine never loads the window libraries.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Window(string[] args)
    {
        // Dates and numbers follow the language of the window.
        var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = english;
#if DEBUG
        if (args is ["--fps", var report]) { Fps(report); return; }
        if (args is ["--clipview", var clip, var png, ..]) { ClipTest(clip, png, args.Length > 3); return; }
        if (args is ["--cliplist", var listed]) { ClipListTest(listed); return; }
        if (args is ["--noiseview", var noisyClip, var drawn]) { NoiseViewTest(noisyClip, drawn); return; }
        if (args is ["--clean", var noisy, var cleaned]) { CleanTest(noisy, cleaned); return; }
        if (args is ["--export", var source, var folder]) { ExportTest(source, folder); return; }
        if (args is ["--themes", var switched]) { ThemeTest(switched); return; }
        if (args is ["--drag", var result]) { DragTest(result); return; }
        if (args is ["--shot", var themed, var page, var theme]) { Look.Use(Themes.All[int.Parse(theme)]); Shot(themed, int.Parse(page)); return; }
        if (args is ["--shot", var file, var tab]) { Shot(file, int.Parse(tab)); return; }
#endif
        using var one = new Mutex(true, @"Local\RoundtableWindow", out bool first);
        if (!first) return;
        var client = new EngineClient();
        client.Start();
        Updater.Start();
        var app = new Application();
        Mesa.Engine.QuitSignal.Listen(() => app.Dispatcher.BeginInvoke(() => app.Shutdown()));
        app.Run(new MainWindow(() => client.Latest, client.Send));
    }
#if DEBUG
    // Opens a clip, plays it silently for a few seconds, and draws the window. Reports how far picture and sound are apart.
    static void ClipTest(string clip, string png, bool soundOnly)
    {
        var v = new EngineView(EngineStatus.Playing, true, null, [], [], [.. Enum.GetValues<ChannelId>().Select(i => new ChannelView(i, .5f, false, 0, new float[5]))], .5f, false, "mic", false, [], new KeyScheme().ToSaved(), "", null, true, new(true, true, 1));
        var app = new Application(); var lines = new List<string>(); int ticks = 0;
        var w = new MainWindow(() => v, _ => { }) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        var view = w.OpenClips(true); view.Quiet(); w.Loaded += (_, _) => view.Open(clip);
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        t.Tick += (_, _) =>
        {
            if (!view.Ready) { if (++ticks > 30) { lines.Add("never opened"); w.Close(); } return; }
            if (ticks < 100) { ticks = 100; view.Play(); return; }
            lines.Add($"picture minus sound: {view.Drift * 1000:F0} ms");
            if (++ticks < 108) return;
            t.Stop(); if (soundOnly) { view.SoundOnly(); w.UpdateLayout(); }
            var e = (FrameworkElement)w.Content; var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(e);
            var p = new System.Windows.Media.Imaging.PngBitmapEncoder(); p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
            using (var f = System.IO.File.Create(png)) p.Save(f);
            w.Close();
        };
        t.Start(); app.Run(w);
        System.IO.File.WriteAllLines(png + ".txt", lines);
    }

    // Draws the clip list with made-up clips of every age, before and after turning the mouse wheel over it.
    static void ClipListTest(string png)
    {
        var app = new Application(); var lines = new List<string>(); var now = DateTime.Now;
        var w = new MainWindow(() => null, _ => { }) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        var view = w.OpenClips(false);
        Mesa.Core.Clips.ClipFile[] clips = [.. new[] { .2, .7, 3, 5, 26, 50, 75, 24 * 9, 24 * 16, 24 * 45, 24 * 46, 24 * 80, 24 * 400, 24 * 480 }.Select(h => { var t = now.AddHours(-h); return new Mesa.Core.Clips.ClipFile($@"C:\none\ExampleGame {t:yyyy-MM-dd HH-mm-ss}.mp4", t, 500_000_000); })];
        view.Saved = () => clips;
        string stars = png + ".stars.tmp"; System.IO.File.Delete(stars); view.Stars = new(stars);
        void Unfold(Mesa.Core.Clips.ClipFolder f) { view.Unfolded.Add(f.Key); foreach (var x in f.Folders) Unfold(x); }
        void Draw(string file)
        {
            w.UpdateLayout(); var e = (FrameworkElement)w.Content;
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(e);
            var p = new System.Windows.Media.Imaging.PngBitmapEncoder(); p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
            using var f = System.IO.File.Create(file); p.Save(f);
        }
        w.ContentRendered += (_, _) =>
        {
            w.OpenClips(true); Draw(png);
            foreach (var f in Mesa.Core.Clips.ClipFolders.Arrange(clips, now).Folders) Unfold(f);
            view.Fill(); Draw(png + ".open.png");
            var row = (UIElement)((System.Windows.Controls.Panel)view.Scroll.Content).Children[0];
            for (int i = 0; i < 8; i++) { row.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.MouseWheelEvent }); w.UpdateLayout(); }
            w.UpdateLayout(); double wheel = view.Scroll.VerticalOffset;
            view.Fill(); w.UpdateLayout();
            lines.Add($"view {view.Scroll.ViewportHeight:F0}, list {view.Scroll.ExtentHeight:F0}, after wheel {wheel:F0}, after refill {view.Scroll.VerticalOffset:F0}");
            Draw(png + ".scrolled.png");

            var gone = new List<string>(); view.Discard = p => { gone.Add(p); clips = [.. clips.Where(c => c.Path != p)]; };
            System.Windows.Controls.Button Trash(string key) => (System.Windows.Controls.Button)((System.Windows.Controls.Panel)view.Scroll.Content).Children.OfType<System.Windows.Controls.DockPanel>().First(x => Equals(x.Tag, key)).Children[0];
            void Click(string key) => Trash(key).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var target = Mesa.Core.Clips.ClipFolders.Arrange(clips, now).Folders[^1]; string[] inside = [.. target.All.Select(c => c.Path)]; int all = clips.Length;
            view.Unfolded.Clear(); view.Fill();
            Click(target.Key); Draw(png + ".asking.png"); Click(target.Key); lines.Add($"{(gone.Count == 0 ? "ok  " : "FAIL")} double click deletes nothing");
            view.Fill(); Thread.Sleep(700); Click(target.Key); lines.Add($"{(gone.Count == 0 ? "ok  " : "FAIL")} a new list asks again");
            Thread.Sleep(700); Click(target.Key); lines.Add($"{(gone.SequenceEqual(inside) && clips.Length == all - inside.Length ? "ok  " : "FAIL")} second click deletes the {inside.Length} clips of {target.Name} and no other");
            System.Windows.Controls.Button StarOf(Mesa.Core.Clips.ClipFile f) => (System.Windows.Controls.Button)((System.Windows.Controls.Panel)view.Scroll.Content).Children.OfType<System.Windows.Controls.Grid>().First(x => Equals(x.Tag, f.Path)).Children[1];
            void Press(Mesa.Core.Clips.ClipFile f) => StarOf(f).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Mesa.Core.Clips.ClipFile loose = clips[0], today = clips[2], other = clips[3]; string day = Mesa.Core.Clips.ClipFolders.Arrange([today], now).Folders[0].Key;
            view.Unfolded.Add(Mesa.Core.Clips.ClipFolders.Favorites); view.Unfolded.Add(day); view.Fill(); view.Scroll.ScrollToTop();
            Press(loose); Press(today); Draw(png + ".stars.png");
            var first = ((System.Windows.Controls.Panel)view.Scroll.Content).Children.OfType<FrameworkElement>().Select(x => x.Tag).Take(3);
            lines.Add($"{(first.SequenceEqual([Mesa.Core.Clips.ClipFolders.Favorites, loose.Path, today.Path]) ? "ok  " : "FAIL")} favorites are first");
            int had = gone.Count; Click(day); Thread.Sleep(700); Click(day);
            lines.Add($"{(gone.Count > had && !gone.Contains(today.Path) ? "ok  " : "FAIL")} deleting the day leaves its favorite ({gone.Count - had} deleted)");
            Press(loose); Press(today); lines.Add($"{(!view.Stars.Has(loose.Path) && !view.Stars.Has(today.Path) ? "ok  " : "FAIL")} stars can be taken back");
            System.IO.File.Delete(stars);
            w.Close();
        };
        app.Run(w);
        System.IO.File.WriteAllLines(png + ".txt", lines);
    }

    // Presses the noise buttons of an open clip, and draws the window while they work and after.
    static void NoiseViewTest(string clip, string png)
    {
        var v = new EngineView(EngineStatus.Playing, true, null, [], [], [.. Enum.GetValues<ChannelId>().Select(i => new ChannelView(i, .5f, false, 0, new float[5]))], .5f, false, "mic", false, [], new KeyScheme().ToSaved(), "", null, true, new(true, true, 1));
        var app = new Application(); var lines = new List<string>(); int ticks = 0;
        Updater.Found = new(new(1, 10), "", "", 0);
        var w = new MainWindow(() => v, _ => { }) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        var view = w.OpenClips(true); view.Quiet(); view.Saved = () => []; w.Loaded += (_, _) => view.Open(clip);
        void Draw(string file)
        {
            w.UpdateLayout(); var e = (FrameworkElement)w.Content; var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(e);
            var p = new System.Windows.Media.Imaging.PngBitmapEncoder(); p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using var f = System.IO.File.Create(file); p.Save(f);
        }
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        t.Tick += (_, _) =>
        {
            if (!view.Ready) { if (++ticks > 30) { lines.Add("never opened"); w.Close(); } return; }
            if (ticks < 100) { ticks = 100; view.Unmute(); view.PressNoise(0); view.PressNoise(1); view.PressNoise(3); return; }
            lines.Add(view.NoiseState);
            if (++ticks == 102) { view.PressNoise(1); Draw(png + ".busy.png"); }
            if (ticks == 125) { Draw(png); view.PressNoise(0); view.Open(clip); view.Open(clip); } // off again, then another clip at once
            if (ticks > 130) { t.Stop(); w.Close(); }
        };
        t.Start(); app.Run(w);
        System.IO.File.WriteAllLines(png + ".txt", lines.Distinct());
    }

    // Takes the noise out of the first channel and the microphone, opens nothing, and exports with and without it.
    static void CleanTest(string clip, string folder)
    {
        var lines = new List<string>(); var s = new ClipSound(clip);
        foreach (int c in new[] { 0, 3 })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); int steps = 0;
            s.RemoveNoise(c, _ => steps++, default); s.Quiet[c] = true;
            lines.Add($"channel {c}: {watch.ElapsedMilliseconds} ms, {steps} steps, level {s.Levels[c].Average():F2} to {s.LevelsNow(c).Average():F2}");
        }
        var stop = new CancellationTokenSource(); stop.Cancel();
        try { s.RemoveNoise(1, _ => { }, stop.Token); lines.Add("FAIL stopping did nothing"); } catch (OperationCanceledException) { lines.Add($"{(!s.IsCleaned(1) ? "ok  " : "FAIL")} can be stopped"); }
        var files = s.CleanFiles; s.Hold();
        s.Dispose(); lines.Add($"{(System.IO.File.Exists(files[0]) ? "ok  " : "FAIL")} files stay while an export reads them");
        foreach (var (name, use) in new[] { ("noisy", (string?[]?)null), ("clean", files) })
            foreach (int mb in new[] { 0, 10 })
                try { string to = System.IO.Path.Combine(folder, $"{name}{mb}.mp4"); Exporter.Run(new(clip, to, 2, 8, [true, false, false, true], mb, true, [1, 1, 1, 2], use), 720, _ => { }); lines.Add($"ok   {to}"); } catch (Exception e) { lines.Add("FAIL " + e.Message); }
        s.LetGo(); lines.Add($"{(!System.IO.File.Exists(files[0]) ? "ok  " : "FAIL")} files are gone afterwards");
        System.IO.File.WriteAllLines(System.IO.Path.Combine(folder, "clean.txt"), lines);
    }

    static void ExportTest(string source, string folder)
    {
        var lines = new List<string>();
        foreach (var (mb, heard) in new[] { (0, new[] { true, false, true }), (1, new[] { true, true, true }), (10, new[] { false, true, false, true }) })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); double last = 0; string file = System.IO.Path.Combine(folder, $"e{mb}.mp4");
            try { Exporter.Run(new(source, file, 1.5, 5.5, heard, mb), 1440, p => last = p); lines.Add($"{file}|{new System.IO.FileInfo(file).Length / 1e6:F2} MB|progress {last:F2}|{watch.ElapsedMilliseconds} ms"); }
            catch (Exception e) { lines.Add($"{mb}: {e.Message}"); }
        }
        string song = System.IO.Path.Combine(folder, "e.mp3"); double end = 0;
        try { Exporter.Run(new(source, song, 1.5, 5.5, [true, false, true], 0, false), 1440, p => end = p); lines.Add($"{song}|{new System.IO.FileInfo(song).Length / 1e6:F2} MB|progress {end:F2}"); } catch (Exception e) { lines.Add("mp3: " + e.Message); }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(folder, "export.txt"), lines);
    }

    // Plays the gestures on a table that is not on screen and checks the commands that come out.
    static void DragTest(string file)
    {
        var sent = new List<Command>(); var lines = new List<string>();
        ChannelView[] c = [.. Enum.GetValues<ChannelId>().Select(i => new ChannelView(i, .5f, false, 0, new float[5]))];
        var v = new EngineView(EngineStatus.Playing, true, null, [], [new("jogo", ChannelId.Game, false), new("solto", null, false)], c, .5f, false, "mic", false, [], new KeyScheme().ToSaved(), "");
        var t = new TableView(); t.Changed += sent.Add;
        t.Measure(new(600, 688)); t.Arrange(new(0, 0, 600, 688)); t.Show(v);
        Point At(double angle, double r) => new(300 + Math.Cos(angle * Math.PI / 180) * r, 296 + Math.Sin(angle * Math.PI / 180) * r);
        void Gesture(string name, Point from, Point to, Func<Command, bool> expected, bool twice = false)
        {
            sent.Clear(); t.Press(from, twice); if (!twice) t.Drag(to); t.Release(to);
            lines.Add($"{(sent.Count == 1 && expected(sent[0]) ? "ok  " : "FAIL")} {name}: {string.Join("; ", sent.Select(s => $"{s.Name} {s.Channel} {s.Value:F2} {s.Text}"))}");
        }
        void Nothing(string name, Point from, Point to) { sent.Clear(); t.Press(from, false); t.Drag(to); t.Release(to); lines.Add($"{(sent.Count == 0 ? "ok  " : "FAIL")} {name}"); }
        double half = TableGeometry.Radius(.5f);
        Point gameIcon = At(210 - 30, 238), loose = new(172, 642);
        Gesture("program to chat", gameIcon, At(330, 200), x => x is { Name: "assign", Channel: ChannelId.Chat, Text: "jogo" });
        Gesture("program off the table", gameIcon, new(300, 642), x => x is { Name: "assign", Channel: null, Text: "jogo" });
        Gesture("loose program to media", loose, At(90, 200), x => x is { Name: "assign", Channel: ChannelId.Media, Text: "solto" });
        Nothing("program dropped where it was", gameIcon, At(210, 200));
        Gesture("double click mutes chat", At(330, half), At(330, half), x => x is { Name: "mute", Channel: ChannelId.Chat, Value: 1 }, true);
        Gesture("double click mutes the headphones", new(300, 296), new(300, 296), x => x is { Name: "mute", Channel: null, Value: 1 }, true);
        Gesture("ball of game to the loud end", At(210, half), At(210, TableGeometry.Radius(1)), x => x is { Name: "volume", Channel: ChannelId.Game, Value: > .99f });
        Gesture("ball of media to zero", At(90, half), At(90, TableGeometry.Radius(0)), x => x is { Name: "volume", Channel: ChannelId.Media, Value: < .01f });
        Gesture("ball grabbed off its middle does not jump", At(90, TableGeometry.Radius(0) + 25), At(90, TableGeometry.Radius(0) + 25), x => x is { Name: "volume", Channel: ChannelId.Media, Value: < .01f });
        Gesture("centre upwards", new(300, 296), new(300, 256), x => x is { Name: "volume", Channel: null, Value: > .69f and < .71f });
        Nothing("moving after letting go", new(590, 20), At(210, 200));
        System.IO.File.WriteAllLines(file, lines);
    }

    // Counts drawn frames off screen with moving sample data: in use, in the background, and silent.
    static void Fps(string file)
    {
        var lines = new List<string>();
        foreach (var (name, front, sound) in new[] { ("in use", true, true), ("background", false, true), ("in use, silent", true, false) })
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var keys = new KeyScheme().ToSaved();
            EngineView Make() { float l = sound ? (float)Math.Abs(Math.Sin(clock.Elapsed.TotalSeconds * 5)) : 0; return new(EngineStatus.Playing, true, null, [], [], [.. Enum.GetValues<ChannelId>().Select(c => new ChannelView(c, .5f, false, l, new float[5]))], 1, false, "Mic", false, [], keys, ""); }
            var frame = new System.Windows.Threading.DispatcherFrame();
            var w = new MainWindow(Make, _ => { }, front) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
            w.Show();
            int start = 0; double cpu = 0; var me = System.Diagnostics.Process.GetCurrentProcess();
            var warm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            warm.Tick += (_, _) => { if (start == 0) { start = Math.Max(1, w.RingFrames); me.Refresh(); cpu = me.TotalProcessorTime.TotalSeconds; clock.Restart(); warm.Interval = TimeSpan.FromSeconds(5); return; } warm.Stop(); me.Refresh(); lines.Add($"{name}: {(w.RingFrames - start) / clock.Elapsed.TotalSeconds:F0} fps, CPU {100 * (me.TotalProcessorTime.TotalSeconds - cpu) / clock.Elapsed.TotalSeconds:F1}% of one core"); w.Close(); frame.Continue = false; };
            warm.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        System.IO.File.WriteAllLines(file, lines);
    }

    // Switches through every theme with the window open.
    static void ThemeTest(string file)
    {
        var lines = new List<string>(); var sent = new List<string>();
        var v = new EngineView(EngineStatus.Playing, true, null, [], [], [.. Enum.GetValues<ChannelId>().Select(i => new ChannelView(i, .5f, false, 0, new float[5]))], .5f, false, "mic", false, [], new KeyScheme().ToSaved(), "", null, true, new(true, true, 1));
        var app = new Application();
        var w = new MainWindow(() => v, c => { if (c.Name == "theme") sent.Add(c.Name); }) { Left = -4000, Top = 50, Width = 1000, Height = 700, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        int i = 0;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        t.Tick += (_, _) =>
        {
            lines.Add($"{Look.Theme.Name}: room {((System.Windows.Media.SolidColorBrush)w.Background).Color}, {w.Left},{w.Top} {w.ActualWidth}x{w.ActualHeight}, windows {app.Windows.Count}, saved {Themes.Load().Name}");
            if (++i > 3) { t.Stop(); w.Close(); return; }
            w = w.ChangeTheme(Themes.All[i % 3])!;
        };
        t.Start(); app.Run(w);
        lines.Add($"told the engine {sent.Count} times");
        System.IO.File.WriteAllLines(file, lines);
    }

    // Draws the window with made-up data, without touching the engine.
    static void Shot(string file, int tab)
    {
        ChannelView[] c = [new(ChannelId.Game, .72f, false, .3f, [-6, -3, 1, 6, 3]), new(ChannelId.Chat, .85f, false, .1f, new float[5], .8f), new(ChannelId.Media, .38f, true, 0, new float[5])];
        OutputDevice d = new("a", "Headphones (Example)"), other = new("b", "Monitor (Example)");
        var v = new EngineView(EngineStatus.Playing, true, d, [d, other], [new("ExampleGame", ChannelId.Game, false), new("Discord", ChannelId.Chat, true), new("firefox", ChannelId.Media, false), new("notepad", null, false, @"C:\Windows\System32\notepad.exe")], c, .8f, false, "Mic", false, [], new KeyScheme().ToSaved(), "", [d, other, new("c", "Wired headphones (Example)")], true, new(true, true, 1, false, true, 60), new() { ["ExampleGame"] = .3f, ["Discord"] = .1f, ["firefox"] = 0 }, new([new("x", "Desk microphone (Example)"), new("y", "Webcam (Example)")], ["y"], "y"));
        if (tab is >= 5 and <= 7) // the update strip: new, arriving, failed
        {
            Updater.Found = new(new(1, 10), "", "", 0); Updater.Busy = tab == 6; Updater.Percent = 42; if (tab == 7) Updater.Problem = "The download did not finish. Check the internet.";
            tab = 0;
        }
        if (tab == 1) v = v with { Programs = [.. v.Programs.Where(p => p.Channel is not null)] }; // nothing off the table
        if (tab == 9) { v = v with { Status = EngineStatus.NeedsCable, On = false }; tab = 0; }
        var app = new Application();
        var w = new MainWindow(() => v, _ => { }) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        w.OpenTab(tab);
        // Waits a moment, so the sound rings have grown.
        var grown = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        w.ContentRendered += (_, _) => grown.Start();
        grown.Tick += (_, _) =>
        {
            grown.Stop();
            var e = (FrameworkElement)w.Content;
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            b.Render(e);
            var p = new System.Windows.Media.Imaging.PngBitmapEncoder();
            p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
            using (var f = System.IO.File.Create(file)) p.Save(f);
            w.Close();
        };
        app.Run(w);
    }
#endif
}
