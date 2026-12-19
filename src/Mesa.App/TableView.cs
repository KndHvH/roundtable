using Mesa.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>A round table with three areas. The ball in each area is its volume; program icons are dragged between areas.</summary>
sealed class TableView : FrameworkElement
{
    const int Outside = 7;
    const double W = 600, H = 688, Edge = 292, Hub = 58, Ball = 39, Chip = 21;
    static readonly Point Centre = new(300, 296);
    static readonly double[] Angles = [210, 330, 90];
    static readonly (double R, double Turn)[] Slots = [(238, -30), (238, 30), (165, -38), (165, 38), (238, -50), (238, 50)];
    readonly Brush[] Track = [.. Look.Channel.Select(b => Tint(b, .3))], Calm = [.. Look.Channel.Select(b => Tint(b, .13))], Chosen = [.. Look.Channel.Select(b => Tint(b, .24))], Target = [.. Look.Channel.Select(b => Tint(b, .45))];
    static readonly Geometry[] Wedges = [.. Angles.Select(Wedge)];
    readonly float[] shown = new float[3], target = new float[3], levels = new float[3];
    readonly Dictionary<string, float> programLevels = [];
    const double Swing = 24, ChipSwing = 18; // how far a ring grows
    readonly List<(ProgramInfo Program, Point At)> chips = [];
    EngineView? view;
    string lastLook = "-";
    long holdUntil; // right after a change here, older news must not pull a ball back
    int ball = -1;
    double hubFrom, hubStart, grab;
    ProgramInfo? carried;
    Point hand;

    public int Selected { get; private set; }
    public event Action? SelectionChanged;
    public event Action<Command>? Changed;
    public RingLayer Rings { get; }

    public TableView() { Rings = new(this) { IsHitTestVisible = false }; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Hand; System.Windows.Automation.AutomationProperties.SetName(this, "Table: arrows choose the area and change the volume, space mutes"); }

    static Brush Tint(Brush b, double opacity) { var c = b.Clone(); c.Opacity = opacity; c.Freeze(); return c; }
    static Point Polar(double degrees, double r) => Centre + new Vector(Math.Cos(degrees * Math.PI / 180) * r, Math.Sin(degrees * Math.PI / 180) * r);
    static Geometry Wedge(double middle)
    {
        var f = new PathFigure(Centre, [new LineSegment(Polar(middle - 60, Edge), true), new ArcSegment(Polar(middle + 60, Edge), new(Edge, Edge), 0, false, SweepDirection.Clockwise, true)], true);
        var g = new PathGeometry([f]); g.Freeze(); return g;
    }
    /// <summary>How far a point is along the line of an area.</summary>
    static double Along(int i, Point p) { double a = Angles[i] * Math.PI / 180; var v = p - Centre; return v.X * Math.Cos(a) + v.Y * Math.Sin(a); }
    Point At(int i) => Polar(Angles[i], TableGeometry.Radius(shown[i]));
    double Scale => Math.Min(ActualWidth / W, ActualHeight / H);
    Matrix Fit { get { double k = Scale; return new(k, 0, 0, k, (ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2); } }
    Point ToTable(Point p) { var m = Fit; if (!m.HasInverse) return p; m.Invert(); return m.Transform(p); }
    static int AreaAt(Point p) { var v = p - Centre; double a = (Math.Atan2(v.Y, v.X) * 180 / Math.PI + 360) % 360; return v.Length > Edge ? -1 : a is >= 30 and < 150 ? 2 : a is >= 150 and < 270 ? 0 : 1; }
    float VolumeOf(int i) => view?.Channels[i].Volume ?? 0;
    bool MutedOf(int i) => view?.Channels[i].Muted == true;

    public void Show(EngineView? v)
    {
        bool first = view is null;
        if (ReferenceEquals(v, view)) return;
        view = v;
        if (v is null) { if (lastLook != "") { lastLook = ""; chips.Clear(); InvalidateVisual(); Rings.InvalidateVisual(); } return; }
        for (int i = 0; i < 3; i++) if (ball != i && Environment.TickCount64 > holdUntil) { target[i] = VolumeOf(i); if (first) shown[i] = target[i]; }
        var look = $"{v.Status}{v.Master:F2}{v.MasterMuted}{string.Join(',', v.Channels.Select(c => c.Muted))}{string.Join('|', v.Programs)}";
        if (look == lastLook) return;
        lastLook = look;
        Arrange(v.Programs);
        InvalidateVisual(); Rings.InvalidateVisual();
    }

    void Arrange(IReadOnlyList<ProgramInfo> programs)
    {
        chips.Clear();
        for (int i = 0; i < 3; i++)
        {
            int n = 0;
            foreach (var p in programs.Where(p => p.Channel == (ChannelId)i).Take(Slots.Length)) { var (r, turn) = Slots[n++]; chips.Add((p, Polar(Angles[i] + turn, r))); }
        }
        double x = 172;
        foreach (var p in programs.Where(p => p.Channel is null).Take(Outside)) { chips.Add((p, new(x, 642))); x += 58; }
    }

    /// <summary>Moves volumes and rings one step closer to their targets. Returns false once everything is still.</summary>
    public bool Animate(double seconds)
    {
        bool moved = false, rings = false, playing = view?.Status == EngineStatus.Playing;
        for (int i = 0; i < 3; i++)
        {
            float gap = target[i] - shown[i];
            if (gap != 0) { shown[i] = Math.Abs(gap) < .002f ? target[i] : shown[i] + gap * (float)(1 - Math.Exp(-seconds / .05)); moved = true; }
            float now = Toward(levels[i], playing ? view!.Channels[i].Level : 0, seconds);
            if (now != levels[i]) { levels[i] = now; rings = true; }
        }
        foreach (var (program, _) in chips)
        {
            float was = programLevels.GetValueOrDefault(program.Name), now = Toward(was, playing && program.Channel is not null ? view!.Levels?.GetValueOrDefault(program.Name) ?? 0 : 0, seconds);
            if (now != was) { programLevels[program.Name] = now; rings = true; }
        }
        if (moved) InvalidateVisual();
        if (moved || rings) Rings.InvalidateVisual();
        return moved || rings;
    }

    /// <summary>One step of a ring: quick to grow, slow to shrink.</summary>
    static float Toward(float shown, float level, double seconds)
    {
        level = TableGeometry.Ring(level);
        float rise = level - shown;
        return Math.Abs(rise) < .004f ? level : shown + rise * (float)(1 - Math.Exp(-seconds / (rise > 0 ? .025 : .09)));
    }

    /// <summary>Only the rings change on most frames, so they are drawn apart from the rest. The names of the programs go on top of them.</summary>
    public sealed class RingLayer(TableView table) : FrameworkElement
    {
        readonly Pen[] Pens = [.. Look.Channel.Select(b => { var p = new Pen(b, 2); p.Freeze(); return p; })];
        readonly Dictionary<(string, double), FormattedText> names = [];
        public int Frames { get; private set; }
        protected override void OnRender(DrawingContext d)
        {
            Frames++;
            d.PushTransform(new MatrixTransform(table.Fit));
            for (int i = 0; i < 3; i++) if (table.levels[i] > .01) { double r = Ball + 1 + table.levels[i] * Swing; d.DrawEllipse(null, Pens[i], table.At(i), r, r); }
            foreach (var (program, at) in table.chips)
                if (program.Channel is { } c && !ReferenceEquals(program, table.carried) && table.programLevels.GetValueOrDefault(program.Name) is > .01f and var level)
                { double r = Chip + 1 + level * ChipSwing; d.DrawEllipse(null, Pens[(int)c], at, r, r); }
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (var (program, at) in table.chips)
            {
                if (ReferenceEquals(program, table.carried)) continue;
                if (!names.TryGetValue((program.Name, dpi), out var t)) names[(program.Name, dpi)] = t = Text(Short(program.Name), 12, Look.Text, dpi);
                Put(d, t, at + NameBelow);
            }
            d.Pop();
        }
    }

    /// <summary>Selects without telling anyone.</summary>
    public void Choose(int i) { Selected = i; InvalidateVisual(); }
    void Select(int i) { if (Selected == i) return; Selected = i; SelectionChanged?.Invoke(); InvalidateVisual(); }
    void SetVolume(int i, double v)
    {
        target[i] = shown[i] = (float)Math.Clamp(v, 0, 1);
        holdUntil = Environment.TickCount64 + 250;
        Changed?.Invoke(new("volume", (ChannelId)i, shown[i]));
        InvalidateVisual(); Rings.InvalidateVisual();
    }
    void SetHub(double v) => Changed?.Invoke(new("volume", null, (float)Math.Clamp(v, 0, 1)));
    void ToggleMute(int i) => Changed?.Invoke(new("mute", (ChannelId)i, MutedOf(i) ? 0 : 1));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        Press(ToTable(e.GetPosition(this)), e.ClickCount == 2);
    }
    internal void Press(Point p, bool twice)
    {
        if (view is null) return;
        hand = p;
        for (int i = 0; i < 3; i++)
            if ((p - At(i)).Length <= Ball) { Select(i); if (twice) ToggleMute(i); else { ball = i; grab = Along(i, p) - TableGeometry.Radius(shown[i]); CaptureMouse(); } return; }
        foreach (var c in chips) if ((p - c.At).Length <= Chip + 3) { carried = c.Program; CaptureMouse(); InvalidateVisual(); Rings.InvalidateVisual(); return; }
        if ((p - Centre).Length <= Hub) { if (twice) Changed?.Invoke(new("mute", null, view.MasterMuted ? 0 : 1)); else { ball = 4; hubFrom = p.Y; hubStart = view.Master; CaptureMouse(); } return; }
        if (AreaAt(p) is >= 0 and var area) Select(area);
    }
    protected override void OnMouseMove(MouseEventArgs e) => Drag(ToTable(e.GetPosition(this)));
    internal void Drag(Point p)
    {
        if (carried is not null) { hand = p; InvalidateVisual(); return; }
        if (ball == 4) { SetHub(hubStart + (hubFrom - p.Y) / 200); return; }
        if (ball >= 0)
        {
            // The ball keeps the distance it had to the pointer, so it never jumps when grabbed.
            SetVolume(ball, TableGeometry.Volume(Along(ball, p) - grab));
            return;
        }
        var over = chips.FirstOrDefault(c => (p - c.At).Length <= Chip + 3).Program;
        ToolTip = over is null ? null : over.NeedsReopen && over.Channel is not null ? over.Name + ": reopen it to join the channel" : over.Name;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Release(ToTable(e.GetPosition(this)));
    internal void Release(Point p)
    {
        if (carried is { } program)
        {
            int area = AreaAt(p);
            ChannelId? channel = area < 0 ? null : (ChannelId)area;
            if (channel != program.Channel) Changed?.Invoke(new("assign", channel, 0, program.Name));
            if (area >= 0) Select(area);
        }
        ReleaseMouseCapture();
        LetGo();
    }
    void LetGo() { ball = -1; carried = null; InvalidateVisual(); Rings.InvalidateVisual(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) => LetGo();
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (view is null) return;
        var p = ToTable(e.GetPosition(this));
        double step = Math.Sign(e.Delta) * .05;
        if ((p - Centre).Length <= Hub) SetHub(view.Master + step);
        else if (AreaAt(p) is >= 0 and var i) { Select(i); SetVolume(i, target[i] + step); }
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (view is null) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: Select((Selected + 2) % 3); break;
            case Key.Right: Select((Selected + 1) % 3); break;
            case Key.Up: SetVolume(Selected, target[Selected] + .05); break;
            case Key.Down: SetVolume(Selected, target[Selected] - .05); break;
            case Key.Space: ToggleMute(Selected); break;
            default: e.Handled = false; break;
        }
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        d.PushTransform(new MatrixTransform(Fit));
        d.DrawEllipse(Look.Felt, null, Centre, Edge, Edge);
        int over = carried is null ? -1 : AreaAt(hand);
        for (int i = 0; i < 3; i++) d.DrawGeometry(i == over ? Target[i] : i == Selected ? Chosen[i] : Calm[i], new(Look.Room, 7), Wedges[i]);
        for (int i = 0; i < 3; i++)
        {
            var p = At(i);
            d.DrawLine(new(Track[i], 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Polar(Angles[i], TableGeometry.Near), Polar(Angles[i], TableGeometry.Far));
            d.DrawLine(new(Look.Channel[i], 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Polar(Angles[i], TableGeometry.Near), p);
            bool muted = MutedOf(i);
            d.DrawEllipse(muted ? Look.Room : Look.Channel[i], new(i == Selected ? Look.Text : Look.Channel[i], i == Selected && IsKeyboardFocused ? 5 : 3), p, Ball, Ball);
            var ink = muted ? Look.Text : Look.Room;
            Write(d, Look.Names[i], 14, ink, p + new Vector(0, -10));
            Write(d, muted ? "muted" : $"{shown[i] * 100:F0}", 19, ink, p + new Vector(0, 10));
        }
        for (int i = 0; i < 3; i++) if (view?.Programs.Count(p => p.Channel == (ChannelId)i) is { } n && n > Slots.Length) Write(d, $"+{n - Slots.Length}", 15, Look.Text, Polar(Angles[i] + 13, 272));
        // Empty, it only shows up as a place to drop a program.
        if (carried is not null || view?.Programs.Any(p => p.Channel is null) == true)
        {
            d.DrawRoundedRectangle(carried is not null && over < 0 ? Look.Felt2 : null, new(Look.Edge, 1.5), new(20, 604, 560, 76), 18, 18);
            Write(d, "Off the table", 14, Look.Soft, new(82, 642));
        }
        if (view?.Programs.Count(p => p.Channel is null) is { } rest && rest > Outside) Write(d, $"+{rest - Outside}", 14, Look.Soft, new(560, 642));
        foreach (var c in chips) if (!ReferenceEquals(c.Program, carried)) DrawIcon(d, c.Program, c.At);
        d.DrawEllipse(Look.Text, new(Look.Room, 7), Centre, Hub, Hub);
        double master = view?.Master ?? 0;
        if (master >= .999) d.DrawEllipse(null, new(Look.Room, 4), Centre, 47, 47);
        else if (master > 0)
        {
            double turn = master * 360 - 90;
            d.DrawGeometry(null, new(Look.Room, 4), new PathGeometry([new PathFigure(Polar(-90, 47), [new ArcSegment(Polar(turn, 47), new(47, 47), 0, master > .5, SweepDirection.Clockwise, true)], false)]));
        }
        Write(d, "Master", 15, Look.Room, Centre + new Vector(0, -13));
        Write(d, view?.Status == EngineStatus.WaitingForHeadphones ? "no device" : view?.MasterMuted == true ? "muted" : $"{master * 100:F0}", view?.Status == EngineStatus.WaitingForHeadphones ? 15 : 23, Look.Room, Centre + new Vector(0, 11));
        if (carried is not null) { DrawIcon(d, carried, hand); Write(d, Short(carried.Name), 12, Look.Text, hand + NameBelow); }
        d.Pop();
    }

    static readonly Vector NameBelow = new(0, Chip + 9);
    static string Short(string name) => name.Length > 9 ? name[..8] + "…" : name;
    void DrawIcon(DrawingContext d, ProgramInfo p, Point at)
    {
        d.DrawEllipse(Look.Text, p.NeedsReopen && p.Channel is not null ? new(Look.Channel[2], 4) : null, at, Chip, Chip);
        if (AppIcons.Get(p.Path) is { } icon) d.DrawImage(icon, new(at.X - 13, at.Y - 13, 26, 26)); else Write(d, p.Name[..1].ToUpperInvariant(), 20, Look.Room, at);
    }
    void Write(DrawingContext d, string s, double size, Brush b, Point c) => Put(d, Text(s, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip), c);
    static FormattedText Text(string s, double size, Brush b, double dpi) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new(Look.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, b, dpi);
    static void Put(DrawingContext d, FormattedText t, Point c) => d.DrawText(t, new(c.X - t.Width / 2, c.Y - t.Height / 2));
}
