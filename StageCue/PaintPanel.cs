namespace StageCue;

public sealed partial class ReactionEditor
{
    Surface canvas = null!;
    TextBlock canvasNote = null!;
    Button undo = null!, redo = null!, clear = null!, erase = null!, editStroke = null!;
    Button trailButton = null!, followButton = null!, keepButton = null!;
    readonly HexButton brushHex = new();
    Slider brushOpacity = null!;
    BrushMode mode;
    bool keepStrokes => mode == BrushMode.Keep;
    readonly Slider lifetime = new() { Minimum = .3, Maximum = 5, Value = 2.4, TickFrequency = .1, IsSnapToTickEnabled = true };
    DockPanel lifetimeRow = null!;
    Slider size = null!, spread = null!, speed = null!, density = null!, closeness = null!;
    TextBlock settingsTitle = null!;
    TextBlock neonNote = null!;
    Slider? draggingSlider;
    int selectedStroke = -1;
    bool loadingBrush;
    PaintStroke? nextBrush;
    readonly Dictionary<PaintTool, Button> tools = [];
    readonly List<Button> swatches = [];
    PaintTool tool = PaintTool.Ink;
    bool full, erasing;
    internal static readonly (string Name, int Rgb)[] Colors =
    [
        ("Mint", 0x46FFD0), ("Sky", 0x39CFFF), ("Violet", 0x9A6BFF), ("Pink", 0xFF48C6), ("Red", 0xFF394D),
        ("Orange", 0xFF882C), ("Gold", 0xFFDC45), ("Lime", 0xACFF41), ("White", 0xFFFFFF), ("Rainbow", 0)
    ];

    DockPanel BuildCanvas()
    {
        var panel = new DockPanel();
        var right = new StackPanel { Width = 250, Margin = new(20, 0, 0, 0) };
        DockPanel.SetDock(right, Dock.Right); panel.Children.Add(right);
        var left = new StackPanel();
        panel.Children.Add(left);
        canvas = new Surface { Height = 342, PaintInput = Paint };
        left.Children.Add(canvas);
        canvasNote = Text("", double.NaN); canvasNote.Margin = new(0, 6, 0, 7);
        left.Children.Add(canvasNote);
        var actions = new DockPanel { LastChildFill = false };
        left.Children.Add(actions);
        undo = Btn("Undo", Undo); undo.ToolTip = "Undo a drawing or adjustment   •   Ctrl+Z";
        redo = Btn("Redo", Redo); redo.ToolTip = "Redo   •   Ctrl+Y";
        clear = Btn("Clear", () => { PauseHand(); active!.Drawing.Clear(); Edited(); });
        erase = Btn("Erase stroke", () =>
        {
            FinishAdjustment();
            erasing = !erasing;
            HighlightTool();
        });
        erase.ToolTip = "Click a path to remove it, then choose a brush to keep drawing";
        editStroke = Btn("Edit stroke", () =>
        {
            if (selectedStroke >= 0) FinishAdjustment();
            else AdjustStroke(active!.Drawing.Strokes.Count - 1);
        });
        editStroke.ToolTip = "Adjust the latest stroke or click another path to edit it";
        actions.Children.Add(undo); actions.Children.Add(redo); actions.Children.Add(editStroke);
        actions.Children.Add(erase); actions.Children.Add(clear);
        dark = Btn("Blackout", () => { if (Owner is Desk desk) stage?.ToggleBlack(desk.Now); });
        dark.Foreground = ColorOf("Red"); dark.Margin = new(0);
        dark.ToolTip = "Toggle blackout on the live picture. Backing continues.";
        DockPanel.SetDock(dark, Dock.Right); actions.Children.Add(dark);
        broadcast = Btn("Draw live", SwitchLive);
        broadcast.ToolTip = "Only for the scene on air. Show the draft drawing immediately. Stop live returns to the saved drawing.";
        DockPanel.SetDock(broadcast, Dock.Right); actions.Children.Add(broadcast);
        left.Children.Add(reactionRow = BuildReaction());
        left.Children.Add(cameraPanel = BuildCameraBar());
        trailButton = Btn("Trail", () => StrokeMode(BrushMode.Trail));
        followButton = Btn("Follow", () => StrokeMode(BrushMode.Follow));
        keepButton = Btn("Keep strokes", () => StrokeMode(BrushMode.Keep));
        trailButton.ToolTip = "Let the trail drift and fade, even after you lift the brush.";
        followButton.ToolTip = "Move the brush with the mouse or fingertips. Previous marks disappear immediately.";
        keepButton.ToolTip = "Leave paths on the drawing layer. Apply changes to keep them in the scene.";
        trailButton.Width = 63; followButton.Width = 73;
        right.Children.Add(new DockPanel { Margin = new(-3, 0, -3, 0), Children = { trailButton, followButton, keepButton } });
        var fadeTime = Text("2.4 s", 48); fadeTime.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(fadeTime, Dock.Right);
        lifetimeRow = new DockPanel { Height = 30, Margin = new(0, 4, 0, 0), ToolTip = "Time for each part of the trail to disappear",
            Children = { fadeTime, Text("Fade time", 78), lifetime } };
        System.Windows.Automation.AutomationProperties.SetName(lifetime, "Trail fade time in seconds");
        lifetime.ValueChanged += (_, _) =>
        {
            fadeTime.Text = $"{lifetime.Value:0.0} s";
            if (active != null) active.Drawing.Trail.Lifetime = lifetime.Value;
        };
        right.Children.Add(lifetimeRow);
        var brushGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(-3, 3, -3, 4) };
        right.Children.Add(brushGrid);
        foreach (var (kind, hint) in new (PaintTool, string)[]
        {
            (PaintTool.Ink, "Soft currents of pigment that drift with your movement"),
            (PaintTool.Dust, "Fine grains carried by air"),
            (PaintTool.Neon, "Draw a continuous neon line"),
            (PaintTool.Sparks, "Scatter glowing sparks"),
            (PaintTool.Fireflies, "Float soft lights upward"),
            (PaintTool.Confetti, "Toss spinning confetti"),
            (PaintTool.Stars, "Scatter twinkling stars"),
            (PaintTool.Ripples, "Send out expanding rings")
        })
        {
            var button = Btn(kind.ToString(), () => ChooseTool(kind));
            button.ToolTip = hint; button.Margin = new(3, 2, 3, 2); button.Height = 30; button.Padding = new(6, 3, 6, 3);
            tools.Add(kind, button); brushGrid.Children.Add(button);
        }
        brushHex.Picked = rgb => SetBrushColor(rgb, false);
        DockPanel.SetDock(brushHex, Dock.Right);
        right.Children.Add(new DockPanel { Children = { brushHex, Heading("COLOR") } });
        var palette = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Margin = new(-3, 2, -3, 5) };
        right.Children.Add(palette);
        var rainbow = new LinearGradientBrush { StartPoint = new(0, 1), EndPoint = new(1, 0) };
        for (int i = 0; i < 7; i++) rainbow.GradientStops.Add(new(Tint(Colors[i].Rgb), i / 6.0));
        for (int i = 0; i < Colors.Length; i++)
        {
            int index = i;
            var (name, rgb) = Colors[i];
            var button = Btn("", () => ChooseColor(index));
            button.Height = button.MinHeight = 29; button.Margin = new(3, 1, 3, 1); button.Padding = new(2);
            button.ToolTip = name; button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Content = new Border { Height = 25, CornerRadius = new(4),
                Background = rgb == 0 ? rainbow : new SolidColorBrush(Tint(rgb)),
                Child = new TextBlock { Text = "✓", FontFamily = new FontFamily("Segoe UI Symbol"),
                    HorizontalAlignment = HorizontalAlignment.Center, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = ColorOf("Ink") } };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            swatches.Add(button); palette.Children.Add(button);
        }
        settingsTitle = Heading("NEXT STROKE");
        var resetSettings = Btn("Reset", () =>
        {
            LoadBrush(new PaintStroke { Tool = tool, Rgb = brushHex.Rgb, Rainbow = brushHex.Rainbow, Points = [] });
            UpdateStroke();
        });
        resetSettings.FontSize = 12; resetSettings.MinHeight = 23; resetSettings.Padding = new(8, 2, 8, 2);
        resetSettings.Margin = new(0); resetSettings.ToolTip = "Restore 100% opacity and reset the other sliders to 1×";
        DockPanel.SetDock(resetSettings, Dock.Right);
        right.Children.Add(new DockPanel { Children = { resetSettings, settingsTitle } });
        Slider Setting(string label, double max, string hint, bool percent = false)
        {
            var value = Text(percent ? "100%" : "1.0×", 48); value.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(value, Dock.Right);
            var slider = new Slider { Minimum = percent ? 0 : .25, Maximum = max, Value = 1, TickFrequency = percent ? .01 : .05,
                SmallChange = percent ? .01 : .05, LargeChange = percent ? .1 : .25, IsSnapToTickEnabled = true };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            slider.PreviewMouseLeftButtonDown += (_, _) => draggingSlider = null;
            slider.LostMouseCapture += (_, _) => draggingSlider = null;
            slider.ValueChanged += (_, _) =>
            {
                value.Text = percent ? $"{slider.Value:P0}" : $"{slider.Value:0.0#}×";
                UpdateStroke(slider);
            };
            right.Children.Add(new DockPanel { Height = 22, ToolTip = hint,
                Children = { value, new TextBlock { Text = label, Width = 78 }, slider } });
            return slider;
        }
        brushOpacity = Setting("Opacity", 1, "Opacity of this brush stroke", true);
        density = Setting("Density", 3, "More or fewer particles. Lower this to reduce graphics load.");
        closeness = Setting("Closeness", 3, "Higher values keep more particles close to the path.");
        spread = Setting("Spread", 2.5, "How far particles can travel from the path");
        size = Setting("Size", 3, "Particle size or neon line width");
        speed = Setting("Speed", 3, "Animation speed");
        right.Children.Add(neonNote = new TextBlock { Text = PaintStroke.NeonHelp, TextWrapping = TextWrapping.Wrap,
            Margin = new(0, 7, 0, 0), FontSize = 13, Foreground = ColorOf("Muted") });
        if (Owner is Desk { LastBrush: { } preset })
        {
            LoadBrush(preset.Brush);
            lifetime.Value = preset.Fade;
            StrokeMode(preset.Mode);
        }
        else { ChooseTool(tool); ChooseColor(8); StrokeMode(BrushMode.Trail); }
        return panel;
    }
    string BrushHeading => mode switch { BrushMode.Trail => "TRAIL BRUSH", BrushMode.Keep => "NEXT STROKE", _ => "FOLLOW BRUSH" };
    void StrokeMode(BrushMode value)
    {
        PauseHand(); FinishAdjustment(); EndStroke();
        if (erasing) ChooseTool(tool);
        active?.Drawing.Trail.Clear();
        mode = value; full = false;
        lifetimeRow.Visibility = mode == BrushMode.Trail ? Visibility.Visible : Visibility.Collapsed;
        settingsTitle.Text = BrushHeading;
        foreach (var button in new[] { trailButton, followButton, keepButton })
        {
            bool selected = button == (keepStrokes ? keepButton : mode == BrushMode.Trail ? trailButton : followButton);
            button.Padding = new(3, 5, 3, 5);
            button.Margin = new(3, 0, 3, 0);
            button.Background = ColorOf(selected ? "Mint" : "Line");
            button.Foreground = selected ? ColorOf("Ink") : Brushes.White;
        }
    }
    static Color Tint(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    void ChooseTool(PaintTool selected)
    {
        tool = selected; erasing = false; HighlightTool();
        UpdateStroke();
    }
    void HighlightTool()
    {
        EndStroke();
        erase.Background = ColorOf(erasing ? "Mint" : "Line");
        erase.Foreground = erasing ? ColorOf("Ink") : Brushes.White;
        foreach (var (kind, button) in tools)
        {
            button.Background = ColorOf(!erasing && kind == tool ? "Mint" : "Line");
            button.Foreground = !erasing && kind == tool ? ColorOf("Ink") : Brushes.White;
        }
        brushOpacity.IsEnabled = size.IsEnabled = !erasing;
        brushOpacity.Opacity = size.Opacity = erasing ? .35 : 1;
        neonNote.Visibility = tool == PaintTool.Neon ? Visibility.Visible : Visibility.Collapsed;
        foreach (var slider in new[] { speed, spread, density, closeness })
        {
            ((DockPanel)slider.Parent).Visibility = tool == PaintTool.Neon ? Visibility.Collapsed : Visibility.Visible;
            slider.IsEnabled = !erasing && tool != PaintTool.Neon;
            slider.Opacity = slider.IsEnabled ? 1 : .35;
        }
    }
    void ChooseColor(int index) => SetBrushColor(Colors[index].Rgb, index == Colors.Length - 1);
    void SetBrushColor(int rgb, bool rainbow)
    {
        int index = brushHex.SelectColor(rgb, rainbow);
        for (int i = 0; i < swatches.Count; i++)
        {
            swatches[i].Background = i == index ? Brushes.White : ColorOf("Ink");
            ((Border)swatches[i].Content).Child.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }
        if (erasing) ChooseTool(tool);
        UpdateStroke();
    }
    PaintStroke BrushStroke(List<PaintPoint> path) => new()
    {
        Tool = tool, Rgb = brushHex.Rgb, Rainbow = brushHex.Rainbow, Points = path, Opacity = (float)brushOpacity.Value,
        Size = (float)size.Value, Spread = (float)spread.Value, Speed = (float)speed.Value,
        Density = (float)density.Value, Closeness = (float)closeness.Value
    };
    void LoadBrush(PaintStroke stroke)
    {
        loadingBrush = true;
        draggingSlider = null;
        try
        {
            ChooseTool(stroke.Tool);
            SetBrushColor(stroke.Rgb, stroke.Rainbow);
            brushOpacity.Value = stroke.Opacity;
            size.Value = stroke.Size; spread.Value = stroke.Spread; speed.Value = stroke.Speed;
            density.Value = stroke.Density; closeness.Value = stroke.Closeness;
        }
        finally { loadingBrush = false; }
    }
    void AdjustStroke(int index)
    {
        if (index < 0) return;
        nextBrush ??= BrushStroke([]);
        selectedStroke = index;
        LoadBrush(active!.Drawing.Strokes[index]);
        editStroke.Content = "Done editing";
        editStroke.Background = ColorOf("Mint"); editStroke.Foreground = ColorOf("Ink");
        settingsTitle.Text = $"STROKE {index + 1:00}";
    }
    void FinishAdjustment()
    {
        if (nextBrush == null) return;
        selectedStroke = -1;
        LoadBrush(nextBrush); nextBrush = null;
        editStroke.Content = "Edit stroke";
        editStroke.Background = ColorOf("Line"); editStroke.Foreground = Brushes.White;
        settingsTitle.Text = BrushHeading;
    }
    void UpdateStroke(Slider? slider = null)
    {
        if (loadingBrush || selectedStroke < 0) return;
        var art = active!.Drawing;
        bool wasChanged = active.Changed;
        var stroke = BrushStroke(art.Strokes[selectedStroke].Points);
        art.Replace(selectedStroke, stroke, slider != null && slider == draggingSlider && slider.IsMouseCaptureWithin);
        draggingSlider = slider;
        if (wasChanged != active.Changed) RefreshRows();
        else UndoState();
    }
    void UndoState()
    {
        var art = active!.Drawing;
        undo.IsEnabled = art.CanUndo; redo.IsEnabled = art.CanRedo;
        clear.IsEnabled = art.Strokes.Count > 0 || art.Trail.Samples.Count > 0;
        editStroke.IsEnabled = art.Strokes.Count > 0 && camera == null;
        erase.IsEnabled = camera == null;
    }
    void Edited()
    {
        full = false;
        FinishAdjustment(); EndStroke(); RefreshRows();
    }
    void Undo() { PauseHand(); active!.Drawing.Undo(); Edited(); }
    void Redo() { PauseHand(); active!.Drawing.Redo(); Edited(); }
    void EndStroke()
    {
        if (scene != null) scene.Hover = null;
        active?.Drawing.End();
    }
    void TrailInput(ReadOnlySpan<PaintPoint?> tips, Texture image)
    {
        var trail = active!.Drawing.Trail;
        trail.Lifetime = lifetime.Value;
        trail.Feed(tips, BrushStroke([]), (float)image.Width / image.Height, ((Desk)Owner).Now);
    }
    void Paint(PaintAction action, int x, int y, int width, int height)
    {
        if (!drawingMode || camera != null || !playing || scene?.Image == null || active == null) return;
        var image = scene.Image;
        var art = active.Drawing;
        var point = PaintPoint.FromSurface(x, y, width, height, image);
        if (action == PaintAction.Leave || point == null) { EndStroke(); return; }
        if (erasing || selectedStroke >= 0)
        {
            if (action != PaintAction.Start) return;
            int hit = art.HitTest(point.Value, (float)image.Width / image.Height);
            if (hit < 0) return;
            if (erasing) { art.Erase(hit); Edited(); }
            else AdjustStroke(hit);
            return;
        }
        if (mode == BrushMode.Trail)
        {
            if (action == PaintAction.Start || art.Trail.Down)
            {
                scene.Hover = null;
                if (action == PaintAction.Start) art.Trail.Lift();
                TrailInput([point], image);
            }
            if (action == PaintAction.End) EndStroke();
            return;
        }
        if (!keepStrokes)
        {
            if (action == PaintAction.End) { EndStroke(); return; }
            if (action == PaintAction.Start || art.Painting)
            {
                scene.Hover = null;
                art.Follow([point], BrushStroke);
            }
            else scene.Hover = BrushStroke([point.Value]);
            return;
        }
        if (action == PaintAction.Start)
        {
            scene.Hover = null;
            full = !art.Begin(BrushStroke([point.Value]));
            RefreshRows();
        }
        else if (art.Painting)
        {
            full = !art.Move(point.Value, (float)image.Width / image.Height);
            if (action == PaintAction.End) EndStroke();
        }
        else if (action == PaintAction.Move && !full) scene.Hover = BrushStroke([point.Value]);
    }
    void RenderCanvas(Mixer mixer, SceneFrame frame, string source, bool master)
    {
        if (broadcasting != null && (!CanBroadcast || stage?.Live != broadcasting)) StopLive();
        clear.IsEnabled = active!.Drawing.Strokes.Count > 0 || active.Drawing.Trail.Samples.Count > 0;
        broadcast.IsEnabled = CanBroadcast;
        dark.IsEnabled = stage != null;
        dark.Content = stage?.Black == true ? "Restore visuals" : "Blackout";
        bool enabled = reactParticles.IsChecked == true;
        particleTest.IsEnabled = enabled && broadcasting == null;
        string sound = particleTest.IsChecked == true ? "Test beat" : source;
        canvasNote.Text = !playing ? "Loading preview…"
            : cameraMode ? cameraMessage
            : Order.PaintOpacity == 0 ? "Drawing layer is hidden. Raise its opacity in Layers."
            : broadcasting != null && mode == BrushMode.Trail && selectedStroke < 0 && !erasing
                ? "On air • Drag to draw. Your trail drifts and fades after you lift the brush."
            : broadcasting != null && !keepStrokes && selectedStroke < 0 && !erasing
                ? "On air • Hold and move to show the brush. Release to clear it. Hover stays private."
            : broadcasting != null ? "On air • Only drawing changes go live. Hover and audio settings stay private."
            : enabled && !PreviewMix.Reactive ? "Particle spread paused. Turn on React to audio in Audio & FX."
            : enabled && PreviewMix.Sensitivity == 0 ? "Particle spread paused. Raise Input gain in Audio & FX."
            : enabled && !master ? "Reaction master is off. Only this preview reacts."
            : selectedStroke >= 0 ? $"Editing stroke {selectedStroke + 1:00}   ·   {tool}     Click another path to edit it, or finish with Done editing."
            : erasing ? "Click a stroke to erase it. Select a brush to draw again."
            : full ? "Drawing limit reached. Undo or clear to make room."
            : mode == BrushMode.Trail ? "Drag to draw a fading trail. Use Keep strokes to save a path in this scene."
            : !keepStrokes ? "The brush follows your pointer. Release to clear it or choose Keep strokes to leave a path."
            : CanBroadcast ? "Private • Click Draw live to show your strokes now, or Apply changes to keep them."
            : stage?.Live?.Clip != clip ? "Private • Apply changes, then cue this scene to show its strokes on Live."
            : enabled ? $"{sound}   ·   {particleBand.SelectedItem}   ·   Click or drag to paint. Neon stays still."
            : "Hover to try a brush. Click to place it or drag to paint a trail.";
        // Follow the actual program video and its audio envelope while drawing live. The brush hover stays local.
        if (broadcasting != null)
        {
            frame = broadcasting.Frame;
            if (scene?.Hover != null || scene?.Cursors != null)
                frame = Order.Paint > Order.Fx ? frame with { Drawing = scene.Frame.Drawing } : scene.Frame;
        }
        canvas.Render(mixer, frame);
    }
}
