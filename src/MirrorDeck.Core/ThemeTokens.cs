using System.Globalization;

namespace MirrorDeck.Core;

public sealed record ThemeColors(
    string Background,
    string Surface,
    string SurfaceAlt,
    string Border,
    string Selected,
    string Text,
    string TextMuted,
    string Accent,
    string AccentFill,
    string AccentHover,
    string AccentText,
    string Success,
    string Warning,
    string Danger,
    string DangerFill,
    string CloseHover,
    string HeaderBackground,
    string HeaderText,
    string VideoBackground,
    string OverlayBackground,
    string OverlayBorder,
    string OverlayText,
    string OverlayMuted,
    string OverlayHover,
    string Scrim);

public sealed record ThemeTypography(
    string FontFamily,
    string ReceiverFontFamily,
    string MonoFamily,
    double BaseSize,
    double CaptionSize,
    double SmallCaptionSize,
    double HeadingSize,
    double ReceiverHeadingSize,
    double TitleSize);

public sealed record ThemeShape(
    double CardRadius,
    double ControlRadius,
    double ReceiverRadius,
    double BadgeRadius,
    double PillRadius,
    double BorderWidth);

public sealed record ThemeSpacing(
    double Unit,
    double PagePadding,
    double CardPadding,
    double SectionGap);

public sealed record ThemeHeader(
    double Height,
    double ButtonWidth,
    double DesktopButtonWidth,
    double ButtonHeight,
    double TitleBarHeight,
    double TitleBarButtonWidth);

public sealed record ThemeTokens(
    string Id,
    string Name,
    bool IsDark,
    ThemeColors Colors,
    ThemeTypography Typography,
    ThemeShape Shape,
    ThemeSpacing Spacing,
    ThemeHeader Header,
    string Density = "comfortable",
    string Backdrop = "none",
    bool Shadow = true,
    bool ShowHeaderBadge = true,
    string HeaderButtonStyle = "standard",
    string? BackgroundImage = null,
    string FontWeight = "normal");

public static class ThemeCatalog
{
    public static ThemeTypography DefaultTypography { get; } = new(
        FontFamily: "Segoe UI Variable Text, Segoe UI, Inter, sans-serif",
        ReceiverFontFamily: "Segoe UI",
        MonoFamily: "Consolas, monospace",
        BaseSize: 14,
        CaptionSize: 13,
        SmallCaptionSize: 11,
        HeadingSize: 18,
        ReceiverHeadingSize: 16,
        TitleSize: 28);

    public static ThemeShape DefaultShape { get; } = new(
        CardRadius: 12,
        ControlRadius: 8,
        ReceiverRadius: 6,
        BadgeRadius: 5,
        PillRadius: 16,
        BorderWidth: 1);

    public static ThemeSpacing DefaultSpacing { get; } = new(
        Unit: 8,
        PagePadding: 24,
        CardPadding: 16,
        SectionGap: 12);

    public static ThemeHeader DefaultHeader { get; } = new(
        Height: 34,
        ButtonWidth: 40,
        DesktopButtonWidth: 38,
        ButtonHeight: 32,
        TitleBarHeight: 40,
        TitleBarButtonWidth: 46);

    public static ThemeTokens DefaultDark { get; } = new(
        Id: "default-dark",
        Name: "Default Dark",
        IsDark: true,
        Colors: new ThemeColors(
            Background: "#16151E",
            Surface: "#252332",
            SurfaceAlt: "#323040",
            Border: "#484555",
            Selected: "#40345E",
            Text: "#FAF9FF",
            TextMuted: "#CBC9D7",
            Accent: "#CFBCFF",
            AccentFill: "#6443B0",
            AccentHover: "#523596",
            AccentText: "#FFFFFF",
            Success: "#81DBAF",
            Warning: "#FFCD80",
            Danger: "#FFA49C",
            DangerFill: "#B42318",
            CloseHover: "#C42B1C",
            HeaderBackground: "#252332",
            HeaderText: "#FAF9FF",
            VideoBackground: "#000000",
            OverlayBackground: "#1C1A27",
            OverlayBorder: "#393647",
            OverlayText: "#FFFFFF",
            OverlayMuted: "#CBC9D7",
            OverlayHover: "#393647",
            Scrim: "#80000000"),
        Typography: DefaultTypography,
        Shape: DefaultShape,
        Spacing: DefaultSpacing,
        Header: DefaultHeader);

    public static ThemeTokens DefaultLight { get; } = new(
        Id: "default-light",
        Name: "Default Light",
        IsDark: false,
        Colors: new ThemeColors(
            Background: "#F7F7F8",
            Surface: "#FFFFFF",
            SurfaceAlt: "#F7F7F8",
            Border: "#E3E3E8",
            Selected: "#EFEBF8",
            Text: "#18181B",
            TextMuted: "#545462",
            Accent: "#5B3FA6",
            AccentFill: "#5B3FA6",
            AccentHover: "#493187",
            AccentText: "#FFFFFF",
            Success: "#206546",
            Warning: "#A66A00",
            Danger: "#B42318",
            DangerFill: "#B42318",
            CloseHover: "#C42B1C",
            HeaderBackground: "#FFFFFF",
            HeaderText: "#18181B",
            VideoBackground: "#000000",
            OverlayBackground: "#1C1A27",
            OverlayBorder: "#393647",
            OverlayText: "#FFFFFF",
            OverlayMuted: "#CBC9D7",
            OverlayHover: "#393647",
            Scrim: "#80000000"),
        Typography: DefaultTypography,
        Shape: DefaultShape,
        Spacing: DefaultSpacing,
        Header: DefaultHeader);

    public static ThemeTokens Resolve(ThemePreference preference, bool systemIsDark) =>
        preference switch
        {
            ThemePreference.Dark => DefaultDark,
            ThemePreference.Light => DefaultLight,
            _ => systemIsDark ? DefaultDark : DefaultLight
        };

    public static bool IsValidHexColor(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && hex.Trim() is var s &&
        (s.Length == 7 || s.Length == 9) && TryParseColor(s, out _, out _, out _, out _);

    public static bool TryParseColor(string? hex, out byte a, out byte r, out byte g, out byte b)
    {
        a = 255;
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex) || hex[0] != '#')
            return false;

        string digits = hex[1..];
        if (digits.Length == 6)
        {
            return byte.TryParse(digits.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && byte.TryParse(digits.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
                && byte.TryParse(digits.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
        }
        if (digits.Length == 8)
        {
            return byte.TryParse(digits.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a)
                && byte.TryParse(digits.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && byte.TryParse(digits.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
                && byte.TryParse(digits.AsSpan(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
        }
        return false;
    }

    public static double ContrastRatio(string foregroundHex, string backgroundHex)
    {
        if (!TryParseColor(foregroundHex, out _, out byte fr, out byte fg, out byte fb) ||
            !TryParseColor(backgroundHex, out _, out byte br, out byte bg, out byte bb))
            return 0;

        static double RelativeLuminance(byte r, byte g, byte b)
        {
            static double Linearize(byte c)
            {
                double s = c / 255.0;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
        }

        double l1 = RelativeLuminance(fr, fg, fb);
        double l2 = RelativeLuminance(br, bg, bb);
        if (l1 < l2) (l1, l2) = (l2, l1);
        return (l1 + 0.05) / (l2 + 0.05);
    }
}
