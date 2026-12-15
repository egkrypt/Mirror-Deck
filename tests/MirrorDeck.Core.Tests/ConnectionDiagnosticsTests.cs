using MirrorDeck.Core;

internal static class ConnectionDiagnosticsTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // 1. Healthy private LAN
        var healthy = ConnectionDiagnostics.Evaluate(new ConnectionProbeInput(
            IsWindows: true,
            HasActiveLan: true,
            IsPublicNetwork: false,
            BonjourRunning: false,
            WindowsDnsClientRunning: true,
            FirewallRulesPresent: true,
            VirtualAdapterNames: [],
            AdvertisedIpv4: "192.168.1.55",
            AirPlayActiveBySelf: false,
            ConflictingTcpPorts: [],
            ConflictingUdpPorts: [],
            AdbInstalled: true,
            AdbAuthorizedCount: 1,
            AdbUnauthorizedCount: 0,
            AdbOfflineCount: 0,
            AdbWirelessCount: 0,
            AdbTimedOut: false,
            AdbError: null));

        Check(healthy.Count == 7, "Expected 7 diagnostic checks");
        Check(healthy.All(c => c.Status is CheckStatus.Pass or CheckStatus.Info), "Healthy LAN should have no Fail/Warn");
        var fwPass = healthy.Single(c => c.Id == "firewall");
        Check(fwPass.UndoAction == ConnectionFixAction.RemoveFirewallRules && !string.IsNullOrEmpty(fwPass.UndoConfirmDetail),
            "Firewall check should offer reversible undo");
        Check(healthy.Any(c => c.Id == "subnet-isolation" && c.Detail.Contains("hotspot", StringComparison.OrdinalIgnoreCase)),
            "Guest Wi-Fi / hotspot guidance missing");

        // 2. Broken LAN: public profile, missing firewall, VPN adapter, port conflict, unauthorized ADB
        var broken = ConnectionDiagnostics.Evaluate(new ConnectionProbeInput(
            IsWindows: true,
            HasActiveLan: true,
            IsPublicNetwork: true,
            BonjourRunning: false,
            WindowsDnsClientRunning: true,
            FirewallRulesPresent: false,
            VirtualAdapterNames: ["Tailscale"],
            AdvertisedIpv4: "192.168.1.55",
            AirPlayActiveBySelf: false,
            ConflictingTcpPorts: [7100],
            ConflictingUdpPorts: [6000],
            AdbInstalled: true,
            AdbAuthorizedCount: 0,
            AdbUnauthorizedCount: 1,
            AdbOfflineCount: 0,
            AdbWirelessCount: 0,
            AdbTimedOut: false,
            AdbError: null));

        Check(broken.Single(c => c.Id == "firewall").FixAction == ConnectionFixAction.AddFirewallRules, "Firewall fix");
        Check(broken.Single(c => c.Id == "network-profile").FixAction == ConnectionFixAction.SwitchNetworkToPrivate, "Profile fix");
        Check(broken.Single(c => c.Id == "vpn-virtual").Status == CheckStatus.Warn, "VPN warning");
        Check(broken.Single(c => c.Id == "ports").Status == CheckStatus.Fail && broken.Single(c => c.Id == "ports").Detail.Contains("7100"), "Port conflict");
        Check(broken.Single(c => c.Id == "adb").FixAction == ConnectionFixAction.RestartAdb, "ADB restart fix");

        // 3. AirPlayActiveBySelf suppresses self-port conflict
        var selfActive = ConnectionDiagnostics.Evaluate(new ConnectionProbeInput(
            true, true, false, false, true, true, [], "192.168.1.55",
            AirPlayActiveBySelf: true, ConflictingTcpPorts: [7100], ConflictingUdpPorts: [6000],
            AdbInstalled: false, 0, 0, 0, 0, AdbTimedOut: false, AdbError: null));
        Check(selfActive.Single(c => c.Id == "ports").Status == CheckStatus.Pass, "Self-owned ports should pass");
        Check(selfActive.Single(c => c.Id == "adb").FixAction == ConnectionFixAction.OpenToolSetup, "Missing ADB opens setup");

        // 4. ADB timeout & Linux mode
        var timedOut = ConnectionDiagnostics.Evaluate(new ConnectionProbeInput(
            false, false, false, false, false, null, [], null,
            false, [], [], true, 0, 0, 0, 0, AdbTimedOut: true, AdbError: null));
        Check(timedOut.Single(c => c.Id == "adb").FixAction == ConnectionFixAction.RestartAdb, "Timeout ADB restart");
        Check(timedOut.Single(c => c.Id == "discovery").Status == CheckStatus.Info, "Linux discovery info");

        // 5. Redacted report omits personal/network identifiers
        var settings = new AppSettings { DisplayName = "Jane's Desktop", PreferredLanIpv4 = "192.168.1.55" };
        string hash64 = new string('b', 64);
        var leakyChecks = new[]
        {
            new ConnectionCheckItem("vpn-virtual", CheckStatus.Warn, "VPN active",
                $"Detected Tailscale at 192.168.1.55 fe80::1234 AA:BB:CC:DD:EE:01 for Jane's Desktop C:\\Users\\Jane\\app {hash64}")
        };
        string report = ConnectionDiagnostics.BuildRedactedReport(leakyChecks, settings, "1.1.0-beta.1", "Windows 11", "X64");
        Check(!report.Contains("192.168.1.55"), "Report leaked IPv4");
        Check(!report.Contains("fe80::1234"), "Report leaked IPv6");
        Check(!report.Contains("AA:BB:CC:DD:EE:01"), "Report leaked MAC");
        Check(!report.Contains("Jane"), "Report leaked DisplayName or user path");
        Check(!report.Contains(hash64), "Report leaked hash");

        Console.WriteLine("ConnectionDiagnostics checks and redacted report tests passed.");
    }
}
