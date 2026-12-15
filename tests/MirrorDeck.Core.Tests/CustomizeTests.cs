using MirrorDeck.Core;

static class CustomizeTests
{
    public static void Run()
    {
        TestThemeDocumentValidationAndMapping();
        TestLayoutDocumentValidationAndMapping();
        TestBuiltInPresetsAndContrast();
        TestCustomizeStoreCrud();
        TestCustomizeImportExportHotReloadAndFallback();
        Console.WriteLine("Customize (C1+) tests passed.");
    }

    private static void TestThemeDocumentValidationAndMapping()
    {
        var doc = ThemeDocument.FromTokens(ThemeCatalog.DefaultDark, "slate-pro", "Slate Pro", "Tester", "1.0.0") with
        {
            Density = "compact",
            Effects = new ThemeDocumentEffects(true, "mica"),
            DeviceHeader = new ThemeDocumentDeviceHeader(30, false, "pill")
        };

        string json = doc.Serialize();
        var (parsed, errors) = ThemeDocument.ParseAndValidate(json);
        Check(parsed != null && errors.Count == 0);
        var tokens = parsed!.ToThemeTokens();
        Check(tokens.Id == "slate-pro" && tokens.IsDark && tokens.Density == "compact" &&
              tokens.Backdrop == "mica" && !tokens.ShowHeaderBadge && tokens.Header.Height == 30);

        // Field-specific error checks
        var badHex = parsed with { Colors = parsed.Colors with { Accent = "purple" } };
        var (_, hexErrs) = ThemeDocument.ParseAndValidate(badHex.Serialize());
        Check(hexErrs.Any(e => e.Contains("colors.accent", StringComparison.Ordinal)));

        var badVer = parsed with { SchemaVersion = 99 };
        var (_, verErrs) = ThemeDocument.ParseAndValidate(badVer.Serialize());
        Check(verErrs.Any(e => e.Contains("schemaVersion", StringComparison.Ordinal)));

        var remoteImg = parsed with { BackgroundImage = "https://example.com/bg.png" };
        var (_, urlErrs) = ThemeDocument.ParseAndValidate(remoteImg.Serialize());
        Check(urlErrs.Any(e => e.Contains("backgroundImage", StringComparison.Ordinal)));

        var traversalImg = parsed with { BackgroundImage = "..\\..\\secret.png" };
        var (_, travErrs) = ThemeDocument.ParseAndValidate(traversalImg.Serialize());
        Check(travErrs.Any(e => e.Contains("backgroundImage", StringComparison.Ordinal)));

        // Validate these strings without resolving or accessing any network location.
        foreach (string path in new[] { @"\\host\share\a.png", "//host/share/a.png", @"\/host\share\a.png",
            @"\\?\C:\image.png", "file:/tmp/image.png", "drive:relative.jpg", @"C:\test.png:extra.jpg" })
            Check(ThemeDocument.ValidateBackgroundImagePath(path) != null);
        Check(ThemeDocument.ValidateBackgroundImagePath(@"C:\Pictures\test.png") == null);
        Check(ThemeDocument.ValidateBackgroundImagePath("/home/user/test.jpg") == null);

        var badShape = parsed with { Shape = new ThemeDocumentShape(99, 1) };
        var (_, shapeErrs) = ThemeDocument.ParseAndValidate(badShape.Serialize());
        Check(shapeErrs.Any(e => e.Contains("shape.cornerRadius", StringComparison.Ordinal)));

        // BackgroundImage local file size check
        var tmp = Path.Combine(Path.GetTempPath(), $"md-bg-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(tmp, [137, 80, 78, 71, 13, 10, 26, 10]);
            Check(ThemeDocument.ValidateBackgroundImageFile(tmp));
            Check(!ThemeDocument.ValidateBackgroundImageFile(tmp + ".missing"));
            File.WriteAllBytes(tmp, new byte[ThemeDocument.MaxBackgroundImageBytes + 1]);
            Check(!ThemeDocument.ValidateBackgroundImageFile(tmp));
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    private static void TestLayoutDocumentValidationAndMapping()
    {
        var layout = new LayoutDocument(
            1,
            "streamer-dock",
            "Streamer Dock",
            "Tester",
            "1.0.0",
            new LayoutSidebar("right", 224),
            "grid",
            [
                new("quickActions", true),
                new("receivers", true),
                new("devices", true),
                new("recentDevices", false)
            ],
            "floating",
            "compact",
            "focusStrip");

        string json = layout.Serialize();
        var (parsed, errors) = LayoutDocument.ParseAndValidate(json);
        Check(parsed != null && errors.Count == 0);
        Check(parsed!.ToToolbarPosition() == ToolbarPosition.Floating);
        Check(parsed.Sidebar.Width == 224 && parsed.DeviceHeaderStyle == "compact");

        var badSidebar = parsed with { Sidebar = new LayoutSidebar("top", 99) };
        var (_, sbErrs) = LayoutDocument.ParseAndValidate(badSidebar.Serialize());
        Check(sbErrs.Any(e => e.Contains("sidebar.position", StringComparison.Ordinal)) &&
              sbErrs.Any(e => e.Contains("sidebar.width", StringComparison.Ordinal)));

        var dupSections = parsed with { Sections = [new("devices", true), new("devices", false)] };
        var (_, secErrs) = LayoutDocument.ParseAndValidate(dupSections.Serialize());
        Check(secErrs.Any(e => e.Contains("sections[1].id", StringComparison.Ordinal)));

        var badGrid = parsed with { MultiDeviceGrid = "3x3" };
        var (_, gridErrs) = LayoutDocument.ParseAndValidate(badGrid.Serialize());
        Check(gridErrs.Any(e => e.Contains("multiDeviceGrid", StringComparison.Ordinal)));
    }

    private static void TestBuiltInPresetsAndContrast()
    {
        Check(CustomizePresets.BuiltInThemes.Count == 5);
        Check(CustomizePresets.BuiltInLayouts.Count == 5);

        foreach (var theme in CustomizePresets.BuiltInThemes)
        {
            var (parsed, errors) = ThemeDocument.ParseAndValidate(theme.Serialize());
            Check(parsed != null && errors.Count == 0);
            Check(ThemeCatalog.ContrastRatio(theme.Colors.Text, theme.Colors.Background) >= 4.5);
            Check(ThemeCatalog.ContrastRatio(theme.Colors.Text, theme.Colors.Surface) >= 4.5);
            Check(CustomizePresets.ComputeContrastWarnings(theme).Count == 0);
        }

        var hc = CustomizePresets.BuiltInThemes.Single(t => t.Id == "high-contrast");
        Check(ThemeCatalog.ContrastRatio(hc.Colors.Text, hc.Colors.Background) >= 7.0);

        foreach (var layout in CustomizePresets.BuiltInLayouts)
        {
            var (parsed, errors) = LayoutDocument.ParseAndValidate(layout.Serialize());
            Check(parsed != null && errors.Count == 0);
        }

        var dupTheme = CustomizePresets.DuplicateTheme(hc, "high-contrast-copy", "My High Contrast");
        Check(dupTheme.Id == "high-contrast-copy" && !CustomizePresets.IsBuiltInThemeId(dupTheme.Id));
        var dupLayout = CustomizePresets.DuplicateLayout(CustomizePresets.BuiltInLayouts[0], "my-layout", "My Layout");
        Check(dupLayout.Id == "my-layout" && !CustomizePresets.IsBuiltInLayoutId(dupLayout.Id));

        // Low-contrast draft emits contrast warning
        var badContrast = dupTheme with { Colors = dupTheme.Colors with { Text = "#555555", Background = "#444444" } };
        Check(CustomizePresets.ComputeContrastWarnings(badContrast).Any(w => w.Contains("Text on Background")));
    }

    private static void TestCustomizeStoreCrud()
    {
        var dir = Directory.CreateTempSubdirectory("md-c4-");
        try
        {
            var store = new CustomizeStore(dir.FullName);
            Check(store.LoadAllThemes().Count == 5 && store.LoadAllLayouts().Count == 5);

            // Built-in presets are read-only
            var builtIn = CustomizePresets.BuiltInThemes[0];
            var (biOk, biErrs) = store.SaveTheme(builtIn);
            Check(!biOk && biErrs.Any(e => e.Contains("read-only")));
            Check(!store.DeleteTheme("default") && !store.DeleteLayout("default"));

            var maps = new KeyMappingStore(dir.FullName);
            Directory.CreateDirectory(maps.KeyMapsDirectory);
            Directory.CreateDirectory(store.ThemesDirectory);
            Directory.CreateDirectory(store.LayoutsDirectory);
            var untouched = Path.Combine(dir.FullName, "outside.json");
            File.WriteAllText(untouched, "{}");
            foreach (var id in new[] { "../outside", @"..\outside", "invalid\n", "aux", "com1" })
            {
                Check(!store.DeleteTheme(id) && !store.DeleteLayout(id) && !maps.Delete(id));
                Check(!store.SaveTheme(builtIn with { Id = id }).Ok);
                Check(!store.SaveLayout(CustomizePresets.BuiltInLayouts[0] with { Id = id }).Ok);
            }
            Check(File.ReadAllText(untouched) == "{}");
            Check(CustomizePresets.MakeUniqueId("aux", new HashSet<string>()) == "custom-aux");
            var blocked = new CustomizeStore(untouched);
            Check(!blocked.SaveTheme(builtIn with { Id = "blocked" }).Ok);
            Check(!blocked.SaveLayout(CustomizePresets.BuiltInLayouts[0] with { Id = "blocked" }).Ok);

            // Save, resolve, rename, and delete custom theme
            var customTheme = CustomizePresets.DuplicateTheme(builtIn, "night-purple", "Night Purple");
            var (tOk, _) = store.SaveTheme(customTheme);
            Check(tOk && store.LoadAllThemes().Count == 6);
            Check(store.ResolveActiveTheme("night-purple").Name == "Night Purple");
            var (renamedTheme, _) = store.RenameTheme("night-purple", "Night Purple V2");
            Check(renamedTheme?.Name == "Night Purple V2");
            Check(store.DeleteTheme("night-purple") && store.LoadAllThemes().Count == 5);

            // Save, resolve, rename, and delete custom layout
            var customLayout = CustomizePresets.DuplicateLayout(CustomizePresets.BuiltInLayouts[0], "wide-cast", "Wide Cast");
            var (lOk, _) = store.SaveLayout(customLayout);
            Check(lOk && store.LoadAllLayouts().Count == 6);
            Check(store.ResolveActiveLayout("wide-cast").Name == "Wide Cast");
            var (renamedLayout, _) = store.RenameLayout("wide-cast", "Wide Cast Pro");
            Check(renamedLayout?.Name == "Wide Cast Pro");
            Check(store.DeleteLayout("wide-cast") && store.LoadAllLayouts().Count == 5);
        }
        finally { dir.Delete(true); }
    }

    private static void TestCustomizeImportExportHotReloadAndFallback()
    {
        var dir = Directory.CreateTempSubdirectory("md-c5-");
        try
        {
            var store = new CustomizeStore(dir.FullName);
            Directory.CreateDirectory(store.ThemesDirectory);
            Directory.CreateDirectory(store.LayoutsDirectory);

            // Broken theme JSON -> falls back to Default and records exact filename + field error
            File.WriteAllText(Path.Combine(store.ThemesDirectory, "broken.json"), """{"schemaVersion":1,"id":"broken","name":"Broken","author":"X","version":"1","base":"neon"}""");
            var resolved = store.ResolveActiveTheme("broken", out bool fellBack);
            Check(resolved.Id == "default" && fellBack);
            Check(store.LastDiagnostics.Any(d => d.Kind == "theme" && d.FileName == "broken.json" &&
                d.Errors.Any(e => e.Contains("base", StringComparison.OrdinalIgnoreCase))));

            // Oversized file > 256 KiB rejected gracefully
            File.WriteAllText(Path.Combine(store.LayoutsDirectory, "huge.json"), new string(' ', 300 * 1024));
            var resolvedLayout = store.ResolveActiveLayout("huge", out bool layoutFallback);
            Check(resolvedLayout.Id == "default" && layoutFallback);
            Check(store.LastDiagnostics.Any(d => d.Kind == "layout" && d.FileName == "huge.json" &&
                d.Errors.Any(e => e.Contains("size limit", StringComparison.OrdinalIgnoreCase))));

            // Export built-in & re-import (auto-assigned unique non-built-in ID)
            var exportPath = Path.Combine(dir.FullName, "exported-oled.json");
            var (exOk, _) = store.ExportThemeFile("oled-black", exportPath);
            Check(exOk && File.Exists(exportPath));
            var (impTheme, impErrs) = store.ImportThemeFile(exportPath);
            Check(impTheme != null && impErrs.Count == 0 && !CustomizePresets.IsBuiltInThemeId(impTheme!.Id));

            // Import with remote URL rejected
            var evilPath = Path.Combine(dir.FullName, "remote.json");
            var evil = CustomizePresets.BuiltInThemes[0] with { Id = "evil-remote", BackgroundImage = "https://evil.example/bg.png" };
            File.WriteAllText(evilPath, evil.Serialize());
            var (evilImp, evilErrs) = store.ImportThemeFile(evilPath);
            Check(evilImp == null && evilErrs.Any(e => e.Contains("backgroundImage", StringComparison.Ordinal)));

            // FileSystemWatcher hot-reload triggers callback on new JSON file
            using var signal = new ManualResetEventSlim(false);
            using var watcher = store.StartWatching(signal.Set, debounceMs: 80);
            var hotLayout = CustomizePresets.DuplicateLayout(CustomizePresets.BuiltInLayouts[1], "hot-layout", "Hot Layout");
            File.WriteAllText(Path.Combine(store.LayoutsDirectory, "hot-layout.json"), hotLayout.Serialize());
            Check(signal.Wait(TimeSpan.FromSeconds(3)));
            Check(store.LoadAllLayouts().Any(l => l.Id == "hot-layout"));
        }
        finally { dir.Delete(true); }
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Customize test assertion failed");
    }
}
