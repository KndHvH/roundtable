using Mesa.App;
using Mesa.Core;
using System.Windows;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
#if DEBUG
        if (args is ["--fps", var report]) { Fps(report); return; }
        if (args is ["--shot", var file, var tab]) { Shot(file, int.Parse(tab)); return; }
#endif
        using var one = new Mutex(true, @"Local\MesaWindow", out bool first);
        if (!first) return;
        var client = new EngineClient();
        client.Start();
        new Application().Run(new MainWindow(() => client.Latest, client.Send));
    }
#if DEBUG
    // Counts drawn frames off screen with moving sample data: in use, in the background, and silent.
    static void Fps(string file)
    {
        var lines = new List<string>();
        foreach (var (name, front, sound) in new[] { ("in use", true, true), ("background", false, true), ("in use, silent", true, false) })
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var keys = new Hotkeys().ToSaved();
            EngineView Make() { float l = sound ? (float)Math.Abs(Math.Sin(clock.Elapsed.TotalSeconds * 5)) : 0; return new(EngineStatus.Playing, true, null, [], [], [.. Enum.GetValues<ChannelId>().Select(c => new ChannelView(c, .5f, false, l, new float[5]))], 1, false, "Mic", .8f, false, [], keys, ""); }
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

    // Draws the window with made-up data, without touching the engine.
    static void Shot(string file, int tab)
    {
        ChannelView[] c = [new(ChannelId.Game, .72f, false, .3f, [-6, -3, 1, 6, 3]), new(ChannelId.Chat, .85f, false, .1f, new float[5], .8f), new(ChannelId.Media, .38f, true, 0, new float[5])];
        OutputDevice d = new("a", "Headphones (Exemplo)");
        var v = new EngineView(EngineStatus.Playing, true, d, [d], [new("JogoExemplo", ChannelId.Game, false), new("Discord", ChannelId.Chat, true), new("firefox", ChannelId.Media, false)], c, .8f, false, "Mic", .82f, false, [], new Hotkeys().ToSaved(), "");
        var app = new Application();
        var w = new MainWindow(() => v, _ => { }) { Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        w.OpenTab(tab);
        w.ContentRendered += (_, _) =>
        {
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
