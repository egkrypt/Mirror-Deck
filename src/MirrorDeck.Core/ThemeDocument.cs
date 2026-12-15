using System.Text.Json;
using System.Text.Json.Serialization;

namespace MirrorDeck.Core;

public sealed record ThemeDocumentColors(
    string Background,
    string Surface,
    string SurfaceAlt,
    string Border,
    string Text,
    string TextMuted,
    string Accent,
    string AccentText,
    string Success,
    string Warning,
    string Danger,
    string HeaderBackground,
    string HeaderText,
    string VideoBackground,
    string? Selected = null,
    string? AccentFill = null,
    string? AccentHover = null,
    string? DangerFill = null,
    string? CloseHover = null,
    string? OverlayBackground = null,
    string? OverlayBorder = null,
    string? OverlayText = null,
    string? OverlayMuted = null,
    string? OverlayHover = null,
    string? Scrim = null);

public sealed record ThemeDocumentTypography(
    string FontFamily = "Segoe UI Variable Text, Segoe UI, Inter, sans-serif",
    string Fallback = "Segoe UI, sans-serif",
    double BaseSize = 14,
    string Weight = "normal");

public sealed record ThemeDocumentShape(
    double CornerRadius = 12,
    double BorderWidth = 1);

public sealed record ThemeDocumentEffects(
    bool Shadow = true,
    string Backdrop = "none");

public sealed record ThemeDocumentDeviceHeader(
    double Height = 34,
    bool ShowBadge = true,
    string ButtonStyle = "standard");

public sealed record ThemeDocument(
    int SchemaVersion,
    string Id,
    string Name,
    string Author,
    string Version,
    string Base,
    ThemeDocumentColors Colors,
    ThemeDocumentTypography Typography,
    ThemeDocumentShape Shape,
    string Density,
    ThemeDocumentEffects Effects,
    ThemeDocumentDeviceHeader DeviceHeader,
    string? BackgroundImage = null)
{
    public const int CurrentSchemaVersion = 1;
    public const long MaxBackgroundImageBytes = 4 * 1024 * 1024;

    private static readonly HashSet<string> ValidBases = ["dark", "light"];
    private static readonly HashSet<string> ValidWeights = ["normal", "medium", "semibold", "bold"];
    private static readonly HashSet<string> ValidDensities = ["compact", "comfortable", "spacious"];
    private static readonly HashSet<string> ValidBackdrops = ["none", "mica", "acrylic"];
    private static readonly HashSet<string> ValidButtonStyles = ["standard", "pill", "minimal"];
    private static readonly HashSet<string> ValidImageExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    public static (ThemeDocument? Document, IReadOnlyList<string> Errors) ParseAndValidate(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, ["root: theme JSON cannot be empty."]);

        try
        {
            var doc = JsonSerializer.Deserialize<ThemeDocument>(json, JsonOptions);
            if (doc == null)
                return (null, ["root: expected a JSON theme object."]);
            var errors = doc.Validate();
            return errors.Count == 0 ? (doc, errors) : (null, errors);
        }
        catch (JsonException ex)
        {
            return (null, [$"json: {ex.Message}"]);
        }
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (SchemaVersion != CurrentSchemaVersion)
            errors.Add($"schemaVersion: expected {CurrentSchemaVersion}, got {SchemaVersion}.");
        if (!CustomizationFiles.ValidId(Id))
            errors.Add("id: use 1–48 lowercase letters, digits, underscores or hyphens. Start with a letter or digit and avoid reserved filenames.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 64 || Name.Any(char.IsControl))
            errors.Add("name: required, 1-64 chars with no control characters.");
        if (string.IsNullOrWhiteSpace(Author) || Author.Length > 64 || Author.Any(char.IsControl))
            errors.Add("author: required, 1-64 chars with no control characters.");
        if (string.IsNullOrWhiteSpace(Version) || Version.Length > 32 || Version.Any(char.IsControl))
            errors.Add("version: required, 1-32 chars.");
        if (string.IsNullOrWhiteSpace(Base) || !ValidBases.Contains(Base.ToLowerInvariant()))
            errors.Add("base: must be 'dark' or 'light'.");

        if (Colors is null)
        {
            errors.Add("colors: required object is missing.");
        }
        else
        {
            CheckHex("colors.background", Colors.Background, true);
            CheckHex("colors.surface", Colors.Surface, true);
            CheckHex("colors.surfaceAlt", Colors.SurfaceAlt, true);
            CheckHex("colors.border", Colors.Border, true);
            CheckHex("colors.text", Colors.Text, true);
            CheckHex("colors.textMuted", Colors.TextMuted, true);
            CheckHex("colors.accent", Colors.Accent, true);
            CheckHex("colors.accentText", Colors.AccentText, true);
            CheckHex("colors.success", Colors.Success, true);
            CheckHex("colors.warning", Colors.Warning, true);
            CheckHex("colors.danger", Colors.Danger, true);
            CheckHex("colors.headerBackground", Colors.HeaderBackground, true);
            CheckHex("colors.headerText", Colors.HeaderText, true);
            CheckHex("colors.videoBackground", Colors.VideoBackground, true);
            CheckHex("colors.selected", Colors.Selected, false);
            CheckHex("colors.accentFill", Colors.AccentFill, false);
            CheckHex("colors.accentHover", Colors.AccentHover, false);
            CheckHex("colors.dangerFill", Colors.DangerFill, false);
            CheckHex("colors.closeHover", Colors.CloseHover, false);
            CheckHex("colors.overlayBackground", Colors.OverlayBackground, false);
            CheckHex("colors.overlayBorder", Colors.OverlayBorder, false);
            CheckHex("colors.overlayText", Colors.OverlayText, false);
            CheckHex("colors.overlayMuted", Colors.OverlayMuted, false);
            CheckHex("colors.overlayHover", Colors.OverlayHover, false);
            CheckHex("colors.scrim", Colors.Scrim, false);
        }

        if (Typography is null)
        {
            errors.Add("typography: required object is missing.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(Typography.FontFamily) || Typography.FontFamily.Length > 128 || Typography.FontFamily.Any(char.IsControl))
                errors.Add("typography.fontFamily: required, max 128 chars.");
            if (string.IsNullOrWhiteSpace(Typography.Fallback) || Typography.Fallback.Length > 128 || Typography.Fallback.Any(char.IsControl))
                errors.Add("typography.fallback: required, max 128 chars.");
            if (Typography.BaseSize is < 11 or > 20 || double.IsNaN(Typography.BaseSize))
                errors.Add("typography.baseSize: must be between 11 and 20.");
            if (string.IsNullOrWhiteSpace(Typography.Weight) || !ValidWeights.Contains(Typography.Weight.ToLowerInvariant()))
                errors.Add("typography.weight: must be normal, medium, semibold, or bold.");
        }

        if (Shape is null)
        {
            errors.Add("shape: required object is missing.");
        }
        else
        {
            if (Shape.CornerRadius is < 0 or > 24 || double.IsNaN(Shape.CornerRadius))
                errors.Add("shape.cornerRadius: must be between 0 and 24.");
            if (Shape.BorderWidth is < 0 or > 4 || double.IsNaN(Shape.BorderWidth))
                errors.Add("shape.borderWidth: must be between 0 and 4.");
        }

        if (string.IsNullOrWhiteSpace(Density) || !ValidDensities.Contains(Density.ToLowerInvariant()))
            errors.Add("density: must be compact, comfortable, or spacious.");

        if (Effects is null)
            errors.Add("effects: required object is missing.");
        else if (string.IsNullOrWhiteSpace(Effects.Backdrop) || !ValidBackdrops.Contains(Effects.Backdrop.ToLowerInvariant()))
            errors.Add("effects.backdrop: must be none, mica, or acrylic.");

        if (DeviceHeader is null)
        {
            errors.Add("deviceHeader: required object is missing.");
        }
        else
        {
            if (DeviceHeader.Height is < 26 or > 48 || double.IsNaN(DeviceHeader.Height))
                errors.Add("deviceHeader.height: must be between 26 and 48.");
            if (string.IsNullOrWhiteSpace(DeviceHeader.ButtonStyle) || !ValidButtonStyles.Contains(DeviceHeader.ButtonStyle.ToLowerInvariant()))
                errors.Add("deviceHeader.buttonStyle: must be standard, pill, or minimal.");
        }

        if (!string.IsNullOrEmpty(BackgroundImage))
        {
            if (ValidateBackgroundImagePath(BackgroundImage) is { } bgErr)
                errors.Add($"backgroundImage: {bgErr}");
        }

        return errors;

        void CheckHex(string field, string? value, bool required)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (required) errors.Add($"{field}: required #RRGGBB or #AARRGGBB color.");
                return;
            }
            if (!ThemeCatalog.IsValidHexColor(value))
                errors.Add($"{field}: must be #RRGGBB or #AARRGGBB hex color.");
        }
    }

    public static string? ValidateBackgroundImagePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string trimmed = path.Trim();
        if (trimmed.Any(char.IsControl) || trimmed.Length > 260)
            return "invalid path length or control character.";
        if (trimmed.Contains("://", StringComparison.Ordinal) || trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return "remote or data URLs are not allowed; use a local file path.";
        // Check syntax before any filesystem call. Windows also accepts forward
        // slashes in UNC and device paths. A drive letter is the only valid colon.
        string normalized = trimmed.Replace('\\', '/');
        if (normalized.StartsWith("//", StringComparison.Ordinal) ||
            normalized.Contains(':') && !(normalized.Length > 3 && char.IsAsciiLetter(normalized[0]) &&
                normalized[1] == ':' && normalized[2] == '/' && !normalized.AsSpan(2).Contains(':')))
            return "use a local image, without a network share, device path or URI.";
        if (trimmed.Contains("..", StringComparison.Ordinal))
            return "relative parent traversal '..' is not allowed.";
        string ext = Path.GetExtension(trimmed).ToLowerInvariant();
        if (!ValidImageExtensions.Contains(ext))
            return "only local .png, .jpg, .jpeg, or .webp images are supported.";
        return null;
    }

    public static bool ValidateBackgroundImageFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || ValidateBackgroundImagePath(path) != null)
            return false;
        try
        {
            string full = Path.GetFullPath(path.Trim());
            if (OperatingSystem.IsWindows())
            {
                string? root = Path.GetPathRoot(full);
                if (root == null || root.StartsWith('\\') ||
                    new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
                    return false;
            }
            // Walk from the root so a linked parent is rejected before reading its children.
            var info = new FileInfo(full);
            var directories = new Stack<DirectoryInfo>();
            for (var parent = info.Directory; parent != null; parent = parent.Parent)
                directories.Push(parent);
            foreach (var dir in directories)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0 &&
                info.Length is > 0 and <= MaxBackgroundImageBytes;
        }
        catch
        {
            return false;
        }
    }

    public ThemeTokens ToThemeTokens()
    {
        bool isDark = !string.Equals(Base, "light", StringComparison.OrdinalIgnoreCase);
        var fallback = isDark ? ThemeCatalog.DefaultDark : ThemeCatalog.DefaultLight;

        double baseSize = Math.Clamp(Typography.BaseSize, 11, 20);
        string fontList = string.Equals(Typography.FontFamily, Typography.Fallback, StringComparison.OrdinalIgnoreCase)
            ? Typography.FontFamily
            : $"{Typography.FontFamily}, {Typography.Fallback}";

        var colors = new ThemeColors(
            Background: Colors.Background,
            Surface: Colors.Surface,
            SurfaceAlt: Colors.SurfaceAlt,
            Border: Colors.Border,
            Selected: Colors.Selected ?? Colors.SurfaceAlt,
            Text: Colors.Text,
            TextMuted: Colors.TextMuted,
            Accent: Colors.Accent,
            AccentFill: Colors.AccentFill ?? Colors.Accent,
            AccentHover: Colors.AccentHover ?? Colors.AccentFill ?? Colors.Accent,
            AccentText: Colors.AccentText,
            Success: Colors.Success,
            Warning: Colors.Warning,
            Danger: Colors.Danger,
            DangerFill: Colors.DangerFill ?? Colors.Danger,
            CloseHover: Colors.CloseHover ?? Colors.DangerFill ?? Colors.Danger,
            HeaderBackground: Colors.HeaderBackground,
            HeaderText: Colors.HeaderText,
            VideoBackground: Colors.VideoBackground,
            OverlayBackground: Colors.OverlayBackground ?? Colors.Surface,
            OverlayBorder: Colors.OverlayBorder ?? Colors.Border,
            OverlayText: Colors.OverlayText ?? Colors.Text,
            OverlayMuted: Colors.OverlayMuted ?? Colors.TextMuted,
            OverlayHover: Colors.OverlayHover ?? Colors.SurfaceAlt,
            Scrim: Colors.Scrim ?? fallback.Colors.Scrim);

        var typo = new ThemeTypography(
            FontFamily: fontList,
            ReceiverFontFamily: Typography.FontFamily.Split(',')[0].Trim(),
            MonoFamily: fallback.Typography.MonoFamily,
            BaseSize: baseSize,
            CaptionSize: Math.Max(10, baseSize - 1),
            SmallCaptionSize: Math.Max(9, baseSize - 3),
            HeadingSize: Math.Round(baseSize + 4),
            ReceiverHeadingSize: Math.Round(baseSize + 2),
            TitleSize: Math.Round(baseSize * 2));

        double r = Math.Clamp(Shape.CornerRadius, 0, 24);
        var shape = new ThemeShape(
            CardRadius: r,
            ControlRadius: Math.Max(0, Math.Round(r * 0.67)),
            ReceiverRadius: Math.Max(0, Math.Round(r * 0.5)),
            BadgeRadius: Math.Max(0, Math.Round(r * 0.4)),
            PillRadius: Math.Max(0, Math.Round(r * 1.33)),
            BorderWidth: Math.Clamp(Shape.BorderWidth, 0, 4));

        var spacing = Density.ToLowerInvariant() switch
        {
            "compact" => new ThemeSpacing(6, 16, 12, 8),
            "spacious" => new ThemeSpacing(10, 30, 20, 16),
            _ => ThemeCatalog.DefaultSpacing
        };

        var header = ThemeCatalog.DefaultHeader with { Height = Math.Clamp(DeviceHeader.Height, 26, 48) };

        return new ThemeTokens(
            Id,
            Name,
            isDark,
            colors,
            typo,
            shape,
            spacing,
            header,
            Density.ToLowerInvariant(),
            Effects.Backdrop.ToLowerInvariant(),
            Effects.Shadow,
            DeviceHeader.ShowBadge,
            DeviceHeader.ButtonStyle.ToLowerInvariant(),
            string.IsNullOrWhiteSpace(BackgroundImage) ? null : BackgroundImage.Trim(),
            Typography.Weight.ToLowerInvariant());
    }

    public static ThemeDocument FromTokens(
        ThemeTokens tokens,
        string id,
        string name,
        string author = "Mirror Deck",
        string version = "1.0.0") =>
        new(
            CurrentSchemaVersion,
            id,
            name,
            author,
            version,
            tokens.IsDark ? "dark" : "light",
            new ThemeDocumentColors(
                tokens.Colors.Background,
                tokens.Colors.Surface,
                tokens.Colors.SurfaceAlt,
                tokens.Colors.Border,
                tokens.Colors.Text,
                tokens.Colors.TextMuted,
                tokens.Colors.Accent,
                tokens.Colors.AccentText,
                tokens.Colors.Success,
                tokens.Colors.Warning,
                tokens.Colors.Danger,
                tokens.Colors.HeaderBackground,
                tokens.Colors.HeaderText,
                tokens.Colors.VideoBackground,
                tokens.Colors.Selected,
                tokens.Colors.AccentFill,
                tokens.Colors.AccentHover,
                tokens.Colors.DangerFill,
                tokens.Colors.CloseHover,
                tokens.Colors.OverlayBackground,
                tokens.Colors.OverlayBorder,
                tokens.Colors.OverlayText,
                tokens.Colors.OverlayMuted,
                tokens.Colors.OverlayHover,
                tokens.Colors.Scrim),
            new ThemeDocumentTypography(
                tokens.Typography.ReceiverFontFamily,
                "Segoe UI, Inter, sans-serif",
                tokens.Typography.BaseSize,
                tokens.FontWeight),
            new ThemeDocumentShape(tokens.Shape.CardRadius, tokens.Shape.BorderWidth),
            tokens.Density,
            new ThemeDocumentEffects(tokens.Shadow, tokens.Backdrop),
            new ThemeDocumentDeviceHeader(tokens.Header.Height, tokens.ShowHeaderBadge, tokens.HeaderButtonStyle),
            tokens.BackgroundImage);
}
