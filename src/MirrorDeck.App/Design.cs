global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Layout;
global using Avalonia.Media;
global using MirrorDeck.Core;
global using static MirrorDeck.Desktop.Design;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Styling;

namespace MirrorDeck.Desktop;

internal static class Design
{
    private static ThemeTokens? customTheme;
    private static LayoutDocument activeLayout = CustomizePresets.BuiltInLayouts[0];

    public static LayoutDocument ActiveLayout => activeLayout;

    public static void SetActive(ThemeTokens? tokens, LayoutDocument layout)
    {
        customTheme = tokens;
        activeLayout = layout;
    }

    public static ThemeTokens ActiveTheme =>
        customTheme ?? ThemeCatalog.Resolve(Application.Current?.ActualThemeVariant == ThemeVariant.Light ? ThemePreference.Light : ThemePreference.Dark, true);

    public static bool IsCompactHeader => string.Equals(activeLayout.DeviceHeaderStyle, "compact", StringComparison.OrdinalIgnoreCase);

    public static double Unit => ActiveTheme.Spacing.Unit;
    public static double PagePadding => ActiveTheme.Spacing.PagePadding;
    public static double CardPadding => ActiveTheme.Spacing.CardPadding;
    public static double SectionGap => ActiveTheme.Spacing.SectionGap;
    public static double Radius => ActiveTheme.Shape.CardRadius;
    public static double ControlRadius => ActiveTheme.Shape.ControlRadius;
    public static double PillRadius => ActiveTheme.Shape.PillRadius;
    public static double BorderWidth => ActiveTheme.Shape.BorderWidth;
    public static double Body => ActiveTheme.Typography.BaseSize;
    public static double Caption => ActiveTheme.Typography.CaptionSize;
    public static double Heading => ActiveTheme.Typography.HeadingSize;
    public static double TitleSize => ActiveTheme.Typography.TitleSize;
    public static double HeaderHeight => IsCompactHeader ? Math.Min(28, ActiveTheme.Header.Height) : ActiveTheme.Header.Height;
    public static double DesktopHeaderButtonWidth => ActiveTheme.Header.DesktopButtonWidth;
    public static double TitleBarHeight => ActiveTheme.Header.TitleBarHeight;
    public static double TitleBarButtonWidth => ActiveTheme.Header.TitleBarButtonWidth;

    private static readonly Dictionary<string, string> Strings = JsonSerializer.Deserialize<Dictionary<string, string>>(
        typeof(Design).Assembly.GetManifestResourceStream("MirrorDeck.App.Strings.json")!)!;
    public static string T(string key, params object[] args) =>
        args.Length == 0 ? Strings[key] : string.Format(Strings[key], args);

    public static IBrush Bg => Brush.Parse(ActiveTheme.Colors.Background);
    public static IBrush Surface => Brush.Parse(ActiveTheme.Colors.Surface);
    public static IBrush SurfaceAlt => Brush.Parse(ActiveTheme.Colors.SurfaceAlt);
    public static IBrush Edge => Brush.Parse(ActiveTheme.Colors.Border);
    public static IBrush Selected => Brush.Parse(ActiveTheme.Colors.Selected);
    public static IBrush TextColor => Brush.Parse(ActiveTheme.Colors.Text);
    public static IBrush Sub => Brush.Parse(ActiveTheme.Colors.TextMuted);
    public static IBrush Purple => Brush.Parse(ActiveTheme.Colors.Accent);
    public static IBrush Fill => Brush.Parse(ActiveTheme.Colors.AccentFill);
    public static IBrush AccentText => Brush.Parse(ActiveTheme.Colors.AccentText);
    public static IBrush Green => Brush.Parse(ActiveTheme.Colors.Success);
    public static IBrush WarningBrush => Brush.Parse(ActiveTheme.Colors.Warning);
    public static IBrush DangerBrush => Brush.Parse(ActiveTheme.Colors.Danger);
    public static IBrush CloseHover => Brush.Parse(ActiveTheme.Colors.CloseHover);
    public static IBrush HeaderBg => Brush.Parse(ActiveTheme.Colors.HeaderBackground);
    public static IBrush HeaderText => Brush.Parse(ActiveTheme.Colors.HeaderText);
    public static IBrush VideoBg => Brush.Parse(ActiveTheme.Colors.VideoBackground);
    public static IBrush Scrim => Brush.Parse(ActiveTheme.Colors.Scrim);

    public static TextBlock Label(string text, double size = -1, bool strong = false, IBrush? ink = null) => new()
    {
        Text = text, FontSize = size > 0 ? size : Body, Foreground = ink ?? TextColor, TextWrapping = TextWrapping.Wrap,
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
        Background = Surface, BorderBrush = Edge, BorderThickness = new(BorderWidth), CornerRadius = new(Radius),
        Padding = new(CardPadding), Child = child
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
            Content = label, FontSize = Body, MinHeight = 36, CornerRadius = new(ControlRadius),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new(14, 6),
            Background = primary ? Fill : Brushes.Transparent, BorderBrush = primary ? Fill : Edge,
            Foreground = primary ? AccentText : TextColor, BorderThickness = new(BorderWidth)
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
            "Customize" => "M12 2A10 10 0 0 0 2 12C2 17.5 6.5 22 12 22C13.4 22 14.5 20.9 14.5 19.5C14.5 18.8 14.2 18.2 13.8 17.8C13.4 17.4 13.1 16.8 13.1 16.1C13.1 14.7 14.2 13.6 15.6 13.6H18C20.2 13.6 22 11.8 22 9.6C22 5.4 17.5 2 12 2Z M6.5 11A1.5 1.5 0 1 1 8 9.5A1.5 1.5 0 0 1 6.5 11Z M9.5 7.5A1.5 1.5 0 1 1 11 6A1.5 1.5 0 0 1 9.5 7.5Z M14.5 7.5A1.5 1.5 0 1 1 16 6A1.5 1.5 0 0 1 14.5 7.5Z M17.5 11A1.5 1.5 0 1 1 19 9.5A1.5 1.5 0 0 1 17.5 11Z",
            "History" => "M12 1A11 11 0 1 1 1 12H3A9 9 0 1 0 6 5L9 8H1V0L4 3A11 11 0 0 1 12 1Z M11 6H13V12L17 15L16 17L11 13Z",
            "Settings" => "M1 5H6V3H10V5H23V7H10V9H6V7H1Z M1 12H14V10H18V12H23V14H18V16H14V14H1Z M1 19H6V17H10V19H23V21H10V23H6V21H1Z",
            _ => "M1 3H23V17H1Z M3 5V15H21V5Z M8 19H16V21H8Z"
        };
        return new PathIcon { Data = Geometry.Parse(path), Width = 20, Height = 20, Foreground = Purple };
    }
}
