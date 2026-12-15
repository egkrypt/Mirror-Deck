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
                "Wireless receiving needs a private network",
                "Disconnect public or unidentified networks. Only mark a network Private if you trust it.",
                "Network settings", DiagnosticAction.SwitchNetworkToPrivate));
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
        sb.AppendLine($"Quality Preset:  {settings.Preset} ({settings.MaxWidth}x{settings.MaxHeight}@{settings.MaxFps}, H265={settings.AllowH265}, LowLatency={settings.LowLatency}, Scaling={settings.Scaling}, ForceSW={settings.ForceSoftwareDecode})");
        sb.AppendLine($"AirPlay enabled: {settings.AirPlayEnabled}");
        sb.AppendLine($"Bonjour Service: {(network.BonjourRunning ? "Running" : "Not running (using Windows DNS-SD API)")}");
        sb.AppendLine($"Public Network:  {network.IsPublicNetworkProfile}");
        sb.AppendLine($"Active adapters: {network.Adapters.Count}, Wi-Fi available: {network.HasWiFiAdapter}");
        sb.AppendLine($"Miracast: enabled={settings.MiracastEnabled}, diagnostics available={!string.IsNullOrWhiteSpace(miracastReport)}");
        return sb.ToString();
    }

    public static bool TrySwitchActiveNetworksToPrivate()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true });
            return true;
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
            var path = Path.GetFullPath(engineExePath);
            if (!File.Exists(path) || Path.GetFileName(path) is not ("MirrorDeck.Engine.exe" or "MirrorDeck.App.exe")) return false;
            string escaped = path.Replace("'", "''");
            var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
            var script = "$ErrorActionPreference='Stop'; $p='" + escaped + "'; " +
                $"$id='MirrorDeck-{id}'; " +
                "foreach ($proto in 'TCP','UDP') { $n=$id+'-'+$proto; " +
                "if (!(Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue)) { " +
                "$ports=if ($proto -eq 'TCP') {7000,7100} else {5353,6000,6001,7011}; " +
                "New-NetFirewallRule -Name $n -DisplayName $n -Direction Inbound -Action Allow -Protocol $proto -LocalPort $ports -Program $p -RemoteAddress LocalSubnet -Profile Private | Out-Null }}";
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var psi = new ProcessStartInfo(shell)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static bool IsWindowsDnsClientRunning() =>
        OperatingSystem.IsWindows() && IsServiceRunning("Dnscache");

    public static bool? HasPrivateFirewallRules(string engineExePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(engineExePath)) return null;
        try
        {
            var path = Path.GetFullPath(engineExePath);
            if (!File.Exists(path) || Path.GetFileName(path) is not ("MirrorDeck.Engine.exe" or "MirrorDeck.App.exe")) return null;
            var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
            string tcpName = $"MirrorDeck-{id}-TCP";
            string udpName = $"MirrorDeck-{id}-UDP";
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (type == null) return null;
            dynamic policy = Activator.CreateInstance(type)!;
            try
            {
                bool hasTcp = false, hasUdp = false;
                foreach (dynamic rule in policy.Rules)
                {
                    string name = rule.Name;
                    if (name == tcpName && (bool)rule.Enabled) hasTcp = true;
                    else if (name == udpName && (bool)rule.Enabled) hasUdp = true;
                    if (hasTcp && hasUdp) return true;
                }
                return false;
            }
            finally { Marshal.FinalReleaseComObject(policy); }
        }
        catch
        {
            return null;
        }
    }

    public static bool TryRemovePrivateFirewallRules(string engineExePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(engineExePath)) return false;
        try
        {
            var path = Path.GetFullPath(engineExePath);
            if (Path.GetFileName(path) is not ("MirrorDeck.Engine.exe" or "MirrorDeck.App.exe")) return false;
            var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
            var script = "$ErrorActionPreference='Stop'; " +
                $"$id='MirrorDeck-{id}'; " +
                "foreach ($proto in 'TCP','UDP') { $n=$id+'-'+$proto; " +
                "if (Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue) { Remove-NetFirewallRule -Name $n | Out-Null }}";
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var psi = new ProcessStartInfo(shell)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySetPrivateNetworkProfile()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            const string script = "$ErrorActionPreference='Stop'; " +
                "Get-NetConnectionProfile | Where-Object NetworkCategory -eq Public | Set-NetConnectionProfile -NetworkCategory Private";
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var psi = new ProcessStartInfo(shell)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
            return p is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }

    public static (IReadOnlyList<int> Tcp, IReadOnlyList<int> Udp) FindBusyPorts(IReadOnlyList<int> tcpPorts, IReadOnlyList<int> udpPorts)
    {
        try
        {
            var props = IPGlobalProperties.GetIPGlobalProperties();
            var tcpActive = props.GetActiveTcpListeners().Select(e => e.Port).ToHashSet();
            var udpActive = props.GetActiveUdpListeners().Select(e => e.Port).ToHashSet();
            return (
                tcpPorts.Where(tcpActive.Contains).Distinct().Order().ToArray(),
                udpPorts.Where(udpActive.Contains).Distinct().Order().ToArray()
            );
        }
        catch
        {
            return ([], []);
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

    public static bool PrivateProfilesOnly(IEnumerable<int> categories)
    {
        bool any = false;
        foreach (int category in categories)
        {
            if (category != 1) return false;
            any = true;
        }
        return any;
    }

    public static bool CanReceive() => OperatingSystem.IsWindows() && !DetectPublicNetworkProfile();

    [SupportedOSPlatform("windows")]
    private static bool DetectPublicNetworkProfile()
    {
        // NLM exposes all connected networks. Reject unknown, public and mixed profiles.
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (type == null) return true;
            dynamic manager = Activator.CreateInstance(type)!;
            try
            {
                var profiles = new List<int>();
                foreach (dynamic network in manager.GetNetworks(1))
                    profiles.Add((int)network.GetCategory());
                return !PrivateProfilesOnly(profiles);
            }
            finally { Marshal.FinalReleaseComObject(manager); }
        }
        catch { return true; }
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
