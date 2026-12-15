using System.Text.Json;
using MirrorDeck.Core;

internal static class SettingsTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        var root = Directory.CreateTempSubdirectory("md-settings-");
        try
        {
            var store = new SettingsStore(root.FullName);
            const string legacy = """{"SettingsVersion":1,"DisplayName":"Desk","Theme":"Light","ForceSoftwareDecode":true,"Unknown":{"legacy":9},"AudioVolume":0.37,"RequireApproval":false}""";
            File.WriteAllText(store.SettingsPath, legacy);
            var settings = store.Load();
            Check(settings.SettingsVersion == 2 && settings.RequireApproval && settings.ForceSoftwareDecode, "Version 1 migration");
            Check(File.ReadAllText(store.SettingsPath) == legacy, "Reading rewrote legacy file");
            const string id = "private-sender-id";
            const ReceiverMode mode = ReceiverMode.AirPlay;
            settings.RememberView(mode, id, new(90, 1, 175));
            settings.RememberView(ReceiverMode.Miracast, id, new(180, 2, 80));
            settings.RememberView(mode, "", new(270, 1, 250));
            store.Save(settings);
            string json = File.ReadAllText(store.SettingsPath);
            using var doc = JsonDocument.Parse(json);
            Check(!json.Contains(id) && doc.RootElement.GetProperty("Devices").EnumerateObject().Count() == 2,
                "Unexpected device data");
            var loaded = store.Load();
            Check(loaded.DisplayName == "Desk" && loaded.AudioVolume == .37f && loaded.Theme == ThemePreference.Light &&
                loaded.Extra!["Unknown"].GetProperty("legacy").GetInt32() == 9, "Lost global or unknown values");
            Check(loaded.ViewFor(mode, id) == new DeviceView(90, 1, 175) &&
                loaded.ViewFor(ReceiverMode.Miracast, id) == new DeviceView(180, 2, 80) &&
                loaded.ViewFor(mode, "another") == new DeviceView(), "View isolation");
            loaded.ForgetView(mode, id);
            store.Save(loaded);
            Check(store.Load().ViewFor(mode, id) == new DeviceView() &&
                store.Load().ViewFor(ReceiverMode.Miracast, id).Zoom == 80, "Forget one");
            loaded.ClearViews();
            store.Save(loaded);
            Check(store.Load().ViewFor(ReceiverMode.Miracast, id) == new DeviceView(), "Forget all");
            Check(new DeviceView(-1, 4, 900).Validated() == new DeviceView(0, 0, 400) &&
                new DeviceView(0, 3, 100).Validated().Fill == 3, "Bounds");
            File.WriteAllText(store.SettingsPath, json.Replace("\"Zoom\": 175", "\"Zoom\": \"bad\""));
            Check(store.Load().ViewFor(mode, id) == new DeviceView() && store.Load().AudioVolume == .37f, "Bad device reset globals");
            const string future = """{"SettingsVersion":100,"DisplayName":"Future","Theme":"FutureTheme"}""";
            File.WriteAllText(store.SettingsPath, future);
            var newer = store.Load();
            Check(newer.SettingsVersion == 100 && newer.DisplayName != "Future", "Future settings were interpreted");
            newer.DisplayName = "Changed";
            store.Save(newer);
            Check(File.ReadAllText(store.SettingsPath) == future, "Future file overwritten");
            Console.WriteLine("Settings migration, device isolation, removal and version checks passed.");
        }
        finally { root.Delete(true); }
    }
}
