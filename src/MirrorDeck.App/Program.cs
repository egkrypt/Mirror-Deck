using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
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
        bool test = args.Contains("--smoke");
        // Share the same mutex across desktop upgrades so an older viewer cannot run alongside this one.
        using var instance = new Mutex(true, test ? null : Shell.loopbackTest ? "MirrorDeck.LoopbackTest" : "MirrorDeck.Desktop.1.1", out bool first);
        if (!first) return OperatingSystem.IsWindows() ? InstanceChannel.Forward(args.Where(a => a != "--airplay-loopback-test").ToArray()) : 1;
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
            var smoke = desktop.Args?.Contains("--smoke") == true || Shell.loopbackTest;
            IPlatform platform = OperatingSystem.IsLinux() || (smoke && desktop.Args!.Contains("--linux-layout"))
                ? new MirrorDeck.Platform.Linux.LinuxPlatform() : new WindowsPlatform();
            if (smoke && desktop.Args?.Contains("--viewer-fixture") == true)
            {
                var fixture = new Window { Width = 200, Height = 200, Title = "Mirror Deck · Window test" };
                fixture.Opened += async (_, _) => { await Task.Delay(20000); fixture.Close(); };
                desktop.MainWindow = fixture;
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var vm = new ShellModel(platform, smoke ? Path.Combine(Path.GetTempPath(), "md-smoke-" + Guid.NewGuid()) : null);
            var shell = new Shell(vm, smoke, desktop.Args?.Contains("--minimized") == true);
            desktop.MainWindow = shell;
            if (OperatingSystem.IsWindows() && (!smoke || Shell.loopbackTest))
            {
                var channel = new InstanceChannel();
                _ = channel.Listen(shell.HandleCommand);
                desktop.Exit += (_, _) => channel.Dispose();
                if (!smoke && desktop.Args is [var command] && command != "--minimized")
                    shell.Opened += (_, _) => shell.HandleCommand(command);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
