# Privacy

Mirror Deck has no accounts, ads, analytics or telemetry. It does not send video to Krypt Technologies. Local casting stays between your device and PC. If you share a window through Discord or another service, that service receives what you share.

The Windows app stores settings, history, device names and player preferences under %LOCALAPPDATA%\MirrorDeck. Windows protects pairing material using current-user DPAPI. Linux uses ~/.config/MirrorDeck and ~/.local/share/MirrorDeck, respecting XDG overrides. Linux device labels and hashed identifiers are local files, separate from adb authorization. History keeps up to 50 entries with the method, time and, when available, a device label. You can clear it, rename or forget devices, and separately revoke USB debugging on the device.

Recordings and screenshots can contain private information, including device names in filenames. They remain on your computer until you remove them. The full-device screenshot may include both eyes even during a cropped cast. Do not share captures or logs without reviewing them.

Tool downloads and manual update checks contact GitHub over HTTPS. If you opt in, Mirror Deck also contacts GitHub to check for updates at startup. A browser opens only for links you choose. GitHub and its download provider see normal request information including your IP address. No background update installation.

Use a private network. Legacy headset wireless adb may be unencrypted. Prefer USB. If you cannot return to USB normally, restart the headset and check its debugging settings. The network receiver has additional limits in [SECURITY.md](SECURITY.md).
