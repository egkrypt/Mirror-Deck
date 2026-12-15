using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using MirrorDeck.Core;

namespace MirrorDeck.Platform.Linux;

public sealed class LinuxTools(string data) : IToolLocator
{
    private const string Package = "scrcpy-linux-x86_64-v5.1";
    private const string Digest = "2baf9aa7ce484f23fea9acde48dc9d339a271c04ba36df301a6741ffa96e769e";
    private string DirectoryName => Path.Combine(data, "tools", Package);

    public Tools? Find(AppSettings preferences)
    {
        string? Pick(string? custom, string name)
        {
            var choices = string.IsNullOrWhiteSpace(custom)
                ? new[] { "/usr/bin/" + name, "/usr/local/bin/" + name, Path.Combine(DirectoryName, name) }
                : [custom.Trim()];
            return choices.FirstOrDefault(p => Path.IsPathFullyQualified(p) && File.Exists(p));
        }
        return Pick(preferences.AdbPath, "adb") is { } adb && Pick(preferences.ScrcpyPath, "scrcpy") is { } scrcpy
            ? new(adb, scrcpy) : null;
    }

    public async Task InstallAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsLinux() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException();
        var tools = Directory.CreateDirectory(Path.Combine(data, "tools"));
        var stage = tools.CreateSubdirectory(Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(stage.FullName, "tools.tar.gz");
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            using var source = await client.GetStreamAsync($"https://github.com/Genymobile/scrcpy/releases/download/v5.1/{Package}.tar.gz", token);
            await using var archive = File.Create(path);
            byte[] buffer = new byte[65536];
            int size;
            while ((size = await source.ReadAsync(buffer, token)) != 0)
            {
                if (archive.Length + size > 128 * 1024 * 1024) throw new InvalidDataException();
                await archive.WriteAsync(buffer.AsMemory(0, size), token);
            }
            archive.Position = 0;
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(archive, token), Convert.FromHexString(Digest)))
                throw new InvalidDataException();
            archive.Position = 0;
            using var gzip = new GZipStream(archive, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(gzip, stage.FullName, false, token);
            var folder = Path.Combine(stage.FullName, Package);
            foreach (string name in new[] { "adb", "scrcpy" })
                File.SetUnixFileMode(Path.Combine(folder, name), UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
            Directory.Move(folder, DirectoryName);
        }
        finally { stage.Delete(true); }
    }
}
