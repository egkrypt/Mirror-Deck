using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed record AndroidTarget(string Serial, string Model, string State, bool Wireless)
{
    public string LocalId => "android-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Serial)));
    public ReceiverMode Mode => Wireless ? ReceiverMode.AndroidWifi : ReceiverMode.AndroidUsb;
    public bool Authorized => State == "device";
    public override string ToString() => $"{Model}  ·  {(Wireless ? "Wi-Fi" : "USB")}  ·  {(Authorized ? "Ready" : State)}";
}

public sealed class AndroidTools(string dataDirectory)
{
    private static readonly bool Arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    private static readonly string Package = Arm ? "scrcpy-winarm64-v5.1" : "scrcpy-win64-v5.1";
    private static readonly string Digest = Arm
        ? "d8ef91552640f896fd79a8d09e0ed7b8dac7fc43263e26e4203b680c7a287ddc"
        : "c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4";
    private string Tools => Path.Combine(dataDirectory, "tools");
    private string Folder => Path.Combine(Tools, Package);
    public bool Installed => new[] { "adb.exe", "scrcpy.exe", "scrcpy-server" }.All(file => File.Exists(Path.Combine(Folder, file)));

    public async Task InstallAsync(CancellationToken token)
    {
        if (Installed) return;
        Directory.CreateDirectory(Tools);
        var staging = Directory.CreateTempSubdirectory(); // Archive stays separate from executable files.
        var archive = Path.Combine(staging.FullName, "tools.zip");
        var extracted = Directory.CreateDirectory(Path.Combine(Tools, Guid.NewGuid().ToString("N")));
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            using var source = await client.GetStreamAsync($"https://github.com/Genymobile/scrcpy/releases/download/v5.1/{Package}.zip", token);
            await using (var file = File.Create(archive))
            {
                byte[] block = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(block, token)) != 0)
                {
                    if (file.Length + read > 128 * 1024 * 1024) throw new InvalidDataException("Unexpected download size.");
                    await file.WriteAsync(block.AsMemory(0, read), token);
                }
                file.Position = 0;
                var hash = await SHA256.HashDataAsync(file, token);
                if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(Digest)))
                    throw new InvalidDataException("The scrcpy download failed verification.");
            }
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, extracted.FullName), token);
            token.ThrowIfCancellationRequested();
            Directory.Move(Path.Combine(extracted.FullName, Package), Folder);
        }
        finally
        {
            staging.Delete(true);
            extracted.Delete(true);
        }
    }

    public static List<AndroidTarget> ParseDevices(string response)
    {
        var result = new List<AndroidTarget>();
        foreach (string line in response.Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || fields[1] is not ("device" or "unauthorized" or "offline")) continue;
            string id = fields[0];
            if (!Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._:-]{0,180}\z") || id.StartsWith("emulator-")) continue;
            bool wireless = id.Contains(':') || id.Contains("._adb-tls-");
            var model = fields.FirstOrDefault(f => f.StartsWith("model:"))?[6..].Replace('_',' ') ?? "Android device";
            result.Add(new AndroidTarget(id, model, fields[1], wireless));
        }
        return result;
    }

    private ProcessStartInfo Command(string name, params string[] args)
    {
        if (!Installed) throw new InvalidOperationException("Get scrcpy first.");
        var start = new ProcessStartInfo(Path.Combine(Folder, name))
        {
            WorkingDirectory = Folder, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["ADB"] = Path.Combine(Folder, "adb.exe");
        start.Environment["SCRCPY_SERVER_PATH"] = Path.Combine(Folder, "scrcpy-server");
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    private Task<string> AdbAsync(CancellationToken token, params string[] args) =>
        RunAdbAsync(token, null, args);

    private async Task<string> RunAdbAsync(CancellationToken token, string? secret, params string[] args)
    {
        var command = Command("adb.exe", args);
        command.RedirectStandardInput = secret != null;
        using var process = Process.Start(command) ?? throw new IOException("ADB did not start.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            if (secret != null)
            {
                await process.StandardInput.WriteLineAsync(secret);
                process.StandardInput.Close();
            }
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var errors = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            await errors;
            if (process.ExitCode != 0) throw new IOException("ADB could not complete the request. Check the connection and approval.");
            return await output;
        }
        catch
        {
            if (!process.HasExited) process.Kill();
            throw;
        }
    }

    public static bool ValidPairing(string endpoint, string code)
    {
        var pair = endpoint.Split(':');
        return pair.Length == 2 && System.Net.IPAddress.TryParse(pair[0], out var ip) &&
            ip.ToString() == pair[0] && NetworkDiagnostics.IsPrivateIpv4(pair[0]) && !pair[0].StartsWith("169.254.") &&
            ushort.TryParse(pair[1], out ushort port) && port > 0 && port.ToString() == pair[1] &&
            Regex.IsMatch(code, @"\A[0-9]{6}\z");
    }

    public async Task PairAsync(string endpoint, string code, CancellationToken token)
    {
        if (!ValidPairing(endpoint, code)) throw new ArgumentException("Enter the private IP and pairing port shown on your phone, and its six-digit code.");
        if (NetworkDiagnostics.Inspect(false, false).IsPublicNetworkProfile)
            throw new InvalidOperationException("Pair on a trusted Private network.");
        // Keep the pairing code out of the command line, settings and diagnostics.
        var result = await RunAdbAsync(token, code, "pair", endpoint);
        if (!result.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Pairing failed. Get a fresh code and check the pairing port.");
    }

    public static bool Supported(AndroidTarget device) => !device.Wireless ||
        device.Serial.TrimEnd('.').EndsWith("._adb-tls-connect._tcp", StringComparison.Ordinal);

    public async Task<List<AndroidTarget>> ListAsync(CancellationToken token)
    {
        var devices = ParseDevices(await AdbAsync(token, "devices", "-l"));
        bool wireless = devices.Any(d => d.Wireless) && !NetworkDiagnostics.Inspect(false, false).IsPublicNetworkProfile;
        return devices.Where(d => Supported(d) && (wireless || !d.Wireless)).ToList();
    }

    public static string[] MirrorArguments(AndroidTarget target, bool control)
    {
        if (!Supported(target) || !target.Authorized) throw new InvalidOperationException("Device approval required.");
        var args = new List<string> { "--serial=" + target.Serial, "--window-title=Mirror Deck · Android · " +
            (control ? "PC is controlling this device" : "View only") };
        if (control) args.AddRange(["--keyboard=sdk", "--mouse=sdk", "--shortcut-mod=lalt"]);
        else args.Add("--no-control");
        return args.ToArray();
    }

    public async Task NavigateAsync(AndroidTarget target, string key, CancellationToken token)
    {
        if (!Supported(target) || !target.Authorized || key is not ("3" or "4" or "187"))
            throw new ArgumentException("Unrecognized navigation action.");
        await AdbAsync(token, "-s", target.Serial, "shell", "input", "keyevent", key);
    }

    public async Task<Process> StartAsync(AndroidTarget device, bool control, bool pin, string? recording, CancellationToken token)
    {
        if (!device.Authorized || !(await ListAsync(token)).Contains(device))
            throw new InvalidOperationException("Unlock the phone, approve this PC, then refresh.");
        token.ThrowIfCancellationRequested();
        var start = Command("scrcpy.exe", MirrorArguments(device, control));
        if (pin) start.ArgumentList.Add("--always-on-top");
        if (recording != null) start.ArgumentList.Add("--record=" + recording);
        var process = Process.Start(start) ?? throw new IOException("scrcpy could not start.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }
}
