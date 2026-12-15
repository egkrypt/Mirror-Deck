# Customize Overview

Open the **Customize** navigation tab to tailor Mirror Deck's appearance and layout without editing code or restarting any running session.

## Two Independent Layers
- **Themes (`themes\*.json`):** Colors, typography, corner radii, spacing density, window backdrops (`mica`/`acrylic`/`none`), device-window headers, and optional local background images.
- **Layouts (`layouts\*.json`):** Main-window sidebar placement (`left`/`right`/`hidden`), width, section order & visibility, device card style (`list`/`cards`/`grid`), viewer toolbar position, compact vs standard device headers, and default multi-device grid preset.

## Built-In Presets (Read-Only)
- **Themes:** Default, Light, OLED Black, High Contrast (WCAG AA/AAA), Midnight Blue.
- **Layouts:** Default, Compact, Streamer, Presenter, Multi-device Grid.
- Built-in presets cannot be overwritten; click **Duplicate & edit** to create your own editable custom preset.

## Live Preview, Contrast Warnings & Fallback
- Changes preview live against miniature Main Window + Device Window frames and warn automatically when text/background contrast falls below WCAG AA (`4.5:1`).
- Custom themes and layouts apply live across the Avalonia main shell, tray **Appearance** submenus, open `AndroidViewer` windows, the Session Grid window, and open Windows WPF player windows (`ThemeManager` + `PlayerWindow`).
- If a hand-edited JSON file becomes invalid, Mirror Deck displays a validation banner naming the file and field and falls back safely to **Default**.
