# Project plan: "MirrorDeck" (working title), v2
### A Windows wireless display: start the app on the PC, mirror from the phone right away. No app on the phone.

> [!IMPORTANT]
> **What changed in v2:** the owner requires **no app of any kind on the phone** (like LonelyScreen). The user opens MirrorDeck on the PC, and the phone mirrors using **its own built-in feature**. Because of that, the Android companion app, the scrcpy option and internet mode have been **removed**. Section 0 explains what this means.

---

## Approved owner decisions (Section 17 sign-off)

| Decision | Approved choice |
|---|---|
| License | **GPL-3.0, open source** (uses UxPlay's AirPlay code) |
| Name | **MirrorDeck** (working title) |
| PC platforms | **Windows 10 22H2 / Windows 11, x64 + ARM64** |
| Phone software | **None.** Only the phone's built-in mirroring (AirPlay / Miracast) |
| Network scope | **Local only** (same network for AirPlay; Wi-Fi Direct for Miracast) |
| Signing | **Unsigned development builds.** Release signing decided later. If MSIX packaging is needed, development builds use a free self-signed test certificate. |

---

## 0. Reality checks (must-read)

| # | Topic | What's actually true | What this plan does |
|---|---|---|---|
| 1 | "Google Cast" mode | A Google Cast receiver needs **Google-issued device certificates**, which only certified hardware makers get. Android rejects uncertified receivers. | Not possible. The Android mode uses **Miracast**: Samsung *Smart View* and other built-in "Screen Cast / Wireless display" features. It's called **"Android Cast"** in the UI. |
| 2 | **Android with no phone app = Miracast only** | Miracast connects over **Wi-Fi Direct**, phone to PC, and doesn't go through the router. **The PC must have a Wi-Fi adapter whose driver supports Miracast.** Ethernet-only desktops can't receive it, and no software can change that. | The app detects support at startup. Without it, the Android card says: *"This PC can't receive Android screens — it needs a Wi-Fi adapter with Miracast support (most laptops have one; desktops can add a USB/PCIe Wi-Fi card)."* |
| 3 | **Which Android phones** | Built-in Miracast is on **Samsung Galaxy (Smart View)** and many phones from other brands (Xiaomi, OPPO, realme, vivo, Huawei, and others; it **varies by model**). **Google Pixel phones have no Miracast**, only Google Cast, so they **can't** mirror to this app without installing something. | Documented on the website and in the in-app help. Samsung is the main tested target. |
| 4 | Apple | AirPlay Screen Mirroring is built into every iPhone, iPad and Mac. It works over the **normal network**, so the PC can use **Ethernet or Wi-Fi** as long as the phone is on the same network. | Main mode. Works on every PC. |
| 5 | Over the internet | Not possible without a phone app. Both AirPlay and Miracast only work locally. | **Out of scope.** |
| 6 | Resolution / FPS control | **AirPlay:** the PC *advertises* a maximum resolution and FPS, and iOS picks the final values and bitrate. **Miracast:** negotiated with the phone; the PC can only *suggest* size and bitrate. | Settings show only controls that really work in each mode (Section 6). |
| 7 | Protected content | Netflix, Apple TV+, Disney+ and other DRM content (and banking apps on Android) show **black** in every mirroring product. | Known limitation. A hint is shown in the UI. |

---

## 1. Product summary

**The user experience:** open MirrorDeck on the PC. The home screen says *"Ready — visible as Demo-PC"*. Then:
- **iPhone/iPad/Mac:** Control Center → **Screen Mirroring** → *Demo-PC*. The screen and audio appear on the PC.
- **Samsung (and other Miracast phones):** quick panel → **Smart View** → *Demo-PC*. The screen and audio appear on the PC.

Nothing is installed on the phone, and there are no accounts or setup.

### Goals (in priority order)
1. **Instant:** the PC appears on the phone within 3 seconds of starting the app. Connecting takes one tap on the phone, plus an Allow/PIN step the first time.
2. **Top quality:** up to 4K60 on AirPlay (H.265), hardware decoding, low latency, sharp scaling.
3. **Modern, minimal, animated UI** (Section 8).
4. **Safe:** approval or PIN before any new device can mirror; local network only; no telemetry.
5. **Free and open source.**

### Non-goals (v1)
- Any phone app, internet mirroring, controlling the phone from the PC.
- Several phones on screen at once (v2: grid view).
- macOS/Linux receivers.

---

## 2. Supported platforms and hardware

| Item | Requirement |
|---|---|
| PC OS | Windows 11, Windows 10 22H2 |
| CPU arch | x64 and ARM64 (native builds) |
| GPU | DirectX 11 with hardware **H.264** decoding. **H.265** hardware decoding is needed for AirPlay 4K (Intel 6th-gen+, NVIDIA GTX 950/Pascal+, AMD Polaris+, Snapdragon X). Software decoding is the fallback. |
| AirPlay networking | PC (Ethernet **or** Wi-Fi) and Apple device on the **same LAN/subnet**. The router must allow device-to-device traffic and multicast (guest networks with "AP isolation" block it). |
| Miracast networking | PC **Wi-Fi adapter + driver with Miracast support** (`netsh wlan show drivers` → *Wireless Display Supported: Graphics Driver: Yes, Wi-Fi Driver: Yes*). The PC can still be on Ethernet for internet access at the same time. |
| Apple senders | iPhone/iPad/Mac with Screen Mirroring. Test on the current and previous two major OS versions. |
| Android senders | Phones with built-in Miracast: Samsung *Smart View* (primary target), plus other brands' "Screen Cast / Wireless display" (best effort). **Pixel is not supported.** |

---

## 3. How each mode works

### 3.1 Apple mode: AirPlay Screen Mirroring receiver (LonelyScreen-style)

**Basis:** port the core library of **UxPlay** (GPL-3.0, C), which is actively maintained and supports current iOS/macOS. It handles the AirPlay server, pairing, the FairPlay handshake and parsing the mirroring stream. **GStreamer is not used**; UxPlay's renderer is replaced by our FFmpeg + Direct3D 11 pipeline.

1. **Discovery:** advertise `_airplay._tcp` + `_raop._tcp` over mDNS with the right TXT records, using the **Windows built-in DNS-SD API** (`DnsServiceRegister`) so users don't need to install Apple Bonjour. If Apple's Bonjour Service is already installed (for example by iTunes), use it instead, so the two don't fight over UDP 5353.
2. **Pairing:** pair-setup/pair-verify and the FairPlay handshake (from UxPlay). Optional **on-screen 4-digit PIN** like Apple TV.
3. **Capabilities:** the `/info` response tells iOS the **resolution and refresh rate** chosen in settings. This is how the resolution/FPS setting works.
4. **Video:** the encrypted H.264 (or **H.265** for 4K) stream is decrypted and decoded by **FFmpeg D3D11VA** on the GPU, then sent to the renderer.
5. **Audio:** AAC-ELD while mirroring; ALAC/AAC for audio-only AirPlay. Decoded with FFmpeg's built-in decoders and played through **WASAPI**, synced to the stream timestamps.
6. **Rotation:** the stream changes size mid-session. The decoder reconfigures without dropping the connection, and the window animates to the new shape.

v1 includes: screen mirroring (iPhone/iPad/Mac) and audio-only AirPlay (music). Stretch goal: "AirPlay video" from apps that send an HLS URL (for example YouTube); best-effort.
Default ports (the installer adds firewall rules): **TCP 7000, 7001, 7100; UDP 6000, 6001, 7011; UDP 5353 (mDNS).**

### 3.2 Android mode: Miracast receiver

1. **Receiver:** the Windows API **`Windows.Media.Miracast.MiracastReceiver`** (Windows 10 2004+) makes MirrorDeck a Miracast sink, so Smart View lists it under the PC's display name.
2. **Connection approval:** new devices need Allow/Deny on the PC (`RequireAuthorization`). The UI can show a PIN if the phone asks for one.
3. **Video and audio:** the session gives a Windows `MediaSource`. It's played with `MediaPlayer` in **frame-server mode** (`IsVideoFrameServerEnabled` + `CopyFrameToVideoSurface`) into a shared D3D11 texture that our renderer draws. That way the player window, scaling, toolbar and stats look the same as AirPlay. Audio plays through `MediaPlayer`.
4. **Quality:** request the best stream with `MiracastReceiverStreamControl.SuggestVideoStreamSettings` (size and bitrate) based on the user's preset. The phone has the final say. This is usually up to 1080p at 30–60 fps.
5. **Coexistence:** detect and handle a conflict with Windows' own "Project to this PC" / Wireless Display app (only one receiver can be active).
6. **Capability detection:** use the API's own support check to tell the user exactly why Miracast is unavailable (no Wi-Fi, driver doesn't support it, Wi-Fi turned off).

> [!WARNING]
> **Phase 0 must confirm** whether `MiracastReceiver` needs **package identity** (MSIX) and/or the Windows optional feature **"Wireless Display"**. This decides MSIX vs MSI packaging. It **can't be tested live on the current dev PC** (Ethernet only, no Wi-Fi). A PC with a Miracast-capable Wi-Fi adapter is required.

### 3.3 Mode summary

| | Apple · AirPlay | Android · Cast (Miracast) |
|---|---|---|
| Phone install | None | None |
| How the phone connects | Control Center → Screen Mirroring | Quick panel → Smart View |
| PC requirement | Any network connection (Ethernet or Wi-Fi) | Wi-Fi adapter with Miracast support |
| Same network required | Yes | No (direct Wi-Fi link) |
| Max quality | 4K60 (H.265) / 1080p60 (H.264) | ~1080p60 (negotiated) |
| Audio | Yes | Yes |
| Typical latency | 150–250 ms | 100–200 ms |

### 3.4 Considered and rejected (so nobody re-proposes them)
- **Google Cast receiver:** needs Google certification (Section 0).
- **Android companion app / internet mode:** breaks the no-phone-app rule.
- **scrcpy over wireless ADB:** needs Developer Options and pairing, so it isn't "share right away".
- **DLNA:** only plays media files, not screen mirroring.

---

## 4. System architecture

```mermaid
flowchart LR
    IOS["iPhone / iPad / Mac - built-in Screen Mirroring"]
    SAM["Samsung and other Miracast phones - built-in Smart View"]

    subgraph PC["Windows PC - MirrorDeck"]
        subgraph Engine["Engine process"]
            subgraph Native["Native core - C++20 DLL"]
                DISC["Discovery - DNS-SD / mDNS"]
                AP["AirPlay receiver - UxPlay lib"]
                DEC["Decoder - FFmpeg D3D11VA"]
                SYNC["A/V sync + jitter buffer"]
                AUD["Audio - FFmpeg + WASAPI"]
                REN["Renderer - D3D11 flip-model swapchain"]
            end
            MIR["Miracast receiver - WinRT MediaPlayer frame server"]
        end
        UI["WPF UI - .NET 10, MVVM"]
    end

    IOS -- "AirPlay over LAN" --> AP
    SAM -- "Miracast over Wi-Fi Direct" --> MIR
    DISC --- AP
    AP --> DEC --> SYNC --> REN
    AP --> AUD
    MIR -- "shared D3D11 texture" --> REN
    UI -- "named-pipe IPC" --> Engine
    REN -- "HWND hosted in WPF player" --> UI
```

### Key engineering decisions
1. **Hybrid C# + C++.** WPF (C#) handles UI, settings and orchestration. A **native C++ DLL** handles networking, crypto, decoding, rendering and audio. They talk through a **plain C ABI** (no C++/CLI).
2. **Separate engine process** (`MirrorDeck.Engine.exe`, controlled over named-pipe IPC). If a bad stream crashes it, the UI restarts it and shows "Reconnecting…" instead of the whole app closing.
3. **Zero-copy video:** GPU decode puts NV12 into a D3D11 texture, `ID3D11VideoProcessor` or a shader converts and scales it, and it goes to the swapchain. The CPU never touches pixels.
4. **Rendering inside WPF:** an `HwndHost` holds a DXGI **flip-model swapchain** (`FLIP_DISCARD`, waitable, tearing allowed) for the lowest latency. WPF can't draw over an `HwndHost` (airspace), so the floating toolbar and stats live in a **transparent overlay window** kept aligned with the player. `D3DImage` was rejected because it adds a copy and latency.
5. **One renderer for both modes**, so they look and behave the same.
6. **Frame pacing:** **Low latency** (default; show frames immediately) or **Smooth** (1–3 frame buffer on vsync, better on weak Wi-Fi).

---

## 5. Tech stack

| Layer | Choice | Notes |
|---|---|---|
| UI | **WPF on .NET 10 (LTS, supported to Nov 2028)** | .NET 8 support ended Nov 2026. |
| UI library | **WPF-UI (lepoco/wpfui, MIT)** | Fluent look, Mica, dark/light themes. |
| MVVM / DI | CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting | |
| Logging | Serilog (rolling file) + native log callback | `%LOCALAPPDATA%\MirrorDeck\logs` |
| Native core | **C++20**, CMake, **vcpkg** manifest, MSVC or clang-cl | |
| AirPlay | **UxPlay `lib/`** (GPL-3.0) | Port to MSVC/clang-cl. Fallback: MinGW/clang DLL with a C ABI. |
| Crypto / plist | OpenSSL 3, libplist | Same as UxPlay. |
| Decode | **FFmpeg 7.x** LGPL build, **D3D11VA**, software fallback | The paid Store HEVC extension isn't needed. |
| Audio | FFmpeg AAC/ALAC decoders, **WASAPI** | Don't use fdk-aac (license conflict). |
| Render | Direct3D 11 + DXGI 1.6 | |
| Miracast | `Windows.Media.Miracast` + `Windows.Media.Playback` via CsWinRT, TFM `net10.0-windows10.0.19041.0` | |
| Discovery | Windows DNS-SD API; Bonjour fallback if installed | |
| Installer | **MSIX** (if Miracast needs package identity) or **WiX v5 MSI** | Both add firewall rules. |
| CI | GitHub Actions: x64 + ARM64 builds, tests, release packaging | |
| Dev SDK | **Workspace-local .NET 10 SDK** (pinned with `global.json`) | Reproducible builds; no system-wide install needed. |

---

## 6. Quality settings

### 6.1 Presets

| Preset | AirPlay (advertised max) | Miracast (suggested) | Use case |
|---|---|---|---|
| **Performance** | 720p30 | 720p, low bitrate | Weak Wi-Fi, old PCs |
| **Balanced** (default) | 1080p60 | 1080p | Most users |
| **Quality** | 1440p60 | 1080p, high bitrate | Strong 5 GHz / Wi-Fi 6 |
| **Ultra** | 2160p60, H.265 | 1080p, max bitrate | Ethernet PC, recent Apple device |
| **Custom** | 720p / 1080p / 1440p / 2160p, 30 / 60 fps, H.265 on/off | Size + bitrate suggestion | Power users |

### 6.2 What each mode really controls (the UI hides or greys out the rest, with a tooltip explaining why)

| Setting | AirPlay | Miracast |
|---|---|---|
| Resolution | Advertised maximum. iOS fits it to the device's aspect ratio. Changing it means the phone reconnects (the UI says so). | Suggestion |
| FPS | 30 / 60 (60 is the AirPlay maximum) | Negotiated |
| Bitrate | Automatic (decided by iOS) | Suggestion |
| Codec | H.264 / H.265 (needed for 4K) | H.264 |
| Audio | On/off, output device | On/off, output device |

### 6.3 PC-side options (both modes)
- Scaling: Bilinear, **Bicubic (default)**, Lanczos.
- Frame pacing: Low latency / Smooth.
- Hardware decoding: Auto / Force software (troubleshooting).
- **Stats overlay** (`Ctrl+I`): resolution, FPS received/shown, bitrate, codec, decode time, estimated latency, dropped frames.

### 6.4 Performance targets (acceptance criteria)

| Scenario | Target |
|---|---|
| App start → PC visible on the phone | **≤ 3 s** |
| Tap on phone → picture on PC | **≤ 3 s** |
| 1080p60 AirPlay, mid-range laptop | ≤ 10 % CPU, no dropped frames over 10 min on a clean network |
| 4K60 H.265 AirPlay, HEVC-capable GPU | Smooth, ≤ 15 % CPU |
| AirPlay latency (glass-to-glass) | ≤ 250 ms |
| Miracast latency | ≤ 200 ms |
| Memory while streaming 4K | ≤ 300 MB |

---

## 7. Internet mode
**Removed.** Neither AirPlay nor Miracast works across the internet, and the alternatives all need a phone app. This can only come back if the owner later allows a phone app.

---

## 8. UI/UX design spec: modern, minimalist, animated

### 8.1 Principles
- **Zero-setup feel:** the app is "Ready" right away. The home screen doubles as the instructions.
- **Content first:** while mirroring, all controls disappear and only the phone screen is visible.
- **Motion with meaning:** animations show state (waiting, connecting, connected) and are never just decoration.
- **Native Windows 11 feel:** Mica, rounded corners, Segoe UI Variable, follows the system theme and accent color.

### 8.2 Visual system

| Token | Value |
|---|---|
| Font | Segoe UI Variable. Sizes 12 / 14 / 16 / 20 / 28 / 40. |
| Spacing | 4/8 pt grid |
| Corner radius | 8 controls / 12 cards / 16 mode cards |
| Colors | Neutral greys + system accent. Apple card = silver glow, Android card = soft green glow. Green = connected, amber = waiting, red = error. |
| Icons | Fluent System Icons |
| Backdrop | Mica (Windows 11); solid fallback (Windows 10) |

### 8.3 Motion

| Motion | Duration | Easing |
|---|---|---|
| Hover/press | 100–150 ms | Cubic ease-out |
| Page transition (slide 16 px + fade) | 250 ms | Cubic ease-out |
| Mode card expand | 300 ms | Back ease-out, small amplitude |
| Player resize on rotation | 350 ms | Cubic ease-in-out |
| Toolbar auto-hide | after 2.5 s idle, 200 ms fade | Ease-in |

- **"Ready" radar pulse** (2.4 s loop) around the PC icon while waiting.
- **Connect animation:** the device icon flies from its mode card into the opening player window, then the video fades in.
- **Reduce motion:** if Windows *Animation effects* is off, all animations become instant cross-fades.
- Animate only transforms and opacity (GPU-composited, 60 fps), never layout properties.

### 8.4 Screens
1. **Home (the app opens straight to this; no onboarding wizard needed)**
   - Big title *"Ready to mirror"* with the editable PC display name.
   - Two mode cards side by side, each showing a live status and a **3-step animated "how to"**:
     - **Apple · AirPlay:** *Control Center → Screen Mirroring → Demo-PC*.
     - **Android · Cast:** *Quick panel → Smart View → Demo-PC*, or an unavailable state with the reason and fix (Section 0, row 2).
   - **Network health strip** with one-click fixes: Public network → *Switch to Private*; firewall blocked → *Allow*; Bonjour conflict.
2. **Connection request:** *"Demo's iPhone wants to mirror — Allow · Deny · Always allow"*, or a large PIN.
3. **Player window**
   - Borderless window that fits the device's aspect ratio, with optional rounded corners.
   - Floating toolbar: Fullscreen, Always on top, Rotate view, Screenshot, Stats, Volume, Disconnect.
   - Shortcuts: `F11`, `Esc`, `Ctrl+T`, `Ctrl+S`, `Ctrl+I`, `Ctrl+W`. Double-click toggles fullscreen.
   - Remembers size and position per device.
4. **Settings** (General · Quality · Apple · Android · Security · About)
   - General: display name, start with Windows (tray), theme, language.
   - Quality: Section 6 options.
   - Apple: on/off, PIN mode, H.265/4K, audio-only AirPlay.
   - Android: on/off, adapter status, "Project to this PC" conflict helper.
   - Security: trusted devices, "Ask every time", clear pairings.
   - About: version, licenses, logs, "Copy diagnostics".
5. **Tray:** state icon; Open / Pause receiving / Disconnect / Quit.
6. **Errors:** friendly message plus **one** fix button, always.

### 8.5 Accessibility and localization
Full keyboard navigation, focus rings, UI Automation names, 4.5:1 contrast, high-contrast mode, all strings in `.resx`.

---

## 9. Security and privacy
- **New devices must be approved** (Allow/Deny, or an AirPlay PIN). Trusted devices are remembered and can be removed.
- **Local only**, with no internet services. Firewall rules are tied to the app's executables and only apply to the **Private** network profile by default.
- Encryption comes from the protocols themselves (AirPlay pairing keys + AES; Miracast over WPA2 Wi-Fi Direct).
- No accounts and no telemetry. Crash reports are opt-in.
- **Hardening:** fuzz the RTSP, plist, AirPlay packet and H.264/H.265 parsers, since they handle untrusted network input. Build with `/guard:cf`, `/GS`, ASLR, CET-compatible flags. Run the engine as a separate process.

---

## 10. Networking, firewall, installation
- The installer adds inbound firewall rules for the app's executables (TCP+UDP, Private profile). MSIX uses the `windows.firewallRules` extension; MSI uses WiX's Firewall extension.
- **Public network detection** with a one-click switch to Private (one admin prompt).
- **Bonjour coexistence:** use Apple's Bonjour Service if it's installed, otherwise the Windows DNS-SD API. Never run both.
- **AP isolation hint** if the PC sees no AirPlay traffic even though it's set up correctly.
- **Adapter selection:** advertise on all active physical adapters by default; virtual/VPN adapters are opt-in.
- **Formats shipped:** installer (MSIX or MSI) + **portable ZIP**.

> [!NOTE]
> A portable ZIP can't add firewall rules silently. On first run Windows shows its own "Allow access" prompt, and the app must make clear that the user should allow it on Private networks.

---

## 11. Repository structure
```
MirrorDeck/
├─ global.json                   # pins the workspace-local .NET 10 SDK
├─ .dotnet/                      # workspace-local SDK (git-ignored)
├─ src/
│  ├─ MirrorDeck.App/            # WPF – Views, ViewModels, Styles, Animations, Tray
│  ├─ MirrorDeck.Core/           # settings, trust store, session manager, IPC client
│  ├─ MirrorDeck.Interop/        # [LibraryImport] bindings to the C ABI
│  ├─ MirrorDeck.Miracast/       # MiracastReceiver + MediaPlayer frame server → shared texture
│  ├─ MirrorDeck.Engine/         # engine host process
│  └─ MirrorDeck.Native/         # C++20 DLL
│     ├─ include/mirrordeck.h
│     ├─ discovery/  airplay/  decode/  render/  audio/  sync/
├─ installer/                    # MSIX manifest or WiX project + firewall rules
├─ tests/                        # xUnit, GoogleTest, libFuzzer harnesses, sample streams
├─ spikes/                       # Phase 0 throwaway prototypes + reports
├─ docs/
└─ .github/workflows/
```

---

## 12. Native core API (C ABI, finalized in Phase 1)
```c
// mirrordeck.h — stable C ABI, UTF-8 strings, thread-safe
typedef enum { MD_MODE_AIRPLAY = 1, MD_MODE_MIRACAST = 2 } md_mode;

typedef struct {
    int max_width, max_height, max_fps;   // advertised (AirPlay)
    int allow_h265;                       // enables 4K advertisement
    int low_latency;                      // 1 = present ASAP, 0 = smooth
    int scaling;                          // 0 bilinear, 1 bicubic, 2 lanczos
} md_video_settings;

typedef struct {
    void (*on_connection_request)(void* ctx, const char* device_id, const char* name, md_mode mode);
    void (*on_show_pin)(void* ctx, const char* pin);
    void (*on_session_started)(void* ctx, const char* device_id, const char* name, md_mode mode);
    void (*on_video_size_changed)(void* ctx, int width, int height);
    void (*on_session_ended)(void* ctx, const char* device_id, int reason_code);
    void (*on_log)(void* ctx, int level, const char* message);
    void* ctx;
} md_callbacks;

int  md_init(const char* device_name, const char* data_dir, const md_callbacks* cb);
int  md_airplay_start(const md_video_settings* s, int pin_mode);
int  md_airplay_stop(void);
int  md_respond_connection(const char* device_id, int allow, int remember);
int  md_attach_surface(void* hwnd);
int  md_submit_external_texture(void* d3d11_shared_handle, int w, int h); // Miracast frames
int  md_set_video_settings(const md_video_settings* s);
int  md_get_stats(struct md_stats* out);
int  md_screenshot(const wchar_t* png_path);
void md_shutdown(void);
```
Rules: callbacks fire on native threads (marshal them to the UI dispatcher); every function returns `0` or a documented error code; no exceptions cross the ABI.

---

## 13. Milestones (one senior developer)

| Phase | Weeks | Deliverables | Exit criteria |
|---|---|---|---|
| **0. Spikes** | 2 | See the Phase 0 checklist below | Go/no-go report per spike; packaging decision made |
| **1. Foundation** | 2 | Repo, local SDK, CI, native skeleton + C ABI, decoder + renderer, engine process + IPC, WPF shell + design system | A local H.264/H.265 test file plays at 4K60 in the WPF player |
| **2. AirPlay** | 4 | Discovery, pairing, PIN, video, audio + sync, rotation, audio-only, resolution/FPS advertising, H.265/4K | iPhone, iPad and Mac mirror reliably; Section 6.4 targets met; 2-hour soak passes |
| **3. Miracast** | 3 | Receiver, approval, frame server → shared texture, quality suggestions, capability detection, "Project to this PC" conflict handling | Samsung Smart View mirrors with audio on a Miracast-capable PC; unsupported PCs show the correct reason |
| **4. UI/UX complete** | 2 | All Section 8 screens, animations, network health fixes, tray, trusted devices, stats | Design review passed; reduce motion and keyboard navigation verified |
| **5. Hardening and release** | 3 | Fuzzing, crash recovery, installer + firewall, portable ZIP, docs, full test matrix, tuning | Definition of Done met; v1.0 |
| **6. Extras** (post-v1) | — | Recording to MP4, multi-device grid, AirPlay HLS video | — |

**Total v1: about 16 weeks.**

### Phase 0 checklist

| # | Spike | Can run on the current dev PC (Ethernet only, no Wi-Fi)? |
|---|---|---|
| 1 | Set up the workspace-local .NET 10 SDK + `global.json`; empty WPF app builds and runs | ✅ Yes |
| 2 | FFmpeg D3D11VA decode → D3D11 flip swapchain in `HwndHost` (zero-copy), H.264 + H.265 test files, measure CPU/GPU | ✅ Yes |
| 3 | WASAPI playback + AAC-ELD/ALAC decode from sample files | ✅ Yes |
| 4 | Windows DNS-SD API advertises `_airplay._tcp`/`_raop._tcp`; check with a second machine or `dns-sd -B` | ✅ Yes |
| 5 | UxPlay lib builds on Windows (MSVC/clang-cl, or MinGW DLL fallback) | ✅ Yes |
| 6 | **Live iPhone mirroring** into a test window | ✅ Yes, if the iPhone is on Wi-Fi in the **same LAN** the PC's Ethernet is connected to |
| 7 | Firewall/Private-profile behavior, Bonjour coexistence | ✅ Yes |
| 8 | `MiracastReceiver` API availability from an unpackaged vs MSIX app; whether the "Wireless Display" optional feature is required (`GetStatus` / support check results) | ⚠️ API-level only. It will report "not supported" here, which still tests the *unsupported* path. |
| 9 | **Live Samsung Smart View → MirrorDeck** | ❌ **No.** Needs a PC with a Miracast-capable Wi-Fi adapter (`netsh wlan show drivers` → Wireless Display Supported: Yes/Yes) |

---

## 14. Testing and acceptance

### 14.1 Device matrix
- **Apple:** a recent iPhone and an older supported one, an iPad, an Apple-silicon Mac. Current and previous two OS versions.
- **Android (Miracast):** Samsung Galaxy S series, Samsung A series, one Samsung tablet. Best effort: one Xiaomi and one OPPO/realme. Verify that a Pixel is correctly *not* supported (documented, no crash).
- **PCs:** Intel laptop with Miracast-capable Wi-Fi, AMD laptop, NVIDIA desktop on Ethernet only (AirPlay only; correct Miracast "unavailable" state), Snapdragon X laptop (ARM64), Windows 10 22H2 machine.
- **Networks:** 2.4 GHz, 5 GHz, Wi-Fi 6, mesh, guest/AP isolation (correct hint shown), simulated 2 % loss / 50 ms jitter.

### 14.2 Automated
- Unit tests (C# services/view models; native sync math, depacketizers).
- **Fuzzing** of the RTSP, binary plist, AirPlay mirror packet and H.264/H.265 parsers: at least 24 hours each with no crashes before release.
- Recorded-stream replay tests (frame checksum).
- 4-hour soak test per mode with no memory growth over 20 MB.

### 14.3 Definition of Done (v1.0)
- [ ] App starts and the PC is visible on an iPhone within 3 s; mirroring with audio starts within 3 s of tapping.
- [ ] Samsung Smart View finds and mirrors to the PC on a Miracast-capable PC; other PCs show a clear reason and fix.
- [ ] **No app is installed on any phone.**
- [ ] Rotation is smooth with no reconnect; resolution/FPS presets behave as described in Section 6.2.
- [ ] New devices always need approval or a PIN; trusted devices work.
- [ ] Section 6.4 performance targets met.
- [ ] Reduce motion, keyboard navigation, high contrast and dark/light themes work.
- [ ] Installer adds firewall rules; Public network fix works; clean uninstall.
- [ ] No crashes in the soak or fuzz runs; an engine crash recovers automatically.
- [ ] Licenses file complete; GPL source published.

---

## 15. Risk register

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| **Many PCs can't receive Miracast** (desktops, some Wi-Fi drivers) | High | **High** (it's the *only* Android path) | Clear detection and messaging; recommend a Miracast-capable USB/PCIe Wi-Fi adapter in the docs; set expectations on the website. |
| **Pixel and some other Android phones have no Miracast** | Certain | Medium | Documented up front. Unavoidable under the no-phone-app rule. |
| `MiracastReceiver` needs packaging, the Wireless Display feature, or is unreliable on some drivers | Medium | High | Phase 0 spike on real hardware; MSIX if needed; test multiple Wi-Fi chipsets (Intel, Realtek, MediaTek, Qualcomm). |
| Apple changes AirPlay in a new iOS release | Medium | High | Follow upstream UxPlay; test iOS betas every summer; modular engine. |
| UxPlay doesn't compile with MSVC | Medium | Medium | MinGW/clang DLL fallback (Phase 0). |
| Router blocks mDNS / AP isolation | Medium | Medium | Diagnostics and a clear hint. |
| HEVC decoding missing on old GPUs | Low | Low | Turn off the 4K/H.265 advertisement automatically. |
| Trademarks ("AirPlay", "Google Cast", "Samsung", "Smart View") | Medium | Medium | Not in the product name; descriptive wording only; legal review before any commercial release. |

---

## 16. Licensing

| Component | License |
|---|---|
| UxPlay / RPiPlay lib | **GPL-3.0** (whole app is GPL-3.0) |
| FFmpeg (LGPL build) | LGPL-2.1+ |
| OpenSSL 3 | Apache-2.0 |
| libplist | LGPL-2.1+ |
| WPF-UI, CommunityToolkit.Mvvm | MIT |

The FairPlay handshake code comes from reverse-engineering (the same basis LonelyScreen-style receivers use). Low risk for a free, open-source app, but get legal advice before any commercial release. Avoid fdk-aac.

---

## 17. Glossary
- **AirPlay Screen Mirroring:** Apple's built-in way to show an iPhone/iPad/Mac screen on a receiver.
- **Miracast:** Wi-Fi Alliance mirroring standard over Wi-Fi Direct. Samsung's *Smart View* uses it.
- **Wi-Fi Direct:** a direct Wi-Fi link between two devices with no router in between.
- **mDNS / DNS-SD (Bonjour):** how devices find each other automatically on a local network.
- **D3D11VA:** GPU video decoding through Direct3D 11.
- **Glass-to-glass latency:** time from a change on the phone screen to it appearing on the PC.
