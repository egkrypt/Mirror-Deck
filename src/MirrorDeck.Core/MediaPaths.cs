namespace MirrorDeck.Core;

public static class MediaPaths
{
    public static string SanitizeFileComponent(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Device";
        // Captures can be copied between Windows and Linux. Use the same
        // filename rules on both, regardless of the current filesystem.
        const string invalid = "<>:\"/\\|?*";
        var chars = new char[name.Length];
        int len = 0;
        bool lastUnderscore = false;
        foreach (char c in name.Trim())
        {
            if (char.IsControl(c) || invalid.Contains(c))
            {
                if (!lastUnderscore && len > 0)
                {
                    chars[len++] = '_';
                    lastUnderscore = true;
                }
                continue;
            }
            chars[len++] = c;
            lastUnderscore = c == '_';
        }
        string cleaned = new string(chars, 0, len).Trim(' ', '.', '_');
        if (string.IsNullOrWhiteSpace(cleaned)) return "Device";
        if (cleaned.Length <= 48) return cleaned;
        int limit = char.IsHighSurrogate(cleaned[47]) ? 47 : 48;
        return cleaned[..limit].TrimEnd(' ', '.', '_');
    }

    public static string ResolveScreenshotsDirectory(string? configured, string fallbackDataDir)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
        string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
        return !string.IsNullOrEmpty(pics)
            ? Path.Combine(pics, "Mirror Deck")
            : Path.Combine(fallbackDataDir, "Screenshots");
    }

    public static string ResolveRecordingsDirectory(string? configured, string fallbackDataDir)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
        string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos, Environment.SpecialFolderOption.DoNotVerify);
        return !string.IsNullOrEmpty(videos)
            ? Path.Combine(videos, "Mirror Deck")
            : Path.Combine(fallbackDataDir, "Recordings");
    }

    public static string ScreenshotFile(string? configuredDir, string fallbackDataDir, string? deviceName, DateTime? now = null) =>
        UniqueMediaFile(ResolveScreenshotsDirectory(configuredDir, fallbackDataDir), deviceName, ".png", now);

    public static string RecordingFile(string? configuredDir, string fallbackDataDir, string? deviceName, DateTime? now = null) =>
        UniqueMediaFile(ResolveRecordingsDirectory(configuredDir, fallbackDataDir), deviceName, ".mp4", now);

    private static string UniqueMediaFile(string directory, string? deviceName, string extension, DateTime? now)
    {
        Directory.CreateDirectory(directory);
        string safeDevice = SanitizeFileComponent(deviceName);
        string stamp = (now ?? DateTime.Now).ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
        string stem = $"{safeDevice}_{stamp}";
        string candidate = Path.Combine(directory, stem + extension);
        for (int index = 1; File.Exists(candidate); index++)
            candidate = Path.Combine(directory, $"{stem}-{index}{extension}");
        return candidate;
    }
}
