using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MirrorDeck.Core;

public sealed class TrustStore : IDeviceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object gate = new();
    private readonly string storePath;
    private readonly string passwordPath;
    public string PlayerPreferencesPath => Path.Combine(Path.GetDirectoryName(storePath)!, "player.json");
    private List<TrustedDevice> devices = new();

    public TrustStore(string? dataDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorDeck")
            : dataDirectory;
        storePath = Path.Combine(dir, "trusted-devices.json");
        passwordPath = Path.Combine(dir, "airplay-password.bin");
        Load();
    }

    public IReadOnlyList<TrustedDevice> GetAll()
    {
        lock (gate)
        {
            return devices.Select(d => new TrustedDevice
            {
                DeviceId = d.DeviceId,
                PublicKey = d.PublicKey,
                Name = d.Name,
                Renamed = d.Renamed,
                Mode = d.Mode,
                Blocked = d.Blocked,
                FirstSeenUtc = d.FirstSeenUtc,
                LastSeenUtc = d.LastSeenUtc,
                Placement = d.Placement
            }).ToList();
        }
    }

    public string[] GetAirPlayPublicKeys()
    {
        lock (gate)
        {
            return devices
                .Where(d => d.Mode == ReceiverMode.AirPlay && !d.Blocked)
                .Select(d => d.PublicKey)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
    }

    public bool IsTrusted(string deviceId, ReceiverMode mode)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (gate)
        {
            return devices.Any(d => d.Mode == mode && !d.Blocked &&
                string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public bool IsBlocked(string deviceId, ReceiverMode mode)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (gate)
        {
            return devices.Any(d => d.Mode == mode && d.Blocked &&
                string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public bool SetBlocked(string deviceId, string name, ReceiverMode mode, bool blocked)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (gate)
        {
            var existing = devices.FirstOrDefault(d => d.Mode == mode &&
                string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Blocked = blocked;
                if (!existing.Renamed && !string.IsNullOrWhiteSpace(name)) existing.Name = name;
                existing.LastSeenUtc = DateTimeOffset.UtcNow;
            }
            else if (blocked)
            {
                devices.Add(new TrustedDevice
                {
                    DeviceId = deviceId,
                    Name = string.IsNullOrWhiteSpace(name) ? "Blocked Device" : name.Trim(),
                    Mode = mode,
                    Blocked = true,
                    FirstSeenUtc = DateTimeOffset.UtcNow,
                    LastSeenUtc = DateTimeOffset.UtcNow
                });
            }
            else
            {
                return false;
            }
            SaveLocked();
            return true;
        }
    }

    public bool SetAirPlayPassword(string? password)
    {
        lock (gate)
        {
            if (!OperatingSystem.IsWindows()) return false;
            string cleaned = password?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(cleaned))
            {
                if (File.Exists(passwordPath)) File.Delete(passwordPath);
                return true;
            }
            if (cleaned.Length < 4 || cleaned.Length > 63 || cleaned.Any(char.IsControl))
                return false;
            string? dir = Path.GetDirectoryName(passwordPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            byte[] plain = System.Text.Encoding.UTF8.GetBytes(cleaned);
            string temp = passwordPath + ".tmp";
            try { File.WriteAllBytes(temp, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
            finally { CryptographicOperations.ZeroMemory(plain); }
            File.Move(temp, passwordPath, overwrite: true);
            return true;
        }
    }

    public string GetAirPlayPassword()
    {
        lock (gate)
        {
            try
            {
                if (!OperatingSystem.IsWindows() || !File.Exists(passwordPath) || new FileInfo(passwordPath).Length > 4096)
                    return string.Empty;
                byte[] cipher = File.ReadAllBytes(passwordPath);
                byte[] plain = ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser);
                try { return System.Text.Encoding.UTF8.GetString(plain); }
                finally { CryptographicOperations.ZeroMemory(plain); }
            }
            catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }
    }

    public void TrustDevice(string deviceId, string publicKey, string name, ReceiverMode mode)
    {
        if (string.IsNullOrWhiteSpace(deviceId) && string.IsNullOrWhiteSpace(publicKey))
            return;

        lock (gate)
        {
            var existing = devices.FirstOrDefault(d =>
                d.Mode == mode &&
                ((!string.IsNullOrWhiteSpace(deviceId) && string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase)) ||
                 (!string.IsNullOrWhiteSpace(publicKey) && string.Equals(d.PublicKey, publicKey, StringComparison.Ordinal))));

            if (existing is not null)
            {
                existing.Blocked = false;
                if (!string.IsNullOrWhiteSpace(publicKey)) existing.PublicKey = publicKey;
                if (!existing.Renamed && !string.IsNullOrWhiteSpace(name)) existing.Name = name;
                existing.LastSeenUtc = DateTimeOffset.UtcNow;
            }
            else
            {
                devices.Add(new TrustedDevice
                {
                    DeviceId = deviceId,
                    PublicKey = publicKey,
                    Name = string.IsNullOrWhiteSpace(name) ? "Trusted Device" : name,
                    Mode = mode,
                    FirstSeenUtc = DateTimeOffset.UtcNow,
                    LastSeenUtc = DateTimeOffset.UtcNow
                });
            }
            SaveLocked();
        }
    }

    public void Connected(string id, ReceiverMode mode)
    {
        lock (gate)
        {
            var match = devices.FirstOrDefault(d => d.Mode == mode && d.DeviceId == id);
            if (match == null) return;
            match.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveLocked();
        }
    }

    public bool Rename(string deviceId, string newName, ReceiverMode? mode = null)
    {
        if (string.IsNullOrWhiteSpace(newName)) return false;
        lock (gate)
        {
            var existing = devices.FirstOrDefault(d => (mode == null || d.Mode == mode) && string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (existing is null) return false;
            existing.Name = newName.Trim();
            existing.Renamed = true;
            SaveLocked();
            return true;
        }
    }

    public bool Remove(string deviceId, ReceiverMode? mode = null)
    {
        lock (gate)
        {
            int removed = devices.RemoveAll(d => (mode == null || d.Mode == mode) && string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveLocked();
            return removed > 0;
        }
    }

    public void ClearAll()
    {
        lock (gate)
        {
            devices.Clear();
            SaveLocked();
        }
    }

    public void SaveWindowPlacement(string deviceId, WindowPlacement placement)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        lock (gate)
        {
            var existing = devices.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (existing is null) return;
            existing.Placement = placement;
            SaveLocked();
        }
    }

    public WindowPlacement? GetWindowPlacement(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;
        lock (gate)
        {
            return devices.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))?.Placement;
        }
    }

    private void Load()
    {
        lock (gate)
        {
            try
            {
                if (File.Exists(storePath))
                {
                    if (!OperatingSystem.IsWindows() || new FileInfo(storePath).Length > 4_194_304) return;
                    var data = File.ReadAllBytes(storePath);
                    bool legacy = data.Length > 0 && data[0] == (byte)'[';
                    var plain = legacy ? data : ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
                    var loaded = JsonSerializer.Deserialize<List<TrustedDevice>>(plain, JsonOptions);
                    CryptographicOperations.ZeroMemory(plain);
                    if (loaded is not null)
                    {
                        devices = loaded;
                        if (legacy) SaveLocked();
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or UnauthorizedAccessException)
            {
            }
            devices = new List<TrustedDevice>();
        }
    }

    private void SaveLocked()
    {
        string? dir = Path.GetDirectoryName(storePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = storePath + ".tmp";
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(devices, JsonOptions);
        try { File.WriteAllBytes(temp, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
        File.Move(temp, storePath, overwrite: true);
    }
}
