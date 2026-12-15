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
