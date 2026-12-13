using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using MirrorDeck.Core;
using Windows.ApplicationModel;
using Windows.Graphics;
using Windows.Media.Miracast;
using Windows.Media.Playback;

namespace MirrorDeck.Miracast;

public sealed record MiracastCapability(
    bool IsSupported,
    bool HasExternalConflict,
    bool WlanAdapterVisible,
    string StatusTitle,
    string Detail,
    string DiagnosticReport);

public sealed record MiracastConnectionPrompt(
    string DeviceId,
    string DeviceName,
    string Pin,
    TaskCompletionSource<(bool Allow, bool Remember)> Decision);

public sealed class MiracastController : IDisposable
{
    private readonly object gate = new();
    private MiracastReceiver? receiver;
    private MiracastReceiverSession? session;
    private MiracastReceiverConnection? activeConnection;
    private MediaPlayer? mediaPlayer;
    private SharedD3DSurface? sharedSurface;
    private VideoSettingsDto? suggestedQuality;
    private bool isListening;
    private bool disposed;

    private long framesPresented;
    private readonly Stopwatch statsClock = new();
    private int negotiatedWidth;
    private int negotiatedHeight;
    private int negotiatedBitrateKbps;

    public event EventHandler<MiracastConnectionPrompt>? ConnectionRequested;
    public event EventHandler<(string DeviceId, string Name)>? SessionStarted;
    public event EventHandler<(int Width, int Height, int BitrateKbps)>? StreamNegotiated;
    public event EventHandler<(nint SharedHandle, int Width, int Height)>? FrameReady;
    public event EventHandler<string>? SessionEnded;
    public event EventHandler<string>? StatusChanged;

    public bool IsListening => isListening;

    public static MiracastCapability InspectCapability()
    {
        bool wifiDetected = NetworkInterface.GetAllNetworkInterfaces()
            .Any(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);

        try
        {
            var status = new MiracastReceiver().GetStatus();
            var report = $"WiFiStatus={status.WiFiStatus}\nListeningStatus={status.ListeningStatus}\nWlanAdapterVisible={wifiDetected}\n";

            bool externalConflict = status.ListeningStatus is
                MiracastReceiverListeningStatus.Listening or
                MiracastReceiverListeningStatus.DisabledByPolicy;

            return status.WiFiStatus switch
            {
                MiracastReceiverWiFiStatus.MiracastSupported or MiracastReceiverWiFiStatus.MiracastSupportNotOptimized =>
                    externalConflict
                        ? new(true, true, wifiDetected, "Conflict detected",
                            "Windows 'Project to this PC' or Wireless Display is currently using the Miracast receiver.", report)
                        : new(true, false, wifiDetected, "Ready for Smart View",
                            "Open Samsung Smart View (or Wireless Display) and select this PC.", report),

                MiracastReceiverWiFiStatus.MiracastNotSupported when wifiDetected =>
                    new(false, false, true, "Adapter unsupported",
                        "Windows reports that this Wi-Fi adapter or its driver does not support Miracast reception.", report),

                _ => new(false, false, wifiDetected, "Unavailable on this PC",
                    wifiDetected
                        ? "Turn Wi-Fi on and check that your Wi-Fi driver supports Wi-Fi Direct / Miracast."
                        : "This PC has no Miracast Wi-Fi adapter (Ethernet only). Add a Miracast-capable USB/PCIe Wi-Fi adapter to receive Android Smart View.",
                    report)
            };
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or TypeLoadException)
        {
            var report = $"GetStatus=0x{error.HResult:X8}\n{error.Message}\nWlanAdapterVisible={wifiDetected}\n";
            var detail = wifiDetected
                ? "Windows could not query the Miracast receiver status."
                : "This PC needs a Wi-Fi adapter with Miracast support to receive Android Smart View.";
            return new(false, false, wifiDetected, "Unavailable", detail, report);
        }
    }

    public static async Task<string> RunSessionDiagnosticAsync()
    {
        const int NoPackage = unchecked((int)0x80073D54);
        var report = new StringBuilder();
        try
        {
            report.AppendLine($"PackageIdentity={Package.Current.Id.FullName}");
        }
        catch (Exception error) when (error.HResult == NoPackage)
        {
            report.AppendLine("PackageIdentity=None");
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            report.AppendLine($"PackageIdentityError=0x{error.HResult:X8}");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        string step = "GetStatus";
        try
        {
            var rx = new MiracastReceiver();
            var before = await rx.GetStatusAsync().AsTask(timeout.Token);
            report.AppendLine($"WiFiStatus={before.WiFiStatus}");
            report.AppendLine($"ListeningStatus={before.ListeningStatus}");
            if (before.ListeningStatus != MiracastReceiverListeningStatus.NotListening)
            {
                report.AppendLine("SessionTest=Skipped because Windows reports an active or disabled receiver.");
                return report.ToString();
            }

            step = "CreateSession";
            using (var sess = await rx.CreateSessionAsync(null).AsTask(timeout.Token))
            {
                report.AppendLine("CreateSession=Success");
                sess.ConnectionCreated += (_, request) =>
                    request.Connection.Disconnect(MiracastReceiverDisconnectReason.ConnectionNotAccepted);
                step = "StartSession";
                var start = await sess.StartAsync().AsTask(timeout.Token);
                report.AppendLine($"StartSession={start.Status}");
                if (start.ExtendedError is { } err)
                    report.AppendLine($"StartExtendedError=0x{err.HResult:X8}");
                if (start.Status == MiracastReceiverSessionStartStatus.Success)
                {
                    step = "ListeningStatus";
                    var listening = await rx.GetStatusAsync().AsTask(timeout.Token);
                    report.AppendLine($"ListeningDuringSession={listening.ListeningStatus}");
                }
            }
            report.AppendLine("SessionDisposed=True");
        }
        catch (OperationCanceledException)
        {
            report.AppendLine($"{step}=TimedOut");
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or TypeLoadException)
        {
            report.AppendLine($"{step}=0x{error.HResult:X8} {error.Message}");
        }
        return report.ToString();
    }

    public async Task<(bool Started, string Message)> StartAsync(
        string displayName,
        VideoSettingsDto quality,
        bool requireApproval,
        bool askEveryTime,
        TrustStore trustStore)
    {
        Stop();
        if (!NetworkDiagnostics.CanReceive())
        {
            const string message = "Paused · private network required";
            StatusChanged?.Invoke(this, message);
            return (false, message);
        }
        suggestedQuality = quality;

        var cap = InspectCapability();
        if (!cap.IsSupported)
        {
            StatusChanged?.Invoke(this, cap.StatusTitle);
            return (false, cap.Detail);
        }
        if (cap.HasExternalConflict)
        {
            StatusChanged?.Invoke(this, cap.StatusTitle);
            return (false, cap.Detail);
        }

        try
        {
            receiver = new MiracastReceiver();
            var settings = receiver.GetDefaultSettings();
            settings.FriendlyName = string.IsNullOrWhiteSpace(displayName) ? Environment.MachineName : displayName;
            settings.ModelName = "MirrorDeck";
            settings.ModelNumber = "1.0";
            settings.AuthorizationMethod = MiracastReceiverAuthorizationMethod.PinDisplayRequired;
            settings.RequireAuthorizationFromKnownTransmitters = true;

            var applyResult = receiver.DisconnectAllAndApplySettings(settings);
            if (applyResult.Status != MiracastReceiverApplySettingsStatus.Success)
            {
                string msg = $"Miracast settings failed: {applyResult.Status}";
                StatusChanged?.Invoke(this, msg);
                return (false, msg);
            }

            session = await receiver.CreateSessionAsync(null);
            session.AllowConnectionTakeover = true;
            session.MaxSimultaneousConnections = 1;

            session.ConnectionCreated += async (_, args) =>
                await HandleConnectionCreatedAsync(args, requireApproval, askEveryTime, trustStore);
            session.MediaSourceCreated += (_, args) => HandleMediaSourceCreated(args);
            session.Disconnected += (_, args) => HandleDisconnected(args);

            var startResult = await session.StartAsync();
            if (startResult.Status != MiracastReceiverSessionStartStatus.Success)
            {
                string detail = startResult.ExtendedError is { } ex
                    ? $"Miracast could not start ({startResult.Status}, 0x{ex.HResult:X8})."
                    : $"Miracast could not start ({startResult.Status}).";
                Stop();
                StatusChanged?.Invoke(this, detail);
                return (false, detail);
            }

            isListening = true;
            StatusChanged?.Invoke(this, $"Ready — visible as {settings.FriendlyName}");
            return (true, $"Miracast listening as {settings.FriendlyName}");
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            Stop();
            string msg = $"Miracast start error (0x{ex.HResult:X8}).";
            StatusChanged?.Invoke(this, msg);
            return (false, msg);
        }
    }

    public void UpdateAudio(bool muted, float volume)
    {
        lock (gate)
        {
            if (mediaPlayer is not null)
            {
                mediaPlayer.IsMuted = muted;
                mediaPlayer.Volume = Math.Clamp(volume, 0f, 1f);
            }
            if (activeConnection is not null)
            {
                try { activeConnection.StreamControl.MuteAudio = muted; } catch { }
            }
        }
    }

    public void UpdateSuggestedQuality(VideoSettingsDto quality)
    {
        suggestedQuality = quality;
        lock (gate)
        {
            if (activeConnection is not null)
            {
                ApplySuggestedQuality(activeConnection, quality);
            }
        }
    }

    public void DisconnectCurrent()
    {
        lock (gate)
        {
            CleanupActivePlaybackLocked();
            if (activeConnection is not null)
            {
                try { activeConnection.Disconnect(MiracastReceiverDisconnectReason.DisconnectedByUser); } catch { }
                try { activeConnection.Dispose(); } catch { }
                activeConnection = null;
            }
        }
    }

    public void Stop()
    {
        DisconnectCurrent();
        lock (gate)
        {
            if (session is not null)
            {
                try { session.Dispose(); } catch { }
                session = null;
            }
            receiver = null;
            isListening = false;
        }
    }

    public EngineStatsDto SnapshotStats()
    {
        double elapsed = Math.Max(0.1, statsClock.Elapsed.TotalSeconds);
        long frames = Interlocked.Read(ref framesPresented);
        return new EngineStatsDto(
            negotiatedWidth, negotiatedHeight, 3 /* BGRA / Miracast */, true, mediaPlayer is { IsMuted: false },
            frames / elapsed, frames / elapsed, negotiatedBitrateKbps, 0, 120,
            (ulong)frames, (ulong)frames, 0, 0);
    }

    private async Task HandleConnectionCreatedAsync(
        MiracastReceiverConnectionCreatedEventArgs args,
        bool requireApproval,
        bool askEveryTime,
        TrustStore trustStore)
    {
        using var deferral = args.GetDeferral();
        var conn = args.Connection;
        string deviceId = conn.Transmitter.MacAddress;
        string deviceName = string.IsNullOrWhiteSpace(conn.Transmitter.Name) ? "Android Device" : conn.Transmitter.Name;
        string pin = args.Pin ?? string.Empty;

        // Always show authorization and any Windows-issued PIN, including on reconnect.
        bool allow = false;

        if (!allow && ConnectionRequested is not null)
        {
            var prompt = new MiracastConnectionPrompt(deviceId, deviceName, pin, new TaskCompletionSource<(bool, bool)>());
            ConnectionRequested.Invoke(this, prompt);
            var completed = await Task.WhenAny(prompt.Decision.Task, Task.Delay(TimeSpan.FromSeconds(30)));
            if (completed == prompt.Decision.Task)
            {
                var (userAllow, remember) = await prompt.Decision.Task;
                allow = userAllow;
                if (allow && remember)
                {
                    trustStore.TrustDevice(deviceId, string.Empty, deviceName, ReceiverMode.Miracast);
                }
            }
        }

        if (!allow)
        {
            conn.Disconnect(MiracastReceiverDisconnectReason.ConnectionNotAccepted);
            return;
        }

        lock (gate)
        {
            CleanupActivePlaybackLocked();
            if (activeConnection != null && activeConnection != conn) activeConnection.Dispose();
            activeConnection = conn;
            if (suggestedQuality is not null)
            {
                ApplySuggestedQuality(conn, suggestedQuality);
            }
        }

        SessionStarted?.Invoke(this, (deviceId, deviceName));
    }

    private void HandleMediaSourceCreated(MiracastReceiverMediaSourceCreatedEventArgs args)
    {
        using var deferral = args.GetDeferral();
        lock (gate)
        {
            if (args.Connection != activeConnection) return;
            CleanupActivePlaybackLocked();
            sharedSurface = new SharedD3DSurface();
            mediaPlayer = new MediaPlayer
            {
                IsVideoFrameServerEnabled = true,
                AutoPlay = true,
                RealTimePlayback = true,
                Source = args.MediaSource
            };
            mediaPlayer.VideoFrameAvailable += OnVideoFrameAvailable;
            Interlocked.Exchange(ref framesPresented, 0);
            statsClock.Restart();

            try
            {
                var negotiated = args.Connection.StreamControl.GetVideoStreamSettings();
                negotiatedWidth = negotiated.Size.Width;
                negotiatedHeight = negotiated.Size.Height;
                negotiatedBitrateKbps = negotiated.Bitrate / 1000;
                StreamNegotiated?.Invoke(this, (negotiatedWidth, negotiatedHeight, negotiatedBitrateKbps));
            }
            catch
            {
            }
        }
    }

    private void OnVideoFrameAvailable(MediaPlayer sender, object args)
    {
        nint handle = 0;
        int w = 0;
        int h = 0;

        lock (gate)
        {
            if (sharedSurface is null || mediaPlayer != sender) return;
            w = (int)sender.PlaybackSession.NaturalVideoWidth;
            h = (int)sender.PlaybackSession.NaturalVideoHeight;
            if (w <= 0 || h <= 0)
            {
                w = negotiatedWidth > 0 ? negotiatedWidth : 1920;
                h = negotiatedHeight > 0 ? negotiatedHeight : 1080;
            }
            if (!sharedSurface.EnsureSize(w, h) || sharedSurface.WinRtSurface is null)
                return;

            sender.CopyFrameToVideoSurface(sharedSurface.WinRtSurface);
            sharedSurface.FlushContext();
            handle = sharedSurface.SharedHandle;
            negotiatedWidth = w;
            negotiatedHeight = h;
        }

        Interlocked.Increment(ref framesPresented);
        if (handle != 0)
        {
            FrameReady?.Invoke(this, (handle, w, h));
        }
    }

    private void HandleDisconnected(MiracastReceiverDisconnectedEventArgs args)
    {
        string id = args.Connection?.Transmitter?.MacAddress ?? string.Empty;
        lock (gate)
        {
            if (activeConnection == null || args.Connection != activeConnection) return;
            CleanupActivePlaybackLocked();
            activeConnection = null;
        }
        SessionEnded?.Invoke(this, id);
    }

    private void ApplySuggestedQuality(MiracastReceiverConnection conn, VideoSettingsDto quality)
    {
        try
        {
            var settings = conn.StreamControl.GetVideoStreamSettings();
            int w = Math.Min(quality.MaxWidth, 1920);
            int h = Math.Min(quality.MaxHeight, 1080);
            settings.Size = new SizeInt32 { Width = w, Height = h };
            settings.Bitrate = w >= 1920 ? 12_000_000 : 5_000_000;
            conn.StreamControl.SuggestVideoStreamSettings(settings);
        }
        catch
        {
        }
    }

    private void CleanupActivePlaybackLocked()
    {
        if (mediaPlayer is not null)
        {
            mediaPlayer.VideoFrameAvailable -= OnVideoFrameAvailable;
            try { mediaPlayer.Pause(); mediaPlayer.Source = null; mediaPlayer.Dispose(); } catch { }
            mediaPlayer = null;
        }
        sharedSurface?.Dispose();
        sharedSurface = null;
        statsClock.Reset();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
    }
}
