using MirrorDeck.Core;

internal static class MultiDeviceTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        TestGridLayoutMath();
        TestPerSessionOptionsAndRecording();
        Console.WriteLine("MultiDeviceTests (M2 grid layout & M3 per-session options) passed.");
    }

    private static void TestPerSessionOptionsAndRecording()
    {
        var globalSettings = new AppSettings();
        globalSettings.ApplyPreset(QualityPreset.Balanced);
        var phoneA = new AndroidTarget("SER-A", "Pixel 8", "device", false);
        var phoneB = new AndroidTarget("SER-B", "Galaxy S24", "device", false);

        var reqA = CastRequest.FromPreset(globalSettings, QualityPreset.Performance, phoneA, false) with { Rotation = 90 };
        var reqB = CastRequest.FromPreset(globalSettings, QualityPreset.Quality, phoneB, false) with { Rotation = 0 };
        Check(globalSettings.Preset == QualityPreset.Balanced && globalSettings.VideoMbps == 12,
            "FromPreset mutated global settings");
        Check(reqA.Mbps == 6 && reqA.Fps == 30 && reqA.MaxSize == 1280, "Performance preset mismatch");
        Check(reqB.Mbps == 24 && reqB.Fps == 60 && reqB.MaxSize == 2560 && reqB.Codec == "h265", "Quality preset mismatch");

        var argsA = reqA.Arguments();
        var argsB = reqB.Arguments();
        Check(argsA.Contains("--display-orientation=90"), "Expected orientation flag for rotated session");
        Check(!argsB.Any(a => a.StartsWith("--display-orientation", StringComparison.Ordinal)), "Zero rotation should not emit orientation flag");

        bool threwInvalidRot = false;
        try { _ = (reqA with { Rotation = 45 }).Arguments(); }
        catch (ArgumentOutOfRangeException) { threwInvalidRot = true; }
        Check(threwInvalidRot, "Invalid rotation should fail validation");

        var dir = Directory.CreateTempSubdirectory("md-m3-rec-");
        try
        {
            string recA = MediaPaths.RecordingFile(dir.FullName, dir.FullName, phoneA.Model);
            string recB = MediaPaths.RecordingFile(dir.FullName, dir.FullName, phoneB.Model);
            Check(recA != recB && recA.Contains("Pixel") && recB.Contains("Galaxy") && recA.EndsWith(".mp4"),
                "Per-session recording filenames collided or were malformed");

            var mgr = new SessionManager();
            using var sA = mgr.TryStart<object>("SER-A", SessionKind.Android, phoneA.Model,
                new SessionOptions(Quality: QualityPreset.Performance, RecordingPath: recA), record: true)!;
            using var sB = mgr.TryStart<object>("SER-B", SessionKind.Android, phoneB.Model,
                new SessionOptions(Quality: QualityPreset.Quality, Muted: false, Rotation: 180), record: false)!;

            sA.UpdateOptions(o => o with { Muted = true, Rotation = 90 });
            sA.RecordingChanged(true);

            var infoA = mgr.Get(sA.RunId)!;
            var infoB = mgr.Get(sB.RunId)!;
            Check(infoA.Options.Muted && infoA.Options.Rotation == 90 && infoA.Options.Quality == QualityPreset.Performance && infoA.Recording == RecordingState.Active,
                "Session A per-session update failed");
            Check(!infoB.Options.Muted && infoB.Options.Rotation == 180 && infoB.Options.Quality == QualityPreset.Quality && infoB.Recording == RecordingState.Off,
                "Session A leaked into Session B");
        }
        finally { dir.Delete(true); }
    }

    private static void TestGridLayoutMath()
    {
        Check(GridLayoutMath.ComputeTiles("auto", 0, 0, 0, 1000, 600).Count == 0, "Empty count should yield zero tiles");
        Check(GridLayoutMath.ComputeTiles("auto", 2, 0, 0, 0, 600).Count == 0, "Zero area should yield zero tiles");

        foreach (var preset in new[] { "auto", "1x2", "2x2", "focusStrip" })
        {
            foreach (int count in new[] { 1, 2, 3, 4, 5 })
            {
                var tiles = GridLayoutMath.ComputeTiles(preset, count, 10, 20, 1000, 700, 8);
                Check(tiles.Count == count, $"{preset}/{count}: tile count mismatch ({tiles.Count})");

                for (int i = 0; i < tiles.Count; i++)
                {
                    var t = tiles[i];
                    Check(t.Width >= 1 && t.Height >= 1, $"{preset}/{count}: degenerate tile {i}");
                    Check(t.X >= 10 && t.Y >= 20, $"{preset}/{count}: tile {i} outside top/left bounds");
                    Check(t.X + t.Width <= 1010.5 && t.Y + t.Height <= 720.5, $"{preset}/{count}: tile {i} outside bottom/right bounds");

                    for (int j = i + 1; j < tiles.Count; j++)
                    {
                        var o = tiles[j];
                        bool overlaps = t.X < o.X + o.Width - 0.1 && t.X + t.Width > o.X + 0.1 &&
                                        t.Y < o.Y + o.Height - 0.1 && t.Y + t.Height > o.Y + 0.1;
                        Check(!overlaps, $"{preset}/{count}: tiles {i} and {j} overlap");
                    }
                }
            }
        }

        var focus = GridLayoutMath.ComputeTiles("focusStrip", 3, 0, 0, 1000, 600, 10);
        Check(focus[0].IsFocus && !focus[1].IsFocus && !focus[2].IsFocus, "focusStrip flags mismatch");
        Check(focus[0].Width > focus[1].Width * 1.5, "focusStrip primary pane should be wider than strip");

        var twoAuto = GridLayoutMath.ComputeTiles("auto", 2, 0, 0, 1000, 600, 10);
        Check(Math.Abs(twoAuto[0].Y - twoAuto[1].Y) < 0.01 && twoAuto[1].X > twoAuto[0].X, "auto(2) should sit side by side");
    }
}
