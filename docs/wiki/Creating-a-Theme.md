# Creating a Theme

## Option A: Visual Editor (No Coding)
1. Open **Customize → Themes**.
2. Click **Duplicate & edit** on a preset close to your goal (for example **Midnight Blue** or **Light**).
3. Use swatch/hex color pickers, typography/radius sliders, density, backdrop (`none`/`mica`/`acrylic`), and optional local background image selector.
4. Watch the **Live preview** and contrast checker (`< 4.5:1` warnings).
5. Use **Undo** / **Reset** anytime, or click **Save & apply** to store under `<DataPath>\themes\<id>.json`.

## Option B: Hand-Edit JSON (`themes/<id>.json`)
Theme files are validated against `docs/schemas/theme.schema.json`. Only local files are permitted (no scripts, no remote `http://`/`https://` image URLs, max `256 KiB` JSON, max `4 MiB` local image). Mirror Deck hot-reloads changes automatically when saved.

### Complete Valid Example Theme (`synth-night.json`)
```json
{
  "schemaVersion": 1,
  "id": "synth-night",
  "name": "Synth Night",
  "author": "Your Name",
  "version": "1.0.0",
  "base": "dark",
  "colors": {
    "background": "#0E101A",
    "surface": "#161A2B",
    "surfaceAlt": "#20263D",
    "border": "#303A5E",
    "text": "#F5F7FF",
    "textMuted": "#B4BDD8",
    "accent": "#A78BFA",
    "accentText": "#FFFFFF",
    "success": "#6EE7B7",
    "warning": "#FCD34D",
    "danger": "#FDA4AF",
    "headerBackground": "#161A2B",
    "headerText": "#F5F7FF",
    "videoBackground": "#000000",
    "selected": "#2B254F",
    "accentFill": "#7C3AED",
    "accentHover": "#6D28D9",
    "dangerFill": "#C42B1C",
    "closeHover": "#C42B1C"
  },
  "typography": {
    "fontFamily": "Segoe UI Variable Text, Segoe UI, Inter, sans-serif",
    "fallback": "Segoe UI, sans-serif",
    "baseSize": 14,
    "weight": "normal"
  },
  "shape": {
    "cornerRadius": 12,
    "borderWidth": 1
  },
  "density": "comfortable",
  "effects": {
    "shadow": true,
    "backdrop": "mica"
  },
  "deviceHeader": {
    "height": 34,
    "showBadge": true,
    "buttonStyle": "standard"
  }
}
```
