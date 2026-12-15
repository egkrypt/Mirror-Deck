# Creating a Layout

## Option A: Layout Editor Tab
1. Open **Customize → Layouts**.
2. Click **Duplicate & edit** on an existing preset (**Default**, **Compact**, **Streamer**, **Presenter**, **Multi-device Grid**).
3. Adjust sidebar position (`left` / `right` / `hidden`), width (`160`–`320`), device card list style (`list` / `cards` / `grid`), viewer toolbar position, header style (`standard` / `compact`), default multi-device grid, and drag/reorder Devices-page sections.
4. Click **Save & apply** to see changes immediately without restarting.

## Option B: Hand-Edit JSON (`layouts/<id>.json`)
Layout files are validated against `docs/schemas/layout.schema.json`.

### Complete Valid Example Layout (`streamer-right.json`)
```json
{
  "schemaVersion": 1,
  "id": "streamer-right",
  "name": "Streamer Right Rail",
  "author": "Your Name",
  "version": "1.0.0",
  "sidebar": {
    "position": "right",
    "width": 196
  },
  "deviceListStyle": "cards",
  "sections": [
    { "id": "devices", "visible": true },
    { "id": "receivers", "visible": true },
    { "id": "quickActions", "visible": true },
    { "id": "recentDevices", "visible": false }
  ],
  "viewerToolbar": "hidden",
  "deviceHeaderStyle": "compact",
  "multiDeviceGrid": "focusStrip"
}
```
