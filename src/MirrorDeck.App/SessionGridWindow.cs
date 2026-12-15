namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private SessionGridWindow? gridWindow;

    internal void OpenSessionGrid()
    {
        if (gridWindow == null)
        {
            gridWindow = new SessionGridWindow(this);
            gridWindow.Closed += (_, _) =>
            {
                if (gridWindow != null) gridWindow = null;
            };
        }
        gridWindow.RefreshSessions();
        gridWindow.Show();
        if (gridWindow.WindowState == WindowState.Minimized)
            gridWindow.WindowState = WindowState.Normal;
        gridWindow.Activate();
    }

    internal async void DisconnectAllSessionsFromUi()
    {
        var snapshot = sessions.Active;
        foreach (var info in snapshot)
            if (!activeCasts.ContainsKey(info.RunId))
                await SendReceiverCommandAsync(info, ViewerCommand.Disconnect);
        await StopAllSessionsAsync();
        RefreshTray();
    }

    internal string? TryGetCastSummary(Guid runId)
    {
        if (!activeCasts.TryGetValue(runId, out var c)) return null;
        return $"{c.LastFps?.ToString() ?? "—"} FPS · {c.CurrentMbps} Mbps";
    }

    private sealed class SessionGridWindow : Window
    {
        private readonly Shell owner;
        private readonly ComboBox presetBox;
        private readonly Canvas canvas = new();
        private readonly Border topBar;
        private readonly TextBlock countLabel;
        private Guid? focusedRunId;

        private static readonly (string Key, string LabelKey)[] Presets =
        [
            ("auto", "GridPresetAuto"),
            ("1x2", "GridPreset1x2"),
            ("2x2", "GridPreset2x2"),
            ("focusStrip", "GridPresetFocusStrip")
        ];

        public SessionGridWindow(Shell owner)
        {
            this.owner = owner;
            Title = T("SessionGridTitle");
            Width = 980;
            Height = 640;
            MinWidth = 640;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg;

            string initialPreset = ActiveLayout.MultiDeviceGrid;
            int initialIdx = Array.FindIndex(Presets, p => string.Equals(p.Key, initialPreset, StringComparison.OrdinalIgnoreCase));
            presetBox = new ComboBox
            {
                ItemsSource = Presets.Select(p => T(p.LabelKey)).ToArray(),
                SelectedIndex = initialIdx >= 0 ? initialIdx : 0,
                MinWidth = 150
            };
            presetBox.SelectionChanged += (_, _) => RefreshSessions();

            countLabel = Label("", Body, true);
            var tileBtn = ActionButton(T("TileWindows"), TileSeparateWindows);
            var disconnectAllBtn = ActionButton(T("DisconnectAll"), () => owner.DisconnectAllSessionsFromUi());

            var controls = Row(presetBox, tileBtn, disconnectAllBtn);
            controls.Spacing = Unit;
            topBar = new Border
            {
                Background = Surface,
                BorderBrush = Edge,
                BorderThickness = new(0, 0, 0, BorderWidth),
                Padding = new(CardPadding, Unit),
                Child = Split(Row(Icon("Devices"), countLabel), controls)
            };

            var root = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(topBar, Dock.Top);
            root.Children.Add(topBar);
            root.Children.Add(canvas);
            Content = root;

            canvas.SizeChanged += (_, _) => LayoutTiles();
        }

        private string SelectedPreset =>
            Presets[Math.Clamp(presetBox.SelectedIndex, 0, Presets.Length - 1)].Key;

        public void RefreshTheme()
        {
            Background = Bg;
            topBar.Background = Surface;
            topBar.BorderBrush = Edge;
            LayoutTiles();
        }

        public void RefreshSessions()
        {
            var active = owner.sessions.Active;
            if (focusedRunId.HasValue && active.All(s => s.RunId != focusedRunId.Value))
                focusedRunId = null;
            if (!focusedRunId.HasValue && active.Count > 0)
                focusedRunId = active[0].RunId;
            countLabel.Text = $"{T("SessionGridTitle")} ({active.Count})";
            LayoutTiles();
        }

        private IReadOnlyList<SessionInfo> OrderedSessions()
        {
            var active = owner.sessions.Active.ToList();
            if (active.Count <= 1 || !focusedRunId.HasValue)
                return active;
            int idx = active.FindIndex(s => s.RunId == focusedRunId.Value);
            if (idx > 0)
            {
                var item = active[idx];
                active.RemoveAt(idx);
                active.Insert(0, item);
            }
            return active;
        }

        private void TileSeparateWindows()
        {
            var windows = owner.activeCasts.Values
                .Select(c => c.Session.Window)
                .Where(w => w != null)
                .Cast<AndroidViewer>()
                .ToList();
            if (windows.Count == 0) return;

            var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
            var work = screen?.WorkingArea ?? new PixelRect(0, 0, 1280, 720);
            double scale = screen?.Scaling > 0 ? screen.Scaling : 1.0;
            double dipW = work.Width / scale;
            double dipH = work.Height / scale;
            var rects = GridLayoutMath.ComputeTiles(SelectedPreset, windows.Count, 0, 0, dipW, dipH, 8);
            for (int i = 0; i < windows.Count && i < rects.Count; i++)
            {
                var r = rects[i];
                int px = work.X + (int)Math.Round(r.X * scale);
                int py = work.Y + (int)Math.Round(r.Y * scale);
                windows[i].Restore();
                windows[i].ApplyBounds(px, py, r.Width, r.Height);
            }
        }

        private void LayoutTiles()
        {
            canvas.Children.Clear();
            double w = canvas.Bounds.Width > 0 ? canvas.Bounds.Width : Width;
            double h = canvas.Bounds.Height > 0 ? canvas.Bounds.Height : Math.Max(320, Height - 64);

            var list = OrderedSessions();
            if (list.Count == 0)
            {
                var empty = Label(T("GridEmpty"), Heading, false, Sub);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                Canvas.SetLeft(empty, Math.Max(24, (w - 280) / 2));
                Canvas.SetTop(empty, Math.Max(24, (h - 40) / 2));
                canvas.Children.Add(empty);
                return;
            }

            var rects = GridLayoutMath.ComputeTiles(SelectedPreset, list.Count, Unit, Unit, Math.Max(100, w - Unit * 2), Math.Max(100, h - Unit * 2), Unit);
            for (int i = 0; i < list.Count && i < rects.Count; i++)
            {
                var session = list[i];
                var rect = rects[i];
                var tile = BuildTile(session, rect);
                tile.Width = rect.Width;
                tile.Height = rect.Height;
                Canvas.SetLeft(tile, rect.X);
                Canvas.SetTop(tile, rect.Y);
                canvas.Children.Add(tile);
            }
        }

        private Border BuildTile(SessionInfo session, TileRect rect)
        {
            bool isReceiver = session.Kind is SessionKind.AirPlay or SessionKind.Miracast or SessionKind.Hdmi;
            string iconKey = session.Kind switch
            {
                SessionKind.AirPlay => "AirPlay",
                SessionKind.Miracast => "Smart",
                SessionKind.Headset => "VR",
                SessionKind.Hdmi => "HDMI",
                _ => "Android"
            };

            var nameLabel = Label(session.Name, rect.IsFocus ? Heading : Body, true);
            nameLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            nameLabel.MaxLines = 1;

            var badge = new Border
            {
                Background = Design.Selected,
                CornerRadius = new(PillRadius),
                Padding = new(8, 2),
                Child = Label(session.Kind.ToString(), Caption, false, Purple)
            };

            var header = Split(Row(Icon(iconKey), nameLabel), badge);

            string? readout = owner.TryGetCastSummary(session.RunId);
            var statusRow = Row(
                Label(session.State.ToString(), Caption, false, session.State == SessionState.Connected ? Green : Sub),
                Label(readout != null ? $"· {readout}" : "", Caption, false, Sub));
            var optRow = Label(
                $"{session.Options.Quality} · {(session.Options.Muted ? T("MuteSessionBtn") : session.Options.AudioMode.ToString())} · {session.Options.Rotation}°",
                Caption, false, Sub);
            if (session.Recording != RecordingState.Off)
                statusRow.Children.Add(Label("● REC", Caption, true, DangerBrush));

            var actions = new WrapPanel { Margin = new(0, 4, 0, 0) };
            void AddAction(string label, Action click, bool primary = false, bool enabled = true)
            {
                var btn = ActionButton(label, click, primary);
                btn.IsEnabled = enabled;
                btn.Margin = new(0, 0, 6, 6);
                actions.Children.Add(btn);
            }

            if (SelectedPreset == "focusStrip" && !rect.IsFocus)
                AddAction(T("FocusTile"), () => { focusedRunId = session.RunId; RefreshSessions(); });

            AddAction(T("TrayShowHide"), () => owner.TrayToggleSessionWindow(session), enabled: isReceiver || owner.HasEmbeddedViewer(session));
            AddAction(T("Fullscreen"), () => owner.TrayToggleSessionFullscreen(session), enabled: isReceiver || owner.HasEmbeddedViewer(session));
            if (owner.CanManageMedia(session))
            {
                AddAction(T("RotateSessionBtn"), () => owner.TrayRotateSession(session));
                AddAction(T(session.Options.Muted ? "UnmuteSessionBtn" : "MuteSessionBtn"), () => owner.TrayToggleSessionMute(session));
                if (!isReceiver)
                    AddAction(T("CycleQualityBtn"), () => owner.TrayCycleSessionQuality(session));
                AddAction(T("TrayScreenshot"), () => owner.TrayScreenshotSession(session));
                bool rec = session.Recording != RecordingState.Off;
                AddAction(T(rec ? "TrayStopRecording" : "TrayStartRecording"), () => owner.TrayToggleSessionRecording(session));
            }
            AddAction(T("CastEnd"), () => owner.TrayDisconnectSession(session), primary: true);

            return new Border
            {
                Background = Surface,
                BorderBrush = rect.IsFocus ? Purple : Edge,
                BorderThickness = new(rect.IsFocus ? 2 : BorderWidth),
                CornerRadius = new(Radius),
                Padding = new(CardPadding),
                Child = Stack(header, statusRow, optRow, actions)
            };
        }
    }
}
