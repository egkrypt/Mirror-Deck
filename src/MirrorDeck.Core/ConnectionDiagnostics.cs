using System.Text;

namespace MirrorDeck.Core;

public enum CheckStatus
{
    Pass,
    Warn,
    Fail,
    Info
}

public enum ConnectionFixAction
{
    None,
    AddFirewallRules,
    RemoveFirewallRules,
    OpenNetworkSettings,
    SwitchNetworkToPrivate,
    OpenProjectingSettings,
    RestartAdb,
    OpenToolSetup,
    RetryAirPlay
}

public sealed record ConnectionCheckItem(
    string Id,
    CheckStatus Status,
    string Title,
    string Detail,
    string? FixLabel = null,
    ConnectionFixAction FixAction = ConnectionFixAction.None,
    string? ConfirmDetail = null,
    string? UndoLabel = null,
    ConnectionFixAction UndoAction = ConnectionFixAction.None,
    string? UndoConfirmDetail = null);

public sealed record ConnectionProbeInput(
    bool IsWindows,
    bool HasActiveLan,
    bool IsPublicNetwork,
    bool BonjourRunning,
    bool WindowsDnsClientRunning,
    bool? FirewallRulesPresent,
    IReadOnlyList<string> VirtualAdapterNames,
    string? AdvertisedIpv4,
    bool AirPlayActiveBySelf,
    IReadOnlyList<int> ConflictingTcpPorts,
    IReadOnlyList<int> ConflictingUdpPorts,
    bool AdbInstalled,
    int AdbAuthorizedCount,
    int AdbUnauthorizedCount,
    int AdbOfflineCount,
    int AdbWirelessCount,
    bool AdbTimedOut,
    string? AdbError);

public static class ConnectionDiagnostics
{
    public static IReadOnlyList<ConnectionCheckItem> Evaluate(ConnectionProbeInput input)
    {
        var items = new List<ConnectionCheckItem>(7);

        // 1. Discovery / mDNS
        if (!input.IsWindows)
        {
            items.Add(new ConnectionCheckItem(
                "discovery",
                CheckStatus.Info,
                "AirPlay discovery is Windows-only",
                "Linux builds support Android and VR Deck over USB or paired Wi-Fi. AirPlay receiving is unavailable on Linux."));
        }
        else if (input.WindowsDnsClientRunning || input.BonjourRunning)
        {
            string mechanism = input.BonjourRunning
                ? "Apple Bonjour Service and Windows DNS-SD are available."
                : "Windows DNS Client (DNS-SD) is running. Bonjour is optional.";
            items.Add(new ConnectionCheckItem(
                "discovery",
                CheckStatus.Pass,
                "mDNS / DNS-SD discovery ready",
                mechanism));
        }
        else
        {
            items.Add(new ConnectionCheckItem(
                "discovery",
                CheckStatus.Fail,
                "Discovery service is not running",
                "Neither the Windows DNS Client service (Dnscache) nor Apple Bonjour Service appears to be running. Enable DNS Client in Windows Services or install Bonjour Print Services."));
        }

        // 2. Windows Firewall inbound rules
        if (!input.IsWindows)
        {
            items.Add(new ConnectionCheckItem(
                "firewall",
                CheckStatus.Info,
                "No inbound firewall rules required for USB",
                "Android USB and adb client connections do not need inbound firewall rules on Linux."));
        }
        else if (input.FirewallRulesPresent == true)
        {
            items.Add(new ConnectionCheckItem(
                "firewall",
                CheckStatus.Pass,
                "Windows Firewall rules configured",
                "Inbound Private-network LocalSubnet rules exist for Mirror Deck (TCP 7000, 7100; UDP 5353, 6000, 6001, 7011).",
                UndoLabel: "Remove rules",
                UndoAction: ConnectionFixAction.RemoveFirewallRules,
                UndoConfirmDetail: "Remove Mirror Deck's inbound Private-network firewall rules (TCP 7000, 7100; UDP 5353, 6000, 6001, 7011)? Windows will ask once for administrator approval (UAC). You can re-add them here anytime."));
        }
        else
        {
            string detail = input.FirewallRulesPresent == false
                ? "Mirror Deck does not yet have Private-network inbound rules for AirPlay (TCP 7000, 7100; UDP 5353, 6000, 6001, 7011)."
                : "Could not verify Windows Firewall rules without elevation. You can add Private-network LocalSubnet rules if iPhones cannot connect.";
            items.Add(new ConnectionCheckItem(
                "firewall",
                CheckStatus.Warn,
                "Windows Firewall rules missing or unverified",
                detail,
                FixLabel: "Add firewall rules",
                FixAction: ConnectionFixAction.AddFirewallRules,
                ConfirmDetail: "Add Windows Firewall inbound Allow rules for Mirror Deck on Private networks (LocalSubnet only; TCP 7000, 7100; UDP 5353, 6000, 6001, 7011)? Windows will ask once for administrator approval (UAC). Reversible with Remove rules."));
        }

        // 3. Network profile
        if (!input.IsWindows)
        {
            items.Add(new ConnectionCheckItem(
                "network-profile",
                CheckStatus.Info,
                "Wireless debugging needs a trusted private LAN",
                "For Android wireless pairing, confirm both devices share the same private router rather than a public hotspot."));
        }
        else if (!input.HasActiveLan)
        {
            items.Add(new ConnectionCheckItem(
                "network-profile",
                CheckStatus.Fail,
                "No active local network adapter",
                "Connect this PC to your router over Ethernet or Wi-Fi so Apple and wireless Android devices can discover it.",
                FixLabel: "Network settings",
                FixAction: ConnectionFixAction.OpenNetworkSettings));
        }
        else if (input.IsPublicNetwork)
        {
            items.Add(new ConnectionCheckItem(
                "network-profile",
                CheckStatus.Fail,
                "Network profile is Public or mixed",
                "Windows blocks AirPlay receiving on Public or mixed network profiles. Only switch networks you trust to Private.",
                FixLabel: "Switch to Private",
                FixAction: ConnectionFixAction.SwitchNetworkToPrivate,
                ConfirmDetail: "Switch active Public network profiles on this PC to Private? Only confirm if you trust this Wi-Fi or Ethernet network. Windows will ask once for administrator approval (UAC). You can revert to Public anytime in Windows Network Settings.",
                UndoLabel: "Network settings",
                UndoAction: ConnectionFixAction.OpenNetworkSettings));
        }
        else
        {
            items.Add(new ConnectionCheckItem(
                "network-profile",
                CheckStatus.Pass,
                "Private local network active",
                "All connected network profiles are Private."));
        }

        // 4. VPN and virtual adapters
        string advertisedNote = string.IsNullOrWhiteSpace(input.AdvertisedIpv4)
            ? "No physical IPv4 address selected."
            : $"Advertised local interface IP: {input.AdvertisedIpv4}.";
        if (input.VirtualAdapterNames.Count == 0)
        {
            items.Add(new ConnectionCheckItem(
                "vpn-virtual",
                CheckStatus.Pass,
                "No interfering VPN or virtual adapters detected",
                advertisedNote));
        }
        else
        {
            string list = string.Join(", ", input.VirtualAdapterNames.Take(4));
            if (input.VirtualAdapterNames.Count > 4) list += $" (+{input.VirtualAdapterNames.Count - 4} more)";
            items.Add(new ConnectionCheckItem(
                "vpn-virtual",
                CheckStatus.Warn,
                "VPN or virtual adapters active",
                $"Detected: {list}. VPNs and virtual switches can route mDNS away from your phone. {advertisedNote}"));
        }

        // 5. Same subnet & client isolation hint
        items.Add(new ConnectionCheckItem(
            "subnet-isolation",
            CheckStatus.Info,
            "Same subnet & guest Wi-Fi check",
            "Both devices must be on the same subnet. Guest Wi-Fi or router AP/client isolation often hides devices from each other even on a Private profile—if discovery fails, test with a phone hotspot or disable client isolation on your router."));

        // 6. ADB & Android debugging
        if (!input.AdbInstalled)
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Warn,
                "Android tools (adb / scrcpy) not installed",
                "Install the verified scrcpy/adb bundle or set custom tool paths in Settings.",
                FixLabel: "Open tool setup",
                FixAction: ConnectionFixAction.OpenToolSetup));
        }
        else if (input.AdbTimedOut)
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Warn,
                "ADB device check timed out",
                "The adb daemon did not respond within 8 seconds. Restarting adb often clears stuck USB or wireless states.",
                FixLabel: "Restart adb",
                FixAction: ConnectionFixAction.RestartAdb,
                ConfirmDetail: "Restart the local adb server? This disconnects other active Android debugging sessions on this PC."));
        }
        else if (!string.IsNullOrWhiteSpace(input.AdbError))
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Warn,
                "ADB check reported an error",
                AppLog.Sanitize(input.AdbError),
                FixLabel: "Restart adb",
                FixAction: ConnectionFixAction.RestartAdb,
                ConfirmDetail: "Restart the local adb server? This disconnects other active Android debugging sessions on this PC."));
        }
        else if (input.AdbUnauthorizedCount > 0)
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Warn,
                "Android device awaiting USB debugging approval",
                $"Found {input.AdbUnauthorizedCount} unauthorized device(s). Unlock your phone, tap Allow USB debugging, or restart adb if no prompt appears.",
                FixLabel: "Restart adb",
                FixAction: ConnectionFixAction.RestartAdb,
                ConfirmDetail: "Restart the local adb server? This disconnects other active Android debugging sessions on this PC."));
        }
        else if (input.AdbOfflineCount > 0)
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Warn,
                "Android device is offline",
                $"Found {input.AdbOfflineCount} offline device(s). Reconnect the USB data cable or re-enable Wireless debugging.",
                FixLabel: "Restart adb",
                FixAction: ConnectionFixAction.RestartAdb,
                ConfirmDetail: "Restart the local adb server? This disconnects other active Android debugging sessions on this PC."));
        }
        else if (input.AdbAuthorizedCount > 0)
        {
            string wireless = input.AdbWirelessCount > 0 ? $" ({input.AdbWirelessCount} wireless)" : "";
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Pass,
                $"ADB ready ({input.AdbAuthorizedCount} authorized{wireless})",
                "Android debugging is working and at least one authorized device is visible."));
        }
        else
        {
            items.Add(new ConnectionCheckItem(
                "adb",
                CheckStatus.Info,
                "ADB ready · no Android device detected",
                "Connect a USB data cable with USB debugging enabled, or pair over Wi-Fi on Android 11+."));
        }

        // 7. Required AirPlay ports
        if (!input.IsWindows)
        {
            items.Add(new ConnectionCheckItem(
                "ports",
                CheckStatus.Info,
                "AirPlay receiver ports unused on Linux",
                "AirPlay receiving is disabled on Linux."));
        }
        else if (input.AirPlayActiveBySelf)
        {
            items.Add(new ConnectionCheckItem(
                "ports",
                CheckStatus.Pass,
                "Required AirPlay ports active in Mirror Deck",
                "Mirror Deck's AirPlay receiver is currently bound and listening."));
        }
        else if (input.ConflictingTcpPorts.Count == 0 && input.ConflictingUdpPorts.Count == 0)
        {
            items.Add(new ConnectionCheckItem(
                "ports",
                CheckStatus.Pass,
                "Required AirPlay ports are free",
                "TCP 7000, 7100 and UDP 6000, 6001, 7011 are available."));
        }
        else
        {
            var busy = new List<string>();
            if (input.ConflictingTcpPorts.Count > 0)
                busy.Add("TCP " + string.Join(", ", input.ConflictingTcpPorts));
            if (input.ConflictingUdpPorts.Count > 0)
                busy.Add("UDP " + string.Join(", ", input.ConflictingUdpPorts));
            items.Add(new ConnectionCheckItem(
                "ports",
                CheckStatus.Fail,
                "Required AirPlay ports already in use",
                $"Busy ports: {string.Join("; ", busy)}. Another AirPlay receiver or service may be running on this PC. Close it and retry.",
                FixLabel: "Retry AirPlay",
                FixAction: ConnectionFixAction.RetryAirPlay));
        }

        return items;
    }

    public static string BuildRedactedReport(
        IReadOnlyList<ConnectionCheckItem> checks,
        AppSettings settings,
        string appVersion,
        string osDescription,
        string arch)
    {
        string Scrub(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string s = text;
            if (!string.IsNullOrWhiteSpace(settings.DisplayName))
                s = s.Replace(settings.DisplayName, "[receiver]", StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(settings.PreferredLanIpv4))
                s = s.Replace(settings.PreferredLanIpv4, "[ip]", StringComparison.OrdinalIgnoreCase);
            return AppLog.Sanitize(s);
        }

        var sb = new StringBuilder();
        sb.AppendLine("### Mirror Deck Diagnostics (Redacted)");
        sb.AppendLine($"- Timestamp (UTC): {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss}Z");
        sb.AppendLine($"- App version: {Scrub(appVersion)}");
        sb.AppendLine($"- OS / Arch: {Scrub(osDescription)} ({Scrub(arch)})");
        sb.AppendLine($"- Quality: {settings.Preset} ({settings.MaxWidth}x{settings.MaxHeight}@{settings.MaxFps}, H265={settings.AllowH265}, LowLatency={settings.LowLatency}, ForceSW={settings.ForceSoftwareDecode})");
        sb.AppendLine($"- AirPlay enabled: {settings.AirPlayEnabled}, AudioOnly={settings.AirPlayAllowAudioOnly}, PinMode={settings.AirPlayPinMode}");
        sb.AppendLine();
        sb.AppendLine("#### Checks");
        foreach (var check in checks)
        {
            string icon = check.Status switch
            {
                CheckStatus.Pass => "PASS",
                CheckStatus.Warn => "WARN",
                CheckStatus.Fail => "FAIL",
                _ => "INFO"
            };
            sb.AppendLine($"- [{icon}] {Scrub(check.Title)}: {Scrub(check.Detail)}");
        }
        return sb.ToString();
    }
}
