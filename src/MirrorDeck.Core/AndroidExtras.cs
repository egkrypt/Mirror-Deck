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
