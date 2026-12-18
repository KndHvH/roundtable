using Mesa.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>The round table: the closer a channel is to you, the louder it plays.</summary>
sealed class TableView : FrameworkElement
{
    static readonly Point Centre = new(300, 300);
    readonly double[] angles = [205, 325, 90];
    readonly float[] shown = new float[3], target = new float[3], levels = new float[3];
    EngineView? view;
    int dragging = -1;
    double masterFrom, masterStart;
    public int Selected { get; private set; }
    public event Action? SelectionChanged;
    public event Action<Command>? Changed;

    public TableView() { Rings = new(this) { IsHitTestVisible = false }; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Hand; ToolTip = "Arraste um canal para perto de você para ouvir mais alto"; }
    public void Show(EngineView? v)
    {
        bool first = view is null;
        view = v;
        if (v is not null) for (int i = 0; i < 3; i++) if (dragging != i && Environment.TickCount64 > holdUntil) { target[i] = v.Channels[i].Volume; if (first) shown[i] = target[i]; }
        var look = v is null ? "" : $"{v.Status}{v.Master}{v.MasterMuted}{string.Join(',', v.Channels.Select(c => c.Muted))}";
        if (look != lastLook) { lastLook = look; InvalidateVisual(); }
    }
    string lastLook = "-";
    // Right after a change here, older news from the engine must not pull the channel back.
    long holdUntil;

    /// <summary>Moves volumes and rings one step closer to their targets. Returns false once everything is still.</summary>
    public bool Animate(double seconds)
    {
        bool moved = false, rings = false;
        bool playing = view?.Status == EngineStatus.Playing;
        for (int i = 0; i < 3; i++)
        {
            float gap = target[i] - shown[i];
            if (gap != 0) { shown[i] = Math.Abs(gap) < .002f ? target[i] : shown[i] + gap * (float)(1 - Math.Exp(-seconds / .05)); moved = true; }
            float level = playing ? MathF.Sqrt(Math.Min(1, view!.Channels[i].Level)) : 0, rise = level - levels[i];
            if (rise != 0) { levels[i] = Math.Abs(rise) < .004f ? level : levels[i] + rise * (float)(1 - Math.Exp(-seconds / (rise > 0 ? .025 : .09))); rings = true; }
        }
        if (moved) InvalidateVisual();
        if (moved || rings) Rings.InvalidateVisual();
        return moved || rings;
    }

    public RingLayer Rings { get; }
    /// <summary>Only the rings change on most frames, so they are drawn apart from the text and shapes.</summary>
    public sealed class RingLayer(TableView table) : FrameworkElement
    {
        static readonly Pen[] Pens = [.. Look.Channel.Select(b => { var p = new Pen(b, 2); p.Freeze(); return p; })];
        public int Frames { get; private set; }
        protected override void OnRender(DrawingContext d)
        {
            Frames++;
            double k = table.Scale;
            d.PushTransform(new MatrixTransform(k, 0, 0, k, (table.ActualWidth - 600 * k) / 2, (table.ActualHeight - 600 * k) / 2));
            for (int i = 0; i < 3; i++) if (table.levels[i] > .01) { double r = 47 + table.levels[i] * 24; d.DrawEllipse(null, Pens[i], table.At(i), r, r); }
            d.Pop();
        }
    }
    Point At(int i) { double a = angles[i] * Math.PI / 180, r = TableGeometry.Radius(shown[i]); return Centre + new Vector(Math.Cos(a) * r, Math.Sin(a) * r); }
    double Scale => Math.Min(ActualWidth, ActualHeight) / 600;
    Point ToTable(Point p) => new((p.X - (ActualWidth - 600 * Scale) / 2) / Scale, (p.Y - (ActualHeight - 600 * Scale) / 2) / Scale);
    void Select(int i) { Selected = i; SelectionChanged?.Invoke(); InvalidateVisual(); }
    void SetVolume(int i, double v) { target[i] = shown[i] = (float)Math.Clamp(v, 0, 1); holdUntil = Environment.TickCount64 + 250; Changed?.Invoke(new("volume", (ChannelId)i, shown[i])); InvalidateVisual(); Rings.InvalidateVisual(); }
    void SetMaster(double v) => Changed?.Invoke(new("volume", null, (float)Math.Clamp(v, 0, 1)));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = ToTable(e.GetPosition(this));
        for (int i = 2; i >= 0; i--)
            if ((p - At(i)).Length <= 48)
            {
                Select(i);
                if (e.ClickCount == 2 && view is not null) Changed?.Invoke(new("mute", (ChannelId)i, view.Channels[i].Muted ? 0 : 1)); else { dragging = i; CaptureMouse(); }
                return;
            }
        if ((p - Centre).Length <= 62 && view is not null) { dragging = 3; masterFrom = p.Y; masterStart = view.Master; CaptureMouse(); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging < 0) return;
        var p = ToTable(e.GetPosition(this));
        if (dragging == 3) { SetMaster(masterStart + (masterFrom - p.Y) / 200); return; }
        var v = p - Centre;
        if (v.Length > 1) angles[dragging] = Math.Atan2(v.Y, v.X) * 180 / Math.PI;
        SetVolume(dragging, TableGeometry.Volume(v.Length));
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) => dragging = -1;
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = ToTable(e.GetPosition(this));
        double step = Math.Sign(e.Delta) * .05;
        for (int i = 2; i >= 0; i--) if ((p - At(i)).Length <= 48) { Select(i); SetVolume(i, shown[i] + step); return; }
        if (view is not null) SetMaster(view.Master + step);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: Select((Selected + 2) % 3); break;
            case Key.Right: Select((Selected + 1) % 3); break;
            case Key.Up: SetVolume(Selected, shown[Selected] + .05); break;
            case Key.Down: SetVolume(Selected, shown[Selected] - .05); break;
            case Key.Space when view is not null: Changed?.Invoke(new("mute", (ChannelId)Selected, view.Channels[Selected].Muted ? 0 : 1)); break;
            default: e.Handled = false; break;
        }
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        d.PushTransform(new TranslateTransform((ActualWidth - 600 * Scale) / 2, (ActualHeight - 600 * Scale) / 2));
        d.PushTransform(new ScaleTransform(Scale, Scale));
        d.DrawEllipse(Look.Felt, null, Centre, 292, 292);
        foreach (int r in new[] { 118, 168, 218 }) d.DrawEllipse(null, new(Look.Edge, 1), Centre, r, r);
        bool playing = view?.Status == EngineStatus.Playing;
        if (!playing) d.PushOpacity(.5);
        for (int i = 0; i < 3; i++)
        {
            var p = At(i);
            bool muted = view?.Channels[i].Muted == true;
            bool focus = i == Selected && IsKeyboardFocused;
            d.DrawEllipse(muted ? Look.Room : Look.Channel[i], new(i == Selected ? Brushes.White : Look.Channel[i], focus ? 5 : 3), p, 46, 46);
            var ink = muted ? Look.Text : Look.Room;
            Write(d, Look.Names[i], 16, ink, p + new Vector(0, -10));
            Write(d, muted ? "mudo" : $"{shown[i] * 100:F0}", 20, ink, p + new Vector(0, 12));
        }
        if (!playing) d.Pop();
        d.DrawEllipse(Look.Text, null, Centre, 62, 62);
        double master = view?.Master ?? 0;
        if (master >= .999) d.DrawEllipse(null, new(Look.Room, 5), Centre, 55, 55);
        else if (master > 0)
        {
            double a = master * 2 * Math.PI - Math.PI / 2;
            var f = new PathFigure(Centre + new Vector(0, -55), [new ArcSegment(Centre + new Vector(55 * Math.Cos(a), 55 * Math.Sin(a)), new(55, 55), 0, master > .5, SweepDirection.Clockwise, true)], false);
            d.DrawGeometry(null, new(Look.Room, 5), new PathGeometry([f]));
        }
        bool lost = view?.Status == EngineStatus.WaitingForHeadphones;
        Write(d, lost ? "Sem fone" : "Você", 17, Look.Room, Centre + new Vector(0, -13));
        Write(d, lost ? "…" : view?.MasterMuted == true ? "mudo" : $"{master * 100:F0}", 24, Look.Room, Centre + new Vector(0, 13));
        d.Pop();
        d.Pop();
    }
    void Write(DrawingContext d, string s, double size, Brush b, Point c)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new(Look.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(t, new(c.X - t.Width / 2, c.Y - t.Height / 2));
    }
}
