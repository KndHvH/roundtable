using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

sealed class EqView : FrameworkElement
{
    public static readonly string[] Bands = ["Grave", "Corpo", "Voz", "Presença", "Brilho"];
    float[] gains = new float[5];
    int drag = -1, at;
    Brush color = Look.Text;
    public event Action<float[]>? Changed;
    public EqView() { Height = 150; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.SizeNS; }
    public void Show(float[] g, Brush c) { if (drag >= 0 || (color == c && gains.SequenceEqual(g))) return; gains = [.. g]; color = c; InvalidateVisual(); }
    double X(int i) => ActualWidth * (i + .5) / 5;
    const double Mid = 75, PerDb = 5;
    static double Y(float g) => Mid - g * PerDb;
    void Set(int i, double g) { at = i; gains[i] = (float)Math.Clamp(Math.Round(g), -12, 12); InvalidateVisual(); Changed?.Invoke([.. gains]); }
    int Band(double x) => Math.Clamp((int)(x / ActualWidth * 5), 0, 4);
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); var p = e.GetPosition(this); drag = Band(p.X); CaptureMouse(); Set(drag, (Mid - p.Y) / PerDb); }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag >= 0) Set(drag, (Mid - e.GetPosition(this).Y) / PerDb); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) => drag = -1;
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int move = e.Key switch { Key.Left => -1, Key.Right => 1, _ => 0 }, gain = e.Key switch { Key.Up => 1, Key.Down => -1, _ => 0 };
        if (move != 0) { at = Math.Clamp(at + move, 0, 4); InvalidateVisual(); e.Handled = true; }
        if (gain != 0) { Set(at, gains[at] + gain); e.Handled = true; }
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        d.DrawLine(new(Look.Edge, 1), new(0, Mid), new(ActualWidth, Mid));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(0, Y(gains[0])), false, false);
            c.LineTo(new(X(0), Y(gains[0])), true, true);
            for (int i = 1; i < 5; i++) { double m = (X(i - 1) + X(i)) / 2; c.BezierTo(new(m, Y(gains[i - 1])), new(m, Y(gains[i])), new(X(i), Y(gains[i])), true, true); }
            c.LineTo(new(ActualWidth, Y(gains[4])), true, true);
        }
        d.DrawGeometry(null, new(color, 5), g);
        for (int i = 0; i < 5; i++) d.DrawEllipse(color, new(IsKeyboardFocused && i == at ? Brushes.White : Look.Room, 4), new(X(i), Y(gains[i])), 11, 11);
    }
}
