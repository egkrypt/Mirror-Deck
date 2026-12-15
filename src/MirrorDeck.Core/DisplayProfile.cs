namespace MirrorDeck.Core;

public sealed record MonitorDescriptor(
    string Id,
    string Label,
    int Left,
    int Top,
    int Width,
    int Height,
    int WorkLeft,
    int WorkTop,
    int WorkWidth,
    int WorkHeight,
    int RefreshHz,
    bool IsPrimary);

public static class DisplayProfile
{
    public static (int Width, int Height, int Fps) ResolveAdvertisedDisplay(
        bool autoMatchMonitor,
        MonitorDescriptor? monitor,
        int configuredWidth,
        int configuredHeight,
        int configuredFps)
    {
        if (autoMatchMonitor && monitor is { Width: > 0, Height: > 0 })
        {
            int w = Math.Clamp(monitor.Width, 640, 3840);
            int h = Math.Clamp(monitor.Height, 480, 2160);
            int fps = Math.Clamp(monitor.RefreshHz > 0 ? monitor.RefreshHz : 60, 30, 60);
            return (w, h, fps);
        }

        return (
            Math.Clamp(configuredWidth, 640, 3840),
            Math.Clamp(configuredHeight, 480, 2160),
            Math.Clamp(configuredFps, 15, 60));
    }

    public static (int Left, int Top) ComputeWindowOrigin(MonitorDescriptor monitor, double windowWidth, double windowHeight)
    {
        int ww = (int)Math.Round(Math.Max(1, windowWidth));
        int wh = (int)Math.Round(Math.Max(1, windowHeight));
        int workW = monitor.WorkWidth > 0 ? monitor.WorkWidth : monitor.Width;
        int workH = monitor.WorkHeight > 0 ? monitor.WorkHeight : monitor.Height;
        int workL = monitor.WorkWidth > 0 ? monitor.WorkLeft : monitor.Left;
        int workT = monitor.WorkHeight > 0 ? monitor.WorkTop : monitor.Top;

        int maxLeft = workL + Math.Max(0, workW - ww);
        int maxTop = workT + Math.Max(0, workH - wh);
        int centeredLeft = workL + (workW - ww) / 2;
        int centeredTop = workT + (workH - wh) / 2;

        return (Math.Clamp(centeredLeft, workL, maxLeft), Math.Clamp(centeredTop, workT, maxTop));
    }
}
