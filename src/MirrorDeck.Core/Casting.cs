using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public enum AndroidAudioMode
{
    DeviceOutput = 0,
    PhoneAndPc = 1,
    Microphone = 2
}

public sealed record CastRequest(AndroidTarget Target, bool Headset, int MaxSize, int Fps, int Mbps, int Buffer,
    string Codec, bool Control = false, bool Audio = false, string? Crop = null, bool Streaming = false,
    bool Auto = false, string? Recording = null, bool Pin = false, int StreamWidth = 1280, int StreamHeight = 720,
    AndroidAudioMode AudioMode = AndroidAudioMode.DeviceOutput, int? WindowX = null, int? WindowY = null,
    int Rotation = 0, bool ClipboardSync = true, bool TurnScreenOff = false, bool StayAwake = false,
    string? NewDisplay = null, string? StartApp = null)
{
    public static CastRequest From(AppSettings settings, AndroidTarget device, bool headset)
    {
        var (streamW, streamH) = CleanFeedOptions.NormalizeResolution(settings.CleanFeedWidth, settings.CleanFeedHeight);
        return new(device, headset, Math.Clamp(settings.MaxWidth, 640, 3840), Math.Clamp(settings.MaxFps, 15, 60),
            Math.Clamp(settings.VideoMbps, 1, 100), Math.Clamp(settings.VideoBufferMs, 0, 500),
            settings.AllowH265 ? "h265" : "h264", StreamWidth: streamW, StreamHeight: streamH);
    }

    public static CastRequest FromPreset(AppSettings baseSettings, QualityPreset preset, AndroidTarget device, bool headset)
    {
        var cloned = new AppSettings
        {
            MaxWidth = baseSettings.MaxWidth,
            MaxHeight = baseSettings.MaxHeight,
            MaxFps = baseSettings.MaxFps,
            VideoMbps = baseSettings.VideoMbps,
            VideoBufferMs = baseSettings.VideoBufferMs,
            AllowH265 = baseSettings.AllowH265,
            LowLatency = baseSettings.LowLatency,
            Scaling = baseSettings.Scaling,
            AirPlayAudioBufferMs = baseSettings.AirPlayAudioBufferMs,
            CleanFeedWidth = baseSettings.CleanFeedWidth,
            CleanFeedHeight = baseSettings.CleanFeedHeight,
            Preset = baseSettings.Preset
        };
        if (preset != QualityPreset.Custom)
            cloned.ApplyPreset(preset);
        return From(cloned, device, headset);
    }

    public string[] Arguments()
    {
        if (!Target.Authorized) throw new CastException(CastError.Unauthorized);
        if (Crop != null && !MirrorDeck.Core.Headset.ValidCrop(Crop)) throw new CastException(CastError.Crop);
        if (Codec is not ("h264" or "h265") || MaxSize is < 640 or > 3840 || Fps is < 15 or > 60 ||
            Mbps is < 1 or > 100 || Buffer is < 0 or > 500 || Rotation is not (0 or 90 or 180 or 270))
            throw new ArgumentOutOfRangeException();
        if (NewDisplay != null && !AndroidLaunchValidators.IsValidVirtualDisplaySpec(NewDisplay))
            throw new ArgumentOutOfRangeException(nameof(NewDisplay));
        if (!string.IsNullOrEmpty(StartApp) && !AndroidLaunchValidators.IsValidAppQuery(StartApp))
            throw new ArgumentOutOfRangeException(nameof(StartApp));
        var args = new List<string>
        {
            "--serial=" + Target.Serial, "--window-title=" + (Headset ? "VR Deck – Cast" :
                Streaming ? CleanFeedOptions.WindowTitle(Target.Model) :
                Control ? "Mirror Deck · PC is controlling this device" : "Mirror Deck · View only"),
            "-m", MaxSize.ToString(), "--max-fps=" + Fps, "-b", Mbps + "M", "--video-codec=" + Codec,
            "--video-buffer=" + Buffer, "--print-fps"
        };
        if (Headset || !Control) args.Add("--no-control");
        else args.AddRange(["--keyboard=sdk", "--mouse=sdk", "--shortcut-mod=lalt"]);
        if (!Audio) args.Add("--no-audio");
        else if (AudioMode == AndroidAudioMode.PhoneAndPc) args.Add("--audio-dup");
        else if (AudioMode == AndroidAudioMode.Microphone) args.Add("--audio-source=mic");
        if (Crop != null) args.Add("--crop=" + Crop);
        if (Rotation != 0) args.Add("--display-orientation=" + Rotation);
        if (!ClipboardSync) args.Add("--no-clipboard-autosync");
        if (TurnScreenOff) args.Add("--turn-screen-off");
        if (StayAwake) args.Add("--stay-awake");
        if (NewDisplay != null)
            args.Add(string.IsNullOrWhiteSpace(NewDisplay) ? "--new-display" : "--new-display=" + NewDisplay.Trim());
        if (!string.IsNullOrWhiteSpace(StartApp))
            args.Add("--start-app=" + StartApp.Trim());
        if (Streaming) args.AddRange(["--window-borderless", $"--window-width={StreamWidth}", $"--window-height={StreamHeight}"]);
        if (Streaming || Pin) args.Add("--always-on-top");
        if (WindowX.HasValue && WindowY.HasValue)
            args.AddRange([$"--window-x={WindowX.Value}", $"--window-y={WindowY.Value}"]);
        if (Recording != null) args.Add("--record=" + Recording);
        return args.ToArray();
    }
}

public record Readout(int? Fps, int Mbps, bool Reduced, bool Started = false);
public interface ICastEngine
{
    Task Verify(CancellationToken token);
    Task Cast(CastRequest request, Action<Readout> progress, CancellationToken token);
}

public sealed class ScrcpyCastEngine(Tools tools, IProcessRunner runner, Discovery discovery) : ICastEngine
{
    private string? help;
    public async Task Verify(CancellationToken token)
    {
        var result = await runner.Run(tools.Scrcpy, ["--help"], token, adb: tools.Adb);
        if (result.Exit != 0 || !result.Text.Contains("--video-bit-rate") || !result.Text.Contains("--max-size"))
            throw new CastException(CastError.Version);
        help = result.Text;
    }

    public Task Cast(CastRequest request, Action<Readout> progress, CancellationToken token) =>
        Cast(request, progress, token, null);

    public async Task Cast(CastRequest request, Action<Readout> progress, CancellationToken token,
        Action<System.Diagnostics.Process>? onStarted)
    {
        if (help == null) await Verify(token);
        bool reduced = false;
        int retries = 0;
        while (true)
        {
            await discovery.Require(request.Target, token);
            var args = request.Arguments();
            foreach (var arg in args.Where(a => a.StartsWith("--")))
                if (!help!.Contains(arg.Split('=')[0], StringComparison.Ordinal)) throw new CastException(CastError.Version);
            using var cycle = CancellationTokenSource.CreateLinkedTokenSource(token);
            int dropped = 0;
            bool adjust = false;
            void Line(string line)
            {
                if (line.Contains("Texture:") || line.Contains("Renderer:"))
                    progress(new(null, request.Mbps, reduced, true));
                var fps = Regex.Match(line, @"\b(\d{1,3}) fps\b", RegexOptions.IgnoreCase);
                if (!fps.Success) return;
                progress(new(int.Parse(fps.Groups[1].Value), request.Mbps, reduced, true));
                var skipped = Regex.Match(line, @"\b(\d+) frames? skipped");
                dropped = skipped.Success && int.TryParse(skipped.Groups[1].Value, out var n) && n >= 5 ? dropped + 1 : 0;
                if (!reduced && request.Auto && request.Target.Wireless && dropped >= 3 && request.Recording == null)
                {
                    adjust = true;
                    cycle.Cancel();
                }
            }

            try
            {
                var result = await runner.Run(tools.Scrcpy, args, cycle.Token, null, Line, tools.Adb, onStarted);
                if (result.Exit == 0) return;
                var error = Discovery.Error(result.Text, result.Exit);
                if (error is not (CastError.Offline or CastError.Busy or CastError.Failed) ||
                    request.Recording != null || retries >= 2) throw new CastException(error);
                await Task.Delay(TimeSpan.FromSeconds(1 << retries++), token);
            }
            catch (OperationCanceledException) when (adjust && !token.IsCancellationRequested)
            {
                reduced = true;
                request = request with { Fps = Math.Min(30, request.Fps), Mbps = Math.Max(1, request.Mbps * 2 / 3) };
                progress(new(null, request.Mbps, true));
            }
        }
    }
}
