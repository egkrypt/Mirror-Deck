using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MirrorDeck.Core;

public sealed record DeviceView(int Rotation = 0, int Fill = 0, int Zoom = 100)
{
    public DeviceView Validated() => new(Rotation is 90 or 180 or 270 ? Rotation : 0,
        Fill is 1 or 2 or 3 ? Fill : 0, Math.Clamp(Zoom, 50, 400));
}

public sealed partial class AppSettings
{
    // Global properties stay at the root so 1.1 can preserve this section via Extra.
    // Keep device values independent so a bad view cannot discard global settings.
    [JsonInclude]
    internal ConcurrentDictionary<string, JsonElement> Devices { get; set; } = new();

    private static string DeviceKey(ReceiverMode mode, string id) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{mode}/{id}")));

    public DeviceView ViewFor(ReceiverMode mode, string id)
    {
        if (!string.IsNullOrWhiteSpace(id) && Devices.TryGetValue(DeviceKey(mode, id), out var value))
        {
            try { return value.Deserialize<DeviceView>()?.Validated() ?? new(); }
            catch (JsonException) { }
        }
        return new();
    }

    public void RememberView(ReceiverMode mode, string id, DeviceView view)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        Devices[DeviceKey(mode, id)] = JsonSerializer.SerializeToElement(view.Validated());
    }

    public void ForgetView(ReceiverMode mode, string id) => Devices.TryRemove(DeviceKey(mode, id), out _);
    public void ClearViews() => Devices.Clear();
}
