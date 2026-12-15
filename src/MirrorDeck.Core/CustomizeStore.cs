namespace MirrorDeck.Core;

public sealed record CustomizeDiagnostic(string Kind, string FileName, IReadOnlyList<string> Errors);

/// <summary>
/// Manages user themes and layouts under &lt;DataDir&gt;/themes and &lt;DataDir&gt;/layouts alongside read-only built-in presets.
/// </summary>
public sealed class CustomizeStore
{
    public const int MaxFileBytes = 256 * 1024;
    private readonly Lock gate = new();

    public string ThemesDirectory { get; }
    public string LayoutsDirectory { get; }

    public IReadOnlyList<CustomizeDiagnostic> LastDiagnostics { get; private set; } = [];

    public CustomizeStore(string dataDirectory)
    {
        ThemesDirectory = Path.Combine(dataDirectory, "themes");
        LayoutsDirectory = Path.Combine(dataDirectory, "layouts");
    }

    public IReadOnlyList<ThemeDocument> LoadAllThemes()
    {
        var diagnostics = new List<CustomizeDiagnostic>();
        var items = LoadThemesInternal(diagnostics);
        MergeDiagnostics("theme", diagnostics);
        return items;
    }

    public IReadOnlyList<LayoutDocument> LoadAllLayouts()
    {
        var diagnostics = new List<CustomizeDiagnostic>();
        var items = LoadLayoutsInternal(diagnostics);
        MergeDiagnostics("layout", diagnostics);
        return items;
    }

    public ThemeDocument ResolveActiveTheme(string? id)
    {
        var all = LoadAllThemes();
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = all.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return CustomizePresets.BuiltInThemes[0];
    }

    public LayoutDocument ResolveActiveLayout(string? id)
    {
        var all = LoadAllLayouts();
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = all.FirstOrDefault(l => string.Equals(l.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return CustomizePresets.BuiltInLayouts[0];
    }

    public (bool Ok, IReadOnlyList<string> Errors) SaveTheme(ThemeDocument doc)
    {
        if (CustomizePresets.IsBuiltInThemeId(doc.Id))
            return (false, [$"id: '{doc.Id}' is a read-only built-in preset. Duplicate it first."]);
        var errors = doc.Validate();
        if (errors.Count > 0) return (false, errors);

        lock (gate)
        {
            Directory.CreateDirectory(ThemesDirectory);
            string path = Path.Combine(ThemesDirectory, doc.Id + ".json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, doc.Serialize());
            File.Move(temp, path, overwrite: true);
        }
        return (true, []);
    }

    public (bool Ok, IReadOnlyList<string> Errors) SaveLayout(LayoutDocument doc)
    {
        if (CustomizePresets.IsBuiltInLayoutId(doc.Id))
            return (false, [$"id: '{doc.Id}' is a read-only built-in preset. Duplicate it first."]);
        var errors = doc.Validate();
        if (errors.Count > 0) return (false, errors);

        lock (gate)
        {
            Directory.CreateDirectory(LayoutsDirectory);
            string path = Path.Combine(LayoutsDirectory, doc.Id + ".json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, doc.Serialize());
            File.Move(temp, path, overwrite: true);
        }
        return (true, []);
    }

    public bool DeleteTheme(string id)
    {
        if (CustomizePresets.IsBuiltInThemeId(id)) return false;
        lock (gate)
        {
            if (!Directory.Exists(ThemesDirectory)) return false;
            foreach (var file in Directory.GetFiles(ThemesDirectory, "*.json"))
            {
                try
                {
                    var (doc, _) = ThemeDocument.ParseAndValidate(File.ReadAllText(file));
                    if (doc != null && string.Equals(doc.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                        return true;
                    }
                }
                catch { }
            }
            string direct = Path.Combine(ThemesDirectory, id + ".json");
            if (File.Exists(direct)) { File.Delete(direct); return true; }
            return false;
        }
    }

    public bool DeleteLayout(string id)
    {
        if (CustomizePresets.IsBuiltInLayoutId(id)) return false;
        lock (gate)
        {
            if (!Directory.Exists(LayoutsDirectory)) return false;
            foreach (var file in Directory.GetFiles(LayoutsDirectory, "*.json"))
            {
                try
                {
                    var (doc, _) = LayoutDocument.ParseAndValidate(File.ReadAllText(file));
                    if (doc != null && string.Equals(doc.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                        return true;
                    }
                }
                catch { }
            }
            string direct = Path.Combine(LayoutsDirectory, id + ".json");
            if (File.Exists(direct)) { File.Delete(direct); return true; }
            return false;
        }
    }

    public (ThemeDocument? Updated, IReadOnlyList<string> Errors) RenameTheme(string id, string newName)
    {
        if (CustomizePresets.IsBuiltInThemeId(id))
            return (null, ["Built-in themes cannot be renamed."]);
        var existing = LoadAllThemes().FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing == null) return (null, ["Theme not found."]);
        var renamed = existing with { Name = newName.Trim() };
        var (ok, errs) = SaveTheme(renamed);
        return ok ? (renamed, []) : (null, errs);
    }

    public (LayoutDocument? Updated, IReadOnlyList<string> Errors) RenameLayout(string id, string newName)
    {
        if (CustomizePresets.IsBuiltInLayoutId(id))
            return (null, ["Built-in layouts cannot be renamed."]);
        var existing = LoadAllLayouts().FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing == null) return (null, ["Layout not found."]);
        var renamed = existing with { Name = newName.Trim() };
        var (ok, errs) = SaveLayout(renamed);
        return ok ? (renamed, []) : (null, errs);
    }

    private List<ThemeDocument> LoadThemesInternal(List<CustomizeDiagnostic> diagnostics)
    {
        var list = CustomizePresets.BuiltInThemes.ToList();
        var seen = list.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(ThemesDirectory)) return list;

        foreach (var file in Directory.GetFiles(ThemesDirectory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length > MaxFileBytes)
                {
                    diagnostics.Add(new("theme", Path.GetFileName(file), [$"File exceeds {MaxFileBytes / 1024} KiB size limit."]));
                    continue;
                }
                var (doc, errs) = ThemeDocument.ParseAndValidate(File.ReadAllText(file));
                if (doc == null)
                {
                    diagnostics.Add(new("theme", Path.GetFileName(file), errs));
                    continue;
                }
                if (!seen.Add(doc.Id))
                {
                    diagnostics.Add(new("theme", Path.GetFileName(file), [$"Duplicate theme id '{doc.Id}' ignored."]));
                    continue;
                }
                list.Add(doc);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new("theme", Path.GetFileName(file), [$"Failed to read file: {ex.Message}"]));
            }
        }
        return list;
    }

    private List<LayoutDocument> LoadLayoutsInternal(List<CustomizeDiagnostic> diagnostics)
    {
        var list = CustomizePresets.BuiltInLayouts.ToList();
        var seen = list.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(LayoutsDirectory)) return list;

        foreach (var file in Directory.GetFiles(LayoutsDirectory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length > MaxFileBytes)
                {
                    diagnostics.Add(new("layout", Path.GetFileName(file), [$"File exceeds {MaxFileBytes / 1024} KiB size limit."]));
                    continue;
                }
                var (doc, errs) = LayoutDocument.ParseAndValidate(File.ReadAllText(file));
                if (doc == null)
                {
                    diagnostics.Add(new("layout", Path.GetFileName(file), errs));
                    continue;
                }
                if (!seen.Add(doc.Id))
                {
                    diagnostics.Add(new("layout", Path.GetFileName(file), [$"Duplicate layout id '{doc.Id}' ignored."]));
                    continue;
                }
                list.Add(doc);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new("layout", Path.GetFileName(file), [$"Failed to read file: {ex.Message}"]));
            }
        }
        return list;
    }

    private void MergeDiagnostics(string kind, List<CustomizeDiagnostic> fresh)
    {
        lock (gate)
        {
            LastDiagnostics = LastDiagnostics
                .Where(d => !string.Equals(d.Kind, kind, StringComparison.Ordinal))
                .Concat(fresh)
                .ToList();
        }
    }
}
