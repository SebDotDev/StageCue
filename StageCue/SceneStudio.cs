namespace StageCue;

// The song editor keeps one draft per visited scene. Navigation never requests a transport take.
public sealed partial class ReactionEditor
{
    sealed class SceneEdit(Clip clip)
    {
        public MixOverrides? Mix = clip.Mix;
        public readonly DrawingDraft Drawing = new(clip.Drawing);
        public readonly Clip Preview = new()
        {
            Id = clip.Id, Name = clip.Name, File = clip.File, Loop = clip.Loop, ParticleAudio = clip.ParticleAudio,
            Layers = clip.Layers.Select(l => l with { }).ToList(), Layout = clip.Layout
        };
        public bool LayersReady = true;
        public bool LayersChanged => Preview.Order != clip.Order || !Preview.Layers.SequenceEqual(clip.Layers);
        public bool Changed => LayersChanged || Preview.ParticleAudio != clip.ParticleAudio || Mix != clip.Mix ||
            !Drawing.Strokes.SequenceEqual(clip.Drawing ?? []);
    }
    readonly Dictionary<Clip, SceneEdit> edits = [];
    readonly Dictionary<Clip, (Button Button, TextBlock Info)> sceneRows = [];
    SceneEdit? active;
    Transport? stage;
    Scene? broadcasting;
    Clip? markedLive;
    bool drawingMode, layersMode, visitedDrawing;
    TextBlock sceneTitle = null!, privacy = null!, footer = null!;
    Button audioTab = null!, drawTab = null!, applyEdits = null!, broadcast = null!, dark = null!;
    DockPanel drawingPanel = null!;

    void BuildStudio(Show show, Song song, Clip initial, Transport? output, bool draw, bool layers)
    {
        stage = output;
        // Scale the whole editor on small or high-DPI desktops, including its native video surface.
        ((ScrollViewer)Content).Content = null;
        Body.Children.Clear();
        Body.Width = 1100;
        SizeToContent = SizeToContent.Manual;
        Height = 650;
        Content = new Viewbox { Child = Body, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };

        var header = Add(new DockPanel { Margin = new(0, 0, 0, 15) });
        audioTab = Btn("Audio & FX", () => Tab(false));
        drawTab = Btn("Draw & particles", () => Tab(true));
        layerTab = Btn("Layers", () => Tab(false, true));
        handTab = Btn("Webcam", () => Tab(true, webcam: true));
        handTab.ToolTip = "Draw with one fingertip or all extended fingers. Camera starts only on request.";
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Children = { audioTab, drawTab, handTab, layerTab } };
        DockPanel.SetDock(tabs, Dock.Right); header.Children.Add(tabs);
        privacy = Heading("PRIVATE PREVIEW"); privacy.Margin = new(12, 0, 18, 0);
        DockPanel.SetDock(privacy, Dock.Right); header.Children.Add(privacy);
        header.Children.Add(new TextBlock { Text = "Edit scenes", FontSize = 22, FontWeight = FontWeights.SemiBold, Width = 222 });
        sceneTitle = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold };
        header.Children.Add(sceneTitle);

        var body = Add(new DockPanel { Height = 454 });
        var songPanel = new DockPanel();
        var name = new TextBlock { Text = song.Name, ToolTip = song.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(9, 3, 9, 8) };
        DockPanel.SetDock(name, Dock.Top); songPanel.Children.Add(name);
        var list = new StackPanel();
        songPanel.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list });
        body.Children.Add(new Border { Background = ColorOf("Ink"), CornerRadius = new(8), Padding = new(6),
            Width = 204, Margin = new(0, 0, 18, 0), Child = songPanel });
        int index = 0;
        foreach (var item in song.Clips)
        {
            var button = Btn("", () => SelectScene(item));
            var info = Text("", double.NaN); info.FontSize = 11;
            var title = new TextBlock { Text = item.Name, FontSize = 14, FontWeight = FontWeights.SemiBold };
            button.Content = new DockPanel { Children =
            {
                new TextBlock { Text = (++index).ToString("00"), FontSize = 12, Width = 27, FontWeight = FontWeights.Bold },
                new StackPanel { Children = { title, info } }
            } };
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new(9, 5, 7, 5); button.Margin = new(0, 0, 0, 3); button.Height = 47;
            button.ToolTip = "Edit " + item.Name + " without taking it live";
            sceneRows.Add(item, (button, info)); list.Children.Add(button);
        }
        drawingPanel = BuildCanvas();
        layerPanel = BuildLayers(show);
        body.Children.Add(new Grid { Children = { effectPanel, drawingPanel, layerPanel } });
        var actions = Add(new DockPanel { Margin = new(0, 15, 0, 0) });
        applyEdits = Btn("Apply changes", () => DialogResult = true, true);
        actions.Children.Add(applyEdits);
        actions.Children.Add(Btn("Cancel", Close));
        actions.Children.Add(reset);
        footer = Text("", double.NaN); footer.TextAlignment = TextAlignment.Right;
        actions.Children.Add(footer);
        SelectScene(initial);
        Tab(draw, layers);
        Loaded += (_, _) => sceneRows[initial].Button.BringIntoView();
        var desk = Owner as Desk;
        Closed += (_, _) =>
        {
            StopCamera(); StopLive(); canvas.Release();
            if (visitedDrawing && desk != null)
                desk.RememberBrush(new(nextBrush ?? BrushStroke([]), mode, lifetime.Value));
        };
        Deactivated += (_, _) => { StopCamera(); EndStroke(); active?.Drawing.Trail.Clear(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.PageDown or Key.PageUp)
            {
                int i = song.Clips.IndexOf(clip!) + (e.Key == Key.PageDown ? 1 : -1);
                if (i >= 0 && i < song.Clips.Count) SelectScene(song.Clips[i]);
                e.Handled = true;
            }
            if (!drawingMode || Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.Z) { Undo(); e.Handled = true; }
            if (e.Key == Key.Y) { Redo(); e.Handled = true; }
        };
    }
    void SelectScene(Clip item)
    {
        if (active != null && item == clip) return;
        StopCamera(); StopLive(); FinishAdjustment(); EndStroke();
        if (active != null) active.Mix = Overrides;
        ResetPreview(); full = false;
        if (erasing) ChooseTool(tool);
        clip = item;
        if (!edits.TryGetValue(item, out active)) edits[item] = active = new(item);
        draft = active.Mix ?? Empty;
        sceneTitle.Text = item.Name; sceneTitle.ToolTip = item.Name;
        canvasNote.Text = "Loading preview…";
        simulate.IsChecked = particleTest.IsChecked = false;
        LoadReaction();
        SelectStack();
        DrawControls();
        sceneRows[item].Button.BringIntoView();
    }
    void ResetPreview()
    {
        scene?.Dispose(); scene = null; playing = failed = false; pulse = default;
        layerStatus.Text = "Loading preview…"; layerStatus.Foreground = ColorOf("Muted");
    }
    void Tab(bool draw, bool layers = false, bool webcam = false)
    {
        if (drawingMode && draw && cameraMode == webcam) return;
        StopCamera(); FinishAdjustment(); EndStroke(); StopLive();
        cameraMode = webcam;
        cameraPanel.Visibility = webcam ? Visibility.Visible : Visibility.Collapsed;
        reactionRow.Visibility = webcam ? Visibility.Collapsed : Visibility.Visible;
        if (webcam)
        {
            particleTest.IsChecked = false;
            if (erasing) ChooseTool(tool);
            DiscoverCameras();
        }
        drawingMode = draw; layersMode = layers; visitedDrawing |= draw;
        effectPanel.Visibility = reset.Visibility = draw || layers ? Visibility.Collapsed : Visibility.Visible;
        drawingPanel.Visibility = draw ? Visibility.Visible : Visibility.Collapsed;
        layerPanel.Visibility = layers ? Visibility.Visible : Visibility.Collapsed;
        if (layers) DrawStack();
        void Style(Button button, bool selected)
        {
            button.Foreground = selected ? ColorOf("Ink") : Brushes.White;
            button.Background = ColorOf(selected ? "Mint" : "Line");
            button.MinHeight = 36;
        }
        Style(audioTab, !draw && !layers); Style(drawTab, draw && !webcam); Style(handTab, webcam); Style(layerTab, layers);
        footer.Text = webcam ? "Camera stays local. Close your hand to lift the brush. Switch tabs to stop the camera."
            : layers ? "Slide to preview opacity. Apply changes to keep the mix."
            : draw ? "Switch scenes freely. Apply keeps all your edits. Save the show with Ctrl+S."
            : "Input gain drives visuals. Backing level scales the master volume.";
        RefreshRows();
    }
    void RefreshRows()
    {
        if (active == null) return;
        active.Mix = Overrides;
        markedLive = stage?.Live?.Clip;
        foreach (var (item, row) in sceneRows)
        {
            edits.TryGetValue(item, out var edit);
            var mix = edit == null ? item.Mix : edit.Mix;
            int n = edit?.Drawing.Strokes.Count ?? item.Drawing?.Count ?? 0;
            var preview = edit?.Preview ?? item;
            var tags = new List<string>();
            if (mix?.Speed is double speed) tags.Add($"{speed:0.##}×");
            if (mix != null && mix with { Speed = null } != Empty) tags.Add("FX");
            if (preview.ParticleAudio is { Enabled: true } sound) tags.Add(sound.Band.ToString());
            if (n > 0) tags.Add(n + (n == 1 ? " stroke" : " strokes"));
            if (preview.Layers.Count > 0) tags.Add($"+{preview.Layers.Count}");
            string status = tags.Count == 0 ? "Defaults" : string.Join("  ·  ", tags);
            if (edit is { LayersChanged: true, LayersReady: false }) status = "Check layers";
            if (item == markedLive) status = "LIVE   " + status;
            if (edit?.Changed == true) status += "  •";
            row.Info.Text = status;
            row.Button.Background = item == clip ? ColorOf("Mint") : Brushes.Transparent;
            row.Button.Foreground = item == clip ? ColorOf("Ink") : Brushes.White;
            row.Info.Foreground = ColorOf(item == clip ? "Ink" : item == markedLive ? "Mint" : "Muted");
        }
        int changed = edits.Values.Count(d => d.Changed);
        applyEdits.Content = changed > 1 ? $"Apply {changed} scenes" : "Apply changes";
        applyEdits.IsEnabled = !edits.Values.Any(d => d.LayersChanged && !d.LayersReady);
        applyEdits.ToolTip = applyEdits.IsEnabled ? null : "Check the highlighted scene's media before applying";
        UndoState();
    }
    internal string[] Imports => edits.Values.SelectMany(d => d.Preview.Layers).Select(l => l.File)
        .Where(Path.IsPathRooted).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal int CommitScenes(IReadOnlyDictionary<string, string>? imports = null)
    {
        if (active != null) active.Mix = Overrides;
        int changed = 0;
        foreach (var (item, edit) in edits)
        {
            if (!edit.Changed) continue;
            item.Mix = edit.Mix;
            item.ParticleAudio = edit.Preview.ParticleAudio;
            if (edit.LayersChanged)
            {
                item.Layers = edit.Preview.Layers.Select(l => Path.IsPathRooted(l.File)
                    ? l with { File = imports![l.File] } : l).ToList();
                item.Layout = edit.Preview.Order == LayerLayout.Default(item.Layers.Count) ? null : edit.Preview.Order;
            }
            item.Drawing = edit.Drawing.Strokes.Count == 0 ? null : edit.Drawing.Strokes;
            changed++;
        }
        return changed;
    }
    void StopLive()
    {
        active?.Drawing.Trail.Clear();
        if (broadcasting != null) { broadcasting.Draft = null; broadcasting = null; }
        if (privacy == null) return;
        privacy.Text = "PRIVATE PREVIEW"; privacy.Foreground = ColorOf("Mint");
        broadcast.Content = "Draw live"; broadcast.Background = ColorOf("Line"); broadcast.Foreground = Brushes.White;
    }
    bool CanBroadcast => playing && active?.LayersChanged == false && stage is { Mixing: false, Waiting: false, Live.Current: true }
        && stage.Live.Clip == clip && stage.Live.Error == null;
    void SwitchLive()
    {
        PauseHand();
        EndStroke();
        active?.Drawing.Trail.Clear();
        if (broadcasting != null) { StopLive(); return; }
        if (!CanBroadcast) return;
        particleTest.IsChecked = false;
        broadcasting = stage!.Live!;
        broadcasting.Draft = active!.Drawing;
        privacy.Text = "●  DRAWING LIVE"; privacy.Foreground = ColorOf("Red");
        broadcast.Content = "Stop live"; broadcast.Background = ColorOf("Red"); broadcast.Foreground = ColorOf("Ink");
    }
}
