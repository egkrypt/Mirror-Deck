namespace MirrorDeck.Core;

public enum ToolbarPosition
{
    Bottom = 0,
    Top = 1,
    Left = 2,
    Right = 3,
    Floating = 4,
    Hidden = 5
}

public enum CleanFeedChroma
{
    Black = 0,
    ChromaGreen = 1,
    ChromaBlue = 2
}

public sealed record CleanFeedOptions(
    int Width = 1280,
    int Height = 720,
    CleanFeedChroma Chroma = CleanFeedChroma.Black)
{
    public static readonly (int Width, int Height, string Label)[] Resolutions =
    [
        (1280, 720, "1280×720 (720p)"),
        (1920, 1080, "1920×1080 (1080p)"),
        (2560, 1440, "2560×1440 (1440p)"),
        (3840, 2160, "3840×2160 (4K)")
    ];

    public static string WindowTitle(string? deviceName) =>
        string.IsNullOrWhiteSpace(deviceName)
            ? "Mirror Deck Clean Feed"
            : $"Mirror Deck Clean Feed · {deviceName.Trim()}";

    public static uint ToRgb(CleanFeedChroma chroma) => chroma switch
    {
        CleanFeedChroma.ChromaGreen => 0x00FF00u,
        CleanFeedChroma.ChromaBlue => 0x0000FFu,
        _ => 0x000000u
    };

    public uint ChromaRgb => ToRgb(Chroma);

    public static (int Width, int Height) NormalizeResolution(int width, int height)
    {
        foreach (var preset in Resolutions)
            if (preset.Width == width && preset.Height == height)
                return (preset.Width, preset.Height);
        return (Math.Clamp(width, 640, 3840), Math.Clamp(height, 480, 2160));
    }

    public static CleanFeedOptions FromSettings(AppSettings settings)
    {
        var (w, h) = NormalizeResolution(settings.CleanFeedWidth, settings.CleanFeedHeight);
        var chroma = Enum.IsDefined(settings.CleanFeedChroma) ? settings.CleanFeedChroma : CleanFeedChroma.Black;
        return new CleanFeedOptions(w, h, chroma);
    }
}
