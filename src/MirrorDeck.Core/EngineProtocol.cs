using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MirrorDeck.Core;

public enum QualityPreset
{
    Performance = 0,
    Balanced = 1,
    Quality = 2,
    Ultra = 3,
    Custom = 4
}

public enum ScalingMode
{
    Bilinear = 0,
    Bicubic = 1,
    Lanczos = 2
}

public enum AirPlayPinMode
{
    Off = 0,
    FirstTime = 1,
    EveryTime = 2,
    FixedPassword = 3
}

public enum AirPlayAudioRoute
{
    PcOnly,
    DeviceOnly,
    PcAndDevice
}

public enum ThemePreference
{
    System = 0,
    Dark = 1,
    Light = 2
}

public enum ReceiverMode
{
    LocalFile = 0,
    AirPlay = 1,
    Miracast = 2,
    AndroidUsb = 3,
    AndroidWifi = 4
}

public sealed record VideoSettingsDto(
    int MaxWidth,
    int MaxHeight,
    int MaxFps,
    bool AllowH265,
    bool LowLatency,
    ScalingMode Scaling,
    bool ForceSoftwareDecode,
    int RotationDegrees,
    int FillMode = 0,
    int ZoomPercent = 100);

public sealed record AudioSettingsDto(
    bool Enabled,
    bool Muted,
    float Volume,
    string DeviceId,
    int BufferMs = 220,
    float Balance = 0,
    bool Mono = false);

public sealed record AirPlayStartDto(
    VideoSettingsDto Video,
    AirPlayPinMode PinMode,
    bool AllowAudioOnly,
    bool RequireApproval,
    bool AskEveryTime,
    bool LoopbackOnly,
    bool SuppressDiscovery,
    ushort RaopPort,
    ushort MirrorPort,
    ushort[] UdpPorts,
    string BindIpv4,
    bool PreferWindowsDnsSd,
    bool AllowMirroring = true,
    string? Password = null);

public sealed record EngineStatsDto(
    int Width,
    int Height,
    int Codec,
    bool HardwareDecode,
    bool AudioActive,
    double FpsReceived,
    double FpsDisplayed,
    double BitrateKbps,
    double DecodeTimeMs,
    double EstimatedLatencyMs,
    ulong FramesDecoded,
    ulong FramesPresented,
    ulong FramesDropped,
    ulong BytesReceived);

public sealed record AudioDeviceDto(string Id, string Name, bool IsDefault);

public sealed record EngineCommand(
    int Version,
    string Type,
    string? DeviceName = null,
    string? DataDir = null,
    long WindowHandle = 0,
    string? FilePath = null,
    VideoSettingsDto? Video = null,
    AudioSettingsDto? Audio = null,
    AirPlayStartDto? AirPlay = null,
    string? DeviceId = null,
    bool Allow = false,
    bool Remember = false,
    string[]? TrustedKeys = null,
    long SharedTextureHandle = 0,
    int Width = 0,
    int Height = 0,
    uint BackgroundRgb = 0,
    string? RequestId = null);

public sealed record EngineEvent(
    int Version,
    string Type,
    string? RequestId = null,
    bool Success = true,
    int ExitCode = 0,
    string? Message = null,
    string? DeviceId = null,
    string? Model = null,
    string? DeviceName = null,
    string? PublicKey = null,
    string? Pin = null,
    int Mode = 0,
    int Width = 0,
    int Height = 0,
    int Backend = 0,
    bool Active = false,
    ushort Port = 0,
    int LogLevel = 1,
    EngineStatsDto? Stats = null,
    AudioDeviceDto[]? AudioDevices = null);

public static class EngineProtocol
{
    public const int Version = 1;
    public const string PipePrefix = "MirrorDeck.Engine.";
    private const int MaxPayload = 256 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task WriteAsync<T>(Stream stream, T message, SemaphoreSlim writeLock, CancellationToken cancellationToken)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        if (payload.Length == 0 || payload.Length > MaxPayload)
            throw new InvalidDataException("Engine IPC message size is out of bounds.");

        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);

        await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            writeLock.Release();
        }
    }

    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        var header = new byte[sizeof(int)];
        int read = 0;
        while (read < header.Length)
        {
            int n = await stream.ReadAsync(header.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (n == 0)
                return null; // Clean EOF
            read += n;
        }

        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxPayload)
            throw new InvalidDataException($"Invalid Engine IPC payload length ({length}).");

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload, JsonOptions)
            ?? throw new InvalidDataException("Empty Engine IPC payload.");
    }
}
