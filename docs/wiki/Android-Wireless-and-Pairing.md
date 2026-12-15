# Android Wireless & Pairing

Mirror Deck connects wirelessly to Android devices over private Wi-Fi networks using **Android 11+ Wireless Debugging** or USB-bootstrapped TCP/IP debugging.

## Android 11+ QR Code Pairing (Recommended)
1. Connect your PC and Android phone to the same **private** Wi-Fi network.
2. Open **Android → Pair** in Mirror Deck.
3. On your phone go to **Developer options → Wireless debugging → Pair device with QR code**.
4. Point the phone camera at the QR code shown in Mirror Deck.
5. Mirror Deck polls `adb mdns services` for `_adb-tls-pairing._tcp`, validates the private IPv4 address, and pairs automatically using stdin `adb pair` (passwords never appear in command-line arguments).

> *Troubleshooting mDNS:* If the phone scans the QR code cleanly but doesn't appear, check whether router **AP / Client Isolation** or Windows Firewall blocks mDNS, or switch to the 6-digit pairing code method below.

## Manual 6-Digit Pairing Code
1. On your phone open **Developer options → Wireless debugging → Pair device with pairing code**.
2. Copy the displayed `IP:Port` and 6-digit code into **Android → Pair** in Mirror Deck and click **Pair**.

## Auto-Reconnect
Enable **Auto-reconnect known Android devices** in **Android** or **Settings** to automatically begin mirroring once when a trusted non-blocked USB or wireless Android target comes online. Disconnecting manually waits until the device unplugs or disappears before re-arming.
