using System.Diagnostics;
using MirrorDeck.Core;

namespace MirrorDeck.Platform.Windows;

public sealed class WindowsPlatform : IPlatform
{
    public string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorDeck");
    public string DataPath => ConfigPath;
    public IDeviceStore Devices() => new TrustStore(DataPath);
    public bool CustomTitleBar => true;
    public bool PrivateNetwork => NetworkDiagnostics.CanReceive();
    private static string Host => Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Receiver.exe");
    public bool Available => File.Exists(Host) && File.Exists(Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Native.dll"));
    public bool CanCapture => Available;

    private static Process Launch(string? option)
    {
        var start = new ProcessStartInfo(Host) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        if (option != null) start.ArgumentList.Add(option);
        return Process.Start(start) ?? throw new IOException();
    }

    public async Task<bool> SmartViewAsync()
    {
        if (!Available) return false;
        using var process = Launch("--smart-view-probe");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); return false; }
        return process.ExitCode == 0;
    }

    public async Task OpenAsync(ReceiverAction action)
    {
        using var process = Launch(action switch
        {
            ReceiverAction.AirPlay => "--receive-airplay",
            ReceiverAction.Hdmi => "--capture",
            ReceiverAction.Android => "--android",
            ReceiverAction.SmartView => "--receive-smart",
            ReceiverAction.Minimized => "--minimized",
            _ => null
        });
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new IOException();
    }
}
