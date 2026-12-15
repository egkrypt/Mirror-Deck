using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public static partial class CustomizePresets
{
    public static readonly IReadOnlyList<ThemeDocument> BuiltInThemes =
    [
        ThemeDocument.FromTokens(ThemeCatalog.DefaultDark, "default", "Default", "Mirror Deck", "1.2.0"),
        ThemeDocument.FromTokens(ThemeCatalog.DefaultLight, "light", "Light", "Mirror Deck", "1.2.0"),
        new(
            ThemeDocument.CurrentSchemaVersion,
            "oled-black",
            "OLED Black",
            "Mirror Deck",
            "1.2.0",
            "dark",
            new ThemeDocumentColors(
                Background: "#000000",
                Surface: "#0D0D12",
                SurfaceAlt: "#181822",
                Border: "#2E2E3E",
                Text: "#F8FAFC",
                TextMuted: "#B4B8C5",
                Accent: "#C4B5FD",
                AccentText: "#FFFFFF",
                Success: "#81DBAF",
                Warning: "#FFCD80",
                Danger: "#FFA49C",
                HeaderBackground: "#0D0D12",
                HeaderText: "#F8FAFC",
                VideoBackground: "#000000",
                Selected: "#2A1F47",
                AccentFill: "#6D28D9",
                AccentHover: "#5B21B6",
                DangerFill: "#B42318",
                CloseHover: "#C42B1C"),
            new ThemeDocumentTypography(),
            new ThemeDocumentShape(12, 1),
            "comfortable",
            new ThemeDocumentEffects(true, "none"),
            new ThemeDocumentDeviceHeader(34, true, "standard")),
        new(
            ThemeDocument.CurrentSchemaVersion,
            "high-contrast",
            "High Contrast",
            "Mirror Deck",
            "1.2.0",
            "dark",
            new ThemeDocumentColors(
                Background: "#000000",
                Surface: "#0F0F0F",
                SurfaceAlt: "#1C1C1C",
                Border: "#FFFFFF",
                Text: "#FFFFFF",
                TextMuted: "#E5E5E5",
                Accent: "#FFD84D",
                AccentText: "#000000",
                Success: "#4ADE80",
                Warning: "#FDE047",
                Danger: "#FF8A8A",
                HeaderBackground: "#000000",
                HeaderText: "#FFFFFF",
                VideoBackground: "#000000",
                Selected: "#292308",
                AccentFill: "#FFD84D",
                AccentHover: "#FFE47A",
                DangerFill: "#E03131",
                CloseHover: "#E03131"),
            new ThemeDocumentTypography("Segoe UI Variable Text, Segoe UI, Inter, sans-serif", "Segoe UI, sans-serif", 15, "semibold"),
            new ThemeDocumentShape(8, 2),
            "comfortable",
            new ThemeDocumentEffects(false, "none"),
            new ThemeDocumentDeviceHeader(36, true, "standard")),
        new(
            ThemeDocument.CurrentSchemaVersion,
            "midnight-blue",
            "Midnight Blue",
            "Mirror Deck",
            "1.2.0",
            "dark",
            new ThemeDocumentColors(
                Background: "#0B1220",
                Surface: "#131E33",
                SurfaceAlt: "#1C2A45",
                Border: "#2D4063",
                Text: "#F1F5F9",
                TextMuted: "#B6C4DA",
                Accent: "#93C5FD",
                AccentText: "#FFFFFF",
                Success: "#6EE7B7",
                Warning: "#FCD34D",
                Danger: "#FDA4AF",
                HeaderBackground: "#131E33",
                HeaderText: "#F1F5F9",
                VideoBackground: "#000000",
                Selected: "#1E3A5F",
                AccentFill: "#2563EB",
                AccentHover: "#1D4ED8",
                DangerFill: "#B91C1C",
                CloseHover: "#DC2626"),
            new ThemeDocumentTypography(),
            new ThemeDocumentShape(12, 1),
            "comfortable",
            new ThemeDocumentEffects(true, "none"),
            new ThemeDocumentDeviceHeader(34, true, "standard"))
    ];

    public static readonly IReadOnlyList<LayoutDocument> BuiltInLayouts =
    [
        new(
            LayoutDocument.CurrentSchemaVersion,
            "default",
            "Default",
            "Mirror Deck",
            "1.2.0",
            new LayoutSidebar("left", 208),
            "cards",
            [new("receivers", true), new("devices", true), new("quickActions", true), new("recentDevices", true)],
            "bottom",
            "standard",
            "auto"),
        new(
            LayoutDocument.CurrentSchemaVersion,
            "compact",
            "Compact",
            "Mirror Deck",
            "1.2.0",
            new LayoutSidebar("left", 176),
            "list",
            [new("receivers", true), new("devices", true), new("recentDevices", true), new("quickActions", true)],
            "bottom",
            "compact",
            "2x2"),
        new(
            LayoutDocument.CurrentSchemaVersion,
            "streamer",
            "Streamer",
            "Mirror Deck",
            "1.2.0",
            new LayoutSidebar("right", 192),
            "cards",
            [new("quickActions", true), new("receivers", true), new("devices", true), new("recentDevices", true)],
            "floating",
            "compact",
            "focusStrip"),
        new(
            LayoutDocument.CurrentSchemaVersion,
            "presenter",
            "Presenter",
            "Mirror Deck",
            "1.2.0",
            new LayoutSidebar("hidden", 180),
            "cards",
            [new("devices", true), new("receivers", true), new("recentDevices", true), new("quickActions", false)],
            "hidden",
            "compact",
            "1x2"),
        new(
            LayoutDocument.CurrentSchemaVersion,
            "multi-device-grid",
            "Multi-device Grid",
            "Mirror Deck",
            "1.2.0",
            new LayoutSidebar("left", 188),
            "grid",
            [new("devices", true), new("receivers", true), new("quickActions", true), new("recentDevices", true)],
            "top",
            "standard",
            "2x2")
    ];

    private static readonly HashSet<string> BuiltInThemeIds = BuiltInThemes.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> BuiltInLayoutIds = BuiltInLayouts.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool IsBuiltInThemeId(string? id) => !string.IsNullOrWhiteSpace(id) && BuiltInThemeIds.Contains(id.Trim());
    public static bool IsBuiltInLayoutId(string? id) => !string.IsNullOrWhiteSpace(id) && BuiltInLayoutIds.Contains(id.Trim());

    public static string MakeUniqueId(string rawName, ISet<string> taken)
    {
        string slug = NonSlugRegex().Replace(rawName.ToLowerInvariant().Replace(' ', '-'), "").Trim('-', '_');
        if (string.IsNullOrEmpty(slug) || !char.IsLetterOrDigit(slug[0]))
            slug = "custom-" + slug.TrimStart('-', '_');
        if (slug.Length > 40) slug = slug[..40];
        if (!CustomizationFiles.ValidId(slug)) slug = "custom-" + slug;
        string candidate = slug;
        int i = 2;
        while (taken.Contains(candidate))
            candidate = $"{slug}-{i++}";
        return candidate;
    }

    public static ThemeDocument DuplicateTheme(ThemeDocument source, string newId, string newName) =>
        source with
        {
            Id = newId,
            Name = newName,
            Author = "Custom",
            Colors = source.Colors with { },
            Typography = source.Typography with { },
            Shape = source.Shape with { },
            Effects = source.Effects with { },
            DeviceHeader = source.DeviceHeader with { }
        };

    public static LayoutDocument DuplicateLayout(LayoutDocument source, string newId, string newName) =>
        source with
        {
            Id = newId,
            Name = newName,
            Author = "Custom",
            Sidebar = source.Sidebar with { },
            Sections = source.Sections.Select(s => s with { }).ToList()
        };

    public static IReadOnlyList<string> ComputeContrastWarnings(ThemeDocument doc)
    {
        var warnings = new List<string>();
        var c = doc.Colors;

        void CheckPair(string label, string fg, string bg, double minRatio)
        {
            double ratio = ThemeCatalog.ContrastRatio(fg, bg);
            if (ratio > 0 && ratio < minRatio)
                warnings.Add($"{label}: contrast ratio is {ratio:F1}:1 (recommended >= {minRatio:F1}:1).");
        }

        CheckPair("Text on Background", c.Text, c.Background, 4.5);
        CheckPair("Text on Surface", c.Text, c.Surface, 4.5);
        CheckPair("Muted text on Surface", c.TextMuted, c.Surface, 4.5);
        CheckPair("Accent button text", c.AccentText, c.AccentFill ?? c.Accent, 4.5);
        CheckPair("Device header text", c.HeaderText, c.HeaderBackground, 4.5);
        return warnings;
    }

    [GeneratedRegex("[^a-z0-9_-]")]
    private static partial Regex NonSlugRegex();
}
