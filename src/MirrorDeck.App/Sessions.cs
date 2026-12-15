using System.Diagnostics;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private DispatcherTimer? castRecTimer;

    private async Task StartSession()
    {
        if (busy) return;
        if (vr && Selected.Transport == "AirPlay")
        {
            Details(T("AirPlay"), Stack(Label(T("VisionGuide")), ActionButton(T("Receive"), () => _ = Receive(ReceiverAction.AirPlay), true)));
            return;
        }
        if (Device is not { Authorized: true } device || engine == null || discovery == null) return;
        await StartSessionForTargetAsync(device, vr);
    }

    private async Task StartSessionForTargetAsync(AndroidTarget device, bool headset)
    {
        bool controlling = !headset && control.IsChecked == true;
        if (headset && eye.SelectedIndex > 0 && !Headset.ValidCrop(crop.Text))
        {
            Details(T("View"), Label(T("ManualCrop")));
            return;
        }
        string? newDisplay = null;
        string? startApp = null;
        if (!headset)
        {
            if (newDisplayBox.IsChecked == true)
            {
                string spec = newDisplaySpecBox.Text?.Trim() ?? "";
                if (!AndroidLaunchValidators.IsValidVirtualDisplaySpec(spec))
                {
                    Details(T("View"), Label(T("InvalidVirtualDisplaySpec")));
                    return;
                }
                newDisplay = spec;
            }
            string rawApp = startAppBox.Text?.Trim() ?? "";
            if (!string.IsNullOrEmpty(rawApp))
            {
                if (!AndroidLaunchValidators.IsValidAppQuery(rawApp))
                {
                    Details(T("View"), Label(T("InvalidStartApp")));
                    return;
                }
                startApp = rawApp;
            }
        }
        try
        {
            int? winX = null, winY = null;
            if (OperatingSystem.IsWindows() && !string.IsNullOrEmpty(Settings.TargetMonitor) && !(customViewer.IsChecked == true && !headset))
            {
                if (MirrorDeck.Platform.Windows.MonitorEnumerator.FindOrPrimary(Settings.TargetMonitor) is { } mon)
                    (winX, winY) = DisplayProfile.ComputeWindowOrigin(mon, 960, 600);
            }
            var chosenPreset = sessionQuality.SelectedIndex switch
            {
                1 => QualityPreset.Performance,
                2 => QualityPreset.Balanced,
                3 => QualityPreset.Quality,
                4 => QualityPreset.Ultra,
                _ => Settings.Preset
            };
            int rot = Math.Clamp(sessionRotation.SelectedIndex, 0, 3) * 90;
            var request = CastRequest.FromPreset(Settings, chosenPreset, device, headset) with
            {
                Streaming = headset ? streaming.IsChecked == true : cleanFeed.IsChecked == true,
                Control = controlling, Pin = !headset && pin.IsChecked == true,
                Audio = audio.IsVisible && audio.IsChecked == true && (!headset || Headset.Detect(device.Model)?.Vendor != "Meta"),
                AudioMode = audio.IsChecked == true ? (AndroidAudioMode)Math.Clamp(audioMode.SelectedIndex, 0, 2) : AndroidAudioMode.DeviceOutput,
                Auto = adapt.IsChecked == true,
                Recording = record.IsChecked == true ? MediaPaths.RecordingFile(Settings.RecordingsFolder, Platform.DataPath, device.Model) : null,
                Crop = headset && eye.SelectedIndex > 0 ? crop.Text : null,
                WindowX = winX,
                WindowY = winY,
                Rotation = rot,
                ClipboardSync = Settings.AndroidClipboardSync,
                TurnScreenOff = !headset && Settings.AndroidTurnScreenOff,
                StayAwake = !headset && Settings.AndroidStayAwake,
                NewDisplay = newDisplay,
                StartApp = startApp,
                CameraMode = !headset && cameraModeBox.IsChecked == true,
                CameraId = !headset && cameraModeBox.IsChecked == true && cameraIdChoice.SelectedIndex > 0 && cameraIdChoice.SelectedIndex - 1 < detectedCameras.Count
                    ? detectedCameras[cameraIdChoice.SelectedIndex - 1].Id
                    : null,
                CameraFacing = !headset && cameraModeBox.IsChecked == true ? cameraFacingChoice.SelectedIndex switch
                {
                    1 => "front",
                    2 => "back",
                    3 => "external",
                    _ => null
                } : null,
                CameraSize = !headset && cameraModeBox.IsChecked == true && cameraSizeChoice.SelectedIndex > 0
                    ? cameraSizeChoice.SelectedItem?.ToString()
                    : null
            };
            await LaunchCastAsync(device, headset, request, chosenPreset);
        }
        catch (Exception e) { DisplayError(e); }
    }

    private async Task LaunchCastAsync(AndroidTarget device, bool headset, CastRequest request, QualityPreset preset)
    {
        var cast = sessions.TryStart<AndroidViewer>(device.LocalId,
            headset ? SessionKind.Headset : SessionKind.Android, device.Model,
            new SessionOptions(request.Control, !request.Audio, 1, request.Rotation, request.Streaming,
                preset, request.AudioMode, request.Recording),
            request.Recording != null);
        if (cast == null) { Notify("Busy"); return; }
        model.Log.Info("cast", "start", ("kind", headset ? "headset" : "android"), ("mode", request.Control ? "control" : "view"));
        var entry = new ActiveCast
        {
            Session = cast,
            Request = request,
            Running = Task.CompletedTask,
            Headset = headset,
            Preset = preset,
            CurrentMbps = request.Mbps,
            StatusText = $"{device.Model} · {T(request.Control ? "Controlling" : "MirrorOnly")}",
            TipText = T("StartPending")
        };
        activeCasts[cast.RunId] = entry;
        entry.Running = RunCastEntryAsync(entry);
        RebuildActiveSessionsPanel();
        RefreshTray();
        await entry.Running;
    }

    private async Task RestartCastWithAsync(Guid runId, Func<ActiveCast, (CastRequest NextRequest, QualityPreset NextPreset)> buildNext)
    {
        if (!activeCasts.TryGetValue(runId, out var entry)) return;
        if (entry.Session.Info?.State == SessionState.Stopping) return;
        var (nextReq, nextPreset) = buildNext(entry);
        bool headset = entry.Headset;
        entry.SuppressEndNotice = true;
        entry.Session.Window?.Finish();
        entry.Session.Stop();
        try { await entry.Running; }
        catch { }
        await LaunchCastAsync(nextReq.Target, headset, nextReq, nextPreset);
    }

    private async Task RunCastEntryAsync(ActiveCast entry)
    {
        var cast = entry.Session;
        var request = entry.Request;
        var token = cast.Token;
        var device = request.Target;

        Action<Process>? onStarted = null;
        if (Platform.CustomTitleBar && !request.Headset && customViewer.IsChecked == true)
        {
            KeyMappingProfile? activeKeyMap = request.Control && Settings.KeyMappingEnabled
                ? new KeyMappingStore(Platform.DataPath).TryLoad(Settings.ActiveKeyMapId)
                : null;
            (int Width, int Height) cachedScreenSize = (1080, 2400);
            if (activeKeyMap != null && discovery != null)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var queried = await discovery.QueryDisplaySizeAsync(device, token);
                        if (queried != null) cachedScreenSize = queried.Value;
                    }
                    catch { }
                }, token);
            }

            Func<string, bool>? onMappedKey = activeKeyMap == null || discovery == null ? null : normalizedKey =>
            {
                var binding = activeKeyMap.Bindings.FirstOrDefault(b => string.Equals(b.Key, normalizedKey, StringComparison.OrdinalIgnoreCase));
                if (binding == null) return false;
                var (tx, ty) = KeyMappingMath.ResolveTapPixels(binding, cachedScreenSize.Width, cachedScreenSize.Height);
                _ = discovery.InjectTapAsync(device, tx, ty, token);
                return true;
            };

            onStarted = async process =>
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
                            var store = (TrustStore)Platform.Devices();
                            var viewer = new AndroidViewer(request, store.GetWindowPlacement(device.LocalId), placement =>
                            {
                                try { store.SaveWindowPlacement(device.LocalId, placement); }
                                catch { entry.TipText = T("Failed"); entry.RefreshCard?.Invoke(); }
                            }, cast.Stop, new HotkeyRegistry(Settings.Hotkeys), paths => _ = TransferFilesToCastAsync(entry, paths), onMappedKey);
                            bool attached;
                            try { attached = viewer.TryAttach(process); }
                            catch { viewer.Finish(); throw; }
                            if (attached)
                            {
                                cast.Window = viewer;
                                entry.RefreshCard?.Invoke();
                            }
                            else
                            {
                                entry.TipText = T("ViewerFallback");
                                entry.RefreshCard?.Invoke();
                            }
                        });
                        return;
                    }
                    Dispatcher.UIThread.Post(() =>
                    {
                        entry.TipText = T("ViewerFallback");
                        entry.RefreshCard?.Invoke();
                    });
                }
                catch (OperationCanceledException) { }
                catch
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        entry.TipText = T("ViewerFallback");
                        entry.RefreshCard?.Invoke();
                    });
                }
            };
        }

        Exception? failure = null;
        try
        {
            await engine!.Cast(request, sample => Dispatcher.UIThread.Post(() =>
            {
                if (!cast.IsCurrent) return;
                entry.LastFps = sample.Fps;
                entry.CurrentMbps = sample.Mbps;
                if (sample.Reduced) entry.Adapted = true;
                if (sample.Started && !entry.Saved)
                {
                    entry.Saved = true;
                    cast.Connected();
                    if (request.Recording != null)
                    {
                        entry.RecordingStartedUtc ??= DateTime.UtcNow;
                        cast.RecordingChanged(true);
                    }
                    entry.StatusText = T("ConnectedName", device.Model) + " · " + T(request.Control ? "Controlling" : "MirrorOnly");
                    RefreshTray();
                    try
                    {
                        Platform.Devices().TrustDevice(device.LocalId, "", device.Model, device.Mode);
                        if (!entry.SuppressEndNotice)
                            model.History.Add((entry.Headset ? "VR Deck" : "Android") + (device.Wireless ? " Wi-Fi" : " USB"), device.Model);
                    }
                    catch { entry.TipText = T("Failed"); }
                }
                entry.RefreshCard?.Invoke();
            }), token, onStarted);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { failure = e; }
        finally
        {
            cast.Window?.Finish();
            cast.Stop();
            cast.Dispose();
            activeCasts.Remove(cast.RunId);
            if (!entry.SuppressEndNotice && !HasActiveCasts && discovery?.Temporary == true)
            {
                try { await discovery.Restore(); }
                catch (Exception e) { failure ??= e; }
            }
            RebuildActiveSessionsPanel();
            RefreshTray();
            usbButton.IsVisible = discovery?.Temporary == true;
            if (failure != null)
            {
                model.Log.Warn("cast", "end", ("kind", entry.Headset ? "headset" : "android"), ("result", "error"));
                DisplayError(failure);
            }
            else
            {
                model.Log.Info("cast", "end", ("kind", entry.Headset ? "headset" : "android"), ("result", "ok"));
                if (!entry.SuppressEndNotice) Notify("Disconnected");
            }
        }
    }

    private void RebuildActiveSessionsPanel()
    {
        sessionPanel.Children.Clear();
        castRecTimer?.Stop();
        castRecTimer = null;
        if (activeCasts.Count == 0) return;

        sessionPanel.Children.Add(Split(
            Label($"{T("ActiveSessionsTitle")} ({activeCasts.Count})", Heading, true),
            ActionButton(T("OpenSessionGrid"), OpenSessionGrid)));

        var recTickActions = new List<Action>();
        foreach (var entry in activeCasts.Values)
        {
            var cast = entry.Session;
            var request = entry.Request;
            var device = request.Target;
            var info = cast.Info;
            var status = Label(entry.StatusText, Heading, true);
            var progress = Label("", Body);
            var sessionMeta = Label(
                $"{PresetName(entry.Preset)} · {(request.Audio ? request.AudioMode.ToString() : T("MuteSessionBtn"))} · {request.Rotation}°",
                Caption, false, Sub);
            var tip = Label(entry.TipText, Caption, false, Sub);
            var openShotFolder = ActionButton(T("OpenFolder"), TrayOpenScreenshotsFolder);
            openShotFolder.IsVisible = false;
            var showBtn = ActionButton(T("ShowPlayer"), () => cast.Window?.Restore());
            var fullBtn = ActionButton(T("Fullscreen"), () => { cast.Window?.Restore(); cast.Window?.ToggleFull(); });

            void SyncDynamicLabels()
            {
                status.Text = entry.StatusText;
                progress.Text = $"{entry.LastFps?.ToString() ?? "—"} FPS · {entry.CurrentMbps} Mbps";
                tip.Text = entry.Adapted && string.IsNullOrEmpty(entry.TipText) ? T("Adapted") : entry.TipText;
                bool hasWin = cast.Window != null;
                showBtn.IsVisible = hasWin;
                fullBtn.IsVisible = hasWin;
            }
            entry.RefreshCard = SyncDynamicLabels;
            SyncDynamicLabels();

            var stop = ActionButton(T("CastEnd"), () => { cast.Window?.Finish(); cast.Stop(); }, true);
            var shotBtn = ActionButton(T("Capture"), async () =>
            {
                var file = await CaptureSessionScreenshotAsync(entry);
                if (file != null)
                {
                    entry.TipText = T("SavedMedia", Path.GetFileName(file));
                    openShotFolder.IsVisible = true;
                }
                else entry.TipText = T("Failed");
                SyncDynamicLabels();
            });
            var sendFilesBtn = ActionButton(T("SendFilesBtn"), async () =>
            {
                var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (sp == null) return;
                var picked = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = T("SendFilesBtn"),
                    AllowMultiple = true
                });
                var paths = picked.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
                if (paths.Count > 0) await TransferFilesToCastAsync(entry, paths);
            });
            var actions = Row(stop, shotBtn, sendFilesBtn, openShotFolder, showBtn, fullBtn);
            var perSessionControls = new WrapPanel();
            void AddPerSessionBtn(Control c) { c.Margin = new(0, 2, Unit, 2); perSessionControls.Children.Add(c); }
            if (info != null)
            {
                AddPerSessionBtn(ActionButton(T("RotateSessionBtn"), () => TrayRotateSession(info)));
                AddPerSessionBtn(ActionButton(T(request.Audio ? "MuteSessionBtn" : "UnmuteSessionBtn"), () => TrayToggleSessionMute(info)));
                AddPerSessionBtn(ActionButton($"{T("CycleQualityBtn")}: {PresetName(entry.Preset)}", () => TrayCycleSessionQuality(info)));
                AddPerSessionBtn(ActionButton(T(request.Recording != null ? "TrayStopRecording" : "TrayStartRecording"), () => TrayToggleSessionRecording(info)));
                AddPerSessionBtn(ActionButton(T("SendClipboardBtn"), async () =>
                {
                    if (discovery == null || !cast.IsCurrent) return;
                    var cb = TopLevel.GetTopLevel(this)?.Clipboard;
                    string? txt = cb != null ? await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(cb) : null;
                    if (string.IsNullOrEmpty(txt))
                    {
                        entry.TipText = T("ClipboardEmpty");
                        SyncDynamicLabels();
                        return;
                    }
                    try
                    {
                        await discovery.PushClipboardTextAsync(device, txt, cast.Token);
                        entry.TipText = T("ClipboardSent");
                    }
                    catch { entry.TipText = T("ClipboardPushFailed"); }
                    SyncDynamicLabels();
                }));
            }

            var cardStack = Stack(status, progress, sessionMeta, tip, actions, perSessionControls,
                Label(T("DropFilesHint"), Caption, false, Sub),
                Label(T("PerSessionRestartHint"), Caption, false, Sub));

            if (request.Control)
            {
                var navigation = Row();
                foreach (var (label, code) in new[] { ("BackKey", "4"), ("HomeKey", "3"), ("RecentKey", "187") })
                {
                    navigation.Children.Add(ActionButton(T(label), async () =>
                    {
                        if (!cast.IsCurrent) return;
                        try
                        {
                            await discovery!.Require(device, cast.Token);
                            var result = await runner.Run(tools!.Adb, ["-s", device.Serial, "shell", "input", "keyevent", code], cast.Token);
                            if (result.Exit != 0) entry.TipText = T("Failed");
                        }
                        catch { entry.TipText = T("Failed"); }
                        SyncDynamicLabels();
                    }));
                }
                cardStack.Children.Add(navigation);
            }

            if (request.Recording != null)
            {
                var recLabel = Label("", Caption, true, DangerBrush);
                void TickRec()
                {
                    var d = DateTime.UtcNow - (entry.RecordingStartedUtc ?? DateTime.UtcNow);
                    recLabel.Text = "● REC " + (d.TotalHours >= 1 ? d.ToString(@"hh\:mm\:ss") : d.ToString(@"mm\:ss"));
                }
                TickRec();
                recTickActions.Add(TickRec);
                cardStack.Children.Add(Row(recLabel, Label(Path.GetFileName(request.Recording), Caption, false, Sub),
                    ActionButton(T("OpenFolder"), TrayOpenRecordingsFolder)));
            }

            var card = Card(cardStack);
            DragDrop.SetAllowDrop(card, true);
            card.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                var items = e.DataTransfer.TryGetFiles();
                if (items == null) return;
                var paths = items.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
                if (paths.Count > 0) _ = TransferFilesToCastAsync(entry, paths);
            });
            sessionPanel.Children.Add(card);
        }

        if (recTickActions.Count > 0)
        {
            castRecTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            castRecTimer.Tick += (_, _) =>
            {
                foreach (var tick in recTickActions) tick();
            };
            castRecTimer.Start();
        }
    }

    private async Task TransferFilesToCastAsync(ActiveCast entry, IEnumerable<string> paths)
    {
        if (discovery == null || !entry.Session.IsCurrent) return;
        var batch = AndroidFileTransfer.Classify(paths);
        int sent = 0, installed = 0, failed = 0;
        int total = batch.Files.Count + batch.Apks.Count;
        if (total == 0)
        {
            entry.TipText = T("TransferNoneValid");
            entry.RefreshCard?.Invoke();
            return;
        }

        int step = 0;
        foreach (var (local, remote) in batch.Files)
        {
            if (!entry.Session.IsCurrent) break;
            step++;
            entry.TipText = T("TransferProgress", step, total, Path.GetFileName(local));
            entry.RefreshCard?.Invoke();
            try
            {
                await discovery.PushFileAsync(entry.Request.Target, local, remote, entry.Session.Token);
                sent++;
            }
            catch { failed++; }
        }

        foreach (string apk in batch.Apks)
        {
            if (!entry.Session.IsCurrent) break;
            step++;
            entry.TipText = T("InstallingApkProgress", step, total, Path.GetFileName(apk));
            entry.RefreshCard?.Invoke();
            try
            {
                await discovery.InstallApkAsync(entry.Request.Target, apk, entry.Session.Token);
                installed++;
            }
            catch { failed++; }
        }

        entry.TipText = T("TransferDoneSummary", sent, installed, failed + batch.Skipped.Count);
        entry.RefreshCard?.Invoke();
    }

    private async Task<string?> CaptureSessionScreenshotAsync(ActiveCast entry)
    {
        if (tools == null) return null;
        try
        {
            var file = MediaPaths.ScreenshotFile(Settings.ScreenshotsFolder, Platform.DataPath, entry.Request.Target.Model);
            await runner.Screenshot(tools.Adb, entry.Request.Target.Serial, file, entry.Session.Token);
            if (Settings.CopyScreenshotsToClipboard && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                try
                {
                    using var bmp = new Avalonia.Media.Imaging.Bitmap(file);
                    await Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(clipboard, bmp);
                }
                catch { }
            }
            return file;
        }
        catch { return null; }
    }

    private async Task StopCastAsync(Guid runId)
    {
        if (!activeCasts.TryGetValue(runId, out var entry)) return;
        entry.Session.Window?.Finish();
        entry.Session.Stop();
        try { await entry.Running; }
        catch { }
    }

    private async Task StopAllSessionsAsync()
    {
        var snapshot = activeCasts.Values.ToArray();
        foreach (var entry in snapshot)
        {
            entry.Session.Window?.Finish();
            entry.Session.Stop();
        }
        if (snapshot.Length > 0)
        {
            try { await Task.WhenAll(snapshot.Select(c => c.Running)); }
            catch { }
        }
        if (discovery?.Temporary == true)
        {
            try { await discovery.Restore(); }
            catch (Exception e) { DisplayError(e); }
        }
    }
}
