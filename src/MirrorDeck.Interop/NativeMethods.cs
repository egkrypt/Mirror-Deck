using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MirrorDeck.Core;

namespace MirrorDeck.Interop;

[StructLayout(LayoutKind.Sequential)]
public struct MdVideoSettings
{
    public int MaxWidth;
    public int MaxHeight;
    public int MaxFps;
    public int AllowH265;
    public int LowLatency;
    public int Scaling;
    public int ForceSoftwareDecode;
    public int RotationDegrees;
    public int FillMode;
    public int ZoomPercent;

    public static MdVideoSettings FromDto(VideoSettingsDto dto) => new()
    {
        MaxWidth = dto.MaxWidth,
        MaxHeight = dto.MaxHeight,
        MaxFps = dto.MaxFps,
        AllowH265 = dto.AllowH265 ? 1 : 0,
        LowLatency = dto.LowLatency ? 1 : 0,
        Scaling = (int)dto.Scaling,
        ForceSoftwareDecode = dto.ForceSoftwareDecode ? 1 : 0,
        RotationDegrees = dto.RotationDegrees,
        FillMode = dto.FillMode,
        ZoomPercent = dto.ZoomPercent
    };
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MdAudioSettings
{
    public int Enabled;
    public int Muted;
    public float Volume;
    public fixed byte DeviceId[256];
    public float Balance;
    public int Mono;

    public static MdAudioSettings FromDto(AudioSettingsDto dto)
    {
        var native = new MdAudioSettings
        {
            Enabled = dto.Enabled ? 1 : 0,
            Muted = dto.Muted ? 1 : 0,
            Volume = dto.Volume,
            Balance = dto.Balance,
            Mono = dto.Mono ? 1 : 0
        };
        WriteUtf8Fixed(dto.DeviceId, native.DeviceId, 256);
        return native;
    }

    internal static void WriteUtf8Fixed(string? value, byte* dest, int capacity)
    {
        if (string.IsNullOrEmpty(value))
        {
            dest[0] = 0;
            return;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        int len = Math.Min(bytes.Length, capacity - 1);
        for (int i = 0; i < len; i++) dest[i] = bytes[i];
        dest[len] = 0;
    }

    internal static string ReadUtf8Fixed(byte* src, int capacity)
    {
        int len = 0;
        while (len < capacity && src[len] != 0) len++;
        return len == 0 ? string.Empty : Encoding.UTF8.GetString(src, len);
    }
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MdAirPlayConfig
{
    public MdVideoSettings Video;
    public int PinMode;
    public int AllowAudioOnly;
    public int AllowMirroring;
    public int RequireApproval;
    public int AskEveryTime;
    public int LoopbackOnly;
    public int SuppressDiscovery;
    public ushort RaopPort;
    public ushort MirrorPort;
    public fixed ushort UdpPorts[3];
    public fixed byte BindIpv4[64];
    public int PreferWindowsDnsSd;
    public fixed byte Password[64];

    public static MdAirPlayConfig FromDto(AirPlayStartDto dto)
    {
        var native = new MdAirPlayConfig
        {
            Video = MdVideoSettings.FromDto(dto.Video),
            PinMode = (int)dto.PinMode,
            AllowAudioOnly = dto.AllowAudioOnly ? 1 : 0,
            AllowMirroring = dto.AllowMirroring ? 1 : 0,
            RequireApproval = dto.RequireApproval ? 1 : 0,
            AskEveryTime = dto.AskEveryTime ? 1 : 0,
            LoopbackOnly = dto.LoopbackOnly ? 1 : 0,
            SuppressDiscovery = dto.SuppressDiscovery ? 1 : 0,
            RaopPort = dto.RaopPort,
            MirrorPort = dto.MirrorPort,
            PreferWindowsDnsSd = dto.PreferWindowsDnsSd ? 1 : 0
        };
        if (dto.UdpPorts is { Length: >= 3 })
        {
            native.UdpPorts[0] = dto.UdpPorts[0];
            native.UdpPorts[1] = dto.UdpPorts[1];
            native.UdpPorts[2] = dto.UdpPorts[2];
        }
        MdAudioSettings.WriteUtf8Fixed(dto.BindIpv4, native.BindIpv4, 64);
        MdAudioSettings.WriteUtf8Fixed(dto.Password, native.Password, 64);
        return native;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct MdStats
{
    public int Width;
    public int Height;
    public int Codec;
    public int HardwareDecode;
    public int AudioActive;
    public double FpsReceived;
    public double FpsDisplayed;
    public double BitrateKbps;
    public double DecodeTimeMs;
    public double EstimatedLatencyMs;
    public ulong FramesDecoded;
    public ulong FramesPresented;
    public ulong FramesDropped;
    public ulong BytesReceived;
    public ulong LastFrameChecksum;

    public EngineStatsDto ToDto() => new(
        Width, Height, Codec, HardwareDecode != 0, AudioActive != 0,
        FpsReceived, FpsDisplayed, BitrateKbps, DecodeTimeMs, EstimatedLatencyMs,
        FramesDecoded, FramesPresented, FramesDropped, BytesReceived);
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MdAudioDeviceInfo
{
    public fixed byte Id[256];
    public fixed byte Name[256];
    public int IsDefault;

    public AudioDeviceDto ToDto()
    {
        fixed (byte* idPtr = Id)
        fixed (byte* namePtr = Name)
        {
            return new AudioDeviceDto(
                MdAudioSettings.ReadUtf8Fixed(idPtr, 256),
                MdAudioSettings.ReadUtf8Fixed(namePtr, 256),
                IsDefault != 0);
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MdCallbacks
{
    public delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte*, int, void> OnConnectionRequest;
    public delegate* unmanaged[Cdecl]<nint, byte*, void> OnShowPin;
    public delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte*, void> OnClientRegistered;
    public delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, void> OnSessionStarted;
    public delegate* unmanaged[Cdecl]<nint, int, int, void> OnVideoSizeChanged;
    public delegate* unmanaged[Cdecl]<nint, byte*, int, void> OnSessionEnded;
    public delegate* unmanaged[Cdecl]<nint, int, int, ushort, byte*, void> OnDiscoveryStatus;
    public delegate* unmanaged[Cdecl]<nint, int, byte*, void> OnLog;
    public nint Context;
}

public static unsafe partial class NativeMethods
{
    private const string DllName = "MirrorDeck.Native";

    [LibraryImport(DllName, EntryPoint = "md_get_abi_version")]
    public static partial int GetAbiVersion();

    [LibraryImport(DllName, EntryPoint = "md_init", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Init(string deviceName, string dataDir, MdCallbacks* callbacks);

    [LibraryImport(DllName, EntryPoint = "md_shutdown")]
    public static partial void Shutdown();

    [LibraryImport(DllName, EntryPoint = "md_set_device_name", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int SetDeviceName(string deviceName);

    [LibraryImport(DllName, EntryPoint = "md_attach_surface")]
    public static partial int AttachSurface(nint hwnd);

    [LibraryImport(DllName, EntryPoint = "md_detach_surface")]
    public static partial void DetachSurface();

    [LibraryImport(DllName, EntryPoint = "md_attach_clean_feed")]
    public static partial int AttachCleanFeed(nint hwnd, uint bgRgb);

    [LibraryImport(DllName, EntryPoint = "md_detach_clean_feed")]
    public static partial void DetachCleanFeed();

    [LibraryImport(DllName, EntryPoint = "md_set_video_settings")]
    public static partial int SetVideoSettings(MdVideoSettings* settings);

    [LibraryImport(DllName, EntryPoint = "md_submit_external_texture")]
    public static partial int SubmitExternalTexture(nint sharedHandle, int width, int height);

    [LibraryImport(DllName, EntryPoint = "md_record", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int Record(string path);

    [LibraryImport(DllName, EntryPoint = "md_screenshot", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int Screenshot(string pngPath);

    [LibraryImport(DllName, EntryPoint = "md_set_audio_settings")]
    public static partial int SetAudioSettings(MdAudioSettings* settings);

    [LibraryImport(DllName, EntryPoint = "md_set_audio_buffer_ms")]
    public static partial int SetAudioBufferMs(int milliseconds);

    [LibraryImport(DllName, EntryPoint = "md_list_audio_devices")]
    public static partial int ListAudioDevices(MdAudioDeviceInfo* outDevices, int maxCount, int* outCount);

    [LibraryImport(DllName, EntryPoint = "md_play_file", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int PlayFile(nint hwnd, string path, SafeWaitHandle stopEvent,
                                       MdVideoSettings* settings, byte* message, int capacity);

    [LibraryImport(DllName, EntryPoint = "md_airplay_start")]
    public static partial int AirPlayStart(MdAirPlayConfig* config);

    [LibraryImport(DllName, EntryPoint = "md_airplay_stop")]
    public static partial int AirPlayStop();

    [LibraryImport(DllName, EntryPoint = "md_airplay_is_running")]
    public static partial int AirPlayIsRunning();

    [LibraryImport(DllName, EntryPoint = "md_airplay_get_port")]
    public static partial ushort AirPlayGetPort();

    [LibraryImport(DllName, EntryPoint = "md_airplay_disconnect_client")]
    public static partial int AirPlayDisconnectClient();

    [LibraryImport(DllName, EntryPoint = "md_respond_connection", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int RespondConnection(string deviceId, int allow, int remember);

    [LibraryImport(DllName, EntryPoint = "md_set_trusted_keys")]
    public static partial int SetTrustedKeys(byte** keys, int count);

    [LibraryImport(DllName, EntryPoint = "md_get_stats")]
    public static partial int GetStats(MdStats* outStats);

    public static string PtrToUtf8(byte* ptr) =>
        ptr == null ? string.Empty : Marshal.PtrToStringUTF8((nint)ptr) ?? string.Empty;
}
