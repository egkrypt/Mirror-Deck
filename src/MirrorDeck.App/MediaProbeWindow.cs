using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace MirrorDeck.App;

internal sealed partial class MediaProbeWindow : Window
{
    private readonly SurfaceHost surface = new();
    private readonly TextBlock status = new() { Margin = new Thickness(12) };
    private readonly CancellationTokenSource stop = new();
    private Task<string>? playback;
    private bool closing;
    private bool closed;

    public MediaProbeWindow(string path)
    {
        Title = $"MirrorDeck playback test · {System.IO.Path.GetFileName(path)}";
        ResizeMode = ResizeMode.CanResizeWithGrip;
        Width = 960;
        Height = 600;
        MinWidth = 320;
        MinHeight = 240;
        var layout = new DockPanel();
        DockPanel.SetDock(status, Dock.Bottom);
        layout.Children.Add(status);
        layout.Children.Add(surface);
        Content = layout;

        ContentRendered += async (_, _) =>
        {
            if (playback is not null)
                return;

            status.Text = "Opening local media…";
            playback = EnginePlayback.PlayAsync(surface.Handle, path, stop.Token);
            status.Text = await playback;
            Completed?.Invoke(this, status.Text);
        };
        Closing += async (_, e) =>
        {
            if (playback is not { IsCompleted: false })
                return;

            e.Cancel = true;
            if (closing)
                return;

            closing = true;
            await stop.CancelAsync();
            await playback;
            if (!closed)
                Close();
        };
        Closed += (_, _) =>
        {
            closed = true;
            stop.Dispose();
        };
    }

    internal event EventHandler<string>? Completed;

    private sealed partial class SurfaceHost : HwndHost
    {
        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            const int ChildVisible = 0x50000000;
            var child = CreateWindowEx(0, "STATIC", null, ChildVisible, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
            if (child == 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());

            return new HandleRef(this, child);
        }

        protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowEx(int extendedStyle, string className, string? name, int style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
}
