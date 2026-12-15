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
        var content = Stack();
        content.Spacing = SectionGap;
        if (Platform.Available)
        {
            content.Children.Add(Label(T("Wireless"), Heading, true));
            var apple = DeviceCard("AirPlay", appleState, Settings.AirPlayEnabled ? "StopReceiving" : "Receive", () => _ = Receive(ReceiverAction.AirPlay));
            if (smart == true)
                content.Children.Add(Split(apple, DeviceCard("Smart", "Off", "Receive", () => _ = Receive(ReceiverAction.SmartView)), "*,*"));
            else content.Children.Add(apple);
            var audioOnlyToggle = Toggle("AudioOnlyAirPlayToggle", Settings.AirPlayAudioOnlyEnabled);
            audioOnlyToggle.IsCheckedChanged += (_, _) => _ = SetAudioOnlyAirPlayAsync(audioOnlyToggle.IsChecked == true);
            content.Children.Add(Card(Split(Label(T("AudioOnlyAirPlayHint"), Caption, false, Sub), audioOnlyToggle)));
            if (appleDetail != null) content.Children.Add(Label(appleDetail));
            if (appleState == "Error") content.Children.Add(ActionButton(T("Fix"), () => FixConnection(false)));
            if (appleState == "Connected") content.Children.Add(ActionButton(T("ShowPlayer"), () => _ = Receive(ReceiverAction.ShowPlayer)));
        }
        var android = DeviceCard("Android", phoneReady ? "Ready" : "Off", "Open", () => Go("Android"));
        var vr = DeviceCard("VR", headsetReady ? "Ready" : "Off", "Open", () => Go("VR"));
        content.Children.Add(Label(T("Connect"), Heading, true));
        content.Children.Add(Split(android, vr, "*,*"));
        if (Platform.CanCapture) content.Children.Add(DeviceCard("HDMI", "Off", "Open", () => _ = Receive(ReceiverAction.Hdmi)));
        if (!Platform.Available || smart != true)
        {
            var why = ActionButton(T("Why"), () => Details(T("UnavailableTitle"), Stack(
                Label(T(Platform.Available ? "SmartDetails" : Platform.CustomTitleBar ? "Missing" : "LinuxIntro")),
                ActionButton(T("Retry"), () => { CloseDetails(); smart = null; Refresh(); _ = Probe(); }))));
            content.Children.Add(Split(Split(Label(T("UnavailableTitle"), Body, true), Row(
                Label(Platform.Available ? T("Smart") : T("Wireless") + " · " + T("HDMI"), Caption, false, Sub),
                StatusChip(smart == null ? "Checking" : "Unavailable"))), why));
        }


        var saved = model.Saved;
        content.Children.Add(Split(Label(T("Remembered"), Heading, true), Row(
            ActionButton(T("Fix"), () => FixConnection(false)), ActionButton(T("Guide"), ConnectionGuide))));
        if (saved.Count == 0)
            content.Children.Add(Card(Stack(Label(T("Start"), Heading, true), Label(T("StartHint"), Body, false, Sub))));
        foreach (var device in DeviceList.Sorted(saved, online))
            content.Children.Add(RememberedDeviceRow(device));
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
        if (entries.Count == 0) return Card(Label(T("Empty")));
        var history = Stack(ActionButton(T("Clear"), () =>
        {
            try { model.History.Clear(); Refresh(); }
            catch { Notify("Failed"); }
        }));
        foreach (var entry in entries)
            history.Children.Add(Card(Split(Label(entry.Method), Label(entry.Started.LocalDateTime.ToString("g"), Caption, false, Sub))));
        return history;
    }
}
