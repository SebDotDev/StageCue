namespace StageCue;

public partial class Desk
{
    const int Columns = 4;
    const double SlotWidth = 177, SlotHeight = 126;
    const string Instructions = "Drag to layer";
    readonly Dictionary<int, Tile> tiles = [];
    readonly Dictionary<Song, TextBlock> songMarks = [];
    readonly Dictionary<Guid, double> scrollBySong = [];
    readonly Thumbnails thumbnails;
    Song? displayed;
    sealed class Tile
    {
        public required Clip Clip;
        public required string Path;
        public required Border Frame, Badge;
        public required TextBlock State, Fallback;
        public required Image Still;
        public required Button Draw;
        public bool Missing;
    }
    static Brush Paint(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze(); return brush;
    }
    static readonly Brush selectedFill = Paint("#223C3D"), tileFill = Paint("#222937"), edge = Paint("#384354"),
        numberFill = Paint("#DF0B0F18"), hoverFill = Paint("#324052");
    void Browse(Song song)
    {
        if (bankOpen) BankToggle.IsChecked = false;
        if (selected == song) return;
        ClosePad();
        selected = song;
        RenderList();
    }
    void RenderList()
    {
        CancelPointer();
        if (displayed != selected)
        {
            if (displayed != null) scrollBySong[displayed.Id] = ClipScroll.VerticalOffset;
            displayed = selected;
            ClipScroll.ScrollToVerticalOffset(selected == null ? 0 : scrollBySong.GetValueOrDefault(selected.Id));
        }
        Setlist.Children.Clear(); songMarks.Clear();
        SetTotal.Text = show.Songs.Count.ToString();
        BankTotal.Text = (show.Songs.Sum(song => song.Clips.Count) + extraClips.Count).ToString();
        SelectedName.Text = selected?.Name ?? "Select a song"; SelectedName.ToolTip = selected?.Name;
        ImportClips.IsEnabled = ImportTrack.IsEnabled = selected != null;
        SongFx.IsEnabled = selected != null;
        SongFx.Content = selected?.Mix == null ? "Song FX" : "● Song FX";
        SongFx.Foreground = selected?.Mix == null ? Brushes.WhiteSmoke : BrushOf("Mint");
        SongFx.ToolTip = selected == null ? null : "Edit clip speed, audio and visuals for " + selected.Name;
        ImportTrack.Content = selected?.Track == null ? "+ Track" : "Replace";
        ImportTrack.ToolTip = selected == null ? null : "Set backing for " + selected.Name + " • map Start backing in Key & MIDI mapper";
        int n = selected?.Clips.Count ?? 0;
        EditScenes.IsEnabled = n > 0;
        AutoplayButton.IsEnabled = selected != null;
        AutoplayButton.Content = selected?.Autoplay == true ? $"Autoplay {selected.AutoplaySeconds}s" : "Autoplay";
        AutoplayButton.Foreground = selected?.Autoplay == true ? BrushOf("Mint") : Brushes.WhiteSmoke;
        AutoplayButton.Background = selected?.Autoplay == true ? selectedFill : BrushOf("Line");
        ClipCount.Text = $"{n:00}  {(n == 1 ? "CLIP" : "CLIPS")}";
        EmptyText.Text = selected == null ? "Add a song to start a setlist" : n == 0 ? "Drop videos or images here\nor choose + Clips" : "";
        int si = 0;
        foreach (var song in show.Songs)
        {
            bool missing = song.Track != null && !File.Exists(show.PathOf(song.Track));
            var line = new DockPanel { Margin = new(0, 0, 0, 6) };
            var edit = Sheet.Btn("···", () => Edit(song, song));
            edit.Width = 27; edit.Margin = new(3, 0, 0, 0); edit.Padding = new(0); edit.FontSize = 16;
            edit.Background = Brushes.Transparent; edit.Foreground = BrushOf("Muted"); edit.ToolTip = "Edit, reorder or remove song";
            DockPanel.SetDock(edit, Dock.Right); line.Children.Add(edit);
            var btn = Sheet.Btn("", () => Browse(song));
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            btn.Margin = new(0); btn.Padding = new(9, 8, 9, 8);
            btn.Background = selected == song ? selectedFill : tileFill;
            var content = new DockPanel();
            var index = new TextBlock { Text = (++si).ToString("00"), Width = 26, FontSize = 12, Foreground = BrushOf(selected == song ? "Mint" : "Muted") };
            content.Children.Add(index);
            var name = new TextBlock { Text = song.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = selected == song ? BrushOf("Mint") : Brushes.WhiteSmoke };
            var info = new DockPanel { Margin = new(0, 3, 0, 0) };
            var tag = new TextBlock { FontSize = 10, FontWeight = FontWeights.Bold };
            songMarks.Add(song, tag); DockPanel.SetDock(tag, Dock.Right); info.Children.Add(tag);
            info.Children.Add(new TextBlock
            {
                Text = $"{song.Clips.Count} {(song.Clips.Count == 1 ? "clip" : "clips")}" + (missing ? "   !" : song.Track != null ? "   ♫" : "") +
                    (song.Autoplay ? $"   ▶ {song.AutoplaySeconds}s" : ""),
                Foreground = BrushOf(missing ? "Red" : "Muted"),
                FontSize = 12,
                FontWeight = FontWeights.Normal
            });
            content.Children.Add(new StackPanel { Children = { name, info } });
            btn.Content = content;
            btn.ToolTip = song.Name + " • Browse clips without taking a cue";
            line.Children.Add(btn); Setlist.Children.Add(line);
        }
        tiles.Clear(); Tiles.Children.Clear(); Tiles.Height = Math.Ceiling(n / (double)Columns) * SlotHeight;
        FillVisible(); Markers(); RefreshActions();
        if (bankOpen) RefreshBank(false);
    }

    void Reveal(int index)
    {
        double y = index / Columns * SlotHeight;
        if (y < ClipScroll.VerticalOffset) ClipScroll.ScrollToVerticalOffset(y);
        else if (y + SlotHeight > ClipScroll.VerticalOffset + ClipScroll.ViewportHeight)
            ClipScroll.ScrollToVerticalOffset(y + SlotHeight - ClipScroll.ViewportHeight);
    }
    static (int First, int End) VisibleSlots(ScrollViewer scroll, int count, int columns = Columns)
    {
        int first = Math.Max(0, (int)(scroll.VerticalOffset / SlotHeight) - 1) * columns;
        double bottom = scroll.VerticalOffset + Math.Max(252, scroll.ViewportHeight);
        return (first, Math.Min(count, ((int)Math.Ceiling(bottom / SlotHeight) + 1) * columns));
    }
    void FillVisible()
    {
        if (closed || thumbnails == null || bankOpen) return;
        var (top, end) = VisibleSlots(ClipScroll, selected?.Clips.Count ?? 0);
        foreach (int i in tiles.Keys.Where(i => i < top || i >= end).ToArray())
        {
            Tiles.Children.Remove(tiles[i].Frame); tiles.Remove(i);
        }
        for (int i = top; i < end; i++)
        {
            if (tiles.ContainsKey(i)) continue;
            var t = BuildTile(selected!, i); tiles[i] = t;
            Canvas.SetLeft(t.Frame, i % Columns * SlotWidth + 4);
            Canvas.SetTop(t.Frame, i / Columns * SlotHeight + 3);
            Tiles.Children.Add(t.Frame); SetMarker(t);
        }
        thumbnails.Request(tiles.Where(kv => kv.Value.Still.Source == null && !kv.Value.Missing)
            .OrderBy(kv => Math.Abs((kv.Key / Columns + .5) * SlotHeight - ClipScroll.VerticalOffset - 125)).Select(kv => kv.Value.Path));
    }
    Tile BuildTile(Song song, int i)
    {
        var clip = song.Clips[i];
        var frame = new Border
        {
            Width = SlotWidth - 8,
            Height = SlotHeight - 6,
            BorderThickness = new(2),
            CornerRadius = new(7),
            Padding = new(2),
            Background = tileFill,
            BorderBrush = edge,
            Cursor = Cursors.Hand,
            ToolTip = clip.Name + "  •  Click to take live. Right-click to add an overlay from any song."
        };
        var grid = new DockPanel();
        frame.Child = grid;
        var footer = new DockPanel { Height = 27, Margin = new(3, 0, 0, 0) };
        var edit = Sheet.Btn("···", () => Edit(clip, song));
        edit.Margin = new(0); edit.MinHeight = 0; edit.Padding = new(0); edit.Width = 28; edit.FontSize = 16;
        edit.ToolTip = "Edit clip, loop or remove"; edit.Foreground = BrushOf("Muted"); edit.Background = Brushes.Transparent;
        DockPanel.SetDock(edit, Dock.Right); footer.Children.Add(edit);
        if (clip.Mix?.Speed is double speed)
        {
            var rate = new TextBlock { Text = $"{speed:0.##}×", Foreground = BrushOf("Mint"), FontSize = 12,
                Margin = new(4, 0, 0, 0), ToolTip = "This scene overrides the default clip speed" };
            DockPanel.SetDock(rate, Dock.Right); footer.Children.Add(rate);
        }
        if (clip.Loop)
        {
            var loop = new TextBlock { Text = "↻", Foreground = BrushOf("Muted"), FontSize = 12 };
            DockPanel.SetDock(loop, Dock.Right); footer.Children.Add(loop);
        }
        footer.Children.Add(new TextBlock { Text = clip.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 2, 0) });
        DockPanel.SetDock(footer, Dock.Bottom); grid.Children.Add(footer);
        var preview = new Grid { ClipToBounds = true, Background = BrushOf("Ink") };
        var image = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var fallback = new TextBlock { Text = "Loading…", HorizontalAlignment = HorizontalAlignment.Center, Foreground = BrushOf("Muted"), FontSize = 12 };
        var number = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new(4),
            CornerRadius = new(4),
            Background = numberFill,
            Padding = new(6, 2, 6, 2),
            Child = new TextBlock { Text = (i + 1).ToString("00"), FontSize = 12, FontWeight = FontWeights.Bold }
        };
        var state = new TextBlock { FontWeight = FontWeights.Bold, FontSize = 11, Foreground = BrushOf("Ink") };
        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new(4),
            CornerRadius = new(4),
            Padding = new(6, 2, 6, 2),
            Child = state
        };
        preview.Children.Add(image); preview.Children.Add(fallback); preview.Children.Add(number); preview.Children.Add(badge);
        Button Tool(string title, string hint, HorizontalAlignment side, bool custom, Action editScene)
        {
            var button = Sheet.Btn(title, editScene);
            button.HorizontalAlignment = side; button.VerticalAlignment = VerticalAlignment.Bottom;
            button.Margin = new(2); button.Padding = new(5, 4, 5, 4); button.MinHeight = 25; button.FontSize = 12;
            button.Background = custom ? BrushOf("Mint") : numberFill;
            button.Foreground = custom ? BrushOf("Ink") : side == HorizontalAlignment.Left ? Brushes.WhiteSmoke : BrushOf("Mint");
            button.ToolTip = hint;
            button.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = OpenStock });
            preview.Children.Add(button);
            return button;
        }
        Tool(clip.Layers.Count == 0 ? "Layers" : $"Layers  {clip.Layers.Count + 1}", "Arrange videos, images, particles and effects",
            HorizontalAlignment.Left, clip.Layers.Count > 0 || clip.Layout != null, () => EditLayers(clip));
        bool custom = clip.Mix != null || clip.Drawing is { Count: > 0 } || clip.ParticleAudio?.Enabled == true;
        var draw = Tool("Draw", "Open the drawing pad for " + clip.Name, HorizontalAlignment.Center, false, () => TogglePad(clip));
        Tool(custom ? "● Edit" : "Edit", "Preview clip speed, drawing, particles, input gain and visual effects",
            HorizontalAlignment.Right, custom, () => EditMix(clip));
        grid.Children.Add(preview);
        var tile = new Tile { Clip = clip, Path = show.PathOf(clip.File), Frame = frame, Badge = badge, State = state, Fallback = fallback, Still = image, Draw = draw };
        frame.MouseEnter += (_, _) => { frame.Background = hoverFill; SetMarker(tile); };
        frame.MouseLeave += (_, _) => { frame.Background = tileFill; SetMarker(tile); };
        frame.MouseRightButtonUp += (_, e) =>
        {
            if (library || editing || busy || pressed != null) return;
            e.Handled = true;
            OverlayMenu(frame, clip).IsOpen = true;
        };
        frame.MouseLeftButtonDown += (_, e) =>
        {
            if (library || e.Handled || editing || busy || (!IsActive && !Simulated(e))) return;
            // A cancelled first press can still be followed by a Windows double-click.
            // A successful take already closed Draw, so its second press cannot fire again.
            int clicks = smoke && e is TestPointer test ? test.Clicks : e.ClickCount;
            if (clicks != 1 && !(clicks == 2 && padClip != null)) return;
            e.Handled = true;
            if (e.OriginalSource is DependencyObject source && IsChildOfButton(source, frame)) return;
            BeginPointer(clip, PointFor(e));
            if (!Simulated(e) && !ClipZone.CaptureMouse()) CancelPointer();
        };
        return tile;
    }
    static bool IsChildOfButton(DependencyObject? obj, DependencyObject stop)
    {
        while (obj != null && obj != stop)
        {
            if (obj is Button) return true;
            if (obj is not Visual) break;
            obj = VisualTreeHelper.GetParent(obj);
        }
        return false;
    }
    void PreviewReady(string path, Thumbnails.Preview result)
    {
        if (closed) return;
        foreach (var card in bankCards.Values.Where(c => StringComparer.OrdinalIgnoreCase.Equals(c.Path, path)))
        {
            card.Pending = false;
            card.Missing = result.Problem == "Missing file";
            card.Still.Source = result.Frame;
            card.Placeholder.Text = result.Problem ?? "";
            MarkBankCard(card);
        }
        foreach (var t in tiles.Values.Where(t => t.Path == path))
        {
            t.Still.Source = result.Frame;
            t.Missing = result.Problem == "Missing file";
            t.Fallback.Text = result.Problem ?? "";
            t.Fallback.Foreground = BrushOf(t.Missing ? "Red" : "Muted");
            SetMarker(t);
        }
    }
    void Markers()
    {
        var live = show.Owner(transport.Live?.Clip); var next = show.Owner(transport.Standby?.Clip);
        foreach (var (song, mark) in songMarks)
        {
            mark.Text = live == song ? "● LIVE" : next == song ? "NEXT" : "";
            mark.Foreground = BrushOf(live == song ? "Mint" : "Gold");
        }
        foreach (var t in tiles.Values) SetMarker(t);
        foreach (var card in bankCards.Values) MarkBankCard(card);
    }
    void SetMarker(Tile t)
    {
        bool on = t.Clip == transport.Live?.Clip, up = t.Clip == transport.Standby?.Clip;
        bool drawing = t.Clip == padClip;
        t.Draw.Background = drawing ? BrushOf("Mint") : numberFill;
        t.Draw.Foreground = BrushOf(drawing ? "Ink" : "Mint");
        t.Draw.ToolTip = drawing ? "Close drawing pad" : on ? "Draw on the live scene" : "Draw privately without taking this scene live";
        string text = on ? "● LIVE" : t.Missing ? "MISSING" : up ? transport.Mixing ? "MIXING" : "NEXT" : "";
        var accent = BrushOf(on ? "Mint" : t.Missing ? "Red" : "Gold");
        t.Badge.Background = accent; t.Badge.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        t.State.Text = text;
        t.Frame.BorderBrush = text != "" ? accent : t.Frame.IsMouseOver ? BrushOf("Muted") : edge;
        t.Frame.Opacity = dragging && pressed == t.Clip ? .48 : 1;
    }
}
