# Frequently Asked Questions (FAQ)

### Can I control my iPhone or iPad from Windows?
No. Apple's AirPlay protocol only transmits audio and video from iOS/iPadOS to the receiver and provides no touch/mouse input channel. Mouse/keyboard control and key mapping work on **Android** via USB or wireless ADB.

### Why don't Netflix, Apple TV, or banking apps show video?
Hardware DRM (FairPlay / Widevine L1) and Android `FLAG_SECURE` intentionally block screen capture in hardware/OS compositors. Mirror Deck respects OS security and never attempts to bypass DRM.

### Do I need to install Apple Bonjour or iTunes on Windows?
No. Mirror Deck uses the native Windows DNS-SD API (`windns.h`) inside `MirrorDeck.Native.dll` when registering `_airplay._tcp` and `_raop._tcp`.

### Why does Miracast / Samsung Smart View say Unavailable?
Miracast sink mode requires a physical **Wi-Fi adapter** whose NDIS driver supports Wi-Fi Direct / Miracast sink on Windows, and Windows' own *Wireless Display / Project to this PC* feature cannot be holding the receiver simultaneously. Ethernet-only PCs cannot receive Miracast (use Android USB/Wi-Fi instead).

### Does Mirror Deck auto-check for updates or collect analytics?
No. Zero analytics or telemetry exist, and GitHub Release update checks are **off by default** (`AutoCheckUpdates = false`) until you opt in on first launch or in **Settings → Updates**.

### Why does my custom Theme fail to load?
Check the orange validation banner on the **Customize** page — it tells you the exact file and field error and safely falls back to the **Default** theme. Remote `http://` image URLs are blocked by policy.
