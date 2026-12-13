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
    private readonly SettingsStore settingsStore;
    private readonly AppSettings settings;
    private readonly TrustStore trustStore;
    private readonly EngineHost engineHost;
    private readonly MiracastController miracast = new();
    private readonly bool startReceivers;

    private TrayIconService? trayIcon;
    private PlayerWindow? activePlayer;
    private WiredCaptureWindow? wiredCaptureWindow;
    private ApprovalDialog? activePinDialog;
    private ReceiverMode? activeMode;
    private bool loadingUi = true;
    private bool receiversPaused;
    private string airplayStatusSummary = "Stopped";
    private string miracastReportCache = string.Empty;
    private NetworkSnapshot? lastNetworkSnapshot;

    public MainWindow() : this(new SettingsStore(), new SettingsStore().Load(), startReceivers: true)
    {
    }

    public MainWindow(SettingsStore settingsStore, AppSettings settings, bool startReceivers)
    {
        this.settingsStore = settingsStore;
        this.settings = settings;
        this.startReceivers = startReceivers;
        trustStore = new TrustStore(settingsStore.DataDirectory);
        engineHost = new EngineHost(settingsStore.DataDirectory);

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
        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        PopulateUiFromSettings();
        loadingUi = false;

        StartReadyPulseAnimation();

        trayIcon = new TrayIconService(this);
        trayIcon.OpenRequested += (_, _) => RestoreFromTray();
        trayIcon.TogglePauseRequested += async (_, _) => await TogglePauseReceivingAsync();
        trayIcon.DisconnectRequested += async (_, _) => await DisconnectActiveSessionAsync();
        trayIcon.QuitRequested += (_, _) => Close();

        await RefreshDiagnosticsAsync();

        if (startReceivers)
        {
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
        SelectComboByTag(AirPlayAudioBufferCombo, settings.AirPlayAudioBufferMs.ToString());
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
        AirPlayGuideText.Text =
            $"1. Swipe open Control Center on iPhone, iPad, or Mac.\n" +
            $"2. Tap Screen Mirroring.\n" +
            $"3. Choose \"{name}\" — works over Wi-Fi or Ethernet on the same router.";
        MiracastGuideText.Text =
            $"1. Open Quick Settings on your Samsung Galaxy phone.\n" +
            $"2. Tap Smart View (or Wireless Display).\n" +
            $"3. Choose \"{name}\". Note: Google Pixel phones do not include Miracast.";
    }

    private void UpdateFooterSummary()
    {
        FooterQualityText.Text =
            $"Quality: {settings.Preset} ({settings.MaxWidth}×{settings.MaxHeight} @ {settings.MaxFps} fps · {settings.Scaling} · {(settings.LowLatency ? "Low latency" : "Smooth")})";
        if (lastNetworkSnapshot is not null)
        {
            string dns = lastNetworkSnapshot.BonjourRunning ? "Bonjour" : "Windows DNS-SD";
            string ip = string.IsNullOrEmpty(lastNetworkSnapshot.PrimaryLanIpv4) ? "No LAN IP" : lastNetworkSnapshot.PrimaryLanIpv4;
            FooterNetworkText.Text = $"LAN: {ip} · Discovery: {dns}";
        }
    }

    private void StartReadyPulseAnimation()
    {
        if (ThemeManager.IsReducedMotion) return;

        var scaleAnim = new DoubleAnimation(0.5, 1.55, TimeSpan.FromSeconds(2.4))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var opacityAnim = new DoubleAnimation(0.65, 0.0, TimeSpan.FromSeconds(2.4))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        PulseRing.BeginAnimation(OpacityProperty, opacityAnim);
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

        if (settings.AirPlayEnabled && !receiversPaused)
        {
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
        }
        else
        {
            AirPlayCardStatus.Text = "Off";
        }

        if (settings.MiracastEnabled && !receiversPaused)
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
        var cap = await Task.Run(MiracastController.InspectCapability);
        miracastReportCache = cap.DiagnosticReport;
        MiracastCardStatus.Text = cap.StatusTitle;
        MiracastDetailsText.Text = cap.Detail;
        AndroidAdapterReport.Text = cap.DiagnosticReport.Trim();
        MiracastCardToggle.IsEnabled = cap.IsSupported;
        if (!cap.IsSupported) MiracastCardToggle.IsChecked = false;

        var net = await Task.Run(() => NetworkDiagnostics.Inspect(cap.IsSupported, cap.HasExternalConflict));
        lastNetworkSnapshot = net;
        UpdateFooterSummary();

        DiagnosticsList.Children.Clear();
        if (net.Issues.Count == 0)
        {
            DiagnosticsList.Children.Add(new TextBlock
            {
                Text = "✓ Local network looks healthy for AirPlay discovery.",
                Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x84)),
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
                CornerRadius = new CornerRadius(12),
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
                string enginePath = Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Engine.exe");
                await Task.Run(() => NetworkDiagnostics.TryAddPrivateFirewallRules(enginePath));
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
            switch (ev.Type)
            {
                case "AirPlayStatus":
                    airplayStatusSummary = ev.Active ? $"Ready — visible as {settings.DisplayName} (port {ev.Port})" : (ev.Message ?? "Off");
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
                    var dialog = new ApprovalDialog(devName, ev.Model ?? string.Empty, "AirPlay");
                    dialog.ShowDialog();
                    if (dialog.Allowed && dialog.Remember)
                    {
                        trustStore.TrustDevice(devId, string.Empty, devName, ReceiverMode.AirPlay);
                        RefreshTrustedDevicesList();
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
                    activePlayer?.UpdateVideoSize(ev.Width, ev.Height);
                    break;

                case "Stats":
                    if (ev.Stats is not null)
                        activePlayer?.UpdateStats(ev.Stats);
                    break;

                case "ScreenshotSaved":
                    activePlayer?.ShowToast(ev.Success ? $"Saved screenshot: {Path.GetFileName(ev.Message)}" : "Screenshot failed.");
                    break;

                case "SessionEnded":
                    AppendLogLine($"[App] Session ended for {ev.DeviceId} (code {ev.ExitCode}).");
                    CloseLivePlayer();
                    break;

                case "EngineCrashed":
                    AppendLogLine($"[App] Engine crashed unexpectedly: {ev.Message}");
                    CloseLivePlayer();
                    break;

                case "Log":
                    AppendLogLine($"[Native/{ev.LogLevel}] {ev.Message}");
                    break;

                case "Error":
                    AppendLogLine($"[Engine/Error] {ev.Message}");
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
            var dialog = new ApprovalDialog(prompt.DeviceName, "Miracast Sender", "Android Cast",
                string.IsNullOrEmpty(prompt.Pin) ? null : prompt.Pin);
            dialog.ShowDialog();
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
        _ = engineHost.SubmitExternalTextureAsync(frame.SharedHandle, frame.Width, frame.Height);
        Dispatcher.BeginInvoke(() => activePlayer?.UpdateStats(miracast.SnapshotStats()));
    }

    private void OnMiracastSessionEnded(object? sender, string deviceId)
    {
        Dispatcher.Invoke(CloseLivePlayer);
    }

    private async Task OpenLivePlayerAsync(string deviceId, string deviceName, ReceiverMode mode)
    {
        CloseLivePlayer();
        activeMode = mode;
        string modeLabel = mode == ReceiverMode.AirPlay ? "AirPlay" : "Android Cast";

        var player = new PlayerWindow(deviceId, deviceName, modeLabel, trustStore, settings.AudioVolume, settings.AudioMuted);
        if (mode == ReceiverMode.AirPlay)
        {
            player.SetAirPlayAudioRoute(settings.AirPlayAudioRoute);
            player.AirPlayAudioRouteChanged += async (_, route) =>
            {
                await SetAirPlayAudioRouteAsync(route);
                if (activePlayer == player) player.ShowToast(AirPlayAudioRouteHint.Text);
            };
        }
        player.ViewSettingsChanged += async (_, view) =>
            await engineHost.UpdateVideoSettingsAsync(settings.ToVideoSettingsDto(view.RotationDegrees, view.FillMode));
        player.ScreenshotRequested += async (_, path) => await engineHost.TakeScreenshotAsync(path);
        player.AudioChanged += async (_, audio) =>
        {
            settings.AudioMuted = audio.Muted;
            settings.AudioVolume = audio.Volume;
            settingsStore.Save(settings);
            await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
            miracast.UpdateAudio(audio.Muted, audio.Volume);
        };
        player.DisconnectRequested += async (_, _) => await DisconnectActiveSessionAsync();
        player.Closed += async (_, _) =>
        {
            if (activePlayer == player)
            {
                var prevMode = activeMode;
                activePlayer = null;
                activeMode = null;
                if (prevMode == ReceiverMode.AirPlay)
                    await engineHost.DisconnectClientAsync();
                else if (prevMode == ReceiverMode.Miracast)
                    miracast.DisconnectCurrent();
                await engineHost.DetachSurfaceAsync();
                trayIcon?.UpdateState(false, receiversPaused, airplayStatusSummary);
            }
        };

        activePlayer = player;
        player.Show();
        nint hwnd = await player.WaitForSurfaceHandleAsync();
        AppendLogLine($"[App] Attaching player surface HWND=0x{hwnd:X} for {deviceName} ({modeLabel}).");
        await engineHost.AttachSurfaceAsync(hwnd);
        await engineHost.UpdateVideoSettingsAsync(settings.ToVideoSettingsDto());
        trayIcon?.UpdateState(true, receiversPaused, $"Mirroring {deviceName}");
    }

    private void AppendLogLine(string line)
    {
        try
        {
            string logDir = Path.Combine(settingsStore.DataDirectory, "logs");
            Directory.CreateDirectory(logDir);
            string logPath = Path.Combine(logDir, "mirrordeck.log");
            File.AppendAllText(logPath, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    private void CloseLivePlayer()
    {
        if (activePlayer is not null)
        {
            var p = activePlayer;
            activePlayer = null;
            activeMode = null;
            p.Close();
        }
    }

    private async Task DisconnectActiveSessionAsync()
    {
        if (activeMode == ReceiverMode.AirPlay)
            await engineHost.DisconnectClientAsync();
        else if (activeMode == ReceiverMode.Miracast)
            miracast.DisconnectCurrent();
        CloseLivePlayer();
    }

    private async Task TogglePauseReceivingAsync()
    {
        receiversPaused = !receiversPaused;
        if (receiversPaused)
        {
            await engineHost.StopAirPlayAsync();
            miracast.Stop();
            AirPlayCardStatus.Text = "Paused";
            trayIcon?.UpdateState(false, true, "Receiving paused");
        }
        else
        {
            if (settings.AirPlayEnabled) await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
            if (settings.MiracastEnabled) await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
            trayIcon?.UpdateState(false, false, "Ready");
        }
    }

    private void PopulateAudioDevices(AudioDeviceDto[] devices)
    {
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
        loadingUi = false;
    }

    private void RefreshTrustedDevicesList()
    {
        TrustedDevicesPanel.Children.Clear();
        var list = trustStore.GetAll();
        if (list.Count == 0)
        {
            TrustedDevicesPanel.Children.Add(new TextBlock
            {
                Text = "No trusted devices yet. Choose 'Always allow' when a device connects.",
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                FontSize = 13
            });
            return;
        }

        foreach (var dev in list)
        {
            var row = new Border
            {
                Background = (Brush)FindResource("CardBgBrush"),
                BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var dock = new DockPanel();
            var removeBtn = new Button
            {
                Content = "Remove",
                Style = (Style)FindResource("SecondaryButton"),
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 28
            };
            string id = dev.DeviceId;
            removeBtn.Click += async (_, _) =>
            {
                trustStore.Remove(id);
                await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
                RefreshTrustedDevicesList();
            };
            DockPanel.SetDock(removeBtn, Dock.Right);
            dock.Children.Add(removeBtn);

            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = $"{dev.Name} ({dev.Mode})", FontWeight = FontWeights.SemiBold, FontSize = 13.5 });
            info.Children.Add(new TextBlock
            {
                Text = $"ID: {dev.DeviceId} · Last seen {dev.LastSeenUtc.LocalDateTime:g}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextSecondaryBrush")
            });
            dock.Children.Add(info);
            row.Child = dock;
            TrustedDevicesPanel.Children.Add(row);
        }
    }

    // Navigation & smooth page transition
    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        bool showHome = HomeNavBtn.IsChecked == true;
        HomeView.Visibility = showHome ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = showHome ? Visibility.Collapsed : Visibility.Visible;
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
        string name = HeaderDisplayNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name)) name = Environment.MachineName;
        HeaderDisplayNameBox.Text = name;
        SettingsDisplayNameBox.Text = name;
        if (settings.DisplayName == name) return;
        settings.DisplayName = name;
        settingsStore.Save(settings);
        UpdateGuides();
        await engineHost.SetDeviceNameAsync(name);
        if (settings.AirPlayEnabled && startReceivers && !receiversPaused)
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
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
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
        else
            await engineHost.StopAirPlayAsync();
    }

    private async void OnMiracastToggleChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.MiracastEnabled = MiracastCardToggle.IsChecked == true;
        AndroidEnableToggle.IsChecked = settings.MiracastEnabled;
        settingsStore.Save(settings);
        if (settings.MiracastEnabled)
            await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
        else
            miracast.Stop();
    }

    private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.StartWithWindows = StartWithWindowsToggle.IsChecked == true;
        StartupManager.SetEnabled(settings.StartWithWindows);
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
            loadingUi = true;
            SelectComboByTag(ResolutionCombo, $"{settings.MaxWidth}x{settings.MaxHeight}");
            SelectComboByTag(FpsCombo, settings.MaxFps.ToString());
            AllowH265Toggle.IsChecked = settings.AllowH265;
            CustomQualityRow.Visibility = preset == QualityPreset.Custom ? Visibility.Visible : Visibility.Collapsed;
            loadingUi = false;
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
        await ApplyQualityAndRestartIfNeededAsync(restartAirPlay: false);
    }

    private async void OnAudioDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || AudioDeviceCombo.SelectedItem is not ComboBoxItem item) return;
        settings.AudioDeviceId = item.Tag?.ToString() ?? string.Empty;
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
        if (settings.AirPlayAudioRoute == route) return;
        settings.AirPlayAudioRoute = route;
        SelectComboByTag(AirPlayAudioRouteCombo, route.ToString());
        UpdateAirPlayAudioRouteHint();
        if (activeMode == ReceiverMode.AirPlay) activePlayer?.SetAirPlayAudioRoute(route);
        settingsStore.Save(settings);
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    private void UpdateAirPlayAudioRouteHint()
    {
        AirPlayAudioRouteHint.Text = settings.AirPlayAudioRoute switch
        {
            AirPlayAudioRoute.DeviceOnly => "PC audio is off. Choose iPad or iPhone in the device’s audio output menu if it is available during mirroring.",
            AirPlayAudioRoute.PcAndDevice => "PC audio stays on. Simultaneous playback depends on the app and the audio outputs offered by your Apple device.",
            _ => "Use MirrorDeck as the audio output on your Apple device."
        };
    }

    private async void OnAirPlayAudioBufferChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingUi || AirPlayAudioBufferCombo.SelectedItem is not ComboBoxItem item ||
            !int.TryParse(item.Tag?.ToString(), out int buffer)) return;
        settings.AirPlayAudioBufferMs = buffer;
        settingsStore.Save(settings);
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    private async Task ApplyQualityAndRestartIfNeededAsync(bool restartAirPlay)
    {
        settingsStore.Save(settings);
        UpdateFooterSummary();
        await engineHost.UpdateVideoSettingsAsync(settings.ToVideoSettingsDto());
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
        miracast.UpdateSuggestedQuality(settings.ToVideoSettingsDto());
        if (restartAirPlay && settings.AirPlayEnabled && startReceivers && !receiversPaused)
        {
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
        }
    }

    private async void OnAppleSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.AirPlayEnabled = AppleEnableToggle.IsChecked == true;
        settings.AllowH265 = AllowH265Toggle.IsChecked == true;
        settings.AirPlayAllowAudioOnly = AllowAudioOnlyToggle.IsChecked == true;
        AirPlayCardToggle.IsChecked = settings.AirPlayEnabled;
        settingsStore.Save(settings);
        if (settings.AirPlayEnabled && startReceivers)
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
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
            if (settings.AirPlayEnabled && startReceivers)
                await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
        }
    }

    private async void OnAndroidSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.MiracastEnabled = AndroidEnableToggle.IsChecked == true;
        MiracastCardToggle.IsChecked = settings.MiracastEnabled;
        settingsStore.Save(settings);
        if (settings.MiracastEnabled && startReceivers)
            await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
        else
            miracast.Stop();
    }

    private async void OnSecuritySettingsChanged(object sender, RoutedEventArgs e)
    {
        if (loadingUi) return;
        settings.RequireApproval = RequireApprovalToggle.IsChecked == true;
        settings.AskEveryTime = AskEveryTimeToggle.IsChecked == true;
        settingsStore.Save(settings);
        if (settings.AirPlayEnabled && startReceivers)
            await engineHost.StartAirPlayAsync(settings.ToAirPlayStartDto());
    }

    private async void OnClearTrustClick(object sender, RoutedEventArgs e)
    {
        trustStore.ClearAll();
        await engineHost.SetTrustedKeysAsync([]);
        RefreshTrustedDevicesList();
    }

    private async void OnRefreshDiagnostics(object sender, RoutedEventArgs e) => await RefreshDiagnosticsAsync();

    private async void OnConfigureFirewallClick(object sender, RoutedEventArgs e)
    {
        string enginePath = Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Engine.exe");
        await Task.Run(() => NetworkDiagnostics.TryAddPrivateFirewallRules(enginePath));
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
            settings, net, miracastReportCache, airplayStatusSummary, "1.0.0");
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
        wiredCaptureWindow?.Close();
        CloseLivePlayer();
        activePinDialog?.Close();
        miracast.Dispose();
        trayIcon?.Dispose();
        await engineHost.DisposeAsync();
    }

    private void OnOpenWiredCapture(object sender, RoutedEventArgs e)
    {
        if (wiredCaptureWindow is not null)
        {
            wiredCaptureWindow.Activate();
            return;
        }

        wiredCaptureWindow = new WiredCaptureWindow(settingsStore.DataDirectory, trustStore, settings) { Owner = this };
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
