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
    private readonly string modeLabel;

    private readonly PlayerPreferences preferences;
    private bool recording;
    public event EventHandler<string>? RecordRequested;
    private bool isFullscreen;
    private int fillMode;
    private int zoomPercent = 100;
    private bool manuallySized;
    private Rect restoreBounds;
    private int rotationDegrees;
    private int videoWidth = 16;
    private int videoHeight = 9;

    public event EventHandler<(int RotationDegrees, int FillMode, int ZoomPercent)>? ViewSettingsChanged;
    public event EventHandler<string>? ScreenshotRequested;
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
        this.modeLabel = modeLabel;
        this.trustStore = trustStore;
        preferences = PlayerPreferences.Load(trustStore.PlayerPreferencesPath);
        Topmost = preferences.Pinned;

        Title = $"Mirror Deck · {deviceName}";
        if (TryFindResource("Brand") is System.Windows.Media.ImageSource brand) Icon = brand;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = Brushes.Black;
        MinWidth = 320;
        MinHeight = 240;
        Width = 960;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var saved = trustStore.GetWindowPlacement(deviceId);
        if (saved is not null && saved.Width >= MinWidth && saved.Height >= MinHeight)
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
        if (modeLabel == "AirPlay") overlay.SetTitle($"{deviceName} · Control is not available on iOS");
        overlay.InitializeHeader(preferences, () => preferences.Save(trustStore.PlayerPreferencesPath));
        overlay.RecordRequested += (_, _) => ToggleRecording();
        overlay.FullscreenToggled += (_, _) => ToggleFullscreen();
        overlay.FillModeToggled += (_, _) => ToggleFillMode();
        overlay.TopmostToggled += (_, _) => ToggleTopmost();
        overlay.RotateRequested += (_, _) => Rotate90();
        overlay.ScreenshotRequested += (_, _) => TriggerScreenshot();
        overlay.AudioChanged += (_, a) => AudioChanged?.Invoke(this, a);
        overlay.AirPlayAudioRouteChanged += (_, route) => AirPlayAudioRouteChanged?.Invoke(this, route);
        overlay.DisconnectRequested += (_, _) =>
        {
            DisconnectRequested?.Invoke(this, EventArgs.Empty);
            Close();
        };
        overlay.ZoomRequested += ChangeZoom;

        KeyDown += OnPlayerKeyDown;
        overlay.KeyDown += OnPlayerKeyDown;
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
            ThemeManager.ApplyWindowBackdrop(this, ThemePreference.Dark);
            overlay.Owner = this;
            SyncOverlayBounds();
            overlay.Show();
            ApplyPin();
        };

        Closing += (_, _) =>
        {
            SavePlacement();
            overlay.Close();
        };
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

    public void ShowToast(string text) => overlay.ShowToast(text);

    public void SetAirPlayAudioRoute(AirPlayAudioRoute route) => overlay.SetAirPlayAudioRoute(route);

    public void ToggleFillMode()
    {
        fillMode = (fillMode + 1) % 3;
        overlay.SetFillModeState(fillMode);
        overlay.ShowToast(fillMode switch { 1 => "Fill · crop edges", 2 => "Stretch · match window", _ => "Fit · full picture" });
        ViewSettingsChanged?.Invoke(this, (rotationDegrees, fillMode, zoomPercent));
    }

    public void SetMix(float volume, bool muted) => overlay.SetMix(volume, muted);

    public void ChangeZoom(int delta)
    {
        zoomPercent = delta == 0 ? 100 : Math.Clamp(zoomPercent + delta, 50, 400);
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
            restoreBounds = new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
            WindowState = WindowState.Maximized;
            isFullscreen = true;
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
            isFullscreen = false;
        }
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

    private void ToggleRecording()
    {
        if (recording) { RecordRequested?.Invoke(this, ""); return; }
        try
        {
            var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos)) throw new IOException();
            string dir = Directory.CreateDirectory(Path.Combine(videos, "MirrorDeck")).FullName;
            string path = Path.Combine(dir, $"MirrorDeck-{DateTime.Now:yyyyMMdd-HHmmss-fff}.mp4");
            RecordRequested?.Invoke(this, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Cannot write to Videos. Check folder access.");
        }
    }

    public void RecordingChanged(bool success, bool active)
    {
        recording = active;
        overlay.SetRecording(active);
        ShowToast(!success ? "Recording failed. Check for video, disk space and Windows Media Features." :
            active ? "Recording video only" : "Saved to Videos / MirrorDeck");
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

    public void TriggerScreenshot()
    {
        string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        string dir = Path.Combine(string.IsNullOrEmpty(pics) ? AppContext.BaseDirectory : pics, "MirrorDeck");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"MirrorDeck-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        ScreenshotRequested?.Invoke(this, path);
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
        if (WindowState == WindowState.Minimized)
        {
            overlay.Hide();
            return;
        }
        if (!overlay.IsVisible && IsVisible)
        {
            overlay.Show();
        }
        if (WindowState == WindowState.Maximized)
        {
            overlay.Left = 0;
            overlay.Top = 0;
            overlay.Width = SystemParameters.PrimaryScreenWidth;
            overlay.Height = SystemParameters.PrimaryScreenHeight;
        }
        else
        {
            overlay.Left = Left;
            overlay.Top = Top;
            overlay.Width = ActualWidth > 0 ? ActualWidth : Width;
            overlay.Height = ActualHeight > 0 ? ActualHeight : Height;
        }
    }

    private void SavePlacement()
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        var bounds = isFullscreen ? restoreBounds : new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
        if (bounds.Width >= MinWidth && bounds.Height >= MinHeight)
        {
            trustStore.SaveWindowPlacement(deviceId, new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, false));
        }
    }

    private void OnPlayerKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (e.Key == Key.H && Keyboard.Modifiers == ModifierKeys.None)
        {
            overlay.ToggleHeader();
            e.Handled = true;
        }
        else if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && isFullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (ctrl && e.Key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus or Key.D0 or Key.NumPad0)
        {
            ChangeZoom(e.Key is Key.D0 or Key.NumPad0 ? 0 : e.Key is Key.Add or Key.OemPlus ? 10 : -10);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.F)
        {
            ToggleFillMode();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.T)
        {
            ToggleTopmost();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.R)
        {
            Rotate90();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.S)
        {
            TriggerScreenshot();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.I)
        {
            overlay.ToggleStats();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.W)
        {
            DisconnectRequested?.Invoke(this, EventArgs.Empty);
            Close();
            e.Handled = true;
        }
    }

    private sealed partial class SurfaceHost : HwndHost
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
