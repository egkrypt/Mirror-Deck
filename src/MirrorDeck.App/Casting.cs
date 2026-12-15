using Avalonia.Threading;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private readonly IToolLocator locator;
    private readonly ProcessRunner runner;
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private Discovery? discovery;
    private Tools? tools;
    private ScrcpyCastEngine? engine;
    private bool scanning, busy, shutdown, vr, changing, trustedLan;
    private int generation;
    private string? preferred;
    private string? serial;
    private readonly SessionManager sessions = new();
    private sealed class ActiveCast
    {
        public required Session<AndroidViewer> Session { get; init; }
        public required CastRequest Request { get; set; }
        public required Task Running { get; set; }
        public bool Headset { get; init; }
        public QualityPreset Preset { get; set; }
        public bool SuppressEndNotice { get; set; }
        public int? LastFps { get; set; }
        public int CurrentMbps { get; set; }
        public bool Adapted { get; set; }
        public bool Saved { get; set; }
        public DateTime? RecordingStartedUtc { get; set; }
        public string StatusText { get; set; } = "";
        public string TipText { get; set; } = "";
        public Action? RefreshCard { get; set; }
    }
    private readonly Dictionary<Guid, ActiveCast> activeCasts = new();
    private bool HasActiveCasts => activeCasts.Count > 0;
    private ComboBox devices = new(), profile = new(), eye = new(), audioMode = new(), sessionQuality = new(), sessionRotation = new(), cameraIdChoice = new(), cameraFacingChoice = new(), cameraSizeChoice = new();
    private CheckBox audio = new(), control = new(), pin = new(), streaming = new(), adapt = new(), record = new();
    private CheckBox customViewer = new(), cleanFeed = new(), autoReconnectBox = new(), clipboardSyncBox = new(), turnScreenOffBox = new(), stayAwakeBox = new(), newDisplayBox = new(), cameraModeBox = new();
    private List<CameraOption> detectedCameras = [];
    private readonly AutoReconnectTracker autoReconnectTracker = new();
    private TextBox crop = new(), newDisplaySpecBox = new(), startAppBox = new();
    private TextBlock state = new(), issues = new(), wizardState = new();
    private StackPanel adbOptions = new();
    private Button visionGuide = new();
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
        } : ex is OperationCanceledException or TimeoutException ? "ScanTimeout" : "FailedCast";
        state.Text = wizardState.Text = T(key);
        Notify(key);
    }

    private async Task Operation(Func<Task> work)
    {
        if (busy || scanning) { Notify("Busy"); return; }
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

        var (serviceName, password) = AdbPairing.GenerateSession();
        string qrPayload = AdbPairing.BuildQrPayload(serviceName, password);
        bool[,] matrix = QrCodeGenerator.Encode(qrPayload);

        const int cellPx = 5;
        const int quiet = 4;
        int dim = (QrCodeGenerator.MatrixSize + quiet * 2) * cellPx;
        var qrCanvas = new Canvas { Width = dim, Height = dim };
        for (int r = 0; r < QrCodeGenerator.MatrixSize; r++)
        {
            for (int c = 0; c < QrCodeGenerator.MatrixSize; c++)
            {
                if (!matrix[r, c]) continue;
                var rect = new Avalonia.Controls.Shapes.Rectangle
                {
                    Width = cellPx,
                    Height = cellPx,
                    Fill = Brushes.Black
                };
                Canvas.SetLeft(rect, (c + quiet) * cellPx);
                Canvas.SetTop(rect, (r + quiet) * cellPx);
                qrCanvas.Children.Add(rect);
            }
        }
        var qrCard = new Border
        {
            Background = Brushes.White,
            CornerRadius = new(8),
            Padding = new(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = qrCanvas
        };
        var qrStatus = Label(T("PairQrWaiting"), Caption, false, Sub);

        var body = Stack(
            Label(T("PairHelp")),
            endpoint,
            code,
            ActionButton(T("Pair"), () =>
            {
                CloseDetails();
                _ = Operation(async () =>
                {
                    await discovery!.Pair(endpoint.Text ?? "", code.Text ?? "", lifetime.Token);
                    code.Text = "";
                    await Scan(true);
                });
            }, true),
            new Border { Height = 1, Background = Edge, Margin = new(0, 6) },
            Label(T("PairQrTitle"), Body, true),
            Label(T("PairQrHelp"), Caption, false, Sub),
            qrCard,
            qrStatus);

        Details(T("Pair"), body);

        if (discovery != null)
        {
            pairPollCts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var ct = pairPollCts.Token;
            _ = PollQrPairingAsync(serviceName, password, qrStatus, ct);
        }
    }

    private async Task PollQrPairingAsync(string serviceName, string password, TextBlock statusLabel, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string raw = await discovery!.ListMdnsServices(ct);
                if (ct.IsCancellationRequested) return;
                if (AdbPairing.ParseMdnsPairingEndpoint(raw, serviceName) is { } foundEndpoint)
                {
                    Dispatcher.UIThread.Post(() => statusLabel.Text = T("PairQrFound", foundEndpoint));
                    await discovery.PairQr(foundEndpoint, password, ct);
                    Dispatcher.UIThread.Post(() =>
                    {
                        CloseDetails();
                        Notify("Saved");
                        _ = Scan(true);
                    });
                    return;
                }
                await Task.Delay(1500, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!ct.IsCancellationRequested)
                Dispatcher.UIThread.Post(() => statusLabel.Text = T("PairQrFailed"));
        }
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
        audioMode = Choice("AudioSource", [T("AudioDeviceOutput"), T("AudioPhoneAndPc"), T("AudioMic")], 0);
        audio.IsCheckedChanged += (_, _) => audioMode.IsEnabled = audio.IsChecked == true;
        audioMode.IsEnabled = audio.IsChecked == true;
        sessionQuality = Choice("SessionQualityLabel",
            [T("SessionQualityFollowGlobal"), PresetName(QualityPreset.Performance), PresetName(QualityPreset.Balanced), PresetName(QualityPreset.Quality), PresetName(QualityPreset.Ultra)], 0);
        sessionRotation = Choice("InitialRotationLabel", ["0°", "90°", "180°", "270°"], 0);
        clipboardSyncBox = Toggle("ClipboardSyncToggle", Settings.AndroidClipboardSync);
        clipboardSyncBox.IsCheckedChanged += (_, _) =>
        {
            Settings.AndroidClipboardSync = clipboardSyncBox.IsChecked == true;
            TrySave();
        };
        turnScreenOffBox = Toggle("TurnScreenOffToggle", Settings.AndroidTurnScreenOff);
        turnScreenOffBox.IsCheckedChanged += (_, _) =>
        {
            Settings.AndroidTurnScreenOff = turnScreenOffBox.IsChecked == true;
            TrySave();
        };
        stayAwakeBox = Toggle("StayAwakeToggle", Settings.AndroidStayAwake);
        stayAwakeBox.IsCheckedChanged += (_, _) =>
        {
            Settings.AndroidStayAwake = stayAwakeBox.IsChecked == true;
            TrySave();
        };
        turnScreenOffBox.IsVisible = stayAwakeBox.IsVisible = !vr;
        newDisplayBox = Toggle("VirtualDisplayToggle", false);
        newDisplaySpecBox = Field("VirtualDisplaySpecHint", "", 24);
        newDisplaySpecBox.IsEnabled = false;
        newDisplayBox.IsCheckedChanged += (_, _) => newDisplaySpecBox.IsEnabled = newDisplayBox.IsChecked == true;
        startAppBox = Field("StartAppHint", "", 128);
        newDisplayBox.IsVisible = newDisplaySpecBox.IsVisible = startAppBox.IsVisible = !vr;
        cameraModeBox = Toggle("CameraModeToggle", false);
        cameraIdChoice = Choice("CameraIdLabel", [T("CameraIdAuto")], 0);
        cameraFacingChoice = Choice("CameraFacingLabel", [T("CameraFacingAuto"), T("CameraFacingFront"), T("CameraFacingBack"), T("CameraFacingExternal")], 0);
        cameraSizeChoice = Choice("CameraSizeLabel", [T("CameraSizeAuto"), "1920x1080", "1280x720", "640x480"], 0);
        var scanCamBtn = ActionButton(T("ScanCamerasBtn"), () => _ = Operation(async () =>
        {
            if (Device is not { Authorized: true } target || discovery == null) return;
            detectedCameras = (await discovery.ListCamerasAsync(target, lifetime.Token)).ToList();
            var labels = new List<string> { T("CameraIdAuto") };
            labels.AddRange(detectedCameras.Select(c => c.Summary));
            cameraIdChoice.ItemsSource = labels;
            cameraIdChoice.SelectedIndex = 0;
        }));
        var cameraPanel = Stack(
            Split(cameraIdChoice, scanCamBtn),
            Split(Label(T("CameraFacingLabel")), cameraFacingChoice),
            Split(Label(T("CameraSizeLabel")), cameraSizeChoice));
        cameraPanel.IsVisible = false;
        cameraModeBox.IsCheckedChanged += (_, _) =>
        {
            bool cam = cameraModeBox.IsChecked == true;
            cameraPanel.IsVisible = !vr && cam;
            control.IsEnabled = !cam;
            if (cam) control.IsChecked = false;
        };
        cameraModeBox.IsVisible = !vr;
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
            preferred = null;
            control.IsChecked = false;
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
        visionGuide = ActionButton(T("Guide"), () => SetupWizard(T("Guide"), Selected.Steps, 0, () => wizardState));
        form.Children.Add(visionGuide);
        adbOptions = Stack();
        form.Children.Add(adbOptions);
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
                if (locator.Find(Settings) == null) { state.Text = T("TrustPath"); Notify("TrustPath"); return; }
                Refresh();
            }), true);
            adbOptions.Children.Add(Card(Stack(Label(T("ToolIntro")), Row(get, ActionButton(T("Offline"), Offline)))));
        }
        else
        {
            adbOptions.Children.Add(Split(devices, ActionButton(T("Scan"), () => _ = Scan())));
            if (!Platform.CustomTitleBar)
            {
                var consent = Toggle("AllowLinuxWireless", false);
                trustedLan = false;
                consent.IsCheckedChanged += (_, _) => { trustedLan = consent.IsChecked == true; _ = Scan(); };
                adbOptions.Children.Add(consent);
            }
        }
        adbOptions.Children.Add(Split(state, wizard));
        adbOptions.Children.Add(ActionButton(T("Fix"), () => FixConnection(true)));
        if (vr)
        {
            adbOptions.Children.Add(Split(Label(T("View")), eye, "120,*"));
            adbOptions.Children.Add(crop);
            adbOptions.Children.Add(streaming);
            adbOptions.Children.Add(ActionButton(T("Discord"), () => Details(T("Discord"), Label(T("DiscordHelp")))));
        }
        else
        {
            adbOptions.Children.Add(control);
            adbOptions.Children.Add(pin);
            cleanFeed = Toggle("CleanFeedObs", false);
            adbOptions.Children.Add(cleanFeed);
            customViewer = Toggle("CustomViewer", false);
            if (Platform.CustomTitleBar) adbOptions.Children.Add(customViewer);
            autoReconnectBox = Toggle("AutoReconnectAndroid", Settings.AutoReconnectKnownAndroid);
            autoReconnectBox.IsCheckedChanged += (_, _) =>
            {
                Settings.AutoReconnectKnownAndroid = autoReconnectBox.IsChecked == true;
                if (!Settings.AutoReconnectKnownAndroid) autoReconnectTracker.Reset();
                TrySave();
            };
            adbOptions.Children.Add(autoReconnectBox);
            if (Platform.Available)
                adbOptions.Children.Add(ActionButton(T("NativeSetup"), () => _ = Receive(ReceiverAction.Android)));
        }

        var presets = new WrapPanel();
        foreach (var preset in new[] { QualityPreset.Performance, QualityPreset.Balanced, QualityPreset.Quality, QualityPreset.Custom })
        {
            var button = ActionButton(PresetName(preset), () => SelectPreset(preset));
            presetButtons[preset] = button;
            button.Margin = new(0, 0, Unit, 4);
            if (Settings.Preset == preset) button.Background = SelectedBrush;
            presets.Children.Add(button);
        }
        adbOptions.Children.Add(presets);
        var actions = new WrapPanel();
        form.Children.Add(start);
        actions.Children.Add(usbButton);
            if (installed)
            {
                actions.Children.Add(vr ? wireless : ActionButton(T("Pair"), Pair));
                if (!vr) actions.Children.Add(ActionButton(T("KeyMapBtn"), OpenKeyMapEditor));
                actions.Children.Add(ActionButton(T("RestartAdb"), () => Confirm("FixConfirm", async () =>
            {
                await discovery!.Restart(lifetime.Token);
                await Scan(true);
            })));
        }
        foreach (var button in actions.Children) button.Margin = new(0, 4, Unit, 4);
        adbOptions.Children.Add(actions);
        var startAppRow = Split(Label(T("StartAppLabel")), startAppBox);
        startAppRow.IsVisible = !vr;
        adbOptions.Children.Add(new Expander
        {
            Header = T("ShowMore"), HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = Stack(audio, audioMode, clipboardSyncBox, turnScreenOffBox, stayAwakeBox,
                cameraModeBox, cameraPanel,
                ActionButton(T("VirtualCameraGuideBtn"), () => Details(T("VirtualCameraGuideTitle"), Label(T("VirtualCameraGuideBody")))),
                newDisplayBox, newDisplaySpecBox,
                startAppRow,
                Split(Label(T("SessionQualityLabel")), sessionQuality),
                Split(Label(T("InitialRotationLabel")), sessionRotation),
                record, adapt, Label(T("AutoHelp"), Caption, false, Sub))
        });
        panel.Children.Add(form);
        panel.Children.Add(sessionPanel);
        RebuildActiveSessionsPanel();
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
        adbOptions.IsVisible = !vision;
        visionGuide.IsVisible = vision;
        profile.IsEnabled = discovery?.Temporary != true;
        start.IsEnabled = vision ? Platform.Available : Device?.Authorized == true && engine != null;
        start.Content = T(vision ? "AirPlay" : "CastStart");
        usbButton.IsVisible = discovery?.Temporary == true;
        wireless.IsVisible = discovery?.Temporary != true && !vision && Device is { Wireless: false, Authorized: true };
        eye.IsEnabled = !vision;
        audio.IsVisible = !vr || Selected.Vendor != "Meta" && !vision;
        audioMode.IsVisible = audio.IsVisible;
        if (vision)
        {
            issues.Text = T(Selected.SupportLevel) + " · " + T(Platform.Available ? "VisionGuide" : "LinuxIntro") + " " + T("Protected");
            return;
        }
        if (vr)
            issues.Text = T(Selected.SupportLevel) + " · " + string.Join(" ", Selected.KnownIssues
                .Where(key => key != "ViveWindows" || Platform.CustomTitleBar).Select(key => T(key)));
    }

    private async Task Scan(bool explicitRequest = false)
    {
        if (vr && Selected.Transport == "AirPlay") return;
        if (scanning || (busy && !explicitRequest) || discovery == null ||
            page is not ("VR" or "Android") || lifetime.IsCancellationRequested) return;
        int current = generation;
        scanning = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        try
        {
            if (!verified.Contains(tools!))
            {
                await engine!.Verify(token).WaitAsync(token);
                if (current != generation) return;
                verified.Add(tools!);
            }
            var list = await discovery.List(token).WaitAsync(token);
            if (current != generation || (vr && Selected.Transport == "AirPlay")) return;
            var selected = ShellModel.SelectTarget(list, vr, preferred, serial);
            if (selected != null) preferred = null;
            if (Device != selected) control.IsChecked = false;
            bool newTarget = Device?.Serial != selected?.Serial;
            if (devices.ItemsSource is not List<AndroidTarget> previous || !previous.SequenceEqual(list) || Device != selected)
            {
                changing = true;
                devices.ItemsSource = list;
                devices.SelectedItem = selected;
                changing = false;
                if (vr && newTarget && selected != null && !discovery.Temporary)
                    profile.SelectedItem = Headset.Detect(selected.Model) ?? Headset.Profiles.First(p => p.Id == "generic");
            }
            UpdateTargets(list);
            serial = selected?.Serial ?? serial;
            UpdateSelection();
            if (Settings.AutoReconnectKnownAndroid && !vr && !busy && !model.Testing)
            {
                foreach (var autoTarget in autoReconnectTracker.SelectCandidates(list, model.Saved, sessions.Active))
                    _ = StartSessionForTargetAsync(autoTarget, headset: false);
            }
            var status = selected?.State switch
            {
                "device" => T("DeviceReady") + " · " + T(selected.Wireless ? "Wifi" : "USB"),
                "offline" => T("DeviceOffline"), "unauthorized" => T("Unauthorized"), _ => T(list.Count > 0 ? "SelectTarget" : "DeviceWaiting")
            };
            wizardState.Text = state.Text = status;
            if (vr && selected?.Authorized == true)
            {
                try
                {
                    var level = await discovery.Battery(selected, token).WaitAsync(token);
                    if (current == generation && Device == selected && level.HasValue)
                        state.Text += " · " + T("BatteryValue", level);
                }
                catch { /* Optional battery information is absent on some firmwares. */ }
            }
        }
        catch (Exception e)
        {
            if (!lifetime.IsCancellationRequested && current == generation && !(vr && Selected.Transport == "AirPlay"))
            {
                changing = true;
                devices.ItemsSource = null;
                changing = false;
                control.IsChecked = false;
                UpdateTargets([]);
                UpdateSelection();
                start.IsEnabled = false;
                usbButton.IsVisible = discovery?.Temporary == true;
                DisplayError(e);
            }
        }
        finally { scanning = false; }
    }

    private readonly HashSet<Tools> verified = [];
}
