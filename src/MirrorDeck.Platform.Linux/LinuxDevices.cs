using MirrorDeck.Core;
using System.Text.Json;

namespace MirrorDeck.Platform.Linux;

// Display labels and hashed identifiers only. Never accept receiver keys or grant authorization.
internal sealed class LinuxDevices(string directory) : IDeviceStore
{
    private string FileName => Path.Combine(directory, "android-devices.json");
    public IReadOnlyList<TrustedDevice> GetAll()
    {
        try
        {
            if (!File.Exists(FileName) || new FileInfo(FileName).Length > 1048576) return [];
            return JsonSerializer.Deserialize<List<TrustedDevice>>(File.ReadAllText(FileName))?
                .Where(d => d?.DeviceId?.StartsWith("android-", StringComparison.Ordinal) == true &&
                    d.Mode is ReceiverMode.AndroidUsb or ReceiverMode.AndroidWifi && !string.IsNullOrEmpty(d.Name))
                .Take(200).ToList() ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    private void Write(List<TrustedDevice> items)
    {
        Directory.CreateDirectory(directory);
        var tmp = FileName + "." + Guid.NewGuid();
        File.WriteAllText(tmp, JsonSerializer.Serialize(items));
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(tmp, FileName, true);
    }

    public void TrustDevice(string deviceId, string publicKey, string name, ReceiverMode mode)
    {
        if (mode is not (ReceiverMode.AndroidUsb or ReceiverMode.AndroidWifi) || publicKey.Length != 0)
            throw new ArgumentException(nameof(mode));
        var items = GetAll().ToList();
        var previous = items.Find(d => d.DeviceId == deviceId && d.Mode == mode);
        if (previous != null) previous.LastSeenUtc = DateTimeOffset.UtcNow;
        else items.Insert(0, new() { DeviceId = deviceId, Name = name, Mode = mode });
        Write(items);
    }

    public bool Rename(string deviceId, string newName, ReceiverMode? mode = null)
    {
        if (string.IsNullOrWhiteSpace(newName) || newName.Length > 64 || newName.Any(char.IsControl)) return false;
        var items = GetAll().ToList();
        var device = items.Find(d => d.DeviceId == deviceId && d.Mode == mode);
        if (device == null) return false;
        device.Name = newName;
        device.Renamed = true;
        Write(items);
        return true;
    }

    public bool Remove(string deviceId, ReceiverMode? mode = null)
    {
        var items = GetAll().ToList();
        if (items.RemoveAll(d => d.DeviceId == deviceId && d.Mode == mode) == 0) return false;
        Write(items);
        return true;
    }

    public bool SetBlocked(string deviceId, string name, ReceiverMode mode, bool blocked)
    {
        var items = GetAll().ToList();
        var device = items.Find(d => d.DeviceId == deviceId && d.Mode == mode);
        if (device == null) return false;
        device.Blocked = blocked;
        Write(items);
        return true;
    }
}
