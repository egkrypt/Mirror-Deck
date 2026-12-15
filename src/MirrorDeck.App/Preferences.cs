using Avalonia.Controls.Primitives;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private void SelectPreset(QualityPreset preset)
    {
        if (busy || discovery?.Temporary == true) { Notify("Busy"); return; }
        if (preset == QualityPreset.Custom)
        {
            var width = Field("Width", Settings.MaxWidth.ToString(), 4);
            var height = Field("Height", Settings.MaxHeight.ToString(), 4);
            var mbps = Field("Bitrate", Settings.VideoMbps.ToString(), 3);
            var buffer = Field("Buffer", Settings.VideoBufferMs.ToString(), 3);
            var codec = Choice("Channels", ["H.264", "H.265"], Settings.AllowH265 ? 1 : 0);
            var fps = Field("FPS", Settings.MaxFps.ToString(), 2);
            Details(T("Custom"), Stack(Label(T("Width")), width, Label(T("Height")), height, Label(T("FPS")), fps, Label(T("Bitrate")), mbps, Label(T("Buffer")), buffer, Label(T("Channels")), codec,
                ActionButton(T("Save"), () =>
                {
                    if (!int.TryParse(mbps.Text, out int b) || b is < 1 or > 100 ||
                        !int.TryParse(buffer.Text, out int ms) || ms is < 0 or > 500 ||
                        !int.TryParse(width.Text, out int w) || w is < 640 or > 3840 ||
                        !int.TryParse(height.Text, out int h) || h is < 480 or > 2160 ||
                        !int.TryParse(fps.Text, out int f) || f is < 15 or > 60)
                    {
                        ToolTip.SetTip(width, "640–3840 × 480–2160 · 15–60 FPS");
                        ToolTip.SetIsOpen(width, true);
                        return;
                    }
                    Settings.VideoMbps = b; Settings.VideoBufferMs = ms; Settings.AllowH265 = codec.SelectedIndex == 1;
                    Settings.MaxWidth = w; Settings.MaxHeight = h; Settings.MaxFps = f;
                    SetPerformance(preset);
                }, true)));
        }
        else SetPerformance(preset);
    }

    private void SetPerformance(QualityPreset preset)
    {
        Settings.ApplyPreset(preset);
        CloseDetails();
        if (page is "Android" or "VR")
        {
            foreach (var (mode, button) in presetButtons)
                button.Background = mode == preset ? SelectedBrush : Brushes.Transparent;
            var side = (DockPanel)perf.Parent!;
            side.Children.Remove(perf);
            perf = PerformanceFlyout();
            DockPanel.SetDock(perf, Dock.Bottom);
            side.Children.Insert(0, perf);
        }
        else Refresh();
#if WINDOWS
        if (receiver != null) _ = receiver.ApplyQualitySettings(Settings);
#endif
        if (!model.Testing) TrySave();
    }

    private Control perf = null!;
    private readonly Dictionary<QualityPreset, Button> presetButtons = [];

    private Control PerformanceFlyout()
    {
        var button = ActionButton(T("Performance"), () => {});
        button.Content = Stack(Label(T("Local"), Caption, false, Sub),
            Label(PresetName(Settings.Preset), Body, true, Purple),
            Label($"{Settings.MaxHeight}p · {Settings.MaxFps} fps", Caption, false, Sub));
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new(16);
        button.Margin = new(12);
        var menu = Stack();
        var flyout = new Flyout { Content = menu };
        foreach (var mode in Enum.GetValues<QualityPreset>())
            menu.Children.Add(ActionButton(PresetName(mode), () => { flyout.Hide(); SelectPreset(mode); }, mode == Settings.Preset));
        button.Flyout = flyout;
        return button;
    }

    private Control SettingsPanel()
    {
        var name = Field("Name", Settings.DisplayName, 63);
        var theme = Choice("Display", [T("System"), T("Dark"), T("Light")], (int)Settings.Theme);
        var hover = Toggle("FullscreenHover", Settings.FullscreenHover);
        hover.IsCheckedChanged += (_, _) => { Settings.FullscreenHover = hover.IsChecked == true; TrySave(); };
        var keepAwake = Toggle("KeepAwake", Settings.KeepAwakeDuringSessions);
        keepAwake.IsCheckedChanged += (_, _) =>
        {
            Settings.KeepAwakeDuringSessions = keepAwake.IsChecked == true;
            awakeGuard.SetEnabled(Settings.KeepAwakeDuringSessions);
            TrySave();
        };
        var matchDisplay = Toggle("AutoAdvertisedDisplay", Settings.AutoAdvertisedDisplay);
        matchDisplay.IsVisible = Platform.Available;
        matchDisplay.IsCheckedChanged += (_, _) =>
        {
            Settings.AutoAdvertisedDisplay = matchDisplay.IsChecked == true;
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyAdvertisedDisplay(Settings.AutoAdvertisedDisplay);
#endif
        };
        var startWin = Toggle("StartWithWindows", Settings.StartWithWindows);
        var startMin = Toggle("StartMinimized", Settings.StartMinimized);
        startWin.IsVisible = startMin.IsVisible = Platform.Available;
        var monitorIds = new List<string> { string.Empty };
        var monitorLabels = new List<string> { T("TargetMonitorAuto") };
        if (OperatingSystem.IsWindows())
        {
            foreach (var mon in MirrorDeck.Platform.Windows.MonitorEnumerator.Enumerate())
            {
                monitorIds.Add(mon.Id);
                monitorLabels.Add(mon.Label);
            }
        }
        int monIdx = monitorIds.FindIndex(id => string.Equals(id, Settings.TargetMonitor, StringComparison.OrdinalIgnoreCase));
        if (monIdx < 0) monIdx = 0;
        var monitorChoice = Choice("TargetMonitor", monitorLabels.ToArray(), monIdx);
        monitorChoice.IsVisible = Platform.Available;
        monitorChoice.SelectionChanged += (_, _) =>
        {
            int i = monitorChoice.SelectedIndex;
            if (i < 0 || i >= monitorIds.Count) return;
            Settings.TargetMonitor = monitorIds[i];
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyTargetMonitor(Settings.TargetMonitor);
#endif
        };
        void SaveStartup()
        {
            Settings.StartWithWindows = startWin.IsChecked == true;
            Settings.StartMinimized = startMin.IsChecked == true;
            TrySave();
#if WINDOWS
            if (!model.Testing)
            {
                if (receiver != null) _ = receiver.ApplyStartupSettings(Settings.StartWithWindows, Settings.StartMinimized);
                else if (OperatingSystem.IsWindows()) MirrorDeck.App.DesktopReceiver.SyncAutostart(Settings.StartWithWindows, Settings.StartMinimized);
            }
#endif
        }
        startWin.IsCheckedChanged += (_, _) => SaveStartup();
        startMin.IsCheckedChanged += (_, _) => SaveStartup();
        var closeBehavior = Choice("CloseBehavior", [T("CloseBehaviorTray"), T("CloseBehaviorQuit")], Settings.CloseToTray ? 0 : 1);
        closeBehavior.SelectionChanged += (_, _) =>
        {
            Settings.CloseToTray = closeBehavior.SelectedIndex == 0;
            Settings.CloseToTrayNoticed = true;
            TrySave();
        };
        var toolbarPos = Choice("ToolbarPosition", [
            T("ToolbarBottom"), T("ToolbarTop"), T("ToolbarLeft"), T("ToolbarRight"), T("ToolbarFloating"), T("ToolbarHidden")
        ], (int)Settings.ToolbarPosition);
        toolbarPos.SelectionChanged += (_, _) =>
        {
            Settings.ToolbarPosition = (ToolbarPosition)toolbarPos.SelectedIndex;
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyToolbarPosition(Settings.ToolbarPosition);
#endif
        };
        var autoReconnectAndroid = Toggle("AutoReconnectAndroid", Settings.AutoReconnectKnownAndroid);
        autoReconnectAndroid.IsCheckedChanged += (_, _) =>
        {
            Settings.AutoReconnectKnownAndroid = autoReconnectAndroid.IsChecked == true;
            TrySave();
        };
        var settingsCardControls = Stack(Label(T("Name"), Heading, true), Label(T("SettingsHint"), Body, false, Sub),
            name, Label(T("Display")), theme, Label(T("ToolbarPosition")), toolbarPos, Label(T("CloseBehavior")), closeBehavior, hover, keepAwake, matchDisplay, autoReconnectAndroid);
        if (Platform.Available)
        {
            settingsCardControls.Children.Add(Label(T("TargetMonitor")));
            settingsCardControls.Children.Add(monitorChoice);
        }
        settingsCardControls.Children.Add(startWin);
        settingsCardControls.Children.Add(startMin);
        settingsCardControls.Children.Add(ActionButton(T("Save"), () =>
            {
                if (string.IsNullOrWhiteSpace(name.Text) || name.Text.Any(char.IsControl)) { name.Focus(); return; }
                Settings.DisplayName = AppSettings.NormalizeDisplayName(name.Text);
                name.Text = Settings.DisplayName;
                Settings.Theme = (ThemePreference)theme.SelectedIndex;
                Refresh();
                RefreshTray();
#if WINDOWS
                if (receiver != null)
                {
                    _ = receiver.ApplyTheme(Settings.Theme);
                    _ = receiver.ApplyDisplayName(Settings.DisplayName);
                }
#endif
                if (TrySave()) Notify("Saved");
            }, true));
        var controls = Stack(Card(settingsCardControls),
            Card(Stack(Label(T("Performance"), Heading, true), Label(T("PerformanceHint")), PerformanceFlyout())));
        if (Settings.SettingsVersion > SettingsStore.CurrentVersion)
            controls.Children.Insert(0, Card(Label(T("SettingsNewer"))));
        if (Platform.Available)
        {
            controls.Children.Add(Card(Stack(Label(T("Network"), Heading, true), Label(T(Platform.PrivateNetwork ? "Private" : "Public")),
                Label(T("AdvancedHint")), ActionButton(T("Advanced"), () => _ = Receive(ReceiverAction.Advanced)))));
            controls.Children.Add(AudioOutputPanel());
            controls.Children.Add(AccessControlPanel());
        }
        controls.Children.Add(ShortcutsPanel());
        if (Platform is MirrorDeck.Platform.Linux.LinuxPlatform linux)
        {
            var auto = Toggle("Autostart", linux.Enabled);
            auto.IsCheckedChanged += (_, _) =>
            {
                try { linux.Enabled = auto.IsChecked == true; Notify("Saved"); }
                catch { Notify("Failed"); }
            };
            controls.Children.Add(Card(Stack(Label(T("Network"), Heading, true), Label(T("LinuxNetwork")), auto,
                Label(T("AutoStartHint"), Caption, false, Sub), ActionButton(T("UsbFix"), () =>
                    Confirm("UsbConfirm", async () =>
                    {
                        await linux.InstallUsbRule(runner, lifetime.Token);
                        Notify("UsbReady");
                    })))));
        }
        controls.Children.Add(UpdatePanel());
        controls.Children.Add(MediaSettingsPanel());
        controls.Children.Add(ToolsPanel());
        controls.Children.Add(Card(Stack(Label(T("Logs"), Heading, true), Label(T("LogsHint"), Body, false, Sub),
            ActionButton(T("OpenLogs"), () =>
            {
                try { Directory.CreateDirectory(model.Log.LogsDirectory); Link(model.Log.LogsDirectory); }
                catch { Notify("Failed"); }
            }))));
        controls.Children.Add(Card(Stack(Label(T("About"), Heading, true), Label(T("License")),
            Row(
                ActionButton(T("WhatsNewBtn"), ShowWhatsNewDialog, true),
                ActionButton(T("AllFeaturesBtn"), ShowFeaturesDrawer),
                ActionButton(T("AboutLink"), () => Link("https://github.com/egkrypt/Mirror-Deck/blob/main/THIRD-PARTY-NOTICES.md"))))));
        return controls;
    }

    private Control ShortcutsPanel()
    {
        var registry = new HotkeyRegistry(Settings.Hotkeys);
        var feedback = Label("", Caption, false, WarningBrush);
        feedback.IsVisible = false;
        var list = Stack();
        var buttons = new Dictionary<HotkeyAction, Button>();

        void SaveHotkeys()
        {
            Settings.Hotkeys = registry.ExportOverrides();
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyHotkeys(Settings.Hotkeys);
#endif
        }

        void RefreshLabels()
        {
            foreach (var binding in registry.All)
                if (buttons.TryGetValue(binding.Action, out var btn))
                    btn.Content = binding.Chord.Format();
        }

        foreach (var binding in registry.All)
        {
            var action = binding.Action;
            Button? chordButton = null;
            bool capturing = false;
            chordButton = ActionButton(binding.Chord.Format(), () =>
            {
                capturing = true;
                feedback.IsVisible = false;
                chordButton!.Content = T("ShortcutPress");
                chordButton.Focus();
            });
            chordButton.MinWidth = 132;
            chordButton.LostFocus += (_, _) =>
            {
                if (!capturing) return;
                capturing = false;
                chordButton.Content = registry.Format(action);
            };
            chordButton.KeyDown += (_, e) =>
            {
                if (!capturing) return;
                e.Handled = true;
                if (e.Key == Avalonia.Input.Key.Escape && e.KeyModifiers == Avalonia.Input.KeyModifiers.None)
                {
                    capturing = false;
                    chordButton.Content = registry.Format(action);
                    return;
                }
                string? keyName = KeyChord.NormalizeKey(e.Key.ToString());
                if (keyName == null) return;
                var mods = e.KeyModifiers;
                var candidate = new KeyChord(keyName,
                    mods.HasFlag(Avalonia.Input.KeyModifiers.Control),
                    mods.HasFlag(Avalonia.Input.KeyModifiers.Alt),
                    mods.HasFlag(Avalonia.Input.KeyModifiers.Shift));
                var result = registry.TryRebind(action, candidate);
                capturing = false;
                if (!result.Succeeded)
                {
                    feedback.Text = result.Error ?? T("Failed");
                    feedback.IsVisible = true;
                    chordButton.Content = registry.Format(action);
                    return;
                }
                feedback.IsVisible = false;
                chordButton.Content = registry.Format(action);
                SaveHotkeys();
            };
            buttons[action] = chordButton;

            var reset = ActionButton(T("Reset"), () =>
            {
                capturing = false;
                feedback.IsVisible = false;
                registry.Reset(action);
                RefreshLabels();
                SaveHotkeys();
            });
            list.Children.Add(Split(Label(binding.Label), Row(chordButton, reset)));
        }

        var resetAll = ActionButton(T("ResetShortcuts"), () =>
        {
            feedback.IsVisible = false;
            registry.ResetAll();
            RefreshLabels();
            SaveHotkeys();
        });

        return Card(Stack(Split(Label(T("Shortcuts"), Heading, true), resetAll), Label(T("ShortcutsHint"), Body, false, Sub), feedback, list));
    }

    private Control MediaSettingsPanel()
    {
        var shotsBox = Field("ScreenshotsFolderHint", Settings.ScreenshotsFolder, 512);
        var recsBox = Field("RecordingsFolderHint", Settings.RecordingsFolder, 512);
        var copyToggle = Toggle("CopyScreenshots", Settings.CopyScreenshotsToClipboard);
        copyToggle.IsCheckedChanged += (_, _) =>
        {
            Settings.CopyScreenshotsToClipboard = copyToggle.IsChecked == true;
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyMediaSettings(Settings.ScreenshotsFolder, Settings.CopyScreenshotsToClipboard, Settings.RecordingsFolder);
#endif
        };

        var currentRes = CleanFeedOptions.NormalizeResolution(Settings.CleanFeedWidth, Settings.CleanFeedHeight);
        int resIdx = Array.FindIndex(CleanFeedOptions.Resolutions, r => r.Width == currentRes.Width && r.Height == currentRes.Height);
        if (resIdx < 0) resIdx = 0;
        var cleanRes = Choice("CleanFeedResolution", CleanFeedOptions.Resolutions.Select(r => r.Label).ToArray(), resIdx);
        var cleanChroma = Choice("CleanFeedChroma", [T("ChromaBlack"), T("ChromaGreen"), T("ChromaBlue")], (int)Settings.CleanFeedChroma);

        void ApplyCleanFeedPrefs()
        {
            var chosen = CleanFeedOptions.Resolutions[Math.Clamp(cleanRes.SelectedIndex, 0, CleanFeedOptions.Resolutions.Length - 1)];
            Settings.CleanFeedWidth = chosen.Width;
            Settings.CleanFeedHeight = chosen.Height;
            Settings.CleanFeedChroma = (CleanFeedChroma)Math.Clamp(cleanChroma.SelectedIndex, 0, 2);
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyCleanFeedSettings(Settings.CleanFeedWidth, Settings.CleanFeedHeight, Settings.CleanFeedChroma);
#endif
        }

        cleanRes.SelectionChanged += (_, _) => ApplyCleanFeedPrefs();
        cleanChroma.SelectionChanged += (_, _) => ApplyCleanFeedPrefs();

        return Card(Stack(
            Label(T("MediaSettings"), Heading, true),
            Label(T("ScreenshotsFolder")),
            Split(shotsBox, ActionButton(T("OpenFolder"), TrayOpenScreenshotsFolder)),
            copyToggle,
            Label(T("RecordingsFolder")),
            Split(recsBox, ActionButton(T("OpenFolder"), TrayOpenRecordingsFolder)),
            Label(T("CleanFeedResolution")),
            cleanRes,
            Label(T("CleanFeedChroma")),
            cleanChroma,
            ActionButton(T("Save"), () =>
            {
                Settings.ScreenshotsFolder = shotsBox.Text?.Trim() ?? string.Empty;
                Settings.RecordingsFolder = recsBox.Text?.Trim() ?? string.Empty;
                if (TrySave())
                {
#if WINDOWS
                    if (receiver != null) _ = receiver.ApplyMediaSettings(Settings.ScreenshotsFolder, Settings.CopyScreenshotsToClipboard, Settings.RecordingsFolder);
#endif
                    Notify("Saved");
                }
            }, true)));
    }

    private Control AccessControlPanel()
    {
        var modes = new[] { AirPlayPinMode.FirstTime, AirPlayPinMode.EveryTime, AirPlayPinMode.FixedPassword };
        int modeIdx = Array.IndexOf(modes, Settings.AirPlayPinMode);
        if (modeIdx < 0) modeIdx = 0;
        var pinMode = Choice("PinModeLabel", [T("PinFirstTime"), T("PinEveryTime"), T("PinFixedPassword")], modeIdx);
        string storedPw = OperatingSystem.IsWindows() && Platform.Devices() is TrustStore ts ? ts.GetAirPlayPassword() : string.Empty;
        var pwBox = new TextBox
        {
            PasswordChar = '●',
            MaxLength = 63,
            Text = storedPw,
            PlaceholderText = T("PasswordHint")
        };
        var pwRow = Stack(Label(T("AccessPassword")), pwBox);
        pwRow.IsVisible = Settings.AirPlayPinMode == AirPlayPinMode.FixedPassword;
        var allowList = Toggle("AllowListOnly", Settings.AllowListOnly);
        var feedback = Label("", Caption, false, WarningBrush);
        feedback.IsVisible = false;

        async void ApplyAccess(string? password)
        {
            TrySave();
#if WINDOWS
            if (receiver != null) await receiver.ApplyAccessControl(Settings.AirPlayPinMode, password, Settings.AllowListOnly);
            else if (Platform.Devices() is TrustStore store && password != null) store.SetAirPlayPassword(password);
#else
            await Task.CompletedTask;
#endif
        }

        pinMode.SelectionChanged += (_, _) =>
        {
            feedback.IsVisible = false;
            var chosen = modes[Math.Clamp(pinMode.SelectedIndex, 0, modes.Length - 1)];
            pwRow.IsVisible = chosen == AirPlayPinMode.FixedPassword;
            Settings.AirPlayPinMode = chosen;
            if (chosen != AirPlayPinMode.FixedPassword || !string.IsNullOrEmpty(pwBox.Text))
                ApplyAccess(null);
            else TrySave();
        };
        allowList.IsCheckedChanged += (_, _) =>
        {
            Settings.AllowListOnly = allowList.IsChecked == true;
            ApplyAccess(null);
        };

        var items = Stack(
            Label(T("AccessControl"), Heading, true),
            Label(T("AccessControlHint"), Body, false, Sub),
            Label(T("PinModeLabel")),
            pinMode,
            pwRow,
            allowList,
            feedback,
            ActionButton(T("SavePassword"), () =>
            {
                string raw = pwBox.Text?.Trim() ?? string.Empty;
                if (Settings.AirPlayPinMode == AirPlayPinMode.FixedPassword && (raw.Length < 4 || raw.Any(char.IsControl)))
                {
                    feedback.Text = T("PasswordInvalid");
                    feedback.IsVisible = true;
                    return;
                }
                feedback.IsVisible = false;
                ApplyAccess(raw);
                Notify("Saved");
            }));

        var blocked = Platform.Devices().GetAll().Where(d => d.Blocked).ToList();
        if (blocked.Count > 0)
        {
            items.Children.Add(Label(T("BlockedDevices"), Body, true));
            foreach (var dev in blocked)
            {
                var d = dev;
                items.Children.Add(Split(Label($"{d.Name} ({d.Mode})"), ActionButton(T("UnblockDevice"), async () =>
                {
                    Platform.Devices().SetBlocked(d.DeviceId, d.Name, d.Mode, false);
#if WINDOWS
                    if (receiver != null) await receiver.SetDeviceBlocked(d, false);
#else
                    await Task.CompletedTask;
#endif
                    Refresh();
                })));
            }
        }
        return Card(items);
    }

    private Control AudioOutputPanel()
    {
        var ids = new List<string> { string.Empty };
        var combo = Choice("AudioOutputDevice", [T("AudioDefaultDevice")], 0);
        bool populating = false;
        var hint = Label(T("AudioDevicesHint"), Caption, false, Sub);

#if WINDOWS
        void Populate(AudioDeviceDto[] list)
        {
            populating = true;
            ids.Clear();
            ids.Add(string.Empty);
            var labels = new List<string> { T("AudioDefaultDevice") };
            foreach (var d in list)
            {
                ids.Add(d.Id);
                labels.Add(d.IsDefault ? $"{d.Name} (Default)" : d.Name);
            }
            combo.ItemsSource = labels;
            int idx = ids.IndexOf(Settings.AudioDeviceId ?? string.Empty);
            combo.SelectedIndex = idx >= 0 ? idx : 0;
            populating = false;
        }
#endif

        async Task LoadDevicesAsync()
        {
#if WINDOWS
            if (receiver == null) return;
            var list = await receiver.GetAudioDevices();
            Populate(list);
            if (list.Length > 0) hint.IsVisible = false;
#else
            await Task.CompletedTask;
#endif
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (populating || combo.SelectedIndex < 0 || combo.SelectedIndex >= ids.Count) return;
            Settings.AudioDeviceId = ids[combo.SelectedIndex];
            TrySave();
#if WINDOWS
            if (receiver != null) _ = receiver.ApplyAudioDevice(Settings.AudioDeviceId);
#endif
        };

#if WINDOWS
        if (receiver != null && !model.Testing) _ = LoadDevicesAsync();
#endif
        return Card(Stack(
            Label(T("AudioOutputSection"), Heading, true),
            Label(T("AudioOutputDevice")),
            Split(combo, ActionButton(T("RefreshAudioDevices"), () => _ = LoadDevicesAsync())),
            hint));
    }
}
