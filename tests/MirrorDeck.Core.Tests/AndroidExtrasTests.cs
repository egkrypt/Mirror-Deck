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
        TestQrCodeAndWirelessPairing().GetAwaiter().GetResult();
        TestFileTransferClassification().GetAwaiter().GetResult();
        TestClipboardSyncAndPush().GetAwaiter().GetResult();
        TestScreenAndPowerFlags();
        TestVirtualDisplayAndStartApp();
        TestKeyMappingProfilesAndMath();
        Console.WriteLine("AndroidExtrasTests (N1..N7) passed.");
    }

    private static void TestKeyMappingProfilesAndMath()
    {
        var dir = Directory.CreateTempSubdirectory("md-n7-km-");
        try
        {
            var settings = new SettingsStore(dir.FullName).Load();
            Check(!settings.KeyMappingEnabled && string.IsNullOrEmpty(settings.ActiveKeyMapId),
                "KeyMappingEnabled must default off");

            var parsedSize = KeyMappingMath.ParseWmSize("Physical size: 1080x2400\nOverride size: 1280x720");
            Check(parsedSize == (1280, 720), "Override wm size should win over Physical size");

            var tap = KeyMappingMath.ResolveTapPixels(new KeyMapBinding("W", 0.5, 0.25, "Up"), 1280, 720);
            Check(tap.X is >= 638 and <= 640 && tap.Y is >= 179 and <= 181, $"Unexpected tap pixel ({tap.X},{tap.Y})");

            var kmStore = new KeyMappingStore(dir.FullName);
            var profile = new KeyMappingProfile(1, "shooter-1", "FPS Layout", "com.example.fps", [
                new("W", 0.2, 0.7, "Move"),
                new("Space", 0.85, 0.8, "Jump")
            ]);
            Check(kmStore.Save(profile).Count == 0, "Valid keymap profile failed to save");
            var loaded = kmStore.LoadAll();
            Check(loaded.Count == 1 && loaded[0].Bindings.Count == 2, "Keymap store load mismatch");

            var badProfile = profile with { Bindings = [new("W", 0.5, 0.5), new("W", 0.1, 0.1)] };
            Check(badProfile.Validate().Count > 0, "Duplicate key binding must be rejected");
            Check(kmStore.Delete("shooter-1") && kmStore.LoadAll().Count == 0, "Keymap delete failed");
        }
        finally { dir.Delete(true); }
    }

    private static void TestVirtualDisplayAndStartApp()
    {
        Check(AndroidLaunchValidators.IsValidVirtualDisplaySpec(""), "Empty virtual display should mean default");
        Check(AndroidLaunchValidators.IsValidVirtualDisplaySpec("1920x1080/320"), "WxH/dpi rejected");
        Check(AndroidLaunchValidators.IsValidVirtualDisplaySpec("/240"), "/dpi rejected");
        Check(!AndroidLaunchValidators.IsValidVirtualDisplaySpec("100x100"), "Too-small virtual display accepted");
        Check(!AndroidLaunchValidators.IsValidVirtualDisplaySpec("1920x1080;rm"), "Injection string accepted");

        Check(AndroidLaunchValidators.IsValidAppQuery("org.mozilla.firefox"), "Valid package rejected");
        Check(AndroidLaunchValidators.IsValidAppQuery("+?settings"), "Valid scrcpy prefix query rejected");
        Check(!AndroidLaunchValidators.IsValidAppQuery("app with space"), "Space in app query accepted");

        var target = new AndroidTarget("SER-1", "Pixel 8", "device", false);
        var bare = (CastRequest.From(new AppSettings(), target, false) with { NewDisplay = "", StartApp = "?firefox" }).Arguments();
        Check(bare.Contains("--new-display") && bare.Contains("--start-app=?firefox"), "Expected bare --new-display & --start-app");

        var sized = (CastRequest.From(new AppSettings(), target, false) with { NewDisplay = "1280x720/240", StartApp = "org.mozilla.firefox" }).Arguments();
        Check(sized.Contains("--new-display=1280x720/240") && sized.Contains("--start-app=org.mozilla.firefox"), "Expected sized --new-display");
    }

    private static void TestScreenAndPowerFlags()
    {
        var dir = Directory.CreateTempSubdirectory("md-n5-flags-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            var loaded = store.Load();
            Check(!loaded.AndroidTurnScreenOff && !loaded.AndroidStayAwake, "N5 flags should default false");
            loaded.AndroidTurnScreenOff = true;
            loaded.AndroidStayAwake = true;
            store.Save(loaded);
            var reloaded = store.Load();
            Check(reloaded.AndroidTurnScreenOff && reloaded.AndroidStayAwake, "N5 flags did not persist");

            var target = new AndroidTarget("SER-1", "Pixel 8", "device", false);
            var plain = CastRequest.From(new AppSettings(), target, false).Arguments();
            Check(!plain.Contains("--turn-screen-off") && !plain.Contains("--stay-awake"), "Default should omit N5 flags");

            var enabled = (CastRequest.From(new AppSettings(), target, false) with { TurnScreenOff = true, StayAwake = true }).Arguments();
            Check(enabled.Contains("--turn-screen-off") && enabled.Contains("--stay-awake"), "N5 flags missing from scrcpy args");
        }
        finally { dir.Delete(true); }
    }

    private static async Task TestClipboardSyncAndPush()
    {
        var dir = Directory.CreateTempSubdirectory("md-n4-clip-");
        try
        {
            var store = new SettingsStore(dir.FullName);
            Check(store.Load().AndroidClipboardSync, "AndroidClipboardSync should default true");

            var target = new AndroidTarget("SER-1", "Pixel 8", "device", false);
            var defaultArgs = CastRequest.From(new AppSettings(), target, false).Arguments();
            Check(!defaultArgs.Contains("--no-clipboard-autosync"), "Default clipboard sync must not disable autosync");
            var offArgs = (CastRequest.From(new AppSettings(), target, false) with { ClipboardSync = false }).Arguments();
            Check(offArgs.Contains("--no-clipboard-autosync"), "ClipboardSync=false should emit --no-clipboard-autosync");

            string? quoted = AndroidClipboardHelper.BuildSingleQuotedShellArgument("it's clean & ready");
            Check(quoted == "'it'\\''s clean & ready'", $"Unexpected shell escaping: {quoted}");
            Check(AndroidClipboardHelper.BuildSingleQuotedShellArgument("") == null, "Empty clipboard text should return null");

            var fake = new FakeTransferRunner();
            var discovery = new Discovery(new Tools("adb", "scrcpy"), fake, () => true);
            await discovery.PushClipboardTextAsync(target, "hello phone", default);
            Check(fake.LastArgs != null && fake.LastArgs.Any(a => a.Contains("cmd clipboard set-text 'hello phone'")),
                "PushClipboardTextAsync did not invoke cmd clipboard set-text");
        }
        finally { dir.Delete(true); }
    }

    private static async Task TestFileTransferClassification()
    {
        var dir = Directory.CreateTempSubdirectory("md-n3-xfer-");
        try
        {
            string doc = Path.Combine(dir.FullName, "my;doc file.pdf");
            await File.WriteAllTextAsync(doc, "pdf");
            string apk = Path.Combine(dir.FullName, "sample.APK");
            await File.WriteAllTextAsync(apk, "apk");
            string missing = Path.Combine(dir.FullName, "missing.txt");

            Check(AndroidFileTransfer.SanitizeRemoteFileName("bad;name|test?.txt") == "bad_name_test_.txt",
                "Remote filename sanitization failed");

            var batch = AndroidFileTransfer.Classify([doc, apk, dir.FullName, missing]);
            Check(batch.Files.Count == 1 && batch.Files[0].RemotePath == "/sdcard/Download/my_doc file.pdf",
                "Regular file classification/sanitization mismatch");
            Check(batch.Apks.Count == 1 && batch.Apks[0] == apk, "APK classification failed");
            Check(batch.Skipped.Count == 2, "Expected directory and missing path to be skipped");

            var fake = new FakeTransferRunner();
            var discovery = new Discovery(new Tools("adb", "scrcpy"), fake, () => true);
            var target = new AndroidTarget("SER-1", "Pixel 8", "device", false);
            await discovery.PushFileAsync(target, doc, batch.Files[0].RemotePath, default);
            await discovery.InstallApkAsync(target, apk, default);
            Check(fake.PushCalled && fake.InstallCalled, "Discovery push/install did not invoke RunWithTimeout");
        }
        finally { dir.Delete(true); }
    }

    private sealed class FakeTransferRunner : IProcessRunner
    {
        public bool PushCalled { get; private set; }
        public bool InstallCalled { get; private set; }
        public IReadOnlyList<string>? LastArgs { get; private set; }

        public Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
            string? input = null, Action<string>? line = null, string? adb = null)
        {
            LastArgs = args;
            return Task.FromResult(new Output(0, ""));
        }

        public Task<Output> RunWithTimeout(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken token)
        {
            if (args.Contains("push") && timeout.TotalSeconds >= 60) PushCalled = true;
            if (args.Contains("install") && timeout.TotalSeconds >= 60)
            {
                InstallCalled = true;
                return Task.FromResult(new Output(0, "Success"));
            }
            return Task.FromResult(new Output(0, ""));
        }
    }

    private static async Task TestQrCodeAndWirelessPairing()
    {
        // Format info sanity check (ISO/IEC 18004 standard check: ECC-M mask 0 == 0x5412)
        Check(QrCodeGenerator.ComputeFormatBits(0) == 0x5412, "QR format bits mask 0 mismatch");

        var (svc, pw) = AdbPairing.GenerateSession();
        Check(svc.StartsWith("studio-", StringComparison.Ordinal) && pw.Length == 12, "Pairing session format invalid");

        string payload = AdbPairing.BuildQrPayload(svc, pw);
        Check(payload == $"WIFI:T:ADB;S:{svc};P:{pw};;", "QR ADB payload format mismatch");

        var matrix = QrCodeGenerator.Encode(payload);
        Check(matrix.GetLength(0) == 33 && matrix.GetLength(1) == 33, "QR matrix dimensions expected 33x33");
        // Verify 7x7 finder corners & dark module (25, 8)
        Check(matrix[0, 0] && matrix[6, 6] && !matrix[1, 1] && matrix[3, 3], "Top-left finder pattern broken");
        Check(matrix[0, 26] && matrix[0, 32] && !matrix[1, 27] && matrix[3, 29], "Top-right finder pattern broken");
        Check(matrix[26, 0] && matrix[32, 0] && !matrix[27, 1] && matrix[29, 3], "Bottom-left finder pattern broken");
        Check(matrix[25, 8], "Fixed QR dark module at (25,8) missing");

        string mdns = $"adb-123\t_adb-tls-connect._tcp\t192.168.1.44:37000\n" +
                      $"{svc}\t_adb-tls-pairing._tcp\t192.168.1.44:41234\n" +
                      $"studio-other\t_adb-tls-pairing._tcp\t8.8.8.8:41234";
        Check(AdbPairing.ParseMdnsPairingEndpoint(mdns, svc) == "192.168.1.44:41234", "Failed to extract private mDNS pairing endpoint");
        Check(AdbPairing.ParseMdnsPairingEndpoint(mdns, "studio-other") == null, "Public IP mDNS pairing endpoint must be rejected");

        var runner = new FakePairingRunner();
        var discovery = new Discovery(new Tools("adb", "scrcpy"), runner, () => true);
        string raw = await discovery.ListMdnsServices(default);
        Check(raw.Contains("_adb-tls-pairing._tcp"), "ListMdnsServices returned unexpected output");
        await discovery.PairQr("192.168.1.44:41234", pw, default);
        Check(runner.LastInput == pw, "PairQr did not pass password over stdin");

        bool rejectedPublic = false;
        try { await discovery.PairQr("8.8.8.8:41234", pw, default); }
        catch (CastException ex) when (ex.Reason == CastError.Unsafe) { rejectedPublic = true; }
        Check(rejectedPublic, "PairQr allowed public IP endpoint");
    }

    private sealed class FakePairingRunner : IProcessRunner
    {
        public string? LastInput { get; private set; }
        public Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
            string? input = null, Action<string>? line = null, string? adb = null)
        {
            LastInput = input;
            if (args.Contains("mdns"))
                return Task.FromResult(new Output(0, "studio-abc\t_adb-tls-pairing._tcp\t192.168.1.44:41234"));
            if (args.Contains("pair"))
                return Task.FromResult(new Output(0, "Successfully paired to 192.168.1.44:41234"));
            return Task.FromResult(new Output(0, ""));
        }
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
