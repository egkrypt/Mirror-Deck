using System.Buffers.Binary;
using System.Text.Json;

namespace MirrorDeck.Core;

public sealed record PlaybackRequest(int Version, long Window, string Path);
public sealed record PlaybackResult(int ExitCode, string Message);

public static class PlaybackProtocol
{
    public const int Version = 1;
    public const string PipePrefix = "MirrorDeck.Playback.";
    public const byte Stop = 1;
    private const int MaxPayload = 256 * 1024;

    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancellationToken)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message);
        if (payload.Length > MaxPayload)
            throw new InvalidDataException("Playback message is too large.");

        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(payload, cancellationToken);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, cancellationToken);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxPayload)
            throw new InvalidDataException("Invalid playback message length.");

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken);
        return JsonSerializer.Deserialize<T>(payload)
            ?? throw new InvalidDataException("An empty playback message was received.");
    }
}
