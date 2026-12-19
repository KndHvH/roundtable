using Mesa.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>A round table with four areas. The ball in each area is its volume; program icons are dragged between areas.</summary>
sealed class TableView : FrameworkElement
{
    public const int Mic = 3;
    const int Outside = 7;
    const double W = 600, H = 688, Edge = 292, Hub = 58, Ball = 39, Chip = 21;
    static readonly Point Centre = new(300, 296);
    static readonly double[] Angles = [225, 315, 45, 135];
    static readonly (double R, double Turn)[] Slots = [(238, -22), (238, 22), (172, -29), (172, 29), (238, -36), (238, 36)];
    static readonly Brush[] Calm = [.. Look.Area.Select(b => Tint(b, .13))], Chosen = [.. Look.Area.Select(b => Tint(b, .24))], Target = [.. Look.Area.Select(b => Tint(b, .45))];
    static readonly Geometry[] Wedges = [.. Angles.Select(Wedge)];
    readonly float[] shown = new float[4], target = new float[4], levels = new float[4];
    readonly List<(ProgramInfo Program, Point At)> chips = [];
    EngineView? view;
    string lastLook = "-";
    long holdUntil; // right after a change here, older news must not pull a ball back
    int ball = -1;
    double hubFrom, hubStart;
    ProgramInfo? carried;
    Point hand;

    public int Selected { get; private set; }
    public event Action? SelectionChanged;
    public event Action<Command>? Changed;
    public RingLayer Rings { get; }

    public TableView() { Rings = new(this) { IsHitTestVisible = false }; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Hand; System.Windows.Automation.AutomationProperties.SetName(this, "Mesa: setas escolhem a área e mudam o volume, espaço deixa mudo"); }

    static Brush Tint(Brush b, double opacity) { var c = b.Clone(); c.Opacity = opacity; c.Freeze(); return c; }
    static Point Polar(double degrees, double r) => Centre + new Vector(Math.Cos(degrees * Math.PI / 180) * r, Math.Sin(degrees * Math.PI / 180) * r);
    static Geometry Wedge(double middle)
    {
        var f = new PathFigure(Centre, [new LineSegment(Polar(middle - 45, Edge), true), new ArcSegment(Polar(middle + 45, Edge), new(Edge, Edge), 0, false, SweepDirection.Clockwise, true)], true);
        var g = new PathGeometry([f]); g.Freeze(); return g;
    }
    Point At(int i) => Polar(Angles[i], TableGeometry.Radius(shown[i]));
    double Scale => Math.Min(ActualWidth / W, ActualHeight / H);
    Matrix Fit { get { double k = Scale; return new(k, 0, 0, k, (ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2); } }
    Point ToTable(Point p) { var m = Fit; if (!m.HasInverse) return p; m.Invert(); return m.Transform(p); }
    static int AreaAt(Point p) { var v = p - Centre; return v.Length > Edge ? -1 : v.Y < 0 ? (v.X < 0 ? 0 : 1) : v.X < 0 ? Mic : 2; }
    float VolumeOf(int i) => view is null ? 0 : i == Mic ? view.MicVolume : view.Channels[i].Volume;
    bool MutedOf(int i) => view is not null && (i == Mic ? view.MicMuted : view.Channels[i].Muted);

    public void Show(EngineView? v)
    {
        bool first = view is null;
        if (ReferenceEquals(v, view)) return;
        view = v;
        if (v is null) { if (lastLook != "") { lastLook = ""; chips.Clear(); InvalidateVisual(); } return; }
        for (int i = 0; i < 4; i++) if (ball != i && Environment.TickCount64 > holdUntil) { target[i] = VolumeOf(i); if (first) shown[i] = target[i]; }
        var look = $"{v.Status}{v.Master:F2}{v.MasterMuted}{v.MicMuted}{string.Join(',', v.Channels.Select(c => c.Muted))}{string.Join('|', v.Programs)}";
        if (look == lastLook) return;
        lastLook = look;
        Arrange(v.Programs);
        InvalidateVisual();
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
        for (int i = 0; i < 4; i++)
        {
            float gap = target[i] - shown[i];
            if (gap != 0) { shown[i] = Math.Abs(gap) < .002f ? target[i] : shown[i] + gap * (float)(1 - Math.Exp(-seconds / .05)); moved = true; }
            float level = playing && i != Mic ? MathF.Sqrt(Math.Min(1, view!.Channels[i].Level)) : 0, rise = level - levels[i];
            if (rise != 0) { levels[i] = Math.Abs(rise) < .004f ? level : levels[i] + rise * (float)(1 - Math.Exp(-seconds / (rise > 0 ? .025 : .09))); rings = true; }
        }
        if (moved) InvalidateVisual();
        if (moved || rings) Rings.InvalidateVisual();
        return moved || rings;
    }

    /// <summary>Only the rings change on most frames, so they are drawn apart from the rest.</summary>
    public sealed class RingLayer(TableView table) : FrameworkElement
    {
        static readonly Pen[] Pens = [.. Look.Area.Select(b => { var p = new Pen(b, 2); p.Freeze(); return p; })];
        public int Frames { get; private set; }
        protected override void OnRender(DrawingContext d)
        {
            Frames++;
            d.PushTransform(new MatrixTransform(table.Fit));
            for (int i = 0; i < 4; i++) if (table.levels[i] > .01) { double r = Ball + 1 + table.levels[i] * 18; d.DrawEllipse(null, Pens[i], table.At(i), r, r); }
            d.Pop();
        }
    }

    void Select(int i) { if (Selected == i) return; Selected = i; SelectionChanged?.Invoke(); InvalidateVisual(); }
    void SetVolume(int i, double v)
    {
        target[i] = shown[i] = (float)Math.Clamp(v, 0, 1);
        holdUntil = Environment.TickCount64 + 250;
        Changed?.Invoke(i == Mic ? new("micvolume", null, shown[i]) : new("volume", (ChannelId)i, shown[i]));
        InvalidateVisual(); Rings.InvalidateVisual();
    }
    void SetHub(double v) => Changed?.Invoke(new("volume", null, (float)Math.Clamp(v, 0, 1)));
    void ToggleMute(int i) => Changed?.Invoke(i == Mic ? new("micmute", null, MutedOf(i) ? 0 : 1) : new("mute", (ChannelId)i, MutedOf(i) ? 0 : 1));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        Press(ToTable(e.GetPosition(this)), e.ClickCount == 2);
    }
    internal void Press(Point p, bool twice)
    {
        if (view is null) return;
        hand = p;
        for (int i = 0; i < 4; i++)
            if ((p - At(i)).Length <= Ball) { Select(i); if (twice) ToggleMute(i); else { ball = i; CaptureMouse(); } return; }
        foreach (var c in chips) if ((p - c.At).Length <= Chip + 3) { carried = c.Program; CaptureMouse(); InvalidateVisual(); return; }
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
            // Only movement along the area's own line counts.
            double a = Angles[ball] * Math.PI / 180;
            var v = p - Centre;
            SetVolume(ball, TableGeometry.Volume(v.X * Math.Cos(a) + v.Y * Math.Sin(a)));
            return;
        }
        var over = chips.FirstOrDefault(c => (p - c.At).Length <= Chip + 3).Program;
        ToolTip = over is null ? null : over.NeedsReopen && over.Channel is not null ? over.Name + ": reabra para entrar no canal" : over.Name;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Release(ToTable(e.GetPosition(this)));
    internal void Release(Point p)
    {
        if (carried is { } program)
        {
            int area = AreaAt(p);
            ChannelId? channel = area < 0 ? null : (ChannelId)area;
            if (area != Mic && channel != program.Channel) Changed?.Invoke(new("assign", channel, 0, program.Name));
            if (area is >= 0 and not Mic) Select(area);
        }
        ReleaseMouseCapture();
        LetGo();
    }
    void LetGo() { ball = -1; carried = null; InvalidateVisual(); }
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
            case Key.Left: Select((Selected + 3) % 4); break;
            case Key.Right: Select((Selected + 1) % 4); break;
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
        for (int i = 0; i < 4; i++) d.DrawGeometry(i == over && i != Mic ? Target[i] : i == Selected ? Chosen[i] : Calm[i], new(Look.Room, 7), Wedges[i]);
        for (int i = 0; i < 4; i++)
        {
            d.DrawLine(new(Look.Area[i], 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashStyle = new([0, 3], 0), DashCap = PenLineCap.Round }, Polar(Angles[i], TableGeometry.Near), Polar(Angles[i], TableGeometry.Far));
            var p = At(i);
            bool muted = MutedOf(i);
            d.DrawEllipse(muted ? Look.Room : Look.Area[i], new(i == Selected ? Brushes.White : Look.Area[i], i == Selected && IsKeyboardFocused ? 5 : 3), p, Ball, Ball);
            var ink = muted ? Look.Text : Look.Room;
            Write(d, i == Mic ? "Mic" : Look.Names[i], 14, ink, p + new Vector(0, -10));
            Write(d, muted ? "mudo" : $"{shown[i] * 100:F0}", 19, ink, p + new Vector(0, 10));
        }
        for (int i = 0; i < 3; i++) if (view?.Programs.Count(p => p.Channel == (ChannelId)i) is { } n && n > Slots.Length) Write(d, $"+{n - Slots.Length}", 15, Look.Text, Polar(Angles[i], 272));
        var outside = new Rect(20, 604, 560, 76);
        d.DrawRoundedRectangle(carried is not null && over < 0 ? Look.Felt2 : null, new(Look.Edge, 1.5), outside, 18, 18);
        Write(d, "Fora da mesa", 14, Look.Soft, new(82, 642));
        if (view?.Programs.Count(p => p.Channel is null) is { } rest && rest > Outside) Write(d, $"+{rest - Outside}", 14, Look.Soft, new(560, 642));
        foreach (var c in chips) if (!ReferenceEquals(c.Program, carried)) DrawChip(d, c.Program, c.At);
        d.DrawEllipse(Look.Text, new(Look.Room, 7), Centre, Hub, Hub);
        double master = view?.Master ?? 0;
        if (master >= .999) d.DrawEllipse(null, new(Look.Room, 4), Centre, 47, 47);
        else if (master > 0)
        {
            double turn = master * 360 - 90;
            d.DrawGeometry(null, new(Look.Room, 4), new PathGeometry([new PathFigure(Polar(-90, 47), [new ArcSegment(Polar(turn, 47), new(47, 47), 0, master > .5, SweepDirection.Clockwise, true)], false)]));
        }
        Write(d, "Geral", 15, Look.Room, Centre + new Vector(0, -13));
        Write(d, view?.Status == EngineStatus.WaitingForHeadphones ? "sem fone" : view?.MasterMuted == true ? "mudo" : $"{master * 100:F0}", view?.Status == EngineStatus.WaitingForHeadphones ? 15 : 23, Look.Room, Centre + new Vector(0, 11));
        if (carried is not null) DrawChip(d, carried, hand);
        d.Pop();
    }

    void DrawChip(DrawingContext d, ProgramInfo p, Point at)
    {
        d.DrawEllipse(Look.Text, p.NeedsReopen && p.Channel is not null ? new(Look.Channel[2], 4) : null, at, Chip, Chip);
        if (AppIcons.Get(p.Path) is { } icon) d.DrawImage(icon, new(at.X - 13, at.Y - 13, 26, 26)); else Write(d, p.Name[..1].ToUpperInvariant(), 20, Look.Room, at);
        Write(d, p.Name.Length > 9 ? p.Name[..8] + "…" : p.Name, 12, Look.Text, at + new Vector(0, Chip + 9));
    }
    void Write(DrawingContext d, string s, double size, Brush b, Point c)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new(Look.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(t, new(c.X - t.Width / 2, c.Y - t.Height / 2));
    }
}
