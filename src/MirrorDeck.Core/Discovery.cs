using System.Net;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public enum CastError { None, Unauthorized, Offline, Missing, Busy, Permission, Version, Failed, Unsafe, PairAgain, Crop, Restore }
public sealed class CastException(CastError reason) : Exception
{
    public CastError Reason { get; } = reason;
}

public interface IDeviceDiscovery
{
    Task<List<AndroidTarget>> List(CancellationToken token);
    Task<int?> Battery(AndroidTarget device, CancellationToken token);
}

public sealed class Discovery(Tools tools, IProcessRunner runner, Func<bool> privateNetwork) : IDeviceDiscovery
{
    private string? temporary;
    private string? original;

    public static CastError Error(string text, int exit)
    {
        string msg = text.ToLowerInvariant();
        if (msg.Contains("unauthorized") || msg.Contains("not authorized")) return CastError.Unauthorized;
        if (msg.Contains("no permissions") || msg.Contains("permission denied")) return CastError.Permission;
        if (msg.Contains("offline")) return CastError.Offline;
        if (msg.Contains("no device") || msg.Contains("could not find any") || msg.Contains("not found")) return CastError.Missing;
        if (msg.Contains("busy") || msg.Contains("already in use")) return CastError.Busy;
        return exit == 0 ? CastError.None : CastError.Failed;
    }

    private async Task<string> Adb(CancellationToken token, params string[] args)
    {
        var result = await runner.Run(tools.Adb, args, token);
        if (result.Exit != 0) throw new CastException(Error(result.Text, result.Exit));
        return result.Text;
    }

    public async Task<List<AndroidTarget>> List(CancellationToken token)
    {
        var raw = await Adb(token, "devices", "-l");
        var devices = AdbDevices.ParseDevices(raw);
        if (devices.Count == 0 && raw.Contains("no permissions")) throw new CastException(CastError.Permission);
        var trusted = devices.Any(d => d.Wireless) && privateNetwork();
        if (devices.Count > 0 && devices.All(d => d.Wireless) && !trusted)
            throw new CastException(CastError.Unsafe);
        var allowed = devices.Where(d => !d.Wireless || (trusted && (d.Serial == temporary ||
            d.Serial.TrimEnd('.').EndsWith("._adb-tls-connect._tcp", StringComparison.Ordinal)))).ToList();
        if (devices.Count != 0 && allowed.Count == 0) throw new CastException(CastError.PairAgain);
        return allowed;
    }

    public async Task Require(AndroidTarget device, CancellationToken token)
    {
        var found = (await List(token)).FirstOrDefault(d => d.Serial == device.Serial);
        if (found == null || found.Model != device.Model) throw new CastException(CastError.Missing);
        if (!found.Authorized) throw new CastException(found.State == "offline" ? CastError.Offline : CastError.Unauthorized);
    }

    public async Task<int?> Battery(AndroidTarget device, CancellationToken token)
    {
        if (!device.Authorized) return null;
        var dump = await Adb(token, "-s", device.Serial, "shell", "dumpsys", "battery");
        var match = Regex.Match(dump, @"\blevel:\s*(\d+)");
        return int.TryParse(match.Groups[1].Value, out int level) && level <= 100 ? level : null;
    }

    public static bool PrivateAddress(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr) || addr.ToString() != ip) return false;
        return addr.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _];
    }

    public async Task Pair(string endpoint, string code, CancellationToken token)
    {
        var parts = endpoint.Split(':');
        if (parts.Length != 2 || !PrivateAddress(parts[0]) || !ushort.TryParse(parts[1], out var port) ||
            port == 0 || port.ToString() != parts[1] || !Regex.IsMatch(code, @"\A[0-9]{6}\z") || !privateNetwork())
            throw new CastException(CastError.Unsafe);
        var result = await runner.Run(tools.Adb, ["pair", endpoint], token, code);
        if (result.Exit != 0 || !result.Text.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase))
            throw new CastException(CastError.Failed);
    }

    public async Task<string> ListMdnsServices(CancellationToken token)
    {
        var result = await runner.Run(tools.Adb, ["mdns", "services"], token);
        return result.Exit == 0 ? result.Text : string.Empty;
    }

    public async Task PairQr(string endpoint, string password, CancellationToken token)
    {
        var parts = endpoint.Split(':');
        if (parts.Length != 2 || !PrivateAddress(parts[0]) || !ushort.TryParse(parts[1], out var port) ||
            port == 0 || port.ToString() != parts[1] ||
            string.IsNullOrWhiteSpace(password) || password.Length > 64 || password.Any(char.IsControl) || !privateNetwork())
            throw new CastException(CastError.Unsafe);
        var result = await runner.Run(tools.Adb, ["pair", endpoint], token, password);
        if (result.Exit != 0 || !result.Text.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase))
            throw new CastException(CastError.Failed);
    }

    public async Task PushFileAsync(AndroidTarget target, string localPath, string remotePath, CancellationToken token)
    {
        if (!File.Exists(localPath) || !remotePath.StartsWith(AndroidFileTransfer.RemoteDownloadsDir, StringComparison.Ordinal))
            throw new CastException(CastError.Failed);
        var result = await runner.RunWithTimeout(tools.Adb, ["-s", target.Serial, "push", localPath, remotePath], TimeSpan.FromSeconds(120), token);
        if (result.Exit != 0) throw new CastException(Error(result.Text, result.Exit));
    }

    public async Task InstallApkAsync(AndroidTarget target, string apkPath, CancellationToken token)
    {
        if (!File.Exists(apkPath) || !string.Equals(Path.GetExtension(apkPath), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new CastException(CastError.Failed);
        var result = await runner.RunWithTimeout(tools.Adb, ["-s", target.Serial, "install", "-r", apkPath], TimeSpan.FromSeconds(120), token);
        if (result.Exit != 0 || !result.Text.Contains("Success", StringComparison.OrdinalIgnoreCase))
            throw new CastException(Error(result.Text, result.Exit));
    }

    public async Task PushClipboardTextAsync(AndroidTarget target, string text, CancellationToken token)
    {
        string? quoted = AndroidClipboardHelper.BuildSingleQuotedShellArgument(text);
        if (quoted == null) throw new CastException(CastError.Failed);
        var result = await runner.Run(tools.Adb, ["-s", target.Serial, "shell", "cmd clipboard set-text " + quoted], token);
        if (result.Exit != 0) throw new CastException(Error(result.Text, result.Exit));
    }

    public async Task<(int Width, int Height)?> QueryDisplaySizeAsync(AndroidTarget target, CancellationToken token)
    {
        var result = await runner.Run(tools.Adb, ["-s", target.Serial, "shell", "wm", "size"], token);
        return result.Exit == 0 ? KeyMappingMath.ParseWmSize(result.Text) : null;
    }

    public async Task InjectTapAsync(AndroidTarget target, int x, int y, CancellationToken token)
    {
        if (x < 0 || y < 0) return;
        await runner.Run(tools.Adb, ["-s", target.Serial, "shell", "input", "tap", x.ToString(), y.ToString()], token);
    }

    public async Task<IReadOnlyList<CameraOption>> ListCamerasAsync(AndroidTarget target, CancellationToken token)
    {
        var result = await runner.Run(tools.Scrcpy, ["--serial=" + target.Serial, "--list-cameras"], token, adb: tools.Adb);
        return AndroidCameraTools.ParseCameras(result.Text);
    }

    public async Task Restart(CancellationToken token)
    {
        if (temporary != null) await Restore();
        await Adb(token, "kill-server");
        await Adb(token, "start-server");
    }

    public async Task<AndroidTarget> Wireless(AndroidTarget usb, CancellationToken token)
    {
        if (usb.Wireless || temporary != null || !privateNetwork()) throw new CastException(CastError.Unsafe);
        await Require(usb, token);
        var routes = await Adb(token, "-s", usb.Serial, "shell", "ip", "route");
        var ip = Regex.Match(routes, @"\bdev wlan\d+\b[^\r\n]*?\bsrc ([0-9.]+)").Groups[1].Value;
        if (!PrivateAddress(ip)) throw new CastException(CastError.Unsafe);
        var identity = (await Adb(token, "-s", usb.Serial, "shell", "getprop", "ro.serialno")).Trim();
        if (identity.Length < 3 || identity != usb.Serial) throw new CastException(CastError.Unsafe);
        original = usb.Serial;
        temporary = ip + ":5555";
        try
        {
            await Adb(token, "-s", usb.Serial, "tcpip", "5555");
            for (int i = 0; i < 4; i++)
            {
                await Task.Delay(700 * (i + 1), token);
                if (!privateNetwork()) break;
                if (!(await Adb(token, "connect", temporary)).Contains("connected to " + temporary)) continue;
                var item = (await List(token)).FirstOrDefault(d => d.Serial == temporary && d.Authorized);
                if (item == null) continue;
                if ((await Adb(token, "-s", temporary, "shell", "getprop", "ro.serialno")).Trim() == identity)
                    return item;
                break;
            }
            throw new CastException(CastError.Offline);
        }
        catch { await Restore(); throw; }
    }

    public void ConfirmRestarted() => temporary = original = null;
    public bool Temporary => temporary != null;
    public async Task Restore()
    {
        if (temporary == null) return;
        var address = temporary;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = deadline.Token;
        foreach (var id in new[] { address, original! })
        {
            try
            {
                if ((await Adb(token, "-s", id, "shell", "getprop", "ro.serialno")).Trim() != original) continue;
                await Adb(token, "-s", id, "usb");
                try { await Adb(token, "disconnect", address); } catch { }
                temporary = original = null;
                return;
            }
            catch { }
        }
        throw new CastException(CastError.Restore);
    }
}
