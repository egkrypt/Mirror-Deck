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
    private bool controlling;
    private CancellationTokenSource? controlLifetime;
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
        Navigation.Visibility = session != null && controlling ? Visibility.Visible : Visibility.Collapsed;
        Options.Visibility = session == null ? Visibility.Visible : Visibility.Collapsed;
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
    private async void PairClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var code = Code.Password;
        Code.Clear();
        Status.Text = "Pairing securely…";
        await tools.PairAsync(Address.Text.Trim(), code, lifetime.Token);
        Address.Clear();
        Status.Text = "Paired. Wait a few seconds and refresh. Keep wireless debugging enabled while connected.";
    });

    private async void NavigateClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (session is not { HasExited: false } || !controlling || controlLifetime == null ||
            sender is not Button { Tag: string key } || Targets.SelectedItem is not AndroidTarget target) return;
        await tools.NavigateAsync(target, key, controlLifetime.Token);
    });

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        Status.Text = "Looking for Android devices…";
        Targets.ItemsSource = null;
        var devices = await tools.ListAsync(lifetime.Token);
        Targets.ItemsSource = devices;
        Status.Text = devices.Count == 0 ? "No phone found. Check the cable and USB driver or refresh after wireless pairing." : "Choose a phone.";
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
        controlling = AllowControl.IsChecked == true;
        AllowControl.IsChecked = false;
        var worker = await tools.StartAsync(d, controlling, lifetime.Token);
        controlLifetime = new CancellationTokenSource();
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
                if (worker.MainWindowHandle != 0) { Status.Text = controlling ? "Disconnect stops control. Revoke debugging access on the phone to forget this PC." : "Mirroring · View only"; break; }
                await Task.Delay(100);
            }
            if (worker == session && !worker.HasExited && worker.MainWindowHandle == 0)
            {
                Disconnect();
                Status.Text = "No picture window opened. Check the cable and phone approval.";
            }
            await worker.WaitForExitAsync();
            if (worker != session) return;
            Disconnect();
            Status.Text = worker.ExitCode == 0 ? "Disconnected." : "Connection lost. Check the phone, refresh and try again.";
            UpdateState();
        }
        finally { worker.Dispose(); }
    }

    private void StopClick(object sender, RoutedEventArgs e) => Disconnect();
    private void Disconnect()
    {
        controlLifetime?.Cancel();
        controlLifetime?.Dispose();
        controlLifetime = null;
        controlling = false;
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
