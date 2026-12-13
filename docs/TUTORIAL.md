# How to use Mirror Deck

Download the [Windows x64 beta](https://github.com/egkrypt/Mirror-Deck/releases/tag/v1.0.0-beta.1). Use the setup EXE for a Start menu shortcut. For portable use extract the whole ZIP, keep the runtime folder alongside the app, then open **MirrorDeck.App.exe**.

The screenshots below are real WPF windows rendered with a temporary profile. The receiver is off in test mode and the example name is fictional.

## Connect a device

![Devices with numbered connection controls](images/connect.png)

1. Set the **receiver name**. Choose something easy to spot on your phone.
2. For Apple, switch on **AirPlay**. Put both devices on the same trusted home network. Open Control Center → Screen Mirroring and select the receiver. Enter the PIN shown on Windows and approve the request. Remember only devices you recognize.
3. For Samsung, turn on **Smart View** here, then open Smart View on your phone. If Windows cannot receive Miracast, use USB below.
4. Choose **PC only** for Windows speakers. **iPhone or iPad** mutes the PC. Select the phone speaker on the device if available. **Both** keeps the PC on. Simultaneous sound requires support from the sending app and device.

## Adjust sound

![AirPlay volume, balance and buffer controls](images/audio.png)

Open **Settings → Quality**, scroll down and select a Windows audio output. Keep PC audio enabled.

1. **PC volume** goes from 0 to 100 in steps of one. The player has its own mute button and a synchronized percentage slider.
2. **Stereo balance** moves from full left to center to full right. Enable **Mono audio** to combine the channels. Balance and mono are for the AirPlay output.
3. **AirPlay buffer** runs from 120 to 450 ms in 5 ms steps. Try 220 ms first. If music breaks up, try 350 ms. More buffering adds delay. Reset audio returns to 75% volume, center, stereo and 220 ms.

## Move and resize the picture

- Drag the picture to move the whole window. Drag a window edge or the striped bottom-right handle to resize. Leave fullscreen with F11 first.
- Click the picture to hide or show the name. Drag the name separately. H also toggles it. Double-click for fullscreen.
- Use **Ctrl+F** to cycle through Fit, Fill and Stretch. Fit keeps the full picture, Fill crops the edges and Stretch uses the whole window even if that changes proportions.
- Scroll over the picture or use **Ctrl plus + or −** for 50–400% zoom. Click the percentage or press **Ctrl+0** to reset.
- **Ctrl+T** pins above ordinary windows. Other topmost apps, exclusive fullscreen and Windows security prompts can cover it. **Ctrl+R** rotates, **Ctrl+S** saves a picture, **Ctrl+I** shows stats, and **Ctrl+W** disconnects.
- **Record** in the native player saves video-only MP4 to Videos/MirrorDeck. Stop before opening the recording. Screenshots go to Pictures/MirrorDeck. Only capture content you have permission to save.

## Android over USB or Wi-Fi

1. Select **Connect Android → Get scrcpy**. Mirror Deck verifies the download. Use a USB data cable. On the phone tap Build number seven times to enable Developer options, then enable USB debugging.
2. Unlock the phone, check the authorization prompt and approve only your own PC. Click **Refresh**, choose your device, and select **Mirror phone**. Session recording and control are opt-in.
3. For [wireless debugging](https://developer.android.com/tools/adb#connect-to-a-device-over-wi-fi), enable it on Android 11+, select pairing by code and enter the pairing address and code. Refresh after discovery. Use USB if your router blocks discovery.
4. In control mode use click, drag, wheel and typing in the separate [scrcpy window](https://github.com/Genymobile/scrcpy). Back, Home, Recent apps and Disconnect are on the control panel. The external viewer has its own resize controls. H toggles the name in the control panel. Typing in the viewer goes to the phone.
5. Disconnect stops this viewer. To revoke access, disable debugging and forget the PC on the phone. Removing a saved entry only affects Mirror Deck.

## HDMI and Apple cables

Connect your device's HDMI output to a USB capture card. An iPhone or iPad may need a video-capable USB-C or Lightning HDMI adapter. A normal PC HDMI port usually sends video out. Choose **Open capture input**, select the card and optional audio input and start preview. Control stays on the device. Hardware adds some delay.

## Change the theme or switch devices

![Dark navigation panel and device cards](images/dark.png)

Use **Settings → General** to change the whole window. **Devices** lets you rename, switch or forget remembered devices. Switching closes the current session. Restart wireless mirroring on the sender. **History** stores connection method and time only. Clear it separately.

To uninstall, close Mirror Deck from the tray and use Windows Installed apps. Portable users can remove the extracted folder. Personal data, media, separately downloaded tools and opt-in firewall rules are retained. See [security notes](../SECURITY.md).
