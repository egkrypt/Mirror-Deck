using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using MirrorDeck.Core;
using MirrorDeck.Miracast;

namespace MirrorDeck.App;

public partial class MainWindow : Window
{
    private readonly SessionHistory history;
    private readonly SettingsStore settingsStore;
    private readonly AppSettings settings;
    private readonly TrustStore trustStore;
    private readonly EngineHost engineHost;
    private readonly AppLog log;
    private readonly MiracastController miracast = new();
    private readonly bool startReceivers;

    private TrayIconService? trayIcon;
    private readonly SessionManager sessions;
    private Session<PlayerWindow>? live;
    private PlayerWindow? activePlayer => live?.Window;
    private CleanFeedWindow? cleanFeedWindow;
    private string activeDeviceName = string.Empty;
    private AndroidWindow? android;
    private WiredCaptureWindow? wiredCaptureWindow;
    private ApprovalDialog? activePinDialog;
    private ReceiverMode? activeMode;
    private string? activeId;
    private int sessionVersion;
    private bool mirroringAvailable;
    private bool closing;
    private bool firstVideo;
    private bool loadingUi = true;
    private bool receiversPaused;
    private string airplayStatusSummary = "Stopped";
    private string miracastReportCache = string.Empty;
    private NetworkSnapshot? lastNetworkSnapshot;

    public MainWindow() : this(new SettingsStore(), new SettingsStore().Load(), startReceivers: true)
    {
    }

    public MainWindow(SettingsStore settingsStore, AppSettings settings, bool startReceivers, bool embedded = false, TrustStore? sharedTrust = null, SessionManager? sharedSessions = null)
    {
        this.settingsStore = settingsStore;
        log = new AppLog(settingsStore.DataDirectory);
        sessions = sharedSessions ?? new();
        history = new SessionHistory(settingsStore.DataDirectory);
        this.settings = settings;
        this.startReceivers = startReceivers;
        trustStore = sharedTrust ?? new TrustStore(settingsStore.DataDirectory);
        this.embedded = embedded;
        engineHost = new EngineHost(settingsStore.DataDirectory, embedded);

        InitializeComponent();

        engineHost.EventReceived += OnEngineEvent;
        engineHost.HostStateChanged += OnEngineHostStateChanged;
        miracast.ConnectionRequested += OnMiracastConnectionRequested;
        miracast.SessionStarted += OnMiracastSessionStarted;
        miracast.StreamNegotiated += OnMiracastStreamNegotiated;
        miracast.FrameReady += OnMiracastFrameReady;
        miracast.SessionEnded += OnMiracastSessionEnded;
        miracast.StatusChanged += (_, msg) => Dispatcher.Invoke(() => MiracastCardStatus.Text = msg);

        SourceInitialized += (_, _) => ThemeManager.ApplyWindowBackdrop(this, settings.Theme);
        if (!embedded) Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        PopulateUiFromSettings();
        loadingUi = false;

        Guide.Visibility = settings.GuideDismissed ? Visibility.Collapsed : Visibility.Visible;

        trayIcon = new TrayIconService(this);
        trayIcon.OpenRequested += (_, _) => RestoreFromTray();
        trayIcon.TogglePauseRequested += async (_, _) => await TogglePauseReceivingAsync();
        trayIcon.DisconnectRequested += async (_, _) => await DisconnectActiveSessionAsync();
        trayIcon.QuitRequested += (_, _) => Close();

        await RefreshDiagnosticsAsync();

        if (startReceivers)
        {
            networkWatch.Tick += CheckNetwork;
            networkWatch.Start();
            await StartLiveReceiversAsync();
        }
        else
        {
            AirPlayCardStatus.Text = "Idle (test mode)";
        }
    }

    private void PopulateUiFromSettings()
    {
        HeaderDisplayNameBox.Text = settings.DisplayName;
        SettingsDisplayNameBox.Text = settings.DisplayName;
        UpdateGuides();

        AirPlayCardToggle.IsChecked = settings.AirPlayEnabled;
        MiracastCardToggle.IsChecked = settings.MiracastEnabled;
        StartWithWindowsToggle.IsChecked = StartupManager.IsEnabled();

        SelectComboByTag(ThemeCombo, settings.Theme.ToString());
        SelectComboByTag(PresetCombo, settings.Preset.ToString());
        SelectComboByTag(ResolutionCombo, $"{settings.MaxWidth}x{settings.MaxHeight}");
        SelectComboByTag(FpsCombo, settings.MaxFps.ToString());
        SelectComboByTag(ScalingCombo, settings.Scaling.ToString());
        SelectComboByTag(PinModeCombo, settings.AirPlayPinMode.ToString());
        SelectComboByTag(AirPlayAudioRouteCombo, settings.AirPlayAudioRoute.ToString());
        ShowMix();
        UpdateAirPlayAudioRouteHint();

        LowLatencyToggle.IsChecked = settings.LowLatency;
        ForceSwDecodeToggle.IsChecked = settings.ForceSoftwareDecode;
        AudioEnabledToggle.IsChecked = settings.AudioEnabled;
        AppleEnableToggle.IsChecked = settings.AirPlayEnabled;
        AllowH265Toggle.IsChecked = settings.AllowH265;
        AllowAudioOnlyToggle.IsChecked = settings.AirPlayAllowAudioOnly;
        AndroidEnableToggle.IsChecked = settings.MiracastEnabled;
        RequireApprovalToggle.IsChecked = settings.RequireApproval;
        AskEveryTimeToggle.IsChecked = settings.AskEveryTime;

        CustomQualityRow.Visibility = settings.Preset == QualityPreset.Custom ? Visibility.Visible : Visibility.Collapsed;
        ReducedMotionNote.Text = ThemeManager.IsReducedMotion
            ? "Windows Reduce Motion is active — animations are minimized automatically."
            : "Animations follow your Windows Animation Effects preference.";

        UpdateFooterSummary();
        RefreshTrustedDevicesList();
    }

    private void UpdateGuides()
    {
        string name = string.IsNullOrWhiteSpace(settings.DisplayName) ? Environment.MachineName : settings.DisplayName;
        AirPlayGuideText.Text = $"On iPhone, iPad or Mac, open Control Center → Screen Mirroring and select {name}.";
        if (mirroringAvailable || lastNetworkSnapshot == null)
            MiracastGuideText.Text = $"Open Smart View in Quick Settings on your Samsung phone and select {name}.";
    }

    private void UpdateFooterSummary()
    {
        FooterQualityText.Text = $"{settings.Preset} · {settings.MaxHeight}p · {settings.MaxFps} fps";
        FooterNetworkText.Text = lastNetworkSnapshot switch
        {
            null => "Checking network…",
            { IsPublicNetworkProfile: true } => "Public network",
            { PrimaryLanIpv4.Length: 0 } => "No local network",
            _ => "Local network"
        };
    }

    private void DismissGuide(object sender, RoutedEventArgs e)
    {
        Guide.Visibility = Visibility.Collapsed;
        settings.GuideDismissed = true;
        settingsStore.Save(settings);
    }

    private void ReopenGuide(object sender, RoutedEventArgs e)
    {
        HomeNavBtn.IsChecked = true;
        Guide.Visibility = Visibility.Visible;
        HomeView.ScrollToTop();
    }

    private void OnShowLive(object sender, RoutedEventArgs e) => activePlayer?.RestoreDevice();

    private async void OnDisconnectLive(object sender, RoutedEventArgs e) => await DisconnectActiveSessionAsync();

    private void AddHistory(string method)
    {
        try { history.Add(method); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppendLogLine("Could not save local history."); }
        if (HistoryNavBtn.IsChecked == true) ShowHistory();
    }

    private void ClearHistory(object sender, RoutedEventArgs e)
    {
        try { history.Clear(); ShowHistory(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, "History could not be cleared. Check folder permissions."); }
    }

    private void ShowHistory()
    {
        HistoryList.Children.Clear();
        foreach (var entry in history.Read())
        {
            var row = new DockPanel();
            var date = new TextBlock { Text = entry.Started.LocalDateTime.ToString("g"), Style = (Style)FindResource("Meta") };
            DockPanel.SetDock(date, Dock.Right);
            row.Children.Add(date);
            row.Children.Add(new TextBlock { Text = entry.Method, FontWeight = FontWeights.SemiBold });
            HistoryList.Children.Add(new Border { Style = (Style)FindResource("Panel"), Child = row, Margin = new Thickness(0,0,0,8) });
        }
        if (HistoryList.Children.Count == 0)
            HistoryList.Children.Add(new TextBlock { Text = "No sessions yet. Open Devices to start mirroring." });
    }

    private readonly System.Windows.Threading.DispatcherTimer networkWatch = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool checkingNetwork;
    private async void CheckNetwork(object? sender, EventArgs e)
    {
        if (closing || checkingNetwork || receiversPaused || !(settings.AirPlayEnabled || settings.MiracastEnabled)) return;
        checkingNetwork = true;
        try
        {
            if (await Task.Run(NetworkDiagnostics.CanReceive) || closing || receiversPaused) return;
            settings.AirPlayEnabled = settings.MiracastEnabled = false;
            AirPlayCardToggle.IsChecked = AppleEnableToggle.IsChecked = false;
            MiracastCardToggle.IsChecked = AndroidEnableToggle.IsChecked = false;
            activePinDialog?.Close();
            if (activeMode != null) CloseLivePlayer();
            miracast.Stop();
            await engineHost.StopAirPlayAsync();
            settingsStore.Save(settings);
            AirPlayCardStatus.Text = "Off · reconnect to a private network";
            MiracastCardStatus.Text = "Paused · private network required";
            Publish("Error", "PrivateRequired");
            await RefreshDiagnosticsAsync();
        }
        finally { checkingNetwork = false; }
    }

    private async Task StartAppleAsync()
    {
        if (!startReceivers || closing || receiversPaused || !settings.IsAirPlayReceiverActive || activeMode == ReceiverMode.Miracast) return;
        if (!NetworkDiagnostics.CanReceive())
        {
            AirPlayCardStatus.Text = "Paused · private network required";
            await engineHost.StopAirPlayAsync();
            return;
        }
        if (activeMode == ReceiverMode.AirPlay) CloseLivePlayer();
        var lan = NetworkDiagnostics.Inspect(false, false);
        if (!lan.HasActiveLan || lan.IsPublicNetworkProfile)
        {
            await engineHost.StopAirPlayAsync();
            AirPlayCardStatus.Text = "Waiting for a private LAN";
            return;
        }
        var bind = lan.Adapters.FirstOrDefault(a => !a.IsVirtual && a.IPv4 == settings.PreferredLanIpv4)?.IPv4 ?? lan.PrimaryLanIpv4;
        await engineHost.StartAirPlayAsync(ApplyAdvertisedDisplay(settings.ToAirPlayStartDto()) with { BindIpv4 = bind });
    }

    private AirPlayStartDto ApplyAdvertisedDisplay(AirPlayStartDto config)
    {
        if (!config.LoopbackOnly && settings.AirPlayPinMode == AirPlayPinMode.FixedPassword)
        {
            string pw = trustStore.GetAirPlayPassword();
            config = config with { Password = string.IsNullOrEmpty(pw) ? null : pw };
        }
        if (config.LoopbackOnly || !settings.AutoAdvertisedDisplay) return config;
        MonitorDescriptor? mon = null;
        if (activePlayer != null)
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(activePlayer).Handle;
            if (hwnd != 0) mon = MirrorDeck.Platform.Windows.MonitorEnumerator.GetMonitorForWindow(hwnd);
        }
        mon ??= MirrorDeck.Platform.Windows.MonitorEnumerator.FindOrPrimary(
            string.IsNullOrEmpty(settings.TargetMonitor) ? null : settings.TargetMonitor);
        var (w, h, fps) = DisplayProfile.ResolveAdvertisedDisplay(
            settings.AutoAdvertisedDisplay, mon, config.Video.MaxWidth, config.Video.MaxHeight, config.Video.MaxFps);
        return config with { Video = config.Video with { MaxWidth = w, MaxHeight = h, MaxFps = fps } };
    }

    private async Task StartLiveReceiversAsync()
    {
        bool ok = await engineHost.StartAsync(
            settings.DisplayName,
            trustStore.GetAirPlayPublicKeys(),
            settings.ToAudioSettingsDto());

        if (!ok)
        {
            AirPlayCardStatus.Text = "Engine unavailable";
            AirPlayMetaText.Text = "Ensure MirrorDeck.Native.dll is built and staged next to the app.";
            return;
        }

        await engineHost.RequestAudioDevicesAsync();

        if (settings.IsAirPlayReceiverActive && !receiversPaused)
        {
            await StartAppleAsync();
        }
        else
        {
            AirPlayCardStatus.Text = "Off";
        }

        if (settings.MiracastEnabled && mirroringAvailable && !receiversPaused)
        {
            var (started, msg) = await miracast.StartAsync(
                settings.DisplayName,
                settings.ToVideoSettingsDto(),
                settings.RequireApproval,
                settings.AskEveryTime,
                trustStore);
            if (!started)
            {
                MiracastDetailsText.Text = msg;
            }
        }
    }

    private async Task RefreshDiagnosticsAsync()
    {
        try { await ReadDiagnosticsAsync().WaitAsync(TimeSpan.FromSeconds(9)); }
        catch
        {
            lastNetworkSnapshot = null;
            MiracastCardStatus.Text = "Unavailable · check Wi-Fi and retry";
            DiagnosticsList.Children.Clear();
            DiagnosticsList.Children.Add(new TextBlock { Text = "Network checks failed. Check your adapter and retry." });
            FooterNetworkText.Text = "Network check failed";
        }
    }

    private async Task ReadDiagnosticsAsync()
    {
        var cap = await Task.Run(MiracastController.InspectCapability);
        miracastReportCache = cap.DiagnosticReport;
        MiracastCardStatus.Text = cap.IsSupported && !settings.MiracastEnabled ? "Off" : cap.StatusTitle;
        MiracastDetailsText.Text = cap.Detail;
        AndroidAdapterReport.Text = cap.DiagnosticReport.Trim();
        mirroringAvailable = cap.IsSupported && !cap.HasExternalConflict;
        AndroidEnableToggle.IsEnabled = MiracastCardToggle.IsEnabled = mirroringAvailable;
        AndroidEnableToggle.IsChecked = MiracastCardToggle.IsChecked = mirroringAvailable && settings.MiracastEnabled;
        MiracastCardStatus.SetResourceReference(ForegroundProperty, mirroringAvailable && settings.MiracastEnabled ? "SuccessBrush" : "TextSecondaryBrush");
        if (!mirroringAvailable)
        {
            MiracastCardStatus.Text = cap.HasExternalConflict ? "Receiver busy" : "Unavailable on this PC";
            MiracastGuideText.Text = "Windows can’t receive Smart View here. Use Connect Android with a USB data cable.";
            AndroidAdapterReport.Text = cap.Detail + "\n" + cap.DiagnosticReport.Trim();
        }
        else UpdateGuides();

        var net = await Task.Run(() => NetworkDiagnostics.Inspect(cap.IsSupported, cap.HasExternalConflict));
        lastNetworkSnapshot = net;
        UpdateFooterSummary();

        DiagnosticsList.Children.Clear();
        if (net.Issues.Count == 0)
        {
            DiagnosticsList.Children.Add(new TextBlock
            {
                Text = "✓ Local network looks healthy for AirPlay discovery.",
                Foreground = (Brush)FindResource("SuccessBrush"),
                FontSize = 13
            });
            return;
        }

        foreach (var issue in net.Issues)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("CardBgBrush"),
                BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = (CornerRadius)FindResource("Radius"),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var dock = new DockPanel();
            if (issue.Action != DiagnosticAction.None && !string.IsNullOrEmpty(issue.ActionLabel))
            {
                var btn = new Button
                {
                    Content = issue.ActionLabel,
                    Style = (Style)FindResource("SecondaryButton"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 0, 0)
                };
                var action = issue.Action;
                btn.Click += async (_, _) => await ExecuteDiagnosticActionAsync(action);
                DockPanel.SetDock(btn, Dock.Right);
                dock.Children.Add(btn);
            }

            var textStack = new StackPanel();
            textStack.Children.Add(new TextBlock { Text = issue.Title, FontWeight = FontWeights.SemiBold, FontSize = 13.5 });
            textStack.Children.Add(new TextBlock
            {
                Text = issue.Detail,
                FontSize = 12.5,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            dock.Children.Add(textStack);
            card.Child = dock;
            DiagnosticsList.Children.Add(card);
        }
    }

    private async Task ExecuteDiagnosticActionAsync(DiagnosticAction action)
    {
        switch (action)
        {
            case DiagnosticAction.SwitchNetworkToPrivate:
                await Task.Run(NetworkDiagnostics.TrySwitchActiveNetworksToPrivate);
                await RefreshDiagnosticsAsync();
                break;
            case DiagnosticAction.ConfigureFirewall:
                OnConfigureFirewallClick(this, new RoutedEventArgs());
                break;
            case DiagnosticAction.OpenProjectingSettings:
                OpenProjectingSettings();
                break;
        }
    }

    private void OnEngineHostStateChanged(object? sender, string state)
    {
        Dispatcher.Invoke(() =>
        {
            if (state.StartsWith("Reconnecting", StringComparison.Ordinal) || state.Contains("failed", StringComparison.OrdinalIgnoreCase))
            {
                EngineStatusBannerText.Text = state;
                EngineStatusBanner.Visibility = Visibility.Visible;
                AirPlayCardStatus.Text = state;
            }
            else
            {
                EngineStatusBanner.Visibility = Visibility.Collapsed;
            }
        });
    }

    private void OnEngineEvent(object? sender, EngineEvent ev)
    {
        Dispatcher.Invoke(async () =>
        {
            if (closing) return;
            EmbeddedEvent(ev);
            switch (ev.Type)
            {
                case "AirPlayStatus":
                    if (!ev.Active && activeMode == ReceiverMode.AirPlay) CloseLivePlayer();
                    airplayStatusSummary = ev.Active ? "Ready to connect" : (ev.Message ?? "Off");
                    AirPlayCardStatus.SetResourceReference(ForegroundProperty, ev.Active ? "SuccessBrush" : "TextPrimaryBrush");
                    AirPlayCardStatus.Text = airplayStatusSummary;
                    trayIcon?.UpdateState(activePlayer is not null, receiversPaused, airplayStatusSummary);
                    break;

                case "DiscoveryStatus":
                    AirPlayMetaText.Text = ev.Message ?? string.Empty;
                    break;

                case "ShowPin":
                    activePinDialog?.Close();
                    activePinDialog = new ApprovalDialog("Apple Device", string.Empty, "AirPlay", ev.Pin, pinOnly: true);
                    activePinDialog.Show();
                    break;

                case "ConnectionRequest":
                {
                    activePinDialog?.Close();
                    activePinDialog = null;
                    string devId = ev.DeviceId ?? string.Empty;
                    string devName = string.IsNullOrWhiteSpace(ev.DeviceName) ? "Apple Device" : ev.DeviceName;
                    var decision = AccessPolicy.Evaluate(
                        trustStore.IsBlocked(devId, ReceiverMode.AirPlay),
                        trustStore.IsTrusted(devId, ReceiverMode.AirPlay),
                        settings.AllowListOnly,
                        settings.AskEveryTime);
                    if (decision is AccessDecision.DenyBlocked or AccessDecision.DenyNotAllowed)
                    {
                        AppendLogLine(decision == AccessDecision.DenyBlocked ? "blocked_device_denied" : "allowlist_denied");
                        await engineHost.RespondConnectionAsync(devId, false, false);
                        break;
                    }
                    pendingRememberId = null;
                    var dialog = new ApprovalDialog(devName, ev.Model ?? string.Empty, "AirPlay");
                    dialog.ShowDialog();
                    if (dialog.Blocked)
                    {
                        trustStore.SetBlocked(devId, devName, ReceiverMode.AirPlay, true);
                        await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
                        RefreshTrustedDevicesList();
                        NotifySessionsChanged();
                    }
                    else if (dialog.Allowed && dialog.Remember)
                    {
                        pendingRememberId = devId;
                    }
                    await engineHost.RespondConnectionAsync(devId, dialog.Allowed, dialog.Remember);
                    break;
                }

                case "ClientRegistered":
                    if (!string.IsNullOrWhiteSpace(ev.PublicKey))
                    {
                        trustStore.TrustDevice(ev.DeviceId ?? string.Empty, ev.PublicKey, ev.DeviceName ?? "Apple Device", ReceiverMode.AirPlay);
                        RefreshTrustedDevicesList();
                    }
                    break;

                case "SessionStarted":
                    activePinDialog?.Close();
                    activePinDialog = null;
                    await OpenLivePlayerAsync(ev.DeviceId ?? string.Empty, ev.DeviceName ?? "Apple Device", ReceiverMode.AirPlay);
                    break;

                case "VideoSizeChanged":
                    if (activeMode == ReceiverMode.AirPlay) activePlayer?.UpdateVideoSize(ev.Width, ev.Height);
                    break;

                case "Stats":
                    if (ev.Stats is not null && activeMode == ReceiverMode.AirPlay)
                    {
                        if (!firstVideo && ev.Stats.FramesDecoded > 0)
                        {
                            firstVideo = true;
                            AppendLogLine($"First decode {ev.Stats.Width}x{ev.Stats.Height}, GPU={ev.Stats.HardwareDecode}.");
                        }
                        activePlayer?.UpdateStats(ev.Stats);
                    }
                    break;

                case "Recording":
                    live?.RecordingChanged(ev.Active);
                    activePlayer?.RecordingChanged(ev.Success, ev.Active);
                    NotifySessionsChanged();
                    break;

                case "ScreenshotSaved":
                    if (ev.Success && !string.IsNullOrWhiteSpace(ev.Message))
                    {
                        if (settings.CopyScreenshotsToClipboard)
                        {
                            try
                            {
                                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                                bmp.BeginInit();
                                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                                bmp.UriSource = new Uri(ev.Message);
                                bmp.EndInit();
                                bmp.Freeze();
                                Clipboard.SetImage(bmp);
                            }
                            catch { }
                        }
                        activePlayer?.ShowToast($"Saved screenshot: {Path.GetFileName(ev.Message)}", Path.GetDirectoryName(ev.Message));
                    }
                    else
                    {
                        activePlayer?.ShowToast("Screenshot failed.");
                    }
                    break;

                case "SessionEnded":
                    AppendLogLine($"[App] Session ended (code {ev.ExitCode}).");
                    if (activeMode == ReceiverMode.AirPlay && activeId == (ev.DeviceId ?? "")) CloseLivePlayer();
                    break;

                case "EngineCrashed":
                    AppendLogLine("Engine crashed unexpectedly.");
                    CloseLivePlayer();
                    break;

                case "Log":
                    if (ev.Message?.StartsWith("Audio output ") == true)
                    {
                        AudioOutputStatus.Text = ev.Message;
                        if (ev.Message.Contains("unavailable")) activePlayer?.ShowToast(ev.Message);
                    }
                    if (ev.Message?.Contains("timed out after inactivity") == true && activeMode == ReceiverMode.AirPlay)
                    {
                        SwitchHint.Text = "AirPlay timed out. Unlock the device and start Screen Mirroring again.";
                        SwitchHint.BringIntoView();
                    }
                    if (ev.Message?.Contains("paused by sender") == true && activeMode == ReceiverMode.AirPlay)
                        activePlayer?.ShowToast("Paused by the sender. Unlock your device or resume playback.");
                    if (ev.Message is { } message && System.Text.RegularExpressions.Regex.IsMatch(message,
                        @"\A(?:First frame presented to player\.|AirPlay video stream (?:paused|resumed) by sender\.|AirPlay audio totals: [0-9]+ underruns, [0-9]+ excess frames discarded\.)\z"))
                        AppendLogLine(message);
                    break;

                case "Error":
                    AppendLogLine("Engine reported an error.");
                    break;

                case "AudioDevices":
                    PopulateAudioDevices(ev.AudioDevices ?? []);
                    break;
            }
        });
    }

    private void OnMiracastConnectionRequested(object? sender, MiracastConnectionPrompt prompt)
    {
        Dispatcher.Invoke(() =>
        {
            var decision = AccessPolicy.Evaluate(
                trustStore.IsBlocked(prompt.DeviceId, ReceiverMode.Miracast),
                trustStore.IsTrusted(prompt.DeviceId, ReceiverMode.Miracast),
                settings.AllowListOnly,
                settings.AskEveryTime);
            if (decision is AccessDecision.DenyBlocked or AccessDecision.DenyNotAllowed)
            {
                AppendLogLine(decision == AccessDecision.DenyBlocked ? "blocked_device_denied" : "allowlist_denied");
                prompt.Decision.TrySetResult((false, false));
                return;
            }
            var dialog = new ApprovalDialog(prompt.DeviceName, "Miracast Sender", "Android Cast",
                string.IsNullOrEmpty(prompt.Pin) ? null : prompt.Pin);
            dialog.ShowDialog();
            if (dialog.Blocked)
            {
                trustStore.SetBlocked(prompt.DeviceId, prompt.DeviceName, ReceiverMode.Miracast, true);
                RefreshTrustedDevicesList();
                NotifySessionsChanged();
            }
            prompt.Decision.TrySetResult((dialog.Allowed, dialog.Remember));
            if (dialog.Allowed && dialog.Remember)
            {
                RefreshTrustedDevicesList();
            }
        });
    }

    private void OnMiracastSessionStarted(object? sender, (string DeviceId, string Name) info)
    {
        Dispatcher.Invoke(async () => await OpenLivePlayerAsync(info.DeviceId, info.Name, ReceiverMode.Miracast));
    }

    private void OnMiracastStreamNegotiated(object? sender, (int Width, int Height, int BitrateKbps) info)
    {
        Dispatcher.Invoke(() =>
        {
            activePlayer?.UpdateVideoSize(info.Width, info.Height);
            MiracastDetailsText.Text = $"Negotiated stream: {info.Width}×{info.Height} · {info.BitrateKbps / 1000.0:F1} Mbps";
        });
    }

    private void OnMiracastFrameReady(object? sender, (nint SharedHandle, int Width, int Height) frame)
    {
        var version = Volatile.Read(ref sessionVersion);
        Dispatcher.BeginInvoke(() =>
        {
            if (version != sessionVersion || activeMode != ReceiverMode.Miracast || activePlayer == null) return;
            _ = engineHost.SubmitExternalTextureAsync(frame.SharedHandle, frame.Width, frame.Height);
            activePlayer.UpdateStats(miracast.SnapshotStats());
        });
    }

    private void OnMiracastSessionEnded(object? sender, string deviceId)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (activeMode == ReceiverMode.Miracast && deviceId == activeId) CloseLivePlayer();
        });
    }

    private async Task OpenLivePlayerAsync(string deviceId, string deviceName, ReceiverMode mode)
    {
        if (closing || receiversPaused || !NetworkDiagnostics.CanReceive() ||
            (mode == ReceiverMode.AirPlay && (!settings.IsAirPlayReceiverActive || activeMode == ReceiverMode.Miracast)) ||
            (mode == ReceiverMode.Miracast && !settings.MiracastEnabled))
        {
            if (mode == ReceiverMode.AirPlay) await engineHost.DisconnectClientAsync();
            else miracast.DisconnectCurrent();
            return;
        }
        android?.Close();
        wiredCaptureWindow?.Close();
        CloseLivePlayer();
        deviceName = trustStore.GetAll().FirstOrDefault(d => d.Mode == mode && d.DeviceId == deviceId)?.Name ?? deviceName;
        var cast = sessions.TryStart<PlayerWindow>(deviceId,
            mode == ReceiverMode.AirPlay ? SessionKind.AirPlay : SessionKind.Miracast, deviceName,
            new SessionOptions(Muted: settings.AudioMuted, Volume: settings.AudioVolume));
        if (cast == null)
        {
            if (mode == ReceiverMode.AirPlay) await engineHost.DisconnectClientAsync();
            else miracast.DisconnectCurrent();
            return;
        }
        live = cast;
        var version = ++sessionVersion;
        firstVideo = false;
        activeId = deviceId;
        activeDeviceName = deviceName;
        activeMode = mode;
        if (mode == ReceiverMode.AirPlay && pendingRememberId == deviceId)
        {
            trustStore.TrustDevice(deviceId, "", deviceName, mode);
            pendingRememberId = null;
        }
        trustStore.Connected(deviceId, mode);
        SwitchHint.Text = "";
        ActiveSessionPanel.Visibility = Visibility.Visible;
        ActiveSessionName.Text = $"{deviceName} · {mode}";
        AddHistory(mode == ReceiverMode.AirPlay ? "AirPlay" : "Samsung Smart View");
        RefreshTrustedDevicesList();
        if (mode == ReceiverMode.Miracast)
        {
            await engineHost.StopAirPlayAsync();
            if (version != sessionVersion) return;
        }
        AppendLogLine($"Opening {mode} session {version}, ForceSW={settings.ForceSoftwareDecode}, buffer={settings.AirPlayAudioBufferMs}ms.");
        string modeLabel = mode == ReceiverMode.AirPlay ? "AirPlay" : "Android Cast";

        var player = new PlayerWindow(deviceId, deviceName, modeLabel, trustStore, settings.AudioVolume, settings.AudioMuted)
        {
            FullscreenHover = settings.FullscreenHover,
            ScreenshotPathFactory = () => MediaPaths.ScreenshotFile(settings.ScreenshotsFolder, settingsStore.DataDirectory, deviceName),
            RecordingPathFactory = () => MediaPaths.RecordingFile(settings.RecordingsFolder, settingsStore.DataDirectory, deviceName)
        };
        player.UpdateHotkeys(new HotkeyRegistry(settings.Hotkeys));
        player.ApplyToolbarPosition(settings.ToolbarPosition);
        bool Remembered() => trustStore.GetAll().Any(d => d.Mode == mode && d.DeviceId == deviceId);
        if (Remembered())
        {
            player.RestoreView(settings.ViewFor(mode, deviceId));
            cast.Rotated(player.SavedView.Rotation);
            player.Closing += (_, _) =>
            {
                if (!Remembered()) return;
                settings.RememberView(mode, deviceId, player.SavedView);
                SaveDeviceSettings();
            };
        }
        if (mode == ReceiverMode.AirPlay)
        {
            player.SetAirPlayAudioRoute(settings.AirPlayAudioRoute);
            player.AirPlayAudioRouteChanged += async (_, route) =>
            {
                if (!cast.IsCurrent) return;
                await SetAirPlayAudioRouteAsync(route);
                if (activePlayer == player) player.ShowToast(AirPlayAudioRouteHint.Text);
            };
        }
        player.ViewSettingsChanged += async (_, view) =>
        {
            if (!cast.IsCurrent) return;
            cast.Rotated(view.RotationDegrees);
            await engineHost.UpdateVideoSettingsAsync(settings.ToVideoSettingsDto(view.RotationDegrees, view.FillMode, view.ZoomPercent));
        };
        player.RecordRequested += async (_, path) => { if (cast.IsCurrent) await engineHost.RecordAsync(path); };
        player.ScreenshotRequested += async (_, path) => { if (cast.IsCurrent) await engineHost.TakeScreenshotAsync(path); };
        player.CleanFeedRequested += async (_, _) => await ToggleCleanFeedAsync();
        player.AudioChanged += async (_, audio) =>
        {
            if (!cast.IsCurrent) return;
            cast.AudioChanged(audio.Muted, audio.Volume);
            settings.AudioMuted = audio.Muted;
            settings.AudioVolume = audio.Volume;
            ShowMix();
            settingsStore.Save(settings);
            if (activeMode == ReceiverMode.AirPlay && !audio.Muted && audio.Volume > 0 &&
                (!settings.AudioEnabled || settings.AirPlayAudioRoute == AirPlayAudioRoute.DeviceOnly))
                await SetAirPlayAudioRouteAsync(AirPlayAudioRoute.PcOnly);
            else await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
            if (cast.IsCurrent) miracast.UpdateAudio(audio.Muted, audio.Volume);
        };
        player.Closed += async (_, _) =>
        {
            if (activePlayer != player) return;
            cast.Window = null;
            await DisconnectActiveSessionAsync();
        };
        cast.Window = player;
        player.ApplyTargetMonitor(settings.TargetMonitor);
        player.Show();
        nint hwnd = await player.WaitForSurfaceHandleAsync();
        if (version != sessionVersion || activePlayer != player) return;
        AppendLogLine($"Attaching {mode} surface for session {version}.");
        await engineHost.AttachSurfaceAsync(hwnd);
        if (version != sessionVersion) return;
        await engineHost.UpdateVideoSettingsAsync(player.VideoSettings(settings));
        if (!cast.IsCurrent) return;
        cast.Connected();
        NotifySessionsChanged();
        if (mode == ReceiverMode.AirPlay) Publish("Connected", deviceName);
        trayIcon?.UpdateState(true, receiversPaused, $"Mirroring {deviceName}");
    }

    private void AppendLogLine(string line) => log.WriteSafe("INF", "receiver", line);

    private async Task ToggleCleanFeedAsync()
    {
        if (activePlayer == null || live is not { IsCurrent: true } cast) return;
        if (cleanFeedWindow is { } existing)
        {
            cleanFeedWindow = null;
            existing.Close();
            activePlayer.SetCleanFeedState(false);
            cast.CleanFeedChanged(false);
            NotifySessionsChanged();
            await engineHost.DetachCleanFeedAsync();
            return;
        }

        var opts = CleanFeedOptions.FromSettings(settings);
        var cw = new CleanFeedWindow(activeDeviceName, opts);
        cleanFeedWindow = cw;
        cw.Closed += (_, _) =>
        {
            if (cleanFeedWindow != cw) return;
            cleanFeedWindow = null;
            activePlayer?.SetCleanFeedState(false);
            if (cast.IsCurrent) cast.CleanFeedChanged(false);
            NotifySessionsChanged();
            _ = engineHost.DetachCleanFeedAsync();
        };
        cw.Show();
        activePlayer.SetCleanFeedState(true);
        cast.CleanFeedChanged(true);
        NotifySessionsChanged();

        nint cfHwnd = await cw.WaitForSurfaceHandleAsync();
        if (!cast.IsCurrent || cleanFeedWindow != cw) return;
        await engineHost.AttachCleanFeedAsync(cfHwnd, opts.ChromaRgb);
    }

    private void CloseLivePlayer()
    {
        if (activeMode == null && activePlayer == null) return;
        ++sessionVersion;
        var oldClean = cleanFeedWindow;
        cleanFeedWindow = null;
        var old = activePlayer;
        var mode = activeMode;
        live?.Dispose();
        live = null;
        NotifySessionsChanged();
        activeId = null;
        activeDeviceName = string.Empty;
        activeMode = null;
        ActiveSessionPanel.Visibility = Visibility.Collapsed;
        RefreshTrustedDevicesList();
        oldClean?.Close();
        old?.Close();
        _ = engineHost.DetachSurfaceAsync();
        trayIcon?.UpdateState(false, receiversPaused, airplayStatusSummary);
        if (mode == ReceiverMode.Miracast && !closing) _ = StartAppleAsync();
    }

    private async Task DisconnectActiveSessionAsync()
    {
        var mode = activeMode;
        if (mode == ReceiverMode.Miracast) miracast.DisconnectCurrent();
        CloseLivePlayer();
        if (mode == ReceiverMode.AirPlay) await engineHost.DisconnectClientAsync();
    }

    private async Task TogglePauseReceivingAsync()
    {
        receiversPaused = !receiversPaused;
        if (receiversPaused)
        {
            android?.Close();
            wiredCaptureWindow?.Close();
            await DisconnectActiveSessionAsync();
            await engineHost.StopAirPlayAsync();
            miracast.Stop();
            AirPlayCardStatus.Text = "Paused";
            trayIcon?.UpdateState(false, true, "Receiving paused");
        }
        else
        {
            if (settings.AirPlayEnabled) await StartAppleAsync();
            if (settings.MiracastEnabled) await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
            trayIcon?.UpdateState(false, false, "Ready");
        }
    }

    private AudioDeviceDto[] cachedAudioDevices = [];

    private void PopulateAudioDevices(AudioDeviceDto[] devices)
    {
        cachedAudioDevices = devices;
        loadingUi = true;
        AudioDeviceCombo.Items.Clear();
        AudioDeviceCombo.Items.Add(new ComboBoxItem { Content = "System default audio output", Tag = string.Empty });
        foreach (var d in devices)
        {
            AudioDeviceCombo.Items.Add(new ComboBoxItem
            {
                Content = d.IsDefault ? $"{d.Name} (Default)" : d.Name,
                Tag = d.Id
            });
        }
        SelectComboByTag(AudioDeviceCombo, settings.AudioDeviceId ?? string.Empty);
        if (AudioDeviceCombo.SelectedIndex < 0) AudioDeviceCombo.SelectedIndex = 0;
        loadingUi = false;
    }

    private string? pendingRememberId;

    private void RefreshTrustedDevicesList()
    {
        var list = trustStore.GetAll().OrderByDescending(d => d.LastSeenUtc).ToList();
        foreach (var panel in new[] { DevicesPanel, TrustedDevicesPanel })
        {
            panel.Children.Clear();
            if (list.Count == 0)
                panel.Children.Add(new TextBlock { Text = "No saved devices. Choose Remember when you approve a connection.", TextWrapping = TextWrapping.Wrap });
            foreach (var device in list) panel.Children.Add(DeviceRow(device));
        }
    }

    private FrameworkElement DeviceRow(TrustedDevice device)
    {
        bool active = (activeId == device.DeviceId && activeMode == device.Mode) || android?.ActiveId == device.DeviceId;
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var name = new TextBox { Text = device.Name, MaxLength = 64, Visibility = Visibility.Collapsed };
        System.Windows.Automation.AutomationProperties.SetName(name, "Device nickname");
        var title = new TextBlock { Text = device.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        Button ActionButton(string label)
        {
            var b = new Button { Content = label, Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(8,0,0,0) };
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
            return b;
        }
        ActionButton("Remove").Click += async (_, _) =>
        {
            if (active)
            {
                android?.Close();
                await DisconnectActiveSessionAsync();
            }
            trustStore.Remove(device.DeviceId, device.Mode);
            settings.ForgetView(device.Mode, device.DeviceId);
            SaveDeviceSettings();
            await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
            RefreshTrustedDevicesList();
        };
        var edit = ActionButton("Rename");
        edit.Click += (_, _) =>
        {
            if (name.IsVisible)
            {
                if (trustStore.Rename(device.DeviceId, name.Text, device.Mode)) RefreshTrustedDevicesList();
                return;
            }
            title.Visibility = Visibility.Collapsed;
            name.Visibility = Visibility.Visible;
            edit.Content = "Save";
            name.Focus();
            name.SelectAll();
        };
        ActionButton(active ? "Disconnect" : "Reconnect").Click += async (_, _) =>
        {
            android?.Close();
            wiredCaptureWindow?.Close();
            await DisconnectActiveSessionAsync();
            if (active) return;
            HomeNavBtn.IsChecked = true;
            if (device.Mode is ReceiverMode.AndroidUsb or ReceiverMode.AndroidWifi)
            {
                await OpenAndroidAsync(device.DeviceId);
                return;
            }
            SwitchHint.Text = device.Mode == ReceiverMode.AirPlay
                ? $"On {device.Name}, open Control Center → Screen Mirroring → {settings.DisplayName}. " +
                  (settings.AirPlayEnabled && !receiversPaused ? "" : "Enable AirPlay to continue.")
                : mirroringAvailable ? $"On {device.Name}, open Smart View and select {settings.DisplayName}."
                : "Smart View unavailable. Use a cable connection.";
            SwitchHint.BringIntoView();
        };
        var details = new StackPanel();
        details.Children.Add(title);
        details.Children.Add(name);
        var label = device.Mode switch { ReceiverMode.AndroidUsb => "Android USB", ReceiverMode.AndroidWifi => "Android Wi-Fi", _ => device.Mode.ToString() };
        details.Children.Add(new TextBlock { Text = $"{label} · {(active ? "Connected" : "Offline")} · Last connected {device.LastSeenUtc.LocalDateTime:g}", TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("TextSecondaryBrush") });
        row.Children.Add(details);
        return new Border { Child = row, Padding = (Thickness)FindResource("CardInset"), CornerRadius = (CornerRadius)FindResource("Radius"), Background = (Brush)FindResource("CardBgBrush") };
    }

    // Navigation & smooth page transition
    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        bool showHome = HomeNavBtn.IsChecked == true;
        HomeView.Visibility = showHome ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = SettingsNavBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = HistoryNavBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (HistoryNavBtn.IsChecked == true) ShowHistory();
        AnimatePageEntrance();
    }

    private void OnSettingsTabChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        PanelGeneral.Visibility = TabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelQuality.Visibility = TabQuality.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelApple.Visibility = TabApple.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAndroid.Visibility = TabAndroid.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSecurity.Visibility = TabSecurity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAbout.Visibility = TabAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AnimatePageEntrance()
    {
        if (ThemeManager.IsReducedMotion) return;
        ContentHost.Opacity = 0;
        PageSlideTransform.Y = 14;
        var dur = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ContentHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1, dur) { EasingFunction = ease });
        PageSlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dur) { EasingFunction = ease });
    }

    // UI event handlers
    private void OnDisplayNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnDisplayNameCommitted(sender, e);
    }

    private async void OnDisplayNameCommitted(object sender, RoutedEventArgs e)
    {
        await ApplyDisplayNamePreferenceAsync(HeaderDisplayNameBox.Text);
    }

    private void OnSettingsDisplayNameCommitted(object sender, RoutedEventArgs e)
    {
        HeaderDisplayNameBox.Text = SettingsDisplayNameBox.Text;
        OnDisplayNameCommitted(sender, e);
    }

    private async void OnAirPlayToggleChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.AirPlayEnabled = AirPlayCardToggle.IsChecked == true;
        AppleEnableToggle.IsChecked = settings.AirPlayEnabled;
        settingsStore.Save(settings);
        if (settings.AirPlayEnabled)
            await StartAppleAsync();
        else
            await engineHost.StopAirPlayAsync();
    }

    private async void OnMiracastToggleChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.MiracastEnabled = MiracastCardToggle.IsChecked == true;
        AndroidEnableToggle.IsChecked = settings.MiracastEnabled;
        settingsStore.Save(settings);
        if (settings.MiracastEnabled && !receiversPaused && mirroringAvailable)
            await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
        else
        {
            miracast.Stop();
            if (activeMode == ReceiverMode.Miracast) CloseLivePlayer();
            MiracastCardStatus.Text = "Off";
        }
    }

    private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.StartWithWindows = StartWithWindowsToggle.IsChecked == true;
        StartupManager.SetEnabled(settings.StartWithWindows, settings.StartMinimized);
        settingsStore.Save(settings);
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || ThemeCombo.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<ThemePreference>(item.Tag?.ToString(), out var pref))
        {
            settings.Theme = pref;
            settingsStore.Save(settings);
            ThemeManager.ApplyToApp(pref);
            ThemeManager.ApplyWindowBackdrop(this, pref);
        }
    }

    private async void OnQualityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi) return;
        if (sender == PresetCombo && PresetCombo.SelectedItem is ComboBoxItem pItem &&
            Enum.TryParse<QualityPreset>(pItem.Tag?.ToString(), out var preset))
        {
            settings.ApplyPreset(preset);
            SyncQualityUiFromSettings();
        }
        else if (sender == ResolutionCombo && ResolutionCombo.SelectedItem is ComboBoxItem rItem &&
                 rItem.Tag?.ToString()?.Split('x') is [var wStr, var hStr] &&
                 int.TryParse(wStr, out int w) && int.TryParse(hStr, out int h))
        {
            settings.MaxWidth = w;
            settings.MaxHeight = h;
        }
        else if (sender == FpsCombo && FpsCombo.SelectedItem is ComboBoxItem fItem &&
                 int.TryParse(fItem.Tag?.ToString(), out int fps))
        {
            settings.MaxFps = fps;
        }
        else if (sender == ScalingCombo && ScalingCombo.SelectedItem is ComboBoxItem sItem &&
                 Enum.TryParse<ScalingMode>(sItem.Tag?.ToString(), out var scaling))
        {
            settings.Scaling = scaling;
        }

        await ApplyQualityAndRestartIfNeededAsync(restartAirPlay: sender != ScalingCombo);
    }

    private async void OnQualityToggleChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.LowLatency = LowLatencyToggle.IsChecked == true;
        settings.ForceSoftwareDecode = ForceSwDecodeToggle.IsChecked == true;
        settings.AudioEnabled = AudioEnabledToggle.IsChecked == true;
        if (settings.AudioEnabled && settings.AirPlayAudioRoute == AirPlayAudioRoute.DeviceOnly && sender == AudioEnabledToggle)
            await SetAirPlayAudioRouteAsync(AirPlayAudioRoute.PcOnly);
        UpdateAirPlayAudioRouteHint();
        await ApplyQualityAndRestartIfNeededAsync(restartAirPlay: false);
    }

    private async void OnAudioDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || AudioDeviceCombo.SelectedItem is not ComboBoxItem item) return;
        settings.AudioDeviceId = item.Tag?.ToString() ?? string.Empty;
        AudioOutputStatus.Text = "Output selected. Playback requires PC audio and sound from the sender.";
        settingsStore.Save(settings);
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    private async void OnAirPlayAudioRouteChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || AirPlayAudioRouteCombo.SelectedItem is not ComboBoxItem item ||
            !Enum.TryParse<AirPlayAudioRoute>(item.Tag?.ToString(), out var route)) return;
        await SetAirPlayAudioRouteAsync(route);
    }

    private async Task SetAirPlayAudioRouteAsync(AirPlayAudioRoute route)
    {
        if (settings.AirPlayAudioRoute == route && (settings.AudioEnabled || route == AirPlayAudioRoute.DeviceOnly)) return;
        settings.AirPlayAudioRoute = route;
        if (route != AirPlayAudioRoute.DeviceOnly)
            { settings.AudioEnabled = true; AudioEnabledToggle.IsChecked = true; }
        SelectComboByTag(AirPlayAudioRouteCombo, route.ToString());
        UpdateAirPlayAudioRouteHint();
        if (activeMode == ReceiverMode.AirPlay) activePlayer?.SetAirPlayAudioRoute(route);
        settingsStore.Save(settings);
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    private void UpdateAirPlayAudioRouteHint()
    {
        AirPlayAudioRouteHint.Text = !settings.AudioEnabled ? "PC audio disabled. Enable it in Settings → Quality." : settings.AirPlayAudioRoute switch
        {
            AirPlayAudioRoute.DeviceOnly => "PC audio is off. Choose iPad or iPhone in the device’s audio output menu if it is available during mirroring.",
            AirPlayAudioRoute.PcAndDevice => "PC audio stays on. Simultaneous playback depends on the app and the audio outputs offered by your Apple device.",
            _ => "Use MirrorDeck as the audio output on your Apple device."
        };
    }

    private bool updatingMix;
    private void ShowMix()
    {
        updatingMix = true;
        MixerVolume.Value = Math.Round(settings.AudioVolume * 100);
        MixerBalance.Value = Math.Round(settings.AudioBalance * 100);
        MixerMono.IsChecked = settings.MonoAudio;
        MixerBuffer.Value = settings.AirPlayAudioBufferMs;
        BalanceReadout.Text = BalanceLabel();
        updatingMix = false;
    }

    private string BalanceLabel() => MixerBalance.Value == 0 ? "Center" :
        $"{(MixerBalance.Value < 0 ? "L" : "R")} {Math.Abs(MixerBalance.Value):0}%";

    private async void OnMixChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi || updatingMix) return;
        BalanceReadout.Text = BalanceLabel();
        settings.AudioVolume = (float)(MixerVolume.Value / 100);
        settings.AudioBalance = (float)(MixerBalance.Value / 100);
        settings.MonoAudio = MixerMono.IsChecked == true;
        settings.AirPlayAudioBufferMs = (int)MixerBuffer.Value;
        if (sender == MixerVolume && settings.AudioVolume > 0) settings.AudioMuted = false;
        settingsStore.Save(settings);
        live?.AudioChanged(settings.AudioMuted, settings.AudioVolume);
        activePlayer?.SetMix(settings.AudioVolume, settings.AudioMuted);
        miracast.UpdateAudio(settings.AudioMuted, settings.AudioVolume);
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    private void OnResetMix(object sender, RoutedEventArgs e)
    {
        updatingMix = true;
        MixerVolume.Value = 75;
        MixerBuffer.Value = 220;
        MixerBalance.Value = 0;
        MixerMono.IsChecked = false;
        updatingMix = false;
        OnMixChanged(MixerVolume, e);
    }

    private async Task ApplyQualityAndRestartIfNeededAsync(bool restartAirPlay)
    {
        settingsStore.Save(settings);
        UpdateFooterSummary();
        await engineHost.UpdateVideoSettingsAsync(activePlayer?.VideoSettings(settings) ?? settings.ToVideoSettingsDto());
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
        miracast.UpdateSuggestedQuality(settings.ToVideoSettingsDto());
        if (restartAirPlay && settings.IsAirPlayReceiverActive && startReceivers && !receiversPaused)
        {
            await StartAppleAsync();
        }
    }

    private async void OnAppleSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.AirPlayEnabled = AppleEnableToggle.IsChecked == true;
        settings.AllowH265 = AllowH265Toggle.IsChecked == true;
        settings.AirPlayAllowAudioOnly = AllowAudioOnlyToggle.IsChecked == true;
        if (!embedded) settings.AirPlayAudioOnlyEnabled = settings.AirPlayAllowAudioOnly && !settings.AirPlayEnabled;
        AirPlayCardToggle.IsChecked = settings.AirPlayEnabled;
        settingsStore.Save(settings);
        if (settings.IsAirPlayReceiverActive && startReceivers)
            await StartAppleAsync();
        else
            await engineHost.StopAirPlayAsync();
    }

    private async void OnAppleComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || PinModeCombo.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<AirPlayPinMode>(item.Tag?.ToString(), out var pin))
        {
            settings.AirPlayPinMode = pin;
            settingsStore.Save(settings);
            if (settings.IsAirPlayReceiverActive && startReceivers)
                await StartAppleAsync();
        }
    }

    private async void OnAndroidSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.MiracastEnabled = AndroidEnableToggle.IsChecked == true;
        MiracastCardToggle.IsChecked = settings.MiracastEnabled;
        settingsStore.Save(settings);
        if (settings.MiracastEnabled && startReceivers && !receiversPaused && mirroringAvailable)
            await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
        else
        {
            miracast.Stop();
            if (activeMode == ReceiverMode.Miracast) CloseLivePlayer();
            MiracastCardStatus.Text = "Off";
        }
    }

    private async void OnSecuritySettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.RequireApproval = true;
        settings.AskEveryTime = AskEveryTimeToggle.IsChecked == true;
        settingsStore.Save(settings);
        if (settings.AirPlayEnabled && startReceivers)
            await StartAppleAsync();
    }

    private void SaveDeviceSettings()
    {
        try { settingsStore.Save(settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppendLogLine("Could not save device preferences.");
        }
    }

    private async void OnClearTrustClick(object sender, RoutedEventArgs e)
    {
        trustStore.ClearAll();
        settings.ClearViews();
        SaveDeviceSettings();
        await engineHost.SetTrustedKeysAsync([]);
        RefreshTrustedDevicesList();
    }

    private async void OnRefreshDiagnostics(object sender, RoutedEventArgs e) => await RefreshDiagnosticsAsync();

    private async void OnConfigureFirewallClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Allow this engine through Windows Firewall on Private networks? Only local subnet devices will be allowed on TCP 7000, 7100 and UDP 5353, 6000, 6001, 7011. Windows will ask for administrator approval.",
            "Review firewall settings", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        string enginePath = Path.Combine(AppContext.BaseDirectory, embedded ? "MirrorDeck.App.exe" : "MirrorDeck.Engine.exe");
        if (!await Task.Run(() => NetworkDiagnostics.TryAddPrivateFirewallRules(enginePath)))
            MessageBox.Show(this, "Firewall changes were cancelled or failed. Check Windows Firewall before trying again.");
    }

    private void OnOpenProjectingSettings(object sender, RoutedEventArgs e) => OpenProjectingSettings();

    private static void OpenProjectingSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:project") { UseShellExecute = true }); }
        catch { }
    }

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        var net = lastNetworkSnapshot ?? NetworkDiagnostics.Inspect(false, false);
        string report = NetworkDiagnostics.BuildDiagnosticsReport(
            settings, net, miracastReportCache, airplayStatusSummary, UpdateService.Current);
        Clipboard.SetText(report);
        CopyDiagBtn.Content = "Copied!";
    }

    private void OnOpenDataFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(settingsStore.DataDirectory);
        try { Process.Start(new ProcessStartInfo(settingsStore.DataDirectory) { UseShellExecute = true }); }
        catch { }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private async void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (embedded && !closing) { e.Cancel = true; Hide(); return; }
        if (closing) { e.Cancel = true; return; }
        closing = true;
        e.Cancel = startReceivers;
        networkWatch.Stop();
        android?.Close();
        wiredCaptureWindow?.Close();
        CloseLivePlayer();
        activePinDialog?.Close();
        miracast.Dispose();
        trayIcon?.Dispose();
        await engineHost.DisposeAsync();
        if (startReceivers)
        {
            Closing -= OnWindowClosing;
            // Always complete the original Closing notification before closing again.
            await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void OpenAndroid(object sender, RoutedEventArgs e) => OpenAndroidPanel();
    internal async void OpenAndroidPanel() => await OpenAndroidAsync(null);

    private async Task OpenAndroidAsync(string? preferredId)
    {
        if (android != null) { android.Activate(); return; }
        wiredCaptureWindow?.Close();
        await DisconnectActiveSessionAsync();
        if (closing || activeMode != null || android != null) return;
        android = new AndroidWindow(settingsStore.DataDirectory) { Sessions = sessions, Owner = this, PreferredId = preferredId };
        android.Connected += (target, remember) =>
        {
            if (remember) trustStore.TrustDevice(target.LocalId, "", target.Model, target.Mode);
            else trustStore.Connected(target.LocalId, target.Mode);
            AddHistory(target.Wireless ? "Android Wi-Fi" : "Android USB");
            RefreshTrustedDevicesList();
        };
        android.Disconnected += RefreshTrustedDevicesList;
        android.Closed += (_, _) => android = null;
        android.Show();
    }

    private void OnOpenWiredCapture(object sender, RoutedEventArgs e) => OpenCapture();

    internal async void OpenCapture()
    {
        android?.Close();
        await DisconnectActiveSessionAsync();
        if (closing || activeMode != null) return;
        if (wiredCaptureWindow is not null)
        {
            wiredCaptureWindow.Activate();
            return;
        }

        wiredCaptureWindow = new WiredCaptureWindow(settingsStore.DataDirectory, trustStore, settings) { Sessions = sessions, Owner = this };
        wiredCaptureWindow.SessionOpened += AddHistory;
        wiredCaptureWindow.Closed += (_, _) => wiredCaptureWindow = null;
        wiredCaptureWindow.Show();
    }

    private void ChooseVideo(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.h264;*.hevc|All files|*.*" };
        if (picker.ShowDialog(this) == true)
            OpenLocalVideo(picker.FileName);
    }

    internal void OpenLocalVideo(string path, Action<string>? completed = null)
    {
        var window = new MediaProbeWindow(path) { WindowStartupLocation = WindowStartupLocation.CenterScreen };
        if (completed is not null)
            window.Completed += (_, message) => completed(message);
        window.Show();
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }
}
