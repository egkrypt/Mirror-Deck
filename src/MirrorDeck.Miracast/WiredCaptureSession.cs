using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Render;

namespace MirrorDeck.Miracast;

public sealed class WiredCaptureSession : IDisposable
{
    private readonly object gate = new();
    private readonly MediaCapture capture = new();
    private readonly SharedD3DSurface surface = new();
    private MediaSource? source;
    private MediaPlayer? player;
    private AudioGraph? audioGraph;
    private AudioDeviceInputNode? input;
    private bool disposed;
    private int presenting;
    private int failed;

    public Func<nint, int, int, Task>? PresentFrameAsync { get; set; }
    public event EventHandler<string>? PlaybackFailed;

    public async Task InitializeAsync(DeviceInformation videoDevice, DeviceInformation? audioDevice)
    {
        await capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            VideoDeviceId = videoDevice.Id,
            StreamingCaptureMode = StreamingCaptureMode.Video,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly
        });

        var videoSource = capture.FrameSources.Values.FirstOrDefault(frame =>
            frame.Info.SourceKind == MediaFrameSourceKind.Color && frame.Info.MediaStreamType == MediaStreamType.VideoPreview)
            ?? capture.FrameSources.Values.FirstOrDefault(frame => frame.Info.SourceKind == MediaFrameSourceKind.Color)
            ?? throw new InvalidOperationException("The selected input did not expose a color video stream.");
        source = MediaSource.CreateFromMediaFrameSource(videoSource);
        player = new MediaPlayer { IsVideoFrameServerEnabled = true, RealTimePlayback = true, Source = source };
        player.VideoFrameAvailable += OnVideoFrameAvailable;
        player.MediaFailed += OnMediaFailed;

        if (audioDevice is null) return;
        var graph = await AudioGraph.CreateAsync(new AudioGraphSettings(AudioRenderCategory.Media)
        {
            QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency
        });
        audioGraph = graph.Graph ?? throw new InvalidOperationException($"Could not initialize capture audio ({graph.Status}).");
        var captureInput = await audioGraph.CreateDeviceInputNodeAsync(MediaCategory.Other, audioGraph.EncodingProperties, audioDevice);
        input = captureInput.DeviceInputNode ?? throw new InvalidOperationException($"Could not open the selected audio input ({captureInput.Status}).");
        var playbackOutput = await audioGraph.CreateDeviceOutputNodeAsync();
        var output = playbackOutput.DeviceOutputNode ?? throw new InvalidOperationException($"Could not open the default Windows audio output ({playbackOutput.Status}).");
        input.AddOutgoingConnection(output);
    }

    public void Start()
    {
        player?.Play();
        audioGraph?.Start();
    }

    public void UpdateAudio(bool muted, float volume)
    {
        if (input is not null) input.OutgoingGain = muted ? 0 : Math.Clamp(volume, 0f, 1f);
    }

    private async void OnVideoFrameAvailable(MediaPlayer sender, object args)
    {
        if (Interlocked.Exchange(ref presenting, 1) != 0) return;
        try
        {
            int width;
            int height;
            nint handle;
            lock (gate)
            {
                if (disposed || sender != player) return;
                width = (int)sender.PlaybackSession.NaturalVideoWidth;
                height = (int)sender.PlaybackSession.NaturalVideoHeight;
                if (width <= 0 || height <= 0) return;
                if (!surface.EnsureSize(width, height) || surface.WinRtSurface is null)
                    throw new InvalidOperationException("Could not allocate a capture surface on the GPU.");
                sender.CopyFrameToVideoSurface(surface.WinRtSurface);
                surface.FlushContext();
                handle = surface.SharedHandle;
            }
            if (handle != 0 && PresentFrameAsync is { } present)
                await present(handle, width, height).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            ReportFailure(error.Message);
        }
        finally
        {
            Volatile.Write(ref presenting, 0);
        }
    }

    private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) => ReportFailure(args.ErrorMessage);

    private void ReportFailure(string message)
    {
        if (Interlocked.Exchange(ref failed, 1) == 0)
            PlaybackFailed?.Invoke(this, message);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
        }
        if (player is not null)
        {
            player.VideoFrameAvailable -= OnVideoFrameAvailable;
            player.MediaFailed -= OnMediaFailed;
            player.Dispose();
        }
        source?.Dispose();
        audioGraph?.Dispose();
        capture.Dispose();
        surface.Dispose();
    }
}
