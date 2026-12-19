using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
namespace Mesa.App;

static class Look
{
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public static readonly Brush Room = B("#2a0b24"), Felt = B("#4a1640"), Felt2 = B("#5b2150"), Edge = B("#7d3a6e"), Text = B("#fdeef7"), Soft = B("#d3a9c6"), Pink = B("#ff9fc6");
    public static readonly Brush[] Channel = [B("#ff8438"), B("#a8dcff"), B("#ffd447")];
    /// <summary>Channel colours plus the microphone.</summary>
    public static readonly Brush[] Area = [.. Channel, Pink];
    public static readonly string[] Names = ["Jogo", "Conversa", "Mídia"];
    public static readonly FontFamily Font = new("Bahnschrift, Segoe UI");
    static readonly ControlTemplate Round = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="b" Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}" BorderThickness="2" BorderBrush="Transparent">
            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/></Border>
          <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Opacity" Value=".85"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="White"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    public static readonly Style ThinScroll = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <Setter Property="Width" Value="8"/><Setter Property="MinWidth" Value="8"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar"><Track x:Name="PART_Track" IsDirectionReversed="True">
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="#7d3a6e" CornerRadius="3" Margin="2,0,0,0"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track></ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    public static TextBlock Label(string t, double size = 16, Brush? color = null, bool bold = false) => new() { Text = t, FontSize = size, Foreground = color ?? Text, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static Button Button(string t, Action click, Brush? back = null, Brush? fore = null)
    {
        var b = new Button { Content = t, Template = Round, Background = back ?? Felt, Foreground = fore ?? Text, Padding = new(14, 8, 14, 8), FontSize = 16, FocusVisualStyle = null, Cursor = System.Windows.Input.Cursors.Hand };
        b.Click += (_, _) => click();
        return b;
    }
}
