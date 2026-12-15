using System.IO;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using MirrorDeck.App;
using MirrorDeck.Core;

class Check
{
    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint handle, out System.Drawing.Rectangle bounds);

    [STAThread]
    static int Main()
    {

        // Load the shared resources without running production startup or touching user settings.
        var app = new Application();
        var source = File.ReadAllText("src/MirrorDeck.Receiver/App.xaml");
        var resources = source.Split("<Application.Resources>")[1].Split("</Application.Resources>")[0];
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + resources + "</ResourceDictionary>");
        Directory.CreateDirectory("artifacts/1.2/windows");
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        string root = Directory.CreateTempSubdirectory().FullName;
        var st = new SettingsStore(root);
        var trust = new TrustStore(root);
        var theme = typeof(App).Assembly.GetType("MirrorDeck.App.ThemeManager");
        void Apply(ThemePreference preference) => theme.GetMethod("ApplyToApp").Invoke(null, [preference]);
        Apply(ThemePreference.Light);
        var sessions = new SessionManager();
        var win = new MainWindow(st, new AppSettings { DisplayName = "Living room", AirPlayEnabled = false },
            false, sharedSessions: sessions);
        win.ShowInTaskbar = false;
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = -12000;
        win.Width = 960;
        win.Height = 600;
        win.Loaded += async (_, _) =>
       {
           try
           {

               await Task.Delay(1600);
               var type = typeof(App).Assembly.GetType("MirrorDeck.App.PlayerWindow");
               Window Make() => (Window)Activator.CreateInstance(type, "test", "Tablet", "AirPlay", trust, .5f, false);
               // Exercise the dispatcher target with an actual WPF window but no capture hardware.
               // The input picker stays unloaded to avoid enumerating cameras.
               const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
               var captureField = typeof(MainWindow).GetField("wiredCaptureWindow", privateInstance);
               var picker = (Window)Activator.CreateInstance(captureField.FieldType, root, trust, new AppSettings());
               captureField.SetValue(win, picker);
               var start = typeof(SessionManager).GetMethod(nameof(SessionManager.TryStart)).MakeGenericMethod(type);
               var session = start.Invoke(sessions, ["mock", SessionKind.Hdmi, "Test input", new SessionOptions(), false]);
               var runId = sessions.Active.Single().RunId;
               var command = typeof(MainWindow).GetMethod("HandleViewerCommandAsync", privateInstance);
               Task Send(Guid id, ViewerCommand action) => (Task)command.Invoke(win, [id, action]);
               var wired = Make();
               wired.ShowInTaskbar = false;
               wired.WindowStartupLocation = WindowStartupLocation.Manual;
               wired.Left = -12000;
               session.GetType().GetProperty("Window").SetValue(session, wired);
               picker.GetType().GetField("live", privateInstance).SetValue(picker, session);
               wired.Show();
               await Task.Delay(120);
               await Send(Guid.NewGuid(), ViewerCommand.Disconnect);
               if (!wired.IsVisible || sessions.Count != 1) throw new Exception("Stale disconnect affected the live viewer");
               await Send(runId, ViewerCommand.Visibility);
               if (wired.IsVisible) throw new Exception("Capture hide failed");
               await Send(runId, ViewerCommand.Visibility);
               if (!wired.IsVisible) throw new Exception("Capture restore failed");
               await Send(runId, ViewerCommand.Disconnect);
               if (wired.IsVisible || sessions.Count != 0 || !win.IsVisible) throw new Exception("Capture disconnect scope");
               captureField.SetValue(win, null);
               Console.WriteLine("HDMI viewer routing, stale command rejection and scoped disconnect OK");
               var pl = Make();
               pl.ShowInTaskbar = false;
               pl.WindowStartupLocation = WindowStartupLocation.Manual;
               pl.Left = -12000;
               pl.Show();
               var ov = (PlayerOverlayWindow)type.GetField("overlay", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pl);
               await Task.Delay(180);
               nint surface = (nint)type.GetProperty("SurfaceHandle").GetValue(pl);
               if (!GetClientRect(surface, out var before)) throw new Exception("Missing video HWND");
               var grip = (Thumb)ov.FindName("WindowGrip");
               grip.RaiseEvent(new DragDeltaEventArgs(-220, -75) { RoutedEvent = Thumb.DragDeltaEvent });
               type.GetMethod("UpdateVideoSize").Invoke(pl, [1080, 1920]);
               await Task.Delay(400);
               if (!GetClientRect(surface, out var after) || after.Width >= before.Width || after.Height >= before.Height ||
                   pl.Width != 740 || pl.Height != 525 || Math.Abs(ov.ActualWidth - pl.ActualWidth) > 1)
                   throw new Exception($"Video window resize failed {before} to {after} at {pl.Width}x{pl.Height}");
               Console.WriteLine($"Video HWND resized {before.Width}x{before.Height} to {after.Width}x{after.Height}");
               var level = (Slider)ov.FindName("VolumeSlider");
               float volume = -1;
               ov.AudioChanged += (_, a) => volume = a.Volume;
               foreach (int percent in new[] { 0, 1, 25, 51, 99, 100 })
               {
                   level.Value = percent;
                   if (Math.Abs(volume - percent / 100f) > .0001f) throw new Exception("Volume step failed");
               }
               foreach (string mode in new[] { "Fill", "Stretch", "1:1", "Fit" })
               {
                   type.GetMethod("ToggleFillMode").Invoke(pl, null);
                   if ((string)((Button)ov.FindName("FillModeBtn")).Content != mode) throw new Exception("Layout");
               }
               var zoomSlider = (Slider)ov.FindName("ZoomSlider");
               zoomSlider.Value = 160;
               if ((string)((Button)ov.FindName("ZoomBtn")).Content != "160%") throw new Exception("ZoomSlider did not update zoom");
               type.GetMethod("RotateLeft").Invoke(pl, null);
               var toolbarPanel = (WrapPanel)ov.FindName("ToolbarPanel");
               type.GetMethod("ApplyToolbarPosition").Invoke(pl, [ToolbarPosition.Left]);
               if (toolbarPanel.Orientation != Orientation.Vertical) throw new Exception("Toolbar left orientation");
               type.GetMethod("ApplyToolbarPosition").Invoke(pl, [ToolbarPosition.Bottom]);
               if (toolbarPanel.Orientation != Orientation.Horizontal) throw new Exception("Toolbar bottom orientation");
               type.GetMethod("ShowToast").Invoke(pl, ["Saved screenshot: demo.png", root]);
               if (((Button)ov.FindName("ToastOpenBtn")).Visibility != Visibility.Visible) throw new Exception("Toast Open folder missing");
               type.GetMethod("ShowToast").Invoke(pl, ["Zoom · 100%", null]);
               if (((Button)ov.FindName("ToastOpenBtn")).Visibility == Visibility.Visible) throw new Exception("Toast Open folder leaked");
               type.GetMethod("RecordingChanged").Invoke(pl, [true, true]);
               if (((TextBlock)ov.FindName("RecordingBadge")).Visibility != Visibility.Visible ||
                   ((TextBlock)ov.FindName("RecordingElapsed")).Visibility != Visibility.Visible)
                   throw new Exception("Recording indicator or elapsed timer missing");
               type.GetMethod("RecordingChanged").Invoke(pl, [true, false]);
               if (((TextBlock)ov.FindName("RecordingElapsed")).Visibility == Visibility.Visible)
                   throw new Exception("Recording elapsed timer stayed visible after stop");
               foreach (var (delta, label) in new[] { (500, "400%"), (-500, "50%"), (0, "100%") })
               {
                   type.GetMethod("ChangeZoom").Invoke(pl, [delta]);
                   if ((string)((Button)ov.FindName("ZoomBtn")).Content != label) throw new Exception("Zoom");
               }
               Console.WriteLine("Volume, fit, fill, stretch and zoom controls OK");
               var remembered = new DeviceView(90, 2, 175);
               type.GetMethod("RestoreView").Invoke(pl, [remembered]);
               DeviceView Saved() => (DeviceView)type.GetProperty("SavedView").GetValue(pl);
               if (Saved() != remembered || (string)((Button)ov.FindName("ZoomBtn")).Content != "175%" ||
                   (string)((Button)ov.FindName("FillModeBtn")).Content != "Stretch")
                   throw new Exception("Saved viewer preferences did not reach toolbar");
               type.GetMethod("ToggleTopmost").Invoke(pl, null);
               void ClickDevice(string name) => ((Button)ov.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
               var header = (Border)ov.FindName("TopBar");
               if (header.ActualHeight < 30 || header.ActualHeight > 38) throw new Exception("Title bar height");
               var bar = new RenderTargetBitmap((int)header.ActualWidth, (int)header.ActualHeight, 96, 96, PixelFormats.Pbgra32);
               bar.Render(header);
               var encoded = new PngBitmapEncoder();
               encoded.Frames.Add(BitmapFrame.Create(bar));
               using (var file = File.Create("artifacts/1.2/windows/device-bar.png")) encoded.Save(file);
               ClickDevice("HideDevice");
               if (pl.IsVisible || ov.IsVisible) throw new Exception("Hidden player leaked an overlay");
               type.GetMethod("RestoreDevice", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pl, null);
               await Task.Delay(150);
               if (!pl.IsVisible || !ov.IsVisible) throw new Exception("Restore did not show both windows");
               type.GetMethod("ToggleFullscreen").Invoke(pl, null);
               await Task.Delay(150);
               if (header.Visibility != Visibility.Collapsed || pl.WindowState != WindowState.Maximized)
                    throw new Exception("Fullscreen title should be hidden");
               if (Saved() != remembered) throw new Exception("Fullscreen reset saved view");
               ClickDevice("MinimizeDevice");
               if (pl.IsVisible || ov.IsVisible) throw new Exception("Fullscreen minimize must hide");
               type.GetMethod("RestoreDevice", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pl, null);
               type.GetMethod("ToggleFullscreen").Invoke(pl, null);
               await Task.Delay(120);
               if (header.Visibility != Visibility.Visible || pl.WindowState != WindowState.Normal)
                    throw new Exception("Fullscreen restore failed");
               if (Saved() != remembered) throw new Exception("Fullscreen reset saved view");
               ClickDevice("MinimizeDevice");
               if (pl.WindowState != WindowState.Minimized) throw new Exception("Minimize failed");
               await Task.Delay(100);
               pl.WindowState = WindowState.Normal;
               await Task.Delay(200);
               if (!pl.Topmost || !ov.Topmost) throw new Exception("pin failed");
               ov.GetType().GetMethod("ToggleHeader").Invoke(ov, null);
               ClickDevice("CloseDevice");
               if (pl.IsVisible || ov.IsVisible || !win.IsVisible) throw new Exception("Disconnect scope");
               Console.WriteLine("Device header, minimize, hide, restore, fullscreen and close OK");
               await Task.Delay(150);
               pl = Make();
               if (!pl.Topmost) throw new Exception("lost pin");
               ov = (PlayerOverlayWindow)type.GetField("overlay", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pl);
               if (((Border)ov.FindName("TopBar")).Visibility != Visibility.Collapsed) throw new Exception("header lost");
               var customKeys = new HotkeyRegistry();
               customKeys.TryRebind(HotkeyAction.TogglePin, new KeyChord("P", Ctrl: true));
               type.GetMethod("UpdateHotkeys").Invoke(pl, [customKeys]);
               bool pinWas = pl.Topmost;
               var handleChord = type.GetMethod("HandleKeyChord");
               if ((bool)handleChord.Invoke(pl, [new KeyChord("T", Ctrl: true)]) || pl.Topmost != pinWas)
                   throw new Exception("Old pin shortcut should no longer match after rebind");
               if (!(bool)handleChord.Invoke(pl, [new KeyChord("P", Ctrl: true)]) || pl.Topmost == pinWas)
                   throw new Exception("Rebound pin shortcut did not toggle Topmost");
               handleChord.Invoke(pl, [new KeyChord("P", Ctrl: true)]);
               pl.Close();
               Console.WriteLine("Player pin, restore and header persistence OK");
               void Shot(string name, params (string target, double dx, double dy)[] markers)
               {
                   win.UpdateLayout();
                   var el = (FrameworkElement)win.Content;
                   var image = new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                   image.Render(el);
                   // Place numbered callouts on the live WPF render for the tutorial.
                   var overlay = new DrawingVisual();
                   using (var dc = overlay.RenderOpen())
                   {
                       int count = 0;
                       foreach (var (target, dx, dy) in markers)
                       {
                           var element = (FrameworkElement)win.FindName(target);
                           var point = element.TranslatePoint(new Point(dx, dy), el);
                           var glyph = new FormattedText((++count).ToString(), System.Globalization.CultureInfo.InvariantCulture,
                               FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 15, Brushes.White, 1);
                           dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(91,63,166)), new Pen(Brushes.White,2), point, 14,14);
                           dc.DrawText(glyph, new Point(point.X-glyph.Width/2, point.Y-glyph.Height/2));
                       }
                   }
                   image.Render(overlay);
                   var png = new PngBitmapEncoder();
                   png.Frames.Add(BitmapFrame.Create(image));
                   using var output = File.Create("artifacts/1.2/windows/" + name + ".png");
                   png.Save(output);
               }
               Shot("home");
               var combo = (ComboBox)win.FindName("AirPlayAudioRouteCombo");
               combo.IsDropDownOpen = true;
               await Task.Delay(160);
               if (!combo.IsDropDownOpen) throw new Exception("dropdown");
               combo.IsDropDownOpen = false;
               win.Width = 1120;
               win.Height = 800; await Task.Delay(180);
               Shot("wide");
               Shot("connect", ("HeaderDisplayNameBox", -134, 16), ("AirPlayCardToggle", -24, 12), ("MiracastCardToggle", -24, 12), ("AirPlayAudioRouteCombo", -28, 17));
               var rail = (Border)win.FindName("NavigationPanel");
               if (((SolidColorBrush)rail.Background).Color.R < 240) throw new Exception("Light sidebar");
               var android = (Window)Activator.CreateInstance(typeof(App).Assembly.GetType("MirrorDeck.App.AndroidWindow"), root);
               android.ShowInTaskbar = false;
               android.WindowStartupLocation = WindowStartupLocation.Manual;
               android.Left = -12000;
               android.Show();
               await Task.Delay(100);
               android.Close();
               var dlg = new ApprovalDialog("Tablet", "Device", "AirPlay", "1234", true);
               dlg.WindowStartupLocation = WindowStartupLocation.Manual;
               dlg.Left = -12000;
               dlg.Show();
               dlg.Close();
               var cleanFeedType = typeof(App).Assembly.GetType("MirrorDeck.App.CleanFeedWindow") ?? throw new Exception("Missing CleanFeedWindow");
               var cleanFeed = (Window)Activator.CreateInstance(cleanFeedType, "Test iPhone", new CleanFeedOptions(1920, 1080, CleanFeedChroma.ChromaGreen))!;
               if (cleanFeed.WindowStyle != WindowStyle.None || cleanFeed.ResizeMode != ResizeMode.NoResize || cleanFeed.Cursor != System.Windows.Input.Cursors.None)
                   throw new Exception("CleanFeedWindow chrome mismatch");
               if (cleanFeed.Width != 1920 || cleanFeed.Height != 1080 || !cleanFeed.Title.Contains("Test iPhone"))
                   throw new Exception("CleanFeedWindow size or title mismatch");
               if (cleanFeed.Background is not SolidColorBrush cfBrush || cfBrush.Color != Color.FromRgb(0, 255, 0))
                   throw new Exception("CleanFeedWindow chroma background mismatch");
               cleanFeed.ShowInTaskbar = false;
               cleanFeed.WindowStartupLocation = WindowStartupLocation.Manual;
               cleanFeed.Left = -12000;
               cleanFeed.Show();
               await Task.Delay(50);
               cleanFeed.Close();
               win.Width = 960;
               win.Height = 600;
               Apply(ThemePreference.Dark);
               await Task.Delay(200); Shot("dark");
               if (((SolidColorBrush)rail.Background).Color.R > 90) throw new Exception("Dark sidebar");
               Apply(ThemePreference.Light);
               foreach (var n in new[] { "HistoryNavBtn", "SettingsNavBtn", "TabQuality", "TabSecurity" })
               {
                   var b = win.FindName(n) as RadioButton ?? throw new Exception("Missing navigation control " + n);
                   b.IsChecked = true;
                   await Task.Delay(350);
                   Shot(n);
                   if (n == "TabQuality")
                   {
                       var mix = (Slider)win.FindName("MixerBuffer");
                       mix.BringIntoView();
                       await Task.Delay(250);
                       Shot("audio", ("MixerVolume", -18, 10), ("MixerBalance", -18, 10), ("MixerBuffer", -18, 10));
                   }
               }
               Console.WriteLine("Window checks OK");
               win.Close();
               app.Shutdown();
           }
           catch (Exception ex)
           {
               Console.WriteLine(ex.ToString());
               app.Shutdown(1);
           }
       };
        win.Show();
        return app.Run();
    }
}
