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

    public ThemeDocument ResolveActiveTheme(string? id) => ResolveActiveTheme(id, out _);

    public ThemeDocument ResolveActiveTheme(string? id, out bool fellBackToDefault)
    {
        var all = LoadAllThemes();
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = all.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                fellBackToDefault = false;
                return match;
            }
            fellBackToDefault = !string.Equals(id.Trim(), "default", StringComparison.OrdinalIgnoreCase);
            return CustomizePresets.BuiltInThemes[0];
        }
        fellBackToDefault = false;
        return CustomizePresets.BuiltInThemes[0];
    }

    public LayoutDocument ResolveActiveLayout(string? id) => ResolveActiveLayout(id, out _);

    public LayoutDocument ResolveActiveLayout(string? id, out bool fellBackToDefault)
    {
        var all = LoadAllLayouts();
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = all.FirstOrDefault(l => string.Equals(l.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                fellBackToDefault = false;
                return match;
            }
            fellBackToDefault = !string.Equals(id.Trim(), "default", StringComparison.OrdinalIgnoreCase);
            return CustomizePresets.BuiltInLayouts[0];
        }
        fellBackToDefault = false;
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

    public (ThemeDocument? Imported, IReadOnlyList<string> Errors) ImportThemeFile(string sourcePath)
    {
        try
        {
            var info = new FileInfo(sourcePath);
            if (!info.Exists) return (null, ["File does not exist."]);
            if (info.Length > MaxFileBytes) return (null, [$"File exceeds {MaxFileBytes / 1024} KiB size limit."]);

            var (doc, errs) = ThemeDocument.ParseAndValidate(File.ReadAllText(sourcePath));
            if (doc == null) return (null, errs);

            var taken = LoadAllThemes().Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string id = CustomizePresets.IsBuiltInThemeId(doc.Id) || taken.Contains(doc.Id)
                ? CustomizePresets.MakeUniqueId(doc.Id, taken)
                : doc.Id;
            var candidate = id == doc.Id ? doc : doc with { Id = id };
            var (ok, saveErrs) = SaveTheme(candidate);
            return ok ? (candidate, []) : (null, saveErrs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, [$"Failed to read theme file: {ex.Message}"]);
        }
    }

    public (LayoutDocument? Imported, IReadOnlyList<string> Errors) ImportLayoutFile(string sourcePath)
    {
        try
        {
            var info = new FileInfo(sourcePath);
            if (!info.Exists) return (null, ["File does not exist."]);
            if (info.Length > MaxFileBytes) return (null, [$"File exceeds {MaxFileBytes / 1024} KiB size limit."]);

            var (doc, errs) = LayoutDocument.ParseAndValidate(File.ReadAllText(sourcePath));
            if (doc == null) return (null, errs);

            var taken = LoadAllLayouts().Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string id = CustomizePresets.IsBuiltInLayoutId(doc.Id) || taken.Contains(doc.Id)
                ? CustomizePresets.MakeUniqueId(doc.Id, taken)
                : doc.Id;
            var candidate = id == doc.Id ? doc : doc with { Id = id };
            var (ok, saveErrs) = SaveLayout(candidate);
            return ok ? (candidate, []) : (null, saveErrs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, [$"Failed to read layout file: {ex.Message}"]);
        }
    }

    public (bool Ok, string? Error) ExportThemeFile(string id, string destPath)
    {
        var theme = LoadAllThemes().FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        if (theme == null) return (false, "Theme not found.");
        try
        {
            string? dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(destPath, theme.Serialize());
            return (true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, ex.Message);
        }
    }

    public (bool Ok, string? Error) ExportLayoutFile(string id, string destPath)
    {
        var layout = LoadAllLayouts().FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
        if (layout == null) return (false, "Layout not found.");
        try
        {
            string? dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(destPath, layout.Serialize());
            return (true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, ex.Message);
        }
    }

    public IDisposable StartWatching(Action onFilesChanged, int debounceMs = 200)
    {
        Directory.CreateDirectory(ThemesDirectory);
        Directory.CreateDirectory(LayoutsDirectory);
        return new DebouncedWatcher([ThemesDirectory, LayoutsDirectory], onFilesChanged, Math.Max(50, debounceMs));
    }

    private sealed class DebouncedWatcher : IDisposable
    {
        private readonly List<FileSystemWatcher> watchers = [];
        private readonly Timer timer;
        private readonly Action callback;
        private readonly int delayMs;
        private int disposed;

        public DebouncedWatcher(IEnumerable<string> folders, Action callback, int delayMs)
        {
            this.callback = callback;
            this.delayMs = delayMs;
            timer = new Timer(_ =>
            {
                if (Volatile.Read(ref disposed) == 0)
                    callback();
            }, null, Timeout.Infinite, Timeout.Infinite);

            foreach (var folder in folders)
            {
                var w = new FileSystemWatcher(folder, "*.json")
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                w.Changed += OnFsEvent;
                w.Created += OnFsEvent;
                w.Deleted += OnFsEvent;
                w.Renamed += (_, _) => Bump();
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e) => Bump();

        private void Bump()
        {
            if (Volatile.Read(ref disposed) != 0) return;
            try { timer.Change(delayMs, Timeout.Infinite); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            foreach (var w in watchers)
            {
                w.EnableRaisingEvents = false;
                w.Dispose();
            }
            timer.Dispose();
        }
    }
}
