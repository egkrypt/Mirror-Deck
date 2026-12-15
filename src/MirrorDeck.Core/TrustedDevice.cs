namespace MirrorDeck.Core;

public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized, bool Fullscreen = false);

public sealed class TrustedDevice
{
    public string DeviceId { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
    public bool Renamed { get; set; }
    public string Name { get; set; } = "Unknown Device";
    public ReceiverMode Mode { get; set; } = ReceiverMode.AirPlay;
    public bool Blocked { get; set; }
    public DateTimeOffset FirstSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public WindowPlacement? Placement { get; set; }
}
