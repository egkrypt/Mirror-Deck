using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MirrorDeck.Platform.Windows;

// Only attach a window belonging to the viewer process we started. Restore
// its original decorations and parent before asking scrcpy to finalize a file.
public sealed class ViewerSurface : IDisposable
{
    private readonly int processId;
    private readonly nint window;
    private readonly nint parent;
    private readonly int style;
    private bool attached;
    private const int StyleIndex = -16, Child = 0x40000000;
    private const int Remove = unchecked((int)0x80CF0000); // WS_POPUP and WS_OVERLAPPEDWINDOW
    private const uint FrameChanged = 0x20, NoActivate = 0x10, NoZOrder = 4;

    private ViewerSurface(Process process, nint window, nint parent)
    {
        processId = process.Id;
        this.window = window;
        this.parent = parent;
        style = GetWindowLongW(window, StyleIndex);
    }

    public static ViewerSurface? Attach(Process process, nint parent)
    {
        process.Refresh();
        if (process.HasExited || parent == 0) return null;
        nint target = process.MainWindowHandle;
        if (target == 0 || GetWindowThreadProcessId(target, out var pid) == 0 || pid != process.Id) return null;
        var surface = new ViewerSurface(process, target, parent);
        if (surface.style == 0 || (surface.style & Child) != 0 ||
            SetWindowLongW(target, StyleIndex, (surface.style & ~Remove) | Child) == 0) return null;
        SetParent(target, parent);
        if (GetParent(target) != parent)
        {
            SetWindowLongW(target, StyleIndex, surface.style);
            return null;
        }
        surface.attached = true;
        return surface;
    }

    public void Resize(int top, int width, int height)
    {
        if (Valid && width > 0 && height > top)
            SetWindowPos(window, 0, 0, top, width, height - top, FrameChanged | NoActivate | NoZOrder);
    }

    private bool Valid => attached && GetParent(window) == parent &&
        GetWindowThreadProcessId(window, out var pid) != 0 && pid == processId;

    public void Dispose()
    {
        if (Valid)
        {
            SetParent(window, 0);
            SetWindowLongW(window, StyleIndex, style);
            SetWindowPos(window, 0, 0, 0, 0, 0, FrameChanged | NoActivate | NoZOrder | 3);
        }
        attached = false;
    }

    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32")] private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32")] private static extern nint SetParent(nint hwnd, nint parent);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
