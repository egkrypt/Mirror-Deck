#pragma once
#include <d3d11.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <chrono>

namespace mirrordeck {

// Called under the renderer lock. Only the app's decoded image enters the MP4.
class Recorder {
public:
    bool start(const wchar_t* path, ID3D11Texture2D* texture, ID3D11DeviceContext* context);
    bool stop();
    void submit(ID3D11Texture2D* texture, ID3D11DeviceContext* context);
private:
    using Clock = std::chrono::steady_clock;
    bool encode(ID3D11Texture2D* texture, ID3D11DeviceContext* context, LONGLONG time);
    Microsoft::WRL::ComPtr<IMFSinkWriter> writer_;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> staging_;
    DWORD stream_ = 0;
    UINT width_ = 0, height_ = 0;
    Clock::time_point started_;
    LONGLONG last_ = 0;
    bool failed_ = false;
};
}
