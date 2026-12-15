# Fix Connection & Troubleshooting

Open **Fix connection** from **Devices**, **Android**, any error banner, the **System Tray**, or the Windows **Taskbar Jump List**.

## Built-In Interactive Checks
Each check displays `✓` / `⚠` / `✕` in plain language and offers an explicit confirmation + UAC Fix button where safe:
1. **Bonjour / mDNS Discovery:** Checks DNS Client and Bonjour service availability. Verify actual discovery from a phone.
2. **Windows Firewall Inbound Rules:** Checks Private-profile firewall rules for Mirror Deck executables; lets you add or cleanly remove rules.
3. **Network Profile (Public vs Private):** AirPlay & ADB wireless refuse **Public** networks for safety. Shows current profile and can open Windows Network Settings or toggle to **Private** with confirmation.
4. **VPNs & Virtual Adapters (WSL / Hyper-V / VirtualBox):** Detects virtual adapters that can advertise the wrong subnet to phones and shows which LAN IPv4 interface is bound.
5. **ADB & Wireless Debugging State:** Confirms `adb` availability, USB vs Wi-Fi debugging state, and unauthorized RSA prompts.
6. **Port Conflicts:** Checks AirPlay RAOP/mirror ports for another receiver already listening.
- Click **Copy report** to copy a privacy-redacted summary suitable for GitHub issue reports.

## Common Error Messages
| Error | Cause & Resolution |
| --- | --- |
| `Private LAN required` (`PrivateRequired`) | Your Windows network profile is **Public** or you have no active private LAN. Set your Wi-Fi/Ethernet network to **Private** in Windows Settings or Fix connection. |
| `Discovery failed` | Windows mDNS / Bonjour registration timed out or VPN/virtual adapter intercepted it. Temporarily pause VPNs, confirm Windows Firewall private rule, or check **Guest Wi-Fi / Client Isolation** by testing with a phone hotspot. |
| `Listen failed` / Port busy | Another AirPlay receiver (or previous zombie process) is bound to the configured AirPlay port (`7000`/`7100`). Close the other receiver or check Fix connection. |
| `Unauthorized device` (Android) | Look at your phone screen and tap **Allow USB debugging** only for your own computer. If no prompt appears, click **Restart ADB** or toggle USB debugging off/on. |
| `Pair again` | Android wireless debugging switched randomized ports after a Wi-Fi reconnect. Open **Android → Pair** to scan QR or enter the new IP:port and code. |
| `Recorder failed` | Verify destination folder write permissions and ensure **Windows Media Features** are installed on N/KN editions of Windows. |
| Black screen in streaming/banking app | Expected OS protection (`DRM` / `FLAG_SECURE` — see [[Privacy & Security|Privacy-and-Security]]). |
| Device not found, offline or busy | Reconnect a USB data cable, unlock the device, close competing mirroring programs and refresh. Restarting adb can interrupt other tools. |
| Missing tools or required option | Check the selected adb and scrcpy paths. Use the supported scrcpy 5.1 build. |
| Device identity changed or unsafe endpoint | Confirm the intended device on the same trusted LAN. Read a fresh address and code from Wireless debugging. |
| QR pairing failed | Try code pairing. Check that the router allows discovery between clients. |
| Permission denied on Linux | Check USB permissions and authorization, then reconnect. Review any proposed udev rule before accepting. |
| Headset network restore failed | Keep the headset connected, return to USB or restart the headset before confirming a manual restart. |
| Camera cannot start | Check Android 12 or newer, close other camera apps and try the default camera resolution. |
| Screenshot, transfer or recording failed | Check write access and free space on the destination. Open the saved media before removing the source. |
| Invalid theme or layout | Return to Default. Repair the named field using the reference, then reimport. |
| Settings from a newer version | Quit and open the newer build. Changes here are temporary. |
| Update or checksum failed | Keep the installed version. Discard the invalid download. Retry using the project release page. |
