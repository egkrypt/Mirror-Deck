using System.Text;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed partial class AppLog
{
    private const int MaxMessageLength = 512;

    private static readonly HashSet<string> SafeFieldKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "mode", "state", "code", "exit", "width", "height", "fps", "gpu", "bufferMs",
        "forceSw", "version", "count", "durationMs", "result", "reason", "preset",
        "theme", "action", "kind", "os", "arch", "session", "active", "success"
    };

    private readonly string dataDirectory;
    private readonly long maxBytes;
    private readonly int maxArchives;
    private readonly Lock gate = new();
    private int writeFailures;

    public AppLog(string dataDirectory, long maxBytes = 1_048_576, int maxArchives = 3)
    {
        this.dataDirectory = dataDirectory;
        this.maxBytes = Math.Max(256, maxBytes);
        this.maxArchives = Math.Clamp(maxArchives, 1, 10);
    }

    public string LogsDirectory => Path.Combine(dataDirectory, "logs");
    public string LogPath => Path.Combine(LogsDirectory, "mirrordeck.log");
    public int WriteFailures => Volatile.Read(ref writeFailures);

    public bool Info(string category, string action, params (string Key, object? Value)[] fields) =>
        WriteStructured("INF", category, action, fields);

    public bool Warn(string category, string action, params (string Key, object? Value)[] fields) =>
        WriteStructured("WRN", category, action, fields);

    public bool Error(string category, string action, params (string Key, object? Value)[] fields) =>
        WriteStructured("ERR", category, action, fields);

    public bool WriteSafe(string level, string category, string message)
    {
        string safeLevel = level is "WRN" or "ERR" ? level : "INF";
        string safeCategory = SanitizeToken(category, "app");
        string safeMessage = Sanitize(message);
        return AppendLine($"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss.fff} [{safeLevel}] [{safeCategory}] {safeMessage}");
    }

    private bool WriteStructured(string level, string category, string action, (string Key, object? Value)[] fields)
    {
        var sb = new StringBuilder();
        sb.Append($"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{SanitizeToken(category, "app")}] {Sanitize(action)}");
        foreach (var (key, value) in fields)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            string safeKey = SanitizeToken(key, "field");
            string safeVal = SafeFieldKeys.Contains(key)
                ? Sanitize(value?.ToString() ?? "")
                : "[redacted]";
            if (safeVal.Contains(' '))
                safeVal = $"\"{safeVal.Replace('"', '\'')}\"";
            sb.Append(' ').Append(safeKey).Append('=').Append(safeVal);
        }
        return AppendLine(sb.ToString());
    }

    private bool AppendLine(string line)
    {
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(LogsDirectory);
                RotateIfNeeded();
                File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                Interlocked.Increment(ref writeFailures);
                return false;
            }
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(LogPath)) return;
        var info = new FileInfo(LogPath);
        if (info.Length < maxBytes) return;

        string oldest = $"{LogPath}.{maxArchives}";
        if (File.Exists(oldest)) File.Delete(oldest);

        for (int i = maxArchives - 1; i >= 1; i--)
        {
            string src = $"{LogPath}.{i}";
            string dst = $"{LogPath}.{i + 1}";
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }
        File.Move(LogPath, $"{LogPath}.1", overwrite: true);
    }

    private static string SanitizeToken(string? text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_' or '.') sb.Append(c);
        }
        return sb.Length == 0 ? fallback : sb.ToString();
    }

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        var flat = new StringBuilder(Math.Min(text.Length, MaxMessageLength));
        foreach (char ch in text)
        {
            if (ch is '\r' or '\n' or '\t' || char.IsControl(ch)) flat.Append(' ');
            else flat.Append(ch);
        }

        string clean = flat.ToString().Trim();
        clean = MacRegex().Replace(clean, "[mac]");
        clean = Ipv4Regex().Replace(clean, "[ip]");
        clean = Ipv6CompressedRegex().Replace(clean, "[ip]");
        clean = Ipv6FullRegex().Replace(clean, "[ip]");
        clean = HexTokenRegex().Replace(clean, "[hash]");
        clean = UserPathRegex().Replace(clean, "[userpath]");
        clean = EmailRegex().Replace(clean, "[redacted]");

        return clean.Length > MaxMessageLength ? clean[..MaxMessageLength] : clean;
    }

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex MacRegex();

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b")]
    private static partial Regex Ipv4Regex();

    [GeneratedRegex(@"(?<![0-9A-Fa-f:])(?:[0-9A-Fa-f]{0,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,5})?")]
    private static partial Regex Ipv6CompressedRegex();

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{1,4}:){3,7}[0-9A-Fa-f]{1,4}\b")]
    private static partial Regex Ipv6FullRegex();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{32,}\b")]
    private static partial Regex HexTokenRegex();

    [GeneratedRegex(@"(?:[A-Za-z]:\\Users\\|/home/|/Users/)[^\\/\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex UserPathRegex();

    [GeneratedRegex(@"\b[^\s@]+@[^\s@]+\.[^\s@]+\b")]
    private static partial Regex EmailRegex();
}
