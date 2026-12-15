# Mirroring iPhone & iPad (AirPlay)

Mirror Deck embeds **UxPlay 1.74** compiled inside `MirrorDeck.Native.dll` with **FFmpeg 7.1 LGPL + D3D11VA** hardware video decoding and Windows **WASAPI** audio playback.

## Screen Mirroring vs Audio-Only Mode
- **Screen mirroring (Devices → AirPlay → Receive):** Advertises both AirPlay video mirroring and RAOP audio. The Desktop Window stays open while the dedicated hardware-accelerated Player Window displays the stream.
- **Audio-only AirPlay (Devices → Audio-only AirPlay):** Advertises AirPlay speaker playback independently without advertising screen mirroring — ideal for music/podcasts while keeping your desktop clutter-free.

## Access Control & Security
Configure in **Settings → Access control**:
- **Ask on first connect:** Prompts to approve new Apple devices and stores their public key encrypted with **Windows DPAPI**.
- **Ask every time (random PIN):** Displays a fresh PIN prompt on every AirPlay connection.
- **Fixed password:** Requires a static password stored encrypted with Windows DPAPI (stored in `airplay-password.bin`).
- **Allow-list only / Block device:** Only trusted devices may connect; blocked devices under **⋯ → Block** are automatically rejected without prompting.

## Display Size & Name
- **Settings → Device name:** Updates the Bonjour-advertised name live without restarting Mirror Deck.
- **Settings → Match AirPlay resolution to target monitor:** Advertises the selected monitor's resolution and refresh rate (clamped up to 4K/60) so iPads/iPhones scale cleanly.
- *Note:* AirPlay non-mirror URL/HLS video casting (YouTube app button without screen mirroring) is currently **deferred** in 1.2 because UxPlay HLS relies on GStreamer; see `docs/dev/research/airplay-video-hls.md`.
