# Coding Guidelines

1. **Preserve Cross-Platform Compilation:** Keep `MirrorDeck.Core` and `MirrorDeck.App` compiling cleanly for both `win-x64` (`#if WINDOWS`) and `linux-x64` with **zero compiler warnings**.
2. **Never Leak Secrets or PII:**
   - Never log IP addresses, MACs, device pairing keys, or passwords (`AppLog.Redact`).
   - Protect stored passwords/keys with Windows DPAPI (`TrustStore`).
   - Do not include device names or IPs in tray hover tooltips (`TrayMenuModel.MaxTooltipLength`).
3. **Never Bypass Platform Controls or DRM:** Respect `FLAG_SECURE`, FairPlay/Widevine DRM, Windows UAC prompts (explicit user consent per fix), and Private vs Public LAN checks.
4. **Honest Status & Testing:** Never report physical hardware checks as passed based on mocks or cross-builds. Document hardware checks cleanly in `docs/dev/TEST_CHECKLIST.md`.
5. **Preserve Public Reflection / Test Invariants:** Keep `ThemeManager.ApplyToApp(ThemePreference)` single-signatured for `MirrorDeck.WindowTests`, keep `PlayerWindow`'s 6-arg constructor intact, and preserve legacy `SettingsStore` migrations.
