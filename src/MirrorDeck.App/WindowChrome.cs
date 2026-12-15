using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private Button? maximize;
    private static RenderTargetBitmap LoadBrand()
    {
        using var stream = AssetLoader.Open(new Uri("avares://MirrorDeck.App/Assets/Logo.png"));
        using var source = new Bitmap(stream);
        var mark = new RenderTargetBitmap(new PixelSize(96, 96));
        // The original logo sheet also contains a wordmark. Use the same square as the receiver.
        using var canvas = mark.CreateDrawingContext();
        canvas.DrawImage(source, new Rect(400, 160, 640, 640), new Rect(0, 0, 96, 96));
        return mark;
    }
    private const string Square = "M0 0H10V10H0Z M1 1V9H9V1Z";
    private const string RestoreShape = "M2 0H10V8H8V10H0V2H2Z M1 3V9H7V3Z M3 1V2H8V7H9V1Z";

    private void UpdateCaption()
    {
        if (maximize == null) return;
        bool full = WindowState == WindowState.Maximized;
        var caption = T(full ? "RestoreWindow" : "Maximize");
        AutomationProperties.SetName(maximize, caption);
        ToolTip.SetTip(maximize, caption);
        maximize.Content = Symbol(full ? RestoreShape : Square);
    }

    private static PathIcon Symbol(string geometry) => new()
    {
        Width = 10, Height = geometry.StartsWith("M0 5") ? 1 : 10, Data = Geometry.Parse(geometry)
    };

    private static Button CaptionButton(string geometry, string key, Action action)
    {
        var button = Named(new Button
        {
            Content = Symbol(geometry), Width = TitleBarButtonWidth, Height = TitleBarHeight,
            Background = Brushes.Transparent, Foreground = HeaderText,
            Padding = new(0), CornerRadius = new(0), BorderThickness = new(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Template = new FuncControlTemplate<Button>((owner, _) =>
                new Border
                {
                    [!Border.BackgroundProperty] = owner[!BackgroundProperty],
                    Child = new ContentControl
                    {
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        [!ContentControl.ContentProperty] = owner[!ContentProperty],
                        [!ContentControl.ForegroundProperty] = owner[!ForegroundProperty]
                    }
                })
        }, T(key));
        void Paint(bool hover)
        {
            bool close = key == "Close";
            button.Background = hover ? close ? CloseHover : Edge : Brushes.Transparent;
            button.Foreground = hover && close ? AccentText : HeaderText;
        }
        button.PointerEntered += (_, _) => Paint(true);
        button.PointerExited += (_, _) => Paint(false);
        button.Click += (_, _) => action();
        ToolTip.SetTip(button, T(key));
        return button;
    }

    private Control TitleBar()
    {
        var brand = Row(new Image { Source = brandMark, Width = 24, Height = 24 }, Label(T("App"), Body, true, HeaderText));
        brand.Margin = new(CardPadding, 0);
        var drag = new Border { Background = Bg, Child = brand };
        void ToggleSize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        drag.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) ToggleSize(); else BeginMoveDrag(e);
            e.Handled = true;
        };
        maximize = CaptionButton(Square, "Maximize", ToggleSize);
        UpdateCaption();
        var commands = Row(
            CaptionButton("M0 5H10V6H0Z", "Minimize", () => WindowState = WindowState.Minimized),
            maximize,
            CaptionButton("M0 1L1 0L5 4L9 0L10 1L6 5L10 9L9 10L5 6L1 10L0 9L4 5Z", "Close", Close));
        commands.Spacing = 0;
        return new Border { Background = Bg, BorderBrush = Edge, BorderThickness = new(0, 0, 0, BorderWidth), Child = Split(drag, commands) };
    }
}
