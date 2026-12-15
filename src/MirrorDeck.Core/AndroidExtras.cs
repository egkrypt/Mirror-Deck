namespace MirrorDeck.Core;

/// <summary>
/// Tracks known authorized Android targets seen on ADB scans so opt-in auto-reconnect
/// triggers once per arrival and re-arms only after the device disconnects or unplugs.
/// </summary>
public sealed class AutoReconnectTracker
{
    private readonly HashSet<string> triggered = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AndroidTarget> SelectCandidates(
        IReadOnlyList<AndroidTarget> detected,
        IReadOnlyList<TrustedDevice> knownDevices,
        IReadOnlyList<SessionInfo> activeSessions)
    {
        var visibleIds = new HashSet<string>(detected.Select(d => d.LocalId), StringComparer.OrdinalIgnoreCase);
        triggered.RemoveWhere(id => !visibleIds.Contains(id));

        var knownAndroid = new HashSet<string>(
            knownDevices
                .Where(d => !d.Blocked && d.Mode is ReceiverMode.AndroidUsb or ReceiverMode.AndroidWifi)
                .Select(d => d.DeviceId),
            StringComparer.OrdinalIgnoreCase);

        var activeIds = new HashSet<string>(
            activeSessions.Select(s => s.DeviceId),
            StringComparer.OrdinalIgnoreCase);

        var candidates = new List<AndroidTarget>();
        foreach (var target in detected)
        {
            if (!target.Authorized) continue;
            if (!knownAndroid.Contains(target.LocalId)) continue;
            if (activeIds.Contains(target.LocalId))
            {
                triggered.Add(target.LocalId);
                continue;
            }
            if (!triggered.Add(target.LocalId)) continue;
            candidates.Add(target);
        }
        return candidates;
    }

    public void Reset() => triggered.Clear();
}

/// <summary>
/// Helpers for Android 11+ wireless debugging QR pairing (`WIFI:T:ADB;S:...;P:...;;`).
/// </summary>
public static class AdbPairing
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public static (string ServiceName, string Password) GenerateSession()
    {
        Span<byte> idBytes = stackalloc byte[4];
        System.Security.Cryptography.RandomNumberGenerator.Fill(idBytes);
        string serviceName = "studio-" + Convert.ToHexString(idBytes).ToLowerInvariant();

        Span<byte> pwBytes = stackalloc byte[12];
        System.Security.Cryptography.RandomNumberGenerator.Fill(pwBytes);
        Span<char> pwChars = stackalloc char[12];
        for (int i = 0; i < pwChars.Length; i++)
            pwChars[i] = Alphabet[pwBytes[i] % Alphabet.Length];

        return (serviceName, new string(pwChars));
    }

    public static string BuildQrPayload(string serviceName, string password)
    {
        if (string.IsNullOrWhiteSpace(serviceName) || serviceName.Any(char.IsControl) || serviceName.Contains(';'))
            throw new ArgumentException("Invalid pairing service name.", nameof(serviceName));
        if (string.IsNullOrWhiteSpace(password) || password.Any(char.IsControl) || password.Contains(';'))
            throw new ArgumentException("Invalid pairing password.", nameof(password));
        return $"WIFI:T:ADB;S:{serviceName};P:{password};;";
    }

    public static string? ParseMdnsPairingEndpoint(string? mdnsOutput, string serviceName)
    {
        if (string.IsNullOrWhiteSpace(mdnsOutput) || string.IsNullOrWhiteSpace(serviceName))
            return null;

        foreach (string rawLine in mdnsOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!rawLine.Contains("_adb-tls-pairing._tcp", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!rawLine.Contains(serviceName, StringComparison.Ordinal))
                continue;

            var match = System.Text.RegularExpressions.Regex.Match(rawLine, @"\b([0-9]{1,3}(?:\.[0-9]{1,3}){3}):([0-9]{1,5})\b");
            if (!match.Success) continue;

            string ip = match.Groups[1].Value;
            if (!Discovery.PrivateAddress(ip)) continue;
            if (!ushort.TryParse(match.Groups[2].Value, out ushort port) || port == 0) continue;
            return $"{ip}:{port}";
        }
        return null;
    }
}

public sealed record TransferBatch(
    IReadOnlyList<(string LocalPath, string RemotePath)> Files,
    IReadOnlyList<string> Apks,
    IReadOnlyList<string> Skipped);

/// <summary>
/// Partitions dropped/selected local items into regular files pushed to /sdcard/Download
/// and .apk packages installed via adb install, rejecting directories or missing paths.
/// </summary>
public static class AndroidFileTransfer
{
    public const string RemoteDownloadsDir = "/sdcard/Download/";

    public static string SanitizeRemoteFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return "file";
        var cleaned = new List<char>(fileName.Length);
        foreach (char c in fileName.Trim())
        {
            if (char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or ';' or '$' or '`')
                cleaned.Add('_');
            else
                cleaned.Add(c);
        }
        string result = new string(cleaned.ToArray()).Trim('.', ' ');
        return string.IsNullOrWhiteSpace(result) ? "file" : result;
    }

    public static TransferBatch Classify(IEnumerable<string> paths)
    {
        var files = new List<(string LocalPath, string RemotePath)>();
        var apks = new List<string>();
        var skipped = new List<string>();

        foreach (string raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw) || Directory.Exists(raw) || !File.Exists(raw))
            {
                skipped.Add(Path.GetFileName(raw) is { Length: > 0 } n ? n : raw);
                continue;
            }

            if (string.Equals(Path.GetExtension(raw), ".apk", StringComparison.OrdinalIgnoreCase))
            {
                apks.Add(raw);
            }
            else
            {
                string safeName = SanitizeRemoteFileName(Path.GetFileName(raw));
                files.Add((raw, RemoteDownloadsDir + safeName));
            }
        }

        return new TransferBatch(files, apks, skipped);
    }
}

public static class AndroidClipboardHelper
{
    public const int MaxPushLength = 4096;

    public static string? BuildSingleQuotedShellArgument(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var sb = new System.Text.StringBuilder(Math.Min(text.Length, MaxPushLength) + 4);
        sb.Append('\'');
        int count = 0;
        foreach (char c in text)
        {
            if (count >= MaxPushLength) break;
            if (c == '\r' || (char.IsControl(c) && c is not ('\n' or '\t'))) continue;
            if (c == '\'') sb.Append("'\\''");
            else sb.Append(c);
            count++;
        }
        sb.Append('\'');
        return count == 0 ? null : sb.ToString();
    }
}

public static class AndroidLaunchValidators
{
    public static bool IsValidVirtualDisplaySpec(string? spec)
    {
        if (string.IsNullOrEmpty(spec)) return true;
        var m = System.Text.RegularExpressions.Regex.Match(spec.Trim(), @"^(?:(\d{3,4})x(\d{3,4}))?(?:/(\d{2,3}))?$");
        if (!m.Success) return false;
        bool hasSize = m.Groups[1].Success && m.Groups[2].Success;
        bool hasDpi = m.Groups[3].Success;
        if (!hasSize && !hasDpi) return false;
        if (hasSize)
        {
            if (!int.TryParse(m.Groups[1].Value, out int w) || w < 320 || w > 3840) return false;
            if (!int.TryParse(m.Groups[2].Value, out int h) || h < 320 || h > 3840) return false;
        }
        if (hasDpi)
        {
            if (!int.TryParse(m.Groups[3].Value, out int dpi) || dpi < 72 || dpi > 640) return false;
        }
        return true;
    }

    public static bool IsValidAppQuery(string? app)
    {
        if (string.IsNullOrWhiteSpace(app)) return false;
        string trimmed = app.Trim();
        return trimmed.Length <= 128 &&
               System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^[+?]{0,2}[A-Za-z0-9][A-Za-z0-9._-]{0,125}$");
    }
}

public sealed record CameraOption(string Id, string Facing, string Summary);

public static class AndroidCameraTools
{
    public static bool IsValidCameraId(string? id) =>
        !string.IsNullOrWhiteSpace(id) &&
        System.Text.RegularExpressions.Regex.IsMatch(id.Trim(), @"^[A-Za-z0-9._-]{1,32}$");

    public static bool IsValidCameraSize(string? size)
    {
        if (string.IsNullOrWhiteSpace(size)) return false;
        var m = System.Text.RegularExpressions.Regex.Match(size.Trim(), @"^(\d{3,4})x(\d{3,4})$");
        if (!m.Success) return false;
        return int.TryParse(m.Groups[1].Value, out int w) && w is >= 320 and <= 3840 &&
               int.TryParse(m.Groups[2].Value, out int h) && h is >= 240 and <= 2160;
    }

    public static IReadOnlyList<CameraOption> ParseCameras(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return [];
        var list = new List<CameraOption>();
        foreach (string line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = System.Text.RegularExpressions.Regex.Match(
                line,
                @"--camera-id=([A-Za-z0-9._-]+)\s*\(([^)]+)\)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            string id = m.Groups[1].Value;
            string meta = m.Groups[2].Value.Trim();
            string facing = meta.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "unknown";
            list.Add(new CameraOption(id, facing, $"ID {id} ({meta})"));
        }
        return list;
    }
}
