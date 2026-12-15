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

    public static void ApplyToApp(ThemePreference pref)
    {
        var res = Application.Current.Resources;
        if (SystemParameters.HighContrast)
        {
            res["AppBgBrush"] = SystemColors.WindowBrush;
            res["CardBgBrush"] = SystemColors.WindowBrush;
            res["SurfaceBrush"] = SystemColors.ControlBrush;
            res["BorderSubtleBrush"] = SystemColors.ActiveBorderBrush;
            res["TextPrimaryBrush"] = SystemColors.WindowTextBrush;
            res["TextSecondaryBrush"] = SystemColors.GrayTextBrush;
            res["AccentBrush"] = SystemColors.HighlightBrush;
            res["SelectedBrush"] = SystemColors.ControlBrush;
            res["Action"] = SystemColors.HighlightBrush;
            res["SuccessBrush"] = SystemColors.WindowTextBrush;
            return;
        }

        string palette = IsDarkEffective(pref) ? "Dark" : "Light";
        foreach (string role in new[] { "AppBg", "CardBg", "Surface", "BorderSubtle", "TextPrimary", "TextSecondary", "Accent", "Selected", "Success", "Warning", "Error" })
            res[role + "Brush"] = res[palette + role];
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
            int CaptionColor(string role)
            {
                if (SystemParameters.HighContrast || window.TryFindResource(role) is not SolidColorBrush brush)
                    return -1; // DWMWA_COLOR_DEFAULT
                var c = brush.Color;
                return c.R | (c.G << 8) | (c.B << 16);
            }
            string palette = dark == 1 ? "Dark" : "Light";
            int background = CaptionColor(palette + "AppBg");
            int foreground = CaptionColor(palette + "TextPrimary");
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
