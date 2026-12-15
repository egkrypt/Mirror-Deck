using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using System.Diagnostics;

namespace MirrorDeck.Desktop;

public sealed partial class Shell : Window
{
    private readonly ShellModel model;
    private readonly RenderTargetBitmap brandMark = LoadBrand();
    private readonly Grid root = new();
    private string page = "Devices";
    private bool started;
    private bool? smart;
    private TextBlock message = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly ScrollViewer scroller = new();
    private TrayController? tray;
    private readonly PowerAwakeGuard awakeGuard;
    private readonly CustomizeStore customize;
    private IDisposable? customizeWatcher;
    private bool quitting;
    private AppSettings Settings => model.Settings;
    private IPlatform Platform => model.Platform;

    public Shell(ShellModel vm, bool smoke, bool minimized)
    {
        model = vm;
        customize = new CustomizeStore(vm.Platform.DataPath);
        awakeGuard = new PowerAwakeGuard(active =>
        {
            if (OperatingSystem.IsWindows()) MirrorDeck.Platform.Windows.PowerAwakeWindows.SetKeepAwake(active);
        });
        awakeGuard.SetEnabled(vm.Settings.KeepAwakeDuringSessions);
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) UpdateCaption(); };
        if (Platform is MirrorDeck.Platform.Linux.LinuxPlatform)
        {
            locator = new MirrorDeck.Platform.Linux.LinuxTools(Platform.DataPath);
            runner = new ProcessRunner(MirrorDeck.Platform.Linux.LinuxPlatform.Interrupt);
        }
        else
        {
            locator = new MirrorDeck.Platform.Windows.WindowsTools(Platform.DataPath);
            runner = new ProcessRunner(p => { p.Refresh(); p.CloseMainWindow(); }, MirrorDeck.Platform.Windows.ChildJob.Start);
        }
        poll.Tick += async (_, _) => await Scan();
        Title = T("App");
        Icon = new WindowIcon(brandMark);
        Closed += (_, _) => brandMark.Dispose();
        smart = smoke || !Platform.Available ? false : null;
        Width = 1080; Height = 780; MinWidth = 840; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Platform.CustomTitleBar) WindowDecorations = WindowDecorations.BorderOnly;
        if (Settings.ShellPlacement is { } pos && Screens.All.Any(screen =>
            screen.WorkingArea.Contains(new PixelPoint((int)pos.Left + 80, (int)pos.Top + 16))))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Math.Clamp(pos.Width, MinWidth, 4096);
            Height = Math.Clamp(pos.Height, MinHeight, 2160);
            Position = new((int)pos.Left, (int)pos.Top);
            if (pos.Maximized) WindowState = WindowState.Maximized;
        }
        Content = root;
        Refresh();
        Opened += async (_, _) =>
        {
            if (started) return;
            started = true;
            if (loopbackTest) { await TestReceiver(); return; }
            if (smoke)
            {
                if (Environment.GetCommandLineArgs().Contains("--test-viewer"))
                {
                    await TestAndroidHost();
                    Close();
                    return;
                }
                await Smoke();
                return;
            }
            tray = new TrayController(this, Icon!);
            customizeWatcher = customize.StartWatching(() => Avalonia.Threading.Dispatcher.UIThread.Post(ApplyCustomizationLive));
#if WINDOWS
            if (Platform.Available) _ = MirrorDeck.App.TaskbarJumpList.Register(Environment.ProcessPath);
#endif
            if (Platform.Available && Settings.AirPlayEnabled) await Receive(ReceiverAction.AirPlay);
            else if (Platform.Available && Settings.AirPlayAudioOnlyEnabled) await SetAudioOnlyAirPlayAsync(true);
            if (minimized)
            {
                if (Settings.CloseToTray) Hide();
                else WindowState = WindowState.Minimized;
            }
            if (!model.Testing) model.Log.Info("app", "started", ("os", Environment.OSVersion.Platform), ("arch", System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture));
            await Probe();
            await KnownDevices();
            if (!smoke && !loopbackTest && !minimized && !model.Testing)
            {
                if (!Settings.UpdateCheckPrompted)
                {
                    PromptUpdateConsent();
                }
                else
                {
                    if (Settings.AutoCheckUpdates)
                        _ = CheckForUpdateNoticeAsync();
                    if (!string.Equals(Settings.LastSeenWhatsNewVersion, UpdateService.Current, StringComparison.Ordinal))
                        ShowWhatsNewDialog();
                }
            }
        };
        Closing += async (_, e) =>
        {
            if (!quitting && !smoke && !loopbackTest && Settings.CloseToTray)
            {
                e.Cancel = true;
                if (!Settings.CloseToTrayNoticed)
                {
                    ShowFromTray();
                    Details(T("CloseToTrayTitle"), Stack(
                        Label(T("CloseToTrayBody")),
                        Row(
                            ActionButton(T("KeepInTray"), () =>
                            {
                                Settings.CloseToTrayNoticed = true;
                                TrySave();
                                CloseDetails();
                                Hide();
                            }, true),
                            ActionButton(T("QuitApp"), () =>
                            {
                                Settings.CloseToTray = false;
                                Settings.CloseToTrayNoticed = true;
                                TrySave();
                                CloseDetails();
                                QuitApp();
                            }))));
                    return;
                }
                Hide();
                return;
            }
            if (shutdown && (HasActiveCasts || discovery?.Temporary == true)) { e.Cancel = true; return; }
            if (!shutdown && (HasActiveCasts || busy || discovery?.Temporary == true))
            {
                e.Cancel = true;
                if (busy) { Notify("Busy"); return; }
                shutdown = true;
                await StopAllSessionsAsync();
                if (discovery?.Temporary == true)
                {
                    shutdown = false;
                    Details(T("StopWireless"), Stack(Label(T("Restore")), ActionButton(T("RestoreManual"), () =>
                    {
                        discovery.ConfirmRestarted();
                        CloseDetails();
                        Close();
                    })));
                    return;
                }
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(Close);
                return;
            }
            if (HasReceiver)
            {
                e.Cancel = true;
                if (stoppingReceiver) return;
                stoppingReceiver = true;
                lifetime.Cancel();
                await CloseReceiver();
                Avalonia.Threading.Dispatcher.UIThread.Post(Close);
                return;
            }
            poll.Stop();
            lifetime.Cancel();
            keyMapWindow?.Close();
            keyMapWindow = null;
            gridWindow?.Close();
            gridWindow = null;
            awakeGuard.Dispose();
            customizeWatcher?.Dispose();
            customizeWatcher = null;
            tray?.Dispose();
            tray = null;
            if (smoke) return;
            var last = Settings.ShellPlacement;
            if (WindowState == WindowState.Normal) Settings.ShellPlacement = new(Position.X, Position.Y, Width, Height, false);
            else if (WindowState == WindowState.Maximized)
                Settings.ShellPlacement = (last ?? new WindowPlacement(Position.X, Position.Y, 1080, 780, true)) with { Maximized = true };
            TrySave();
        };
    }

    private async Task Smoke()
    {
        foreach (var name in new[] { "Devices", "Settings", "Customize", "History", "VR", "Android" })
        {
            Go(name);
            if (name == "VR")
            {
                var initial = Selected;
                profile.SelectedItem = Headset.Profiles.Single(p => p.Transport == "AirPlay");
                if (adbOptions.IsVisible || start.IsEnabled != Platform.Available) throw new InvalidOperationException("AirPlay profile");
                profile.SelectedItem = initial;
                streaming.IsChecked = true;
                var original = Settings.Preset;
                SelectPreset(QualityPreset.Quality);
                if (streaming.IsChecked != true || Selected != initial) throw new InvalidOperationException("Lost options");
                SetPerformance(original);
                streaming.IsChecked = false;
            }
            await Task.Delay(180);
            var output = Environment.GetEnvironmentVariable("MIRRORDECK_UI_TEST_OUTPUT");
            if (output == null) continue;
            using var image = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            image.Render(this);
            image.Save(Path.Combine(output, name + ".png"), new PngBitmapEncoderOptions());
        }
        // Exercise the first-run choice without contacting GitHub or touching real settings.
        Go("Settings");
        PromptUpdateConsent();
        await Task.Delay(150);
        void Choose(string key) => drawer!.GetVisualDescendants().OfType<Button>()
            .Single(b => Equals(b.Content, T(key)))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Choose("KeepUpdatesOff");
        await Task.Delay(180);
        if (Settings.AutoCheckUpdates || !Settings.UpdateCheckPrompted ||
            Settings.LastSeenWhatsNewVersion != UpdateService.Current ||
            !drawer!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T("WhatsNewTitle", UpdateService.Current)))
            throw new InvalidOperationException("Release welcome or consent mismatch");
        Choose("AllFeaturesBtn");
        await Task.Delay(180);
        if (!drawer!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == T("AllFeaturesTitle")))
            throw new InvalidOperationException("Features drawer did not open");
        CloseDetails();
        Width = MinWidth;
        Height = MinHeight;
        Settings.Theme = ThemePreference.Light;
        Go("Devices");
        await Task.Delay(220);
        if (Environment.GetEnvironmentVariable("MIRRORDECK_UI_TEST_OUTPUT") is { } folder)
        {
            using var snapshot = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            snapshot.Render(this);
            snapshot.Save(Path.Combine(folder, "Small.png"), new PngBitmapEncoderOptions());
        }
        if (Platform.CustomTitleBar)
        {
            void Click(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var controls = (StackPanel)maximize!.Parent!;
            Click(maximize);
            await Task.Delay(160);
            if (WindowState != WindowState.Maximized) throw new InvalidOperationException("Maximize");
            Click(maximize);
            await Task.Delay(160);
            if (WindowState != WindowState.Normal) throw new InvalidOperationException("Restore");
            Click((Button)controls.Children[0]);
            await Task.Delay(160);
            if (WindowState != WindowState.Minimized) throw new InvalidOperationException("Minimize");
            WindowState = WindowState.Normal;
            Click((Button)controls.Children[2]);
        }
        else Close();
    }

    private bool phoneReady, headsetReady;
    private void UpdateTargets(List<AndroidTarget> detected)
    {
        online.Clear();
        phoneReady = headsetReady = false;
        foreach (var d in detected.Where(d => d.Authorized))
        {
            online.Add(d.LocalId);
            if (Headset.Detect(d.Model) != null) headsetReady = true;
            else phoneReady = true;
        }
    }

    private async Task KnownDevices()
    {
        if (page != "Devices" || model.Testing || locator.Find(Settings) is not { } installed) return;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var detected = await new Discovery(installed, runner, () => Platform.PrivateNetwork).List(timeout.Token).WaitAsync(timeout.Token);
            if (page != "Devices" || lifetime.IsCancellationRequested || drawer != null) return;
            UpdateTargets(detected);
            Refresh();
        }
        catch { /* The casting page explains tool and permission failures. */ }
    }

    private async Task Probe()
    {
        try
        {
#if WINDOWS
            smart = Platform.Available && await Task.Run(MirrorDeck.App.DesktopReceiver.SmartSupported).WaitAsync(TimeSpan.FromSeconds(8));
#else
            smart = false;
            await Task.CompletedTask;
#endif
        }
        catch { smart = false; }
        if (page == "Devices" && !lifetime.IsCancellationRequested && drawer == null) Refresh();
    }

    private bool TrySave()
    {
        if (Settings.SettingsVersion > SettingsStore.CurrentVersion) { Notify("SettingsNewer"); return false; }
        try { model.Save(); return true; }
        catch { model.Log.Warn("settings", "save", ("result", "failed")); Notify("Failed"); return false; }
    }

    private void Notify(string key)
    {
        message.Text = T(key);
        message.IsVisible = true;
    }

    private void Go(string target)
    {
        if (busy || discovery?.Temporary == true) { Notify("Busy"); return; }
        if (target != page)
        {
            serial = null;
            if (target is not ("Android" or "VR")) preferred = null;
        }
        page = target;
        scroller.Offset = default;
        Refresh();
        if (page == "Devices") _ = KnownDevices();
    }

    private ThemeTokens? ResolveCustomThemeTokens()
    {
        if (string.Equals(Settings.ActiveThemeId, "default", StringComparison.OrdinalIgnoreCase))
            return null;
        return customize.ResolveActiveTheme(Settings.ActiveThemeId).ToThemeTokens();
    }

    private ThemeTokens ResolveEffectiveThemeTokens() =>
        ResolveCustomThemeTokens() ?? ThemeCatalog.Resolve(
            Application.Current?.ActualThemeVariant == ThemeVariant.Light ? ThemePreference.Light : ThemePreference.Dark, true);

    private void Refresh()
    {
        if (lifetime.IsCancellationRequested) return;
        Application.Current!.RequestedThemeVariant = Settings.Theme switch
        {
            ThemePreference.Dark => ThemeVariant.Dark, ThemePreference.Light => ThemeVariant.Light, _ => ThemeVariant.Default
        };
        var activeLayoutDoc = customize.ResolveActiveLayout(Settings.ActiveLayoutId);
        Design.SetActive(ResolveCustomThemeTokens(), activeLayoutDoc);
        poll.Stop();
        ++generation;
        root.Children.Clear();
        drawer = null;
        Background = Bg;
        root.RowDefinitions = new(Platform.CustomTitleBar ? $"{(int)TitleBarHeight},*" : "0,*");
        if (Platform.CustomTitleBar) root.Children.Add(TitleBar());
        var navKeys = new[] { "Devices", "VR", "Customize", "History", "Settings" };

        if (ActiveTheme.BackgroundImage is { } bgPath && ThemeDocument.ValidateBackgroundImageFile(bgPath))
        {
            try
            {
                var bgImg = new Image
                {
                    Source = new Bitmap(bgPath),
                    Stretch = Stretch.UniformToFill,
                    Opacity = 0.22,
                    IsHitTestVisible = false
                };
                Grid.SetRow(bgImg, 1);
                root.Children.Add(bgImg);
            }
            catch { }
        }

        message = Label("", Body, false, Purple);
        message.IsVisible = false;
        var content = Stack(Label(T(page), TitleSize, true), message, page switch
        {
            "VR" => Casting(true),
            "Android" => Casting(false),
            "History" => HistoryPanel(),
            "Customize" => CustomizePanel(),
            "Settings" => SettingsPanel(),
            "FixConnection" => FixConnectionPanel(),
            _ => DevicesPanel()
        });
        content.Margin = new(PagePadding);
        content.Spacing = CardPadding;
        scroller.Content = content;
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var old = scroller.Parent as Panel;
        old?.Children.Remove(scroller);

        perf = PerformanceFlyout();
        Grid layout;
        string sidebarPos = activeLayoutDoc.Sidebar.Position.ToLowerInvariant();
        if (sidebarPos == "hidden")
        {
            var topNav = Row();
            topNav.Margin = new(12, 8);
            foreach (var key in navKeys)
            {
                var entry = ActionButton(T(key), () => Go(key));
                entry.Content = Row(Icon(key), Label(T(key), Caption, key == page));
                entry.Background = key == page ? Design.Selected : Brushes.Transparent;
                entry.BorderThickness = new(0);
                topNav.Children.Add(entry);
            }
            var bar = new Border { Background = Surface, BorderBrush = Edge, BorderThickness = new(0, 0, 0, BorderWidth), Child = topNav };
            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            dock.Children.Add(bar);
            dock.Children.Add(scroller);
            layout = new Grid();
            layout.Children.Add(dock);
        }
        else
        {
            bool rightSidebar = sidebarPos == "right";
            var side = new DockPanel
            {
                Background = Surface,
                LastChildFill = true,
                Margin = rightSidebar ? new(BorderWidth, 0, 0, 0) : new(0, 0, BorderWidth, 0)
            };
            DockPanel.SetDock(perf, Dock.Bottom);
            side.Children.Add(perf);
            var nav = Stack();
            nav.Margin = new(12, 20);
            foreach (var key in navKeys)
            {
                var entry = ActionButton(T(key), () => Go(key));
                entry.Content = Row(Icon(key), Label(T(key), Body, key == page));
                if (key == "VR") ((StackPanel)entry.Content!).Children.Add(Label(T("Beta"), Caption, true, Purple));
                entry.Background = key == page ? Design.Selected : Brushes.Transparent;
                entry.BorderThickness = new(0);
                entry.HorizontalAlignment = HorizontalAlignment.Stretch;
                entry.HorizontalContentAlignment = HorizontalAlignment.Left;
                entry.MinHeight = 44;
                nav.Children.Add(entry);
            }
            side.Children.Add(nav);
            int w = activeLayoutDoc.Sidebar.Width;
            layout = rightSidebar ? Split(scroller, side, $"*,{w}") : Split(side, scroller, $"{w},*");
        }
        Grid.SetRow(layout, 1);
        root.Children.Add(layout);
    }

    private Border? drawer;
    private Control? returnFocus;
    private CancellationTokenSource? pairPollCts;
    private void Details(string title, Control body)
    {
        if (drawer == null) returnFocus = FocusManager?.GetFocusedElement() as Control;
        CloseDetails();
        var close = ActionButton(T("Close"), CloseDetails);
        var panel = new Border
        {
            Width = Math.Min(440, Bounds.Width - PagePadding), HorizontalAlignment = HorizontalAlignment.Right,
            Background = Surface, Padding = new(PagePadding),
            Child = new ScrollViewer { Content = Stack(Split(Label(title, Heading, true), close), body) }
        };
        drawer = new Border { Background = Scrim, Child = panel };
        Grid.SetRow(drawer, 1);
        foreach (var item in root.Children)
            if (Grid.GetRow(item) == 1) item.IsEnabled = false;
        root.Children.Add(drawer);
        close.Focus();
    }

    private void CloseDetails()
    {
        pairPollCts?.Cancel();
        pairPollCts?.Dispose();
        pairPollCts = null;
        if (drawer == null) return;
        root.Children.Remove(drawer);
        drawer = null;
        foreach (var item in root.Children) item.IsEnabled = true;
        returnFocus?.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && drawer != null) { CloseDetails(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void Link(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Notify("Failed"); }
    }

    internal bool HasEmbeddedViewer(SessionInfo info) =>
        activeCasts.TryGetValue(info.RunId, out var c) && c.Session.Window != null;

    internal void QuitApp()
    {
        quitting = true;
        Close();
    }

    internal void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    internal void ToggleFromTray()
    {
        if (IsVisible && WindowState != WindowState.Minimized) Hide();
        else ShowFromTray();
    }

    internal TraySnapshot BuildTraySnapshot()
    {
        var active = sessions.Active;
        var themes = customize.LoadAllThemes().Select(t => (t.Id, t.Name)).ToList();
        var layouts = customize.LoadAllLayouts().Select(l => (l.Id, l.Name)).ToList();
        var activeLayoutDoc = customize.ResolveActiveLayout(Settings.ActiveLayoutId);
        return new TraySnapshot(
            UpdateService.Current,
            Platform.Available,
            appleState,
            Settings.AirPlayAudioOnlyEnabled,
            true,
            Settings.Theme,
            activeLayoutDoc.Name,
            active,
            themes,
            Settings.ActiveThemeId,
            layouts,
            activeLayoutDoc.Id);
    }

    private void UpdatePowerAwake() => awakeGuard.SetActiveSessions(sessions.Count);

    internal void RefreshTray()
    {
        UpdatePowerAwake();
        tray?.Refresh();
        gridWindow?.RefreshSessions();
    }

    internal void TrayToggleAirPlay() => _ = Receive(ReceiverAction.AirPlay);

    private void EnsureReceiver()
    {
#if WINDOWS
        if (receiver != null) return;
        receiver = new(Settings, loopbackTest ? Path.Combine(Path.GetTempPath(), "md-test-" + Guid.NewGuid()) : Platform.ConfigPath,
            loopbackTest && !testDiscovery, loopbackTest ? null : Platform.Devices() as TrustStore, sessions);
        receiver.Changed += (state, detail) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ReceiverState(state, detail));
        receiver.SessionsChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshTray);
        _ = receiver.ApplyCustomization(Settings.Theme, ResolveEffectiveThemeTokens(), Settings.ToolbarPosition, Design.IsCompactHeader);
#endif
    }

    internal async Task SetAudioOnlyAirPlayAsync(bool enabled)
    {
        Settings.AirPlayAudioOnlyEnabled = enabled;
        TrySave();
#if WINDOWS
        if (Platform.Available)
        {
            try
            {
                if (enabled) EnsureReceiver();
                if (receiver != null) await receiver.UpdateAudioOnly(enabled);
            }
            catch { Notify("Failed"); }
        }
#endif
        RefreshTray();
        if (page is "Devices" or "Settings" && drawer == null) Refresh();
    }

    internal void TrayToggleAudioOnlyAirPlay() => _ = SetAudioOnlyAirPlayAsync(!Settings.AirPlayAudioOnlyEnabled);

    internal void TrayOpenAndroid() { ShowFromTray(); Go("Android"); }
    internal void TrayOpenFixConnection() { ShowFromTray(); FixConnection(false); }
    internal void TrayOpenSettings() { ShowFromTray(); Go("Settings"); }
    internal void TrayCheckUpdates()
    {
        ShowFromTray();
        Details(T("CheckUpdate"), UpdatePanel(checkNow: true));
    }

    internal void TrayOpenAbout()
    {
        ShowFromTray();
        Details(T("About"), Stack(
            Label($"{T("App")} {UpdateService.Current}", Heading, true),
            Label(T("License")),
            Label(T("AboutFeaturesSummary"), Body, false, Sub),
            Row(
                ActionButton(T("WhatsNewBtn"), ShowWhatsNewDialog, true),
                ActionButton(T("AllFeaturesBtn"), ShowFeaturesDrawer)),
            ActionButton(T("AboutLink"), () => Link("https://github.com/egkrypt/Mirror-Deck/blob/main/THIRD-PARTY-NOTICES.md"))));
    }

    internal void ShowWhatsNewDialog()
    {
        Settings.LastSeenWhatsNewVersion = UpdateService.Current;
        TrySave();
        Details(T("WhatsNewTitle", UpdateService.Current), Stack(
            Label(T("WhatsNewBody")),
            Row(
                ActionButton(T("AllFeaturesBtn"), ShowFeaturesDrawer),
                ActionButton(T("Done"), CloseDetails, true))));
    }

    internal void ShowFeaturesDrawer()
    {
        Details(T("AllFeaturesTitle"), Stack(
            Card(Stack(Label(T("FeatCatAirPlay"), Body, true), Label(T("FeatCatAirPlayDesc"), Caption, false, Sub))),
            Card(Stack(Label(T("FeatCatAndroid"), Body, true), Label(T("FeatCatAndroidDesc"), Caption, false, Sub))),
            Card(Stack(Label(T("FeatCatViewer"), Body, true), Label(T("FeatCatViewerDesc"), Caption, false, Sub))),
            Card(Stack(Label(T("FeatCatCustomize"), Body, true), Label(T("FeatCatCustomizeDesc"), Caption, false, Sub))),
            Card(Stack(Label(T("FeatCatMultiTools"), Body, true), Label(T("FeatCatMultiToolsDesc"), Caption, false, Sub))),
            Row(
                ActionButton(T("OpenWikiLink"), () => Link("https://github.com/egkrypt/Mirror-Deck/wiki")),
                ActionButton(T("Close"), CloseDetails, true))));
    }

    internal void TraySetTheme(ThemePreference pref)
    {
        Settings.ActiveThemeId = "default";
        Settings.Theme = pref;
        TrySave();
        ApplyCustomizationLive();
    }

    internal void TraySetCustomTheme(string themeId)
    {
        Settings.ActiveThemeId = themeId;
        TrySave();
        ApplyCustomizationLive();
    }

    internal void TraySetCustomLayout(string layoutId)
    {
        var layout = customize.ResolveActiveLayout(layoutId);
        Settings.ActiveLayoutId = layout.Id;
        Settings.ToolbarPosition = layout.ToToolbarPosition();
        TrySave();
        ApplyCustomizationLive();
    }

    internal void TrayOpenRecordingsFolder()
    {
        string dir = MediaPaths.ResolveRecordingsDirectory(Settings.RecordingsFolder, Platform.DataPath);
        try { Directory.CreateDirectory(dir); Link(dir); }
        catch { Notify("Failed"); }
    }

    internal void TrayOpenScreenshotsFolder()
    {
        string dir = MediaPaths.ResolveScreenshotsDirectory(Settings.ScreenshotsFolder, Platform.DataPath);
        try { Directory.CreateDirectory(dir); Link(dir); }
        catch { Notify("Failed"); }
    }

    internal bool CanManageMedia(SessionInfo info) =>
        info.Kind is SessionKind.AirPlay or SessionKind.Miracast or SessionKind.Hdmi ||
        activeCasts.ContainsKey(info.RunId);

    private async Task SendReceiverCommandAsync(SessionInfo info, ViewerCommand command)
    {
#if WINDOWS
        if (receiver == null || sessions.Get(info.RunId) == null) return;
        try { await receiver.SendViewerCommandAsync(info.RunId, command); }
        catch (OperationCanceledException) { }
        catch { if (!shutdown) Notify("Failed"); }
#else
        await Task.CompletedTask;
#endif
    }

    internal async void TrayToggleSessionWindow(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Visibility);
        else if (activeCasts.TryGetValue(info.RunId, out var entry) && entry.Session.Window is { } viewer)
        {
            if (viewer.IsVisible) viewer.Hide();
            else viewer.Restore();
        }
        else ShowFromTray();
    }

    internal async void TrayToggleSessionFullscreen(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Fullscreen);
        else if (activeCasts.TryGetValue(info.RunId, out var entry) && entry.Session.Window is { } viewer)
        {
            viewer.Restore();
            viewer.ToggleFull();
        }
    }

    internal async void TrayScreenshotSession(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Screenshot);
        else if (activeCasts.TryGetValue(info.RunId, out var entry) && tools != null)
        {
            if (await CaptureSessionScreenshotAsync(entry) is { } file)
            {
                entry.TipText = T("SavedMedia", Path.GetFileName(file));
                entry.RefreshCard?.Invoke();
            }
            else Notify("Failed");
        }
    }

    internal async void TrayToggleSessionRecording(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Recording);
        else
        {
            await RestartCastWithAsync(info.RunId, e =>
            {
                string? nextRec = e.Request.Recording == null
                    ? MediaPaths.RecordingFile(Settings.RecordingsFolder, Platform.DataPath, e.Request.Target.Model)
                    : null;
                return (e.Request with { Recording = nextRec }, e.Preset);
            });
        }
    }

    internal async void TrayRotateSession(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Rotate);
        else
        {
            await RestartCastWithAsync(info.RunId, e =>
                (e.Request with { Rotation = (e.Request.Rotation + 90) % 360 }, e.Preset));
        }
    }

    internal async void TrayToggleSessionMute(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Mute);
        else
        {
            await RestartCastWithAsync(info.RunId, e =>
                (e.Request with { Audio = !e.Request.Audio }, e.Preset));
        }
    }

    internal async void TrayCycleSessionQuality(SessionInfo info)
    {
        if (info.Kind is SessionKind.AirPlay or SessionKind.Miracast) return;
        if (!activeCasts.ContainsKey(info.RunId)) return;
        await RestartCastWithAsync(info.RunId, e =>
        {
            var nextPreset = e.Preset switch
            {
                QualityPreset.Performance => QualityPreset.Balanced,
                QualityPreset.Balanced => QualityPreset.Quality,
                _ => QualityPreset.Performance
            };
            var nextReq = CastRequest.FromPreset(Settings, nextPreset, e.Request.Target, e.Headset) with
            {
                Control = e.Request.Control,
                Audio = e.Request.Audio,
                Crop = e.Request.Crop,
                Streaming = e.Request.Streaming,
                Auto = e.Request.Auto,
                Recording = e.Request.Recording,
                Pin = e.Request.Pin,
                AudioMode = e.Request.AudioMode,
                WindowX = e.Request.WindowX,
                WindowY = e.Request.WindowY,
                Rotation = e.Request.Rotation,
                ClipboardSync = e.Request.ClipboardSync,
                TurnScreenOff = e.Request.TurnScreenOff,
                StayAwake = e.Request.StayAwake,
                NewDisplay = e.Request.NewDisplay,
                StartApp = e.Request.StartApp,
                CameraMode = e.Request.CameraMode,
                CameraId = e.Request.CameraId,
                CameraFacing = e.Request.CameraFacing,
                CameraSize = e.Request.CameraSize,
                CameraFps = e.Request.CameraFps
            };
            return (nextReq, nextPreset);
        });
    }

    private void PromptUpdateConsent()
    {
        Details(T("UpdateConsentTitle"), Stack(
            Label(T("UpdateConsentBody")),
            Row(
                ActionButton(T("EnableUpdateChecks"), () =>
                {
                    Settings.AutoCheckUpdates = true;
                    Settings.UpdateCheckPrompted = true;
                    TrySave();
                    CloseDetails();
                    if (page == "Settings") Refresh();
                    _ = CheckForUpdateNoticeAsync();
                    if (!string.Equals(Settings.LastSeenWhatsNewVersion, UpdateService.Current, StringComparison.Ordinal))
                        ShowWhatsNewDialog();
                }, true),
                ActionButton(T("KeepUpdatesOff"), () =>
                {
                    Settings.AutoCheckUpdates = false;
                    Settings.UpdateCheckPrompted = true;
                    TrySave();
                    CloseDetails();
                    if (page == "Settings") Refresh();
                    if (!string.Equals(Settings.LastSeenWhatsNewVersion, UpdateService.Current, StringComparison.Ordinal))
                        ShowWhatsNewDialog();
                }))));
    }

    private async Task CheckForUpdateNoticeAsync()
    {
        try
        {
            var release = await updates.Check(Settings.BetaUpdates, lifetime.Token);
            if (release != null && !lifetime.IsCancellationRequested)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => Notify("UpdateAvailable"));
        }
        catch
        {
        }
    }

    internal async void TrayToggleSessionCleanFeed(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.CleanFeed);
        RefreshTray();
    }

    internal async void TrayDisconnectSession(SessionInfo info)
    {
        if (!activeCasts.ContainsKey(info.RunId))
            await SendReceiverCommandAsync(info, ViewerCommand.Disconnect);
        else
        {
            await StopCastAsync(info.RunId);
        }
        RefreshTray();
    }
}
