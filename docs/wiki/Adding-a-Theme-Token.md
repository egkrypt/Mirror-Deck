# Adding a Theme Token

1. **Extend `ThemeTokens` (`src/MirrorDeck.Core/ThemeTokens.cs`):**
   - Add the new property (with backward-compatible default) to the appropriate record (`ThemeColors`, `ThemeShape`, `ThemeEffects`, etc.) and update `ThemeCatalog.DefaultDark` / `DefaultLight`.
2. **Extend `ThemeDocument` & Schema (`src/MirrorDeck.Core/ThemeDocument.cs` & `docs/schemas/theme.schema.json`):**
   - Add the field to `ThemeDocument*`, update `Validate()` bounds, wire `FromTokens()` and `ToThemeTokens()`, and add the property definition to `docs/schemas/theme.schema.json`.
3. **Wire Both UI Toolkits:**
   - **Avalonia (`src/MirrorDeck.App/Design.cs`, `Shell.cs`, `AndroidViewer.cs`, `SessionGridWindow.cs`):** Expose via `Design.*` and apply in `Refresh()` / `RefreshTheme()`.
   - **WPF (`src/MirrorDeck.Receiver/ThemeManager.cs` & `PlayerOverlayWindow.xaml`):** Populate `Application.Current.Resources[...]` inside `ApplyCustomToApp(...)` and bind via `{DynamicResource ...}`.
4. **Expose in Editor (`src/MirrorDeck.App/CustomizePage.cs`):** Add control + live preview update + undo snapshot step + `Strings.json` label.
5. **Add Tests (`tests/MirrorDeck.Core.Tests/ThemeTests.cs` & `CustomizeTests.cs`):** Assert default value, validation bounds, and contrast compliance.
