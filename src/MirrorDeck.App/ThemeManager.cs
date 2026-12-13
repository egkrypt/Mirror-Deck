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
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtMainWindow = 2; // Mica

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
            res["AppleGlowBrush"] = SystemColors.ActiveBorderBrush;
            res["AndroidGlowBrush"] = SystemColors.ActiveBorderBrush;
            return;
        }

        bool dark = IsDarkEffective(pref);
        bool win11Mica = Environment.OSVersion.Version.Build >= 22621;

        if (dark)
        {
            res["AppBgBrush"] = new SolidColorBrush(win11Mica ? Color.FromArgb(0xD8, 0x16, 0x18, 0x1D) : Color.FromRgb(0x16, 0x18, 0x1D));
            res["CardBgBrush"] = new SolidColorBrush(Color.FromArgb(0xE8, 0x20, 0x23, 0x2B));
            res["SurfaceBrush"] = new SolidColorBrush(Color.FromRgb(0x28, 0x2C, 0x36));
            res["BorderSubtleBrush"] = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            res["TextPrimaryBrush"] = new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF9));
            res["TextSecondaryBrush"] = new SolidColorBrush(Color.FromRgb(0xA6, 0xAF, 0xBF));
            res["AccentBrush"] = new SolidColorBrush(Color.FromRgb(0x4F, 0x9C, 0xFF));
            res["AppleGlowBrush"] = new SolidColorBrush(Color.FromArgb(0x55, 0xD8, 0xE2, 0xF0));
            res["AndroidGlowBrush"] = new SolidColorBrush(Color.FromArgb(0x55, 0x3D, 0xDC, 0x84));
        }
        else
        {
            res["AppBgBrush"] = new SolidColorBrush(win11Mica ? Color.FromArgb(0xE0, 0xF5, 0xF7, 0xFA) : Color.FromRgb(0xF5, 0xF7, 0xFA));
            res["CardBgBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            res["SurfaceBrush"] = new SolidColorBrush(Color.FromRgb(0xED, 0xF0, 0xF5));
            res["BorderSubtleBrush"] = new SolidColorBrush(Color.FromArgb(0x22, 0x00, 0x00, 0x00));
            res["TextPrimaryBrush"] = new SolidColorBrush(Color.FromRgb(0x18, 0x1B, 0x22));
            res["TextSecondaryBrush"] = new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x72));
            res["AccentBrush"] = new SolidColorBrush(Color.FromRgb(0x00, 0x67, 0xC0));
            res["AppleGlowBrush"] = new SolidColorBrush(Color.FromArgb(0x40, 0x60, 0x75, 0x90));
            res["AndroidGlowBrush"] = new SolidColorBrush(Color.FromArgb(0x48, 0x24, 0xB4, 0x63));
        }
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
            int round = 2;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));
        }

        // Mica backdrop on Windows 11 22H2+ (solid neutral fallback on Windows 10 22H2)
        if (Environment.OSVersion.Version.Build >= 22621 && !SystemParameters.HighContrast)
        {
            int mica = DwmsbtMainWindow;
            _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref mica, sizeof(int));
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
