using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MirrorDeck.Core;

namespace MirrorDeck.App;

/// <summary>
/// Borderless, aspect-aware player window hosting the native D3D11 HwndHost surface and an
/// aligned transparent WPF overlay window (toolbar, stats HUD, keyboard shortcuts).
/// Supports automatic portrait/landscape rotation and aspect-preserving Fill (crop) in fullscreen.
/// </summary>
internal sealed partial class PlayerWindow : Window
{
    private readonly SurfaceHost surface = new();
    private readonly PlayerOverlayWindow overlay;
    private readonly TrustStore trustStore;
    private readonly string deviceId;
    private readonly string deviceName;
    private readonly string modeLabel;
    internal Func<string>? ScreenshotPathFactory { get; set; }
    internal Func<string>? RecordingPathFactory { get; set; }

    private readonly PlayerPreferences preferences;
    private HotkeyRegistry hotkeys = new();
    private bool recording;
    private string? lastRecordingPath;
    public event EventHandler<string>? RecordRequested;
    private bool isFullscreen;
    private bool restoreMaximized;
    private int priorFill;
    private int priorZoom;
    internal bool FullscreenHover { set => overlay.FullscreenHover = value; }
    private int fillMode;
    private int zoomPercent = 100;
    private bool manuallySized;
    private Rect restoreBounds;
    private int rotationDegrees;
    private int videoWidth = 16;
    private int videoHeight = 9;

    public event EventHandler<(int RotationDegrees, int FillMode, int ZoomPercent)>? ViewSettingsChanged;
    public event EventHandler<string>? ScreenshotRequested;
    public event EventHandler? CleanFeedRequested;
    public event EventHandler<(bool Muted, float Volume)>? AudioChanged;
    public event EventHandler<AirPlayAudioRoute>? AirPlayAudioRouteChanged;
    public event EventHandler? DisconnectRequested;

    public nint SurfaceHandle => surface.Handle;
    public Task<nint> WaitForSurfaceHandleAsync() => surface.HandleReadyTask;

    public PlayerWindow(
        string deviceId,
        string deviceName,
        string modeLabel,
        TrustStore trustStore,
        float initialVolume,
        bool initialMuted)
    {
        this.deviceId = deviceId;
        this.deviceName = deviceName;
        this.modeLabel = modeLabel;
        this.trustStore = trustStore;
        preferences = PlayerPreferences.Load(trustStore.PlayerPreferencesPath);
        Topmost = preferences.Pinned;

        Title = $"Mirror Deck · {deviceName}";
        if (TryFindResource("Brand") is System.Windows.Media.ImageSource brand) Icon = brand;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = TryFindResource("VideoBgBrush") as Brush ?? Brushes.Black;
        MinWidth = 320;
        MinHeight = 240;
        Width = 960;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var saved = trustStore.GetWindowPlacement(deviceId);
        if (saved is not null && saved.Width >= MinWidth && saved.Height >= MinHeight &&
            saved.Left + saved.Width > SystemParameters.VirtualScreenLeft + 48 &&
            saved.Left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 48 &&
            saved.Top >= SystemParameters.VirtualScreenTop &&
            saved.Top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 34)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = saved.Left;
            Top = saved.Top;
            manuallySized = true;
            Width = saved.Width;
            Height = saved.Height;
        }

        Content = surface;

        overlay = new PlayerOverlayWindow($"{deviceName} · {modeLabel}", initialVolume, initialMuted);
        overlay.SetTitle(deviceName, modeLabel);
        overlay.InitializeHeader(preferences, () => preferences.Save(trustStore.PlayerPreferencesPath));
        overlay.HeaderChanged += AlignVideo;
        AlignVideo();
        overlay.RecordRequested += (_, _) => ToggleRecording();
        overlay.FullscreenToggled += (_, _) => ToggleFullscreen();
        overlay.FillModeToggled += (_, _) => ToggleFillMode();
        overlay.TopmostToggled += (_, _) => ToggleTopmost();
        overlay.RotateRequested += (_, _) => Rotate90();
        overlay.RotateLeftRequested += (_, _) => RotateLeft();
        overlay.ScreenshotRequested += (_, _) => TriggerScreenshot();
        overlay.CleanFeedRequested += (_, _) => CleanFeedRequested?.Invoke(this, EventArgs.Empty);
        overlay.AudioChanged += (_, a) => AudioChanged?.Invoke(this, a);
        overlay.AirPlayAudioRouteChanged += (_, route) => AirPlayAudioRouteChanged?.Invoke(this, route);
        overlay.DisconnectRequested += (_, _) =>
        {
            DisconnectRequested?.Invoke(this, EventArgs.Empty);
            Close();
        };
        overlay.ZoomRequested += ChangeZoom;
        overlay.ZoomSetRequested += SetZoom;

        KeyDown += OnPlayerKeyDown;
        overlay.KeyDown += OnPlayerKeyDown;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && overlay.IsVisible) overlay.Hide();
            else if (IsVisible && IsLoaded && overlay.Owner != null) SyncOverlayBounds();
        };
        LocationChanged += (_, _) => SyncOverlayBounds();
        SizeChanged += (_, _) =>
        {
            SyncOverlayBounds();
            ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
        };
        StateChanged += (_, _) =>
        {
            SyncOverlayBounds();
            if (WindowState != WindowState.Minimized) ApplyPin();
        };

        Loaded += (_, _) =>
        {
            ThemeManager.ApplyWindowBackdrop(this, ThemeManager.CurrentPreference);
            overlay.Owner = this;
            SyncOverlayBounds();
            if (!overlay.IsVisible) overlay.Show();
            ApplyPin();
            if (saved?.Maximized == true) WindowState = WindowState.Maximized;
            if (saved?.Fullscreen == true) ToggleFullscreen();
        };

        Closing += (_, _) =>
        {
            SavePlacement();
            overlay.Close();
        };
    }

    public void ApplyTargetMonitor(string? monitorId)
    {
        if (manuallySized) return;
        var mon = MirrorDeck.Platform.Windows.MonitorEnumerator.FindOrPrimary(monitorId);
        if (mon == null) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        var (leftPx, topPx) = DisplayProfile.ComputeWindowOrigin(mon, Width * sx, Height * sy);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = leftPx / sx;
        Top = topPx / sy;
    }

    private void AlignVideo() => surface.Margin = new Thickness(0, overlay.Docked ? overlay.TopBar.Height : 0, 0, 0);

    internal void MoveByHeader(bool maximize)
    {
        if (isFullscreen) return;
        BeginManualResize();
        if (maximize)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        if (Mouse.LeftButton != MouseButtonState.Pressed) return;
        Activate();
        if (WindowState == WindowState.Maximized)
        {
            var cursor = PointToScreen(Mouse.GetPosition(this));
            var anchor = Math.Clamp(Mouse.GetPosition(this).X / ActualWidth, 0, 1);
            WindowState = WindowState.Normal;
            var screen = PresentationSource.FromVisual(this)!.CompositionTarget.TransformFromDevice.Transform(cursor);
            Left = screen.X - ActualWidth * anchor;
            Top = screen.Y - 16;
        }
        DragMove();
    }

    internal void HideDevice()
    {
        overlay.Hide();
        Hide();
    }

    internal void MinimizeDevice()
    {
        if (isFullscreen) HideDevice();
        else WindowState = WindowState.Minimized;
    }

    internal void RestoreDevice()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        SyncOverlayBounds();
        Activate();
        ApplyPin();
    }

    internal void BeginManualResize()
    {
        manuallySized = true;
        BeginAnimation(WidthProperty, null);
        BeginAnimation(HeightProperty, null);
    }

    public void UpdateVideoSize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        bool orientationChanged = (videoWidth > videoHeight) != (width > height);
        videoWidth = width;
        videoHeight = height;

        if (isFullscreen)
        {
            // Keep exact aspect-preserving Fill/Fit immediately without jumping out of fullscreen
            ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
            if (orientationChanged)
            {
                overlay.ShowToast(width > height ? "Landscape" : "Portrait");
            }
        }
        else if (!manuallySized && WindowState == WindowState.Normal)
        {
            AnimateToVideoAspect();
        }
    }

    public void UpdateStats(EngineStatsDto stats) => overlay.UpdateStats(stats, modeLabel);

    public void ShowToast(string text, string? openFolderPath = null) => overlay.ShowToast(text, openFolderPath);

    public void SetAirPlayAudioRoute(AirPlayAudioRoute route) => overlay.SetAirPlayAudioRoute(route);

    public void ToggleFillMode()
    {
        fillMode = (fillMode + 1) % 4;
        overlay.SetFillModeState(fillMode);
        overlay.ShowToast(fillMode switch { 1 => "Fill · crop edges", 2 => "Stretch · match window", 3 => "1:1 · native pixels", _ => "Fit · full picture" });
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void SetFillMode(int mode)
    {
        fillMode = Math.Clamp(mode, 0, 3);
        overlay.SetFillModeState(fillMode);
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void ApplyToolbarPosition(ToolbarPosition position) => overlay.ApplyToolbarPosition(position);
    public void ApplyAppearance(ToolbarPosition toolbarPos, bool compactHeader)
    {
        Background = TryFindResource("VideoBgBrush") as Brush ?? Brushes.Black;
        overlay.ApplyAppearance(toolbarPos, ThemeManager.ActiveTokens.ShowHeaderBadge);
        AlignVideo();
        ThemeManager.ApplyWindowBackdrop(this, ThemeManager.CurrentPreference, ThemeManager.CurrentCustomTokens);
    }

    public void ToggleMute() => overlay.ToggleMute();
    public void SetCleanFeedState(bool active) => overlay.SetCleanFeedState(active);

    public void RestoreView(DeviceView view)
    {
        var safe = view.Validated();
        rotationDegrees = safe.Rotation;
        fillMode = safe.Fill;
        zoomPercent = safe.Zoom;
        overlay.SetFillModeState(fillMode);
        overlay.SetZoom(zoomPercent);
    }

    public DeviceView SavedView => new(rotationDegrees, isFullscreen ? priorFill : fillMode,
        isFullscreen ? priorZoom : zoomPercent);

    internal VideoSettingsDto VideoSettings(AppSettings settings) =>
        settings.ToVideoSettingsDto(rotationDegrees, fillMode, zoomPercent);

    public void SetMix(float volume, bool muted) => overlay.SetMix(volume, muted);

    public void ChangeZoom(int delta)
    {
        zoomPercent = delta == 0 ? 100 : Math.Clamp(zoomPercent + delta, 50, 400);
        overlay.SetZoom(zoomPercent);
        overlay.ShowToast($"Zoom · {zoomPercent}%");
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void SetZoom(int percent)
    {
        int clamped = Math.Clamp(percent, 50, 400);
        if (clamped == zoomPercent) return;
        zoomPercent = clamped;
        overlay.SetZoom(zoomPercent);
        overlay.ShowToast($"Zoom · {zoomPercent}%");
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void ToggleFullscreen()
    {
        // Clear any WPF animations so Width/Height/Left/Top are never locked
        BeginAnimation(WidthProperty, null);
        BeginAnimation(HeightProperty, null);
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);

        if (!isFullscreen)
        {
            restoreMaximized = WindowState == WindowState.Maximized;
            restoreBounds = restoreMaximized ? RestoreBounds : new Rect(Left, Top, ActualWidth, ActualHeight);
            priorFill = fillMode;
            priorZoom = zoomPercent;
            fillMode = 0;
            zoomPercent = 100;
            isFullscreen = true;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            if (restoreBounds.Width >= MinWidth && restoreBounds.Height >= MinHeight)
            {
                Left = restoreBounds.Left;
                Top = restoreBounds.Top;
                Width = restoreBounds.Width;
                Height = restoreBounds.Height;
            }
            if (restoreMaximized) WindowState = WindowState.Maximized;
            fillMode = priorFill;
            zoomPercent = priorZoom;
            isFullscreen = false;
        }
        overlay.SetZoom(zoomPercent);
        overlay.SetFullscreenState(isFullscreen);
        overlay.SetFillModeState(fillMode);
        SyncOverlayBounds();
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void ToggleTopmost()
    {
        preferences.Pinned = !preferences.Pinned;
        preferences.Save(trustStore.PlayerPreferencesPath);
        ApplyPin();
    }

    private void ApplyPin()
    {
        Topmost = preferences.Pinned;
        overlay.Topmost = Topmost;
        overlay.SetTopmostState(Topmost);
    }

    internal bool IsWindowVisible => IsVisible && WindowState != WindowState.Minimized;
    internal void ToggleRecording()
    {
        if (recording) { RecordRequested?.Invoke(this, ""); return; }
        try
        {
            string path = RecordingPathFactory?.Invoke()
                ?? MediaPaths.RecordingFile(null, AppContext.BaseDirectory, deviceName);
            lastRecordingPath = path;
            RecordRequested?.Invoke(this, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Cannot write recording. Check folder access.");
        }
    }

    public void RecordingChanged(bool success, bool active)
    {
        recording = active;
        overlay.SetRecording(active);
        string? folder = lastRecordingPath != null ? Path.GetDirectoryName(lastRecordingPath) : null;
        if (!success)
            ShowToast("Recording stopped or failed. Check disk space and Windows Media Features.", folder);
        else if (active)
            ShowToast("Recording MP4 (H.264 + AAC)");
        else
            ShowToast($"Saved recording: {Path.GetFileName(lastRecordingPath ?? "recording.mp4")}", folder);
    }

    public void Rotate90()
    {
        rotationDegrees = (rotationDegrees + 90) % 360;
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
        if (!manuallySized && !isFullscreen && WindowState == WindowState.Normal)
        {
            AnimateToVideoAspect();
        }
    }

    public void RotateLeft()
    {
        rotationDegrees = (rotationDegrees + 270) % 360;
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
        if (!manuallySized && !isFullscreen && WindowState == WindowState.Normal)
        {
            AnimateToVideoAspect();
        }
    }

    public void TriggerScreenshot()
    {
        try
        {
            string path = ScreenshotPathFactory?.Invoke()
                ?? MediaPaths.ScreenshotFile(null, AppContext.BaseDirectory, deviceName);
            ScreenshotRequested?.Invoke(this, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Cannot write screenshot. Check folder access.");
        }
    }

    private void AnimateToVideoAspect()
    {
        bool swapped = rotationDegrees is 90 or 270;
        double effW = swapped ? videoHeight : videoWidth;
        double effH = swapped ? videoWidth : videoHeight;
        double aspect = effW / Math.Max(1.0, effH);

        var work = SystemParameters.WorkArea;
        double maxW = work.Width * 0.85;
        double maxH = work.Height * 0.85;

        double targetW;
        double targetH;
        if (aspect >= 1.0)
        {
            // Landscape: size around comfortable width/height
            targetH = Math.Clamp(ActualHeight > 0 ? ActualHeight : Height, 500, maxH);
            targetW = targetH * aspect;
            if (targetW > maxW)
            {
                targetW = maxW;
                targetH = targetW / aspect;
            }
        }
        else
        {
            // Portrait: give tall height so iPhone/iPad portrait is sharp and readable
            targetH = Math.Min(maxH, Math.Max(680, ActualHeight > 0 ? ActualHeight : Height));
            targetW = targetH * aspect;
            if (targetW < MinWidth)
            {
                targetW = MinWidth;
                targetH = Math.Min(maxH, targetW / aspect);
            }
        }

        targetW = Math.Max(MinWidth, targetW);
        targetH = Math.Max(MinHeight, targetH);

        double curW = ActualWidth > 0 ? ActualWidth : Width;
        double curH = ActualHeight > 0 ? ActualHeight : Height;
        double targetLeft = Math.Clamp(Left + (curW - targetW) * 0.5, work.Left, work.Right - targetW);
        double targetTop = Math.Clamp(Top + (curH - targetH) * 0.5, work.Top, work.Bottom - targetH);

        // Set base values first and use FillBehavior.Stop so WPF never locks Width/Height
        BeginAnimation(WidthProperty, null);
        BeginAnimation(HeightProperty, null);
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);

        Width = targetW;
        Height = targetH;
        Left = targetLeft;
        Top = targetTop;

        if (ThemeManager.IsReducedMotion)
        {
            SyncOverlayBounds();
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var dur = TimeSpan.FromMilliseconds(260);
        BeginAnimation(WidthProperty, new DoubleAnimation(curW, targetW, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        BeginAnimation(HeightProperty, new DoubleAnimation(curH, targetH, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    private void SyncOverlayBounds()
    {
        if (!IsLoaded) return;
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            overlay.Hide();
            return;
        }
        if (!overlay.IsVisible && IsVisible)
        {
            overlay.Show();
        }
        var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
        var origin = transform?.Transform(PointToScreen(new Point(0, 0))) ?? new Point(Left, Top);
        overlay.Left = origin.X;
        overlay.Top = origin.Y;
        overlay.Width = ActualWidth > 0 ? ActualWidth : Width;
        overlay.Height = ActualHeight > 0 ? ActualHeight : Height;
    }

    private void SavePlacement()
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        var bounds = isFullscreen ? restoreBounds : WindowState != WindowState.Normal ? RestoreBounds : new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
        if (bounds.Width >= MinWidth && bounds.Height >= MinHeight)
        {
            trustStore.SaveWindowPlacement(deviceId, new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, isFullscreen ? restoreMaximized : WindowState == WindowState.Maximized, isFullscreen));
        }
    }

    public void UpdateHotkeys(HotkeyRegistry registry)
    {
        hotkeys = registry;
        overlay.ApplyShortcutLabels(hotkeys);
    }

    public bool HandleKeyChord(KeyChord chord)
    {
        var action = hotkeys.Match(chord, isFullscreen, controllingDevice: false);
        if (action == null) return false;
        switch (action.Value)
        {
            case HotkeyAction.MinimizeViewer: MinimizeDevice(); break;
            case HotkeyAction.HideViewer: HideDevice(); break;
            case HotkeyAction.ToggleHeader: overlay.ToggleHeader(); break;
            case HotkeyAction.ToggleFullscreen: ToggleFullscreen(); break;
            case HotkeyAction.ZoomIn: ChangeZoom(10); break;
            case HotkeyAction.ZoomOut: ChangeZoom(-10); break;
            case HotkeyAction.ZoomReset: ChangeZoom(0); break;
            case HotkeyAction.ToggleFillMode: ToggleFillMode(); break;
            case HotkeyAction.TogglePin: ToggleTopmost(); break;
            case HotkeyAction.RotateView: Rotate90(); break;
            case HotkeyAction.Screenshot: TriggerScreenshot(); break;
            case HotkeyAction.ToggleRecording: ToggleRecording(); break;
            case HotkeyAction.ToggleStats: overlay.ToggleStats(); break;
            case HotkeyAction.ToggleMute: overlay.ToggleMute(); break;
            case HotkeyAction.CloseViewer:
                DisconnectRequested?.Invoke(this, EventArgs.Empty);
                Close();
                break;
        }
        return true;
    }

    private void OnPlayerKeyDown(object sender, KeyEventArgs e)
    {
        Key rawKey = e.Key == Key.System ? e.SystemKey : e.Key;
        string? normalized = KeyChord.NormalizeKey(rawKey.ToString());
        if (normalized == null) return;
        var mods = Keyboard.Modifiers;
        var chord = new KeyChord(normalized, mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt), mods.HasFlag(ModifierKeys.Shift));
        if (HandleKeyChord(chord)) e.Handled = true;
    }

    internal sealed partial class SurfaceHost : HwndHost
    {
        private readonly TaskCompletionSource<nint> handleReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<nint> HandleReadyTask => handleReady.Task;

        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            // WS_CHILD | WS_VISIBLE | SS_BLACKRECT (pure black background before first D3D11 frame)
            const int ChildVisibleBlack = 0x50000004;
            nint child = CreateWindowEx(0, "STATIC", null, ChildVisibleBlack, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
            if (child == 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            handleReady.TrySetResult(child);
            return new HandleRef(this, child);
        }

        protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowEx(int extendedStyle, string className, string? name, int style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
}
