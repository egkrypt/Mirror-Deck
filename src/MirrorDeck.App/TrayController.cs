using Avalonia.Controls;
using Avalonia.Threading;

namespace MirrorDeck.Desktop;

internal sealed class TrayController : IDisposable
{
    private readonly Shell shell;
    private readonly TrayIcon trayIcon;
    private readonly NativeMenu menu;
    private bool disposed;

    public TrayController(Shell shell, WindowIcon icon)
    {
        this.shell = shell;
        menu = new NativeMenu();
        menu.NeedsUpdate += (_, _) => RebuildMenu();

        trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "Mirror Deck",
            Menu = menu,
            IsVisible = true
        };
        trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(shell.ToggleFromTray);

        if (Application.Current is { } app)
            TrayIcon.SetIcons(app, [trayIcon]);

        Refresh();
    }

    public void Refresh()
    {
        if (disposed) return;
        var snapshot = shell.BuildTraySnapshot();
        trayIcon.ToolTipText = TrayMenuModel.BuildTooltip(snapshot);
        RebuildMenu(snapshot);
    }

    private void RebuildMenu() => RebuildMenu(shell.BuildTraySnapshot());

    private void RebuildMenu(TraySnapshot snapshot)
    {
        if (disposed) return;
        menu.Items.Clear();

        menu.Items.Add(new NativeMenuItem(TrayMenuModel.BuildHeaderText(snapshot)) { IsEnabled = false });
        menu.Items.Add(new NativeMenuItemSeparator());

        // Devices
        if (snapshot.ActiveSessions.Count == 0)
        {
            menu.Items.Add(new NativeMenuItem(TrayMenuModel.NoDevicesLabel()) { IsEnabled = false });
            menu.Items.Add(new NativeMenuItem(TrayMenuModel.DisabledRecordLabel()) { IsEnabled = false });
        }
        else
        {
            var openGrid = new NativeMenuItem(T("OpenSessionGrid"));
            openGrid.Click += (_, _) => shell.OpenSessionGrid();
            menu.Items.Add(openGrid);
            foreach (var session in snapshot.ActiveSessions)
                menu.Items.Add(BuildSessionSubmenu(session));
        }
        menu.Items.Add(new NativeMenuItemSeparator());

        // Receivers
        var airplay = new NativeMenuItem(TrayMenuModel.AirPlayLabel(snapshot))
        {
            IsEnabled = snapshot.AirPlaySupported,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = snapshot.AirPlaySupported && snapshot.AirPlayState is "Ready" or "Connected" or "Starting"
        };
        airplay.Click += (_, _) => shell.TrayToggleAirPlay();
        menu.Items.Add(airplay);

        var audioOnly = new NativeMenuItem(TrayMenuModel.AudioOnlyAirPlayLabel(snapshot))
        {
            IsEnabled = snapshot.AirPlaySupported,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = snapshot.AirPlaySupported && snapshot.AirPlayAudioOnly
        };
        audioOnly.Click += (_, _) => shell.TrayToggleAudioOnlyAirPlay();
        menu.Items.Add(audioOnly);

        var androidWifi = new NativeMenuItem(T("AndroidWirelessTray"))
        {
            IsEnabled = snapshot.AndroidWirelessAvailable
        };
        androidWifi.Click += (_, _) => shell.TrayOpenAndroid();
        menu.Items.Add(androidWifi);
        menu.Items.Add(new NativeMenuItemSeparator());

        // Tools
        var fix = new NativeMenuItem(T("FixMenu"));
        fix.Click += (_, _) => shell.TrayOpenFixConnection();
        menu.Items.Add(fix);

        var openRecordings = new NativeMenuItem(T("OpenRecordingsFolder"));
        openRecordings.Click += (_, _) => shell.TrayOpenRecordingsFolder();
        menu.Items.Add(openRecordings);

        var openScreenshots = new NativeMenuItem(T("OpenScreenshotsFolder"));
        openScreenshots.Click += (_, _) => shell.TrayOpenScreenshotsFolder();
        menu.Items.Add(openScreenshots);
        menu.Items.Add(new NativeMenuItemSeparator());

        // Appearance
        var themeMenu = new NativeMenu();
        foreach (var pref in new[] { ThemePreference.System, ThemePreference.Dark, ThemePreference.Light })
        {
            var item = new NativeMenuItem(T(pref.ToString()))
            {
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = string.Equals(snapshot.ActiveThemeId, "default", StringComparison.OrdinalIgnoreCase) && snapshot.Theme == pref
            };
            item.Click += (_, _) => shell.TraySetTheme(pref);
            themeMenu.Items.Add(item);
        }
        if (snapshot.AvailableThemes is { Count: > 0 } themes)
        {
            themeMenu.Items.Add(new NativeMenuItemSeparator());
            foreach (var (tid, tname) in themes)
            {
                string capturedId = tid;
                var customItem = new NativeMenuItem(tname)
                {
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = string.Equals(snapshot.ActiveThemeId, capturedId, StringComparison.OrdinalIgnoreCase)
                };
                customItem.Click += (_, _) => shell.TraySetCustomTheme(capturedId);
                themeMenu.Items.Add(customItem);
            }
        }
        menu.Items.Add(new NativeMenuItem(T("Display")) { Menu = themeMenu });

        var layoutMenu = new NativeMenu();
        if (snapshot.AvailableLayouts is { Count: > 0 } layouts)
        {
            foreach (var (lid, lname) in layouts)
            {
                string capturedLid = lid;
                var lItem = new NativeMenuItem(lname)
                {
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = string.Equals(snapshot.ActiveLayoutId, capturedLid, StringComparison.OrdinalIgnoreCase)
                };
                lItem.Click += (_, _) => shell.TraySetCustomLayout(capturedLid);
                layoutMenu.Items.Add(lItem);
            }
        }
        else
        {
            layoutMenu.Items.Add(new NativeMenuItem(snapshot.LayoutName)
            {
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = true
            });
        }
        menu.Items.Add(new NativeMenuItem(T("Layout")) { Menu = layoutMenu });
        menu.Items.Add(new NativeMenuItemSeparator());

        // App actions
        var settingsItem = new NativeMenuItem(T("SettingsMenu"));
        settingsItem.Click += (_, _) => shell.TrayOpenSettings();
        menu.Items.Add(settingsItem);

        var updateItem = new NativeMenuItem(T("UpdatesMenu"));
        updateItem.Click += (_, _) => shell.TrayCheckUpdates();
        menu.Items.Add(updateItem);

        var aboutItem = new NativeMenuItem(T("AboutFeaturesMenu"));
        aboutItem.Click += (_, _) => shell.TrayOpenAbout();
        menu.Items.Add(aboutItem);

        menu.Items.Add(new NativeMenuItemSeparator());
        var quitItem = new NativeMenuItem(T("QuitApp"));
        quitItem.Click += (_, _) => shell.QuitApp();
        menu.Items.Add(quitItem);
    }

    private NativeMenuItem BuildSessionSubmenu(SessionInfo session)
    {
        var sub = new NativeMenu();
        bool isReceiverPlayer = session.Kind is SessionKind.AirPlay or SessionKind.Miracast;

        bool windowAvailable = isReceiverPlayer || session.Kind == SessionKind.Hdmi || shell.HasEmbeddedViewer(session);
        bool mediaAvailable = shell.CanManageMedia(session);
        var showHide = new NativeMenuItem(T("TrayShowHide")) { IsEnabled = windowAvailable };
        showHide.Click += (_, _) => shell.TrayToggleSessionWindow(session);
        sub.Items.Add(showHide);

        var fullscreen = new NativeMenuItem(T("Fullscreen"))
        {
            IsEnabled = windowAvailable
        };
        fullscreen.Click += (_, _) => shell.TrayToggleSessionFullscreen(session);
        sub.Items.Add(fullscreen);

        var screenshot = new NativeMenuItem(T("TrayScreenshot")) { IsEnabled = mediaAvailable };
        screenshot.Click += (_, _) => shell.TrayScreenshotSession(session);
        sub.Items.Add(screenshot);

        bool recording = session.Recording != RecordingState.Off;
        var record = new NativeMenuItem(T(recording ? "TrayStopRecording" : "TrayStartRecording"))
        {
            IsEnabled = mediaAvailable,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = recording
        };
        record.Click += (_, _) => shell.TrayToggleSessionRecording(session);
        sub.Items.Add(record);

        if (isReceiverPlayer)
        {
            var cleanFeed = new NativeMenuItem(T("CleanFeedMenu"))
            {
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = session.Options.Streaming
            };
            cleanFeed.Click += (_, _) => shell.TrayToggleSessionCleanFeed(session);
            sub.Items.Add(cleanFeed);
        }
        else
        {
            sub.Items.Add(new NativeMenuItem(TrayMenuModel.CleanFeedDisabledLabel()) { IsEnabled = false });
        }
        sub.Items.Add(new NativeMenuItemSeparator());

        var disconnect = new NativeMenuItem(T("CastEnd"));
        disconnect.Click += (_, _) => shell.TrayDisconnectSession(session);
        sub.Items.Add(disconnect);

        return new NativeMenuItem(TrayMenuModel.SessionLabel(session)) { Menu = sub };
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (Application.Current is { } app)
            TrayIcon.SetIcons(app, []);
        trayIcon.IsVisible = false;
        trayIcon.Dispose();
    }
}
