using Avalonia.Threading;
using System.Diagnostics;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    internal static readonly bool loopbackTest = Environment.GetCommandLineArgs().Contains("--airplay-loopback-test");
    private static readonly bool testDiscovery = loopbackTest && Environment.GetCommandLineArgs().Contains("--discovery");
    private string appleState = "Off";
    private string? appleDetail;
    private bool stoppingReceiver;
    private bool AppleOn => appleState is "Ready" or "Connected" or "Starting";
#if WINDOWS
    private MirrorDeck.App.DesktopReceiver? receiver;
    private bool HasReceiver => receiver != null;
#else
    private bool HasReceiver => false;
#endif

    private void ReceiverState(string state, string? detail = null)
    {
        if (lifetime.IsCancellationRequested || state == "Off" && appleState == "Error") return;
        appleState = state;
        if (!model.Testing)
            model.Log.Info("airplay", "state", ("state", state), ("reason", state == "Error" ? detail ?? "AirPlayError" : "ok"));
        appleDetail = state switch
        {
            "Error" => T(detail ?? "AirPlayError"),
            "Ready" => T("AdvertisedName", detail ?? Settings.DisplayName),
            "Connected" => T("ConnectedName", detail ?? T("AirPlay")),
            _ => detail
        };
        RefreshTray();
        if (page == "Devices" && drawer == null) Refresh();
    }

    private async Task Receive(ReceiverAction action)
    {
        if (!Platform.Available) { Notify("Missing"); return; }
        if (busy || session != null || stoppingReceiver || appleState is "Starting" or "Stopping")
        {
            Notify("Busy");
            return;
        }
#if WINDOWS
        bool enable = !AppleOn;
        if (action == ReceiverAction.AirPlay)
        {
            CloseDetails();
            ReceiverState(enable ? "Starting" : "Stopping");
        }
        busy = true;
        try
        {
            if (receiver == null)
            {
                receiver = new(Settings, loopbackTest ? Path.Combine(Path.GetTempPath(), "md-test-" + Guid.NewGuid()) : Platform.ConfigPath,
                    loopbackTest && !testDiscovery, loopbackTest ? null : Platform.Devices() as TrustStore, sessions);
                receiver.Changed += (state, detail) => Dispatcher.UIThread.Post(() => ReceiverState(state, detail));
                receiver.SessionsChanged += () => Dispatcher.UIThread.Post(RefreshTray);
            }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(9));
            await receiver.Execute(action, enable, deadline.Token).WaitAsync(deadline.Token);
        }
        catch (Exception ex)
        {
            if (action == ReceiverAction.AirPlay)
                ReceiverState("Error", ex is OperationCanceledException ? "ReceiverTimeout" : "AirPlayError");
            else Notify("AirPlayError");
            if (loopbackTest) throw;
        }
        finally { busy = false; }
#else
        await Task.CompletedTask;
#endif
    }

    private async Task CloseReceiver()
    {
#if WINDOWS
        try { if (receiver != null) await receiver.Shutdown().WaitAsync(TimeSpan.FromSeconds(7)); }
        catch { if (loopbackTest) throw; }
        finally { receiver = null; }
#else
        await Task.CompletedTask;
#endif
    }

    internal void HandleCommand(string command)
    {
        if (lifetime.IsCancellationRequested) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (command == "--toggle-airplay") _ = Receive(ReceiverAction.AirPlay);
        else if (command == "--settings") Go("Settings");
        else if (command == "--fix-connection") FixConnection(false);
        else if (command == "--recordings") TrayOpenRecordingsFolder();
    }

    private async Task TestReceiver()
    {
        var pid = Environment.ProcessId;
        if (testDiscovery)
        {
            Settings.DisplayName = "Mirror Deck Test";
            Settings.AskEveryTime = true;
        }
        var watch = Stopwatch.StartNew();
        var command = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        command.ArgumentList.Add("--airplay-loopback-test");
        command.ArgumentList.Add("--settings");
        using (var second = MirrorDeck.Platform.Windows.ChildJob.Start(command))
        {
            await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(7));
            await Task.Delay(100);
            if (second.ExitCode != 0 || page != "Settings") throw new InvalidOperationException("IPC activation failed.");
        }
        Go("Devices");
        for (int i = 0; i < (testDiscovery ? 2 : 20); ++i)
        {
            await Receive(ReceiverAction.AirPlay);
            await Task.Delay(100);
            if (testDiscovery) Console.WriteLine($"Private LAN {appleState} after {watch.ElapsedMilliseconds} ms");
            if (appleState != (i % 2 == 0 ? "Ready" : "Off") || !IsVisible || Environment.ProcessId != pid)
                throw new InvalidOperationException($"Toggle {i + 1}: {appleState}");
            foreach (var name in new[] { "MirrorDeck.App", "MirrorDeck.Receiver", "MirrorDeck.Engine" })
            {
                var processes = Process.GetProcessesByName(name);
                try
                {
                    if (processes.Any(p => p.Id != pid)) throw new InvalidOperationException("Duplicate process " + name);
                }
                finally { foreach (var p in processes) p.Dispose(); }
            }
        }
        await CloseReceiver();
        if (!testDiscovery) Console.WriteLine($"10 AirPlay loopback cycles passed in {watch.ElapsedMilliseconds} ms.");
        Close();
    }
}
