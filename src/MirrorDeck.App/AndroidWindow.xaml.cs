using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using MirrorDeck.Core;

namespace MirrorDeck.App;

internal partial class AndroidWindow : Window
{
    private readonly AndroidTools tools;
    private readonly CancellationTokenSource lifetime = new();
    private Process? session;
    private bool busy;
    private bool closed;
    public AndroidWindow(string directory)
    {
        tools = new AndroidTools(directory);
        InitializeComponent();
        Status.Text = tools.Installed ? "Connect the phone and select Refresh." : "Install the verified tools to continue.";
        Loaded += (_, _) => UpdateState();
        Closed += (_, _) => { closed = true; lifetime.Cancel(); Disconnect(); };
    }

    private void UpdateState()
    {
        if (closed || !IsLoaded) return;
        Setup.Visibility = tools.Installed ? Visibility.Collapsed : Visibility.Visible;
        Install.IsEnabled = !busy;
        Options.IsEnabled = tools.Installed && !busy && session == null;
        Start.Visibility = session == null ? Visibility.Visible : Visibility.Collapsed;
        Stop.Visibility = session != null ? Visibility.Visible : Visibility.Collapsed;
        Start.IsEnabled = Options.IsEnabled && Targets.SelectedItem is AndroidTarget { Authorized: true };
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (busy || closed) return;
        busy = true;
        UpdateState();
        try { await action(); }
        catch (OperationCanceledException) { Status.Text = "Request timed out. Check the connection and retry."; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { busy = false; UpdateState(); }
    }

    private async void InstallClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        Status.Text = "Downloading and verifying scrcpy…";
        await tools.InstallAsync(lifetime.Token);
        Status.Text = "Ready. Connect the phone and select Refresh.";
    });
    private async void RefreshClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        Status.Text = "Looking for Android devices…";
        Targets.ItemsSource = null;
        var devices = await tools.ListAsync(lifetime.Token);
        Targets.ItemsSource = devices;
        Status.Text = devices.Count == 0 ? "No USB phone found. Check the data cable and Samsung USB driver." : "Choose a phone.";
        if (devices.Count == 1) Targets.SelectedIndex = 0;
    });
    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Targets.SelectedItem is AndroidTarget d)
            Status.Text = d.Authorized ? "Ready. Mirroring opens in a separate scrcpy window." : "Unlock the phone, approve USB debugging and refresh.";
        UpdateState();
    }

    private async void StartClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (Targets.SelectedItem is not AndroidTarget d || session != null) return;
        Status.Text = "Starting scrcpy…";
        var worker = await tools.StartAsync(d, lifetime.Token);
        session = worker;
        if (closed) { Disconnect(); return; }
        _ = ObserveAsync(worker);
    });

    private async Task ObserveAsync(Process worker)
    {
        try
        {
            for (int i = 0; i < 150 && worker == session && !worker.HasExited; ++i)
            {
                worker.Refresh();
                if (worker.MainWindowHandle != 0) { Status.Text = "Mirroring · View only"; break; }
                await Task.Delay(100);
            }
            if (worker == session && !worker.HasExited && worker.MainWindowHandle == 0)
            {
                Disconnect();
                Status.Text = "No picture window opened. Check the cable and phone approval.";
            }
            await worker.WaitForExitAsync();
            if (worker != session) return;
            session = null;
            Status.Text = worker.ExitCode == 0 ? "Disconnected." : "Connection lost. Check the phone, refresh and try again.";
            UpdateState();
        }
        finally { worker.Dispose(); }
    }

    private void StopClick(object sender, RoutedEventArgs e) => Disconnect();
    private void Disconnect()
    {
        var worker = session;
        session = null;
        if (worker != null && !worker.HasExited)
        {
            try { if (!worker.CloseMainWindow() || !worker.WaitForExit(1500)) worker.Kill(); }
            catch (InvalidOperationException) { }
        }
        Status.Text = "Disconnected.";
        UpdateState();
    }
}
