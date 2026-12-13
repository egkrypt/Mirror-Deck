using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using MirrorDeck.App;
using MirrorDeck.Core;

class Check
{
    [STAThread]
    static int Main()
    {

        // Load the shared resources without running production startup or touching user settings.
        var app = new Application();
        var source = File.ReadAllText("src/MirrorDeck.App/App.xaml");
        var resources = source.Split("<Application.Resources>")[1].Split("</Application.Resources>")[0];
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + resources + "</ResourceDictionary>");
        Directory.CreateDirectory("artifacts");
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        string root = Directory.CreateTempSubdirectory().FullName;
        var st = new SettingsStore(root);
        var trust = new TrustStore(root);
        var theme = typeof(App).Assembly.GetType("MirrorDeck.App.ThemeManager");
        void Apply(ThemePreference preference) => theme.GetMethod("ApplyToApp").Invoke(null, [preference]);
        Apply(ThemePreference.Light);
        var win = new MainWindow(st, new AppSettings { DisplayName = "Living room", AirPlayEnabled = false }, false);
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
               var pl = Make();
               pl.ShowInTaskbar = false;
               pl.WindowStartupLocation = WindowStartupLocation.Manual;
               pl.Left = -12000;
               pl.Show();
               var ov = (PlayerOverlayWindow)type.GetField("overlay", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pl);
               type.GetMethod("ToggleTopmost").Invoke(pl, null);
               pl.WindowState = WindowState.Minimized;
               await Task.Delay(100);
               pl.WindowState = WindowState.Normal;
               await Task.Delay(200);
               if (!pl.Topmost || !ov.Topmost) throw new Exception("pin failed");
               ov.GetType().GetMethod("ToggleHeader").Invoke(ov, null);
               pl.Close();
               await Task.Delay(150);
               pl = Make();
               if (!pl.Topmost) throw new Exception("lost pin");
               ov = (PlayerOverlayWindow)type.GetField("overlay", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pl);
               if (((Border)ov.FindName("TopBar")).Visibility != Visibility.Collapsed) throw new Exception("header lost");
               pl.Close();
               Console.WriteLine("Player pin, restore and header persistence OK");
               void Shot(string name)
               {
                   win.UpdateLayout();
                   var el = (FrameworkElement)win.Content;
                   var image = new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                   image.Render(el);
                   var png = new PngBitmapEncoder();
                   png.Frames.Add(BitmapFrame.Create(image));
                   using var output = File.Create("artifacts/" + name + ".png");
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
               win.Width = 960;
               win.Height = 600;
               Apply(ThemePreference.Dark);
               await Task.Delay(200); Shot("dark");
               Apply(ThemePreference.Light);
               foreach (var n in new[] { "HistoryNavBtn", "SettingsNavBtn", "TabQuality", "TabSecurity" })
               {
                   var b = win.FindName(n) as RadioButton ?? throw new Exception("Missing navigation control " + n);
                   b.IsChecked = true;
                   await Task.Delay(350);
                   Shot(n);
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
