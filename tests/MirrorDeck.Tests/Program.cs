using System.Buffers.Binary;
using MirrorDeck.Core;
using MirrorDeck.Miracast;

int failures = 0;

void Expect(bool cond, string message)
{
    if (!cond)
    {
        Console.Error.WriteLine($"FAIL: {message}");
        failures++;
    }
}

string tempRoot = Path.Combine(Path.GetTempPath(), "MirrorDeck-Tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);

try
{
    Console.WriteLine("[Test] SettingsStore presets, persistence, and corrupt-file recovery...");
    var store = new SettingsStore(tempRoot);
    var s = store.Load();
    Expect(s.Preset == QualityPreset.Balanced && s.MaxWidth == 1920 && s.MaxFps == 60, "Default preset is Balanced 1080p60");
    Expect(s.AirPlayAudioRoute == AirPlayAudioRoute.PcOnly && s.ToAudioSettingsDto().BufferMs == 220,
        "AirPlay defaults to PC output with stable buffering");

    s.ApplyPreset(QualityPreset.Ultra);
    Expect(s.MaxWidth == 3840 && s.MaxHeight == 2160 && s.MaxFps == 60 && s.AllowH265, "Ultra preset sets 4K60 H.265");
    s.DisplayName = "LivingRoom-PC";
    s.Scaling = ScalingMode.Lanczos;
    s.AskEveryTime = true;
    s.AirPlayAudioRoute = AirPlayAudioRoute.DeviceOnly;
    s.AirPlayAudioBufferMs = 350;
    store.Save(s);

    var reloaded = store.Load();
    Expect(reloaded.DisplayName == "LivingRoom-PC" && reloaded.Preset == QualityPreset.Ultra &&
           reloaded.Scaling == ScalingMode.Lanczos && reloaded.AskEveryTime, "Settings persist across reloads");
    Expect(reloaded.AirPlayAudioRoute == AirPlayAudioRoute.DeviceOnly && !reloaded.ToAudioSettingsDto().Enabled &&
           reloaded.ToAudioSettingsDto().BufferMs == 350, "Device-only mutes PC output and preserves the buffer choice");
    reloaded.AirPlayAudioRoute = AirPlayAudioRoute.PcAndDevice;
    Expect(reloaded.ToAudioSettingsDto().Enabled, "Simultaneous routing keeps PC playback available");

    File.WriteAllText(store.SettingsPath, "{ invalid json");
    var recovered = store.Load();
    Expect(!string.IsNullOrWhiteSpace(recovered.DisplayName), "Corrupted settings file falls back cleanly");

    Console.WriteLine("[Test] TrustStore CRUD, AirPlay keys, and per-device window placement...");
    var trust = new TrustStore(tempRoot);
    trust.TrustDevice("AA:BB:CC:DD:EE:01", "pk-base64-one", "Demo iPhone", ReceiverMode.AirPlay);
    trust.TrustDevice("AA:BB:CC:DD:EE:02", string.Empty, "Galaxy S25", ReceiverMode.Miracast);
    Expect(trust.IsTrusted("AA:BB:CC:DD:EE:01", ReceiverMode.AirPlay), "AirPlay device trusted");
    Expect(trust.IsTrusted("AA:BB:CC:DD:EE:02", ReceiverMode.Miracast), "Miracast device trusted");
    Expect(!trust.IsTrusted("AA:BB:CC:DD:EE:02", ReceiverMode.AirPlay), "Mode separation enforced");
    Expect(trust.GetAirPlayPublicKeys().Contains("pk-base64-one") &&
           !trust.GetAirPlayPublicKeys().Contains("AA:BB:CC:DD:EE:01"), "Never treat a device ID as a key");

    trust.SaveWindowPlacement("AA:BB:CC:DD:EE:01", new WindowPlacement(120, 80, 1280, 720, false));
    Expect(trust.Rename("AA:BB:CC:DD:EE:01", "Work iPhone"), "Rename succeeds");

    trust.TrustDevice("AA:BB:CC:DD:EE:01", "pk-base64-one", "Sender", ReceiverMode.AirPlay);
    trust.Connected("AA:BB:CC:DD:EE:01", ReceiverMode.AirPlay);
    Expect(!trust.Remove("AA:BB:CC:DD:EE:01", ReceiverMode.Miracast), "Forget is mode-specific");
    File.WriteAllText(store.SettingsPath, """{"ForceSoftwareDecode":true,"AirPlayPinMode":"Off","RequireApproval":false}""");
    var migrated = store.Load();
    Expect(!migrated.ForceSoftwareDecode && migrated.RequireApproval && migrated.AirPlayPinMode != AirPlayPinMode.Off, "Old profile upgrades safely");
    Expect(!File.ReadAllText(Path.Combine(tempRoot, "trusted-devices.json")).Contains("Work iPhone"), "Trusted devices encrypted");
    var trustReloaded = new TrustStore(tempRoot);
    var savedDevice = trustReloaded.GetAll().Single(d => d.DeviceId == "AA:BB:CC:DD:EE:01");
    Expect(savedDevice.Name == "Work iPhone" && savedDevice.Placement is { Width: 1280, Height: 720 }, "TrustStore + placement persisted");
    Expect(trustReloaded.SetBlocked("AA:BB:CC:DD:EE:01", "Work iPhone", ReceiverMode.AirPlay, true), "SetBlocked blocks device");
    Expect(trustReloaded.IsBlocked("AA:BB:CC:DD:EE:01", ReceiverMode.AirPlay) && !trustReloaded.IsTrusted("AA:BB:CC:DD:EE:01", ReceiverMode.AirPlay), "Blocked device is no longer trusted");
    Expect(trustReloaded.GetAirPlayPublicKeys().Length == 0, "Blocked device key excluded from AirPlay trusted keys");
    Expect(trustReloaded.SetAirPlayPassword("2468") && trustReloaded.GetAirPlayPassword() == "2468", "DPAPI password round-trips");
    Expect(!File.ReadAllText(Path.Combine(tempRoot, "airplay-password.bin")).Contains("2468"), "Password encrypted at rest");
    Expect(trustReloaded.SetAirPlayPassword(null) && trustReloaded.GetAirPlayPassword() == "", "Clearing password removes ciphertext");
    Expect(trustReloaded.Remove("AA:BB:CC:DD:EE:01") && !trustReloaded.IsTrusted("AA:BB:CC:DD:EE:01", ReceiverMode.AirPlay), "Remove deletes device");
    trustReloaded.ClearAll();
    Expect(trustReloaded.GetAll().Count == 0, "ClearAll removes all pairings");

    var history = new SessionHistory(tempRoot);
    for (int i = 0; i < 52; i++) history.Add("Test " + i);
    Expect(history.Read().Count == 50 && history.Read().First().Method == "Test 51", "History is newest-first and bounded");
    history.Clear();
    Expect(history.Read().Count == 0, "Clear history removes all entries");
    var usb = AndroidTools.ParseDevices("List of devices attached\nABC123 device model:Galaxy_Tab transport_id:1\nS9 unauthorized\n-arg device\n192.168.0.1:4321 device\n");
    Expect(usb.Count == 3 && usb[0].Authorized && usb[0].Model == "Galaxy Tab" && !usb[1].Authorized && usb[2].Wireless,
        "Android USB discovery distinguishes unauthorized targets, invalid IDs and network devices");
    Expect(usb[0].LocalId == AndroidTools.ParseDevices("ABC123 device")[0].LocalId && !usb[0].LocalId.Contains("ABC123") &&
           usb[0].Mode == ReceiverMode.AndroidUsb, "Android remembered ID is stable and pseudonymous");
    Expect(AndroidTools.ValidPairing("192.168.1.5:32123","001234") && !AndroidTools.ValidPairing("1.1.1.1:1234","001234")
        && !AndroidTools.ValidPairing("192.168.1.5:123;cmd","001234"), "Pairing input validates private address, port and code");
    Expect(AndroidTools.MirrorArguments(usb[0],false).Contains("--no-control") &&
           AndroidTools.MirrorArguments(usb[0],true).Contains("--mouse=sdk") && !AndroidTools.Supported(usb[2]),
           "Explicit control, no legacy wireless transport");
    Expect(AndroidTools.Supported(new AndroidTarget("adb-unit._adb-tls-connect._tcp","Phone","device",true)), "Secure discovery target");
    try { AndroidTools.MirrorArguments(usb[1],true); Expect(false, "unauthorized phone refused"); }
    catch (InvalidOperationException) { }
    Console.WriteLine("[Test] EngineProtocol framing, round-trip, and bounds validation...");
    using (var ms = new MemoryStream())
    using (var writeLock = new SemaphoreSlim(1, 1))
    {
        var cmd = new EngineCommand(EngineProtocol.Version, "StartAirPlay",
            AirPlay: s.ToAirPlayStartDto(loopbackOnly: true));
        await EngineProtocol.WriteAsync(ms, cmd, writeLock, CancellationToken.None);
        ms.Position = 0;
        var parsed = await EngineProtocol.ReadAsync<EngineCommand>(ms, CancellationToken.None);
        Expect(parsed is not null && parsed.Type == "StartAirPlay" && parsed.AirPlay is { LoopbackOnly: true }, "EngineCommand round-trip");
        Expect(await EngineProtocol.ReadAsync<EngineCommand>(ms, CancellationToken.None) is null, "Clean EOF returns null");
    }

    using (var badStream = new MemoryStream())
    {
        var badHeader = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(badHeader, 1024 * 1024); // > 256 KB max
        badStream.Write(badHeader);
        badStream.Position = 0;
        bool threw = false;
        try { await EngineProtocol.ReadAsync<EngineCommand>(badStream, CancellationToken.None); }
        catch (InvalidDataException) { threw = true; }
        Expect(threw, "Oversized IPC frame rejected");
    }

    Console.WriteLine("[Test] NetworkDiagnostics private IPv4 and diagnostics report...");
    Expect(NetworkDiagnostics.IsPrivateIpv4("192.168.1.50"), "192.168/16 is private");
    Expect(NetworkDiagnostics.IsPrivateIpv4("10.0.0.4"), "10/8 is private");
    Expect(NetworkDiagnostics.IsPrivateIpv4("172.16.5.1"), "172.16/12 is private");
    Expect(!NetworkDiagnostics.IsPrivateIpv4("8.8.8.8"), "8.8.8.8 is public");
    Expect(!NetworkDiagnostics.IsPrivateIpv4("not-an-ip"), "invalid IP rejected");

    var cap = MiracastController.InspectCapability();
    var net = NetworkDiagnostics.Inspect(cap.IsSupported, cap.HasExternalConflict);
    Expect(NetworkDiagnostics.PrivateProfilesOnly([1,1]) && !NetworkDiagnostics.PrivateProfilesOnly([0,1]) &&
        !NetworkDiagnostics.PrivateProfilesOnly([2]) && !NetworkDiagnostics.PrivateProfilesOnly([]), "Private profiles only");
    Console.WriteLine("Private LAN eligible: " + NetworkDiagnostics.CanReceive());
    s.DisplayName = "Untrusted sender";
    string report = NetworkDiagnostics.BuildDiagnosticsReport(s, net, "fe80::1234", "192.168.7.8", "1.0.0");
    Expect(!report.Contains("Untrusted sender") && !report.Contains("fe80::") && !report.Contains("192.168.7."), "Diagnostics omit raw identifiers");
    Expect(report.Contains("MirrorDeck Diagnostics", StringComparison.Ordinal) &&
           report.Contains("Miracast:", StringComparison.Ordinal), "Diagnostics report formatted");
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}

if (failures == 0)
{
    Console.WriteLine("ALL C# UNIT TESTS PASSED.");
    return 0;
}
Console.Error.WriteLine($"C# UNIT TESTS FAILED ({failures} failure(s)).");
return 1;
