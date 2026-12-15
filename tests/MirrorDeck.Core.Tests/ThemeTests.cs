using MirrorDeck.Core;

internal static class ThemeTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        Check(ThemeCatalog.Resolve(ThemePreference.Dark, false) == ThemeCatalog.DefaultDark, "Dark resolution");
        Check(ThemeCatalog.Resolve(ThemePreference.Light, true) == ThemeCatalog.DefaultLight, "Light resolution");
        Check(ThemeCatalog.Resolve(ThemePreference.System, true) == ThemeCatalog.DefaultDark, "System dark");
        Check(ThemeCatalog.Resolve(ThemePreference.System, false) == ThemeCatalog.DefaultLight, "System light");
        Check(ThemeCatalog.DefaultLight.Colors.Surface == "#FFFFFF", "Light sidebar surface preserved");
        Check(ThemeCatalog.DefaultDark.Colors.Surface == "#252332", "Dark surface preserved");

        foreach (var theme in new[] { ThemeCatalog.DefaultDark, ThemeCatalog.DefaultLight })
        {
            var c = theme.Colors;
            foreach (var hex in new[]
            {
                c.Background, c.Surface, c.SurfaceAlt, c.Border, c.Selected, c.Text, c.TextMuted,
                c.Accent, c.AccentFill, c.AccentHover, c.AccentText, c.Success, c.Warning, c.Danger,
                c.DangerFill, c.CloseHover, c.HeaderBackground, c.HeaderText, c.VideoBackground,
                c.OverlayBackground, c.OverlayBorder, c.OverlayText, c.OverlayMuted, c.OverlayHover, c.Scrim
            })
            {
                Check(ThemeCatalog.TryParseColor(hex, out _, out _, out _, out _), $"{theme.Id} invalid hex {hex}");
            }

            Check(ThemeCatalog.ContrastRatio(c.Text, c.Background) >= 4.5, $"{theme.Id} Text/Background contrast");
            Check(ThemeCatalog.ContrastRatio(c.Text, c.Surface) >= 4.5, $"{theme.Id} Text/Surface contrast");
            Check(ThemeCatalog.ContrastRatio(c.TextMuted, c.Surface) >= 4.5, $"{theme.Id} TextMuted/Surface contrast");
            Check(ThemeCatalog.ContrastRatio(c.AccentText, c.AccentFill) >= 4.5, $"{theme.Id} AccentText/AccentFill contrast");
            Check(ThemeCatalog.ContrastRatio(c.HeaderText, c.HeaderBackground) >= 4.5, $"{theme.Id} HeaderText/HeaderBg contrast");
            Check(ThemeCatalog.ContrastRatio(c.OverlayText, c.OverlayBackground) >= 4.5, $"{theme.Id} OverlayText/OverlayBg contrast");
        }

        Console.WriteLine("Theme token resolution and WCAG contrast checks passed.");
    }
}
