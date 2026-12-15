using MirrorDeck.Core;

static class ViewerToolsTests
{
    public static void Run()
    {
        // CleanFeedOptions defaults, titles, chroma RGB mapping, and resolution normalization
        var defaults = new CleanFeedOptions();
        Check(defaults.Width == 1280 && defaults.Height == 720 && defaults.Chroma == CleanFeedChroma.Black);
        Check(defaults.ChromaRgb == 0x000000u);
        Check(CleanFeedOptions.ToRgb(CleanFeedChroma.ChromaGreen) == 0x00FF00u);
        Check(CleanFeedOptions.ToRgb(CleanFeedChroma.ChromaBlue) == 0x0000FFu);
        Check(CleanFeedOptions.WindowTitle("iPhone 16 Pro") == "Mirror Deck Clean Feed · iPhone 16 Pro");
        Check(CleanFeedOptions.WindowTitle("   ") == "Mirror Deck Clean Feed");
        Check(CleanFeedOptions.NormalizeResolution(1920, 1080) == (1920, 1080));
        Check(CleanFeedOptions.NormalizeResolution(100, 100) == (640, 480));
        Check(CleanFeedOptions.NormalizeResolution(9999, 9999) == (3840, 2160));

        // SettingsStore round-trip and bounds clamping for Clean Feed settings
        var dir = Directory.CreateTempSubdirectory("md-cleanfeed-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var saved = new AppSettings
            {
                CleanFeedWidth = 1920,
                CleanFeedHeight = 1080,
                CleanFeedChroma = CleanFeedChroma.ChromaGreen
            };
            store.Save(saved);
            var reloaded = store.Load();
            Check(reloaded.CleanFeedWidth == 1920 && reloaded.CleanFeedHeight == 1080 && reloaded.CleanFeedChroma == CleanFeedChroma.ChromaGreen);

            File.WriteAllText(store.SettingsPath, """{"CleanFeedWidth":120,"CleanFeedHeight":9999,"CleanFeedChroma":99}""");
            var sanitized = store.Load();
            Check(sanitized.CleanFeedWidth == 640 && sanitized.CleanFeedHeight == 2160 && sanitized.CleanFeedChroma == CleanFeedChroma.Black);

            // Android Clean Feed CastRequest uses Clean Feed title and size; VR Headset keeps VR Deck title
            var android = new AndroidTarget("SER123", "Pixel 9", "device", false);
            var androidClean = CastRequest.From(saved, android, headset: false) with { Streaming = true };
            var androidArgs = androidClean.Arguments();
            Check(androidArgs.Contains("--window-title=Mirror Deck Clean Feed · Pixel 9"));
            Check(androidArgs.Contains("--window-borderless"));
            Check(androidArgs.Contains("--window-width=1920"));
            Check(androidArgs.Contains("--window-height=1080"));

            var vrStream = CastRequest.From(saved, android, headset: true) with { Streaming = true };
            var vrArgs = vrStream.Arguments();
            Check(vrArgs.Contains("--window-title=VR Deck – Cast"));
        }
        finally { dir.Delete(true); }

        Console.WriteLine("ViewerTools & Clean Feed settings tests passed.");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("ViewerTools test assertion failed");
    }
}
