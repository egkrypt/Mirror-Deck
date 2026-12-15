using MirrorDeck.Core;

internal static class TrayTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // 1. Empty Windows state
        var empty = new TraySnapshot(
            "1.1.0-beta.1", true, "Off", true, true, ThemePreference.Dark, "Default", []);
        Check(TrayMenuModel.BuildTooltip(empty) == "Mirror Deck — AirPlay: Off · No devices", "Empty tooltip");
        Check(TrayMenuModel.BuildHeaderText(empty) == "Mirror Deck 1.1.0-beta.1 — AirPlay Off", "Empty header");
        Check(TrayMenuModel.AirPlayLabel(empty) == "AirPlay (Off)", "AirPlay label");
        Check(TrayMenuModel.DisabledRecordLabel() == "Record (connect a device first)", "Disabled record label");
        Check(TrayMenuModel.NoDevicesLabel() == "No devices connected", "Empty device label");

        // 2. Active session + AirPlay Ready + privacy check (no raw IP/device name in tooltip)
        var session = new SessionInfo(
            Guid.NewGuid(),
            "device-id-1",
            SessionKind.AirPlay,
            "Alice 192.168.1.42 iPhone",
            SessionState.Connected,
            new SessionOptions(),
            RecordingState.Active);
        var active = empty with { AirPlayState = "Ready", ActiveSessions = [session] };
        string tip = TrayMenuModel.BuildTooltip(active);
        Check(tip == "Mirror Deck — AirPlay: Ready · 1 device · ● REC", "Active recording tooltip");
        Check(!tip.Contains("Alice") && !tip.Contains("192.168.1.42"), "Tooltip leaked device name or IP");
        Check(tip.Length <= TrayMenuModel.MaxTooltipLength, "Tooltip exceeded Win32 limit");
        Check(TrayMenuModel.BuildHeaderText(active) == "Mirror Deck 1.1.0-beta.1 — 1 active session · ● REC", "Active recording header");
        Check(!TrayMenuModel.SessionLabel(session).Contains("192.168.1.42"), "Session submenu label leaked IP");

        var notRec = empty with { AirPlayState = "Ready", ActiveSessions = [session with { Recording = RecordingState.Off }] };
        Check(TrayMenuModel.BuildTooltip(notRec) == "Mirror Deck — AirPlay: Ready · 1 device", "Non-recording tooltip");

        // 3. Linux unavailable state
        var linux = new TraySnapshot(
            "1.1.0-beta.1", false, "Off", false, true, ThemePreference.System, "Default", []);
        Check(TrayMenuModel.AirPlayLabel(linux) == "AirPlay (Windows only)", "Linux AirPlay disabled label");
        Check(TrayMenuModel.AudioOnlyAirPlayLabel(linux) == "Audio-only AirPlay (Windows only)", "Linux audio-only disabled label");
        Check(TrayMenuModel.BuildTooltip(linux) == "Mirror Deck — Android & VR · No devices", "Linux tooltip");

        // 4. CloseToTray defaults true and persists
        var dir = Directory.CreateTempSubdirectory("md-tray-settings-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var loaded = store.Load();
            Check(loaded.CloseToTray && !loaded.CloseToTrayNoticed, "CloseToTray defaults");
            loaded.CloseToTray = false;
            loaded.CloseToTrayNoticed = true;
            store.Save(loaded);
            var reloaded = store.Load();
            Check(!reloaded.CloseToTray && reloaded.CloseToTrayNoticed, "CloseToTray persisted");
        }
        finally { dir.Delete(true); }

        Console.WriteLine("Tray menu formatting, privacy and CloseToTray persistence checks passed.");
    }
}
