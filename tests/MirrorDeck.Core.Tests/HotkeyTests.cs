using MirrorDeck.Core;

internal static class HotkeyTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // 1. Default bindings & formatting
        var reg = new HotkeyRegistry();
        Check(reg.Format(HotkeyAction.ToggleFullscreen) == "F11", "Default fullscreen");
        Check(reg.Format(HotkeyAction.ZoomIn) == "Ctrl++", "Default zoom in");
        Check(reg.Format(HotkeyAction.ZoomOut) == "Ctrl+-", "Default zoom out");
        Check(reg.Format(HotkeyAction.ZoomReset) == "Ctrl+0", "Default zoom reset");
        Check(reg.Format(HotkeyAction.ToggleHeader) == "H", "Default header");

        // 2. Parsing aliases
        Check(KeyChord.TryParse("Ctrl++", out var plus) && plus == new KeyChord("Plus", Ctrl: true), "Parse Ctrl++");
        Check(KeyChord.TryParse("Ctrl+OemPlus", out var oemPlus) && oemPlus == plus, "Parse OemPlus");
        Check(KeyChord.TryParse("Ctrl+Add", out var add) && add == plus, "Parse Add");
        Check(KeyChord.TryParse("Ctrl+NumPad0", out var np0) && np0 == new KeyChord("0", Ctrl: true), "Parse NumPad0");
        Check(!KeyChord.TryParse("Alt+F4", out _), "Reserved Alt+F4 rejected");
        Check(!KeyChord.TryParse("Ctrl+Alt+Delete", out _), "Reserved Ctrl+Alt+Delete rejected");
        Check(!KeyChord.TryParse("Ctrl", out _), "Modifier-only rejected");

        // 3. Conflict detection & rebinding
        var conflict = reg.TryRebind(HotkeyAction.TogglePin, new KeyChord("W", Ctrl: true));
        Check(!conflict.Succeeded && conflict.ConflictAction == HotkeyAction.CloseViewer, "Conflict detected");
        Check(reg.Format(HotkeyAction.TogglePin) == "Ctrl+T", "Conflict left binding untouched");

        var rebound = reg.TryRebind(HotkeyAction.TogglePin, new KeyChord("P", Ctrl: true));
        Check(rebound.Succeeded && reg.Format(HotkeyAction.TogglePin) == "Ctrl+P", "Rebind succeeded");
        Check(reg.Match(new KeyChord("P", Ctrl: true)) == HotkeyAction.TogglePin, "New chord matches");
        Check(reg.Match(new KeyChord("T", Ctrl: true)) == null, "Old chord unmatched");

        // 4. Control-mode guard & fullscreen Esc
        Check(reg.Match(new KeyChord("H"), isFullscreen: false, controllingDevice: false) == HotkeyAction.ToggleHeader,
            "Header key works when view-only");
        Check(reg.Match(new KeyChord("H"), isFullscreen: false, controllingDevice: true) == null,
            "Unmodified printable key suppressed in control mode");
        Check(reg.Match(new KeyChord("H", Shift: true), isFullscreen: false, controllingDevice: true) == null,
            "Shift+printable suppressed in control mode");
        Check(reg.Match(new KeyChord("W", Ctrl: true), isFullscreen: false, controllingDevice: true) == HotkeyAction.CloseViewer,
            "Ctrl shortcuts still work in control mode");
        Check(reg.Match(new KeyChord("Esc"), isFullscreen: true, controllingDevice: false) == HotkeyAction.ToggleFullscreen,
            "Esc exits fullscreen");

        // 5. Persistence round-trip via SettingsStore
        var root = Directory.CreateTempSubdirectory("md-hotkey-");
        try
        {
            var store = new SettingsStore(root.FullName);
            var settings = store.Load();
            settings.Hotkeys = reg.ExportOverrides();
            store.Save(settings);

            var reloaded = new HotkeyRegistry(store.Load().Hotkeys);
            Check(reloaded.Format(HotkeyAction.TogglePin) == "Ctrl+P", "Rebound shortcut persisted");
            reloaded.Reset(HotkeyAction.TogglePin);
            Check(reloaded.Format(HotkeyAction.TogglePin) == "Ctrl+T", "Single reset");
            reloaded.TryRebind(HotkeyAction.Screenshot, new KeyChord("K", Ctrl: true, Shift: true));
            reloaded.ResetAll();
            Check(reloaded.ExportOverrides().Count == 0 && reloaded.Format(HotkeyAction.Screenshot) == "Ctrl+S", "ResetAll cleared overrides");
        }
        finally { root.Delete(true); }

        Console.WriteLine("Hotkey registry, conflict detection, control-mode guard and persistence checks passed.");
    }
}
