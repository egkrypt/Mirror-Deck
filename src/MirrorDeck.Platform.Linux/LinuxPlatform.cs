using System.Diagnostics;
using System.Runtime.InteropServices;
using MirrorDeck.Core;

namespace MirrorDeck.Platform.Linux;

public sealed class LinuxPlatform : IPlatform, IAutoStart
{
    private static string Xdg(string key, string fallback)
    {
        var configured = Environment.GetEnvironmentVariable(key);
        return !string.IsNullOrEmpty(configured) && Path.IsPathFullyQualified(configured)
            ? configured : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback);
    }

    public string ConfigPath => Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "MirrorDeck");
    public string DataPath => Path.Combine(Xdg("XDG_DATA_HOME", ".local/share"), "MirrorDeck");
    public bool CustomTitleBar => false;
    public bool Available => false;
    public bool CanCapture => false;
    public bool PrivateNetwork => false;
    public Task<bool> SmartViewAsync() => Task.FromResult(false);
    public Task OpenAsync(ReceiverAction action) => throw new PlatformNotSupportedException();
    public IDeviceStore Devices() => new LinuxDevices(DataPath);

    private static string Entry => Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "autostart", "mirrordeck.desktop");
    public bool Enabled
    {
        get => File.Exists(Entry);
        set
        {
            if (!value) { File.Delete(Entry); return; }
            var path = Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath!;
            if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(['"', '\n', '\r', '\\', '$', '`', '%']) >= 0)
                throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
            File.WriteAllText(Entry, $"[Desktop Entry]\nType=Application\nName=Mirror Deck\nExec=\"{path}\"\nTerminal=false\n");
        }
    }

    [DllImport("libc", EntryPoint = "kill")]
    private static extern int Signal(int pid, int signal);
    public static void Interrupt(Process process) => Signal(process.Id, 2);

    public async Task InstallUsbRule(IProcessRunner runner, CancellationToken token)
    {
        using var stream = typeof(LinuxPlatform).Assembly.GetManifestResourceStream("Quest.rules")!;
        using var reader = new StreamReader(stream);
        string rule = (await reader.ReadToEndAsync(token)).Trim();
        var result = await runner.Run("/usr/bin/pkexec", ["/usr/bin/tee", "/etc/udev/rules.d/70-mirrordeck-quest.rules"], token, rule);
        if (result.Exit != 0) throw new IOException();
    }
}
