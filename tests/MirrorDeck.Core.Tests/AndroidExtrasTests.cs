using MirrorDeck.Core;

internal static class AndroidExtrasTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        TestHistoryAndAutoReconnect();
        Console.WriteLine("AndroidExtrasTests (N1 history & auto-reconnect) passed.");
    }

    private static void TestHistoryAndAutoReconnect()
    {
        var dir = Directory.CreateTempSubdirectory("md-n1-hist-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var s = store.Load();
            Check(!s.AutoReconnectKnownAndroid, "AutoReconnectKnownAndroid should default false");
            s.AutoReconnectKnownAndroid = true;
            store.Save(s);
            Check(store.Load().AutoReconnectKnownAndroid, "AutoReconnectKnownAndroid did not persist");

            var history = new SessionHistory(dir.FullName);
            history.Add("Android USB", "Pixel\n8\tPro");
            var read = history.Read();
            Check(read.Count == 1 && read[0].DeviceName == "Pixel8Pro", "Sanitized DeviceName mismatch");

            var tracker = new AutoReconnectTracker();
            var knownPhone = new AndroidTarget("KNOWN-1", "Pixel 8", "device", false);
            var blockedPhone = new AndroidTarget("BLOCKED-1", "Old Phone", "device", false);
            var known = new List<TrustedDevice>
            {
                new() { DeviceId = knownPhone.LocalId, Name = "Pixel 8", Mode = ReceiverMode.AndroidUsb, Blocked = false },
                new() { DeviceId = blockedPhone.LocalId, Name = "Old Phone", Mode = ReceiverMode.AndroidUsb, Blocked = true }
            };
            var detected = new List<AndroidTarget>
            {
                knownPhone,
                new("UNKNOWN-1", "Guest Phone", "device", false),
                blockedPhone,
                new("UNAUTH-1", "Pixel 7", "unauthorized", false)
            };

            var first = tracker.SelectCandidates(detected, known, []);
            Check(first.Count == 1 && first[0].Serial == "KNOWN-1", "Expected only non-blocked authorized known target");

            // While still plugged in, do not re-trigger (avoids loop after disconnect).
            var second = tracker.SelectCandidates(detected, known, []);
            Check(second.Count == 0, "Auto-reconnect should not loop while device stays plugged in");

            // Disappears then comes back -> re-arms cleanly.
            Check(tracker.SelectCandidates([], known, []).Count == 0, "Empty scan mismatch");
            var third = tracker.SelectCandidates([new("KNOWN-1", "Pixel 8", "device", false)], known, []);
            Check(third.Count == 1 && third[0].Serial == "KNOWN-1", "Auto-reconnect did not re-arm after disconnect");
        }
        finally { dir.Delete(true); }
    }
}
