# Privacy and security

Mirror Deck has no account or analytics service. Screen and audio streams go over your local connection. Optional downloads, updates, support links and an OBS stream can contact external services.

- Use a trusted private LAN. Approval and PINs help restrict access. Protocols differ in encryption. Avoid legacy adb TCP connections on shared networks.
- Allow USB debugging only on a PC you control. Disconnecting a cast can leave adb authorization in place. Revoke debugging permissions on the phone when finished. Review clipboard sync before copying sensitive content.
- Windows protects pairing secrets with DPAPI. Settings, history, recordings, filenames and screenshots can still reveal personal information. Review reports and logs before sharing and avoid posting raw settings.
- Import only trusted customizations. JSON files are data. Remove personal image paths before sharing a theme.
- Report security problems privately using the [security policy](https://github.com/egkrypt/Mirror-Deck/blob/dev/1.2-beta/SECURITY.md).
