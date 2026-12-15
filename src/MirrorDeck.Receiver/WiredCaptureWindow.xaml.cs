using System.Windows;
using System.Windows.Controls;
using MirrorDeck.Core;
using MirrorDeck.Miracast;
using Windows.Devices.Enumeration;

namespace MirrorDeck.App;

internal sealed partial class WiredCaptureWindow : Window
{
    private readonly string dataDirectory;
    private readonly TrustStore trustStore;
    private readonly AppSettings settings;
    internal SessionManager Sessions { get; init; } = new();
    private Session<PlayerWindow>? live;
    internal Session<PlayerWindow>? LiveSession => live;
    private PlayerWindow? preview => live?.Window;
    private void OnShowPreview(object sender, RoutedEventArgs e) => preview?.RestoreDevice();
    private EngineHost? engine;
    private WiredCaptureSession? capture;
    private bool busy;
    private bool closed;

    public WiredCaptureWindow(string dataDirectory, TrustStore trustStore, AppSettings settings)
    {
        this.dataDirectory = dataDirectory;
        this.trustStore = trustStore;
        this.settings = settings;
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyWindowBackdrop(this, settings.Theme);
        Loaded += async (_, _) => await RefreshInputsAsync();
        Closed += async (_, _) =>
        {
            closed = true;
            await StopPreviewAsync();
        };
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshInputsAsync();
    private void OnVideoInputChanged(object sender, SelectionChangedEventArgs e) => UpdateControls();

    private async Task RefreshInputsAsync()
    {
        busy = true;
        UpdateControls();
        Status.Text = "Looking for capture inputs…";
        try
        {
            var video = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
            var audio = await DeviceInformation.FindAllAsync(DeviceClass.AudioCapture);
            if (closed) return;
            VideoInput.ItemsSource = video;
            var inputs = new List<AudioChoice> { new("No audio", null) };
            inputs.AddRange(audio.Select(device => new AudioChoice(device.Name, device)));
            AudioInput.ItemsSource = inputs;
            // The user explicitly selects a capture card. Never start a built-in camera or mic automatically.
            VideoInput.SelectedIndex = -1;
            AudioInput.SelectedIndex = 0;
            Status.Text = video.Count == 0 ? "No video input detected. Check the USB capture card and refresh." : "Select your capture card to start.";
        }
        catch (Exception error)
        {
            if (!closed) Status.Text = $"Could not list capture inputs. {error.Message}";
        }
        finally
        {
            busy = false;
            if (!closed) UpdateControls();
        }
    }

    public event Action<string>? SessionOpened;

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (busy || closed) return;
        busy = true;
        UpdateControls();
        try
        {
            if (preview is not null)
            {
                await StopPreviewAsync();
                Status.Text = "Preview stopped.";
                return;
            }
            if (VideoInput.SelectedItem is not DeviceInformation video) return;

            var cast = Sessions.TryStart<PlayerWindow>("wired:" + video.Id, SessionKind.Hdmi, video.Name,
                new SessionOptions(Muted: settings.AudioMuted, Volume: settings.AudioVolume));
            if (cast == null) { Status.Text = "Disconnect the current device first."; return; }
            live = cast;
            Status.Text = "Opening capture input…";
            var session = new WiredCaptureSession();
            capture = session;
            var host = new EngineHost(dataDirectory);
            engine = host;
            session.PlaybackFailed += (_, message) => Dispatcher.BeginInvoke(() => StopFailedPreviewAsync(session, message));
            var audio = (AudioInput.SelectedItem as AudioChoice)?.Device;
            await session.InitializeAsync(video, audio);
            if (closed) return;
            if (!await host.StartAsync("MirrorDeck Wired", [], new AudioSettingsDto(false, false, 1, string.Empty)))
                throw new InvalidOperationException("Could not start the video engine.");
            if (closed) return;

            var window = new PlayerWindow("wired:" + video.Id, video.Name, "Wired capture", trustStore, settings.AudioVolume, settings.AudioMuted) { FullscreenHover = settings.FullscreenHover };
            cast.Window = window;
            window.ViewSettingsChanged += async (_, view) =>
            {
                if (!cast.IsCurrent) return;
                cast.Rotated(view.RotationDegrees);
                await host.UpdateVideoSettingsAsync(settings.ToVideoSettingsDto(view.RotationDegrees, view.FillMode, view.ZoomPercent));
            };
            window.RecordRequested += async (_, path) => await host.RecordAsync(path);
            window.ScreenshotRequested += async (_, path) => await host.TakeScreenshotAsync(path);
            window.AudioChanged += (_, state) =>
            {
                if (!cast.IsCurrent) return;
                cast.AudioChanged(state.Muted, state.Volume);
                session.UpdateAudio(state.Muted, state.Volume);
            };
            window.Closed += async (_, _) =>
            {
                if (preview != window) return;
                cast.Window = null;
                await StopPreviewAsync();
                if (!closed)
                {
                    Status.Text = "Preview stopped.";
                    UpdateControls();
                }
            };
            host.EventReceived += (_, ev) =>
            {
                if (ev.Type == "Recording")
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (!cast.IsCurrent) return;
                        cast.RecordingChanged(ev.Active);
                        window.RecordingChanged(ev.Success, ev.Active);
                    });
                else if (ev.Type == "ScreenshotSaved")
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (cast.IsCurrent) window.ShowToast(ev.Success ? "Screenshot saved" : "Screenshot failed");
                    });
                else if (ev.Type == "EngineCrashed")
                    Dispatcher.BeginInvoke(() => StopFailedPreviewAsync(session, "The video engine stopped. Start preview to reconnect."));
            };
            window.Show();
            var hwnd = await window.WaitForSurfaceHandleAsync();
            if (closed || preview != window) return;
            await host.AttachSurfaceAsync(hwnd);
            if (closed || preview != window) return;
            int lastWidth = 0;
            int lastHeight = 0;
            session.PresentFrameAsync = async (handle, width, height) =>
            {
                if (width != lastWidth || height != lastHeight)
                {
                    (lastWidth, lastHeight) = (width, height);
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        if (preview == window) window.UpdateVideoSize(width, height);
                    });
                }
                await host.SubmitExternalTextureAsync(handle, width, height).ConfigureAwait(false);
            };
            session.UpdateAudio(settings.AudioMuted, settings.AudioVolume);
            session.Start();
            cast.Connected();
            SessionOpened?.Invoke("HDMI capture");
            Status.Text = $"Previewing {video.Name}.";
        }
        catch (Exception error)
        {
            await StopPreviewAsync();
            if (!closed) Status.Text = $"Could not start wired capture. {error.Message}";
        }
        finally
        {
            busy = false;
            if (closed) await StopPreviewAsync();
            else UpdateControls();
        }
    }

    private async Task StopFailedPreviewAsync(WiredCaptureSession session, string message)
    {
        if (closed || capture != session) return;
        await StopPreviewAsync();
        if (closed) return;
        Status.Text = $"Capture stopped. {message}";
        UpdateControls();
    }

    private async Task StopPreviewAsync()
    {
        var window = preview;
        live?.Dispose();
        live = null;
        window?.Close();
        if (busy && closed) return; // Initialization owns the resources until its awaits finish.
        var host = engine;
        engine = null;
        var session = capture;
        capture = null;
        try { session?.Dispose(); }
        catch (System.Runtime.InteropServices.COMException) { /* The capture device may already be disconnected. */ }
        finally { if (host is not null) await host.DisposeAsync(); }
    }

    private void UpdateControls()
    {
        if (StartButton is null) return;
        bool playing = preview is not null;
        ShowPreview.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.IsEnabled = VideoInput.IsEnabled = AudioInput.IsEnabled = !busy && !playing;
        StartButton.IsEnabled = !busy && (playing || VideoInput.SelectedItem is DeviceInformation);
        StartButton.Content = playing ? "Stop preview" : "Start preview";
    }

    private sealed record AudioChoice(string Name, DeviceInformation? Device);
}
