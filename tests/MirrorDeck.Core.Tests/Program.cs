using MirrorDeck.Core;

static void Check(bool condition)
{
    if (!condition) throw new Exception("Assertion failed");
}

var folder = Directory.CreateTempSubdirectory("md-test-");
try
{
    var store = new SettingsStore(folder.FullName);
    File.WriteAllText(store.SettingsPath, """{"DisplayName":"Desk","Theme":"Light","ForceSoftwareDecode":true,"AudioVolume":0.42,"RequireApproval":false}""");
    var settings = store.Load();
    Check(settings.DisplayName == "Desk" && settings.Theme == ThemePreference.Light && !settings.ForceSoftwareDecode && settings.RequireApproval);
    settings.ApplyPreset(QualityPreset.Quality);
    store.Save(settings);
    Check(store.Load().AudioVolume == .42f && store.Load().MaxHeight == 1440);
    var devices = AdbDevices.ParseDevices("ABC device model:Test_Phone\n-bad device\nB unauthorized");
    Check(devices.Count == 2 && devices.First().Model == "Test Phone" && !devices.Last().Authorized);
    var sorted = DeviceList.Sorted([new() { DeviceId = "A" }, new() { DeviceId = "B" }], new HashSet<string> { "B" });
    Check(sorted.First().DeviceId == "B");
}
finally { folder.Delete(true); }
Console.WriteLine("Core migration, discovery, ordering and presets passed.");

SettingsTests.Run();
ThemeTests.Run();
CustomizeTests.Run();
LogTests.Run();
HotkeyTests.Run();
TrayTests.Run();
ConnectionDiagnosticsTests.Run();
MediaPathsTests.Run();
ViewerToolsTests.Run();
ReceiverOptionsTests.Run();
SessionTests.Run();
MultiDeviceTests.Run();
AndroidExtrasTests.Run();
CameraTests.Run();
await CastTests.Run();

Release[] releases = [
    new("v2.0.0", true, false, []),
    new("v1.2.0-beta.2", false, true, []),
    new("v1.2.0", false, false, [new("MirrorDeck-1.2.0-Setup.exe", "uploaded", 500, "sha256:" + new string('a', 64))]),
    new("v1.2.0/evil", false, false, [])
];
Check(UpdateService.Select(releases, false)?.Setup?.Name == "MirrorDeck-1.2.0-Setup.exe");
Check(UpdateService.Select(releases, true)?.Tag == "v1.2.0");
Check(UpdateService.Select(releases.Where(r => r.Prerelease), true)?.Tag == "v1.2.0-beta.2");
Check(UpdateService.Select(releases.Where(r => r.Prerelease), false) == null);
Check(UpdateService.Select([new("v" + UpdateService.Current, false, true, [])], true) == null);
Check(UpdateService.Select([new("v1.1.0-beta.1", false, true, [])], true) == null);
Console.WriteLine("Stable, beta, draft and invalid update filtering passed.");
