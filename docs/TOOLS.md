# Offline tools

Choose the Genymobile [scrcpy 5.1 release](https://github.com/Genymobile/scrcpy/releases/tag/v5.1). Only download the archive matching your system. Run `Get-FileHash` in Windows PowerShell or `sha256sum` on Linux and compare every character before extracting.

| Package | SHA-256 |
|---|---|
| scrcpy-win64-v5.1.zip | c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4 |
| scrcpy-winarm64-v5.1.zip | d8ef91552640f896fd79a8d09e0ed7b8dac7fc43263e26e4203b680c7a287ddc |
| scrcpy-linux-x86_64-v5.1.tar.gz | 2baf9aa7ce484f23fea9acde48dc9d339a271c04ba36df301a6741ffa96e769e |

Keep the extracted directory together. In Settings → Advanced set both absolute executable paths. Mirror Deck invokes these binaries as your user. Avoid shared writable directories. Use USB first. For Android Wi-Fi, use Wireless debugging with a pairing code. VR Deck’s separate legacy wireless switch opens port 5555 on the headset. Use a trusted isolated LAN. Return to USB before leaving. If the app crashes, restart the headset and check that wireless debugging is off. Do not expose adb to the internet.
