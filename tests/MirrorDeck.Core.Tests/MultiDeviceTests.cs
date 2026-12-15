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
        Console.WriteLine("MultiDeviceTests (M2 grid layout) passed.");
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
