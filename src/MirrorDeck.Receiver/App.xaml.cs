using System.IO;
using System.Windows;
using MirrorDeck.Core;

namespace MirrorDeck.App;

public partial class App : Application
{
    // The installer checks this handle before replacing or uninstalling running files.
    private readonly Mutex installationLock = new(false, @"Local\MirrorDeck.KryptTechnologies.Running");

    internal bool Embedded { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Embedded) return;

        if (e.Args is ["--smart-view-probe"])
        {
            var cap = MirrorDeck.Miracast.MiracastController.InspectCapability();
            Shutdown(cap.IsSupported && !cap.HasExternalConflict ? 0 : 1);
            return;
        }

        if (e.Args is ["--miracast-status", var reportPath])
        {
            File.WriteAllText(reportPath, MiracastProbe.Read().Report);
            Shutdown();
            return;
        }
        if (e.Args is ["--miracast-session-test", var sessionReportPath])
        {
            RunMiracastSessionTest(sessionReportPath);
            return;
        }
        if (e.Args is ["--engine-recovery-test", var recoveryReportPath])
        {
            RunEngineRecoveryTest(recoveryReportPath);
            return;
        }

        var settingsStore = new SettingsStore();
        var settings = settingsStore.Load();
        if (e.Args is ["--receive-airplay"]) settings.AirPlayEnabled = true;
        if (e.Args is ["--receive-smart"]) settings.MiracastEnabled = true;
        ThemeManager.ApplyToApp(settings.Theme);

        bool headlessTest = e.Args.Length > 0 && e.Args[0] is "--smoke" or "--play-test";
        var window = new MainWindow(settingsStore, settings, startReceivers: !headlessTest);

        if (e.Args is ["--android"]) window.ContentRendered += (_, _) => window.OpenAndroidPanel();
        if (e.Args is ["--capture"]) window.ContentRendered += (_, _) => window.OpenCapture();
        if (e.Args is ["--smoke"])
        {
            window.ContentRendered += (_, _) => Shutdown();
        }
        else if (e.Args is ["--play-test", var mediaPath])
        {
            window.ContentRendered += (_, _) => window.OpenLocalVideo(mediaPath);
        }
        else if (e.Args is ["--play-test", var input, var output])
        {
            window.ContentRendered += (_, _) => window.OpenLocalVideo(input, message =>
            {
                File.WriteAllText(output, message);
                Shutdown(message.StartsWith("Playback failed.", StringComparison.Ordinal) ? 1 : 0);
            });
        }

        if (e.Args is ["--minimized"])
        {
            window.WindowState = WindowState.Minimized;
            window.Show();
            window.Hide();
        }
        else
        {
            window.Show();
        }
    }

    private async void RunMiracastSessionTest(string reportPath)
    {
        try
        {
            File.WriteAllText(reportPath, await MiracastProbe.TestSessionAsync());
            Shutdown();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Shutdown(2);
        }
    }

    private async void RunEngineRecoveryTest(string reportPath)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int result = await CheckRecoveryAsync(reportPath);
        Shutdown(result);
    }

    private static async Task<int> CheckRecoveryAsync(string reportPath)
    {
        try
        {
            var dataDir = Path.Combine(Path.GetTempPath(), "MirrorDeck-RecoveryTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dataDir);
            var initialReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var crashed = false;

            await using var host = new EngineHost(dataDir);
            host.EventReceived += (_, ev) =>
            {
                if (ev.Type == "AirPlayStatus" && ev.Active && !crashed)
                    initialReady.TrySetResult(true);
                if (ev.Type == "EngineCrashed")
                    crashed = true;
                if (crashed && ev.Type == "AirPlayStatus" && ev.Active)
                    reconnected.TrySetResult(true);
            };

            bool started = await host.StartAsync("MirrorDeck-Recovery", [], new AudioSettingsDto(true, true, 0f, string.Empty));
            if (!started || host.ProcessId is not int firstPid)
            {
                File.WriteAllText(reportPath, "FAILED: initial engine start failed.");
                return 1;
            }

            var cfg = new AppSettings().ToAirPlayStartDto(loopbackOnly: true, suppressDiscovery: true);
            await host.StartAirPlayAsync(cfg);
            if (await Task.WhenAny(initialReady.Task, Task.Delay(TimeSpan.FromSeconds(5))) != initialReady.Task)
            {
                File.WriteAllText(reportPath, "FAILED: initial AirPlay start did not confirm.");
                return 1;
            }

            // Force-kill the worker process to verify live automatic crash recovery
            System.Diagnostics.Process.GetProcessById(firstPid).Kill();

            var done = await Task.WhenAny(reconnected.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            bool ok = done == reconnected.Task && host.ProcessId is int secondPid && secondPid != firstPid;
            File.WriteAllText(reportPath, ok
                ? $"PASSED: engine recovered automatically (pid {firstPid} -> {host.ProcessId}) and restored AirPlay."
                : "FAILED: engine did not recover within timeout.");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            File.WriteAllText(reportPath, $"FAILED: {ex.Message}");
            return 1;
        }
    }
}
