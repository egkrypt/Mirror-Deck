using System.Text;

namespace MirrorDeck.Core;

public sealed record TraySnapshot(
    string AppVersion,
    bool AirPlaySupported,
    string AirPlayState,
    bool AirPlayAudioOnly,
    bool AndroidWirelessAvailable,
    ThemePreference Theme,
    string LayoutName,
    IReadOnlyList<SessionInfo> ActiveSessions,
    IReadOnlyList<(string Id, string Name)>? AvailableThemes = null,
    string ActiveThemeId = "default",
    IReadOnlyList<(string Id, string Name)>? AvailableLayouts = null,
    string ActiveLayoutId = "default");

public static class TrayMenuModel
{
    public const int MaxTooltipLength = 120;

    public static string BuildTooltip(TraySnapshot s)
    {
        string airplay = !s.AirPlaySupported ? "Android & VR" : $"AirPlay: {s.AirPlayState}";
        string devices = s.ActiveSessions.Count switch
        {
            0 => "No devices",
            1 => "1 device",
            int n => $"{n} devices"
        };
        string rec = s.ActiveSessions.Any(x => x.Recording != RecordingState.Off) ? " · ● REC" : "";
        string tip = $"Mirror Deck — {airplay} · {devices}{rec}";
        return tip.Length <= MaxTooltipLength ? tip : tip[..MaxTooltipLength];
    }

    public static string BuildHeaderText(TraySnapshot s)
    {
        string status = s.ActiveSessions.Count switch
        {
            > 0 when s.ActiveSessions.Count == 1 => "1 active session",
            > 1 => $"{s.ActiveSessions.Count} active sessions",
            _ => s.AirPlaySupported ? $"AirPlay {s.AirPlayState}" : "Ready"
        };
        string rec = s.ActiveSessions.Any(x => x.Recording != RecordingState.Off) ? " · ● REC" : "";
        return $"Mirror Deck {s.AppVersion} — {status}{rec}";
    }

    public static string NoDevicesLabel() => "No devices connected";
    public static string DisabledRecordLabel() => "Record (connect a device first)";
    public static string CleanFeedDisabledLabel() => "Clean feed window (Windows receiver only)";

    public static string AirPlayLabel(TraySnapshot s) =>
        s.AirPlaySupported ? $"AirPlay ({s.AirPlayState})" : "AirPlay (Windows only)";

    public static string AudioOnlyAirPlayLabel(TraySnapshot s) =>
        s.AirPlaySupported ? "Audio-only AirPlay" : "Audio-only AirPlay (Windows only)";

    public static string SessionLabel(SessionInfo session)
    {
        string kind = session.Kind switch
        {
            SessionKind.AirPlay => "AirPlay",
            SessionKind.Miracast => "Smart View",
            SessionKind.Android => "Android",
            SessionKind.Headset => "VR Deck",
            SessionKind.Hdmi => "HDMI",
            _ => session.Kind.ToString()
        };
        string safeName = string.IsNullOrWhiteSpace(session.Name) ? kind : AppLog.Sanitize(session.Name);
        if (safeName.Length > 32) safeName = safeName[..32] + "…";
        return $"{safeName} ({kind})";
    }
}
