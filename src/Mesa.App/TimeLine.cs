using Mesa.Core.Clips;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>The length of a clip with two handles for the cut and a line for the playing position. All in seconds.</summary>
sealed class TimeLine : FrameworkElement
{
    public const double Side = 14, Top = 12, Lane = 26;
    readonly List<(Brush Colour, float[] Levels, float Gain, bool Heard)> lanes = [];
    double length = 1, from, to = 1, at;
    int held; // 1 start, 2 end, 3 position
    public double From => from;
    public double To => to;
    public double At { get => at; set { at = value; InvalidateVisual(); } }
    public event Action? CutChanged;
    public event Action<double>? Seek;
    public TimeLine() { Height = 64; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Hand; System.Windows.Automation.AutomationProperties.SetName(this, "Timeline: arrows move one second, I marks the start, O marks the end"); }
    /// <summary>One lane for each channel with sound. Without any, the bar is plain.</summary>
    public void Show(IEnumerable<(Brush Colour, float[] Levels, float Gain, bool Heard)> channels)
    {
        lanes.Clear(); lanes.AddRange(channels);
        Height = lanes.Count < 2 ? 64 : 2 * Top + lanes.Count * Lane;
        InvalidateVisual();
    }
    public void Open(double seconds) { length = Math.Max(.1, seconds); from = at = 0; to = length; InvalidateVisual(); CutChanged?.Invoke(); }

    double X(double t) => Side + t / length * Math.Max(1, ActualWidth - 2 * Side);
    double T(double x) => Math.Clamp((x - Side) / Math.Max(1, ActualWidth - 2 * Side) * length, 0, length);
    void Cut(int end, double t)
    {
        double least = Math.Min(.5, length);
        if (end == 1) from = Math.Clamp(t, 0, to - least); else to = Math.Clamp(t, from + least, length);
        CutChanged?.Invoke(); Seek?.Invoke(end == 1 ? from : Math.Max(from, to - .05)); InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); CaptureMouse();
        double x = e.GetPosition(this).X, a = Math.Abs(x - X(from)), b = Math.Abs(x - X(to));
        held = Math.Min(a, b) > 16 ? 3 : a < b ? 1 : 2;
        if (held == 3) Seek?.Invoke(T(x));
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (!IsMouseCaptured) return; double t = T(e.GetPosition(this).X); if (held == 3) Seek?.Invoke(t); else Cut(held, t); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: Seek?.Invoke(Math.Max(0, at - 1)); break;
            case Key.Right: Seek?.Invoke(Math.Min(length, at + 1)); break;
            case Key.I: Cut(1, at); break;
            case Key.O: Cut(2, at); break;
            default: e.Handled = false; break;
        }
    }
    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        double y = Top, h = ActualHeight - 2 * Top;
        d.DrawRoundedRectangle(Look.Felt, null, new(X(0), y, X(length) - X(0), h), 8, 8);
        d.DrawRectangle(lanes.Count == 0 ? Look.Edge : Look.Felt2, null, new(X(from), y, X(to) - X(from), h));
        DrawLanes(d, y, h);
        foreach (double x in new[] { X(from), X(to) }) { d.DrawRoundedRectangle(Look.Pink, null, new(x - 7, y - 6, 14, h + 12), 5, 5); d.DrawLine(new(Look.Room, 2), new(x, y + 9), new(x, y + h - 9)); }
        d.DrawRectangle(Look.Text, null, new(X(at) - 1.5, 2, 3, ActualHeight - 4));
    }
    void DrawLanes(DrawingContext d, double y, double h)
    {
        if (lanes.Count == 0) return;
        double lane = h / lanes.Count, wide = X(length) - X(0);
        int bars = (int)(wide / 3);
        for (int c = 0; c < lanes.Count; c++)
        {
            var (colour, levels, gain, heard) = lanes[c];
            double middle = y + lane * (c + .5);
            if (c > 0) d.DrawRectangle(Look.Room, null, new(X(0), y + lane * c - .5, wide, 1));
            // Two shapes in all, what is kept and what is cut, so moving the line stays cheap.
            StreamGeometry kept = new(), cut = new();
            using (var k = kept.Open()) using (var o = cut.Open())
                for (int b = 0; b < bars; b++)
                {
                    int first = b * levels.Length / bars, last = Math.Max(first + 1, (b + 1) * levels.Length / bars);
                    float v = 0;
                    for (int i = first; i < last; i++) v = Math.Max(v, levels[i]);
                    double tall = Math.Max(1, ClipLevels.At(v, gain) * (lane - 5)), x = X(0) + b * 3, t = T(x + 1);
                    var g = t >= from && t <= to ? k : o;
                    g.BeginFigure(new(x, middle - tall / 2), true, true);
                    g.PolyLineTo([new(x + 2, middle - tall / 2), new(x + 2, middle + tall / 2), new(x, middle + tall / 2)], false, false);
                }
            d.PushOpacity(heard ? 1 : .2); d.DrawGeometry(colour, null, kept); d.Pop();
            d.PushOpacity(heard ? .3 : .1); d.DrawGeometry(colour, null, cut); d.Pop();
        }
    }
}
