using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed record KeyMapBinding(
    string Key,
    double X,
    double Y,
    string Label = "");

public sealed record KeyMappingProfile(
    int SchemaVersion,
    string Id,
    string Name,
    string AppPackage,
    List<KeyMapBinding> Bindings)
{
    public const int CurrentSchemaVersion = 1;
    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9_-]{0,47}$", RegexOptions.Compiled);
    private static readonly Regex PackagePattern = new("^[A-Za-z0-9._-]{1,128}$", RegexOptions.Compiled);

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    public static (KeyMappingProfile? Profile, IReadOnlyList<string> Errors) ParseAndValidate(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, ["root: keymap JSON cannot be empty."]);
        try
        {
            var doc = JsonSerializer.Deserialize<KeyMappingProfile>(json, JsonOptions);
            if (doc == null)
                return (null, ["root: expected a JSON keymap object."]);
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
            errors.Add("name: required, 1-64 non-control characters.");
        if (!string.IsNullOrEmpty(AppPackage) && !PackagePattern.IsMatch(AppPackage))
            errors.Add("appPackage: must be empty or a valid Android package identifier.");

        if (Bindings == null)
        {
            errors.Add("bindings: required list is missing.");
        }
        else
        {
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Bindings.Count; i++)
            {
                var b = Bindings[i];
                if (b == null) { errors.Add($"bindings[{i}]: null binding."); continue; }
                string? norm = KeyChord.NormalizeKey(b.Key);
                if (norm == null)
                    errors.Add($"bindings[{i}].key: unsupported key '{b.Key}'.");
                else if (!seenKeys.Add(norm))
                    errors.Add($"bindings[{i}].key: duplicate key '{norm}'.");

                if (double.IsNaN(b.X) || double.IsNaN(b.Y) || b.X is < 0 or > 1 || b.Y is < 0 or > 1)
                    errors.Add($"bindings[{i}]: coordinates must be normalized in [0, 1].");
                if ((b.Label?.Length ?? 0) > 32 || (b.Label?.Any(char.IsControl) ?? false))
                    errors.Add($"bindings[{i}].label: max 32 non-control chars.");
            }
        }
        return errors;
    }
}

public static class KeyMappingMath
{
    public static (int X, int Y) ResolveTapPixels(KeyMapBinding binding, int deviceWidth, int deviceHeight)
    {
        int w = Math.Max(1, deviceWidth);
        int h = Math.Max(1, deviceHeight);
        int px = (int)Math.Round(Math.Clamp(binding.X, 0.0, 1.0) * (w - 1));
        int py = (int)Math.Round(Math.Clamp(binding.Y, 0.0, 1.0) * (h - 1));
        return (Math.Clamp(px, 0, w - 1), Math.Clamp(py, 0, h - 1));
    }

    public static (int Width, int Height)? ParseWmSize(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        (int Width, int Height)? physical = null;
        foreach (string line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Regex.Match(line, @"(Override|Physical)\s+size:\s*(\d{3,4})x(\d{3,4})", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            if (!int.TryParse(m.Groups[2].Value, out int w) || !int.TryParse(m.Groups[3].Value, out int h)) continue;
            if (w < 100 || h < 100) continue;
            if (string.Equals(m.Groups[1].Value, "Override", StringComparison.OrdinalIgnoreCase))
                return (w, h);
            physical = (w, h);
        }
        return physical;
    }
}

public sealed class KeyMappingStore
{
    public string KeyMapsDirectory { get; }

    public KeyMappingStore(string dataDir)
    {
        KeyMapsDirectory = Path.Combine(dataDir, "keymaps");
    }

    public IReadOnlyList<KeyMappingProfile> LoadAll()
    {
        if (!Directory.Exists(KeyMapsDirectory)) return [];
        var list = new List<KeyMappingProfile>();
        foreach (string file in Directory.GetFiles(KeyMapsDirectory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var (profile, errs) = KeyMappingProfile.ParseAndValidate(File.ReadAllText(file));
                if (profile != null && errs.Count == 0)
                    list.Add(profile);
            }
            catch { }
        }
        return list;
    }

    public KeyMappingProfile? TryLoad(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> Save(KeyMappingProfile profile)
    {
        var errors = profile.Validate();
        if (errors.Count > 0) return errors;
        Directory.CreateDirectory(KeyMapsDirectory);
        string path = Path.Combine(KeyMapsDirectory, profile.Id + ".json");
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, profile.Serialize());
        File.Move(tmp, path, true);
        return [];
    }

    public bool Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        string path = Path.Combine(KeyMapsDirectory, id + ".json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }
}
