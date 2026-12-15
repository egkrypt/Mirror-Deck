# Adding a Setting

1. **Add Property to `AppSettings` (`src/MirrorDeck.Core/SettingsStore.cs`):**
   - Choose a safe, non-intrusive default (off for opt-in behaviors such as autostart, update checks, or key mapping).
   - `SettingsStore` uses `[JsonExtensionData]` so unknown properties in newer configs remain preserved.
2. **Propagate Live Changes (If Receiver / Engine Relevant):**
   - Add an async or dispatcher method on `DesktopReceiver` + `MainWindow` (`src/MirrorDeck.Receiver/DesktopReceiver.cs`), or pass through `CastRequest` (`src/MirrorDeck.Core/Casting.cs`).
   - Preserve the setting when per-session options cycle (e.g. `Shell.TrayCycleSessionQuality`).
3. **Add UI & Localization (`src/MirrorDeck.App/Preferences.cs` or `Casting.cs` + `Strings.json`):**
   - Bind control change → update `Settings` → `TrySave()` → notify receiver if running (`#if WINDOWS`).
   - Wrap any Windows-only UI helpers in `#if WINDOWS` to prevent Linux `CS8321` unused-function warnings.
4. **Add Persistence & Migration Tests:** Extend `tests/MirrorDeck.Core.Tests/SettingsTests.cs`, `ReceiverOptionsTests.cs`, or `AndroidExtrasTests.cs`.
