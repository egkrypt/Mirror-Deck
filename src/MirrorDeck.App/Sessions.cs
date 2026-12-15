using Avalonia.Threading;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private string MediaFile(string extension)
    {
        string directory = Path.Combine(Platform.DataPath, "Captures");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "MirrorDeck-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + extension);
    }

    private async Task StartSession()
    {
        if (busy || session != null) return;
        if (vr && Selected.Transport == "AirPlay")
        {
            Details(T("AirPlay"), Stack(Label(T("VisionGuide")), ActionButton(T("Receive"), () => _ = Receive(ReceiverAction.AirPlay), true)));
            return;
        }
        if (Device is not { Authorized: true } device || engine == null || discovery == null) return;
        bool controlling = !vr && control.IsChecked == true;
        if (vr && eye.SelectedIndex > 0 && !Headset.ValidCrop(crop.Text))
        {
            Details(T("View"), Label(T("ManualCrop")));
            return;
        }
        try
        {
            int? winX = null, winY = null;
            if (OperatingSystem.IsWindows() && !string.IsNullOrEmpty(Settings.TargetMonitor) && !(customViewer.IsChecked == true && !vr))
            {
                if (MirrorDeck.Platform.Windows.MonitorEnumerator.FindOrPrimary(Settings.TargetMonitor) is { } mon)
                    (winX, winY) = DisplayProfile.ComputeWindowOrigin(mon, 960, 600);
            }
            var request = CastRequest.From(Settings, device, vr) with
            {
                Streaming = vr ? streaming.IsChecked == true : cleanFeed.IsChecked == true,
                Control = controlling, Pin = !vr && pin.IsChecked == true,
                Audio = audio.IsVisible && audio.IsChecked == true && (!vr || Headset.Detect(device.Model)?.Vendor != "Meta"),
                AudioMode = audio.IsChecked == true ? (AndroidAudioMode)Math.Clamp(audioMode.SelectedIndex, 0, 2) : AndroidAudioMode.DeviceOutput,
                Auto = adapt.IsChecked == true,
                Recording = record.IsChecked == true ? MediaPaths.RecordingFile(Settings.RecordingsFolder, Platform.DataPath, device.Model) : null,
                Crop = vr && eye.SelectedIndex > 0 ? crop.Text : null,
                WindowX = winX,
                WindowY = winY
            };
            using var cast = sessions.TryStart<AndroidViewer>(device.LocalId,
                vr ? SessionKind.Headset : SessionKind.Android, device.Model,
                new SessionOptions(request.Control, !request.Audio, Streaming: request.Streaming), request.Recording != null);
            if (cast == null) { Notify("Busy"); return; }
            model.Log.Info("cast", "start", ("kind", vr ? "headset" : "android"), ("mode", request.Control ? "control" : "view"));
            RefreshTray();
            poll.Stop();
            session = cast;
            try
            {
                running = RunSession(request, cast);
                await running;
            }
            finally
            {
                runner.ViewerStarted = null;
                cast.Window?.Finish();
                session = null;
                running = null;
                RefreshTray();
                if (!shutdown) poll.Start();
            }
        }
        catch (Exception e) { DisplayError(e); }
    }

    private async Task RunSession(CastRequest request, Session<AndroidViewer> cast)
    {
        var token = cast.Token;
        var device = request.Target;
        var progress = Label(T("StartPending"));
        var tip = Label("", Caption, false, Sub);
        var status = Label(T(request.Control ? "Controlling" : "MirrorOnly"), Heading, true);
        var openShotFolder = ActionButton(T("OpenFolder"), TrayOpenScreenshotsFolder);
        openShotFolder.IsVisible = false;
        var stop = ActionButton(T("CastEnd"), () => { cast.Window?.Finish(); cast.Stop(); }, true);
        var actions = Row(stop, ActionButton(T("Capture"), async () =>
        {
            try
            {
                var file = MediaPaths.ScreenshotFile(Settings.ScreenshotsFolder, Platform.DataPath, device.Model);
                await runner.Screenshot(tools!.Adb, device.Serial, file, token);
                if (Settings.CopyScreenshotsToClipboard && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                {
                    try
                    {
                        using var bmp = new Avalonia.Media.Imaging.Bitmap(file);
                        await Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(clipboard, bmp);
                    }
                    catch { }
                }
                tip.Text = T("SavedMedia", Path.GetFileName(file));
                openShotFolder.IsVisible = true;
            }
            catch { tip.Text = T("Failed"); }
        }), openShotFolder);
        sessionPanel.Children.Clear();
        sessionPanel.Children.Add(Stack(status, progress, tip, actions));
        if (Platform.CustomTitleBar && !request.Headset && customViewer.IsChecked == true)
        {
            var restore = ActionButton(T("ShowPlayer"), () => cast.Window?.Restore());
            var fullscreen = ActionButton(T("Fullscreen"), () => { cast.Window?.Restore(); cast.Window?.ToggleFull(); });
            var buttons = Row(restore, fullscreen);
            buttons.IsVisible = false;
            sessionPanel.Children.Add(buttons);
            runner.ViewerStarted = async process =>
            {
                try
                {
                    for (int attempt = 0; attempt < 80; ++attempt)
                    {
                        await Task.Delay(100, token);
                        process.Refresh();
                        if (process.HasExited) return;
                        if (process.MainWindowHandle == 0) continue;
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (!cast.IsCurrent) return;
                            cast.Window?.Finish();
                            cast.Window = null;
                            buttons.IsVisible = false;
                            var store = (TrustStore)Platform.Devices();
                            var viewer = new AndroidViewer(request, store.GetWindowPlacement(device.LocalId), placement =>
                            {
                                try { store.SaveWindowPlacement(device.LocalId, placement); }
                                catch { tip.Text = T("Failed"); }
                            }, cast.Stop, new HotkeyRegistry(Settings.Hotkeys));
                            bool attached;
                            try { attached = viewer.TryAttach(process); }
                            catch { viewer.Finish(); throw; }
                            if (attached)
                            {
                                cast.Window = viewer;
                                buttons.IsVisible = true;
                            }
                            else tip.Text = T("ViewerFallback");
                        });
                        return;
                    }
                    Dispatcher.UIThread.Post(() => tip.Text = T("ViewerFallback"));
                }
                catch (OperationCanceledException) { }
                catch { Dispatcher.UIThread.Post(() => tip.Text = T("ViewerFallback")); }
            };
        }
        if (request.Control)
        {
            var navigation = Row();
            foreach (var (label, code) in new[] { ("BackKey","4"), ("HomeKey","3"), ("RecentKey","187") })
            {
                navigation.Children.Add(ActionButton(T(label), async () =>
                {
                    if (!cast.IsCurrent) return;
                    try
                    {
                        await discovery!.Require(device, token);
                        var result = await runner.Run(tools!.Adb, ["-s", device.Serial, "shell", "input", "keyevent", code], token);
                        if (result.Exit != 0) tip.Text = T("Failed");
                    }
                    catch { tip.Text = T("Failed"); }
                }));
            }
            sessionPanel.Children.Add(navigation);
        }
        DispatcherTimer? recTimer = null;
        if (request.Recording != null)
        {
            var recLabel = Label("", Caption, true, DangerBrush);
            var recStarted = DateTime.UtcNow;
            void TickRec()
            {
                var d = DateTime.UtcNow - recStarted;
                recLabel.Text = "● REC " + (d.TotalHours >= 1 ? d.ToString(@"hh\:mm\:ss") : d.ToString(@"mm\:ss"));
            }
            TickRec();
            recTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            recTimer.Tick += (_, _) => TickRec();
            recTimer.Start();
            sessionPanel.Children.Add(Row(recLabel, Label(Path.GetFileName(request.Recording), Caption, false, Sub),
                ActionButton(T("OpenFolder"), TrayOpenRecordingsFolder)));
        }
        form.IsVisible = false;
        stop.Focus();
        bool saved = false;
        Exception? failure = null;
        try
        {
            await engine!.Cast(request, sample => Dispatcher.UIThread.Post(() =>
            {
                if (!cast.IsCurrent) return;
                progress.Text = $"{sample.Fps?.ToString() ?? "—"} FPS · {sample.Mbps} Mbps";
                if (sample.Reduced) tip.Text = T("Adapted");
                if (!sample.Started || saved) return;
                cast.Connected();
                if (request.Recording != null) cast.RecordingChanged(true);
                RefreshTray();
                saved = true;
                status.Text = T("ConnectedName", device.Model) + " · " + T(request.Control ? "Controlling" : "MirrorOnly");
                try
                {
                    Platform.Devices().TrustDevice(device.LocalId, "", device.Model, device.Mode);
                    model.History.Add((vr ? "VR Deck" : "Android") + (device.Wireless ? " Wi-Fi" : " USB"));
                }
                catch { tip.Text = T("Failed"); }
            }), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { failure = e; }
        finally
        {
            recTimer?.Stop();
            cast.Window?.Finish();
            cast.Stop();
            try { await discovery!.Restore(); }
            catch (Exception e) { failure = e; }
            sessionPanel.Children.Clear();
            form.IsVisible = true;
            usbButton.IsVisible = discovery?.Temporary == true;
            if (failure != null)
            {
                model.Log.Warn("cast", "end", ("kind", vr ? "headset" : "android"), ("result", "error"));
                DisplayError(failure);
            }
            else
            {
                model.Log.Info("cast", "end", ("kind", vr ? "headset" : "android"), ("result", "ok"));
                Notify("Disconnected");
            }
        }
    }

    private async Task StopSession()
    {
        session?.Window?.Finish();
        session?.Stop();
        if (running != null) await running;
        if (discovery?.Temporary == true)
        {
            try { await discovery.Restore(); }
            catch (Exception e) { DisplayError(e); }
        }
    }
}
