namespace MirrorDeck.Core;

public sealed record TileRect(double X, double Y, double Width, double Height, bool IsFocus = false);

public static class GridLayoutMath
{
    public static IReadOnlyList<TileRect> ComputeTiles(
        string? preset,
        int count,
        double areaX,
        double areaY,
        double areaWidth,
        double areaHeight,
        double gap = 8)
    {
        if (count <= 0 || areaWidth <= 0 || areaHeight <= 0)
            return [];

        double safeGap = Math.Max(0, gap);
        string key = string.IsNullOrWhiteSpace(preset) ? "auto" : preset.Trim();

        if (count == 1)
            return [new TileRect(areaX, areaY, Math.Max(1, areaWidth), Math.Max(1, areaHeight), IsFocus: key == "focusStrip")];

        if (key == "focusStrip")
            return ComputeFocusStrip(count, areaX, areaY, areaWidth, areaHeight, safeGap);

        int cols;
        int rows;
        switch (key)
        {
            case "1x2":
                cols = 2;
                rows = (int)Math.Ceiling(count / 2.0);
                break;
            case "2x2":
                cols = count <= 4 ? 2 : (int)Math.Ceiling(Math.Sqrt(count));
                rows = (int)Math.Ceiling(count / (double)cols);
                break;
            default: // "auto"
                if (count == 2)
                {
                    cols = 2;
                    rows = 1;
                }
                else if (count <= 4)
                {
                    cols = 2;
                    rows = 2;
                }
                else
                {
                    cols = (int)Math.Ceiling(Math.Sqrt(count));
                    rows = (int)Math.Ceiling(count / (double)cols);
                }
                break;
        }

        double usableW = Math.Max(cols, areaWidth - safeGap * (cols - 1));
        double usableH = Math.Max(rows, areaHeight - safeGap * (rows - 1));
        double cellW = Math.Max(1, usableW / cols);
        double cellH = Math.Max(1, usableH / rows);

        var result = new List<TileRect>(count);
        for (int i = 0; i < count; i++)
        {
            int r = i / cols;
            int c = i % cols;
            double x = areaX + c * (cellW + safeGap);
            double y = areaY + r * (cellH + safeGap);
            result.Add(new TileRect(x, y, cellW, cellH));
        }
        return result;
    }

    private static IReadOnlyList<TileRect> ComputeFocusStrip(
        int count,
        double areaX,
        double areaY,
        double areaWidth,
        double areaHeight,
        double gap)
    {
        double usableW = Math.Max(2, areaWidth - gap);
        double focusW = Math.Max(1, Math.Round(usableW * 0.68));
        double stripW = Math.Max(1, usableW - focusW);

        int stripCount = count - 1;
        double stripUsableH = Math.Max(stripCount, areaHeight - gap * (stripCount - 1));
        double stripH = Math.Max(1, stripUsableH / stripCount);

        var result = new List<TileRect>(count)
        {
            new(areaX, areaY, focusW, Math.Max(1, areaHeight), IsFocus: true)
        };
        double stripX = areaX + focusW + gap;
        for (int i = 0; i < stripCount; i++)
        {
            double y = areaY + i * (stripH + gap);
            result.Add(new TileRect(stripX, y, stripW, stripH, IsFocus: false));
        }
        return result;
    }
}
