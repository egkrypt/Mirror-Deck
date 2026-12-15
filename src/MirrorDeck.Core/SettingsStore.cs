using System.Text.Json;
using System.Text.Json.Serialization;

namespace MirrorDeck.Core;

public sealed partial class AppSettings
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    public string DisplayName { get; set; } = Environment.MachineName;
    public bool GuideDismissed { get; set; }
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; } = true;
    public ThemePreference Theme { get; set; } = ThemePreference.Dark;
    public string ActiveThemeId { get; set; } = "default";
    public string ActiveLayoutId { get; set; } = "default";

    // Quality
    public QualityPreset Preset { get; set; } = QualityPreset.Balanced;
    public int MaxWidth { get; set; } = 1920;
    public int MaxHeight { get; set; } = 1080;
    public int MaxFps { get; set; } = 60;
    public bool AllowH265 { get; set; } = true;
    public bool LowLatency { get; set; } = true;
    public ScalingMode Scaling { get; set; } = ScalingMode.Bicubic;
    public bool ForceSoftwareDecode { get; set; }
    public WindowPlacement? ShellPlacement { get; set; }
    public string AdbPath { get; set; } = "";
    public string ScrcpyPath { get; set; } = "";
    public int VideoMbps { get; set; } = 12;
    public int VideoBufferMs { get; set; } = 50;
    public bool FullscreenHover { get; set; } = true;
    public bool BetaUpdates { get; set; }
    public bool AutoCheckUpdates { get; set; }
    public bool UpdateCheckPrompted { get; set; }
    public bool KeepAwakeDuringSessions { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool CloseToTrayNoticed { get; set; }
    public ToolbarPosition ToolbarPosition { get; set; } = ToolbarPosition.Bottom;
    public string TargetMonitor { get; set; } = string.Empty;

    public static string BuildAutostartCommand(string exePath, bool startMinimized) =>
        startMinimized ? $"\"{exePath}\" --minimized" : $"\"{exePath}\"";

    public static string NormalizeDisplayName(string? name, string? fallback = null)
    {
        static string Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var filtered = new string(value.Trim().Where(c => !char.IsControl(c)).ToArray());
            return filtered.Length <= 63 ? filtered : filtered[..63].Trim();
        }
        var cleaned = Clean(name);
        if (!string.IsNullOrEmpty(cleaned)) return cleaned;
        var fb = Clean(fallback);
        if (!string.IsNullOrEmpty(fb)) return fb;
        var machine = Clean(Environment.MachineName);
        return string.IsNullOrEmpty(machine) ? "Mirror Deck" : machine;
    }
    public int CleanFeedWidth { get; set; } = 1280;
    public int CleanFeedHeight { get; set; } = 720;
    public CleanFeedChroma CleanFeedChroma { get; set; } = CleanFeedChroma.Black;
    public string ScreenshotsFolder { get; set; } = string.Empty;
    public bool CopyScreenshotsToClipboard { get; set; }
    public string RecordingsFolder { get; set; } = string.Empty;
    public int SettingsVersion { get; set; }
    public Dictionary<string, string> Hotkeys { get; set; } = new();

    // Audio
    public bool AudioEnabled { get; set; } = true;
    public bool AudioMuted { get; set; }
    public float AudioVolume { get; set; } = 1.0f;
    public string AudioDeviceId { get; set; } = string.Empty;
    public float AudioBalance { get; set; }
    public bool MonoAudio { get; set; }
    public int AirPlayAudioBufferMs { get; set; } = 220;
    public AirPlayAudioRoute AirPlayAudioRoute { get; set; } = AirPlayAudioRoute.PcOnly;

    // Apple AirPlay
    public bool AirPlayEnabled { get; set; }
    public AirPlayPinMode AirPlayPinMode { get; set; } = AirPlayPinMode.FirstTime;
    public bool AirPlayAllowAudioOnly { get; set; } = true;
    public bool AirPlayAudioOnlyEnabled { get; set; }
    public bool AutoAdvertisedDisplay { get; set; } = true;
    public bool AutoReconnectKnownAndroid { get; set; }
    public bool AndroidClipboardSync { get; set; } = true;
    public bool AndroidTurnScreenOff { get; set; }
    public bool AndroidStayAwake { get; set; }
    public bool KeyMappingEnabled { get; set; }
    public string ActiveKeyMapId { get; set; } = string.Empty;
    public string LastSeenWhatsNewVersion { get; set; } = string.Empty;
    public ushort AirPlayRaopPort { get; set; } = 7000;
    public ushort AirPlayMirrorPort { get; set; } = 7100;
    public string PreferredLanIpv4 { get; set; } = string.Empty;

    // Android Miracast
    public bool MiracastEnabled { get; set; }

    // Security
    public bool RequireApproval { get; set; } = true;
    public bool AskEveryTime { get; set; }
    public bool AllowListOnly { get; set; }

    public void ApplyPreset(QualityPreset preset)
    {
        Preset = preset;
        switch (preset)
        {
            case QualityPreset.Performance:
                VideoMbps = 6; VideoBufferMs = 0; MaxWidth = 1280; MaxHeight = 720; MaxFps = 30;
                AllowH265 = false; LowLatency = true; Scaling = ScalingMode.Bilinear; AirPlayAudioBufferMs = 150;
                break;
            case QualityPreset.Balanced:
                VideoMbps = 12; VideoBufferMs = 50; MaxWidth = 1920; MaxHeight = 1080; MaxFps = 60;
                AllowH265 = false; LowLatency = true; Scaling = ScalingMode.Bicubic; AirPlayAudioBufferMs = 220;
                break;
            case QualityPreset.Quality:
                VideoMbps = 24; VideoBufferMs = 90; MaxWidth = 2560; MaxHeight = 1440; MaxFps = 60;
                AllowH265 = true; LowLatency = false; Scaling = ScalingMode.Lanczos; AirPlayAudioBufferMs = 260;
                break;
            case QualityPreset.Ultra:
                VideoMbps = 40; VideoBufferMs = 120; MaxWidth = 3840; MaxHeight = 2160; MaxFps = 60;
                AllowH265 = true; LowLatency = false; Scaling = ScalingMode.Lanczos; AirPlayAudioBufferMs = 300;
                break;
            case QualityPreset.Custom:
                break;
        }
    }

    public VideoSettingsDto ToVideoSettingsDto(int rotationDegrees = 0, int fillMode = 0, int zoomPercent = 100) => new(
        Math.Clamp(MaxWidth, 640, 3840),
        Math.Clamp(MaxHeight, 480, 2160),
        Math.Clamp(MaxFps, 15, 60),
        AllowH265,
        LowLatency,
        Scaling,
        ForceSoftwareDecode,
        rotationDegrees,
        Math.Clamp(fillMode, 0, 3),
        Math.Clamp(zoomPercent, 50, 400));

    public AudioSettingsDto ToAudioSettingsDto() => new(
        AudioEnabled && AirPlayAudioRoute != AirPlayAudioRoute.DeviceOnly,
        AudioMuted,
        Math.Clamp(AudioVolume, 0f, 1f),
        AudioDeviceId ?? string.Empty,
        Math.Clamp(AirPlayAudioBufferMs, 120, 450),
        Math.Clamp(AudioBalance, -1f, 1f),
        MonoAudio);

    public bool IsAirPlayReceiverActive => AirPlayEnabled || AirPlayAudioOnlyEnabled;

    public AirPlayStartDto ToAirPlayStartDto(bool loopbackOnly = false, bool suppressDiscovery = false) => new(
        ToVideoSettingsDto(),
        AskEveryTime ? AirPlayPinMode.EveryTime : AirPlayPinMode == AirPlayPinMode.Off ? AirPlayPinMode.FirstTime : AirPlayPinMode,
        AirPlayAudioOnlyEnabled || AirPlayAllowAudioOnly,
        true,
        AskEveryTime || AirPlayPinMode == AirPlayPinMode.EveryTime,
        loopbackOnly,
        suppressDiscovery,
        AirPlayRaopPort,
        AirPlayMirrorPort,
        new ushort[] { 6000, 6001, 7011 },
        PreferredLanIpv4 ?? string.Empty,
        false,
        AirPlayEnabled || !AirPlayAudioOnlyEnabled);
}

public sealed class SettingsStore : ISettingsStore
{
    public const int CurrentVersion = 2;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string DataDirectory { get; }
    public string SettingsPath { get; }

    public SettingsStore(string? dataDirectory = null)
    {
        DataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorDeck")
            : dataDirectory;
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty(nameof(AppSettings.SettingsVersion), out var version) &&
                    version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number) && number > CurrentVersion)
                    return new AppSettings { SettingsVersion = number };
                var loaded = root.Deserialize<AppSettings>(JsonOptions);
                if (loaded is not null)
                {
                    loaded.DisplayName = AppSettings.NormalizeDisplayName(loaded.DisplayName);
                    // Old troubleshooting overrides persisted indefinitely, even after upgrades.
                    if (loaded.SettingsVersion == 0) loaded.ForceSoftwareDecode = false;
                    if (loaded.SettingsVersion < CurrentVersion) loaded.SettingsVersion = CurrentVersion;
                    loaded.Devices ??= new();
                    if (!Enum.IsDefined(loaded.Preset)) loaded.Preset = QualityPreset.Balanced;
                    if (!Enum.IsDefined(loaded.Theme)) loaded.Theme = ThemePreference.Dark;
                    if (!Enum.IsDefined(loaded.ToolbarPosition)) loaded.ToolbarPosition = ToolbarPosition.Bottom;
                    var cleanSize = CleanFeedOptions.NormalizeResolution(loaded.CleanFeedWidth, loaded.CleanFeedHeight);
                    loaded.CleanFeedWidth = cleanSize.Width;
                    loaded.CleanFeedHeight = cleanSize.Height;
                    if (!Enum.IsDefined(loaded.CleanFeedChroma)) loaded.CleanFeedChroma = CleanFeedChroma.Black;
                    loaded.AdbPath ??= "";
                    loaded.ScrcpyPath ??= "";
                    loaded.ScreenshotsFolder ??= "";
                    loaded.RecordingsFolder ??= "";
                    loaded.TargetMonitor ??= "";
                    if (string.IsNullOrWhiteSpace(loaded.ActiveThemeId)) loaded.ActiveThemeId = "default";
                    if (string.IsNullOrWhiteSpace(loaded.ActiveLayoutId)) loaded.ActiveLayoutId = "default";
                    loaded.Hotkeys ??= new();
                    loaded.RequireApproval = true;
                    if (loaded.AirPlayPinMode == AirPlayPinMode.Off) loaded.AirPlayPinMode = AirPlayPinMode.FirstTime;
                    return loaded;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fall back to safe defaults if file is corrupted or unreadable
        }
        return new AppSettings { SettingsVersion = CurrentVersion };
    }

    private static readonly object WriteLock = new();

    public void Save(AppSettings settings)
    {
        lock (WriteLock) WriteSettings(settings);
    }

    private void WriteSettings(AppSettings settings)
    {
        // Preserve files from a later release when opening an older preview.
        if (settings.SettingsVersion > CurrentVersion) return;
        settings.SettingsVersion = CurrentVersion;
        Directory.CreateDirectory(DataDirectory);
        string temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, SettingsPath, overwrite: true);
    }
}
