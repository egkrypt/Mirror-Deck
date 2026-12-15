using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using MirrorDeck.Core;
using MirrorDeck.Platform.Windows;

namespace MirrorDeck.Desktop;

public sealed class DesktopApp : Application
{
    private static Mutex? installLock;

    [STAThread]
    public static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows())
            installLock = new Mutex(false, @"Local\MirrorDeck.KryptTechnologies.Running");
        using var instance = new Mutex(true, "MirrorDeck.Desktop.1.1", out bool first);
        if (!first && !args.Contains("--smoke")) return 1;
        return AppBuilder.Configure<DesktopApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            IPlatform platform = new WindowsPlatform();
            var smoke = desktop.Args?.Contains("--smoke") == true;
            var vm = new ShellModel(platform, smoke ? Path.Combine(Path.GetTempPath(), "md-smoke-" + Guid.NewGuid()) : null);
            desktop.MainWindow = new Shell(vm, smoke, desktop.Args?.Contains("--minimized") == true);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
