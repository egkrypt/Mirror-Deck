using MirrorDeck.Core;

static class ReceiverOptionsTests
{
    public static void Run()
    {
        TestPowerAwakeGuard();
        TestAudioOnlyAirPlay();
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

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("ReceiverOptions test assertion failed");
    }
}
