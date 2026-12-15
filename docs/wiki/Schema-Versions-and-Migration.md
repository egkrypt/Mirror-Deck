# Schema Versions & Migration

## Current Schema Versions (`1.2.0-beta.1`)
- **Themes (`theme.schema.json`):** `schemaVersion: 1`
- **Layouts (`layout.schema.json`):** `schemaVersion: 1`
- **Key Mapping (`KeyMappingProfile`):** `schemaVersion: 1`
- **App Settings (`settings.json`):** `SettingsVersion: 2` (preserving unknown future properties via `[JsonExtensionData]`)

## Safe Broken-File Fallback Behavior
- If a theme or layout file fails schema validation, cannot be parsed as JSON, or references a higher `schemaVersion` than this binary supports:
  1. Mirror Deck records the filename and field-level error strings in `CustomizeStore.LastDiagnostics`.
  2. The **Customize** page displays an orange diagnostics banner naming the exact broken file and property.
  3. The UI automatically falls back to built-in **Default** (`default` dark/light or `default` layout) without losing your edits or crashing the window.

## Migration Notes (1.1 → 1.2)
- Existing `settings.json`, Windows DPAPI `trusted-devices`, and placements carry forward. The 1.2 settings store adds per-device view choices keyed by a hash of the mode and ID.
- New settings (`ActiveThemeId`, `ActiveLayoutId`, `AutoCheckUpdates`, `KeepAwakeDuringSessions`, `KeyMappingEnabled`, etc.) initialize safely to defaults.
