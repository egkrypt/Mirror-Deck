using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;

namespace MirrorDeck.Miracast;

/// <summary>
/// Allocates a GPU-only D3D11 BGRA texture with D3D11_RESOURCE_MISC_SHARED, wraps it as a WinRT
/// IDirect3DSurface for MediaPlayer.CopyFrameToVideoSurface, and exposes its cross-process
/// shared handle for MirrorDeck.Native's common D3D11 renderer.
/// </summary>
internal sealed unsafe class SharedD3DSurface : IDisposable
{
    private const uint D3dDriverTypeHardware = 1;
    private const uint D3d11CreateDeviceBgraSupport = 0x20;
    private const uint D3d11SdkVersion = 7;
    private const uint DxgiFormatB8G8R8A8Unorm = 87;
    private const uint D3d11BindShaderResource = 0x8;
    private const uint D3d11BindRenderTarget = 0x20;
    private const uint D3d11ResourceMiscShared = 0x2;

    private static readonly Guid IidIdxgiSurface = new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
    private static readonly Guid IidIdxgiResource = new("035f3ab4-482e-4e50-b41f-8a7f8bd8960b");

    private nint devicePtr;
    private nint contextPtr;
    private nint texturePtr;
    private nint dxgiSurfacePtr;
    private nint inspectableSurfacePtr;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public nint SharedHandle { get; private set; }
    public IDirect3DSurface? WinRtSurface { get; private set; }

    public bool EnsureSize(int width, int height)
    {
        if (width <= 0 || height <= 0) return false;
        if (WinRtSurface is not null && Width == width && Height == height) return true;

        ReleaseSurfaceResources();

        if (devicePtr == 0)
        {
            int hr = D3D11CreateDevice(
                0, D3dDriverTypeHardware, 0, D3d11CreateDeviceBgraSupport,
                0, 0, D3d11SdkVersion, out devicePtr, out _, out contextPtr);
            if (hr < 0 || devicePtr == 0)
                return false;
        }

        var desc = new D3d11Texture2DDesc
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = DxgiFormatB8G8R8A8Unorm,
            SampleCount = 1,
            SampleQuality = 0,
            Usage = 0, // D3D11_USAGE_DEFAULT
            BindFlags = D3d11BindShaderResource | D3d11BindRenderTarget,
            CpuAccessFlags = 0,
            MiscFlags = D3d11ResourceMiscShared
        };

        // ID3D11Device::CreateTexture2D is vtable slot 5
        var createTex = (delegate* unmanaged[Stdcall]<nint, D3d11Texture2DDesc*, nint, nint*, int>)(*(nint*)(*(nint*)devicePtr + 5 * sizeof(nint)));
        nint tex = 0;
        if (createTex(devicePtr, &desc, 0, &tex) < 0 || tex == 0)
            return false;
        texturePtr = tex;

        // Query IDXGIResource -> GetSharedHandle (slot 8 on IDXGIResource)
        Guid resIid = IidIdxgiResource;
        if (Marshal.QueryInterface(texturePtr, in resIid, out nint resPtr) < 0 || resPtr == 0)
        {
            ReleaseSurfaceResources();
            return false;
        }
        try
        {
            var getShared = (delegate* unmanaged[Stdcall]<nint, nint*, int>)(*(nint*)(*(nint*)resPtr + 8 * sizeof(nint)));
            nint handle = 0;
            if (getShared(resPtr, &handle) < 0 || handle == 0)
            {
                ReleaseSurfaceResources();
                return false;
            }
            SharedHandle = handle;
        }
        finally
        {
            Marshal.Release(resPtr);
        }

        // Query IDXGISurface and wrap into WinRT IDirect3DSurface
        Guid surfIid = IidIdxgiSurface;
        if (Marshal.QueryInterface(texturePtr, in surfIid, out dxgiSurfacePtr) < 0 || dxgiSurfacePtr == 0)
        {
            ReleaseSurfaceResources();
            return false;
        }

        if (CreateDirect3D11SurfaceFromDXGISurface(dxgiSurfacePtr, out inspectableSurfacePtr) < 0 || inspectableSurfacePtr == 0)
        {
            ReleaseSurfaceResources();
            return false;
        }

        WinRtSurface = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(inspectableSurfacePtr);
        Width = width;
        Height = height;
        return WinRtSurface is not null;
    }

    public void FlushContext()
    {
        if (contextPtr == 0) return;
        // ID3D11DeviceContext::Flush is vtable slot 111
        var flush = (delegate* unmanaged[Stdcall]<nint, void>)(*(nint*)(*(nint*)contextPtr + 111 * sizeof(nint)));
        flush(contextPtr);
    }

    private void ReleaseSurfaceResources()
    {
        WinRtSurface?.Dispose();
        WinRtSurface = null;
        SharedHandle = 0;
        Width = 0;
        Height = 0;

        if (inspectableSurfacePtr != 0) { Marshal.Release(inspectableSurfacePtr); inspectableSurfacePtr = 0; }
        if (dxgiSurfacePtr != 0) { Marshal.Release(dxgiSurfacePtr); dxgiSurfacePtr = 0; }
        if (texturePtr != 0) { Marshal.Release(texturePtr); texturePtr = 0; }
    }

    public void Dispose()
    {
        ReleaseSurfaceResources();
        if (contextPtr != 0) { Marshal.Release(contextPtr); contextPtr = 0; }
        if (devicePtr != 0) { Marshal.Release(devicePtr); devicePtr = 0; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3d11Texture2DDesc
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(
        nint adapter, uint driverType, nint software, uint flags,
        nint featureLevels, uint featureLevelsCount, uint sdkVersion,
        out nint device, out uint featureLevel, out nint immediateContext);

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11SurfaceFromDXGISurface(nint dxgiSurface, out nint graphicsSurface);
}
