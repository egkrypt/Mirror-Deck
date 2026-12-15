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

await CastTests.Run();
