using Avalonia.Controls.Primitives;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private readonly HashSet<string> online = [];
    private Control StatusChip(string status) =>
        new Border
        {
            Background = Bg, Padding = new(10, 4), CornerRadius = new(PillRadius), VerticalAlignment = VerticalAlignment.Center,
            Child = Label((status switch { "Ready" => "✓ ", "Off" => "○ ", "Checking" => "◌ ", _ => "! " }) + T(status),
                Caption, false, status == "Ready" ? Green : Sub)
        };

    private Control DeviceCard(string id, string status, string action, Action click)
    {
        var title = Row(Icon(id), Label(T(id), Heading, true));
        var info = ActionButton(T("Details"), () => Details(T("Information"), Label(T(id + "Details"))));
        var actions = Row(ActionButton(T(action), click, true), info);
        var hint = Label(T(id + "Hint"), Body, false, Sub);
        if (id == "HDMI" || (id == "AirPlay" && smart != true))
            return Card(Split(Stack(Row(title, StatusChip(status)), hint), actions));
        var content = Stack(Split(title, StatusChip(status)), hint, actions);
        content.Spacing = SectionGap;
        return Card(content);
    }

    private Control DevicesPanel()
    {
        var layout = Design.ActiveLayout;
        string listStyle = layout.DeviceListStyle.ToLowerInvariant();
        var content = Stack();
        content.Spacing = SectionGap;

        Control BuildReceiversSection()
        {
            var sec = Stack();
            sec.Spacing = SectionGap;
            if (!Platform.Available) return sec;
            sec.Children.Add(Label(T("Wireless"), Heading, true));
            var apple = DeviceCard("AirPlay", appleState, Settings.AirPlayEnabled ? "StopReceiving" : "Receive", () => _ = Receive(ReceiverAction.AirPlay));
            if (smart == true)
                sec.Children.Add(Split(apple, DeviceCard("Smart", "Off", "Receive", () => _ = Receive(ReceiverAction.SmartView)), "*,*"));
            else sec.Children.Add(apple);
            var audioOnlyToggle = Toggle("AudioOnlyAirPlayToggle", Settings.AirPlayAudioOnlyEnabled);
            audioOnlyToggle.IsCheckedChanged += (_, _) => _ = SetAudioOnlyAirPlayAsync(audioOnlyToggle.IsChecked == true);
            sec.Children.Add(Card(Split(Label(T("AudioOnlyAirPlayHint"), Caption, false, Sub), audioOnlyToggle)));
            if (appleDetail != null) sec.Children.Add(Label(appleDetail));
            if (appleState == "Error") sec.Children.Add(ActionButton(T("Fix"), () => FixConnection(false)));
            if (appleState == "Connected") sec.Children.Add(ActionButton(T("ShowPlayer"), () => _ = Receive(ReceiverAction.ShowPlayer)));
            return sec;
        }

        Control BuildDevicesSection()
        {
            var sec = Stack();
            sec.Spacing = SectionGap;
            sec.Children.Add(Label(T("Connect"), Heading, true));
            var android = DeviceCard("Android", phoneReady ? "Ready" : "Off", "Open", () => Go("Android"));
            var vr = DeviceCard("VR", headsetReady ? "Ready" : "Off", "Open", () => Go("VR"));
            if (listStyle == "list")
            {
                sec.Children.Add(android);
                sec.Children.Add(vr);
                if (Platform.CanCapture) sec.Children.Add(DeviceCard("HDMI", "Off", "Open", () => _ = Receive(ReceiverAction.Hdmi)));
            }
            else if (listStyle == "grid")
            {
                var grid = new WrapPanel { ItemWidth = 360, ItemHeight = 175 };
                android.Margin = new(0, 0, SectionGap, SectionGap);
                vr.Margin = new(0, 0, SectionGap, SectionGap);
                grid.Children.Add(android);
                grid.Children.Add(vr);
                if (Platform.CanCapture)
                {
                    var hdmi = DeviceCard("HDMI", "Off", "Open", () => _ = Receive(ReceiverAction.Hdmi));
                    hdmi.Margin = new(0, 0, SectionGap, SectionGap);
                    grid.Children.Add(hdmi);
                }
                sec.Children.Add(grid);
            }
            else
            {
                sec.Children.Add(Split(android, vr, "*,*"));
                if (Platform.CanCapture) sec.Children.Add(DeviceCard("HDMI", "Off", "Open", () => _ = Receive(ReceiverAction.Hdmi)));
            }
            if (!Platform.Available || smart != true)
            {
                var why = ActionButton(T("Why"), () => Details(T("UnavailableTitle"), Stack(
                    Label(T(Platform.Available ? "SmartDetails" : Platform.CustomTitleBar ? "Missing" : "LinuxIntro")),
                    ActionButton(T("Retry"), () => { CloseDetails(); smart = null; Refresh(); _ = Probe(); }))));
                sec.Children.Add(Split(Split(Label(T("UnavailableTitle"), Body, true), Row(
                    Label(Platform.Available ? T("Smart") : T("Wireless") + " · " + T("HDMI"), Caption, false, Sub),
                    StatusChip(smart == null ? "Checking" : "Unavailable"))), why));
            }
            return sec;
        }

        Control BuildQuickActionsSection()
        {
            var buttons = Row(ActionButton(T("Fix"), () => FixConnection(false)), ActionButton(T("Guide"), ConnectionGuide));
            if (sessions.Count > 0)
                buttons.Children.Add(ActionButton(T("OpenSessionGrid"), OpenSessionGrid, true));
            return Split(Label(T("Remembered"), Heading, true), buttons);
        }

        Control BuildRecentDevicesSection()
        {
            var sec = Stack();
            sec.Spacing = SectionGap;
            if (!layout.Sections.Any(s => s.Id == "quickActions" && s.Visible))
                sec.Children.Add(Label(T("Remembered"), Heading, true));
            var saved = model.Saved;
            if (saved.Count == 0)
            {
                sec.Children.Add(Card(Stack(Label(T("Start"), Heading, true), Label(T("StartHint"), Body, false, Sub))));
                return sec;
            }
            if (listStyle == "grid")
            {
                var wrap = new WrapPanel();
                foreach (var device in DeviceList.Sorted(saved, online))
                {
                    var row = RememberedDeviceRow(device);
                    row.Width = 360;
                    row.Margin = new(0, 0, SectionGap, SectionGap);
                    wrap.Children.Add(row);
                }
                sec.Children.Add(wrap);
            }
            else
            {
                foreach (var device in DeviceList.Sorted(saved, online))
                    sec.Children.Add(RememberedDeviceRow(device));
            }
            return sec;
        }

        foreach (var sec in layout.Sections)
        {
            if (!sec.Visible) continue;
            content.Children.Add(sec.Id switch
            {
                "receivers" => BuildReceiversSection(),
                "devices" => BuildDevicesSection(),
                "quickActions" => BuildQuickActionsSection(),
                "recentDevices" => BuildRecentDevicesSection(),
                _ => Stack()
            });
        }
        return content;
    }

    private void ConnectionGuide() => SetupWizard(T("Guide"), ["AndroidDetails", "AirPlayDetails", "HDMIDetails"], 0);

    private void SetupWizard(string title, string[] steps, int step, Func<Control>? extra = null)
    {
        var actions = Row();
        if (step > 0) actions.Children.Add(ActionButton(T("Back"), () => SetupWizard(title, steps, step - 1, extra)));
        if (step < steps.Length - 1)
            actions.Children.Add(ActionButton(T("Next"), () => SetupWizard(title, steps, step + 1, extra), true));
        else actions.Children.Add(ActionButton(T("Done"), CloseDetails, true));
        var panel = Stack(Label($"{step + 1} / {steps.Length}", Body, true, Purple), Label(T(steps[step])), actions);
        if (extra != null)
        {
            panel.Children.Add(extra());
        }
        Details(title, panel);
    }

    private Control RememberedDeviceRow(TrustedDevice device)
    {
        var key = device.Mode switch { ReceiverMode.AirPlay => "AirPlay", ReceiverMode.Miracast => "Smart", _ => "Android" };
        int days = DeviceList.DaysSince(device.LastSeenUtc, DateTimeOffset.UtcNow);
        string statusText = device.Blocked
            ? T("BlockedTag")
            : online.Contains(device.DeviceId) ? T("Ready") : days switch { 0 => T("Today"), 1 => T("Yesterday"), _ => T("Days", days) };
        var time = Label(statusText, Caption, false, device.Blocked ? WarningBrush : Sub);
        ToolTip.SetTip(time, device.LastSeenUtc.LocalDateTime.ToString("F"));
        var name = Label(device.Name, Body, true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.MaxLines = 1;
        var options = Named(ActionButton("⋯", () => {}), T("More"));
        void Change(bool remove)
        {
            var box = Field("DeviceName", device.Name, 64);
            var body = Stack(remove ? Label(device.Name) : box);
            body.Children.Add(ActionButton(T(remove ? "Remove" : "Save"), async () =>
            {
                try
                {
                    var db = Platform.Devices();
                    bool ok = remove ? db.Remove(device.DeviceId, device.Mode)
                        : db.Rename(device.DeviceId, box.Text?.Trim() ?? "", device.Mode);
#if WINDOWS
                    if (ok && remove && receiver != null) await receiver.Forget(device);
#else
                    await Task.CompletedTask;
#endif
                    if (ok && remove)
                    {
                        Settings.ForgetView(device.Mode, device.DeviceId);
                        TrySave();
                    }
                    CloseDetails();
                    Refresh();
                    if (!ok) Notify("Failed");
                }
                catch { CloseDetails(); Notify("Failed"); }
            }, true));
            Details(T(remove ? "Remove" : "Rename"), body);
        }
        options.Flyout = new Flyout
        {
            Content = Stack(
                ActionButton(T("Rename"), () => { options.Flyout?.Hide(); Change(false); }),
                ActionButton(T(device.Blocked ? "UnblockDevice" : "BlockDevice"), async () =>
                {
                    options.Flyout?.Hide();
                    bool target = !device.Blocked;
                    Platform.Devices().SetBlocked(device.DeviceId, device.Name, device.Mode, target);
#if WINDOWS
                    if (receiver != null) await receiver.SetDeviceBlocked(device, target);
#else
                    await Task.CompletedTask;
#endif
                    Refresh();
                }),
                ActionButton(T("Remove"), () => { options.Flyout?.Hide(); Change(true); }))
        };
        return Card(Split(Split(Icon(key), Stack(name, time), "Auto,*"),
            Row(ActionButton(T("Reconnect"), () => Reconnect(device)), options)));
    }

    private void Reconnect(TrustedDevice device)
    {
        if (device.Mode is ReceiverMode.AndroidUsb or ReceiverMode.AndroidWifi)
        {
            preferred = device.DeviceId;
            Go(Headset.Detect(device.Name) != null ? "VR" : "Android");
            return;
        }
        if (device.Mode == ReceiverMode.AirPlay && AppleOn)
        {
            if (appleState == "Connected") _ = Receive(ReceiverAction.ShowPlayer);
            else Details(T("AirPlay"), Label(T("AirPlayDetails")));
            return;
        }
        _ = Receive(device.Mode == ReceiverMode.Miracast ? ReceiverAction.SmartView : ReceiverAction.AirPlay);
    }

    private Control HistoryPanel()
    {
        var entries = model.History.Read();
        var headerRow = Split(
            ActionButton(T("OpenAndroidPage"), () => Go("Android")),
            ActionButton(T("Clear"), () =>
            {
                try { model.History.Clear(); Refresh(); }
                catch { Notify("Failed"); }
            }));
        if (entries.Count == 0)
            return Stack(Card(Label(T("Empty"))), ActionButton(T("OpenAndroidPage"), () => Go("Android")));
        var history = Stack(headerRow);
        foreach (var entry in entries)
        {
            string title = string.IsNullOrWhiteSpace(entry.DeviceName)
                ? entry.Method
                : $"{entry.DeviceName} · {entry.Method}";
            history.Children.Add(Card(Split(Label(title, Body, true), Label(entry.Started.LocalDateTime.ToString("g"), Caption, false, Sub))));
        }
        return history;
    }
}
