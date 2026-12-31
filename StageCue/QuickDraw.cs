namespace StageCue;

public partial class Desk
{
    Clip? padClip;
    Scene? padLive;
    DrawingDraft? padDraft;
    Texture? privateInk;
    Slider padDensity = null!, padCloseness = null!, padSize = null!, padSpread = null!, padSpeed = null!;
    TextBlock padNeonNote = null!;
    Slider padOpacity = null!;
    bool padModified;
    bool PadKeep => PadMode.SelectedIndex == 2;
    bool PadTrail => PadMode.SelectedIndex == 0;
    PaintTool PadTool => (PaintTool)PadBrush.SelectedItem;

    void InitPad()
    {
        PadSurface.PaintInput = PadInput;
        PadFade.ValueChanged += (_, _) =>
        {
            if (padDraft != null) padDraft.Trail.Lifetime = PadFade.Value;
            PadTime.Text = $"{PadFade.Value:0.0} s";
        };
        Slider Setting(string label, double max, bool percent = false)
        {
            var number = new TextBlock { Width = 44, Text = percent ? "100%" : "1×", FontSize = 12, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(number, Dock.Right);
            var slider = new Slider { Minimum = percent ? 0 : .25, Maximum = max, TickFrequency = percent ? .01 : .05,
                SmallChange = percent ? .01 : .05, LargeChange = percent ? .1 : .25, IsSnapToTickEnabled = true, Value = 1 };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            slider.ValueChanged += (_, _) => number.Text = percent ? $"{slider.Value:P0}" : $"{slider.Value:0.##}×";
            PadSliders.Children.Add(new DockPanel { Height = 20, Children =
                { new TextBlock { Text = label, FontSize = 13, Width = 69 }, number, slider } });
            return slider;
        }
        padOpacity = Setting("Opacity", 1, true);
        padDensity = Setting("Density", 3);
        padCloseness = Setting("Closeness", 3);
        padSpread = Setting("Spread", 2.5);
        padSize = Setting("Size", 3);
        padSpeed = Setting("Speed", 3);
        PadSliders.Children.Add(padNeonNote = new TextBlock { Text = PaintStroke.NeonHelp, TextWrapping = TextWrapping.Wrap,
            Margin = new(0, 7, 0, 0), FontSize = 13, Foreground = BrushOf("Muted") });
        PadBrush.ItemsSource = new[] { PaintTool.Ink, PaintTool.Dust, PaintTool.Neon, PaintTool.Sparks,
            PaintTool.Fireflies, PaintTool.Confetti, PaintTool.Stars, PaintTool.Ripples };
        PadMode.ItemsSource = new[] { "Trail", "Follow", "Keep" };
        PadBrush.SelectedIndex = PadMode.SelectedIndex = 0;
        PadBrush.DropDownClosed += (_, _) => Focus();
        PadMode.DropDownClosed += (_, _) => Focus();
        for (int i = 0; i < ReactionEditor.Colors.Length; i++)
        {
            int index = i;
            var (name, rgb) = ReactionEditor.Colors[i];
            static Color Tint(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
            var swatch = Sheet.Btn("", () => SelectPadColor(rgb, index == ReactionEditor.Colors.Length - 1));
            swatch.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Margin = new(2); swatch.Padding = new(0); swatch.MinHeight = 0;
            swatch.Foreground = BrushOf("Ink");
            swatch.Background = rgb == 0 ? new LinearGradientBrush(new GradientStopCollection(
                ReactionEditor.Colors.Take(7).Select((c, n) => new GradientStop(Tint(c.Rgb), n / 6d))), 0)
                : new SolidColorBrush(Tint(rgb));
            PadColors.Children.Add(swatch);
        }
        PadHex.Picked = rgb => SelectPadColor(rgb, false);
        SelectPadColor(0xFFFFFF, false);
        if (!smoke) LastBrush = BrushPreset.Read();
    }
    void SelectPadColor(int rgb, bool rainbow)
    {
        int index = PadHex.SelectColor(rgb, rainbow);
        for (int i = 0; i < PadColors.Children.Count; i++)
            ((Button)PadColors.Children[i]).Content = i == index ? "✓" : "";
    }
    void ResetPad(object s, RoutedEventArgs e)
    {
        padOpacity.Value = padDensity.Value = padCloseness.Value = padSpread.Value = padSize.Value = padSpeed.Value = 1;
        PadFade.Value = 2.4;
    }
    void PadBrushChanged(object s, SelectionChangedEventArgs e)
    {
        if (PadBrush.SelectedItem == null || PadMode.SelectedItem == null) return;
        LiftPad();
        if (s == PadMode) padDraft?.Trail.Clear();
        PadFadeRow.Visibility = PadTrail ? Visibility.Visible : Visibility.Collapsed;
        PadModeHelp.Visibility = PadTrail ? Visibility.Collapsed : Visibility.Visible;
        bool neon = PadTool == PaintTool.Neon;
        foreach (var slider in new[] { padDensity, padCloseness, padSpread, padSpeed })
            ((DockPanel)slider.Parent).Visibility = neon ? Visibility.Collapsed : Visibility.Visible;
        padNeonNote.Visibility = neon ? Visibility.Visible : Visibility.Collapsed;
        PadHint();
    }
    void PadHint()
    {
        if (padClip == null) return;
        PadModeHelp.Text = !PadKeep ? "Lift to clear the brush" : padLive == null ? "Kept here until you take live" : "Live • stays until you clear it";
        if (padLive == null)
            Status(PadKeep ? "Private • Take live to show this scene with its kept strokes." : "Private preview • Only Keep strokes go with the scene.");
        else if (padLive.Frame.Order?.PaintOpacity == 0)
            Status("Drawing hidden • Raise drawing opacity in Layers to see your strokes on Live.");
        else Status(PadKeep ? "Live • Your strokes stay in this scene. Save the show to keep them."
            : PadTrail ? "Drawing live • Drag on the black pad. The trail fades on its own." : "Drawing live • Hold and move to draw. Release to clear.");
    }
    void DrawLive(object s, RoutedEventArgs e)
    {
        if (transport.Live != null) TogglePad(transport.Live.Clip);
    }
    void TogglePad(Clip clip)
    {
        if (editing || busy || library || pressed != null || closed) return;
        bool same = clip == padClip;
        ClosePad();
        if (same) return;
        if (transport.Waiting || transport.Mixing) { Status("Open Draw when the transition finishes."); return; }
        var target = transport.Live?.Clip == clip ? transport.Live : null;
        if (target != null && (!target.Ready || target.Draft != null)) { Status("The live scene is unavailable for drawing."); return; }
        if (target == null)
        {
            // A private pad needs only the picture shape. Never open another decoder or replace standby.
            var still = tiles.Values.FirstOrDefault(t => t.Clip == clip)?.Still.Source;
            var next = transport.Standby?.Clip == clip ? transport.Standby.Image : null;
            double ratio = next != null ? (double)next.Width / next.Height :
                still is { Width: > 0, Height: > 0 } ? still.Width / still.Height : 16d / 9;
            privateInk = new Texture(mixer, Math.Clamp((int)Math.Round(540 * ratio), 1, 960),
                Math.Clamp((int)Math.Round(960 / ratio), 1, 540), true);
        }
        if (LastBrush is { } preset)
        {
            var brush = preset.Brush;
            PadBrush.SelectedItem = brush.Tool;
            PadMode.SelectedIndex = (int)preset.Mode;
            PadFade.Value = preset.Fade;
            SelectPadColor(brush.Rgb, brush.Rainbow);
            padOpacity.Value = brush.Opacity; padDensity.Value = brush.Density;
            padCloseness.Value = brush.Closeness; padSize.Value = brush.Size;
            padSpread.Value = brush.Spread; padSpeed.Value = brush.Speed;
        }
        else PadMode.SelectedIndex = target == null ? 2 : 0;
        padClip = clip; padLive = target; padDraft = new(clip.Drawing);
        padDraft.Trail.Lifetime = PadFade.Value;
        if (target != null) target.Draft = padDraft;
        NextPanel.Visibility = CuePanel.Visibility = DefaultsPanel.Visibility = Visibility.Hidden;
        PadOptions.Visibility = DrawPad.Visibility = Visibility.Visible;
        PadTake.Visibility = target == null ? Visibility.Visible : Visibility.Collapsed;
        PadScope.Text = target == null ? "PRIVATE" : "●  DRAW LIVE";
        PadScope.Foreground = BrushOf(target == null ? "Gold" : "Red");
        PadName.Text = clip.Name; PadName.ToolTip = clip.Name;
        DrawButtonState(target != null);
        Markers(); PadHint(); Focus();
    }
    void DrawButtonState(bool armed)
    {
        foreach (var button in new[] { LiveDraw, QuickDraw })
        {
            if (armed) { button.Background = BrushOf("Mint"); button.Foreground = BrushOf("Ink"); }
            else { button.Background = new SolidColorBrush(Color.FromRgb(36, 65, 61)); button.Foreground = BrushOf("Mint"); }
            button.ToolTip = armed ? "Close the drawing pad" : "Draw on the live scene";
        }
    }
    void FinishPad(object s, RoutedEventArgs e) => ClosePad();
    void TakePad(object s, RoutedEventArgs e)
    {
        if (padLive == null && padClip != null && !editing && !busy) Cue(padClip);
    }
    void ClosePad()
    {
        if (padClip == null) return;
        LiftPad();
        RememberBrush(new(PadStroke([]), (BrushMode)PadMode.SelectedIndex, PadFade.Value));
        padDraft?.Trail.Clear();
        PadSurface.CancelPaintCapture();
        if (padLive != null && padLive.Draft == padDraft) padLive.Draft = null;
        privateInk?.Dispose(); privateInk = null;
        padClip = null; padDraft = null; padLive = null;
        PadSurface.Release();
        if (closed) return;
        PadOptions.Visibility = DrawPad.Visibility = Visibility.Collapsed;
        NextPanel.Visibility = CuePanel.Visibility = DefaultsPanel.Visibility = Visibility.Visible;
        DrawButtonState(false);
        if (padModified) { RenderList(); padModified = false; } else Markers();
        Status(dirty ? "Drawing pad closed • Save to keep changes" : "Drawing pad closed");
        Focus();
    }
    PaintStroke PadStroke(List<PaintPoint> points)
    {
        return new() { Tool = PadTool, Rgb = PadHex.Rgb, Rainbow = PadHex.Rainbow, Points = points, Opacity = (float)padOpacity.Value,
            Density = (float)padDensity.Value, Closeness = (float)padCloseness.Value,
            Size = (float)padSize.Value, Speed = (float)padSpeed.Value, Spread = (float)padSpread.Value };
    }
    void PadInput(PaintAction action, int x, int y, int width, int height)
    {
        var art = padDraft;
        var shape = padLive?.Image ?? privateInk;
        if (art == null || shape == null || editing || busy) return;
        var p = PaintPoint.FromSurface(x, y, width, height, shape);
        if (p == null || action == PaintAction.Leave) { LiftPad(); return; }
        if (action != PaintAction.Start && !art.Painting) return;
        float aspect = (float)shape.Width / shape.Height;
        if (PadTrail) art.Trail.Feed([p], PadStroke([]), aspect, Now);
        else if (PadKeep)
        {
            bool ok = action == PaintAction.Start ? art.Begin(PadStroke([p.Value])) : art.Move(p.Value, aspect);
            if (!ok) { LiftPad(); Status("Drawing limit reached • Undo or clear to make room"); return; }
        }
        else art.Follow([p], PadStroke);
        if (action == PaintAction.End) LiftPad();
    }
    void LiftPad()
    {
        if (padDraft == null) return;
        padDraft.End();
        UpdatePadStrokes();
    }
    void UpdatePadStrokes()
    {
        if (padClip == null || padDraft == null || padDraft.Strokes.SequenceEqual(padClip.Drawing ?? [])) return;
        padClip.Drawing = padDraft.Strokes.Count > 0 ? padDraft.Strokes : null;
        padModified = true;
        Dirty();
    }
    void UndoPad(object s, RoutedEventArgs e) { padDraft?.Undo(); UpdatePadStrokes(); }
    void RedoPad(object s, RoutedEventArgs e) { padDraft?.Redo(); UpdatePadStrokes(); }
    void ClearPad(object s, RoutedEventArgs e) { padDraft?.Clear(); UpdatePadStrokes(); }
    // Show only the premultiplied drawing over black. The program view handles video and effects.
    SceneFrame PadFrame => new(padLive?.Frame.Drawing ?? privateInk, SceneMix.Neutral);
    void RenderPad(double now)
    {
        if (padDraft == null) return;
        if (transport.Waiting || transport.Mixing || (padLive != null ? padLive != transport.Live : transport.Live?.Clip == padClip))
        {
            ClosePad();
            return;
        }
        if (privateInk != null)
        {
            var trail = padDraft.Trail;
            mixer.Paint(privateInk, padDraft.Visible, null, now, trail: trail.Advance(now) ? trail : null);
        }
        PadSurface.Render(mixer, PadFrame);
        PadUndo.IsEnabled = padDraft.CanUndo; PadRedo.IsEnabled = padDraft.CanRedo;
        PadClear.IsEnabled = padDraft.Strokes.Count > 0 || padDraft.Trail.Samples.Count > 0;
    }
}
