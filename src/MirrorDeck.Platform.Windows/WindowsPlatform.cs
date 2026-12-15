using MirrorDeck.Core;

namespace MirrorDeck.Platform.Windows;

public sealed class WindowsPlatform : IPlatform
{
    public string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorDeck");
    public string DataPath => ConfigPath;
    private TrustStore? devices;
    public IDeviceStore Devices() => devices ??= new TrustStore(DataPath);
    public bool CustomTitleBar => true;
    public bool PrivateNetwork => NetworkDiagnostics.CanReceive();
    private static string Host => Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Receiver.dll");
    public bool Available => File.Exists(Host) && File.Exists(Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Native.dll"));
    public bool CanCapture => Available;
}
