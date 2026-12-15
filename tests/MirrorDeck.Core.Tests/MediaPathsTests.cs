using MirrorDeck.Core;

internal static class MediaPathsTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // 1. Sanitization
        Check(MediaPaths.SanitizeFileComponent("Alice's iPhone 16 Pro") == "Alice's iPhone 16 Pro", "Safe name preserved");
        Check(MediaPaths.SanitizeFileComponent("bad:name/with\\chars*?") == "bad_name_with_chars", "Invalid chars scrubbed");
        Check(MediaPaths.SanitizeFileComponent("///...") == "Device", "Empty/dot fallback");
        Check(MediaPaths.SanitizeFileComponent(new string('A', 80)).Length <= 48, "Length capped");

        Check(MediaPaths.SanitizeFileComponent("Left<>:\"/\\|?*Right") == "Left_Right", "Portable separators");
        var prefix = new string('x', 47);
        Check(MediaPaths.SanitizeFileComponent(prefix + "📱") == prefix, "Avoid splitting Unicode surrogate pairs");

        // 2. Custom vs default directories
        var root = Directory.CreateTempSubdirectory("md-media-");
        try
        {
            string fallback = root.FullName;
            string defaultShot = MediaPaths.ResolveScreenshotsDirectory(null, fallback);
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
            string expected = pictures.Length == 0 ? Path.Combine(fallback, "Screenshots") : Path.Combine(pictures, "Mirror Deck");
            Check(defaultShot == expected, "Pictures or application fallback");
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos, Environment.SpecialFolderOption.DoNotVerify);
            Check(MediaPaths.ResolveRecordingsDirectory(null, fallback) ==
                (videos.Length == 0 ? Path.Combine(fallback, "Recordings") : Path.Combine(videos, "Mirror Deck")),
                "Videos or application fallback");

            string customShots = Path.Combine(root.FullName, "MyShots");
            string customRecs = Path.Combine(root.FullName, "MyRecs");
            var ts = new DateTime(2026, 12, 15, 9, 5, 3);

            string p1 = MediaPaths.ScreenshotFile(customShots, fallback, "Galaxy:S25", ts);
            Check(Path.GetDirectoryName(p1) == customShots, "Custom screenshots dir");
            Check(Path.GetFileName(p1) == "Galaxy_S25_2026-12-15_09-05-03.png", "Screenshot filename pattern");

            File.WriteAllText(p1, "x");
            string p2 = MediaPaths.ScreenshotFile(customShots, fallback, "Galaxy:S25", ts);
            Check(Path.GetFileName(p2) == "Galaxy_S25_2026-12-15_09-05-03-1.png", "Collision suffix");

            string r1 = MediaPaths.RecordingFile(customRecs, fallback, "iPad Pro", ts);
            Check(Path.GetDirectoryName(r1) == customRecs, "Custom recordings dir");
            Check(Path.GetFileName(r1) == "iPad Pro_2026-12-15_09-05-03.mp4", "Recording filename pattern");

            // 3. SettingsStore round-trip
            var store = new SettingsStore(root.FullName);
            var s = store.Load();
            s.ScreenshotsFolder = customShots;
            s.RecordingsFolder = customRecs;
            s.CopyScreenshotsToClipboard = true;
            store.Save(s);
            var reloaded = store.Load();
            Check(reloaded.ScreenshotsFolder == customShots && reloaded.RecordingsFolder == customRecs && reloaded.CopyScreenshotsToClipboard,
                "Media settings persisted");
        }
        finally { root.Delete(true); }

        Console.WriteLine("MediaPaths sanitization, naming, collision and settings checks passed.");
    }
}
