using MirrorDeck.Core;

namespace MirrorDeck.Platform.Windows;

public sealed class WindowsTools(string directory) : IToolLocator
{
    public Tools? Find(AppSettings preferences)
    {
        var package = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64
            ? "scrcpy-winarm64-v5.1" : "scrcpy-win64-v5.1";
        string Pick(string? custom, string file) => string.IsNullOrWhiteSpace(custom)
            ? Path.Combine(directory, "tools", package, file) : custom.Trim();
        var adb = Pick(preferences.AdbPath, "adb.exe");
        var scrcpy = Pick(preferences.ScrcpyPath, "scrcpy.exe");
        return new[] { adb, scrcpy }.All(p => Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\") && File.Exists(p))
            ? new Tools(adb, scrcpy) : null;
    }

    public Task InstallAsync(CancellationToken token) => new AndroidTools(directory).InstallAsync(token);
}
