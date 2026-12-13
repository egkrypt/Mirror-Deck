using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace MirrorDeck.Core;

public enum DiagnosticSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2
}

public enum DiagnosticAction
{
    None = 0,
    SwitchNetworkToPrivate = 1,
    ConfigureFirewall = 2,
    OpenProjectingSettings = 3
}

public sealed record NetworkAdapterSummary(
    string Name,
    string Description,
    string IPv4,
    bool IsWiFi,
    bool IsVirtual);

public sealed record DiagnosticIssue(
    string Id,
    DiagnosticSeverity Severity,
    string Title,
    string Detail,
    string ActionLabel,
    DiagnosticAction Action);

public sealed record NetworkSnapshot(
    IReadOnlyList<NetworkAdapterSummary> Adapters,
    bool HasActiveLan,
    bool HasWiFiAdapter,
    bool IsPublicNetworkProfile,
    bool BonjourRunning,
    string PrimaryLanIpv4,
    IReadOnlyList<DiagnosticIssue> Issues);

public static partial class NetworkDiagnostics
{
    private static readonly string[] VirtualMarkers =
    [
        "hyper-v", "vethernet", "virtual", "vmware", "virtualbox", "wsl", "tailscale",
        "zerotier", "wireguard", "openvpn", "tap-windows", "nordlynx", "loopback", "bluetooth"
    ];

    public static NetworkSnapshot Inspect(bool miracastSupported, bool miracastConflict)
    {
        var adapters = new List<NetworkAdapterSummary>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var ipv4 = nic.GetIPProperties().UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString())
                .FirstOrDefault();
            if (string.IsNullOrEmpty(ipv4))
                continue;

            string combined = $"{nic.Name} {nic.Description}".ToLowerInvariant();
            bool isVirtual = VirtualMarkers.Any(m => combined.Contains(m, StringComparison.Ordinal));
            bool isWifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            adapters.Add(new NetworkAdapterSummary(nic.Name, nic.Description, ipv4, isWifi, isVirtual));
        }

        bool hasLan = adapters.Any(a => !a.IsVirtual);
        bool hasWifi = adapters.Any(a => a.IsWiFi && !a.IsVirtual) ||
                       NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
        string primaryIp = adapters.FirstOrDefault(a => !a.IsVirtual)?.IPv4
                           ?? adapters.FirstOrDefault()?.IPv4
                           ?? string.Empty;

        bool isPublic = OperatingSystem.IsWindows() && DetectPublicNetworkProfile();
        bool bonjourRunning = OperatingSystem.IsWindows() && IsServiceRunning("Bonjour Service");

        var issues = new List<DiagnosticIssue>();
        if (!hasLan)
        {
            issues.Add(new DiagnosticIssue(
                "no-lan", DiagnosticSeverity.Error,
                "No active local network detected",
                "Connect this PC to your router via Ethernet or Wi-Fi so Apple devices can discover it.",
                string.Empty, DiagnosticAction.None));
        }
        if (isPublic)
        {
            issues.Add(new DiagnosticIssue(
                "public-profile", DiagnosticSeverity.Warning,
                "Network is set to Public — Windows blocks device discovery",
                "Switch your active network profile to Private so iPhone/iPad/Mac can see MirrorDeck over AirPlay.",
                "Switch to Private", DiagnosticAction.SwitchNetworkToPrivate));
        }
        if (!hasWifi && !miracastSupported)
        {
            issues.Add(new DiagnosticIssue(
                "no-wifi-miracast", DiagnosticSeverity.Info,
                "Android Smart View requires a Miracast Wi-Fi adapter",
                "This PC is Ethernet-only (no Wi-Fi Direct adapter detected). AirPlay works over Ethernet; add a Miracast-capable Wi-Fi adapter for Smart View.",
                string.Empty, DiagnosticAction.None));
        }
        else if (miracastConflict)
        {
            issues.Add(new DiagnosticIssue(
                "wireless-display-conflict", DiagnosticSeverity.Warning,
                "Windows 'Project to this PC' is currently active",
                "Only one Miracast receiver can listen at a time. Turn off Windows Projecting to this PC or close the Wireless Display app.",
                "Open Windows settings", DiagnosticAction.OpenProjectingSettings));
        }

        return new NetworkSnapshot(adapters, hasLan, hasWifi, isPublic, bonjourRunning, primaryIp, issues);
    }

    public static string BuildDiagnosticsReport(
        AppSettings settings,
        NetworkSnapshot network,
        string miracastReport,
        string airplayStatus,
        string appVersion)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== MirrorDeck Diagnostics ===");
        sb.AppendLine($"Timestamp (UTC): {DateTimeOffset.UtcNow:O}");
        sb.AppendLine($"App Version:     {appVersion}");
        sb.AppendLine($"OS:              {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Process Arch:    {RuntimeInformation.ProcessArchitecture}");
        sb.AppendLine($".NET Runtime:    {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Display Name:    {settings.DisplayName}");
        sb.AppendLine($"Quality Preset:  {settings.Preset} ({settings.MaxWidth}x{settings.MaxHeight}@{settings.MaxFps}, H265={settings.AllowH265}, LowLatency={settings.LowLatency}, Scaling={settings.Scaling}, ForceSW={settings.ForceSoftwareDecode})");
        sb.AppendLine($"AirPlay Status:  {airplayStatus}");
        sb.AppendLine($"Bonjour Service: {(network.BonjourRunning ? "Running" : "Not running (using Windows DNS-SD API)")}");
        sb.AppendLine($"Public Network:  {network.IsPublicNetworkProfile}");
        sb.AppendLine("Active IPv4 Adapters:");
        foreach (var a in network.Adapters)
            sb.AppendLine($"  - {a.Name} ({a.Description}): {a.IPv4} [WiFi={a.IsWiFi}, Virtual={a.IsVirtual}]");
        sb.AppendLine("Miracast:");
        sb.AppendLine(string.IsNullOrWhiteSpace(miracastReport) ? "  (unavailable)" : miracastReport.TrimEnd());
        return sb.ToString();
    }

    public static bool TrySwitchActiveNetworksToPrivate()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -eq 'Public' } | Set-NetConnectionProfile -NetworkCategory Private\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static bool TryAddPrivateFirewallRules(string engineExePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(engineExePath)) return false;
        try
        {
            string escaped = engineExePath.Replace("'", "''");
            string cmd =
                $"$p='{escaped}'; " +
                "Remove-NetFirewallRule -DisplayName 'MirrorDeck Engine*' -ErrorAction SilentlyContinue; " +
                "New-NetFirewallRule -DisplayName 'MirrorDeck Engine (AirPlay TCP)' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 7000,7001,7100 -Program $p -Profile Private | Out-Null; " +
                "New-NetFirewallRule -DisplayName 'MirrorDeck Engine (AirPlay UDP)' -Direction Inbound -Action Allow -Protocol UDP -LocalPort 5353,6000,6001,7011 -Program $p -Profile Private | Out-Null";
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static bool IsPrivateIpv4(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr) || addr.AddressFamily != AddressFamily.InterNetwork)
            return false;
        byte[] b = addr.GetAddressBytes();
        return b[0] == 10 ||
               (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
               (b[0] == 192 && b[1] == 168) ||
               (b[0] == 169 && b[1] == 254);
    }

    [SupportedOSPlatform("windows")]
    private static bool DetectPublicNetworkProfile()
    {
        // Fast registry check under NetworkList\Profiles (no shell spawn, no UAC)
        try
        {
            var mgrType = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (mgrType is null) return false;
            dynamic? mgr = Activator.CreateInstance(mgrType);
            if (mgr is null) return false;
            try
            {
                // NLM_ENUM_NETWORK_CONNECTED = 1
                var networks = mgr.GetNetworks(1);
                bool anyConnected = false;
                bool anyPrivateOrDomain = false;
                foreach (dynamic net in networks)
                {
                    anyConnected = true;
                    int cat = (int)net.GetCategory(); // 0=Public, 1=Private, 2=Domain
                    if (cat is 1 or 2) anyPrivateOrDomain = true;
                }
                return anyConnected && !anyPrivateOrDomain;
            }
            finally
            {
                Marshal.FinalReleaseComObject(mgr);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool IsServiceRunning(string serviceName)
    {
        nint scm = OpenSCManagerW(null, null, 0x0001); // SC_MANAGER_CONNECT
        if (scm == 0) return false;
        try
        {
            nint svc = OpenServiceW(scm, serviceName, 0x0004); // SERVICE_QUERY_STATUS
            if (svc == 0) return false;
            try
            {
                return QueryServiceStatus(svc, out var status) && status.CurrentState == 4; // SERVICE_RUNNING
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenServiceW(nint scmHandle, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatus(nint serviceHandle, out ServiceStatus status);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint handle);
}
