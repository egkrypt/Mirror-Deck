using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MirrorDeck.Core;

namespace MirrorDeck.App;

public partial class PlayerOverlayWindow : Window
{
    private readonly DispatcherTimer hideTimer;
    private readonly DispatcherTimer toastTimer;
    private readonly DispatcherTimer recordTimer;
    private DateTime recordStartedUtc;
    private bool toolbarVisible;
    private bool suppressVolumeEvent;
    private bool suppressZoomEvent;
    private ToolbarPosition toolbarPosition = ToolbarPosition.Bottom;
    private string? toastFolderPath;

    private PlayerPreferences preferences = new();
    private Action? savePreferences;
    private Point grab;
    private bool fullscreen;
    private readonly DispatcherTimer hover = new() { Interval = TimeSpan.FromMilliseconds(260) };
    internal bool FullscreenHover { get; set; } = true;
    internal bool Docked => !fullscreen && !preferences.HeaderHidden && !preferences.FloatingHeader;
    internal event Action? HeaderChanged;
    private readonly DispatcherTimer singleClick = new()
    {
        Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime())
    };
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    public event EventHandler? RecordRequested;
    public event EventHandler? FullscreenToggled;
    public event EventHandler? FillModeToggled;
    public event EventHandler? TopmostToggled;
    public event EventHandler? RotateRequested;
    public event EventHandler? RotateLeftRequested;
    public event EventHandler? ScreenshotRequested;
    public event EventHandler? CleanFeedRequested;
    public event EventHandler? DisconnectRequested;
    public event EventHandler<(bool Muted, float Volume)>? AudioChanged;
    public event EventHandler<AirPlayAudioRoute>? AirPlayAudioRouteChanged;
    public event Action<int>? ZoomRequested;
    public event Action<int>? ZoomSetRequested;

    public bool IsMuted { get; private set; }

    public PlayerOverlayWindow(string title, float initialVolume, bool initialMuted)
    {
        InitializeComponent();
        DeviceTitle.Text = title;
        IsMuted = initialMuted;
        suppressVolumeEvent = true;
        VolumeSlider.Value = Math.Round(Math.Clamp(initialVolume, 0f, 1f) * 100);
        suppressVolumeEvent = false;
        MuteBtn.Content = IsMuted ? "🔇" : "🔊";

        hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        hideTimer.Tick += (_, _) =>
        {
            hideTimer.Stop();
            if (fullscreen && !TopBar.IsMouseOver) TopBar.Visibility = Visibility.Collapsed;
            if (FloatingToolbar.IsMouseOver || FloatingToolbar.IsKeyboardFocusWithin) hideTimer.Start();
            else SetToolbarVisibility(false);
        };

        toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        toastTimer.Tick += (_, _) =>
        {
            toastTimer.Stop();
            ToastBadge.Visibility = Visibility.Collapsed;
        };

        hover.Tick += (_, _) =>
        {
            hover.Stop();
            if (!fullscreen || !FullscreenHover || !RootGrid.IsMouseOver || Mouse.GetPosition(RootGrid).Y > 7) return;
            TopBar.Visibility = Visibility.Visible;
            ShowToolbarTemporarily();
        };
        recordTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        recordTimer.Tick += (_, _) => UpdateRecordingElapsed();
        singleClick.Tick += (_, _) => { singleClick.Stop(); ToggleHeader(); };
        Closed += (_, _) => { hover.Stop(); hideTimer.Stop(); toastTimer.Stop(); recordTimer.Stop(); singleClick.Stop(); };
        TransportBadge.Visibility = ThemeManager.ActiveTokens.ShowHeaderBadge ? Visibility.Visible : Visibility.Collapsed;
        ShowToolbarTemporarily();
    }

    public void ApplyAppearance(ToolbarPosition position, bool showBadge)
    {
        ApplyToolbarPosition(position);
        TransportBadge.Visibility = showBadge ? Visibility.Visible : Visibility.Collapsed;
        HeaderChanged?.Invoke();
    }

    internal void InitializeHeader(PlayerPreferences saved, Action save)
    {
        preferences = saved;
        savePreferences = save;
        TopBar.Visibility = saved.HeaderHidden ? Visibility.Collapsed : Visibility.Visible;
    }

    public void ToggleHeader()
    {
        preferences.HeaderHidden = !preferences.HeaderHidden;
        TopBar.Visibility = fullscreen || preferences.HeaderHidden ? Visibility.Collapsed : Visibility.Visible;
        ApplyToolbarPosition(toolbarPosition);
        HeaderChanged?.Invoke();
        savePreferences?.Invoke();
    }

    private void OnHeaderClick(object sender, RoutedEventArgs e) => ToggleHeader();
    private void OnRecordClick(object sender, RoutedEventArgs e) => RecordRequested?.Invoke(this, EventArgs.Empty);
    public void SetRecording(bool active)
    {
        RecordButton.Content = active ? "Stop recording" : "Record";
        RecordingBadge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        RecordingElapsed.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (active)
        {
            recordStartedUtc = DateTime.UtcNow;
            UpdateRecordingElapsed();
            recordTimer.Start();
        }
        else
        {
            recordTimer.Stop();
            RecordingElapsed.Text = string.Empty;
        }
    }

    private void UpdateRecordingElapsed()
    {
        var elapsed = DateTime.UtcNow - recordStartedUtc;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        RecordingElapsed.Text = elapsed.TotalHours >= 1 ? elapsed.ToString(@"hh\:mm\:ss") : elapsed.ToString(@"mm\:ss");
    }

    private void HeaderBoundsChanged(object sender, SizeChangedEventArgs e)
    {
        if (TopBar == null || RootGrid == null || RootGrid.ActualWidth == 0) return;
        PlaceHeader();
    }

    private void PlaceHeader()
    {
        bool floating = !fullscreen && preferences.FloatingHeader;
        TopBar.Width = floating ? Math.Min(420, Math.Max(1, RootGrid.ActualWidth - 16)) : RootGrid.ActualWidth;
        if (!floating) { Canvas.SetLeft(TopBar, 0); Canvas.SetTop(TopBar, 0); return; }
        Canvas.SetLeft(TopBar, 8 + preferences.X * Math.Max(0, RootGrid.ActualWidth - TopBar.ActualWidth - 16));
        Canvas.SetTop(TopBar, 8 + preferences.Y * Math.Max(0, RootGrid.ActualHeight - TopBar.ActualHeight - 16));
    }

    private void BeginHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (Owner is not PlayerWindow player) return;
        if (fullscreen) { if (e.ClickCount == 2) player.ToggleFullscreen(); return; }
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            player.MoveByHeader(e.ClickCount == 2);
            return;
        }
        preferences.FloatingHeader = e.ClickCount != 2;
        PlaceHeader();
        HeaderChanged?.Invoke();
        if (!preferences.FloatingHeader) { savePreferences?.Invoke(); return; }
        grab = e.GetPosition(TopBar);
        TopBar.CaptureMouse();
        e.Handled = true;
    }

    private void DragHeader(object sender, MouseEventArgs e)
    {
        if (!TopBar.IsMouseCaptured) return;
        var point = e.GetPosition(RootGrid);
        preferences.X = Math.Clamp((point.X - grab.X - 8) / Math.Max(1, RootGrid.ActualWidth - TopBar.ActualWidth - 16), 0, 1);
        preferences.Y = Math.Clamp((point.Y - grab.Y - 8) / Math.Max(1, RootGrid.ActualHeight - TopBar.ActualHeight - 16), 0, 1);
        PlaceHeader();
    }

    private void EndHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        TopBar.ReleaseMouseCapture();
        savePreferences?.Invoke();
    }

    public void SetTitle(string title, string mode)
    {
        DeviceTitle.Text = title;
        Transport.Text = mode;
        if (mode == "AirPlay") Transport.ToolTip = "Control is not available on iOS";
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => (Owner as PlayerWindow)?.MinimizeDevice();
    private void OnHide(object sender, RoutedEventArgs e) => (Owner as PlayerWindow)?.HideDevice();

    public void SetAirPlayAudioRoute(AirPlayAudioRoute route)
    {
        AudioRouteButton.Visibility = Visibility.Visible;
        foreach (MenuItem item in AudioRouteButton.ContextMenu.Items)
            item.IsChecked = string.Equals(item.Tag?.ToString(), route.ToString(), StringComparison.Ordinal);
    }

    private void OnOpenAudioRouteMenu(object sender, RoutedEventArgs e)
    {
        ShowToolbarTemporarily();
        hideTimer.Stop();
        AudioRouteButton.ContextMenu.PlacementTarget = AudioRouteButton;
        AudioRouteButton.ContextMenu.IsOpen = true;
    }

    private void OnAudioRouteMenuClosed(object sender, RoutedEventArgs e) => ShowToolbarTemporarily();

    private void OnAudioRouteSelected(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || !Enum.TryParse<AirPlayAudioRoute>(item.Tag?.ToString(), out var route)) return;
        SetAirPlayAudioRoute(route);
        AirPlayAudioRouteChanged?.Invoke(this, route);
    }

    public void SetTopmostState(bool active) =>
        TopmostBtn.Content = active ? "📌 Pinned" : "📌 Pin";

    public void SetFullscreenState(bool active)
    {
        fullscreen = active;
        hover.Stop();
        TopBar.Visibility = active || preferences.HeaderHidden ? Visibility.Collapsed : Visibility.Visible;
        PlaceHeader();
        ApplyToolbarPosition(toolbarPosition);
        HeaderChanged?.Invoke();
        if (active)
        {
            FloatingToolbar.BeginAnimation(OpacityProperty, null);
            FloatingToolbar.Opacity = 0;
            FloatingToolbar.IsHitTestVisible = toolbarVisible = false;
            RootGrid.Focusable = true;
            RootGrid.Focus();
        }
        SetToolbarVisibility(!active);
        if (!active) ShowToolbarTemporarily();
        FullscreenBtn.Content = active ? "🗗 Windowed" : "⛶ Fullscreen";
        WindowGrip.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ResizePictureWindow(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (Owner is not PlayerWindow player || player.WindowState != WindowState.Normal) return;
        player.BeginManualResize();
        player.Width = Math.Max(player.MinWidth, player.Width + e.HorizontalChange);
        player.Height = Math.Max(player.MinHeight, player.Height + e.VerticalChange);
        e.Handled = true;
    }

    public void SetFillModeState(int mode) =>
        FillModeBtn.Content = mode switch { 1 => "Fill", 2 => "Stretch", 3 => "1:1", _ => "Fit" };

    public void SetCleanFeedState(bool active) =>
        CleanFeedBtn.Content = active ? "Clean feed ●" : "Clean feed";

    public void ApplyToolbarPosition(ToolbarPosition position)
    {
        toolbarPosition = position;
        if (position == ToolbarPosition.Hidden)
        {
            FloatingToolbar.Visibility = Visibility.Collapsed;
            return;
        }
        FloatingToolbar.Visibility = Visibility.Visible;
        double topOffset = Docked ? TopBar.Height + 10 : 12;
        switch (position)
        {
            case ToolbarPosition.Top:
                ToolbarPanel.Orientation = Orientation.Horizontal;
                FloatingToolbar.HorizontalAlignment = HorizontalAlignment.Center;
                FloatingToolbar.VerticalAlignment = VerticalAlignment.Top;
                FloatingToolbar.Margin = new Thickness(10, topOffset, 10, 0);
                break;
            case ToolbarPosition.Left:
                ToolbarPanel.Orientation = Orientation.Vertical;
                FloatingToolbar.HorizontalAlignment = HorizontalAlignment.Left;
                FloatingToolbar.VerticalAlignment = VerticalAlignment.Center;
                FloatingToolbar.Margin = new Thickness(12, topOffset, 0, 16);
                break;
            case ToolbarPosition.Right:
                ToolbarPanel.Orientation = Orientation.Vertical;
                FloatingToolbar.HorizontalAlignment = HorizontalAlignment.Right;
                FloatingToolbar.VerticalAlignment = VerticalAlignment.Center;
                FloatingToolbar.Margin = new Thickness(0, topOffset, 12, 16);
                break;
            case ToolbarPosition.Floating:
                ToolbarPanel.Orientation = Orientation.Horizontal;
                FloatingToolbar.HorizontalAlignment = HorizontalAlignment.Center;
                FloatingToolbar.VerticalAlignment = VerticalAlignment.Bottom;
                FloatingToolbar.Margin = new Thickness(10, 0, 10, 32);
                break;
            default:
                ToolbarPanel.Orientation = Orientation.Horizontal;
                FloatingToolbar.HorizontalAlignment = HorizontalAlignment.Center;
                FloatingToolbar.VerticalAlignment = VerticalAlignment.Bottom;
                FloatingToolbar.Margin = new Thickness(10, 0, 10, 16);
                break;
        }
    }

    public void SetMix(float volume, bool muted)
    {
        suppressVolumeEvent = true;
        VolumeSlider.Value = Math.Round(Math.Clamp(volume, 0f, 1f) * 100);
        IsMuted = muted;
        MuteBtn.Content = muted ? "🔇" : "🔊";
        suppressVolumeEvent = false;
    }

    public void SetZoom(int value)
    {
        int clamped = Math.Clamp(value, 50, 400);
        ZoomBtn.Content = $"{clamped}%";
        suppressZoomEvent = true;
        ZoomSlider.Value = clamped;
        suppressZoomEvent = false;
    }
    private void ZoomIn(object sender, RoutedEventArgs e) => ZoomRequested?.Invoke(10);
    private void ZoomOut(object sender, RoutedEventArgs e) => ZoomRequested?.Invoke(-10);
    private void ZoomReset(object sender, RoutedEventArgs e) => ZoomRequested?.Invoke(0);
    private void OnZoomSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (suppressZoomEvent) return;
        ZoomSetRequested?.Invoke((int)Math.Round(e.NewValue));
    }
    private void OnPictureWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.OriginalSource != RootGrid) return;
        ZoomRequested?.Invoke(Math.Sign(e.Delta) * 10);
        e.Handled = true;
    }

    public void ToggleStats()
    {
        StatsHud.Visibility = StatsHud.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    public void UpdateStats(EngineStatsDto stats, string modeLabel)
    {
        string codec = stats.Codec switch
        {
            1 => "H.264",
            2 => "H.265 / HEVC",
            3 => "Miracast BGRA",
            _ => "Auto"
        };
        string dec = stats.HardwareDecode ? "D3D11VA (GPU)" : "Software (CPU)";
        StatsHeader.Text = $"{modeLabel} · {codec} · {dec}";
        StatsBody.Text =
            $"Resolution:  {stats.Width} × {stats.Height}\n" +
            $"FPS (in/out): {stats.FpsReceived:F1} / {stats.FpsDisplayed:F1}\n" +
            $"Bitrate:     {stats.BitrateKbps / 1000.0:F2} Mbps\n" +
            $"Decode time: {stats.DecodeTimeMs:F2} ms\n" +
            $"Est latency: {stats.EstimatedLatencyMs:F0} ms\n" +
            $"Dropped:     {stats.FramesDropped}";
    }

    public void ShowToast(string text, string? openFolderPath = null)
    {
        ToastText.Text = text;
        toastFolderPath = !string.IsNullOrWhiteSpace(openFolderPath) ? openFolderPath : null;
        ToastOpenBtn.Visibility = toastFolderPath != null ? Visibility.Visible : Visibility.Collapsed;
        ToastBadge.Visibility = Visibility.Visible;
        toastTimer.Stop();
        toastTimer.Start();
    }

    private void OnToastMouseEnter(object sender, MouseEventArgs e) => toastTimer.Stop();
    private void OnToastMouseLeave(object sender, MouseEventArgs e)
    {
        if (ToastBadge.Visibility == Visibility.Visible) toastTimer.Start();
    }

    private void OnToastOpenClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(toastFolderPath)) return;
        try
        {
            Directory.CreateDirectory(toastFolderPath);
            Process.Start(new ProcessStartInfo(toastFolderPath) { UseShellExecute = true });
        }
        catch { }
    }

    public void ShowToolbarTemporarily()
    {
        SetToolbarVisibility(true);
        hideTimer.Stop();
        hideTimer.Start();
    }

    private void SetToolbarVisibility(bool show)
    {
        if (toolbarVisible == show) return;
        toolbarVisible = show;
        FloatingToolbar.IsHitTestVisible = show;

        double target = show ? 1.0 : 0.0;
        if (ThemeManager.IsReducedMotion)
        {
            FloatingToolbar.Opacity = target;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(show ? 160 : 220);
        var anim = new DoubleAnimation(target, duration)
        {
            EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn }
        };
        FloatingToolbar.BeginAnimation(OpacityProperty, anim);

    }

    private Point? down;
    private Rect initial;
    private int edgeX, edgeY;
    private bool moved;

    private (int x, int y) Edge(Point p) => Owner?.WindowState != WindowState.Normal ? (0, 0) :
        (p.X < 9 ? -1 : p.X >= ActualWidth - 9 ? 1 : 0, p.Y < 9 ? -1 : p.Y >= ActualHeight - 9 ? 1 : 0);

    private void OnOverlayMouseMove(object sender, MouseEventArgs e)
    {
        Point point = e.GetPosition(RootGrid);
        if (fullscreen)
        {
            if (FullscreenHover && point.Y <= 7) { if (!hover.IsEnabled) hover.Start(); }
            else hover.Stop();
            return;
        }
        ShowToolbarTemporarily();
        if (down is not Point origin || !RootGrid.IsMouseCaptured || Owner == null)
        {
            var (x, y) = Edge(point);
            RootGrid.Cursor = x != 0 && y != 0 ? (x == y ? Cursors.SizeNWSE : Cursors.SizeNESW)
                : x != 0 ? Cursors.SizeWE : y != 0 ? Cursors.SizeNS : Cursors.Arrow;
            return;
        }

        Vector delta = RootGrid.PointToScreen(point) - origin;
        delta = PresentationSource.FromVisual(this)!.CompositionTarget.TransformFromDevice.Transform(delta);
        if (!moved && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        moved = true;
        if (Owner.WindowState != WindowState.Normal) return;
        if (edgeX == 0 && edgeY == 0)
        {
            RootGrid.Cursor = Cursors.SizeAll;
            Owner.Left = Math.Clamp(initial.Left + delta.X, SystemParameters.VirtualScreenLeft - initial.Width + 48,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 48);
            Owner.Top = Math.Clamp(initial.Top + delta.Y, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 48);
            return;
        }
        if (Owner is PlayerWindow player) player.BeginManualResize();
        if (edgeX != 0)
        {
            Owner.Width = Math.Max(Owner.MinWidth, initial.Width + delta.X * edgeX);
            if (edgeX < 0) Owner.Left = initial.Right - Owner.Width;
        }
        if (edgeY != 0)
        {
            Owner.Height = Math.Max(Owner.MinHeight, initial.Height + delta.Y * edgeY);
            if (edgeY < 0) Owner.Top = initial.Bottom - Owner.Height;
        }
    }

    private void OnOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource != RootGrid || e.ChangedButton != MouseButton.Left || Owner == null) return;
        singleClick.Stop();
        if (fullscreen && e.ClickCount != 2) return;
        if (e.ClickCount == 2) FullscreenToggled?.Invoke(this, EventArgs.Empty);
        else
        {
            Point p = e.GetPosition(RootGrid);
            (edgeX, edgeY) = Edge(p);
            moved = false;
            initial = new Rect(Owner.Left, Owner.Top, Owner.ActualWidth, Owner.ActualHeight);
            if (RootGrid.CaptureMouse()) down = RootGrid.PointToScreen(p);
        }
        e.Handled = true;
    }

    private void EndPictureDrag(object sender, MouseButtonEventArgs e)
    {
        if (down == null) return;
        down = null;
        RootGrid.ReleaseMouseCapture();
        RootGrid.Cursor = Cursors.Arrow;
        if (!moved && edgeX == 0 && edgeY == 0) singleClick.Start();
        e.Handled = true;
    }

    private void OnFullscreenClick(object sender, RoutedEventArgs e) => FullscreenToggled?.Invoke(this, EventArgs.Empty);
    private void OnFillModeClick(object sender, RoutedEventArgs e) => FillModeToggled?.Invoke(this, EventArgs.Empty);
    private void OnTopmostClick(object sender, RoutedEventArgs e) => TopmostToggled?.Invoke(this, EventArgs.Empty);
    private void OnRotateClick(object sender, RoutedEventArgs e) => RotateRequested?.Invoke(this, EventArgs.Empty);
    private void OnRotateLeftClick(object sender, RoutedEventArgs e) => RotateLeftRequested?.Invoke(this, EventArgs.Empty);
    private void OnScreenshotClick(object sender, RoutedEventArgs e) => ScreenshotRequested?.Invoke(this, EventArgs.Empty);
    private void OnCleanFeedClick(object sender, RoutedEventArgs e) => CleanFeedRequested?.Invoke(this, EventArgs.Empty);
    private void OnStatsClick(object sender, RoutedEventArgs e) => ToggleStats();
    private void OnDisconnectClick(object sender, RoutedEventArgs e) => DisconnectRequested?.Invoke(this, EventArgs.Empty);

    internal void ToggleMute()
    {
        IsMuted = !IsMuted;
        MuteBtn.Content = IsMuted ? "🔇" : "🔊";
        AudioChanged?.Invoke(this, (IsMuted, (float)(VolumeSlider.Value / 100)));
    }

    internal void ApplyShortcutLabels(HotkeyRegistry hotkeys)
    {
        MinimizeDevice.ToolTip = $"Minimize ({hotkeys.Format(HotkeyAction.MinimizeViewer)})";
        HideDevice.ToolTip = $"Hide without disconnecting ({hotkeys.Format(HotkeyAction.HideViewer)})";
        CloseDevice.ToolTip = $"Disconnect this device ({hotkeys.Format(HotkeyAction.CloseViewer)})";
        HeaderBtn.ToolTip = $"Show or hide device name ({hotkeys.Format(HotkeyAction.ToggleHeader)})";
        RecordButton.ToolTip = $"Record video only to Videos / MirrorDeck ({hotkeys.Format(HotkeyAction.ToggleRecording)})";
        FullscreenBtn.ToolTip = $"Toggle Fullscreen ({hotkeys.Format(HotkeyAction.ToggleFullscreen)})";
        FillModeBtn.ToolTip = $"Cycle Fit, Fill, Stretch and 1:1 ({hotkeys.Format(HotkeyAction.ToggleFillMode)}). Drag the picture to move, or drag an edge to resize.";
        ZoomOutBtn.ToolTip = $"Zoom out ({hotkeys.Format(HotkeyAction.ZoomOut)})";
        ZoomBtn.ToolTip = $"Reset zoom ({hotkeys.Format(HotkeyAction.ZoomReset)})";
        ZoomInBtn.ToolTip = $"Zoom in ({hotkeys.Format(HotkeyAction.ZoomIn)})";
        TopmostBtn.ToolTip = $"Pin above normal windows ({hotkeys.Format(HotkeyAction.TogglePin)}). Other topmost windows, exclusive fullscreen and security prompts can cover the player.";
        RotateBtn.ToolTip = $"Rotate View 90° ({hotkeys.Format(HotkeyAction.RotateView)})";
        ScreenshotBtn.ToolTip = $"Save Screenshot ({hotkeys.Format(HotkeyAction.Screenshot)})";
        StatsBtn.ToolTip = $"Toggle Stats Overlay ({hotkeys.Format(HotkeyAction.ToggleStats)})";
        MuteBtn.ToolTip = $"Mute / Unmute ({hotkeys.Format(HotkeyAction.ToggleMute)})";
        DisconnectBtn.ToolTip = $"Disconnect ({hotkeys.Format(HotkeyAction.CloseViewer)})";
    }

    private void OnMuteClick(object sender, RoutedEventArgs e) => ToggleMute();

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (suppressVolumeEvent) return;
        if (e.NewValue > 0 && IsMuted) { IsMuted = false; MuteBtn.Content = "🔊"; }
        AudioChanged?.Invoke(this, (IsMuted, (float)(e.NewValue / 100)));
    }
}
