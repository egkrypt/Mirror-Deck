# Security and privacy

Please [report vulnerabilities privately](https://github.com/egkrypt/Mirror-Deck/security/advisories/new). If private reports are unavailable, request a private contact in a general issue. Keep exploit details, diagnostic files, media, addresses and credentials out of public reports.

## 1.2 development

The desktop hosts live AirPlay and native decoding in its own process. A fatal native failure can now end the desktop. The standalone receiver test path retains its isolated worker. Desktop activation accepts a fixed list of commands through a current-user pipe. Windows jobs track app-launched helpers. Other running adb servers remain independent.

The desktop listener now belongs to MirrorDeck.App.exe. Existing firewall allowances for MirrorDeck.Engine.exe do not cover this path. Review the specific program and private-subnet ports before confirming any new rules. Remove the matching rules with configure-firewall.ps1 -Remove from the app directory. To review an old path, supply -EngineExe with the original full path to MirrorDeck.Engine.exe.

## 1.1 preview

Use USB first. Android debugging authorization gives the PC broad access, including when the viewer is in mirror-only mode. Revoke debugging trust on the device when finished. Forgetting a display name in Mirror Deck does not revoke adb keys. Linux saves display labels and hashed target IDs as local user data. These records never grant permission to a new device.

Phone pairing uses a six-digit code over stdin. Legacy headset Wi-Fi is opt-in and potentially unencrypted. It exposes device port 5555 to the network. Use a trusted isolated LAN only. On Linux, network trust is your explicit choice. Returning to USB is attempted on normal disconnect. An abrupt crash can leave the port open. Restart the headset and verify debugging is off before changing networks. Do not forward that port. The optional Linux Quest rule uses pkexec for the named rule file only.

Review custom executable paths carefully. They run as you. The offered scrcpy archive is checked against an embedded SHA-256. Manual Windows update downloads check the exact asset name, length and SHA-256 from GitHub. The digest and binary share a trust source. A compromised release account could replace both. Review attestations and signatures when available. There is no silent install. No signing identity or independent audit is claimed for this preview.

## Windows receiver inherited from 1.0

## Controls

- New profiles start with wireless reception off. Turn on only the desired receiver. Previously saved choices are kept. The app checks Windows Network List Manager, refuses unknown, public, domain and mixed profiles and binds AirPlay to one active LAN IPv4 address. A two-second check turns off wireless receiving on profile failure. Use the tray to pause all receiving.
- Local approval is required for incoming sessions. Remembering a sender saves the device entry. AirPlay requests first-time pairing or an every-session PIN. Smart View requests a Windows PIN. Dialogs expire. Unlock and authorize Android debugging on the phone, then opt in to control separately. Revoke debugging on the phone to forget the PC.
- Trusted records and new persistent AirPlay private keys use [current-user Windows DPAPI](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata). Old records migrate on load and old PEM keys when used, subject to write access. Settings, receiver label, history, screenshots and recordings remain local and readable by the Windows account. ADB manages its own keys. There is no app telemetry.
- Log files rotate at 1 MiB. New app log entries use fixed messages and counters. Copied diagnostics omit raw reports, addresses and sender or computer names. Earlier logs may still contain identifiers. The optional Android tools download contacts GitHub. Discovery broadcasts the receiver name and capabilities.
- The app runs without elevation. The optional firewall action requests permission and Windows elevation for the exact engine path, Private profile, local subnet, TCP 7000 and 7100, UDP 5353, 6000, 6001 and 7011. No installer firewall changes. Before removing the app, an administrator can run `./configure-firewall.ps1 -Remove` in its directory to review and delete these path-specific rules. Check older or Windows-created broad rules separately.
- Engine messages are length limited over a current-user named pipe. Media callbacks cap packet sizes, decoding limits pixel counts, and media runs in a separate process. That process has the user's privileges.

## Remaining risks and unverified behavior

- The profile guard polls. A network change can precede shutdown. Windows classification, virtual interfaces, DNS-SD and Wi-Fi Direct behavior need live testing. A private LAN can still contain hostile peers. Existing firewall rules are untouched.
- UxPlay uses AES-CTR for mirrored video and AES-CBC for whole RAOP audio blocks. Partial audio tails, service discovery, some control traffic, headers and timing can be visible. Windows negotiates Miracast protection. No packet-level verification or end-to-end encryption guarantee. Use paired wireless debugging only. USB and HDMI are physical links with no added Mirror Deck encryption.
- Approval is necessary even with a remembered name. A name or ID alone is not proof of ownership. AirPlay PIN negotiation and key migration need verification with Apple devices. DPAPI does not protect against programs running as the same user. Check permissions on pre-existing data. Uninstall retains user data and debugging authorizations.
- Gitleaks and NuGet advisory scans, recorded media, loopback and malformed input smoke tests provide limited coverage. They cannot establish the absence of vulnerabilities in parsers, protocol libraries, ADB, drivers, codecs or the OS. No independent penetration test, exhaustive native advisory assessment or long-running fuzz campaign has been performed.
- The beta is unsigned. Windows may display an unknown publisher warning. Verify checksums. A production build should use a trusted Authenticode certificate and timestamp on the application, engine and installer.
