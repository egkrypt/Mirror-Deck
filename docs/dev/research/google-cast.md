# Google Cast Receiver Research Spike (Z1)

## Status & Recommendation

**Research Status: DONE** · **Receiver Implementation: DEFERRED**

Official Google Cast senders (Android Quick Settings Screen Cast, YouTube, Netflix, Chrome tab casting) enforce cryptographic device-certificate attestation chained to Google's Cast Hardware Root CA. Third-party PC receivers without OEM hardware keys are rejected by official senders during the TLS/CastV2 authentication handshake. Mirror Deck will **not** attempt to extract, copy, or spoof third-party Cast device certificates.

## Protocol & Security Analysis

1. **Discovery (`_googlecast._tcp.local`)**:
   - Standard mDNS DNS-SD advertisement on port `8009` with TXT records (`id`, `md`, `fn`, `ca`, `st`, `bs`, `nf`, `rs`).
2. **Transport & Device Authentication (`CASTV2` Protobuf over TLS)**:
   - Immediately upon connecting on TCP port `8009`, official Cast senders send `urn:x-cast:com.google.cast.tp.deviceauth` `AuthChallenge`.
   - The receiver must respond with an `AuthResponse` containing:
     - `signature` signed by the receiver's device private key over the sender challenge + TLS peer certificate SHA-256.
     - `client_auth_certificate` and `intermediate_certificate` chaining up to Google's Cast ICA / Cast Root CA.
3. **Why Open Implementations Cannot Receive Official Cast Senders**:
   - Open-source Cast libraries (e.g., `pychromecast`, `node-castv2`) implement the **sender** side (talking to real Chromecast/Android TV hardware).
   - Custom self-signed receiver prototypes only work with **custom debug senders** (or patched Chrome flags) that disable Cast ICA verification — never out-of-the-box Android **Cast** tiles, YouTube, or unmodified Chrome browsers.
4. **Alternative Supported by Mirror Deck**:
   - For Android devices, Mirror Deck provides USB and Wireless ADB screen/camera mirroring (`scrcpy`), plus Samsung Smart View / Windows `MiracastReceiver` where the PC Wi-Fi adapter supports Wi-Fi Direct reception (`Z2`).
