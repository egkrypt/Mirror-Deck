# Mirror Deck 1.0 Beta

> **In short** — Mirror your iPhone, iPad or Android phone on your Windows PC. Use AirPlay, Samsung Smart View, a USB data cable or an HDMI capture card. Android control is optional.

[Download for Windows x64](https://github.com/egkrypt/Mirror-Deck/releases/tag/v1.0.0-beta.1) · [Tutorial](docs/TUTORIAL.md) · [What still needs testing](docs/TESTING.md)

I made Mirror Deck because I wanted to put my iPad on my PC, move the screen wherever I wanted and keep using my PC. If you try it, let me know what worked and what broke. Especially the audio.

![Mirror Deck with light navigation and the available connection methods](docs/images/connect.png)

## What can it do?

| Device | How to connect | Control from the PC |
|---|---|---|
| iPhone, iPad or Mac | AirPlay over a trusted private LAN. Ethernet on the PC works. | View only |
| Samsung or another Miracast sender | Smart View on a receiver-capable Windows Wi-Fi adapter | View only |
| Android | USB debugging or paired Android 11+ wireless debugging through scrcpy | Optional mouse, keyboard and navigation |
| Phone or tablet with video output | HDMI adapter → USB capture card → PC | View only |

## How do I use it?

1. Get the **Setup EXE** or extract the **portable ZIP** and open **MirrorDeck.App.exe**. Both include the x64 .NET desktop runtime. Windows 10 22H2 or Windows 11 with Media Features is the target.
2. Open **Devices** and switch on AirPlay or Smart View. For Android USB choose **Connect Android**. For a capture card pick **Open capture input**.
3. Select the receiver on your phone and complete the prompts. Drag the picture to move it, drag the corner to resize it and scroll to zoom in or out.

## Having issues?

- **Audio cutting out?** Try **Settings → Quality → AirPlay buffer → 350 ms**. Pick the correct output, then check the player volume. Apple decides whether its own speaker can stay on.
- **Smart View unavailable?** A working Ethernet connection alone doesn't give the PC Miracast reception. Try Android USB.
- **Can't see the receiver?** Use the same trusted LAN, disconnect guest or public networks and check the receiver switch. Keep Windows Firewall enabled.
- **Black picture in one app?** Protected video can block mirroring. Try a local camera clip.

## Before you install

This is an **unsigned beta** from Krypt Technologies. Windows may show an unknown publisher warning. Compare the file hash with `SHA256SUMS.txt` on the release page. No need to turn off Defender. [Security and privacy](SECURITY.md) explains remaining risks, what stays on your PC and how to remove firewall rules.

No account. No telemetry. No cloud relay. Optional Android tools download from GitHub with a pinned checksum. [Build from source](docs/BUILD.md) · [GPL-3.0](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Milestones](https://github.com/egkrypt/Mirror-Deck/milestones)
