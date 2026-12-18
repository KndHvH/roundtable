using Mesa.App;
using Mesa.Core;
using System.Windows;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
#if DEBUG
        if (args is ["--shot", var file, var tab]) { Shot(file, int.Parse(tab)); return; }
#endif
        using var one = new Mutex(true, @"Local\MesaWindow", out bool first);
        if (!first) return;
        var client = new EngineClient();
        client.Start();
        new Application().Run(new MainWindow(() => client.Latest, client.Send));
    }
#if DEBUG
    // Draws the window with made-up data, without touching the engine.
    static void Shot(string file, int tab)
    {
        ChannelView[] c = [new(ChannelId.Game, .72f, false, .3f, [-6, -3, 1, 6, 3]), new(ChannelId.Chat, .85f, false, .1f, new float[5]), new(ChannelId.Media, .38f, true, 0, new float[5])];
        OutputDevice d = new("a", "Headphones (Exemplo)");
        var v = new EngineView(EngineStatus.Playing, true, d, [d], [new("JogoExemplo", ChannelId.Game, false), new("Discord", ChannelId.Chat, true), new("firefox", ChannelId.Media, false)], c, .8f, false, "Mic", .82f, false, []);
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
