namespace MirrorDeck.Core;

public interface ISettingsStore
{
    string DataDirectory { get; }
    AppSettings Load();
    void Save(AppSettings settings);
}

public interface IDeviceStore
{
    IReadOnlyList<TrustedDevice> GetAll();
    void TrustDevice(string deviceId, string publicKey, string name, ReceiverMode mode);
    bool Rename(string deviceId, string newName, ReceiverMode? mode = null);
    bool Remove(string deviceId, ReceiverMode? mode = null);
    bool SetBlocked(string deviceId, string name, ReceiverMode mode, bool blocked);
}

public enum ReceiverAction { Advanced, AirPlay, Hdmi, ShowPlayer, Minimized, Android, SmartView }
public interface IAirPlayHost { bool Available { get; } }
public interface ICaptureSource { bool CanCapture { get; } }
public interface IWindowChrome { bool CustomTitleBar { get; } }
public interface IAutoStart { bool Enabled { get; set; } }
public interface IFirewallAdvisor { bool PrivateNetwork { get; } }
public interface IPlatform : IAirPlayHost, ICaptureSource, IWindowChrome, IFirewallAdvisor
{
    string ConfigPath { get; }
    string DataPath { get; }
    IDeviceStore Devices();
}

public static class DeviceList
{
    public static IEnumerable<TrustedDevice> Sorted(IEnumerable<TrustedDevice> saved, ISet<string> online) =>
        saved.OrderByDescending(device => online.Contains(device.DeviceId)).ThenByDescending(device => device.LastSeenUtc);

    public static int DaysSince(DateTimeOffset seen, DateTimeOffset now) =>
        Math.Max(0, (int)(now - seen).TotalDays);
}
