using System.Diagnostics;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MirrorDeck.Platform.Windows;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private async Task TestAndroidHost()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var child = ChildJob.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            ArgumentList = { "--smoke", "--viewer-fixture" }
        });
        try
        {
            for (int i = 0; i < 90 && child.MainWindowHandle == 0; i++)
            {
                await Task.Delay(100);
                child.Refresh();
            }
            var request = CastRequest.From(Settings, new AndroidTarget("test", "Android test", "device", false), false);
            WindowPlacement? saved = null;
            using var cast = sessions.TryStart<AndroidViewer>(request.Target.LocalId, SessionKind.Android, request.Target.Model, new())
                ?? throw new InvalidOperationException("Viewer test needs a free session.");
            var viewer = cast.Window = new AndroidViewer(request, null, placement => saved = placement, cast.Stop, new HotkeyRegistry(Settings.Hotkeys));
            if (!viewer.TryAttach(child)) throw new InvalidOperationException("Attachment failed.");
            await Task.Delay(180);
            cast.Connected();
            viewer.Width = 610;
            viewer.Height = 540;
            await Task.Delay(180);
            viewer.Hide();
            if (viewer.IsVisible || child.HasExited || !cast.IsCurrent) throw new InvalidOperationException("Hide failed.");
            viewer.Restore();
            viewer.ToggleFull();
            await Task.Delay(250);
            if (viewer.WindowState != WindowState.FullScreen) throw new InvalidOperationException("Fullscreen failed.");
            viewer.ToggleFull();
            await Task.Delay(250);
            viewer.Close();
            if (!cast.Token.IsCancellationRequested || saved == null || child.HasExited) throw new InvalidOperationException("Detach failed.");
            child.Refresh();
            if (!child.CloseMainWindow()) throw new InvalidOperationException("Child did not regain its window.");
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
            Console.WriteLine("Viewer fixture passed. Attach, resize, hide, restore, fullscreen, close and original window restored.");
        }
        finally { if (!child.HasExited) child.Kill(); }
    }

    private sealed class AndroidViewer : Window
    {
        private readonly Action disconnect;
        private readonly Action<WindowPlacement> persist;
        private readonly Border header;
        private readonly Border dragBorder;
        private readonly TextBlock titleText;
        private readonly TextBlock transportBadge;
        private readonly StackPanel commandsPanel;
        private readonly HotkeyRegistry hotkeys;
        private readonly bool controlling;
        private ViewerSurface? surface;
        private WindowPlacement placement;
        private bool ending;

        internal AndroidViewer(
            CastRequest request,
            WindowPlacement? saved,
            Action<WindowPlacement> persist,
            Action disconnect,
            HotkeyRegistry? registry = null,
            Action<IEnumerable<string>>? onFilesDropped = null,
            Func<string, bool>? onMappedKey = null)
        {
            this.persist = persist;
            this.disconnect = disconnect;
            hotkeys = registry ?? new HotkeyRegistry();
            controlling = request.Control;
            Title = request.Target.Model + " · " + T(request.Control ? "Controlling" : "MirrorOnly");
            WindowDecorations = WindowDecorations.BorderOnly;
            Background = VideoBg;
            MinWidth = 360;
            MinHeight = 240;
            Width = 480;
            Height = 720;
            Topmost = request.Pin;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            placement = new(0, 0, Width, Height, false);
            if (saved != null && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint((int)saved.Left + 40, (int)saved.Top + 14))))
            {
                placement = saved;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = new((int)saved.Left, (int)saved.Top);
                Width = Math.Clamp(saved.Width, MinWidth, 4096);
                Height = Math.Clamp(saved.Height, MinHeight, 4096);
            }
            titleText = Label(request.Control ? Title : request.Target.Model, Caption, true, HeaderText);
            titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            titleText.TextWrapping = TextWrapping.NoWrap;
            transportBadge = Label(T(request.Target.Wireless ? "Wifi" : "USB"), Caption, true, Purple);
            transportBadge.IsVisible = ActiveTheme.ShowHeaderBadge;
            var recTimerLabel = Label("", Caption, true, DangerBrush);
            recTimerLabel.IsVisible = request.Recording != null;
            DispatcherTimer? recTimer = null;
            if (request.Recording != null)
            {
                var startedAt = DateTime.UtcNow;
                void UpdateRec()
                {
                    var d = DateTime.UtcNow - startedAt;
                    recTimerLabel.Text = "● " + (d.TotalHours >= 1 ? d.ToString(@"hh\:mm\:ss") : d.ToString(@"mm\:ss"));
                }
                UpdateRec();
                recTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                recTimer.Tick += (_, _) => UpdateRec();
                recTimer.Start();
            }
            var name = Split(Design.Icon("Android"), Split(titleText, Row(recTimerLabel, transportBadge)), "Auto,*");
            dragBorder = new Border { Padding = new(10, 0), Child = name, Background = HeaderBg };
            dragBorder.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else BeginMoveDrag(e);
            };
            commandsPanel = Row(
                CaptionButton("M0 5H10V6H0Z", "Minimize", () => WindowState = WindowState.Minimized),
                CaptionButton("M0 4L4 0H6L10 4V6L6 10H4L0 6Z M1 5L5 9L9 5L5 1Z M0 1L1 0L10 9L9 10Z", "HideViewer", Hide),
                CaptionButton(Square, "Fullscreen", ToggleFull),
                CaptionButton("M0 1L1 0L5 4L9 0L10 1L6 5L10 9L9 10L5 6L1 10L0 9L4 5Z", "Close", Close));
            foreach (var item in commandsPanel.Children) { item.Height = HeaderHeight; item.Width = DesktopHeaderButtonWidth; }
            commandsPanel.Spacing = 0;
            header = new Border { Child = Split(dragBorder, commandsPanel), Background = HeaderBg, BorderBrush = Edge, BorderThickness = new(0, 0, 0, BorderWidth), Height = HeaderHeight, VerticalAlignment = VerticalAlignment.Top };
            Content = header;
            SizeChanged += (_, _) => ArrangeSurface();
            PositionChanged += (_, _) => Remember();
            PropertyChanged += (_, e) =>
            {
                if (e.Property == WindowStateProperty)
                {
                    header.IsVisible = WindowState != WindowState.FullScreen;
                    Dispatcher.UIThread.Post(ArrangeSurface);
                }
            };
            KeyDown += (_, e) =>
            {
                string? normalized = KeyChord.NormalizeKey(e.Key.ToString());
                if (normalized == null) return;
                var mods = e.KeyModifiers;
                var chord = new KeyChord(normalized, mods.HasFlag(KeyModifiers.Control), mods.HasFlag(KeyModifiers.Alt), mods.HasFlag(KeyModifiers.Shift));
                switch (hotkeys.Match(chord, WindowState == WindowState.FullScreen, controllingDevice: controlling))
                {
                    case HotkeyAction.ToggleFullscreen: ToggleFull(); break;
                    case HotkeyAction.CloseViewer: Close(); break;
                    case HotkeyAction.HideViewer: Hide(); break;
                    case HotkeyAction.MinimizeViewer:
                        if (WindowState == WindowState.FullScreen) Hide();
                        else WindowState = WindowState.Minimized;
                        break;
                    case HotkeyAction.TogglePin: Topmost = !Topmost; break;
                    default:
                        if (controlling && mods == KeyModifiers.None && onMappedKey != null && onMappedKey(normalized))
                        {
                            e.Handled = true;
                        }
                        return;
                }
                e.Handled = true;
            };
            if (onFilesDropped != null)
            {
                DragDrop.SetAllowDrop(this, true);
                AddHandler(DragDrop.DropEvent, (_, e) =>
                {
                    var items = e.DataTransfer.TryGetFiles();
                    if (items == null) return;
                    var paths = items.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
                    if (paths.Count > 0) onFilesDropped(paths);
                });
            }
            Closing += (_, _) =>
            {
                recTimer?.Stop();
                if (surface != null)
                    persist(placement with { Maximized = WindowState == WindowState.Maximized, Fullscreen = WindowState == WindowState.FullScreen });
                surface?.Dispose();
                surface = null;
                if (!ending) disconnect();
                ending = true;
            };
        }

        private void Remember()
        {
            if (WindowState == WindowState.Normal && IsVisible && Bounds.Width >= MinWidth)
                placement = new(Position.X, Position.Y, Bounds.Width, Bounds.Height, false);
        }

        private void ArrangeSurface()
        {
            Remember();
            int Px(double value) => (int)Math.Round(value * RenderScaling);
            surface?.Resize(header.IsVisible ? Px(HeaderHeight) : 0, Px(Bounds.Width), Px(Bounds.Height));
        }

        internal bool TryAttach(Process child)
        {
            var previous = placement;
            Show();
            surface = ViewerSurface.Attach(child, TryGetPlatformHandle()?.Handle ?? 0);
            if (surface == null) { Finish(); return false; }
            if (previous.Fullscreen) WindowState = WindowState.FullScreen;
            else if (previous.Maximized) WindowState = WindowState.Maximized;
            ArrangeSurface();
            return true;
        }

        internal void Restore()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        internal void ApplyBounds(int x, int y, double width, double height)
        {
            Show();
            WindowState = WindowState.Normal;
            Position = new PixelPoint(x, y);
            Width = Math.Max(MinWidth, width);
            Height = Math.Max(MinHeight, height);
            ArrangeSurface();
        }

        internal void ToggleFull() => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

        internal void RefreshTheme()
        {
            Background = VideoBg;
            header.Background = HeaderBg;
            header.BorderBrush = Edge;
            header.BorderThickness = new(0, 0, 0, BorderWidth);
            header.Height = HeaderHeight;
            dragBorder.Background = HeaderBg;
            titleText.Foreground = HeaderText;
            transportBadge.IsVisible = ActiveTheme.ShowHeaderBadge;
            transportBadge.Foreground = Purple;
            foreach (var item in commandsPanel.Children)
            {
                item.Height = HeaderHeight;
                item.Width = DesktopHeaderButtonWidth;
            }
            ArrangeSurface();
        }

        internal void Finish()
        {
            if (ending) return;
            ending = true;
            Close();
        }
    }
}
