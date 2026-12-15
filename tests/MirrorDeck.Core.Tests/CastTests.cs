using MirrorDeck.Core;

internal static class CastTests
{
    internal static async Task Run()
    {
        static void Must(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Casting contract failed");
        }

        var profiles = Headset.Profiles;
        Must(profiles.Count == 11 && profiles.Select(p => p.Id).Distinct().Count() == profiles.Count);
        Must(Headset.Detect("Quest_3S")?.Id == "quest-3s" && Headset.Detect("Meta Quest 3")?.Id == "quest-3");
        Must(Headset.Detect("PICO 4 Ultra")?.Id == "pico-4-ultra");
        Must(Headset.Detect("Pixel 8") == null && profiles.All(p => p.Steps.Length > 0));
        Must(Headset.ValidCrop("1440:810:20:0") && !Headset.ValidCrop("0:5:1:1") && !Headset.ValidCrop("1440:810:20:0 --control"));
        var settings = new AppSettings();
        settings.ApplyPreset(QualityPreset.Performance);
        var fake = new FakeTools();
        var paths = new Tools("adb", "scrcpy");
        var discovery = new Discovery(paths, fake, () => true);
        fake.Override = "adb-demo._adb-tls-connect._tcp. device model:Phone";
        Must((await discovery.List(default)).Single().Wireless);
        try { await new Discovery(paths, fake, () => false).List(default); throw new Exception(); }
        catch (CastException ex) when (ex.Reason == CastError.Unsafe) {}
        fake.Override = "192.168.1.4:5555 device model:Phone";
        try { await discovery.List(default); throw new Exception(); }
        catch (CastException ex) when (ex.Reason == CastError.PairAgain) {}
        fake.Override = null;
        var device = (await discovery.List(default)).Single();
        Must(await discovery.Battery(device, default) == 71);
        var request = CastRequest.From(settings, device, true) with { Streaming = true, Control = true, Crop = "1440:810:20:0" };
        var engine = new ScrcpyCastEngine(paths, fake, discovery);
        await engine.Verify(default);
        var samples = new List<Readout>();
        await engine.Cast(request, samples.Add, default);
        var args = fake.Casts.Single();
        Must(args.Contains("--no-control") && args.Contains("--window-title=VR Deck – Cast") && args.Contains("--always-on-top"));
        Must(args.Contains("--video-buffer=0") && args.Contains("--crop=1440:810:20:0") && args.Contains("6M"));
        Must(samples.Any(x => x.Fps == 58));
        Must(Discovery.Error("device unauthorized", 1) == CastError.Unauthorized);
        Must(Discovery.Error("device offline", 1) == CastError.Offline && Discovery.Error("device busy", 1) == CastError.Busy);
        Must(Discovery.Error("no device", 1) == CastError.Missing);
        Must(!Discovery.PrivateAddress("8.8.8.8") && !Discovery.PrivateAddress("127.0.0.1") && Discovery.PrivateAddress("192.168.0.3"));
        await discovery.Pair("192.168.1.9:4242", "896123", default);
        try { await discovery.Pair("8.8.8.8:4242", "896123", default); throw new Exception(); }
        catch (CastException e) when (e.Reason == CastError.Unsafe) {}
        var wifi = await discovery.Wireless(device, default);
        Must(wifi.Wireless && discovery.Temporary);
        fake.SkipFrames = true;
        var adaptive = request with { Target = wifi, Auto = true };
        await engine.Cast(adaptive, samples.Add, default);
        Must(fake.Casts.Count == 3 && fake.Casts.Last().Contains("--max-fps=30") &&
            fake.Casts.Last().Contains("4M") && samples.Any(x => x.Reduced));
        await engine.Cast(adaptive with { Recording = "local file.mp4" }, samples.Add, default);
        Must(fake.Casts.Count == 4 && fake.Casts.Last().Contains("--record=local file.mp4"));
        await discovery.Restore();
        Must(!discovery.Temporary && fake.Usb);
        fake.Authorized = false;
        try { await engine.Cast(request, samples.Add, default); throw new Exception(); }
        catch (CastException e) when (e.Reason == CastError.Unauthorized) {}
        Must(fake.Casts.Count == 4);
        var real = Environment.GetEnvironmentVariable("MD_SCRCPY_TEST");
        if (!string.IsNullOrEmpty(real))
            await new ScrcpyCastEngine(new(Path.Combine(Path.GetDirectoryName(real)!, "adb.exe"), real),
                new ProcessRunner(_ => {}), discovery).Verify(default);
        Console.WriteLine("Profiles, fake adb, scrcpy argument boundaries, PIN stdin, USB restore and casting errors passed.");
    }

    private sealed class FakeTools : IProcessRunner
    {
        internal readonly List<IReadOnlyList<string>> Casts = [];
        internal bool Usb, SkipFrames;
        internal string? Override;
        internal bool Authorized = true;
        private bool wireless;
        public Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
            string? input = null, Action<string>? line = null, string? adb = null)
        {
            string result = "";
            if (args.Contains("--help"))
                result = "--video-bit-rate --max-size --max-fps --video-codec --video-buffer --no-audio --print-fps --crop --serial --no-control --window-title --window-borderless --window-width --window-height --always-on-top --record";
            else if (args.Contains("devices"))
                result = Override ?? "Q10001 " + (Authorized ? "device" : "unauthorized") + " model:Quest_3S\n" +
                    (wireless ? "192.168.1.9:5555 device model:Quest_3S" : "");
            else if (args.Contains("pair"))
            {
                if (input != "896123" || args.Contains(input)) throw new Exception();
                result = "Successfully paired";
            }
            else if (args.Contains("battery")) result = "level: 71";
            else if (args.Contains("route")) result = "default dev wlan0 src 192.168.1.9";
            else if (args.Contains("getprop")) result = "Q10001";
            else if (args.Contains("tcpip")) wireless = true;
            else if (args.Contains("connect")) result = "connected to 192.168.1.9:5555";
            else if (args.Contains("usb")) Usb = true;
            else if (line != null)
            {
                Casts.Add(args);
                line("58 fps");
                if (SkipFrames)
                    for (int i = 0; i < 3; i++) line("30 fps (+8 frames skipped)");
                token.ThrowIfCancellationRequested();
            }
            return Task.FromResult(new Output(0, result));
        }
    }
}
