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
    private bool toolbarVisible;
    private bool suppressVolumeEvent;

    private PlayerPreferences preferences = new();
    private Action? savePreferences;
    private Point grab;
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
    public event EventHandler? ScreenshotRequested;
    public event EventHandler? DisconnectRequested;
    public event EventHandler<(bool Muted, float Volume)>? AudioChanged;
    public event EventHandler<AirPlayAudioRoute>? AirPlayAudioRouteChanged;
    public event EventHandler? DragMoveRequested;

    public bool IsMuted { get; private set; }

    public PlayerOverlayWindow(string title, float initialVolume, bool initialMuted)
    {
        InitializeComponent();
        DeviceTitle.Text = title;
        IsMuted = initialMuted;
        suppressVolumeEvent = true;
        VolumeSlider.Value = Math.Clamp(initialVolume, 0f, 1f);
        suppressVolumeEvent = false;
        MuteBtn.Content = IsMuted ? "🔇" : "🔊";

        hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        hideTimer.Tick += (_, _) =>
        {
            hideTimer.Stop();
            SetToolbarVisibility(false);
        };

        toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        toastTimer.Tick += (_, _) =>
        {
            toastTimer.Stop();
            ToastBadge.Visibility = Visibility.Collapsed;
        };

        singleClick.Tick += (_, _) => { singleClick.Stop(); ToggleHeader(); };
        Closed += (_, _) => { hideTimer.Stop(); toastTimer.Stop(); singleClick.Stop(); };
        ShowToolbarTemporarily();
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
        TopBar.Visibility = preferences.HeaderHidden ? Visibility.Collapsed : Visibility.Visible;
        savePreferences?.Invoke();
    }

    private void OnHeaderClick(object sender, RoutedEventArgs e) => ToggleHeader();
    private void OnRecordClick(object sender, RoutedEventArgs e) => RecordRequested?.Invoke(this, EventArgs.Empty);
    public void SetRecording(bool active)
    {
        RecordButton.Content = active ? "Stop recording" : "Record";
        RecordingBadge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HeaderBoundsChanged(object sender, SizeChangedEventArgs e)
    {
        if (TopBar == null || RootGrid == null || RootGrid.ActualWidth == 0) return;
        TopBar.MaxWidth = Math.Max(1, RootGrid.ActualWidth - 16);
        PlaceHeader();
    }

    private void PlaceHeader()
    {
        Canvas.SetLeft(TopBar, 8 + preferences.X * Math.Max(0, RootGrid.ActualWidth - TopBar.ActualWidth - 16));
        Canvas.SetTop(TopBar, 8 + preferences.Y * Math.Max(0, RootGrid.ActualHeight - TopBar.ActualHeight - 16));
    }

    private void BeginHeaderDrag(object sender, MouseButtonEventArgs e)
    {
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

    public void SetTitle(string title) => DeviceTitle.Text = title;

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

    public void SetFullscreenState(bool active) =>
        FullscreenBtn.Content = active ? "🗗 Windowed" : "⛶ Fullscreen";

    public void SetFillModeState(bool fill) =>
        FillModeBtn.Content = fill ? "⊞ Fill" : "⊡ Fit";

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

    public void ShowToast(string text)
    {
        ToastText.Text = text;
        ToastBadge.Visibility = Visibility.Visible;
        toastTimer.Stop();
        toastTimer.Start();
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

    private void OnOverlayMouseMove(object sender, MouseEventArgs e) => ShowToolbarTemporarily();

    private void OnOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource != RootGrid || e.ChangedButton != MouseButton.Left) return;
        singleClick.Stop();
        if (e.ClickCount == 2) FullscreenToggled?.Invoke(this, EventArgs.Empty);
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) DragMoveRequested?.Invoke(this, EventArgs.Empty);
        else singleClick.Start();
        e.Handled = true;
    }

    private void OnFullscreenClick(object sender, RoutedEventArgs e) => FullscreenToggled?.Invoke(this, EventArgs.Empty);
    private void OnFillModeClick(object sender, RoutedEventArgs e) => FillModeToggled?.Invoke(this, EventArgs.Empty);
    private void OnTopmostClick(object sender, RoutedEventArgs e) => TopmostToggled?.Invoke(this, EventArgs.Empty);
    private void OnRotateClick(object sender, RoutedEventArgs e) => RotateRequested?.Invoke(this, EventArgs.Empty);
    private void OnScreenshotClick(object sender, RoutedEventArgs e) => ScreenshotRequested?.Invoke(this, EventArgs.Empty);
    private void OnStatsClick(object sender, RoutedEventArgs e) => ToggleStats();
    private void OnDisconnectClick(object sender, RoutedEventArgs e) => DisconnectRequested?.Invoke(this, EventArgs.Empty);

    private void OnMuteClick(object sender, RoutedEventArgs e)
    {
        IsMuted = !IsMuted;
        MuteBtn.Content = IsMuted ? "🔇" : "🔊";
        AudioChanged?.Invoke(this, (IsMuted, (float)VolumeSlider.Value));
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (suppressVolumeEvent) return;
        if (e.NewValue > 0 && IsMuted) { IsMuted = false; MuteBtn.Content = "🔊"; }
        AudioChanged?.Invoke(this, (IsMuted, (float)e.NewValue));
    }
}
