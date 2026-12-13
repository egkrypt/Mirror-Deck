using System.Text;
using MirrorDeck.Core;
using MirrorDeck.Interop;

namespace MirrorDeck.Engine;

internal static class NativePlayback
{
    internal static unsafe PlaybackResult Play(PlaybackRequest request, EventWaitHandle stop, VideoSettingsDto? settings = null)
    {
        try
        {
            Span<byte> message = stackalloc byte[1024];
            message.Clear();
            MdVideoSettings nativeSettings = settings is not null
                ? MdVideoSettings.FromDto(settings)
                : new MdVideoSettings
                {
                    MaxWidth = 3840,
                    MaxHeight = 2160,
                    MaxFps = 60,
                    AllowH265 = 1,
                    LowLatency = 1,
                    Scaling = (int)ScalingMode.Bicubic,
                    ForceSoftwareDecode = 0,
                    RotationDegrees = 0
                };

            fixed (byte* buffer = message)
            {
                int result = NativeMethods.PlayFile(
                    (nint)request.Window,
                    request.Path,
                    stop.SafeWaitHandle,
                    &nativeSettings,
                    buffer,
                    message.Length);
                int end = message.IndexOf((byte)0);
                return new PlaybackResult(result, Encoding.UTF8.GetString(end >= 0 ? message[..end] : message));
            }
        }
        catch (DllNotFoundException)
        {
            return new(1, "MirrorDeck.Native.dll or one of its dependencies is missing. Run scripts/build-native.ps1.");
        }
        catch (Exception error) when (error is EntryPointNotFoundException or BadImageFormatException)
        {
            return new(1, "The native engine version or architecture does not match MirrorDeck.Engine.");
        }
    }
}
