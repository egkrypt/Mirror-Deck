using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Diagnostics;

namespace MirrorDeck.Desktop;

public sealed partial class Shell : Window
{
    private readonly ShellModel model;
    private readonly Grid root = new();
    private string page = "Devices";
    private bool started;
    private bool? smart;
    private TextBlock message = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly ScrollViewer scroller = new();
    private AppSettings Settings => model.Settings;
    private IPlatform Platform => model.Platform;

    public Shell(ShellModel vm, bool smoke, bool minimized)
    {
        model = vm;
        Title = T("App");
        smart = smoke || !Platform.Available ? false : null;
        Width = 1080; Height = 780; MinWidth = 840; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Platform.CustomTitleBar) WindowDecorations = WindowDecorations.BorderOnly;
        if (Settings.ShellPlacement is { } pos && Screens.All.Any(screen =>
            screen.WorkingArea.Contains(new PixelPoint((int)pos.Left + 80, (int)pos.Top + 16))))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Math.Clamp(pos.Width, MinWidth, 4096);
            Height = Math.Clamp(pos.Height, MinHeight, 2160);
            Position = new((int)pos.Left, (int)pos.Top);
            if (pos.Maximized) WindowState = WindowState.Maximized;
        }
        Content = root;
        Refresh();
        Opened += async (_, _) =>
        {
            if (started) return;
            started = true;
            if (smoke)
            {
                await Smoke();
                return;
            }
            if (minimized && Platform.Available) { await Receive(ReceiverAction.Minimized); Close(); return; }
            await Probe();
        };
        Closing += (_, _) =>
        {
            lifetime.Cancel();
            if (smoke || model.InReceiver) return;
            var last = Settings.ShellPlacement;
            if (WindowState == WindowState.Normal) Settings.ShellPlacement = new(Position.X, Position.Y, Width, Height, false);
            else if (WindowState == WindowState.Maximized)
                Settings.ShellPlacement = (last ?? new WindowPlacement(Position.X, Position.Y, 1080, 780, true)) with { Maximized = true };
            TrySave();
        };
    }

    private async Task Smoke()
    {
        foreach (var name in new[] { "Devices", "Settings", "History" })
        {
            Go(name);
            await Task.Delay(180);
            var output = Environment.GetEnvironmentVariable("MIRRORDECK_UI_TEST_OUTPUT");
            if (output == null) continue;
            using var image = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            image.Render(this);
            image.Save(Path.Combine(output, name + ".png"), new PngBitmapEncoderOptions());
        }
        Close();
    }

    private async Task Probe()
    {
        try { smart = await Platform.SmartViewAsync().WaitAsync(TimeSpan.FromSeconds(10)); }
        catch { smart = false; }
        if (page == "Devices" && !lifetime.IsCancellationRequested && !model.InReceiver && drawer == null) Refresh();
    }

    private async Task Receive(ReceiverAction action)
    {
        if (!Platform.Available || model.InReceiver) { Notify("Missing"); return; }
        Hide();
        bool failed = false;
        try { await model.Receive(action); }
        catch { failed = true; }
        if (lifetime.IsCancellationRequested) return;
        Refresh();
        Show(); Activate();
        if (failed) Notify("AirPlayError");
    }

    private bool TrySave()
    {
        try { model.Save(); return true; }
        catch { Notify("Failed"); return false; }
    }

    private void Notify(string key)
    {
        message.Text = T(key);
        message.IsVisible = true;
    }

    private void Go(string target)
    {
        page = target;
        scroller.Offset = default;
        Refresh();
    }

    private void Refresh()
    {
        Application.Current!.RequestedThemeVariant = Settings.Theme switch
        {
            ThemePreference.Dark => ThemeVariant.Dark, ThemePreference.Light => ThemeVariant.Light, _ => ThemeVariant.Default
        };
        root.Children.Clear();
        drawer = null;
        Background = Bg;
        root.RowDefinitions = new(Platform.CustomTitleBar ? "44,*" : "0,*");
        if (Platform.CustomTitleBar) root.Children.Add(TitleBar());
        var side = new DockPanel { Background = Surface, LastChildFill = true, Margin = new(0, 0, 1, 0) };
        var perf = PerformanceFlyout();
        DockPanel.SetDock(perf, Dock.Bottom);
        side.Children.Add(perf);
        var nav = Stack();
        nav.Margin = new(12, 20);
        foreach (var key in new[] { "Devices", "History", "Settings" })
        {
            var entry = ActionButton(T(key), () => Go(key));
            entry.Content = Row(Icon(key), Label(T(key), Body, key == page));
            entry.Background = key == page ? Selected : Brushes.Transparent;
            entry.BorderThickness = new(0);
            entry.HorizontalAlignment = HorizontalAlignment.Stretch;
            entry.HorizontalContentAlignment = HorizontalAlignment.Left;
            entry.MinHeight = 44;
            nav.Children.Add(entry);
        }
        side.Children.Add(nav);
        message = Label("", Body, false, Purple);
        message.IsVisible = false;
        var content = Stack(Label(T(page), TitleSize, true), message, page switch
        {
            "History" => HistoryPanel(),
            "Settings" => SettingsPanel(),
            _ => DevicesPanel()
        });
        content.Margin = new(24);
        content.Spacing = 16;
        scroller.Content = content;
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var old = scroller.Parent as Grid;
        old?.Children.Remove(scroller);
        var layout = Split(side, scroller, "208,*");
        Grid.SetRow(layout, 1);
        root.Children.Add(layout);
    }

    private Control TitleBar()
    {
        var logo = Icon("App");
        var title = Row(logo, Label(T("App"), Body, true));
        title.Margin = new(16, 0);
        var drag = new Border { Child = title, Background = Brushes.Transparent };
        void Maximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        drag.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) Maximize(); else BeginMoveDrag(e);
        };
        Button CaptionButton(string icon, string name, Action command) =>
            Named(ActionButton(icon, command), T(name));
        return Split(drag, Row(CaptionButton("−", "Minimize", () => WindowState = WindowState.Minimized),
            CaptionButton("□", "Maximize", Maximize), CaptionButton("×", "Close", Close)));
    }

    private Border? drawer;
    private Control? returnFocus;
    private void Details(string title, Control body)
    {
        if (drawer == null) returnFocus = FocusManager?.GetFocusedElement() as Control;
        CloseDetails();
        var close = ActionButton(T("Close"), CloseDetails);
        var panel = new Border
        {
            Width = Math.Min(440, Bounds.Width - 24), HorizontalAlignment = HorizontalAlignment.Right,
            Background = Surface, Padding = new(24),
            Child = new ScrollViewer { Content = Stack(Split(Label(title, Heading, true), close), body) }
        };
        drawer = new Border { Background = new SolidColorBrush(Colors.Black, .5), Child = panel };
        Grid.SetRowSpan(drawer, 2);
        foreach (var item in root.Children) item.IsEnabled = false;
        root.Children.Add(drawer);
        close.Focus();
    }

    private void CloseDetails()
    {
        if (drawer == null) return;
        root.Children.Remove(drawer);
        drawer = null;
        foreach (var item in root.Children) item.IsEnabled = true;
        returnFocus?.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && drawer != null) { CloseDetails(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void Link(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Notify("Failed"); }
    }
}
