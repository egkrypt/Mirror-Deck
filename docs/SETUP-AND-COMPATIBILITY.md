# MirrorDeck Setup, Compatibility & Troubleshooting

## Quick start

1. On Windows x64, extract the full portable ZIP and open **MirrorDeck.App.exe**. The beta includes the desktop runtime. Use a trusted private network and read the [security notes](../SECURITY.md).
2. Under **Devices**, switch on the receiver you need. On iPhone or iPad use **Control Center → Screen Mirroring**. For Samsung **Smart View**, check PC compatibility first. Select the name shown in Mirror Deck and complete the PIN and approval prompts.
3. If Smart View is unavailable, select **Connect Android → Get scrcpy**. Use a USB data cable, enable Developer options and USB debugging, then accept the PC prompt on the unlocked phone. Select **Refresh**, choose the phone and press **Mirror phone**. Control and recording are optional. Disconnect and revoke debugging authorizations on the phone when finished.

## AirPlay audio

- **PC only** is the default. Select MirrorDeck as the playback destination on your Apple device.
- **iPad / iPhone only** mutes PC playback. If your device offers its own speaker during mirroring, select it from the audio output menu in Control Center.
- **PC and iPad / iPhone** keeps PC playback enabled. Simultaneous sound depends on the sender and the app offering both outputs. MirrorDeck controls Windows playback. iPadOS controls the iPad speaker and may keep it unavailable during screen mirroring.

The audio route is available under **Devices → AirPlay audio** and under **Audio output** in the live player. For PC playback, keep **Enable AirPlay audio on this PC** on in **Settings → Quality**. If audio still breaks up, try **AirPlay audio buffer → 350 ms**. The default is 220 ms. The 120 ms option is for a steady connection where lower delay matters. Changing the buffer can briefly resync the stream. AirPlay video pacing includes the selected delay while PC audio is enabled.

## Wired capture

1. Connect the iPad or iPhone to HDMI with the video adapter that fits your device. Connect that HDMI output to a USB video capture card on the PC.
2. In MirrorDeck, select **HDMI capture → Open capture input**. Choose the capture card’s video input and, for sound, its audio input. **No audio** leaves audio capture off. Press **Start preview**.
3. If Windows lists neither input, check the connections and refresh. Check Windows camera or microphone privacy settings if the selected input is denied.

Capture preview uses Windows’ real-time video path and low-latency audio. The adapter, capture hardware, Windows audio output and display still contribute latency. A regular charging/data cable provides no HDMI capture input. MirrorDeck receives the display and audio. Touch input stays on the Apple device.

- [Apple’s guide to iPad USB-C and HDMI connections](https://support.apple.com/en-gb/108894)
- [Apple’s supported iPad remote-control feature](https://support.apple.com/en-gb/guide/ipad/ipada92df253/ipados)

## Compatibility matrix

| Sender | Mode | Support | Notes |
|---|---|---|---|
| iPhone / iPad / Mac (Screen Mirroring) | Apple · AirPlay | Supported | Works over Wi-Fi or wired Ethernet on the same router/subnet. Up to 4K60 (H.265) or 1080p60 (H.264). |
| Samsung Galaxy S / A / Tab (*Smart View*) | Android · Cast (Miracast) | Supported on Miracast PCs | Requires a Windows Wi-Fi adapter whose driver supports Wi-Fi Direct / Miracast reception. |
| Xiaomi / OPPO / realme / vivo (built-in Wireless Display) | Android · Cast (Miracast) | Best effort | Depends on OEM Miracast support. |
| Android without Miracast | scrcpy | Requires debugging access | Use USB or compatible Android wireless debugging. |

### Checking whether your PC supports Miracast reception
Run `netsh wlan show drivers` in PowerShell and look for:
`Wireless Display Supported: Yes (Graphics Driver: Yes, Wi-Fi Driver: Yes)`.
Ethernet-only desktop PCs cannot receive Miracast unless a Miracast-capable USB or PCIe Wi-Fi adapter is installed. AirPlay works over Ethernet with no Wi-Fi adapter required.

## Troubleshooting

- **iPhone doesn't see the PC:**
  1. Confirm both devices are on the same router/subnet (not a Guest Wi-Fi with AP/client isolation).
  2. Check that AirPlay is enabled and the home LAN is trusted and marked Private. Leave public networks public.
  3. Check Windows Firewall for the exact installed engine path. Avoid broad rules or disabling the firewall.
  4. If Apple Bonjour Service is installed (e.g., via iTunes), MirrorDeck uses it automatically; otherwise it uses Windows' built-in DNS-SD API.
- **Black screen in Netflix / Apple TV+ / Disney+ / banking apps:**
  Protected DRM media and `FLAG_SECURE` apps are blocked by the phone OS in every screen-mirroring receiver.
- **Samsung Smart View shows "Conflict detected":**
  Windows' built-in **Projecting to this PC** / Wireless Display app is currently holding the Miracast receiver. Open Windows Settings → System → Projecting to this PC and disable it while using MirrorDeck.
- **Choppy playback on weak Wi-Fi:**
  Open **Settings → Quality**, select **Performance (720p30)** or uncheck **Low-latency frame pacing** to enable the Smooth jitter buffer.

## Recording and window limits

AirPlay and Miracast player recordings save video only to **Videos → MirrorDeck**. Stop recording before opening the file. Android recording must be selected before starting the scrcpy viewer. Pin keeps the picture above ordinary windows. Exclusive fullscreen apps, security prompts and other topmost windows can cover it.
