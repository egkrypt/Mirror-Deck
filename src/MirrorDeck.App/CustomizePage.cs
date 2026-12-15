using Avalonia.Controls.Primitives;
using Avalonia.Platform.Storage;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private bool customizeLayoutsTab;
    private ThemeDocument? draftTheme, baselineTheme;
    private readonly Stack<ThemeDocument> themeUndo = new();
    private LayoutDocument? draftLayout, baselineLayout;
    private readonly Stack<LayoutDocument> layoutUndo = new();

    internal void ApplyCustomizationLive()
    {
        var layout = customize.ResolveActiveLayout(Settings.ActiveLayoutId);
        var tokens = ResolveEffectiveThemeTokens();
        Refresh();
        foreach (var c in activeCasts.Values)
            c.Session.Window?.RefreshTheme();
        gridWindow?.RefreshTheme();
        RefreshTray();
#if WINDOWS
        if (receiver != null)
            _ = receiver.ApplyCustomization(Settings.Theme, tokens, Settings.ToolbarPosition, string.Equals(layout.DeviceHeaderStyle, "compact", StringComparison.OrdinalIgnoreCase));
#endif
    }

    private Control CustomizePanel()
    {
        var themesTab = ActionButton(T("ThemesTab"), () =>
        {
            customizeLayoutsTab = false;
            Refresh();
        }, !customizeLayoutsTab);
        var layoutsTab = ActionButton(T("LayoutsTab"), () =>
        {
            customizeLayoutsTab = true;
            Refresh();
        }, customizeLayoutsTab);

        var rootStack = Stack(Row(themesTab, layoutsTab));
        rootStack.Spacing = CardPadding;

        _ = customize.ResolveActiveTheme(Settings.ActiveThemeId, out bool themeFallback);
        _ = customize.ResolveActiveLayout(Settings.ActiveLayoutId, out bool layoutFallback);
        var diagnostics = customize.LastDiagnostics;
        if (themeFallback || layoutFallback || diagnostics.Count > 0)
        {
            var warnStack = Stack(Label(T("CustomizeDiagnosticsTitle"), Body, true, WarningBrush));
            if (themeFallback || layoutFallback)
                warnStack.Children.Add(Label(T("CustomizeFallbackNotice"), Caption, false, WarningBrush));
            foreach (var diag in diagnostics)
                warnStack.Children.Add(Label($"{diag.Kind} '{diag.FileName}': {string.Join("; ", diag.Errors)}", Caption, false, Sub));
            rootStack.Children.Add(Card(warnStack));
        }

        if (customizeLayoutsTab)
        {
            if (draftLayout != null)
                rootStack.Children.Add(LayoutEditorPanel());
            else
                rootStack.Children.Add(LayoutListPanel());
        }
        else
        {
            if (draftTheme != null)
                rootStack.Children.Add(ThemeEditorPanel());
            else
                rootStack.Children.Add(ThemeListPanel());
        }

        return rootStack;
    }

    private Control ThemeListPanel()
    {
        var all = customize.LoadAllThemes();
        var activeId = Settings.ActiveThemeId;
        var list = Stack();
        list.Children.Add(Split(
            Label(T("CustomizeThemesHint"), Body, false, Sub),
            Row(
                ActionButton(T("ImportJson"), () => _ = ImportCustomizeAsync(isLayout: false)),
                ActionButton(T("CustomizeOpenFolder"), () =>
                {
                    try { Directory.CreateDirectory(customize.ThemesDirectory); Link(customize.ThemesDirectory); }
                    catch { Notify("Failed"); }
                }))));

        foreach (var item in all)
        {
            var theme = item;
            bool isBuiltIn = CustomizePresets.IsBuiltInThemeId(theme.Id);
            bool isActive = string.Equals(theme.Id, activeId, StringComparison.OrdinalIgnoreCase);

            var title = Row(
                BuildSwatchStrip(theme),
                Label(theme.Name + (isActive ? " ✓" : string.Empty), Body, true),
                Label(isBuiltIn ? T("BuiltInTag") : theme.Id, Caption, false, Sub));

            var actions = Row();
            actions.Children.Add(ActionButton(T(isActive ? "ActiveTag" : "Apply"), () =>
            {
                Settings.ActiveThemeId = theme.Id;
                TrySave();
                ApplyCustomizationLive();
            }, !isActive));

            actions.Children.Add(ActionButton(T("DuplicateAndEdit"), () =>
            {
                var taken = customize.LoadAllThemes().Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string newId = CustomizePresets.MakeUniqueId(theme.Name + " Copy", taken);
                var copy = CustomizePresets.DuplicateTheme(theme, newId, $"{theme.Name} Copy");
                baselineTheme = copy;
                draftTheme = copy;
                themeUndo.Clear();
                Refresh();
            }));

            actions.Children.Add(ActionButton(T("ExportJson"), () => _ = ExportCustomizeAsync(theme.Id, isLayout: false)));

            if (!isBuiltIn)
            {
                actions.Children.Add(ActionButton(T("Edit"), () =>
                {
                    baselineTheme = theme;
                    draftTheme = theme;
                    themeUndo.Clear();
                    Refresh();
                }));
                actions.Children.Add(ActionButton(T("Rename"), () => PromptRenameTheme(theme)));
                actions.Children.Add(ActionButton(T("Delete"), () =>
                {
                    customize.DeleteTheme(theme.Id);
                    if (string.Equals(Settings.ActiveThemeId, theme.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        Settings.ActiveThemeId = "default";
                        TrySave();
                    }
                    ApplyCustomizationLive();
                }));
            }

            list.Children.Add(Card(Split(title, actions)));
        }

        return list;
    }

    private Control LayoutListPanel()
    {
        var all = customize.LoadAllLayouts();
        var activeId = Settings.ActiveLayoutId;
        var list = Stack();
        list.Children.Add(Split(
            Label(T("CustomizeLayoutsHint"), Body, false, Sub),
            Row(
                ActionButton(T("ImportJson"), () => _ = ImportCustomizeAsync(isLayout: true)),
                ActionButton(T("CustomizeOpenFolder"), () =>
                {
                    try { Directory.CreateDirectory(customize.LayoutsDirectory); Link(customize.LayoutsDirectory); }
                    catch { Notify("Failed"); }
                }))));

        foreach (var item in all)
        {
            var layout = item;
            bool isBuiltIn = CustomizePresets.IsBuiltInLayoutId(layout.Id);
            bool isActive = string.Equals(layout.Id, activeId, StringComparison.OrdinalIgnoreCase);

            var title = Stack(
                Row(Label(layout.Name + (isActive ? " ✓" : string.Empty), Body, true),
                    Label(isBuiltIn ? T("BuiltInTag") : layout.Id, Caption, false, Sub)),
                Label($"{layout.Sidebar.Position} {layout.Sidebar.Width}px · {layout.DeviceListStyle} · toolbar {layout.ViewerToolbar}", Caption, false, Sub));

            var actions = Row();
            actions.Children.Add(ActionButton(T(isActive ? "ActiveTag" : "Apply"), () =>
            {
                Settings.ActiveLayoutId = layout.Id;
                Settings.ToolbarPosition = layout.ToToolbarPosition();
                TrySave();
                ApplyCustomizationLive();
            }, !isActive));

            actions.Children.Add(ActionButton(T("DuplicateAndEdit"), () =>
            {
                var taken = customize.LoadAllLayouts().Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string newId = CustomizePresets.MakeUniqueId(layout.Name + " Copy", taken);
                var copy = CustomizePresets.DuplicateLayout(layout, newId, $"{layout.Name} Copy");
                baselineLayout = copy;
                draftLayout = copy;
                layoutUndo.Clear();
                Refresh();
            }));

            actions.Children.Add(ActionButton(T("ExportJson"), () => _ = ExportCustomizeAsync(layout.Id, isLayout: true)));

            if (!isBuiltIn)
            {
                actions.Children.Add(ActionButton(T("Edit"), () =>
                {
                    baselineLayout = layout;
                    draftLayout = layout;
                    layoutUndo.Clear();
                    Refresh();
                }));
                actions.Children.Add(ActionButton(T("Rename"), () => PromptRenameLayout(layout)));
                actions.Children.Add(ActionButton(T("Delete"), () =>
                {
                    customize.DeleteLayout(layout.Id);
                    if (string.Equals(Settings.ActiveLayoutId, layout.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        Settings.ActiveLayoutId = "default";
                        TrySave();
                    }
                    ApplyCustomizationLive();
                }));
            }

            list.Children.Add(Card(Split(title, actions)));
        }

        return list;
    }

    private async Task ImportCustomizeAsync(bool isLayout)
    {
        var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (sp == null) return;
        var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("ImportJson"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;

        IReadOnlyList<string> errors;
        if (isLayout)
        {
            var (imported, errs) = customize.ImportLayoutFile(path);
            errors = errs;
            if (imported != null)
            {
                Settings.ActiveLayoutId = imported.Id;
                Settings.ToolbarPosition = imported.ToToolbarPosition();
                TrySave();
                ApplyCustomizationLive();
                Notify("Saved");
                return;
            }
        }
        else
        {
            var (imported, errs) = customize.ImportThemeFile(path);
            errors = errs;
            if (imported != null)
            {
                Settings.ActiveThemeId = imported.Id;
                TrySave();
                ApplyCustomizationLive();
                Notify("Saved");
                return;
            }
        }

        Details(T("CustomizeDiagnosticsTitle"), Label(string.Join("\n", errors)));
    }

    private async Task ExportCustomizeAsync(string id, bool isLayout)
    {
        var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (sp == null) return;
        var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("ExportJson"),
            SuggestedFileName = $"{id}.json",
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;

        var (ok, err) = isLayout ? customize.ExportLayoutFile(id, path) : customize.ExportThemeFile(id, path);
        if (ok) Notify("Saved");
        else Details(T("Failed"), Label(err ?? T("Failed")));
    }

    private void PromptRenameTheme(ThemeDocument theme)
    {
        var box = Field("ThemeNameLabel", theme.Name, 64);
        Details(T("Rename"), Stack(box, ActionButton(T("Save"), () =>
        {
            var (updated, errs) = customize.RenameTheme(theme.Id, box.Text ?? "");
            if (updated == null) { Notify("Failed"); return; }
            CloseDetails();
            Refresh();
        }, true)));
    }

    private void PromptRenameLayout(LayoutDocument layout)
    {
        var box = Field("LayoutNameLabel", layout.Name, 64);
        Details(T("Rename"), Stack(box, ActionButton(T("Save"), () =>
        {
            var (updated, errs) = customize.RenameLayout(layout.Id, box.Text ?? "");
            if (updated == null) { Notify("Failed"); return; }
            CloseDetails();
            Refresh();
        }, true)));
    }

    private static Control BuildSwatchStrip(ThemeDocument theme)
    {
        var row = Row();
        row.Spacing = 3;
        foreach (var hex in new[] { theme.Colors.Background, theme.Colors.Surface, theme.Colors.AccentFill ?? theme.Colors.Accent, theme.Colors.Text })
        {
            row.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new(3),
                Background = ParseSafeBrush(hex, Brushes.Gray),
                BorderBrush = Edge,
                BorderThickness = new(1)
            });
        }
        return row;
    }

    private static IBrush ParseSafeBrush(string? hex, IBrush fallback)
    {
        if (ThemeCatalog.IsValidHexColor(hex))
        {
            try { return Brush.Parse(hex!); }
            catch { }
        }
        return fallback;
    }

    private Control ThemeEditorPanel()
    {
        var draft = draftTheme!;
        var previewHost = new StackPanel { Spacing = Unit };
        var warningsHost = new StackPanel { Spacing = 4 };
        var errorBanner = Label("", Caption, false, DangerBrush);
        errorBanner.IsVisible = false;

        void RefreshPreview()
        {
            previewHost.Children.Clear();
            warningsHost.Children.Clear();

            var d = draftTheme!;
            var c = d.Colors;
            var bg = ParseSafeBrush(c.Background, Bg);
            var surf = ParseSafeBrush(c.Surface, Surface);
            var surfAlt = ParseSafeBrush(c.SurfaceAlt, SurfaceAlt);
            var edge = ParseSafeBrush(c.Border, Edge);
            var txt = ParseSafeBrush(c.Text, TextColor);
            var muted = ParseSafeBrush(c.TextMuted, Sub);
            var accFill = ParseSafeBrush(c.AccentFill ?? c.Accent, Fill);
            var accTxt = ParseSafeBrush(c.AccentText, AccentText);
            var okBrush = ParseSafeBrush(c.Success, Green);
            var hdrBg = ParseSafeBrush(c.HeaderBackground, HeaderBg);
            var hdrTxt = ParseSafeBrush(c.HeaderText, HeaderText);
            var vidBg = ParseSafeBrush(c.VideoBackground, VideoBg);
            double rad = Math.Clamp(d.Shape.CornerRadius, 0, 24);
            double bw = Math.Clamp(d.Shape.BorderWidth, 0, 4);
            double baseSz = Math.Clamp(d.Typography.BaseSize, 11, 20);

            var miniNav = new Border
            {
                Width = 76,
                Background = surf,
                BorderBrush = edge,
                BorderThickness = new(0, 0, bw, 0),
                Padding = new(8),
                Child = Stack(
                    new Border { Background = ParseSafeBrush(c.Selected ?? c.SurfaceAlt, Design.Selected), CornerRadius = new(4), Padding = new(6, 4), Child = Label("Devices", Math.Max(10, baseSz - 2), true, txt) },
                    Label("VR Deck", Math.Max(10, baseSz - 2), false, muted),
                    Label("Settings", Math.Max(10, baseSz - 2), false, muted))
            };

            var sampleCard = new Border
            {
                Background = surf,
                BorderBrush = edge,
                BorderThickness = new(bw),
                CornerRadius = new(rad),
                Padding = new(10),
                Child = Stack(
                    Split(Label("AirPlay", baseSz, true, txt),
                        new Border { Background = surfAlt, CornerRadius = new(10), Padding = new(6, 2), Child = Label("✓ Ready", 11, false, okBrush) }),
                    Label("Sample phone ready on local Wi-Fi.", Math.Max(10, baseSz - 1), false, muted),
                    new Border { Background = accFill, CornerRadius = new(Math.Max(0, rad * 0.67)), Padding = new(10, 5), HorizontalAlignment = HorizontalAlignment.Left, Child = Label("Connect", Math.Max(10, baseSz - 1), true, accTxt) })
            };

            var miniMain = new Border
            {
                Background = bg,
                BorderBrush = edge,
                BorderThickness = new(bw),
                CornerRadius = new(rad),
                ClipToBounds = true,
                Height = 148,
                Child = Split(miniNav, new Border { Padding = new(10), Child = sampleCard }, "Auto,*")
            };

            var badge = new Border { Background = surfAlt, CornerRadius = new(4), Padding = new(5, 1), Child = Label("AirPlay", 10, true, ParseSafeBrush(c.Accent, Purple)) };
            badge.IsVisible = d.DeviceHeader.ShowBadge;
            var miniHeader = new Border
            {
                Height = Math.Clamp(d.DeviceHeader.Height, 26, 48),
                Background = hdrBg,
                BorderBrush = edge,
                BorderThickness = new(0, 0, 0, Math.Min(1, bw)),
                Padding = new(10, 0),
                Child = Split(Row(Label("iPhone 16 Pro", Math.Max(10, baseSz - 1), true, hdrTxt), badge),
                    Label("—   ⛶   ✕", 11, false, hdrTxt))
            };

            var miniDevice = new Border
            {
                BorderBrush = edge,
                BorderThickness = new(bw),
                CornerRadius = new(Math.Max(0, rad * 0.5)),
                ClipToBounds = true,
                Height = 148,
                Background = vidBg,
                Child = Stack(miniHeader, new Border
                {
                    Height = 148 - Math.Clamp(d.DeviceHeader.Height, 26, 48),
                    Child = new Grid
                    {
                        Children =
                        {
                            new TextBlock { Text = "16:9 Clean Video Surface", Foreground = muted, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                            new Border
                            {
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Bottom,
                                Margin = new(0, 0, 0, 8),
                                Padding = new(8, 4),
                                CornerRadius = new(6),
                                Background = surf,
                                BorderBrush = edge,
                                BorderThickness = new(1),
                                Child = Label("↺  ↻  100%  Fit  📷  ●  ⛶", 10, false, txt)
                            }
                        }
                    }
                })
            };

            previewHost.Children.Add(Split(miniMain, miniDevice, "*,*"));

            foreach (var w in CustomizePresets.ComputeContrastWarnings(d))
                warningsHost.Children.Add(Label("⚠ " + w, Caption, false, WarningBrush));
        }

        void UpdateDraft(ThemeDocument next)
        {
            if (draftTheme != null) themeUndo.Push(draftTheme);
            draftTheme = next;
            RefreshPreview();
        }

        var nameBox = Field("ThemeNameLabel", draft.Name, 64);
        nameBox.TextChanged += (_, _) => draftTheme = draftTheme! with { Name = nameBox.Text?.Trim() ?? draft.Name };

        string[] bases = ["dark", "light"];
        var baseChoice = Choice("BaseTheme", bases, string.Equals(draft.Base, "light", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        baseChoice.SelectionChanged += (_, _) => UpdateDraft(draftTheme! with { Base = bases[Math.Max(0, baseChoice.SelectedIndex)] });

        string[] densities = ["compact", "comfortable", "spacious"];
        var densityChoice = Choice("ThemeDensity", densities, Math.Max(0, Array.IndexOf(densities, draft.Density)));
        densityChoice.SelectionChanged += (_, _) => UpdateDraft(draftTheme! with { Density = densities[Math.Max(0, densityChoice.SelectedIndex)] });

        string[] backdrops = ["none", "mica", "acrylic"];
        var backdropChoice = Choice("ThemeBackdrop", backdrops, Math.Max(0, Array.IndexOf(backdrops, draft.Effects.Backdrop)));
        backdropChoice.SelectionChanged += (_, _) => UpdateDraft(draftTheme! with { Effects = draftTheme.Effects with { Backdrop = backdrops[Math.Max(0, backdropChoice.SelectedIndex)] } });

        string[] buttonStyles = ["standard", "pill", "minimal"];
        var btnStyleChoice = Choice("HeaderButtonStyle", buttonStyles, Math.Max(0, Array.IndexOf(buttonStyles, draft.DeviceHeader.ButtonStyle)));
        btnStyleChoice.SelectionChanged += (_, _) => UpdateDraft(draftTheme! with { DeviceHeader = draftTheme.DeviceHeader with { ButtonStyle = buttonStyles[Math.Max(0, btnStyleChoice.SelectedIndex)] } });

        var showBadge = Toggle("ShowHeaderBadge", draft.DeviceHeader.ShowBadge);
        showBadge.IsCheckedChanged += (_, _) => UpdateDraft(draftTheme! with { DeviceHeader = draftTheme.DeviceHeader with { ShowBadge = showBadge.IsChecked == true } });

        var radiusVal = Label($"{draft.Shape.CornerRadius:0} px", Caption, false, Sub);
        var radiusSlider = new Slider { Minimum = 0, Maximum = 24, Value = draft.Shape.CornerRadius, IsSnapToTickEnabled = true, TickFrequency = 1 };
        radiusSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || Math.Abs(radiusSlider.Value - draftTheme!.Shape.CornerRadius) < 0.1) return;
            radiusVal.Text = $"{radiusSlider.Value:0} px";
            UpdateDraft(draftTheme! with { Shape = draftTheme.Shape with { CornerRadius = Math.Round(radiusSlider.Value) } });
        };

        var borderVal = Label($"{draft.Shape.BorderWidth:0} px", Caption, false, Sub);
        var borderSlider = new Slider { Minimum = 0, Maximum = 4, Value = draft.Shape.BorderWidth, IsSnapToTickEnabled = true, TickFrequency = 1 };
        borderSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || Math.Abs(borderSlider.Value - draftTheme!.Shape.BorderWidth) < 0.1) return;
            borderVal.Text = $"{borderSlider.Value:0} px";
            UpdateDraft(draftTheme! with { Shape = draftTheme.Shape with { BorderWidth = Math.Round(borderSlider.Value) } });
        };

        var sizeVal = Label($"{draft.Typography.BaseSize:0} pt", Caption, false, Sub);
        var sizeSlider = new Slider { Minimum = 11, Maximum = 20, Value = draft.Typography.BaseSize, IsSnapToTickEnabled = true, TickFrequency = 1 };
        sizeSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || Math.Abs(sizeSlider.Value - draftTheme!.Typography.BaseSize) < 0.1) return;
            sizeVal.Text = $"{sizeSlider.Value:0} pt";
            UpdateDraft(draftTheme! with { Typography = draftTheme.Typography with { BaseSize = Math.Round(sizeSlider.Value) } });
        };

        var hdrVal = Label($"{draft.DeviceHeader.Height:0} px", Caption, false, Sub);
        var hdrSlider = new Slider { Minimum = 26, Maximum = 48, Value = draft.DeviceHeader.Height, IsSnapToTickEnabled = true, TickFrequency = 1 };
        hdrSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || Math.Abs(hdrSlider.Value - draftTheme!.DeviceHeader.Height) < 0.1) return;
            hdrVal.Text = $"{hdrSlider.Value:0} px";
            UpdateDraft(draftTheme! with { DeviceHeader = draftTheme.DeviceHeader with { Height = Math.Round(hdrSlider.Value) } });
        };

        var bgImageBox = Field("BackgroundImageHint", draft.BackgroundImage ?? string.Empty, 260);
        bgImageBox.TextChanged += (_, _) =>
        {
            string? val = string.IsNullOrWhiteSpace(bgImageBox.Text) ? null : bgImageBox.Text.Trim();
            draftTheme = draftTheme! with { BackgroundImage = val };
        };

        var colorsGrid = new StackPanel { Spacing = Unit };
        void AddColorRow(string label, Func<ThemeDocumentColors, string> getter, Func<ThemeDocumentColors, string, ThemeDocumentColors> setter)
        {
            var swatch = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new(6),
                BorderBrush = Edge,
                BorderThickness = new(1),
                Background = ParseSafeBrush(getter(draftTheme!.Colors), Brushes.Transparent)
            };
            var hexBox = Field("HexPlaceholder", getter(draftTheme!.Colors), 9);
            hexBox.Width = 110;
            hexBox.TextChanged += (_, _) =>
            {
                string raw = hexBox.Text?.Trim() ?? string.Empty;
                if (!ThemeCatalog.IsValidHexColor(raw)) return;
                swatch.Background = ParseSafeBrush(raw, Brushes.Transparent);
                if (!string.Equals(getter(draftTheme!.Colors), raw, StringComparison.OrdinalIgnoreCase))
                    UpdateDraft(draftTheme! with { Colors = setter(draftTheme.Colors, raw) });
            };

            string[] quickPalette = ["#16151E", "#000000", "#0B1220", "#FFFFFF", "#F7F7F8", "#252332", "#131E33", "#6443B0", "#2563EB", "#FFD84D", "#FAF9FF", "#18181B", "#81DBAF", "#FFA49C"];
            var pickBtn = ActionButton(T("PickColor"), () => {});
            var paletteWrap = new WrapPanel { MaxWidth = 200 };
            var fly = new Flyout { Content = paletteWrap };
            foreach (var pHex in quickPalette)
            {
                var p = new Button
                {
                    Width = 24, Height = 24, Margin = new(2), Padding = new(0),
                    Background = ParseSafeBrush(pHex, Brushes.Gray), BorderBrush = Edge, BorderThickness = new(1)
                };
                p.Click += (_, _) => { fly.Hide(); hexBox.Text = pHex; };
                paletteWrap.Children.Add(p);
            }
            pickBtn.Flyout = fly;

            colorsGrid.Children.Add(Split(Label(label), Row(swatch, hexBox, pickBtn)));
        }

        AddColorRow(T("ColorBackground"), c => c.Background, (c, v) => c with { Background = v });
        AddColorRow(T("ColorSurface"), c => c.Surface, (c, v) => c with { Surface = v });
        AddColorRow(T("ColorSurfaceAlt"), c => c.SurfaceAlt, (c, v) => c with { SurfaceAlt = v });
        AddColorRow(T("ColorBorder"), c => c.Border, (c, v) => c with { Border = v });
        AddColorRow(T("ColorText"), c => c.Text, (c, v) => c with { Text = v });
        AddColorRow(T("ColorTextMuted"), c => c.TextMuted, (c, v) => c with { TextMuted = v });
        AddColorRow(T("ColorAccent"), c => c.AccentFill ?? c.Accent, (c, v) => c with { Accent = v, AccentFill = v });
        AddColorRow(T("ColorAccentText"), c => c.AccentText, (c, v) => c with { AccentText = v });
        AddColorRow(T("ColorHeaderBg"), c => c.HeaderBackground, (c, v) => c with { HeaderBackground = v });
        AddColorRow(T("ColorHeaderText"), c => c.HeaderText, (c, v) => c with { HeaderText = v });
        AddColorRow(T("ColorVideoBg"), c => c.VideoBackground, (c, v) => c with { VideoBackground = v });
        AddColorRow(T("ColorSuccess"), c => c.Success, (c, v) => c with { Success = v });
        AddColorRow(T("ColorWarning"), c => c.Warning, (c, v) => c with { Warning = v });
        AddColorRow(T("ColorDanger"), c => c.Danger, (c, v) => c with { Danger = v });

        RefreshPreview();

        var editorButtons = Row(
            ActionButton(T("Back"), () => { draftTheme = baselineTheme = null; themeUndo.Clear(); Refresh(); }),
            ActionButton(T("Undo"), () =>
            {
                if (themeUndo.Count == 0) return;
                draftTheme = themeUndo.Pop();
                Refresh();
            }),
            ActionButton(T("Reset"), () =>
            {
                if (baselineTheme == null) return;
                themeUndo.Clear();
                draftTheme = baselineTheme;
                Refresh();
            }),
            ActionButton(T("SaveAndApply"), () =>
            {
                var (ok, errs) = customize.SaveTheme(draftTheme!);
                if (!ok)
                {
                    errorBanner.Text = string.Join(" · ", errs);
                    errorBanner.IsVisible = true;
                    return;
                }
                Settings.ActiveThemeId = draftTheme!.Id;
                TrySave();
                draftTheme = baselineTheme = null;
                themeUndo.Clear();
                ApplyCustomizationLive();
                Notify("Saved");
            }, true));

        return Stack(
            Card(Stack(Label(T("LivePreview"), Heading, true), previewHost, warningsHost)),
            Card(Stack(
                Label(T("ThemeEditorTitle") + $" ({draft.Id})", Heading, true),
                errorBanner,
                Label(T("ThemeNameLabel")), nameBox,
                Split(Label(T("BaseTheme")), baseChoice),
                Split(Label(T("ThemeDensity")), densityChoice),
                Split(Label(T("ThemeBackdrop")), backdropChoice),
                Split(Label(T("CornerRadius")), Row(radiusSlider, radiusVal)),
                Split(Label(T("BorderWidthLabel")), Row(borderSlider, borderVal)),
                Split(Label(T("FontSizeLabel")), Row(sizeSlider, sizeVal)),
                Split(Label(T("DeviceHeaderHeight")), Row(hdrSlider, hdrVal)),
                Split(Label(T("HeaderButtonStyle")), btnStyleChoice),
                showBadge,
                Label(T("BackgroundImageLabel")), bgImageBox)),
            Card(Stack(Label(T("ColorsSection"), Heading, true), colorsGrid)),
            editorButtons);
    }

    private Control LayoutEditorPanel()
    {
        var draft = draftLayout!;
        var previewHost = new StackPanel { Spacing = Unit };
        var errorBanner = Label("", Caption, false, DangerBrush);
        errorBanner.IsVisible = false;

        void RefreshLayoutPreview()
        {
            previewHost.Children.Clear();
            var d = draftLayout!;
            var sectionChips = Stack();
            foreach (var sec in d.Sections.Where(s => s.Visible))
                sectionChips.Children.Add(new Border { Background = SurfaceAlt, CornerRadius = new(4), Padding = new(8, 3), Child = Label($"{sec.Id} ({d.DeviceListStyle})", 11) });

            var mainPreview = d.Sidebar.Position switch
            {
                "right" => (Control)Split(sectionChips, new Border { Width = Math.Round(d.Sidebar.Width * 0.45), Background = SurfaceAlt, CornerRadius = new(4), Padding = new(6), Child = Label("Sidebar", 11) }, "*,Auto"),
                "hidden" => Stack(new Border { Background = SurfaceAlt, CornerRadius = new(4), Padding = new(6, 3), Child = Label("Top navigation bar", 11) }, sectionChips),
                _ => Split(new Border { Width = Math.Round(d.Sidebar.Width * 0.45), Background = SurfaceAlt, CornerRadius = new(4), Padding = new(6), Child = Label("Sidebar", 11) }, sectionChips, "Auto,*")
            };

            previewHost.Children.Add(new Border
            {
                Background = Bg,
                BorderBrush = Edge,
                BorderThickness = new(BorderWidth),
                CornerRadius = new(Radius),
                Padding = new(10),
                Child = Stack(mainPreview, Label($"Toolbar: {d.ViewerToolbar} · Header: {d.DeviceHeaderStyle} · Grid: {d.MultiDeviceGrid}", Caption, false, Sub))
            });
        }

        void UpdateDraft(LayoutDocument next)
        {
            if (draftLayout != null) layoutUndo.Push(draftLayout);
            draftLayout = next;
            RefreshLayoutPreview();
        }

        var nameBox = Field("LayoutNameLabel", draft.Name, 64);
        nameBox.TextChanged += (_, _) => draftLayout = draftLayout! with { Name = nameBox.Text?.Trim() ?? draft.Name };

        string[] sbPos = ["left", "right", "hidden"];
        var sbChoice = Choice("SidebarPosition", sbPos, Math.Max(0, Array.IndexOf(sbPos, draft.Sidebar.Position)));
        sbChoice.SelectionChanged += (_, _) => UpdateDraft(draftLayout! with { Sidebar = draftLayout.Sidebar with { Position = sbPos[Math.Max(0, sbChoice.SelectedIndex)] } });

        var sbWidthVal = Label($"{draft.Sidebar.Width} px", Caption, false, Sub);
        var sbWidthSlider = new Slider { Minimum = 160, Maximum = 320, Value = draft.Sidebar.Width, IsSnapToTickEnabled = true, TickFrequency = 4 };
        sbWidthSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || (int)Math.Round(sbWidthSlider.Value) == draftLayout!.Sidebar.Width) return;
            int w = (int)Math.Round(sbWidthSlider.Value);
            sbWidthVal.Text = $"{w} px";
            UpdateDraft(draftLayout! with { Sidebar = draftLayout.Sidebar with { Width = w } });
        };

        string[] listStyles = ["list", "cards", "grid"];
        var listStyleChoice = Choice("DeviceListStyleLabel", listStyles, Math.Max(0, Array.IndexOf(listStyles, draft.DeviceListStyle)));
        listStyleChoice.SelectionChanged += (_, _) => UpdateDraft(draftLayout! with { DeviceListStyle = listStyles[Math.Max(0, listStyleChoice.SelectedIndex)] });

        string[] toolbars = ["bottom", "top", "left", "right", "floating", "hidden"];
        var tbChoice = Choice("ToolbarPosition", toolbars, Math.Max(0, Array.IndexOf(toolbars, draft.ViewerToolbar)));
        tbChoice.SelectionChanged += (_, _) => UpdateDraft(draftLayout! with { ViewerToolbar = toolbars[Math.Max(0, tbChoice.SelectedIndex)] });

        string[] headerStyles = ["standard", "compact"];
        var hdrChoice = Choice("DeviceHeaderStyleLabel", headerStyles, Math.Max(0, Array.IndexOf(headerStyles, draft.DeviceHeaderStyle)));
        hdrChoice.SelectionChanged += (_, _) => UpdateDraft(draftLayout! with { DeviceHeaderStyle = headerStyles[Math.Max(0, hdrChoice.SelectedIndex)] });

        string[] grids = ["auto", "1x2", "2x2", "focusStrip"];
        var gridChoice = Choice("MultiDeviceGridLabel", grids, Math.Max(0, Array.IndexOf(grids, draft.MultiDeviceGrid)));
        gridChoice.SelectionChanged += (_, _) => UpdateDraft(draftLayout! with { MultiDeviceGrid = grids[Math.Max(0, gridChoice.SelectedIndex)] });

        var sectionsList = Stack();
        void RebuildSections()
        {
            sectionsList.Children.Clear();
            var secs = draftLayout!.Sections;
            for (int i = 0; i < secs.Count; i++)
            {
                int idx = i;
                var sec = secs[idx];
                var vis = new CheckBox { Content = sec.Id, IsChecked = sec.Visible };
                vis.IsCheckedChanged += (_, _) =>
                {
                    var updated = draftLayout!.Sections.Select((s, j) => j == idx ? s with { Visible = vis.IsChecked == true } : s).ToList();
                    UpdateDraft(draftLayout! with { Sections = updated });
                };
                var up = ActionButton("↑", () =>
                {
                    if (idx <= 0) return;
                    var updated = draftLayout!.Sections.ToList();
                    (updated[idx - 1], updated[idx]) = (updated[idx], updated[idx - 1]);
                    UpdateDraft(draftLayout! with { Sections = updated });
                    RebuildSections();
                });
                var down = ActionButton("↓", () =>
                {
                    if (idx >= draftLayout!.Sections.Count - 1) return;
                    var updated = draftLayout!.Sections.ToList();
                    (updated[idx + 1], updated[idx]) = (updated[idx], updated[idx + 1]);
                    UpdateDraft(draftLayout! with { Sections = updated });
                    RebuildSections();
                });
                sectionsList.Children.Add(Split(vis, Row(up, down)));
            }
        }
        RebuildSections();
        RefreshLayoutPreview();

        var editorButtons = Row(
            ActionButton(T("Back"), () => { draftLayout = baselineLayout = null; layoutUndo.Clear(); Refresh(); }),
            ActionButton(T("Undo"), () =>
            {
                if (layoutUndo.Count == 0) return;
                draftLayout = layoutUndo.Pop();
                Refresh();
            }),
            ActionButton(T("Reset"), () =>
            {
                if (baselineLayout == null) return;
                layoutUndo.Clear();
                draftLayout = baselineLayout;
                Refresh();
            }),
            ActionButton(T("SaveAndApply"), () =>
            {
                var (ok, errs) = customize.SaveLayout(draftLayout!);
                if (!ok)
                {
                    errorBanner.Text = string.Join(" · ", errs);
                    errorBanner.IsVisible = true;
                    return;
                }
                Settings.ActiveLayoutId = draftLayout!.Id;
                Settings.ToolbarPosition = draftLayout.ToToolbarPosition();
                TrySave();
                draftLayout = baselineLayout = null;
                layoutUndo.Clear();
                ApplyCustomizationLive();
                Notify("Saved");
            }, true));

        return Stack(
            Card(Stack(Label(T("LivePreview"), Heading, true), previewHost)),
            Card(Stack(
                Label(T("LayoutEditorTitle") + $" ({draft.Id})", Heading, true),
                errorBanner,
                Label(T("LayoutNameLabel")), nameBox,
                Split(Label(T("SidebarPosition")), sbChoice),
                Split(Label(T("SidebarWidthLabel")), Row(sbWidthSlider, sbWidthVal)),
                Split(Label(T("DeviceListStyleLabel")), listStyleChoice),
                Split(Label(T("ToolbarPosition")), tbChoice),
                Split(Label(T("DeviceHeaderStyleLabel")), hdrChoice),
                Split(Label(T("MultiDeviceGridLabel")), gridChoice),
                Label(T("SectionsOrder"), Body, true),
                sectionsList)),
            editorButtons);
    }
}
