using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>The length of a clip with two handles for the cut and a line for the playing position. All in seconds.</summary>
sealed class TimeLine : FrameworkElement
{
    const double Side = 14;
    double length = 1, from, to = 1, at;
    int held; // 1 start, 2 end, 3 position
    public double From => from;
    public double To => to;
    public double At { get => at; set { at = value; InvalidateVisual(); } }
    public event Action? CutChanged;
    public event Action<double>? Seek;
    public TimeLine() { Height = 64; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Hand; System.Windows.Automation.AutomationProperties.SetName(this, "Linha do tempo: setas andam um segundo, I marca o começo, O marca o fim"); }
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
        double y = 12, h = ActualHeight - 24;
        d.DrawRoundedRectangle(Look.Felt, null, new(X(0), y, X(length) - X(0), h), 8, 8);
        d.DrawRectangle(Look.Edge, null, new(X(from), y, X(to) - X(from), h));
        foreach (double x in new[] { X(from), X(to) }) { d.DrawRoundedRectangle(Look.Pink, null, new(x - 7, y - 6, 14, h + 12), 5, 5); d.DrawLine(new(Look.Room, 2), new(x, y + 9), new(x, y + h - 9)); }
        d.DrawRectangle(Look.Text, null, new(X(at) - 1.5, 2, 3, ActualHeight - 4));
    }
}
