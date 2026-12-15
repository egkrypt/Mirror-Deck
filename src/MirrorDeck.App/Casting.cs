using Avalonia.Threading;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private readonly IToolLocator locator;
    private readonly IProcessRunner runner;
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private Discovery? discovery;
    private Tools? tools;
    private ScrcpyCastEngine? engine;
    private bool scanning, busy, shutdown, vr, changing, trustedLan;
    private int generation;
    private string? preferred;
    private string? serial;
    private AndroidTarget? active;
    private CancellationTokenSource? session;
    private Task? running;
    private ComboBox devices = new(), profile = new(), eye = new();
    private CheckBox audio = new(), control = new(), pin = new(), streaming = new(), adapt = new(), record = new();
    private TextBox crop = new();
    private TextBlock state = new(), issues = new(), wizardState = new();
    private StackPanel form = new(), sessionPanel = new();
    private Button start = new(), wireless = new(), usbButton = new();
    private Headset Selected => profile.SelectedItem as Headset ?? Headset.Profiles[0];
    private AndroidTarget? Device => devices.SelectedItem as AndroidTarget;

    private Control ToolsPanel()
    {
        var adb = Field("Adb", Settings.AdbPath, 512);
        var scrcpy = Field("Scrcpy", Settings.ScrcpyPath, 512);
        return Card(Stack(Label(T("Tools"), Heading, true), Label(T("TrustPath"), Body, false, Sub),
            Label(T("Adb")), adb, Label(T("Scrcpy")), scrcpy, ActionButton(T("SaveTools"), () =>
            {
                Settings.AdbPath = adb.Text?.Trim() ?? "";
                Settings.ScrcpyPath = scrcpy.Text?.Trim() ?? "";
                if (TrySave()) { tools = null; Notify("Saved"); }
            }), ActionButton(T("Offline"), Offline)));
    }

    private void Offline() => Details(T("Offline"), Stack(Label(T("OfflineText")), ActionButton(T("Settings"), () => Go("Settings"))));

    private void DisplayError(Exception ex)
    {
        var key = ex is CastException error ? error.Reason switch
        {
            CastError.Crop => "CropError", CastError.Offline => "DeviceOffline", CastError.Missing => "MissingDevice",
            CastError.Failed => "FailedCast", _ => error.Reason.ToString()
        } : "FailedCast";
        state.Text = wizardState.Text = T(key);
        Notify(key);
    }

    private async Task Operation(Func<Task> work)
    {
        if (busy || session != null || scanning) { Notify("Busy"); return; }
        busy = true;
        try { await work(); }
        catch (Exception ex) { CloseDetails(); DisplayError(ex); }
        finally { busy = false; }
    }

    private void Confirm(string key, Func<Task> work)
    {
        Details(T("Confirm"), Stack(Label(T(key)), ActionButton(T("Confirm"), () =>
        {
            CloseDetails();
            _ = Operation(work);
        }, true)));
    }

    private void Pair()
    {
        var endpoint = Field("Endpoint", "", 22);
        var code = Field("Code", "", 6);
        code.PasswordChar = '●';
        Details(T("Pair"), Stack(Label(T("PairHelp")), endpoint, code, ActionButton(T("Pair"), () =>
        {
            CloseDetails();
            _ = Operation(async () =>
            {
                await discovery!.Pair(endpoint.Text ?? "", code.Text ?? "", lifetime.Token);
                code.Text = "";
                await Scan(true);
            });
        }, true)));
    }

    private Control Casting(bool headset)
    {
        vr = headset;
        online.Clear();
        state = Label(T("Checking"), Body, true, Purple);
        wizardState = Label(T("Waiting"));
        issues = Label("", Caption, false, Sub);
        start = ActionButton(T("CastStart"), () => _ = StartSession(), true);
        start.MinHeight = 44;
        start.MinWidth = 152;
        start.FontSize = 16;
        start.IsEnabled = false;
        usbButton = ActionButton(T("StopWireless"), () => _ = Operation(async () =>
        {
            await discovery!.Restore();
            await Scan(true);
        }));
        wireless = ActionButton(T("GoWireless"), () =>
        {
            if (Device is not { } usb) return;
            Confirm("ConfirmWireless", async () =>
            {
                serial = (await discovery!.Wireless(usb, lifetime.Token)).Serial;
                await Scan(true);
            });
        });
        devices = Named(new ComboBox { PlaceholderText = T("Target"), HorizontalAlignment = HorizontalAlignment.Stretch }, T("Device"));
        profile = Named(new ComboBox { ItemsSource = Headset.Profiles, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch }, T("Model"));
        control = Toggle("Control", false);
        audio = Toggle("Audio", !vr);
        record = Toggle("Record", false);
        streaming = Toggle("Streaming", false);
        pin = Toggle("Pin", false);
        adapt = Toggle("Auto", false);
        eye = Choice("View", [T("Eyes"), T("LeftEye"), T("RightEye")], 0);
        crop = Field("Crop", "", 24);
        EyeChanged();
        eye.SelectionChanged += (_, _) => EyeChanged();
        profile.SelectionChanged += (_, _) =>
        {
            eye.SelectedIndex = 0;
            UpdateSelection();
        };
        devices.SelectionChanged += (_, _) =>
        {
            if (changing) return;
            serial = Device?.Serial;
            if (vr && Device != null) profile.SelectedItem = Headset.Detect(Device.Model) ?? Headset.Profiles.First(p => p.Id == "generic");
            UpdateSelection();
        };
        var wizard = ActionButton(T("Guide"), () => SetupWizard(T("Guide"), vr ? Selected.Steps : ["AndroidDetails", "PairHelp"], 0, () => wizardState));
        var panel = Stack();
        sessionPanel = Stack();
        form = Stack();
        if (vr)
        {
            var report = ActionButton(T("Report"), () => Link("https://github.com/egkrypt/Mirror-Deck/issues/new?template=headset-report.yml&model=" +
                Uri.EscapeDataString(Selected.ToString()) + "&title=" + Uri.EscapeDataString("[VR Deck] " + Selected)));
            form.Children.Add(Split(profile, report));
            form.Children.Add(issues);
        }
        var found = model.Testing ? null : locator.Find(Settings);
        bool installed = found != null;
        if (installed && tools != found)
        {
            tools = found;
            discovery = new Discovery(found!, runner, () => Platform.CustomTitleBar ? Platform.PrivateNetwork : trustedLan);
            engine = new ScrcpyCastEngine(found!, runner, discovery);
        }
        if (!installed)
        {
            tools = null; discovery = null; engine = null;
            state.Text = T("InstallHelp");
            var get = ActionButton(T("ToolInstall"), () => _ = Operation(async () =>
            {
                state.Text = T("Checking");
                await locator.InstallAsync(lifetime.Token);
                if (locator.Find(Settings) == null) { Notify("TrustPath"); return; }
                Refresh();
            }), true);
            form.Children.Add(Card(Stack(Label(T("ToolIntro")), Row(get, ActionButton(T("Offline"), Offline)))));
        }
        else
        {
            form.Children.Add(Split(devices, ActionButton(T("Scan"), () => _ = Scan())));
            if (!Platform.CustomTitleBar)
            {
                var consent = Toggle("AllowLinuxWireless", false);
                trustedLan = false;
                consent.IsCheckedChanged += (_, _) => { trustedLan = consent.IsChecked == true; _ = Scan(); };
                form.Children.Add(consent);
            }
        }
        form.Children.Add(Split(state, wizard));
        if (vr)
        {
            form.Children.Add(Split(Label(T("View")), eye, "120,*"));
            form.Children.Add(crop);
            form.Children.Add(streaming);
            form.Children.Add(ActionButton(T("Discord"), () => Details(T("Discord"), Label(T("DiscordHelp")))));
        }
        else
        {
            form.Children.Add(control);
            form.Children.Add(pin);
            if (Platform.Available)
                form.Children.Add(ActionButton(T("NativeSetup"), () => _ = Receive(ReceiverAction.Android)));
        }

        var presets = new WrapPanel();
        foreach (var preset in new[] { QualityPreset.Performance, QualityPreset.Balanced, QualityPreset.Quality, QualityPreset.Custom })
        {
            var button = ActionButton(PresetName(preset), () => SelectPreset(preset));
            button.Margin = new(0, 0, 8, 4);
            if (Settings.Preset == preset) button.Background = SelectedBrush;
            presets.Children.Add(button);
        }
        form.Children.Add(presets);
        var actions = new WrapPanel();
        actions.Children.Add(start);
        actions.Children.Add(usbButton);
        if (installed)
        {
            actions.Children.Add(vr ? wireless : ActionButton(T("Pair"), Pair));
            actions.Children.Add(ActionButton(T("Fix"), () => Confirm("FixConfirm", async () =>
            {
                await discovery!.Restart(lifetime.Token);
                await Scan(true);
            })));
        }
        foreach (var button in actions.Children) button.Margin = new(0, 4, 8, 4);
        form.Children.Add(actions);
        form.Children.Add(new Expander
        {
            Header = T("ShowMore"), HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = Stack(audio, record, adapt, Label(T("AutoHelp"), Caption, false, Sub))
        });
        panel.Children.Add(form);
        panel.Children.Add(sessionPanel);
        UpdateSelection();
        if (installed)
        {
            poll.Start();
            Dispatcher.UIThread.Post(() => _ = Scan());
        }
        return Card(panel);
    }

    private static IBrush SelectedBrush => Design.Selected;
    private void EyeChanged()
    {
        crop.IsVisible = eye.SelectedIndex > 0;
        crop.Text = eye.SelectedIndex == 1 ? Selected.Left : Selected.Right;
    }

    private void UpdateSelection()
    {
        bool vision = vr && Selected.Transport == "AirPlay";
        start.IsEnabled = vision ? Platform.Available : Device?.Authorized == true && engine != null;
        start.Content = T(vision ? "AirPlay" : "CastStart");
        usbButton.IsVisible = discovery?.Temporary == true;
        wireless.IsVisible = discovery?.Temporary != true && !vision && Device is { Wireless: false, Authorized: true };
        eye.IsEnabled = !vision;
        audio.IsVisible = !vr || Selected.Vendor != "Meta" && !vision;
        if (vr)
            issues.Text = T(Selected.SupportLevel) + " · " + string.Join(" ", Selected.KnownIssues
                .Where(key => key != "ViveWindows" || Platform.CustomTitleBar).Select(key => T(key)));
    }

    private async Task Scan(bool explicitRequest = false)
    {
        if (scanning || (busy && !explicitRequest) || session != null || discovery == null ||
            page is not ("VR" or "Android") || lifetime.IsCancellationRequested) return;
        int current = generation;
        scanning = true;
        try
        {
            if (!verified.Contains(tools!))
            {
                await engine!.Verify(lifetime.Token);
                verified.Add(tools!);
            }
            var list = await discovery.List(lifetime.Token);
            if (current != generation) return;
            var last = discovery.Temporary ? serial : Device?.Serial ?? serial;
            var selected = list.FirstOrDefault(d => d.LocalId == preferred) ?? list.FirstOrDefault(d => d.Serial == last) ??
                (vr ? list.FirstOrDefault(d => Headset.Detect(d.Model) != null) : null) ?? list.FirstOrDefault();
            preferred = null;
            if (devices.ItemsSource is not List<AndroidTarget> previous || !previous.SequenceEqual(list) || Device != selected)
            {
                changing = true;
                devices.ItemsSource = list;
                devices.SelectedItem = selected;
                changing = false;
                if (vr && selected != null && !discovery.Temporary)
                    profile.SelectedItem = Headset.Detect(selected.Model) ?? Headset.Profiles.First(p => p.Id == "generic");
            }
            online.Clear();
            foreach (var d in list.Where(d => d.Authorized)) online.Add(d.LocalId);
            serial = selected?.Serial;
            UpdateSelection();
            var status = selected?.State switch
            {
                "device" => T("DeviceReady") + " · " + T(selected.Wireless ? "Wifi" : "USB"),
                "offline" => T("DeviceOffline"), "unauthorized" => T("Unauthorized"), _ => T("DeviceWaiting")
            };
            wizardState.Text = state.Text = status;
            if (vr && selected?.Authorized == true)
            {
                try
                {
                    var level = await discovery.Battery(selected, lifetime.Token);
                    if (current == generation && Device == selected && level.HasValue)
                        state.Text += " · " + T("BatteryValue", level);
                }
                catch { /* Optional battery information is absent on some firmwares. */ }
            }
        }
        catch (Exception e)
        {
            if (current == generation)
            {
                start.IsEnabled = false;
                usbButton.IsVisible = discovery?.Temporary == true;
                DisplayError(e);
            }
        }
        finally { scanning = false; }
    }

    private readonly HashSet<Tools> verified = [];
}
