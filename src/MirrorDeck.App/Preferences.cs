using Avalonia.Controls.Primitives;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private void SelectPreset(QualityPreset preset)
    {
        if (session != null || busy || discovery?.Temporary == true) { Notify("Busy"); return; }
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
        var controls = Stack(Card(Stack(Label(T("Name"), Heading, true), Label(T("SettingsHint"), Body, false, Sub),
            name, Label(T("Display")), theme, hover, ActionButton(T("Save"), () =>
            {
                if (string.IsNullOrWhiteSpace(name.Text) || name.Text.Any(char.IsControl)) { name.Focus(); return; }
                Settings.DisplayName = name.Text.Trim();
                Settings.Theme = (ThemePreference)theme.SelectedIndex;
                Refresh();
#if WINDOWS
                if (receiver != null) _ = receiver.ApplyTheme(Settings.Theme);
#endif
                if (TrySave()) Notify("Saved");
            }, true))),
            Card(Stack(Label(T("Performance"), Heading, true), Label(T("PerformanceHint")), PerformanceFlyout())));
        if (Settings.SettingsVersion > SettingsStore.CurrentVersion)
            controls.Children.Insert(0, Card(Label(T("SettingsNewer"))));
        if (Platform.Available)
            controls.Children.Add(Card(Stack(Label(T("Network"), Heading, true), Label(T(Platform.PrivateNetwork ? "Private" : "Public")),
                Label(T("AdvancedHint")), ActionButton(T("Advanced"), () => _ = Receive(ReceiverAction.Advanced)))));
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
        controls.Children.Add(ToolsPanel());
        controls.Children.Add(Card(Stack(Label(T("Logs"), Heading, true), Label(T("LogsHint"), Body, false, Sub),
            ActionButton(T("OpenLogs"), () =>
            {
                try { Directory.CreateDirectory(model.Log.LogsDirectory); Link(model.Log.LogsDirectory); }
                catch { Notify("Failed"); }
            }))));
        controls.Children.Add(Card(Stack(Label(T("About"), Heading, true), Label(T("License")),
            ActionButton(T("AboutLink"), () => Link("https://github.com/egkrypt/Mirror-Deck/blob/main/THIRD-PARTY-NOTICES.md")))));
        return controls;
    }
}
