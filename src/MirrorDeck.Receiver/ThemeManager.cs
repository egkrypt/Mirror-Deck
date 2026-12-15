using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using MirrorDeck.Core;

namespace MirrorDeck.App;

internal static partial class ThemeManager
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;

    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    public static ThemeTokens ActiveTokens { get; private set; } = ThemeCatalog.DefaultLight;
    public static ThemePreference CurrentPreference { get; private set; } = ThemePreference.Dark;

    public static bool IsReducedMotion => !SystemParameters.ClientAreaAnimation;

    public static bool IsDarkEffective(ThemePreference pref)
    {
        if (SystemParameters.HighContrast)
            return true;
        return pref switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => IsWindowsDarkTheme()
        };
    }

    private static SolidColorBrush FreezeBrush(string hex)
    {
        if (!ThemeCatalog.TryParseColor(hex, out byte a, out byte r, out byte g, out byte b))
            return Brushes.Transparent;
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public static void ApplyToApp(ThemePreference pref)
    {
        CurrentPreference = pref;
        var res = Application.Current.Resources;
        var tokens = ThemeCatalog.Resolve(pref, IsWindowsDarkTheme());
        ActiveTokens = tokens;

        res["Radius"] = new CornerRadius(tokens.Shape.ReceiverRadius);
        res["BadgeRadius"] = new CornerRadius(tokens.Shape.BadgeRadius);
        res["PageInset"] = new Thickness(tokens.Spacing.PagePadding);
        res["CardInset"] = new Thickness(tokens.Spacing.CardPadding);
        res["HeaderHeight"] = tokens.Header.Height;
        res["HeaderButtonWidth"] = tokens.Header.ButtonWidth;
        res["HeaderButtonHeight"] = tokens.Header.ButtonHeight;
        res["AppFont"] = new FontFamily(tokens.Typography.ReceiverFontFamily);

        if (SystemParameters.HighContrast)
        {
            res["AppBgBrush"] = SystemColors.WindowBrush;
            res["CardBgBrush"] = SystemColors.WindowBrush;
            res["SurfaceBrush"] = SystemColors.ControlBrush;
            res["BorderSubtleBrush"] = SystemColors.ActiveBorderBrush;
            res["TextPrimaryBrush"] = SystemColors.WindowTextBrush;
            res["TextSecondaryBrush"] = SystemColors.GrayTextBrush;
            res["AccentBrush"] = SystemColors.HighlightBrush;
            res["AccentTextBrush"] = SystemColors.HighlightTextBrush;
            res["SelectedBrush"] = SystemColors.ControlBrush;
            res["Action"] = SystemColors.HighlightBrush;
            res["ActionHover"] = SystemColors.HighlightBrush;
            res["SuccessBrush"] = SystemColors.WindowTextBrush;
            res["WarningBrush"] = SystemColors.WindowTextBrush;
            res["ErrorBrush"] = SystemColors.WindowTextBrush;
            res["Danger"] = SystemColors.HighlightBrush;
            res["CloseHoverBrush"] = SystemColors.HighlightBrush;
            res["HeaderBgBrush"] = SystemColors.WindowBrush;
            res["HeaderTextBrush"] = SystemColors.WindowTextBrush;
            res["VideoBgBrush"] = SystemColors.WindowBrush;
            res["Sidebar"] = SystemColors.WindowBrush;
            res["OverlayBgBrush"] = SystemColors.WindowBrush;
            res["OverlayBorderBrush"] = SystemColors.ActiveBorderBrush;
            res["OverlayTextBrush"] = SystemColors.WindowTextBrush;
            res["OnSidebar"] = SystemColors.WindowTextBrush;
            res["TrayHover"] = SystemColors.ControlBrush;
            return;
        }

        var c = tokens.Colors;
        res["AppBgBrush"] = FreezeBrush(c.Background);
        res["CardBgBrush"] = FreezeBrush(c.Surface);
        res["SurfaceBrush"] = FreezeBrush(c.SurfaceAlt);
        res["BorderSubtleBrush"] = FreezeBrush(c.Border);
        res["TextPrimaryBrush"] = FreezeBrush(c.Text);
        res["TextSecondaryBrush"] = FreezeBrush(c.TextMuted);
        res["AccentBrush"] = FreezeBrush(c.Accent);
        res["AccentTextBrush"] = FreezeBrush(c.AccentText);
        res["SelectedBrush"] = FreezeBrush(c.Selected);
        res["Action"] = FreezeBrush(c.AccentFill);
        res["ActionHover"] = FreezeBrush(c.AccentHover);
        res["SuccessBrush"] = FreezeBrush(c.Success);
        res["WarningBrush"] = FreezeBrush(c.Warning);
        res["ErrorBrush"] = FreezeBrush(c.Danger);
        res["Danger"] = FreezeBrush(c.DangerFill);
        res["CloseHoverBrush"] = FreezeBrush(c.CloseHover);
        res["HeaderBgBrush"] = FreezeBrush(c.HeaderBackground);
        res["HeaderTextBrush"] = FreezeBrush(c.HeaderText);
        res["VideoBgBrush"] = FreezeBrush(c.VideoBackground);
        res["Sidebar"] = FreezeBrush(c.OverlayBackground);
        res["OverlayBgBrush"] = FreezeBrush(c.OverlayBackground);
        res["OverlayBorderBrush"] = FreezeBrush(c.OverlayBorder);
        res["OverlayTextBrush"] = FreezeBrush(c.OverlayText);
        res["OnSidebar"] = FreezeBrush(c.OverlayText);
        res["RailSecondary"] = FreezeBrush(c.OverlayMuted);
        res["TrayHover"] = FreezeBrush(c.OverlayHover);
    }

    public static void ApplyWindowBackdrop(Window window, ThemePreference pref)
    {
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return;

        int dark = IsDarkEffective(pref) ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        // Rounded corners on Windows 11 (DWMWCP_ROUND = 2)
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            // Keep system caption buttons, snapping and high contrast on the receiver.
            static int CaptionColor(string hex)
            {
                if (SystemParameters.HighContrast || !ThemeCatalog.TryParseColor(hex, out _, out byte r, out byte g, out byte b))
                    return -1; // DWMWA_COLOR_DEFAULT
                return r | (g << 8) | (b << 16);
            }
            var tokens = ThemeCatalog.Resolve(pref, IsWindowsDarkTheme());
            int background = CaptionColor(tokens.Colors.HeaderBackground);
            int foreground = CaptionColor(tokens.Colors.HeaderText);
            _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref background, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref foreground, sizeof(int));
            int round = 2;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));
        }

    }

    private static bool IsWindowsDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 0;
        }
        catch
        {
        }
        return true;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
