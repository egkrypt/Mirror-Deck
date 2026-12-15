# Layout Reference

Every layout JSON validates against `docs/schemas/layout.schema.json` (`LayoutDocument` in `src/MirrorDeck.Core/LayoutDocument.cs`).

| Field | Type | Allowed Values | Default |
| --- | --- | --- | --- |
| `schemaVersion` | integer | `1` | `1` |
| `id` | string | `^[a-z0-9][a-z0-9_-]{0,47}$` | `"default"` |
| `name` | string | 1–64 non-control chars | `"Default"` |
| `author` | string | 1–64 non-control chars | `"Mirror Deck"` |
| `version` | string | 1–32 non-control chars | `"1.0.0"` |
| `sidebar.position` | string | `"left"`, `"right"`, `"hidden"` (renders compact top nav bar) | `"left"` |
| `sidebar.width` | integer | `160` to `320` px | `208` |
| `deviceListStyle` | string | `"list"`, `"cards"`, `"grid"` | `"cards"` |
| `sections` | array | Unique non-empty list of `{ "id": "receivers" \| "devices" \| "quickActions" \| "recentDevices", "visible": bool }` | `[receivers, devices, quickActions, recentDevices]` |
| `viewerToolbar` | string | `"bottom"`, `"top"`, `"left"`, `"right"`, `"floating"`, `"hidden"` | `"bottom"` |
| `deviceHeaderStyle` | string | `"standard"` (34 px), `"compact"` (28 px) | `"standard"` |
| `multiDeviceGrid` | string | `"auto"`, `"1x2"`, `"2x2"`, `"focusStrip"` | `"auto"` |
