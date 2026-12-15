using System.Windows;
using System.Windows.Threading;
using MirrorDeck.Core;
using MirrorDeck.Miracast;

namespace MirrorDeck.App;

// WPF owns the existing player, PIN dialogs and capture controls. Avalonia owns
// application lifetime. The dispatchers exchange commands and immutable state.
public sealed class DesktopReceiver
{
    private readonly TaskCompletionSource<MainWindow> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public event Action<string, string?>? Changed;
    public event Action? SessionsChanged;

    public DesktopReceiver(AppSettings settings, string path, bool loopback = false, TrustStore? sharedTrust = null, SessionManager? sessions = null)
    {
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App { Embedded = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.InitializeComponent();
                ThemeManager.ApplyToApp(settings.Theme);
                var window = new MainWindow(new SettingsStore(path), settings, true, true, sharedTrust, sessions);
                window.InitializeDesktop((state, detail) => Changed?.Invoke(state, detail), () => SessionsChanged?.Invoke(), loopback);
                ready.SetResult(window);
                app.Run();
            }
            catch (Exception ex) { ready.TrySetException(ex); }
            finally { finished.TrySetResult(); }
        }) { IsBackground = true, Name = "Receiver UI" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public async Task Execute(ReceiverAction action, bool enable, CancellationToken token)
    {
        var window = await ready.Task.WaitAsync(token);
        await window.Dispatcher.InvokeAsync(() => window.ExecuteAsync(action, enable, token),
            DispatcherPriority.Normal, token).Task.Unwrap();
    }

    public async Task Forget(TrustedDevice removed)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.RevokeAsync(removed)).Task.Unwrap();
    }

    public async Task ApplyTheme(ThemePreference theme)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyThemePreference(theme));
    }

    public async Task ApplyCustomization(ThemePreference pref, ThemeTokens tokens, ToolbarPosition toolbarPos, bool compactHeader)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyCustomizationPreference(pref, tokens, toolbarPos, compactHeader));
    }

    public async Task ApplyHotkeys(Dictionary<string, string> hotkeys)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyHotkeysPreference(hotkeys));
    }

    public async Task ApplyToolbarPosition(ToolbarPosition position)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyToolbarPositionPreference(position));
    }

    public async Task ApplyMediaSettings(string screenshotsFolder, bool copyToClipboard, string recordingsFolder)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyMediaPreferences(screenshotsFolder, copyToClipboard, recordingsFolder));
    }

    public async Task UpdateAudioOnly(bool audioOnlyEnabled)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.UpdateAudioOnlyPreferenceAsync(audioOnlyEnabled)).Task.Unwrap();
    }

    public async Task TogglePlayerVisibility()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.ToggleLivePlayerVisibility);
    }

    public async Task TogglePlayerFullscreen()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.ToggleLivePlayerFullscreen);
    }

    public async Task TriggerPlayerScreenshot()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.TriggerLivePlayerScreenshot);
    }

    public async Task TogglePlayerRecording()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.ToggleLivePlayerRecording);
    }

    public async Task RotateLivePlayer()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.RotateLivePlayerWindow);
    }

    public async Task ToggleLivePlayerMute()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.ToggleLivePlayerAudioMute);
    }

    public async Task TogglePlayerCleanFeed()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.ToggleLivePlayerCleanFeedAsync).Task.Unwrap();
    }

    public async Task ApplyCleanFeedSettings(int width, int height, CleanFeedChroma chroma)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyCleanFeedPreferencesAsync(width, height, chroma)).Task.Unwrap();
    }

    public async Task ApplyQualitySettings(AppSettings updated)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyQualityPresetPreferenceAsync(updated)).Task.Unwrap();
    }

    public async Task ApplyAdvertisedDisplay(bool autoMatch)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyAdvertisedDisplayPreferenceAsync(autoMatch)).Task.Unwrap();
    }

    public async Task ApplyDisplayName(string displayName)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyDisplayNamePreferenceAsync(displayName)).Task.Unwrap();
    }

    public async Task ApplyAccessControl(AirPlayPinMode pinMode, string? password, bool allowListOnly)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyAccessControlPreferenceAsync(pinMode, password, allowListOnly)).Task.Unwrap();
    }

    public async Task SetDeviceBlocked(TrustedDevice device, bool blocked)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.SetDeviceBlockedAsync(device, blocked)).Task.Unwrap();
    }

    public async Task<AudioDeviceDto[]> GetAudioDevices()
    {
        var window = await ready.Task;
        return await window.Dispatcher.InvokeAsync(window.GetCachedAudioDevicesAsync).Task.Unwrap();
    }

    public async Task ApplyAudioDevice(string deviceId)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyAudioDevicePreferenceAsync(deviceId)).Task.Unwrap();
    }

    public static bool SyncAutostart(bool startWithWindows, bool startMinimized) =>
        StartupManager.SetEnabled(startWithWindows, startMinimized);

    public async Task ApplyStartupSettings(bool startWithWindows, bool startMinimized)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyStartupPreferences(startWithWindows, startMinimized));
    }

    public async Task ApplyTargetMonitor(string monitorId)
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(() => window.ApplyTargetMonitorPreferenceAsync(monitorId)).Task.Unwrap();
    }

    public async Task DisconnectActive()
    {
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.DisconnectActiveSessionFromTrayAsync).Task.Unwrap();
    }

    public async Task Shutdown()
    {
        if (finished.Task.IsCompleted) return;
        var window = await ready.Task;
        await window.Dispatcher.InvokeAsync(window.FinishDesktop).Task.Unwrap();
        await finished.Task;
    }

    public static bool SmartSupported()
    {
        var result = MiracastController.InspectCapability();
        return result.IsSupported && !result.HasExternalConflict;
    }
}

public partial class MainWindow
{
    private readonly bool embedded;
    private bool loopback;
    private Action<string, string?>? publish;
    private Action? sessionsChanged;
    private TaskCompletionSource<bool>? response;
    private bool? discovering;
    private bool listening;
    private void Publish(string state, string? detail = null) => publish?.Invoke(state, detail);
    private void NotifySessionsChanged() => sessionsChanged?.Invoke();

    internal void InitializeDesktop(Action<string, string?> changed, Action onSessionsChanged, bool test)
    {
        publish = changed;
        sessionsChanged = onSessionsChanged;
        loopback = test;
        PopulateUiFromSettings();
        loadingUi = false;
        networkWatch.Tick += CheckNetwork;
        if (!test) networkWatch.Start();
    }

    private void EmbeddedEvent(EngineEvent ev)
    {
        if (!embedded) return;
        switch (ev.Type)
        {
            case "AirPlayStatus":
                listening = ev.Active;
                if (!ev.Active) discovering = null;
                if (!ev.Success) Publish("Error", "ListenFailed");
                else if (!ev.Active) Publish("Off");
                else if (loopback || discovering == true) Publish("Ready", settings.DisplayName);
                else if (discovering == false) Publish("Error", "DiscoveryFailed");
                if (!ev.Success || !listening || loopback || discovering.HasValue)
                    response?.TrySetResult(ev.Success && (!listening || loopback || discovering == true));
                break;
            case "DiscoveryStatus":
                discovering = ev.Active;
                if (listening && settings.IsAirPlayReceiverActive)
                {
                    Publish(ev.Active ? "Ready" : "Error", ev.Active ? settings.DisplayName : "DiscoveryFailed");
                    response?.TrySetResult(ev.Active);
                }
                break;
            case "SessionEnded" when listening && (activeMode != ReceiverMode.AirPlay || activeId == (ev.DeviceId ?? "")):
                Publish("Ready", settings.DisplayName);
                break;
            case "EngineCrashed":
                Publish("Error", "AirPlayError");
                break;
        }
    }

    internal async Task ExecuteAsync(ReceiverAction action, bool enable, CancellationToken token)
    {
        if (closing) return;
        ThemeManager.ApplyCustomToApp(settings.Theme, ThemeManager.CurrentCustomTokens, ThemeManager.CompactHeader);
        if (!engineHost.IsConnected)
        {
            if (!await engineHost.StartAsync(settings.DisplayName, trustStore.GetAirPlayPublicKeys(), settings.ToAudioSettingsDto()))
                throw new InvalidOperationException("Receiver startup failed.");
            await engineHost.RequestAudioDevicesAsync();
        }
        token.ThrowIfCancellationRequested();
        if (action != ReceiverAction.AirPlay)
        {
            if (action == ReceiverAction.ShowPlayer)
            {
                activePlayer?.RestoreDevice();
                return;
            }
            loadingUi = true;
            PopulateUiFromSettings();
            loadingUi = false;
            RestoreFromTray();
            if (action == ReceiverAction.Hdmi) OpenCapture();
            if (action == ReceiverAction.Android) OpenAndroidPanel();
            await RefreshDiagnosticsAsync();
            if (action == ReceiverAction.SmartView && mirroringAvailable)
            {
                MiracastCardToggle.IsChecked = true;
                OnMiracastToggleChanged(this, new RoutedEventArgs());
            }
            return;
        }

        response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (enable)
            {
                settings.AirPlayEnabled = true;
                if (!await StartEmbeddedAirPlayAsync(token)) return;
            }
            else
            {
                settings.AirPlayEnabled = false;
                activePinDialog?.Close();
                if (activeMode == ReceiverMode.AirPlay) await DisconnectActiveSessionAsync();
                if (settings.AirPlayAudioOnlyEnabled)
                    await StartEmbeddedAirPlayAsync(token);
                else
                    await engineHost.StopAirPlayAsync();
            }
            var ok = await response.Task.WaitAsync(token);
            if (enable && !ok) settings.AirPlayEnabled = false;
            if (!ok && listening && !settings.IsAirPlayReceiverActive) await engineHost.StopAirPlayAsync();
        }
        catch
        {
            if (enable) settings.AirPlayEnabled = false;
            if (!settings.AirPlayAudioOnlyEnabled) await engineHost.StopAirPlayAsync();
            throw;
        }
        finally
        {
            response = null;
            AirPlayCardToggle.IsChecked = AppleEnableToggle.IsChecked = settings.AirPlayEnabled;
            settingsStore.Save(settings);
        }
    }

    internal async Task RevokeAsync(TrustedDevice removed)
    {
        if (activeMode == removed.Mode && activeId == removed.DeviceId) await DisconnectActiveSessionAsync();
        await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
        RefreshTrustedDevicesList();
    }

    internal void ApplyThemePreference(ThemePreference pref)
    {
        settings.Theme = pref;
        ThemeManager.ApplyToApp(pref);
        ThemeManager.ApplyWindowBackdrop(this, pref);
        if (activePlayer != null) ThemeManager.ApplyWindowBackdrop(activePlayer, pref);
    }

    internal void ApplyCustomizationPreference(ThemePreference pref, ThemeTokens tokens, ToolbarPosition toolbarPos, bool compactHeader)
    {
        settings.Theme = pref;
        settings.ToolbarPosition = toolbarPos;
        ThemeManager.ApplyCustomToApp(pref, tokens, compactHeader);
        ThemeManager.ApplyWindowBackdrop(this, pref, tokens);
        activePlayer?.ApplyAppearance(toolbarPos, compactHeader);
    }

    internal void ApplyHotkeysPreference(Dictionary<string, string> hotkeys)
    {
        settings.Hotkeys = new Dictionary<string, string>(hotkeys, StringComparer.Ordinal);
        activePlayer?.UpdateHotkeys(new HotkeyRegistry(settings.Hotkeys));
    }

    internal void ApplyToolbarPositionPreference(ToolbarPosition position)
    {
        settings.ToolbarPosition = position;
        activePlayer?.ApplyToolbarPosition(position);
    }

    internal void ApplyMediaPreferences(string screenshotsFolder, bool copyToClipboard, string recordingsFolder)
    {
        settings.ScreenshotsFolder = screenshotsFolder;
        settings.CopyScreenshotsToClipboard = copyToClipboard;
        settings.RecordingsFolder = recordingsFolder;
    }

    private async Task<bool> StartEmbeddedAirPlayAsync(CancellationToken token)
    {
        if (activeMode == ReceiverMode.Miracast || receiversPaused)
        {
            Publish("Error", "ReceiverBusy");
            return false;
        }
        var config = ApplyAdvertisedDisplay(settings.ToAirPlayStartDto(loopback, loopback));
        if (!loopback)
        {
            var lan = await Task.Run(() => NetworkDiagnostics.Inspect(false, false), token);
            token.ThrowIfCancellationRequested();
            if (!lan.HasActiveLan || lan.IsPublicNetworkProfile || !NetworkDiagnostics.CanReceive())
            {
                Publish("Error", "PrivateRequired");
                return false;
            }
            config = config with { BindIpv4 = lan.Adapters.FirstOrDefault(a =>
                !a.IsVirtual && a.IPv4 == settings.PreferredLanIpv4)?.IPv4 ?? lan.PrimaryLanIpv4 };
        }
        await engineHost.SetDeviceNameAsync(settings.DisplayName);
        await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
        token.ThrowIfCancellationRequested();
        discovering = null;
        await engineHost.StartAirPlayAsync(config);
        return true;
    }

    internal async Task UpdateAudioOnlyPreferenceAsync(bool audioOnlyEnabled)
    {
        settings.AirPlayAudioOnlyEnabled = audioOnlyEnabled;
        if (audioOnlyEnabled) settings.AirPlayAllowAudioOnly = true;
        AllowAudioOnlyToggle.IsChecked = settings.AirPlayAllowAudioOnly;
        settingsStore.Save(settings);
        if (closing || receiversPaused) return;
        if (embedded)
        {
            if (!engineHost.IsConnected)
            {
                if (!await engineHost.StartAsync(settings.DisplayName, trustStore.GetAirPlayPublicKeys(), settings.ToAudioSettingsDto()))
                    return;
                await engineHost.RequestAudioDevicesAsync();
            }
            if (settings.IsAirPlayReceiverActive)
                await StartEmbeddedAirPlayAsync(CancellationToken.None);
            else
            {
                activePinDialog?.Close();
                if (activeMode == ReceiverMode.AirPlay) await DisconnectActiveSessionAsync();
                await engineHost.StopAirPlayAsync();
            }
        }
        else if (startReceivers)
        {
            if (settings.IsAirPlayReceiverActive) await StartAppleAsync();
            else await engineHost.StopAirPlayAsync();
        }
    }

    internal void ToggleLivePlayerVisibility()
    {
        if (activePlayer == null) return;
        if (activePlayer.IsWindowVisible) activePlayer.HideDevice();
        else activePlayer.RestoreDevice();
    }

    internal void ToggleLivePlayerFullscreen()
    {
        if (activePlayer == null) return;
        if (!activePlayer.IsWindowVisible) activePlayer.RestoreDevice();
        activePlayer.ToggleFullscreen();
    }

    internal void TriggerLivePlayerScreenshot() => activePlayer?.TriggerScreenshot();
    internal void ToggleLivePlayerRecording() => activePlayer?.ToggleRecording();
    internal void RotateLivePlayerWindow() => activePlayer?.Rotate90();
    internal void ToggleLivePlayerAudioMute() => activePlayer?.ToggleMute();
    internal Task ToggleLivePlayerCleanFeedAsync() => ToggleCleanFeedAsync();
    internal async Task ApplyCleanFeedPreferencesAsync(int width, int height, CleanFeedChroma chroma)
    {
        var (w, h) = CleanFeedOptions.NormalizeResolution(width, height);
        settings.CleanFeedWidth = w;
        settings.CleanFeedHeight = h;
        settings.CleanFeedChroma = Enum.IsDefined(chroma) ? chroma : CleanFeedChroma.Black;
        if (cleanFeedWindow is { } cw && live is { IsCurrent: true })
        {
            var opts = CleanFeedOptions.FromSettings(settings);
            cw.UpdateOptions(activeDeviceName, opts);
            if (cw.SurfaceHandle != 0)
                await engineHost.AttachCleanFeedAsync(cw.SurfaceHandle, opts.ChromaRgb);
        }
    }

    private void SyncQualityUiFromSettings()
    {
        loadingUi = true;
        SelectComboByTag(PresetCombo, settings.Preset.ToString());
        SelectComboByTag(ResolutionCombo, $"{settings.MaxWidth}x{settings.MaxHeight}");
        SelectComboByTag(FpsCombo, settings.MaxFps.ToString());
        SelectComboByTag(ScalingCombo, settings.Scaling.ToString());
        AllowH265Toggle.IsChecked = settings.AllowH265;
        LowLatencyToggle.IsChecked = settings.LowLatency;
        CustomQualityRow.Visibility = settings.Preset == QualityPreset.Custom ? Visibility.Visible : Visibility.Collapsed;
        ShowMix();
        loadingUi = false;
    }

    internal void ApplyStartupPreferences(bool startWithWindows, bool startMinimized)
    {
        settings.StartWithWindows = startWithWindows;
        settings.StartMinimized = startMinimized;
        StartupManager.SetEnabled(startWithWindows, startMinimized);
        loadingUi = true;
        StartWithWindowsToggle.IsChecked = startWithWindows;
        loadingUi = false;
        settingsStore.Save(settings);
    }

    internal async Task ApplyTargetMonitorPreferenceAsync(string monitorId)
    {
        settings.TargetMonitor = monitorId ?? string.Empty;
        settingsStore.Save(settings);
        if (!closing && !receiversPaused && settings.AutoAdvertisedDisplay && settings.IsAirPlayReceiverActive)
        {
            if (embedded && engineHost.IsConnected)
                await StartEmbeddedAirPlayAsync(CancellationToken.None);
            else if (startReceivers)
                await StartAppleAsync();
        }
    }

    internal async Task<AudioDeviceDto[]> GetCachedAudioDevicesAsync()
    {
        if (cachedAudioDevices.Length == 0 && engineHost.IsConnected)
        {
            await engineHost.RequestAudioDevicesAsync();
            await Task.Delay(120);
        }
        return cachedAudioDevices;
    }

    internal async Task ApplyAudioDevicePreferenceAsync(string deviceId)
    {
        settings.AudioDeviceId = deviceId ?? string.Empty;
        settingsStore.Save(settings);
        loadingUi = true;
        SelectComboByTag(AudioDeviceCombo, settings.AudioDeviceId);
        if (AudioDeviceCombo.SelectedIndex < 0) AudioDeviceCombo.SelectedIndex = 0;
        loadingUi = false;
        await engineHost.UpdateAudioSettingsAsync(settings.ToAudioSettingsDto());
    }

    internal async Task ApplyAccessControlPreferenceAsync(AirPlayPinMode pinMode, string? password, bool allowListOnly)
    {
        settings.AirPlayPinMode = pinMode == AirPlayPinMode.Off ? AirPlayPinMode.FirstTime : pinMode;
        settings.AllowListOnly = allowListOnly;
        settings.AskEveryTime = settings.AirPlayPinMode == AirPlayPinMode.EveryTime;
        if (password is not null) trustStore.SetAirPlayPassword(password);
        settingsStore.Save(settings);
        loadingUi = true;
        SelectComboByTag(PinModeCombo, settings.AirPlayPinMode.ToString());
        AskEveryTimeToggle.IsChecked = settings.AskEveryTime;
        loadingUi = false;
        if (closing || receiversPaused || !settings.IsAirPlayReceiverActive) return;
        if (embedded && engineHost.IsConnected)
            await StartEmbeddedAirPlayAsync(CancellationToken.None);
        else if (startReceivers)
            await StartAppleAsync();
    }

    internal async Task SetDeviceBlockedAsync(TrustedDevice device, bool blocked)
    {
        trustStore.SetBlocked(device.DeviceId, device.Name, device.Mode, blocked);
        RefreshTrustedDevicesList();
        await engineHost.SetTrustedKeysAsync(trustStore.GetAirPlayPublicKeys());
        if (blocked && activeMode == device.Mode && string.Equals(activeId, device.DeviceId, StringComparison.OrdinalIgnoreCase))
            await DisconnectActiveSessionAsync();
    }

    internal async Task ApplyDisplayNamePreferenceAsync(string displayName)
    {
        string name = AppSettings.NormalizeDisplayName(displayName);
        HeaderDisplayNameBox.Text = name;
        SettingsDisplayNameBox.Text = name;
        if (settings.DisplayName == name) return;
        settings.DisplayName = name;
        settingsStore.Save(settings);
        UpdateGuides();
        await engineHost.SetDeviceNameAsync(name);
        if (closing || receiversPaused) return;
        if (settings.IsAirPlayReceiverActive)
        {
            if (embedded && engineHost.IsConnected)
                await StartEmbeddedAirPlayAsync(CancellationToken.None);
            else if (startReceivers)
                await StartAppleAsync();
        }
        if (settings.MiracastEnabled && startReceivers && mirroringAvailable && activeMode != ReceiverMode.Miracast)
        {
            miracast.Stop();
            await miracast.StartAsync(settings.DisplayName, settings.ToVideoSettingsDto(), settings.RequireApproval, settings.AskEveryTime, trustStore);
        }
    }

    internal async Task ApplyAdvertisedDisplayPreferenceAsync(bool autoMatch)
    {
        if (settings.AutoAdvertisedDisplay == autoMatch) return;
        settings.AutoAdvertisedDisplay = autoMatch;
        settingsStore.Save(settings);
        if (closing || receiversPaused || !settings.IsAirPlayReceiverActive) return;
        if (embedded && engineHost.IsConnected)
            await StartEmbeddedAirPlayAsync(CancellationToken.None);
        else if (startReceivers)
            await StartAppleAsync();
    }

    internal async Task ApplyQualityPresetPreferenceAsync(AppSettings updated)
    {
        bool restartAirPlay = settings.MaxWidth != updated.MaxWidth ||
            settings.MaxHeight != updated.MaxHeight ||
            settings.MaxFps != updated.MaxFps ||
            settings.AllowH265 != updated.AllowH265;
        settings.Preset = updated.Preset;
        settings.VideoMbps = updated.VideoMbps;
        settings.VideoBufferMs = updated.VideoBufferMs;
        settings.MaxWidth = updated.MaxWidth;
        settings.MaxHeight = updated.MaxHeight;
        settings.MaxFps = updated.MaxFps;
        settings.AllowH265 = updated.AllowH265;
        settings.LowLatency = updated.LowLatency;
        settings.Scaling = updated.Scaling;
        settings.AirPlayAudioBufferMs = updated.AirPlayAudioBufferMs;
        SyncQualityUiFromSettings();
        await ApplyQualityAndRestartIfNeededAsync(restartAirPlay);
    }
    internal Task DisconnectActiveSessionFromTrayAsync() => DisconnectActiveSessionAsync();

    internal async Task FinishDesktop()
    {
        closing = true;
        networkWatch.Stop();
        activePinDialog?.Close();
        wiredCaptureWindow?.Close();
        android?.Close();
        CloseLivePlayer();
        miracast.Dispose();
        await engineHost.DisposeAsync();
        Closing -= OnWindowClosing;
        Application.Current.Shutdown();
    }
}
