using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed record LayoutSidebar(
    string Position = "left",
    int Width = 208);

public sealed record LayoutSection(
    string Id,
    bool Visible = true);

public sealed record LayoutDocument(
    int SchemaVersion,
    string Id,
    string Name,
    string Author,
    string Version,
    LayoutSidebar Sidebar,
    string DeviceListStyle,
    List<LayoutSection> Sections,
    string ViewerToolbar,
    string DeviceHeaderStyle,
    string MultiDeviceGrid)
{
    public const int CurrentSchemaVersion = 1;

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9_-]{0,47}$", RegexOptions.Compiled);
    private static readonly HashSet<string> ValidSidebarPositions = ["left", "right", "hidden"];
    private static readonly HashSet<string> ValidDeviceListStyles = ["list", "cards", "grid"];
    private static readonly HashSet<string> ValidSectionIds = ["receivers", "devices", "quickActions", "recentDevices"];
    private static readonly HashSet<string> ValidToolbars = ["bottom", "top", "left", "right", "floating", "hidden"];
    private static readonly HashSet<string> ValidHeaderStyles = ["standard", "compact"];
    private static readonly HashSet<string> ValidGridPresets = ["auto", "1x2", "2x2", "focusStrip"];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    public static (LayoutDocument? Document, IReadOnlyList<string> Errors) ParseAndValidate(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, ["root: layout JSON cannot be empty."]);

        try
        {
            var doc = JsonSerializer.Deserialize<LayoutDocument>(json, JsonOptions);
            if (doc == null)
                return (null, ["root: expected a JSON layout object."]);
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
        if (string.IsNullOrWhiteSpace(Id) || !IdPattern.IsMatch(Id))
            errors.Add("id: must match ^[a-z0-9][a-z0-9_-]{0,47}$.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 64 || Name.Any(char.IsControl))
            errors.Add("name: required, 1-64 chars with no control characters.");
        if (string.IsNullOrWhiteSpace(Author) || Author.Length > 64 || Author.Any(char.IsControl))
            errors.Add("author: required, 1-64 chars with no control characters.");
        if (string.IsNullOrWhiteSpace(Version) || Version.Length > 32 || Version.Any(char.IsControl))
            errors.Add("version: required, 1-32 chars.");

        if (Sidebar is null)
        {
            errors.Add("sidebar: required object is missing.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(Sidebar.Position) || !ValidSidebarPositions.Contains(Sidebar.Position.ToLowerInvariant()))
                errors.Add("sidebar.position: must be left, right, or hidden.");
            if (Sidebar.Width is < 160 or > 320)
                errors.Add("sidebar.width: must be between 160 and 320.");
        }

        if (string.IsNullOrWhiteSpace(DeviceListStyle) || !ValidDeviceListStyles.Contains(DeviceListStyle.ToLowerInvariant()))
            errors.Add("deviceListStyle: must be list, cards, or grid.");

        if (Sections is null || Sections.Count == 0)
        {
            errors.Add("sections: required non-empty array.");
        }
        else
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Sections.Count; i++)
            {
                var sec = Sections[i];
                if (sec is null || string.IsNullOrWhiteSpace(sec.Id) || !ValidSectionIds.Contains(sec.Id))
                    errors.Add($"sections[{i}].id: must be receivers, devices, quickActions, or recentDevices.");
                else if (!seen.Add(sec.Id))
                    errors.Add($"sections[{i}].id: duplicate section '{sec.Id}'.");
            }
        }

        if (string.IsNullOrWhiteSpace(ViewerToolbar) || !ValidToolbars.Contains(ViewerToolbar.ToLowerInvariant()))
            errors.Add("viewerToolbar: must be bottom, top, left, right, floating, or hidden.");
        if (string.IsNullOrWhiteSpace(DeviceHeaderStyle) || !ValidHeaderStyles.Contains(DeviceHeaderStyle.ToLowerInvariant()))
            errors.Add("deviceHeaderStyle: must be standard or compact.");
        if (string.IsNullOrWhiteSpace(MultiDeviceGrid) || !ValidGridPresets.Contains(MultiDeviceGrid))
            errors.Add("multiDeviceGrid: must be auto, 1x2, 2x2, or focusStrip.");

        return errors;
    }

    public ToolbarPosition ToToolbarPosition() => ViewerToolbar.ToLowerInvariant() switch
    {
        "top" => ToolbarPosition.Top,
        "left" => ToolbarPosition.Left,
        "right" => ToolbarPosition.Right,
        "floating" => ToolbarPosition.Floating,
        "hidden" => ToolbarPosition.Hidden,
        _ => ToolbarPosition.Bottom
    };
}
