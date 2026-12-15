using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using MirrorDeck.Core;
using MirrorDeck.Engine;
using MirrorDeck.Interop;

using var installationLock = new Mutex(false, @"Local\MirrorDeck.KryptTechnologies.Running");

if (args is ["--playback-pipe", var legacyPipe] &&
    legacyPipe.StartsWith(PlaybackProtocol.PipePrefix, StringComparison.Ordinal) &&
    Guid.TryParseExact(legacyPipe.AsSpan(PlaybackProtocol.PipePrefix.Length), "N", out _))
{
    return await RunLegacyPlaybackAsync(legacyPipe);
}

if (args is ["--engine-pipe", var enginePipe] &&
    enginePipe.StartsWith(EngineProtocol.PipePrefix, StringComparison.Ordinal) &&
    Guid.TryParseExact(enginePipe.AsSpan(EngineProtocol.PipePrefix.Length), "N", out _))
{
    return await EngineDaemon.RunAsync(enginePipe);
}

return 2;

static async Task<int> RunLegacyPlaybackAsync(string pipeName)
{
    using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    try
    {
        await pipe.ConnectAsync(startup.Token);
        var request = await PlaybackProtocol.ReadAsync<PlaybackRequest>(pipe, startup.Token);
        if (request.Version != PlaybackProtocol.Version || request.Window == 0 ||
            string.IsNullOrEmpty(request.Path) || !Path.IsPathFullyQualified(request.Path))
        {
            await PlaybackProtocol.WriteAsync(pipe, new PlaybackResult(1, "Invalid local playback request."), startup.Token);
            return 1;
        }

        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var monitor = new CancellationTokenSource();
        var stopReceived = WatchStopAsync(pipe, stop, monitor.Token);
        var result = await Task.Run(() => NativePlayback.Play(request, stop));
        await monitor.CancelAsync();
        await stopReceived;
        await PlaybackProtocol.WriteAsync(pipe, result, CancellationToken.None);
        return result.ExitCode;
    }
    catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException or JsonException)
    {
        return 2;
    }
}

static async Task WatchStopAsync(Stream pipe, EventWaitHandle stop, CancellationToken token)
{
    var command = new byte[1];
    try
    {
        await pipe.ReadExactlyAsync(command, token);
        stop.Set();
    }
    catch (IOException)
    {
        stop.Set();
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
    }
}

public static class EngineDaemon
{
    private static NamedPipeClientStream? activePipe;
    private static readonly SemaphoreSlim WriteLock = new(1, 1);
    private static volatile bool sessionActive;
    private static EventWaitHandle? fileStop;
    private static Task? fileTask;

    public static async Task<int> RunAsync(string pipeName)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await pipe.ConnectAsync(connectTimeout.Token);
            activePipe = pipe;

            using var loopCts = new CancellationTokenSource();
            var statsTask = PushStatsLoopAsync(loopCts.Token);

            await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ready", Message: "Engine connected."));

            while (!loopCts.IsCancellationRequested)
            {
                var cmd = await EngineProtocol.ReadAsync<EngineCommand>(pipe, loopCts.Token);
                if (cmd is null)
                    break;
                if (cmd.Version != EngineProtocol.Version)
                {
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Error", cmd.RequestId, false, 1, "Unsupported IPC version."));
                    continue;
                }

                if (cmd.Type == "Shutdown")
                {
                    fileStop?.Set();
                    break;
                }

                await HandleCommandAsync(cmd);
            }

            fileStop?.Set();
            if (fileTask is not null)
            {
                try { await fileTask.WaitAsync(TimeSpan.FromSeconds(3)); }
                catch { }
            }
            fileStop?.Dispose();
            fileStop = null;
            fileTask = null;

            await loopCts.CancelAsync();
            try { await statsTask; } catch { }
            SafeShutdownNative();
            return 0;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or InvalidDataException)
        {
            SafeShutdownNative();
            return 2;
        }
        finally
        {
            activePipe = null;
        }
    }

    private static async Task HandleCommandAsync(EngineCommand cmd)
    {
        try
        {
            switch (cmd.Type)
            {
                case "Init":
                {
                    int rc = NativeInit(cmd.DeviceName ?? Environment.MachineName, cmd.DataDir ?? string.Empty);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc,
                        rc == 0 ? "Initialized" : $"md_init failed ({rc})."));
                    break;
                }

                case "SetDeviceName":
                {
                    int rc = NativeMethods.SetDeviceName(cmd.DeviceName ?? Environment.MachineName);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "AttachSurface":
                {
                    int rc = NativeMethods.AttachSurface((nint)cmd.WindowHandle);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "DetachSurface":
                {
                    NativeMethods.DetachSurface();
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, true, 0));
                    break;
                }

                case "AttachCleanFeed":
                {
                    int rc = NativeMethods.AttachCleanFeed((nint)cmd.WindowHandle, cmd.BackgroundRgb);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "DetachCleanFeed":
                {
                    NativeMethods.DetachCleanFeed();
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, true, 0));
                    break;
                }

                case "UpdateVideoSettings":
                {
                    if (cmd.Video is null) break;
                    int rc = NativeSetVideoSettings(cmd.Video);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "UpdateAudioSettings":
                {
                    if (cmd.Audio is null) break;
                    int rc = NativeSetAudioSettings(cmd.Audio);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "SetTrustedKeys":
                {
                    int rc = ApplyTrustedKeys(cmd.TrustedKeys ?? []);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "StartAirPlay":
                {
                    if (cmd.AirPlay is null) break;
                    if (!cmd.AirPlay.LoopbackOnly && (!NetworkDiagnostics.CanReceive() ||
                        string.IsNullOrWhiteSpace(cmd.AirPlay.BindIpv4) || cmd.AirPlay.BindIpv4 == "0.0.0.0" ||
                        cmd.AirPlay.PinMode == AirPlayPinMode.Off))
                    {
                        NativeMethods.AirPlayStop();
                        await EmitAsync(new EngineEvent(EngineProtocol.Version, "AirPlayStatus", cmd.RequestId,
                            false, -1, "Select a private network and enable a PIN.", Active: false));
                        break;
                    }
                    int rc = NativeAirPlayStart(cmd.AirPlay, out ushort port);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "AirPlayStatus", cmd.RequestId,
                        rc == 0, rc, rc == 0 ? $"Listening on port {port}" : $"AirPlay start failed ({rc}).",
                        Active: rc == 0, Port: port));
                    break;
                }

                case "StopAirPlay":
                {
                    int rc = NativeMethods.AirPlayStop();
                    sessionActive = false;
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "AirPlayStatus", cmd.RequestId,
                        rc == 0, rc, "Stopped", Active: false, Port: 0));
                    break;
                }

                case "RespondConnection":
                {
                    int rc = NativeMethods.RespondConnection(cmd.DeviceId ?? string.Empty, cmd.Allow ? 1 : 0, cmd.Remember ? 1 : 0);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "DisconnectClient":
                {
                    int rc = NativeMethods.AirPlayDisconnectClient();
                    sessionActive = false;
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, rc == 0, rc));
                    break;
                }

                case "SubmitExternalTexture":
                {
                    int rc = NativeMethods.SubmitExternalTexture((nint)cmd.SharedTextureHandle, cmd.Width, cmd.Height);
                    if (rc != 0)
                        await EmitAsync(new EngineEvent(EngineProtocol.Version, "Error", cmd.RequestId, false, rc, "Failed to present shared texture."));
                    break;
                }

                case "Record":
                {
                    var path = cmd.FilePath ?? "";
                    int rc = NativeMethods.Record(path);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Recording", cmd.RequestId, rc == 0, rc,
                        Active: rc == 0 && path.Length > 0));
                    break;
                }

                case "TakeScreenshot":
                {
                    int rc = NativeMethods.Screenshot(cmd.FilePath ?? string.Empty);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "ScreenshotSaved", cmd.RequestId,
                        rc == 0, rc, rc == 0 ? cmd.FilePath : "Screenshot failed."));
                    break;
                }

                case "ListAudioDevices":
                {
                    var list = QueryAudioDevices();
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "AudioDevices", cmd.RequestId,
                        true, 0, AudioDevices: list));
                    break;
                }

                case "RequestStats":
                {
                    int rc = NativeGetStats(out var statsDto);
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Stats", cmd.RequestId,
                        rc == 0, rc, Stats: statsDto));
                    break;
                }

                case "PlayFile":
                {
                    fileStop?.Set();
                    if (fileTask is not null)
                    {
                        try { await fileTask.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
                    }
                    fileStop?.Dispose();
                    fileStop = new EventWaitHandle(false, EventResetMode.ManualReset);
                    var stopHandle = fileStop;
                    var req = new PlaybackRequest(PlaybackProtocol.Version, cmd.WindowHandle, cmd.FilePath ?? string.Empty);
                    var reqId = cmd.RequestId;
                    var vs = cmd.Video;
                    fileTask = Task.Run(async () =>
                    {
                        sessionActive = true;
                        var res = NativePlayback.Play(req, stopHandle, vs);
                        sessionActive = false;
                        await EmitAsync(new EngineEvent(EngineProtocol.Version, "PlaybackFinished", reqId,
                            res.ExitCode == 0, res.ExitCode, res.Message));
                    });
                    break;
                }

                case "StopPlayback":
                {
                    fileStop?.Set();
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Ack", cmd.RequestId, true, 0));
                    break;
                }
            }
        }
        catch (DllNotFoundException)
        {
            await EmitAsync(new EngineEvent(EngineProtocol.Version, "Error", cmd.RequestId, false, 1,
                "MirrorDeck.Native.dll or one of its dependencies is missing."));
        }
        catch (Exception ex)
        {
            await EmitAsync(new EngineEvent(EngineProtocol.Version, "Error", cmd.RequestId, false, 1, ex.Message));
        }
    }

    private static unsafe int NativeInit(string deviceName, string dataDir)
    {
        var callbacks = new MdCallbacks
        {
            OnConnectionRequest = &OnConnectionRequest,
            OnShowPin = &OnShowPin,
            OnClientRegistered = &OnClientRegistered,
            OnSessionStarted = &OnSessionStarted,
            OnVideoSizeChanged = &OnVideoSizeChanged,
            OnSessionEnded = &OnSessionEnded,
            OnDiscoveryStatus = &OnDiscoveryStatus,
            OnLog = &OnLog,
            Context = 0
        };
        return NativeMethods.Init(deviceName, dataDir, &callbacks);
    }

    private static unsafe int NativeSetVideoSettings(VideoSettingsDto dto)
    {
        var vs = MdVideoSettings.FromDto(dto);
        return NativeMethods.SetVideoSettings(&vs);
    }

    private static unsafe int NativeSetAudioSettings(AudioSettingsDto dto)
    {
        var au = MdAudioSettings.FromDto(dto);
        var result = NativeMethods.SetAudioSettings(&au);
        return result == 0 ? NativeMethods.SetAudioBufferMs(dto.BufferMs) : result;
    }

    private static unsafe int NativeAirPlayStart(AirPlayStartDto dto, out ushort port)
    {
        var cfg = MdAirPlayConfig.FromDto(dto);
        int rc = NativeMethods.AirPlayStart(&cfg);
        port = rc == 0 ? NativeMethods.AirPlayGetPort() : (ushort)0;
        return rc;
    }

    private static unsafe int NativeGetStats(out EngineStatsDto stats)
    {
        MdStats st = default;
        int rc = NativeMethods.GetStats(&st);
        stats = st.ToDto();
        return rc;
    }

    private static unsafe int ApplyTrustedKeys(string[] keys)
    {
        if (keys.Length == 0)
            return NativeMethods.SetTrustedKeys(null, 0);

        nint[] nativeStrings = new nint[keys.Length];
        try
        {
            for (int i = 0; i < keys.Length; i++)
                nativeStrings[i] = Marshal.StringToCoTaskMemUTF8(keys[i]);
            fixed (nint* ptr = nativeStrings)
            {
                return NativeMethods.SetTrustedKeys((byte**)ptr, keys.Length);
            }
        }
        finally
        {
            foreach (nint p in nativeStrings)
            {
                if (p != 0) Marshal.FreeCoTaskMem(p);
            }
        }
    }

    private static unsafe AudioDeviceDto[] QueryAudioDevices()
    {
        const int max = 32;
        var buffer = new MdAudioDeviceInfo[max];
        int count = 0;
        fixed (MdAudioDeviceInfo* ptr = buffer)
        {
            if (NativeMethods.ListAudioDevices(ptr, max, &count) != 0 || count <= 0)
                return [];
        }
        int take = Math.Min(count, max);
        var result = new AudioDeviceDto[take];
        for (int i = 0; i < take; i++)
            result[i] = buffer[i].ToDto();
        return result;
    }

    private static async Task PushStatsLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await Task.Delay(500, token);
            if (!sessionActive) continue;
            try
            {
                if (NativeGetStats(out var st) == 0)
                {
                    await EmitAsync(new EngineEvent(EngineProtocol.Version, "Stats", Stats: st));
                }
            }
            catch
            {
            }
        }
    }

    private static void SafeShutdownNative()
    {
        try { NativeMethods.Shutdown(); } catch { }
    }

    private static Task EmitAsync(EngineEvent ev)
    {
        var pipe = activePipe;
        if (pipe is null || !pipe.IsConnected) return Task.CompletedTask;
        return SendSafeAsync(pipe, ev);
    }

    private static async Task SendSafeAsync(NamedPipeClientStream pipe, EngineEvent ev)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await EngineProtocol.WriteAsync(pipe, ev, WriteLock, cts.Token).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnConnectionRequest(nint ctx, byte* deviceId, byte* model, byte* name, int mode)
    {
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "ConnectionRequest",
            DeviceId: NativeMethods.PtrToUtf8(deviceId),
            Model: NativeMethods.PtrToUtf8(model),
            DeviceName: NativeMethods.PtrToUtf8(name),
            Mode: mode));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnShowPin(nint ctx, byte* pin)
    {
        _ = EmitAsync(new EngineEvent(EngineProtocol.Version, "ShowPin", Pin: NativeMethods.PtrToUtf8(pin)));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnClientRegistered(nint ctx, byte* deviceId, byte* pk, byte* name)
    {
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "ClientRegistered",
            DeviceId: NativeMethods.PtrToUtf8(deviceId),
            PublicKey: NativeMethods.PtrToUtf8(pk),
            DeviceName: NativeMethods.PtrToUtf8(name)));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnSessionStarted(nint ctx, byte* deviceId, byte* name, int mode)
    {
        sessionActive = true;
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "SessionStarted",
            DeviceId: NativeMethods.PtrToUtf8(deviceId),
            DeviceName: NativeMethods.PtrToUtf8(name),
            Mode: mode));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnVideoSizeChanged(nint ctx, int width, int height)
    {
        _ = EmitAsync(new EngineEvent(EngineProtocol.Version, "VideoSizeChanged", Width: width, Height: height));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnSessionEnded(nint ctx, byte* deviceId, int reason)
    {
        sessionActive = false;
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "SessionEnded",
            ExitCode: reason,
            DeviceId: NativeMethods.PtrToUtf8(deviceId)));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnDiscoveryStatus(nint ctx, int backend, int active, ushort port, byte* detail)
    {
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "DiscoveryStatus",
            Backend: backend,
            Active: active != 0,
            Port: port,
            Message: NativeMethods.PtrToUtf8(detail)));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnLog(nint ctx, int level, byte* message)
    {
        _ = EmitAsync(new EngineEvent(
            EngineProtocol.Version, "Log",
            LogLevel: level,
            Message: NativeMethods.PtrToUtf8(message)));
    }
}
