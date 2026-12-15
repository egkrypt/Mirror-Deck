using MirrorDeck.Core;

static class ReceiverOptionsTests
{
    public static void Run()
    {
        TestPowerAwakeGuard();
        TestAudioOnlyAirPlay();
        TestDisplayProfile();
        TestDisplayNameNormalization();
        TestAccessPolicy();
        TestAndroidAudioModes();
        TestAutostartCommand();
        TestMonitorPlacementAndCastWindowOrigin();
        TestUpdateConsentDefaults();
        Console.WriteLine("ReceiverOptions (R1+) tests passed.");
    }

    private static void TestPowerAwakeGuard()
    {
        var calls = new List<bool>();
        using var guard = new PowerAwakeGuard(calls.Add);
        Check(!guard.IsAwake && calls.Count == 0);

        // Disabled by default -> active sessions do not trigger SetAwake(true)
        guard.SetActiveSessions(1);
        Check(!guard.IsAwake && calls.Count == 0);

        // Enabling while session active transitions cleanly once
        guard.SetEnabled(true);
        Check(guard.IsAwake && calls.Count == 1 && calls[0]);

        // Duplicate session updates do not re-trigger
        guard.SetActiveSessions(2);
        Check(guard.IsAwake && calls.Count == 1);

        // Disabling mid-session releases sleep lock immediately
        guard.SetEnabled(false);
        Check(!guard.IsAwake && calls.Count == 2 && !calls[1]);

        // Re-enable then drop sessions to 0
        guard.SetEnabled(true);
        Check(guard.IsAwake && calls.Count == 3 && calls[2]);
        guard.SetActiveSessions(0);
        Check(!guard.IsAwake && calls.Count == 4 && !calls[3]);

        // Dispose while awake restores sleep state
        guard.SetActiveSessions(1);
        Check(guard.IsAwake && calls.Count == 5 && calls[4]);
        guard.Dispose();
        Check(!guard.IsAwake && calls.Count == 6 && !calls[5]);
        guard.Dispose();
        Check(calls.Count == 6);

        // SettingsStore default and round-trip
        var dir = Directory.CreateTempSubdirectory("md-r1-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(s.KeepAwakeDuringSessions);
            s.KeepAwakeDuringSessions = false;
            store.Save(s);
            Check(!store.Load().KeepAwakeDuringSessions);
        }
        finally { dir.Delete(true); }
    }

    private static void TestAudioOnlyAirPlay()
    {
        var s = new AppSettings { AirPlayEnabled = false, AirPlayAudioOnlyEnabled = true };
        var audioOnlyDto = s.ToAirPlayStartDto();
        Check(!audioOnlyDto.AllowMirroring && audioOnlyDto.AllowAudioOnly && s.IsAirPlayReceiverActive);

        s.AirPlayEnabled = true;
        s.AirPlayAudioOnlyEnabled = false;
        var mirrorDto = s.ToAirPlayStartDto();
        Check(mirrorDto.AllowMirroring && mirrorDto.AllowAudioOnly && s.IsAirPlayReceiverActive);

        s.AirPlayEnabled = true;
        s.AirPlayAudioOnlyEnabled = true;
        var bothDto = s.ToAirPlayStartDto();
        Check(bothDto.AllowMirroring && bothDto.AllowAudioOnly);
    }

    private static void TestDisplayProfile()
    {
        var mon144 = new MonitorDescriptor(@"\\.\DISPLAY1", "Display 1", 0, 0, 3840, 2160, 0, 0, 3840, 2110, 144, true);
        Check(DisplayProfile.ResolveAdvertisedDisplay(true, mon144, 1920, 1080, 30) == (3840, 2160, 60));

        var mon1440 = new MonitorDescriptor(@"\\.\DISPLAY2", "Display 2", -2560, 0, 2560, 1440, -2560, 0, 2560, 1400, 60, false);
        Check(DisplayProfile.ResolveAdvertisedDisplay(true, mon1440, 1280, 720, 30) == (2560, 1440, 60));

        var mon30 = new MonitorDescriptor(@"\\.\DISPLAY3", "Display 3", 0, 0, 1920, 1080, 0, 0, 1920, 1040, 30, false);
        Check(DisplayProfile.ResolveAdvertisedDisplay(true, mon30, 1280, 720, 60) == (1920, 1080, 30));

        // Manual override when auto-match is false ignores monitor size/refresh
        Check(DisplayProfile.ResolveAdvertisedDisplay(false, mon144, 1920, 1080, 30) == (1920, 1080, 30));
        // Null monitor falls back safely to configured size/refresh
        Check(DisplayProfile.ResolveAdvertisedDisplay(true, null, 1920, 1080, 60) == (1920, 1080, 60));

        // SettingsStore default and round-trip
        var dir = Directory.CreateTempSubdirectory("md-r3-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(s.AutoAdvertisedDisplay);
            s.AutoAdvertisedDisplay = false;
            store.Save(s);
            Check(!store.Load().AutoAdvertisedDisplay);
        }
        finally { dir.Delete(true); }
    }

    private static void TestDisplayNameNormalization()
    {
        Check(AppSettings.NormalizeDisplayName("  Studio PC  ", "Fallback") == "Studio PC");
        Check(AppSettings.NormalizeDisplayName("Desk\r\nName\t1", "Fallback") == "DeskName1");
        Check(AppSettings.NormalizeDisplayName("   ", "LivingRoom") == "LivingRoom");
        Check(AppSettings.NormalizeDisplayName(new string('A', 80), "Fallback").Length == 63);
    }

    private static void TestAccessPolicy()
    {
        Check(AccessPolicy.Evaluate(isBlocked: true, isTrusted: true, allowListOnly: false, askEveryTime: false) == AccessDecision.DenyBlocked);
        Check(AccessPolicy.Evaluate(isBlocked: false, isTrusted: false, allowListOnly: true, askEveryTime: false) == AccessDecision.DenyNotAllowed);
        Check(AccessPolicy.Evaluate(isBlocked: false, isTrusted: true, allowListOnly: true, askEveryTime: false) == AccessDecision.Allow);
        Check(AccessPolicy.Evaluate(isBlocked: false, isTrusted: true, allowListOnly: true, askEveryTime: true) == AccessDecision.Prompt);
        Check(AccessPolicy.Evaluate(isBlocked: false, isTrusted: false, allowListOnly: false, askEveryTime: false) == AccessDecision.Prompt);
    }

    private static void TestAndroidAudioModes()
    {
        var device = new AndroidTarget("SER999", "Pixel 9", "device", false);
        var std = new CastRequest(device, false, 1920, 60, 12, 50, "h264", Audio: true, AudioMode: AndroidAudioMode.DeviceOutput).Arguments();
        Check(!std.Contains("--no-audio") && !std.Contains("--audio-dup") && !std.Contains("--audio-source=mic"));

        var dup = new CastRequest(device, false, 1920, 60, 12, 50, "h264", Audio: true, AudioMode: AndroidAudioMode.PhoneAndPc).Arguments();
        Check(!dup.Contains("--no-audio") && dup.Contains("--audio-dup") && !dup.Contains("--audio-source=mic"));

        var mic = new CastRequest(device, false, 1920, 60, 12, 50, "h264", Audio: true, AudioMode: AndroidAudioMode.Microphone).Arguments();
        Check(!mic.Contains("--no-audio") && mic.Contains("--audio-source=mic") && !mic.Contains("--audio-dup"));

        var muted = new CastRequest(device, false, 1920, 60, 12, 50, "h264", Audio: false, AudioMode: AndroidAudioMode.PhoneAndPc).Arguments();
        Check(muted.Contains("--no-audio") && !muted.Contains("--audio-dup") && !muted.Contains("--audio-source=mic"));
    }

    private static void TestAutostartCommand()
    {
        Check(AppSettings.BuildAutostartCommand(@"C:\Program Files\MirrorDeck\MirrorDeck.App.exe", true) ==
              "\"C:\\Program Files\\MirrorDeck\\MirrorDeck.App.exe\" --minimized");
        Check(AppSettings.BuildAutostartCommand(@"C:\Program Files\MirrorDeck\MirrorDeck.App.exe", false) ==
              "\"C:\\Program Files\\MirrorDeck\\MirrorDeck.App.exe\"");

        var dir = Directory.CreateTempSubdirectory("md-r7-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(!s.StartWithWindows && s.StartMinimized);
            s.StartWithWindows = true;
            s.StartMinimized = false;
            store.Save(s);
            var reloaded = store.Load();
            Check(reloaded.StartWithWindows && !reloaded.StartMinimized);
        }
        finally { dir.Delete(true); }
    }

    private static void TestMonitorPlacementAndCastWindowOrigin()
    {
        var primary = new MonitorDescriptor(@"\\.\DISPLAY1", "Display 1", 0, 0, 1920, 1080, 0, 0, 1920, 1040, 60, true);
        Check(DisplayProfile.ComputeWindowOrigin(primary, 960, 600) == (480, 220));

        // Secondary monitor to the left (negative X) centers properly
        var secondary = new MonitorDescriptor(@"\\.\DISPLAY2", "Display 2", -2560, 0, 2560, 1440, -2560, 0, 2560, 1400, 60, false);
        Check(DisplayProfile.ComputeWindowOrigin(secondary, 960, 600) == (-1760, 400));

        // Oversized window clamps to monitor work-area top-left
        Check(DisplayProfile.ComputeWindowOrigin(primary, 2400, 1400) == (0, 0));

        var device = new AndroidTarget("SER888", "Pixel 9", "device", false);
        var args = new CastRequest(device, false, 1920, 60, 12, 50, "h264", WindowX: -1760, WindowY: 400).Arguments();
        Check(args.Contains("--window-x=-1760") && args.Contains("--window-y=400"));

        var dir = Directory.CreateTempSubdirectory("md-r8-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(s.TargetMonitor == string.Empty);
            s.TargetMonitor = @"\\.\DISPLAY2";
            store.Save(s);
            Check(store.Load().TargetMonitor == @"\\.\DISPLAY2");
        }
        finally { dir.Delete(true); }
    }

    private static void TestUpdateConsentDefaults()
    {
        var dir = Directory.CreateTempSubdirectory("md-r9-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(!s.AutoCheckUpdates && !s.UpdateCheckPrompted);
            Check(string.IsNullOrEmpty(s.LastSeenWhatsNewVersion));
            s.UpdateCheckPrompted = true;
            s.AutoCheckUpdates = true;
            s.LastSeenWhatsNewVersion = "1.2.0-beta.1";
            store.Save(s);
            var reloaded = store.Load();
            Check(reloaded.UpdateCheckPrompted && reloaded.AutoCheckUpdates &&
                reloaded.LastSeenWhatsNewVersion == "1.2.0-beta.1");
        }
        finally { dir.Delete(true); }
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("ReceiverOptions test assertion failed");
    }
}
