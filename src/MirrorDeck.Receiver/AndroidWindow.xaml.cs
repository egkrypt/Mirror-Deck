using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using MirrorDeck.Core;

namespace MirrorDeck.App;

internal partial class AndroidWindow : Window
{
    public event Action<AndroidTarget, bool>? Connected;
    public event Action? Disconnected;
    public string? ActiveId { get; private set; }
    public string? PreferredId { get; init; }
    private readonly AndroidTools tools;
    private readonly CancellationTokenSource lifetime = new();
    internal SessionManager Sessions { get; init; } = new();
    private Session<Process>? cast;
    internal bool OwnsRun(Guid runId) => cast?.RunId == runId;
    private Process? session => cast?.Window;
    private bool controlling;
    private string? moviePath;
    private readonly string preferencesPath;
    private readonly PlayerPreferences preferences;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetWindowText(nint hwnd, string text);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    private readonly HotkeyRegistry hotkeys;
    private void OnShortcut(object sender, KeyEventArgs e)
    {
        // Hotkey applies to this control panel. Typing in scrcpy always reaches Android.
        if (session == null) return;
        Key rawKey = e.Key == Key.System ? e.SystemKey : e.Key;
        string? normalized = KeyChord.NormalizeKey(rawKey.ToString());
        if (normalized == null) return;
        var mods = Keyboard.Modifiers;
        var chord = new KeyChord(normalized, mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt), mods.HasFlag(ModifierKeys.Shift));
        switch (hotkeys.Match(chord, isFullscreen: false, controllingDevice: controlling))
        {
            case HotkeyAction.ToggleHeader:
                ToggleName(sender, e);
                e.Handled = true;
                break;
            case HotkeyAction.TogglePin:
                TogglePin(sender, e);
                e.Handled = true;
                break;
        }
    }
    private void ToggleName(object sender, RoutedEventArgs e)
    {
        preferences.HeaderHidden = !preferences.HeaderHidden;
        ApplyViewer();
    }
    private void TogglePin(object sender, RoutedEventArgs e)
    {
        preferences.Pinned = !preferences.Pinned;
        ApplyViewer();
    }
    private void ApplyViewer()
    {
        if (session is not { HasExited: false } || session.MainWindowHandle == 0) return;
        var handle = session.MainWindowHandle;
        var name = (Targets.SelectedItem as AndroidTarget)?.Model ?? "Android";
        SetWindowText(handle, (preferences.HeaderHidden ? "" : $"Mirror Deck · {name} · ") +
            (controlling ? "PC is controlling this device" : "View only") + (moviePath == null ? "" : " · Recording"));
        SetWindowPos(handle, preferences.Pinned ? -1 : -2, 0, 0, 0, 0, 0x13);
        PinButton.Content = preferences.Pinned ? "Unpin" : "Pin";
        HeaderButton.Content = preferences.HeaderHidden ? "Show name (H)" : "Hide name (H)";
        preferences.Save(preferencesPath);
    }
    private CancellationTokenSource? controlLifetime;
    private bool busy;
    private bool closed;
    public AndroidWindow(string directory)
    {
        hotkeys = new HotkeyRegistry(new SettingsStore(directory).Load().Hotkeys);
        preferencesPath = Path.Combine(directory, "player.json");
        preferences = PlayerPreferences.Load(preferencesPath);
        tools = new AndroidTools(directory);
        InitializeComponent();
        Status.Text = tools.Installed ? "Connect the phone and select Refresh." : "Install the verified tools to continue.";
        Loaded += (_, _) =>
        {
            UpdateState();
            if (PreferredId != null && tools.Installed) RefreshClick(this, new RoutedEventArgs());
        };
        Closed += (_, _) => { closed = true; lifetime.Cancel(); Disconnect(); };
    }

    private void UpdateState()
    {
        if (closed || !IsLoaded) return;
        Setup.Visibility = tools.Installed ? Visibility.Collapsed : Visibility.Visible;
        Install.IsEnabled = !busy;
        Options.IsEnabled = tools.Installed && !busy && session == null;
        ViewerControls.Visibility = session == null ? Visibility.Collapsed : Visibility.Visible;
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
        if (PreferredId != null)
        {
            Targets.SelectedItem = devices.FirstOrDefault(d => d.LocalId == PreferredId);
            if (Targets.SelectedIndex < 0) Status.Text = "This device is offline. Connect the saved phone or select another one.";
        }
        else if (devices.Count == 1) Targets.SelectedIndex = 0;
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
        moviePath = null;
        if (SaveMovie.IsChecked == true)
        {
            var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos)) throw new IOException("Videos folder unavailable.");
            moviePath = Path.Combine(Directory.CreateDirectory(Path.Combine(videos, "MirrorDeck")).FullName,
                $"Android-{DateTime.Now:yyyyMMdd-HHmmss-fff}.mp4");
            SaveMovie.IsChecked = false;
        }
        var run = Sessions.TryStart<Process>(d.LocalId, SessionKind.Android, d.Model,
            new SessionOptions(Control: controlling), moviePath != null);
        if (run == null) { Status.Text = "Disconnect the current device first."; return; }
        cast = run;
        Process worker;
        try { worker = await tools.StartAsync(d, controlling, preferences.Pinned, moviePath, lifetime.Token); }
        catch { Disconnect(); throw; }
        controlLifetime = new CancellationTokenSource();
        run.Window = worker;
        if (closed) { cast = run; Disconnect(); worker.Dispose(); return; }
        _ = ObserveAsync(worker, d);
    });

    private async Task ObserveAsync(Process worker, AndroidTarget target)
    {
        try
        {
            for (int i = 0; i < 150 && worker == session && !worker.HasExited; ++i)
            {
                worker.Refresh();
                if (worker.MainWindowHandle != 0)
                {
                    ApplyViewer();
                    cast?.Connected();
                    ActiveId = target.LocalId;
                    Connected?.Invoke(target, Remember.IsChecked == true);
                    Remember.IsChecked = false;
                    Status.Text = controlling ? "Disconnect stops control. Revoke debugging access on the phone to forget this PC." : "Mirroring · View only";
                    break;
                }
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
        cast?.Dispose();
        cast = null;
        if (worker != null && !worker.HasExited)
        {
            try { if (!worker.CloseMainWindow() || !worker.WaitForExit(3000)) worker.Kill(); }
            catch (InvalidOperationException) { }
        }
        if (ActiveId != null) { ActiveId = null; Disconnected?.Invoke(); }
        Status.Text = "Disconnected.";
        UpdateState();
    }
}
