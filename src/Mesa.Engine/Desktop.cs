using Mesa.Core;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace Mesa.Engine;

/// <summary>Tray icon, global shortcuts and the on-screen notice. Lives on its own message-loop thread.</summary>
sealed class Desktop : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h, int id);
    const int WmHotkey = 0x312;
    const uint NoRepeat = 0x4000;
    readonly Dictionary<int, HotkeyCommand> commands = [];
    int nextId;
    readonly NotifyIcon tray;
    readonly Notice notice = new();
    readonly Action<HotkeyCommand> onHotkey;
    public string[] BusyKeys { get; private set; } = [];

    public Desktop(IReadOnlyDictionary<Hotkey, HotkeyCommand> keys, Action<HotkeyCommand> onHotkey, Action open, Action toggle, Action quit)
    {
        this.onHotkey = onHotkey;
        ShowInTaskbar = false;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir o Mesa", null, (_, _) => open());
        menu.Items.Add("Ligar ou desligar", null, (_, _) => toggle());
        menu.Items.Add("Sair", null, (_, _) => quit());
        tray = new() { Icon = DrawIcon(), Text = "Mesa", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => open();
        _ = Handle;
        _ = notice.Handle;
        Register(keys);
    }

    void Unregister() { foreach (int id in commands.Keys) UnregisterHotKey(Handle, id); commands.Clear(); }
    void Register(IReadOnlyDictionary<Hotkey, HotkeyCommand> keys)
    {
        Unregister();
        var busy = new List<string>();
        foreach (var (key, command) in keys)
        {
            if (command.Action == HotkeyAction.ToggleNoise) continue; // arrives with the noise filter
            uint repeat = command.Action is HotkeyAction.Up or HotkeyAction.Down ? 0 : NoRepeat;
            if (RegisterHotKey(Handle, ++nextId, (uint)key.Modifiers | repeat, (uint)key.Key)) commands[nextId] = command; else busy.Add(key.ToString());
        }
        BusyKeys = [.. busy];
    }
    /// <summary>Replaces all shortcuts. No keys at all pauses them while the window records a new one.</summary>
    public void SetKeys(IReadOnlyDictionary<Hotkey, HotkeyCommand> keys) => Invoke(() => Register(keys));

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && commands.TryGetValue((int)m.WParam, out var command)) onHotkey(command);
        base.WndProc(ref m);
    }
    public void Say(string text, Color color) { if (IsHandleCreated) BeginInvoke(() => notice.Say(text, color)); }
    public void End() => BeginInvoke(() =>
    {
        tray.Visible = false;
        Unregister();
        Application.ExitThread();
    });

    static Icon DrawIcon()
    {
        using var b = new Bitmap(32, 32);
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        void Dot(string c, float x, float y, float r) { using var br = new SolidBrush(ColorTranslator.FromHtml(c)); g.FillEllipse(br, x - r, y - r, 2 * r, 2 * r); }
        Dot("#5b2150", 16, 16, 16); Dot("#fdeef7", 16, 16, 5); Dot("#ff8438", 7.5f, 13, 4); Dot("#a8dcff", 23, 9, 4); Dot("#ffd447", 18, 26, 4);
        return Icon.FromHandle(b.GetHicon());
    }

    sealed class Notice : Form
    {
        readonly System.Windows.Forms.Timer hide = new() { Interval = 1400 };
        readonly Font font = new("Bahnschrift", 15, FontStyle.Bold);
        string text = "";
        Color dot;
        public Notice()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; DoubleBuffered = true;
            BackColor = ColorTranslator.FromHtml("#fdeef7"); ForeColor = ColorTranslator.FromHtml("#2a0b24");
            hide.Tick += (_, _) => { hide.Stop(); Hide(); };
        }
        protected override bool ShowWithoutActivation => true;
        // Topmost, click-through, never focused: it must not disturb a game.
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8; return p; } }
        public void Say(string t, Color c)
        {
            text = t; dot = c;
            var size = TextRenderer.MeasureText(t, font);
            var screen = Screen.PrimaryScreen!.WorkingArea;
            Bounds = new(screen.X + (screen.Width - size.Width - 84) / 2, screen.Y + 36, size.Width + 84, size.Height + 26);
            using var path = new GraphicsPath();
            int h = Height - 1;
            path.AddArc(0, 0, h, h, 90, 180); path.AddArc(Width - h - 1, 0, h, h, 270, 180); path.CloseFigure();
            var old = Region; Region = new(path); old?.Dispose();
            Invalidate();
            if (!Visible) Show();
            hide.Stop(); hide.Start();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new SolidBrush(dot);
            e.Graphics.FillEllipse(b, 24, Height / 2 - 9, 18, 18);
            TextRenderer.DrawText(e.Graphics, text, font, new Point(54, 13), ForeColor);
        }
    }
}
