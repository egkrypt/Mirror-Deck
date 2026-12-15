global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Layout;
global using Avalonia.Media;
global using MirrorDeck.Core;
global using static MirrorDeck.Desktop.Design;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;

namespace MirrorDeck.Desktop;

internal static class Design
{
    public const int Unit = 8, Radius = 12, Body = 14, Caption = 13, Heading = 18, TitleSize = 28;
    private static readonly Dictionary<string, string> Strings = JsonSerializer.Deserialize<Dictionary<string, string>>(
        typeof(Design).Assembly.GetManifestResourceStream("MirrorDeck.App.Strings.json")!)!;
    public static string T(string key, params object[] args) =>
        args.Length == 0 ? Strings[key] : string.Format(Strings[key], args);

    private static IBrush Color(string dark, string light) =>
        Brush.Parse(Application.Current?.ActualThemeVariant == ThemeVariant.Light ? light : dark);
    public static IBrush Bg => Color("#16151E", "#F7F7F8");
    public static IBrush Surface => Color("#252332", "#FFFFFF");
    public static IBrush Edge => Color("#484555", "#E3E3E8");
    public static IBrush Selected => Color("#40345E", "#EFEBF8");
    public static IBrush TextColor => Color("#FAF9FF", "#18181B");
    public static IBrush Sub => Color("#CBC9D7", "#545462");
    public static IBrush Purple => Color("#CFBCFF", "#5B3FA6");
    public static IBrush Fill => Color("#6443B0", "#5B3FA6");
    public static IBrush Green => Color("#81DBAF", "#206546");

    public static TextBlock Label(string text, int size = Body, bool strong = false, IBrush? ink = null) => new()
    {
        Text = text, FontSize = size, Foreground = ink ?? TextColor, TextWrapping = TextWrapping.Wrap,
        FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    public static StackPanel Stack(params Control[] children)
    {
        var stack = new StackPanel { Spacing = Unit };
        foreach (var item in children) stack.Children.Add(item);
        return stack;
    }

    public static StackPanel Row(params Control[] children)
    {
        var row = Stack(children);
        row.Orientation = Orientation.Horizontal;
        row.VerticalAlignment = VerticalAlignment.Center;
        return row;
    }

    public static Grid Split(Control left, Control right, string cols = "*,Auto")
    {
        var grid = new Grid { ColumnDefinitions = new(cols), ColumnSpacing = Unit };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    public static Border Card(Control child) => new()
    {
        Background = Surface, BorderBrush = Edge, BorderThickness = new(1), CornerRadius = new(Radius),
        Padding = new(Unit * 2), Child = child
    };

    public static TControl Named<TControl>(TControl control, string label) where TControl : Control
    {
        AutomationProperties.SetName(control, label);
        return control;
    }

    public static Button ActionButton(string label, Action click, bool primary = false)
    {
        var button = Named(new Button
        {
            Content = label, FontSize = Body, MinHeight = 36, CornerRadius = new(Unit),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new(14, 6),
            Background = primary ? Fill : Brushes.Transparent, BorderBrush = primary ? Fill : Edge,
            Foreground = primary ? Brushes.White : TextColor, BorderThickness = new(1)
        }, label);
        button.Click += (_, _) => click();
        return button;
    }

    public static TextBox Field(string key, string value, int max = 128) =>
        Named(new TextBox { Text = value, MaxLength = max, PlaceholderText = T(key), MinWidth = 72 }, T(key));

    public static ComboBox Choice(string key, string[] captions, int index)
    {
        var box = new ComboBox { ItemsSource = captions, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch };
        return Named(box, T(key));
    }

    public static CheckBox Toggle(string key, bool value) =>
        Named(new CheckBox { Content = T(key), IsChecked = value }, T(key));

    public static string PresetName(QualityPreset mode) => T(mode == QualityPreset.Performance ? "PerformanceMode" : mode.ToString());

    public static PathIcon Icon(string key)
    {
        string path = key switch
        {
            "App" => "M2 2H18V9H16V4H4V17H8V19H2Z M10 11H23V23H10Z",
            "Android" => "M6 1H18V23H6Z M8 3V21H16V3Z M11 18H13V20H11Z",
            "AirPlay" => "M1 3H23V18H17V16H21V5H3V16H7V18H1Z M12 13L20 22H4Z",
            "HDMI" => "M1 5H23V14L19 19H5L1 14Z M3 7V13L6 17H18L21 13V7Z M6 10H18V12H6Z",
            "VR" => "M2 5H22L24 17L21 20H16L12 16L8 20H3L0 17Z M6 10V14H10V10Z M14 10V14H18V10Z",
            "History" => "M12 1A11 11 0 1 1 1 12H3A9 9 0 1 0 6 5L9 8H1V0L4 3A11 11 0 0 1 12 1Z M11 6H13V12L17 15L16 17L11 13Z",
            "Settings" => "M1 5H6V3H10V5H23V7H10V9H6V7H1Z M1 12H14V10H18V12H23V14H18V16H14V14H1Z M1 19H6V17H10V19H23V21H10V23H6V21H1Z",
            _ => "M1 3H23V17H1Z M3 5V15H21V5Z M8 19H16V21H8Z"
        };
        return new PathIcon { Data = Geometry.Parse(path), Width = 20, Height = 20, Foreground = Purple };
    }
}
