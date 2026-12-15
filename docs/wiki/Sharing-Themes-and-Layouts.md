# Sharing Themes & Layouts

## Folder Location
Custom themes and layouts live in your local Mirror Deck data folder:
- **Windows:** `%LOCALAPPDATA%\MirrorDeck\themes\` and `%LOCALAPPDATA%\MirrorDeck\layouts\`
- **Linux:** `$XDG_DATA_HOME/MirrorDeck/themes/` and `$XDG_DATA_HOME/MirrorDeck/layouts/`
Click **Customize → Open folder** to jump straight there.

## Importing & Exporting
- **Export:** Click **Export** next to any theme or layout preset to save a portable `.json` file.
- **Import JSON:** Click **Import JSON** in **Customize → Themes** or **Customize → Layouts** to validate, assign a unique slug if an ID collides with a built-in preset, copy into your folder, and activate cleanly.

## Safety Limits
- Imports larger than `256 KiB` are rejected.
- Remote `http://` or `https://` `backgroundImage` URLs and `..` path traversal sequences are rejected.
- Files modified externally while Mirror Deck is running trigger a debounced `FileSystemWatcher` hot-reload automatically.
