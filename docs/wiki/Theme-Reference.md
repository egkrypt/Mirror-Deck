# Theme Reference

Every theme JSON follows `docs/schemas/theme.schema.json` (`ThemeDocument` in `src/MirrorDeck.Core/ThemeDocument.cs`).

## Root Metadata
| Field | Type | Default / Rules | Example |
| --- | --- | --- | --- |
| `schemaVersion` | integer | Must equal `1` | `1` |
| `id` | string | Lowercase slug `^[a-z0-9][a-z0-9_-]{0,47}$` | `"midnight-blue"` |
| `name` | string | 1–64 non-control characters | `"Midnight Blue"` |
| `author` | string | 1–64 non-control characters | `"Mirror Deck"` |
| `version` | string | 1–32 non-control characters | `"1.0.0"` |
| `base` | string | `"dark"` or `"light"` (used for polarity & derived defaults) | `"dark"` |
| `density` | string | `"compact"`, `"comfortable"`, or `"spacious"` | `"comfortable"` |
| `backgroundImage` | string? | Optional local `.png`/`.jpg`/`.jpeg`/`.webp` path (<= 4 MB; no `..`, no remote URLs) | `"C:\\Pictures\\bg.png"` |

## Color tokens

Each member of `colors` is a string in #RRGGBB or #AARRGGBB format. The first fourteen are required in a custom file. For a complete file see [[Creating a Theme|Creating-a-Theme]].

| Token | Default dark | Example |
| --- | --- | --- |
| `background` | `#16151E` | `#0E101A` |
| `surface` | `#252332` | `#161A2B` |
| `surfaceAlt` | `#323040` | `#20263D` |
| `border` | `#484555` | `#303A5E` |
| `text` | `#FAF9FF` | `#F5F7FF` |
| `textMuted` | `#CBC9D7` | `#B4BDD8` |
| `accent` | `#CFBCFF` | `#A78BFA` |
| `accentText` | `#FFFFFF` | `#FFFFFF` |
| `success` | `#81DBAF` | `#6EE7B7` |
| `warning` | `#FFCD80` | `#FCD34D` |
| `danger` | `#FFA49C` | `#FDA4AF` |
| `headerBackground` | `#252332` | `#161A2B` |
| `headerText` | `#FAF9FF` | `#F5F7FF` |
| `videoBackground` | `#000000` | `#000000` |
| `selected` | `#40345E` | `#2B254F` |
| `accentFill` | `#6443B0` | `#7C3AED` |
| `accentHover` | `#523596` | `#6D28D9` |
| `dangerFill` | `#B42318` | `#C42B1C` |
| `closeHover` | `#C42B1C` | `#C42B1C` |
| `overlayBackground` | `#1C1A27` | `#1C1A27` |
| `overlayBorder` | `#393647` | `#393647` |
| `overlayText` | `#FFFFFF` | `#FFFFFF` |
| `overlayMuted` | `#CBC9D7` | `#CBC9D7` |
| `overlayHover` | `#393647` | `#393647` |
| `scrim` | `#80000000` | `#80000000` |

## Typography, shape and effects

| Field | Type and range | Default | Example |
| --- | --- | --- | --- |
| typography.fontFamily | string, 1–128 characters | Segoe UI | Inter |
| typography.fallback | string, 1–128 characters | Segoe UI, Inter, sans-serif | sans-serif |
| typography.baseSize | number, 11–20 | 14 | 16 |
| typography.weight | normal, medium, semibold, bold | normal | medium |
| shape.cornerRadius | number, 0–24 | 12 | 8 |
| shape.borderWidth | number, 0–4 | 1 | 2 |
| effects.shadow | boolean | true | false |
| effects.backdrop | none, mica, acrylic | none | mica |
| deviceHeader.height | number, 26–48 | 34 | 32 |
| deviceHeader.showBadge | boolean | true | false |
| deviceHeader.buttonStyle | standard, pill, minimal | standard | pill |

Backdrop rendering depends on the desktop and operating system. A valid token can be ignored on an unsupported surface.
