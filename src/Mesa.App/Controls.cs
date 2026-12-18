using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace Mesa.App;

/// <summary>A slim slider in the colours of the table. Values go from 0 to 1.</summary>
sealed class Bar(Brush fill, Brush track, string name) : FrameworkElement
{
    double value;
    public event Action<double>? Changed;
    public bool Dragging => IsMouseCaptured;
    public double Value { get => value; set { if (Math.Abs(this.value - value) < .0005) return; this.value = Math.Clamp(value, 0, 1); InvalidateVisual(); } }
    protected override void OnInitialized(EventArgs e) { base.OnInitialized(e); Setup(); }
    public Bar Setup() { Focusable = true; FocusVisualStyle = null; Height = 28; Cursor = Cursors.Hand; System.Windows.Automation.AutomationProperties.SetName(this, name); return this; }
    void Set(double v) { Value = Math.Round(Math.Clamp(v, 0, 1), 2); Changed?.Invoke(Value); }
    void From(MouseEventArgs e) => Set((e.GetPosition(this).X - 9) / Math.Max(1, ActualWidth - 18));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); From(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) From(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = e.Key switch { Key.Right or Key.Up => .05, Key.Left or Key.Down => -.05, _ => 0 };
        if (step != 0) { Set(value + step); e.Handled = true; }
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        double x = 9 + value * Math.Max(0, ActualWidth - 18), y = ActualHeight / 2;
        if (!IsEnabled) d.PushOpacity(.4);
        d.DrawRoundedRectangle(track, null, new(9, y - 3, Math.Max(0, ActualWidth - 18), 6), 3, 3);
        d.DrawRoundedRectangle(fill, null, new(9, y - 3, x - 9, 6), 3, 3);
        d.DrawEllipse(fill, IsKeyboardFocused ? new(Brushes.White, 3) : null, new(x, y), 9, 9);
        if (!IsEnabled) d.Pop();
    }
}

static class Picker
{
    /// <summary>Opens a small list under a button. Arrow keys and Esc work.</summary>
    public static Popup Open(Button under, IEnumerable<(string Text, bool Current, Action Choose)> items)
    {
        var list = new StackPanel();
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Cycle);
        var popup = new Popup { PlacementTarget = under, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, MinWidth = 150 };
        foreach (var (text, current, choose) in items)
        {
            var b = Look.Button(text, () => { popup.IsOpen = false; choose(); }, current ? Look.Pink : Look.Text, Look.Room);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            list.Children.Add(b);
        }
        popup.Child = new Border { Background = Look.Text, CornerRadius = new(12), Padding = new(6), Child = list };
        popup.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { popup.IsOpen = false; under.Focus(); e.Handled = true; } };
        popup.Opened += (_, _) => (list.Children.Count > 0 ? list.Children[0] : null)?.Focus();
        popup.IsOpen = true;
        return popup;
    }
}
