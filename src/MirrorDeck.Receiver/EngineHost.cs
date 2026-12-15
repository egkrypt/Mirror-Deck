using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using MirrorDeck.Core;

namespace MirrorDeck.App;

/// <summary>
/// Manages the long-lived isolated MirrorDeck.Engine.exe process over a CurrentUserOnly named pipe,
/// with bounded timeouts, orderly shutdown, and automatic crash recovery for live receivers.
/// </summary>
internal sealed class EngineHost : IAsyncDisposable
{
    private readonly SemaphoreSlim lifecycleLock = new(1, 1);
    private readonly SemaphoreSlim writeLock = new(1, 1);
    private readonly string dataDir;

    private readonly bool embedded;
    private Task<int>? localWorker;
    private Process? engineProcess;
    private NamedPipeServerStream? pipe;
    private CancellationTokenSource? readerCts;
    private Task? readerTask;
    private bool disposed;
    private bool intentionalStop;

    // State preserved across automatic crash recovery
    private string deviceName = Environment.MachineName;
    private AirPlayStartDto? desiredAirPlayConfig;
    private AudioSettingsDto? desiredAudioSettings;
    private VideoSettingsDto? desiredVideoSettings;
    private string[] trustedKeys = [];
    private nint attachedSurface;
    private int consecutiveCrashCount;

    public event EventHandler<EngineEvent>? EventReceived;
    public event EventHandler<string>? HostStateChanged;

    public bool IsConnected => pipe is { IsConnected: true } && (engineProcess is { HasExited: false } || localWorker is { IsCompleted: false });

    public EngineHost(string dataDir, bool embedded = false)
    {
        this.embedded = embedded;
        this.dataDir = dataDir;
    }

    public async Task<bool> StartAsync(string initialDeviceName, string[] initialTrustedKeys, AudioSettingsDto audioSettings)
    {
        deviceName = initialDeviceName;
        trustedKeys = initialTrustedKeys;
        desiredAudioSettings = audioSettings;
        intentionalStop = false;
        return await SpawnAndInitializeAsync();
    }

    private async Task<bool> SpawnAndInitializeAsync()
    {
        await lifecycleLock.WaitAsync();
        try
        {
            if (disposed) return false;
            await TearDownProcessLockedAsync();

            string pipeName = EngineProtocol.PipePrefix + Guid.NewGuid().ToString("N");
            pipe = new NamedPipeServerStream(
                pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);

            using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            Task exit;
            if (embedded)
            {
                // Keep the command protocol and callback ordering in the desktop process.
                localWorker = Task.Run(() => EngineDaemon.RunAsync(pipeName));
                exit = localWorker;
            }
            else
            {
                engineProcess = new Process { StartInfo = CreateStartInfo(pipeName) };
                if (!MirrorDeck.Platform.Windows.ChildJob.Start(engineProcess)) throw new IOException("Engine could not be started.");
                exit = engineProcess.WaitForExitAsync(connectTimeout.Token);
            }
            var connected = pipe.WaitForConnectionAsync(connectTimeout.Token);
            if (await Task.WhenAny(connected, exit) != connected) throw new IOException("Engine stopped during startup.");
            await connected;

            readerCts = new CancellationTokenSource();
            readerTask = Task.Run(() => ReadLoopAsync(pipe, readerCts.Token));

            await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "Init",
                DeviceName: deviceName, DataDir: dataDir));

            if (trustedKeys.Length > 0)
            {
                await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "SetTrustedKeys",
                    TrustedKeys: trustedKeys));
            }
            if (desiredAudioSettings is not null)
            {
                await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "UpdateAudioSettings",
                    Audio: desiredAudioSettings));
            }
            if (desiredVideoSettings is not null)
            {
                await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "UpdateVideoSettings",
                    Video: desiredVideoSettings));
            }
            if (attachedSurface != 0)
            {
                await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "AttachSurface",
                    WindowHandle: attachedSurface.ToInt64()));
            }
            if (desiredAirPlayConfig is not null && (desiredAirPlayConfig.LoopbackOnly || NetworkDiagnostics.CanReceive()))
            {
                await SendLockedAsync(new EngineCommand(EngineProtocol.Version, "StartAirPlay",
                    AirPlay: desiredAirPlayConfig));
            }

            consecutiveCrashCount = 0;
            HostStateChanged?.Invoke(this, "Connected");
            return true;
        }
        catch (Exception ex)
        {
            HostStateChanged?.Invoke(this, $"Engine startup error: {ex.Message}");
            await TearDownProcessLockedAsync();
            return false;
        }
        finally
        {
            lifecycleLock.Release();
        }
    }

    public async Task SetDeviceNameAsync(string name)
    {
        deviceName = name;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "SetDeviceName", DeviceName: name));
    }

    public async Task StartAirPlayAsync(AirPlayStartDto config)
    {
        if (!config.LoopbackOnly && !NetworkDiagnostics.CanReceive()) { await StopAirPlayAsync(); return; }
        desiredAirPlayConfig = config;
        if (!IsConnected)
            await SpawnAndInitializeAsync();
        else
            await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "StartAirPlay", AirPlay: config));
    }

    public async Task StopAirPlayAsync()
    {
        desiredAirPlayConfig = null;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "StopAirPlay"));
    }

    public async Task AttachSurfaceAsync(nint hwnd)
    {
        attachedSurface = hwnd;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "AttachSurface", WindowHandle: hwnd.ToInt64()));
    }

    public async Task DetachSurfaceAsync()
    {
        attachedSurface = 0;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "DetachSurface"));
    }

    public async Task AttachCleanFeedAsync(nint hwnd, uint bgRgb)
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "AttachCleanFeed",
            WindowHandle: hwnd.ToInt64(), BackgroundRgb: bgRgb));
    }

    public async Task DetachCleanFeedAsync()
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "DetachCleanFeed"));
    }

    public async Task UpdateVideoSettingsAsync(VideoSettingsDto settings)
    {
        desiredVideoSettings = settings;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "UpdateVideoSettings", Video: settings));
    }

    public async Task UpdateAudioSettingsAsync(AudioSettingsDto settings)
    {
        desiredAudioSettings = settings;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "UpdateAudioSettings", Audio: settings));
    }

    public async Task SetTrustedKeysAsync(string[] keys)
    {
        trustedKeys = keys;
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "SetTrustedKeys", TrustedKeys: keys));
    }

    public async Task RespondConnectionAsync(string deviceId, bool allow, bool remember)
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "RespondConnection",
            DeviceId: deviceId, Allow: allow, Remember: remember));
    }

    public async Task DisconnectClientAsync()
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "DisconnectClient"));
    }

    public async Task SubmitExternalTextureAsync(nint sharedHandle, int width, int height)
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "SubmitExternalTexture",
            SharedTextureHandle: sharedHandle.ToInt64(), Width: width, Height: height));
    }

    public Task RecordAsync(string path) =>
        SendSafeAsync(new EngineCommand(EngineProtocol.Version, "Record", FilePath: path));

    public async Task TakeScreenshotAsync(string pngPath)
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "TakeScreenshot", FilePath: pngPath));
    }

    public async Task RequestAudioDevicesAsync()
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "ListAudioDevices"));
    }

    public async Task RequestStatsAsync()
    {
        await SendSafeAsync(new EngineCommand(EngineProtocol.Version, "RequestStats"));
    }

    public int? ProcessId => engineProcess is { HasExited: false } p ? p.Id : null;

    private async Task SendSafeAsync(EngineCommand command)
    {
        var currentPipe = pipe;
        if (currentPipe is null || !currentPipe.IsConnected)
            return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await EngineProtocol.WriteAsync(currentPipe, command, writeLock, cts.Token);
        }
        catch
        {
        }
    }

    private Task SendLockedAsync(EngineCommand command)
    {
        if (pipe is null || !pipe.IsConnected) return Task.CompletedTask;
        return EngineProtocol.WriteAsync(pipe, command, writeLock, CancellationToken.None);
    }

    private async Task ReadLoopAsync(NamedPipeServerStream activePipe, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var ev = await EngineProtocol.ReadAsync<EngineEvent>(activePipe, token);
                if (ev is null)
                    break;
                EventReceived?.Invoke(this, ev);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or InvalidDataException)
        {
        }

        if (intentionalStop || disposed || token.IsCancellationRequested)
            return;

        // Unexpected engine exit — automatically recover (and drop stale HWND)!
        attachedSurface = 0;
        consecutiveCrashCount++;
        int delayMs = Math.Min(3000, 400 * consecutiveCrashCount);
        HostStateChanged?.Invoke(this, $"Reconnecting engine… (attempt {consecutiveCrashCount})");
        EventReceived?.Invoke(this, new EngineEvent(EngineProtocol.Version, "EngineCrashed",
            Message: "The playback engine stopped unexpectedly and is restarting."));

        if (consecutiveCrashCount <= 5)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delayMs);
                    if (!intentionalStop && !disposed)
                    {
                        await SpawnAndInitializeAsync();
                    }
                }
                catch
                {
                }
            });
        }
        else
        {
            HostStateChanged?.Invoke(this, "Engine failed repeatedly. Toggle AirPlay to retry.");
        }
    }

    private async Task TearDownProcessLockedAsync()
    {
        if (readerCts is not null)
        {
            try { await readerCts.CancelAsync(); } catch { }
        }
        if (pipe is { IsConnected: true })
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                await EngineProtocol.WriteAsync(pipe, new EngineCommand(EngineProtocol.Version, "Shutdown"), writeLock, cts.Token);
            }
            catch { }
        }
        if (pipe is not null)
        {
            try { await pipe.DisposeAsync(); } catch { }
            pipe = null;
        }
        if (readerTask is not null)
        {
            try { await readerTask.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
            readerTask = null;
        }
        readerCts?.Dispose();
        readerCts = null;

        if (localWorker != null)
        {
            await localWorker.WaitAsync(TimeSpan.FromSeconds(4));
            localWorker = null;
        }
        if (engineProcess is not null)
        {
            try
            {
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await engineProcess.WaitForExitAsync(grace.Token);
            }
            catch
            {
                try { engineProcess.Kill(entireProcessTree: true); } catch { }
            }
            engineProcess.Dispose();
            engineProcess = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        intentionalStop = true;
        await lifecycleLock.WaitAsync();
        try
        {
            await TearDownProcessLockedAsync();
        }
        finally
        {
            lifecycleLock.Release();
            lifecycleLock.Dispose();
            writeLock.Dispose();
        }
    }

    private static ProcessStartInfo CreateStartInfo(string pipeName)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Engine.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add("--engine-pipe");
        info.ArgumentList.Add(pipeName);

        var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        info.Environment["DOTNET_ROOT"] = dotnetRoot;
        info.Environment[$"DOTNET_ROOT_{RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant()}"] = dotnetRoot;
        return info;
    }
}
