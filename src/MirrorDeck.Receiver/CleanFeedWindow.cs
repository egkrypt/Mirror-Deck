using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MirrorDeck.Core;

namespace MirrorDeck.App;

/// <summary>
/// Borderless OBS/stream-ready output window hosting a dedicated swapchain with configurable chroma background and zero chrome.
/// </summary>
internal sealed class CleanFeedWindow : Window
{
    private readonly PlayerWindow.SurfaceHost surface = new();

    public nint SurfaceHandle => surface.Handle;
    public Task<nint> WaitForSurfaceHandleAsync() => surface.HandleReadyTask;

    public CleanFeedWindow(string deviceName, CleanFeedOptions options)
    {
        if (TryFindResource("Brand") is ImageSource brand) Icon = brand;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Cursor = Cursors.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = surface;
        UpdateOptions(deviceName, options);

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control))
            {
                e.Handled = true;
                Close();
            }
        };
        MouseLeftButtonDown += (_, _) =>
        {
            try { DragMove(); }
            catch { }
        };
    }

    public void UpdateOptions(string deviceName, CleanFeedOptions options)
    {
        Title = CleanFeedOptions.WindowTitle(deviceName);
        var (w, h) = CleanFeedOptions.NormalizeResolution(options.Width, options.Height);
        Width = w;
        Height = h;
        uint rgb = options.ChromaRgb;
        Background = new SolidColorBrush(Color.FromRgb(
            (byte)((rgb >> 16) & 0xFF),
            (byte)((rgb >> 8) & 0xFF),
            (byte)(rgb & 0xFF)));
    }
}
