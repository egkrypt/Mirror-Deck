using Avalonia.Input;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private KeyMapEditorWindow? keyMapWindow;

    internal void OpenKeyMapEditor()
    {
        if (keyMapWindow == null)
        {
            keyMapWindow = new KeyMapEditorWindow(this);
            keyMapWindow.Closed += (_, _) => keyMapWindow = null;
        }
        keyMapWindow.Show();
        if (keyMapWindow.WindowState == WindowState.Minimized)
            keyMapWindow.WindowState = WindowState.Normal;
        keyMapWindow.Activate();
    }

    private sealed class KeyMapEditorWindow : Window
    {
        private readonly Shell owner;
        private readonly KeyMappingStore store;
        private KeyMappingProfile activeProfile;
        private bool landscape = true;
        private double pendingX = 0.5, pendingY = 0.5;

        private readonly CheckBox enableToggle;
        private readonly ComboBox profileChoice = new();
        private readonly TextBox nameBox = new(), pkgBox = new(), keyBox = new(), labelBox = new();
        private readonly TextBlock statusText = new();
        private readonly Canvas mapCanvas = new();
        private readonly Border mapFrame;

        public KeyMapEditorWindow(Shell owner)
        {
            this.owner = owner;
            store = new KeyMappingStore(owner.Platform.DataPath);
            activeProfile = store.TryLoad(owner.Settings.ActiveKeyMapId)
                ?? store.LoadAll().FirstOrDefault()
                ?? new KeyMappingProfile(1, "default-map", "Touch Profile 1", "", []);

            Title = T("KeyMapTitle");
            Width = 760;
            Height = 680;
            MinWidth = 600;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg;

            enableToggle = Toggle("KeyMapEnableToggle", owner.Settings.KeyMappingEnabled);
            enableToggle.IsCheckedChanged += (_, _) =>
            {
                owner.Settings.KeyMappingEnabled = enableToggle.IsChecked == true;
                owner.TrySave();
            };

            profileChoice.HorizontalAlignment = HorizontalAlignment.Stretch;
            profileChoice.SelectionChanged += (_, _) =>
            {
                if (profileChoice.SelectedItem is KeyMappingProfile chosen && chosen.Id != activeProfile.Id)
                {
                    activeProfile = chosen with { Bindings = [.. chosen.Bindings] };
                    owner.Settings.ActiveKeyMapId = activeProfile.Id;
                    owner.TrySave();
                    SyncFields();
                    RenderCanvas();
                }
            };

            var warningCard = new Border
            {
                Background = SurfaceAlt,
                BorderBrush = WarningBrush,
                BorderThickness = new(BorderWidth),
                CornerRadius = new(Radius),
                Padding = new(CardPadding),
                Child = Label(T("KeyMapGameWarning"), Caption, false, WarningBrush)
            };

            nameBox = Field("ThemeNameLabel", activeProfile.Name, 64);
            pkgBox = Field("KeyMapPackageHint", activeProfile.AppPackage, 128);
            keyBox = Field("KeyMapKeyHint", "", 16);
            labelBox = Field("KeyMapLabelHint", "", 32);

            mapCanvas.Background = SurfaceAlt;
            mapFrame = new Border
            {
                Background = SurfaceAlt,
                BorderBrush = Edge,
                BorderThickness = new(BorderWidth),
                CornerRadius = new(Radius),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = mapCanvas
            };

            mapCanvas.PointerPressed += (_, e) =>
            {
                var pt = e.GetPosition(mapCanvas);
                if (mapCanvas.Width > 0 && mapCanvas.Height > 0)
                {
                    pendingX = Math.Clamp(pt.X / mapCanvas.Width, 0, 1);
                    pendingY = Math.Clamp(pt.Y / mapCanvas.Height, 0, 1);
                    statusText.Text = T("KeyMapPointSelected", $"{pendingX:P0}", $"{pendingY:P0}");
                    RenderCanvas();
                }
            };

            var orientBtn = ActionButton(T("KeyMapToggleOrientation"), () =>
            {
                landscape = !landscape;
                RenderCanvas();
            });
            var placeBtn = ActionButton(T("KeyMapPlaceBtn"), PlaceOrUpdateKey, true);
            var newBtn = ActionButton(T("KeyMapNewProfile"), CreateNewProfile);
            var saveBtn = ActionButton(T("SaveAndApply"), SaveProfile, true);
            var delBtn = ActionButton(T("Delete"), DeleteProfile);

            statusText = Label(T("KeyMapTapCanvasHint"), Caption, false, Sub);

            var content = Stack(
                warningCard,
                enableToggle,
                Split(profileChoice, Row(newBtn, delBtn)),
                Split(Stack(Label(T("ThemeNameLabel")), nameBox), Stack(Label(T("KeyMapPackageLabel")), pkgBox), "*,*"),
                Row(orientBtn, statusText),
                mapFrame,
                Split(Row(keyBox, labelBox), Row(placeBtn, saveBtn)));
            content.Margin = new(PagePadding);
            content.Spacing = SectionGap;

            Content = new ScrollViewer { Content = content };
            ReloadProfileDropdown();
            SyncFields();
            RenderCanvas();
        }

        private void ReloadProfileDropdown()
        {
            var all = store.LoadAll().ToList();
            if (!all.Any(p => string.Equals(p.Id, activeProfile.Id, StringComparison.OrdinalIgnoreCase)))
                all.Insert(0, activeProfile);
            profileChoice.ItemsSource = all;
            profileChoice.SelectedItem = all.First(p => string.Equals(p.Id, activeProfile.Id, StringComparison.OrdinalIgnoreCase));
        }

        private void SyncFields()
        {
            nameBox.Text = activeProfile.Name;
            pkgBox.Text = activeProfile.AppPackage;
        }

        private void PlaceOrUpdateKey()
        {
            string? norm = KeyChord.NormalizeKey(keyBox.Text?.Trim() ?? "");
            if (norm == null)
            {
                statusText.Text = T("KeyMapInvalidKey");
                return;
            }
            string lbl = labelBox.Text?.Trim() ?? "";
            var updated = activeProfile.Bindings.Where(b => !string.Equals(b.Key, norm, StringComparison.OrdinalIgnoreCase)).ToList();
            updated.Add(new KeyMapBinding(norm, pendingX, pendingY, lbl));
            activeProfile = activeProfile with { Bindings = updated };
            statusText.Text = T("KeyMapKeyPlaced", norm);
            keyBox.Text = "";
            labelBox.Text = "";
            RenderCanvas();
        }

        private void CreateNewProfile()
        {
            string id = "map-" + Guid.NewGuid().ToString("N")[..8];
            activeProfile = new KeyMappingProfile(1, id, "Profile " + id[^4..], "", []);
            SyncFields();
            ReloadProfileDropdown();
            RenderCanvas();
        }

        private void SaveProfile()
        {
            var candidate = activeProfile with
            {
                Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Profile" : nameBox.Text.Trim(),
                AppPackage = pkgBox.Text?.Trim() ?? ""
            };
            var errors = store.Save(candidate);
            if (errors.Count > 0)
            {
                statusText.Text = string.Join(" · ", errors);
                return;
            }
            activeProfile = candidate;
            owner.Settings.ActiveKeyMapId = candidate.Id;
            owner.TrySave();
            ReloadProfileDropdown();
            statusText.Text = T("Saved");
        }

        private void DeleteProfile()
        {
            if (store.Delete(activeProfile.Id))
            {
                var remaining = store.LoadAll();
                activeProfile = remaining.FirstOrDefault() ?? new KeyMappingProfile(1, "default-map", "Touch Profile 1", "", []);
                owner.Settings.ActiveKeyMapId = activeProfile.Id;
                owner.TrySave();
                ReloadProfileDropdown();
                SyncFields();
                RenderCanvas();
                statusText.Text = T("Saved");
            }
        }

        private void RenderCanvas()
        {
            double w = landscape ? 520 : 280;
            double h = landscape ? 280 : 440;
            mapCanvas.Width = w;
            mapCanvas.Height = h;
            mapCanvas.Children.Clear();

            // Target crosshair at (pendingX, pendingY)
            var cross = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new(7),
                BorderBrush = Purple,
                BorderThickness = new(2),
                Background = Brushes.Transparent
            };
            Canvas.SetLeft(cross, pendingX * w - 7);
            Canvas.SetTop(cross, pendingY * h - 7);
            mapCanvas.Children.Add(cross);

            foreach (var binding in activeProfile.Bindings)
            {
                var b = binding;
                string caption = string.IsNullOrEmpty(b.Label) ? b.Key : $"{b.Key} ({b.Label})";
                var pill = ActionButton(caption, () =>
                {
                    activeProfile = activeProfile with
                    {
                        Bindings = activeProfile.Bindings.Where(x => !string.Equals(x.Key, b.Key, StringComparison.OrdinalIgnoreCase)).ToList()
                    };
                    RenderCanvas();
                }, true);
                pill.Padding = new(8, 3);
                Canvas.SetLeft(pill, Math.Clamp(b.X * w - 20, 2, w - 64));
                Canvas.SetTop(pill, Math.Clamp(b.Y * h - 14, 2, h - 28));
                mapCanvas.Children.Add(pill);
            }
        }
    }
}
