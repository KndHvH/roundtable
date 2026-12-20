using Mesa.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
namespace Mesa.App;

static class Look
{
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public static Theme Theme { get; private set; } = null!;
    public static Brush Room = null!, Felt = null!, Felt2 = null!, Edge = null!, Text = null!, Soft = null!, Pink = null!;
    public static Brush[] Channel = [];
    /// <summary>Channel colours plus the microphone.</summary>
    public static Brush[] Area = [];
    static ControlTemplate Round = null!;
    public static Style ThinScroll = null!;
    static Look() => Use(Themes.Load());

    /// <summary>Takes the colours of a theme. A window keeps the ones it was made with.</summary>
    public static void Use(Theme t)
    {
        Theme = t;
        Room = B(t.Room); Felt = B(t.Felt); Felt2 = B(t.Felt2); Edge = B(t.Edge); Text = B(t.Text); Soft = B(t.Soft); Pink = B(t.Accent);
        Channel = [B(t.Game), B(t.Chat), B(t.Media)];
        Area = [.. Channel, Pink];
        Round = (ControlTemplate)XamlReader.Parse(RoundXaml.Replace("FOCUS", t.Text));
        ThinScroll = (Style)XamlReader.Parse(ScrollXaml.Replace("THUMB", t.Edge));
    }

    public static readonly string[] Names = ["Game", "Chat", "Media"];
    public static readonly FontFamily Font = new("Bahnschrift, Segoe UI");
    const string RoundXaml = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="b" Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}" BorderThickness="2" BorderBrush="Transparent">
            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/></Border>
          <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Opacity" Value=".85"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="b" Property="Opacity" Value=".45"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="FOCUS"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """;
    const string ScrollXaml = """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <Setter Property="Width" Value="8"/><Setter Property="MinWidth" Value="8"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar"><Track x:Name="PART_Track" IsDirectionReversed="True">
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="THUMB" CornerRadius="3" Margin="2,0,0,0"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track></ControlTemplate></Setter.Value></Setter>
        </Style>
        """;
    /// <summary>Sound with a small cross.</summary>
    public static FrameworkElement NoiseIcon(Brush colour) => new System.Windows.Shapes.Path
    {
        Data = Geometry.Parse("M2,8 V10 M5.5,5.5 V12.5 M9,3 V15 M12.5,6 V9 M12,12 L16,16 M16,12 L12,16"), Stroke = colour, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center
    };
    public static TextBlock Label(string t, double size = 16, Brush? color = null, bool bold = false) => new() { Text = t, FontSize = size, Foreground = color ?? Text, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static Button Button(string t, Action click, Brush? back = null, Brush? fore = null)
    {
        var b = new Button { Content = t, Template = Round, Background = back ?? Felt, Foreground = fore ?? Text, Padding = new(14, 8, 14, 8), FontSize = 16, FocusVisualStyle = null, Cursor = System.Windows.Input.Cursors.Hand };
        b.Click += (_, _) => click();
        return b;
    }
}
