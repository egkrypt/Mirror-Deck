using MirrorDeck.Core;

internal static class CameraTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        string raw = """
            [server] INFO: List of cameras:
                --camera-id=0    (back, 4032x3024, fps=[15, 30, 60])
                --camera-id=1    (front, 1920x1080, fps=[30])
            """;
        var cams = AndroidCameraTools.ParseCameras(raw);
        Check(cams.Count == 2 && cams[0].Id == "0" && cams[0].Facing == "back" && cams[1].Facing == "front",
            "Failed to parse scrcpy --list-cameras output");
        Check(AndroidCameraTools.IsValidCameraSize("1920x1080") && !AndroidCameraTools.IsValidCameraSize("99x99"),
            "Camera size validator mismatch");

        var target = new AndroidTarget("SER-1", "Pixel 8", "device", false);
        var args = (CastRequest.From(new AppSettings(), target, false) with
        {
            CameraMode = true,
            Control = true,
            CameraFacing = "front",
            CameraSize = "1280x720",
            CameraFps = 30
        }).Arguments();

        Check(args.Contains("--video-source=camera"), "Missing --video-source=camera");
        Check(args.Contains("--camera-facing=front"), "Missing --camera-facing");
        Check(args.Contains("--camera-size=1280x720"), "Missing --camera-size");
        Check(args.Contains("--camera-fps=30"), "Missing --camera-fps");
        Check(args.Contains("--no-control") && !args.Contains("--keyboard=sdk"), "Camera mode must disable touch/keyboard control");
        Check(!args.Contains("-m"), "Camera mode should use --camera-size rather than -m max-size");

        Console.WriteLine("CameraTests (W1 camera parsing & CastRequest flags) passed.");
    }
}
