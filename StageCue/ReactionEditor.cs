namespace StageCue;

public partial class Desk
{
    void EditEffects(object sender, RoutedEventArgs e) => EditMix(null);
    void EditSongEffects(object sender, RoutedEventArgs e) { if (selected != null) EditMix(selected); }
    void OpenSceneEditor(object sender, RoutedEventArgs e)
    {
        if (selected?.Clips.Count > 0)
            EditMix(transport.Live?.Song == selected ? transport.Live.Clip : selected.Clips[0], true);
    }
    void EditLayers(Clip clip) => EditMix(clip, layers: true);
    void EditMix(Item? target, bool draw = false, bool layers = false) => Dialog(() =>
    {
        if (library) return;
        var editor = new ReactionEditor(this, show, mixer, target, transport.Live?.Clip ?? transport.Standby?.Clip,
            () => audio.Levels(local.AnalyzeMixer), local.AnalyzeMixer ? "Live mixer" : "Backing track", transport, draw, layers);
        if (editor.ShowDialog() != true) return;
        ApplyMix(target, editor);
    });
    void ApplyMix(Item? target, ReactionEditor editor)
    {
        if (target == null)
        {
            if (show.Defaults == editor.PreviewMix) return;
            show.Defaults = editor.PreviewMix;
            SyncDefaults();
        }
        else if (target is Clip)
        {
            Dictionary<string, string>? imports = null;
            if (editor.Imports is { Length: > 0 } paths)
            {
                if (Demo && (!Confirm("Create a working copy of the demo before importing?") || !CopyNow())) return;
                imports = CopyFiles(() => paths.ToDictionary(f => f, show.Import, StringComparer.OrdinalIgnoreCase));
            }
            int changed = editor.CommitScenes(imports);
            if (changed == 0) return;
            transport.Live?.ApplyOpacity();
            transport.Standby?.ApplyOpacity();
            if (transport.Standby?.Current == false && !transport.Waiting) transport.Refresh();
            Dirty(); RenderList();
            Status($"{changed} {(changed == 1 ? "scene" : "scenes")} updated • " +
                (transport.Live?.Current == false ? "Take the live scene again to show new layers" : "Save to keep changes"));
            return;
        }
        else
        {
            if (target.Mix == editor.Overrides) return;
            target.Mix = editor.Overrides;
            RenderList();
        }
        Dirty();
        Status($"{target?.Name ?? show.Name} • Audio and visuals updated • Save to keep changes");
    }
}

public sealed partial class ReactionEditor : Sheet
{
    readonly Surface preview = new() { Width = 336, Height = 189 };
    readonly StackPanel levelsPanel = new(), rows = new();
    readonly CheckBox simulate = new() { Content = "Test beat", ToolTip = "Simulate a silent beat in this preview only" };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly SceneMix parent;
    readonly string? inherit;
    readonly Button reset;
    MixOverrides draft;
    AudioLevels pulse;
    Scene? scene;
    Clip? clip;
    bool playing, failed;
    readonly DockPanel effectPanel = new();
    static readonly MixOverrides Empty = new();
    public MixOverrides? Overrides => draft == Empty ? null : draft;
    public SceneMix PreviewMix => draft.Apply(parent);

    public ReactionEditor(Window owner, Show show, Mixer mixer, Item? target, Clip? current, Func<AudioLevels> levels, string source,
        Transport? output = null, bool draw = false, bool layers = false)
        : base(owner, target switch { Clip c => "Edit scenes   /   " + show.Owner(c)?.Name, Song s => "Song FX   /   " + s.Name, _ => "Show FX   /   Defaults" },
            target is Clip ? 1160 : 910, 680)
    {
        clip = target switch
        {
            Clip c => c,
            Song s => current != null && s.Clips.Contains(current) ? current : s.Clips.FirstOrDefault(),
            _ => current ?? show.Cues.FirstOrDefault()
        };
        inherit = target switch { Clip _ => "song", Song => "show", _ => null };
        parent = target switch
        {
            Clip c => show.SongDefaults(show.Owner(c)),
            Song => show.SongDefaults(null),
            _ => show.Defaults
        };
        draft = target?.Mix ?? Empty;
        var content = Add(effectPanel);
        var left = new StackPanel { Width = 336, Margin = new(0, 0, 28, 0) };
        content.Children.Add(left);
        left.Children.Add(preview);
        var note = Text("PRIVATE PREVIEW", 336); note.Foreground = ColorOf("Mint");
        note.Margin = new(0, 5, 0, 7); left.Children.Add(note);
        var meters = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(meters);
        Border Meter(string band)
        {
            var bar = new Border { Background = ColorOf("Mint"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            meters.Children.Add(Text(band, 43));
            meters.Children.Add(new Border { Background = ColorOf("Line"), Height = 6, Width = 61, Child = bar, Margin = new(0, 0, 8, 0) });
            return bar;
        }
        var bass = Meter("Bass"); var mids = Meter("Mids"); var highs = Meter("Highs");
        left.Children.Add(levelsPanel);
        var right = new StackPanel(); content.Children.Add(right);
        var header = new DockPanel();
        DockPanel.SetDock(simulate, Dock.Right);
        header.Children.Add(simulate); header.Children.Add(Heading("AUDIO REACTION"));
        right.Children.Add(header);
        rows.Resources = new ResourceDictionary { Source = new Uri("/StageCue;component/ChoiceStyles.xaml", UriKind.Relative) };
        right.Children.Add(rows);
        right.Children.Add(new WrapPanel { Margin = new(0, 14, 0, 0), Children =
        {
            Btn("Classic", () => Preset(new())),
            Btn("Bass pulse", () => Preset(new()
            {
                Zoom = new(AudioBand.Bass, .55f), Ripple = new(AudioBand.Bass, .35f),
                Glow = new(AudioBand.Mids, .5f), Brightness = new(AudioBand.Full, .25f)
            })),
            Btn("Color shift", () => Preset(new()
            {
                Hue = new(AudioBand.Mids, .8f), Split = new(AudioBand.Highs, .45f),
                Glow = new(AudioBand.Full, .35f), Brightness = new(AudioBand.Bass, .2f), ReleaseMs = 320
            }))
        } });
        right.Children.Add(new TextBlock
        {
            Text = inherit == null ? "These defaults apply wherever a song or scene has no override."
                : $"Unchanged controls follow the {inherit} defaults. Use ↶ to reset a single control.",
            Margin = new(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = ColorOf("Muted")
        });
        if (target != null && !show.Reactive)
            right.Children.Add(new TextBlock { Text = "Reaction master is off. Only the preview reacts.", Foreground = ColorOf("Gold"), Margin = new(0, 6, 0, 0) });
        reset = Btn($"Use {inherit} defaults", () => { draft = Empty; DrawControls(); });
        reset.Visibility = inherit == null ? Visibility.Collapsed : Visibility.Visible;
        DrawControls();
        if (target is Clip selected)
            BuildStudio(show, show.Owner(selected)!, selected, output, draw, layers);
        else
        {
            Label("Input gain drives the visuals. Backing level sets a percentage of the master volume. Live output changes only on Apply.");
            Row(Btn(target is Song ? "Apply to song" : "Apply to show", () => DialogResult = true, true), Btn("Cancel", Close), reset);
        }
        var clock = Stopwatch.StartNew();
        double last = 0;
        timer.Tick += (_, _) =>
        {
            if (stage?.Live?.Clip != markedLive) RefreshRows();
            if (failed) return;
            try
            {
                double now = owner is Desk desk ? desk.Now : clock.Elapsed.TotalSeconds;
                bool test = drawingMode ? particleTest.IsChecked == true : !layersMode && simulate.IsChecked == true;
                var input = levels();
                if (test)
                {
                    float Beat(double phase) => (float)Math.Exp(-10 * ((now + phase) % .8));
                    input = new(Beat(0), Beat(0), Beat(.5), Beat(.25));
                }
                var mix = PreviewMix;
                if (clip != null)
                {
                    scene ??= new Scene(active?.Preview ?? clip, f => Path.IsPathRooted(f) ? f : show.PathOf(f)) { Draft = active?.Drawing };
                    if (cameraMode) ReadHand();
                    scene.Follow(mix, input, now - last);
                    scene.Update(mixer, now, redraw); redraw = false;
                    if (scene.Error != null) throw new InvalidDataException(scene.Error);
                    if (scene.Ready && !playing)
                    {
                        scene.Play(now); playing = true;
                        if (active != null)
                        {
                            active.LayersReady = true; RefreshRows();
                            layerStatus.Text = "PRIVATE PREVIEW    /    " + clip.Name;
                            layerStatus.Foreground = ColorOf("Mint");
                        }
                    }
                }
                pulse = scene?.Pulse ?? pulse.Follow(input, mix.Sensitivity, mix.Effects.ReleaseMs, now - last);
                last = now;
                bass.Width = 61 * pulse.Bass; mids.Width = 61 * pulse.Mids; highs.Width = 61 * pulse.Highs;
                note.Text = clip == null ? "Add a clip to preview effects" : !playing ? "Loading preview…" :
                    $"PRIVATE   /   {(test ? "Test beat" : source)}   /   {clip.Name}";
                var frame = scene?.Frame ?? default;
                if (drawingMode) RenderCanvas(mixer, frame, source, show.Reactive);
                else if (layersMode) layerView.Render(mixer, frame);
                else preview.Render(mixer, frame);
            }
            catch (Exception ex)
            {
                failed = true; playing = false; StopCamera(); StopLive();
                note.Text = ex.Message; note.ToolTip = ex.Message;
                if (active != null)
                {
                    active.LayersReady = false; RefreshRows();
                    canvasNote.Text = layerStatus.Text = ex.Message; layerStatus.ToolTip = ex.Message;
                    layerStatus.Foreground = ColorOf("Red");
                }
                preview.Render(mixer, default); canvas?.Render(mixer, default); layerView?.Render(mixer, default);
            }
        };
        Loaded += (_, _) => timer.Start();
        Closed += (_, _) => { timer.Stop(); scene?.Dispose(); preview.Release(); layerView?.Release(); };
    }
    static TextBlock Text(string value, double width) => new() { Text = value, Width = width, FontSize = 13, Foreground = ColorOf("Muted") };
    static TextBlock Heading(string value) => new() { Text = value, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = ColorOf("Muted") };
    void Preset(AudioEffects effects)
    {
        draft = draft with
        {
            ReactiveGlow = effects.Glow, Brightness = effects.Brightness, Zoom = effects.Zoom,
            Hue = effects.Hue, Split = effects.Split, Ripple = effects.Ripple, ReleaseMs = effects.ReleaseMs
        };
        DrawControls();
    }

    // Enable reset in place so an active slider keeps mouse capture.
    Action ResetButton(DockPanel row, string title, bool custom, Action clear)
    {
        if (inherit == null) return () => { };
        var undo = Btn("↶", () => { clear(); DrawControls(); });
        undo.ToolTip = $"Reset {title} to {inherit} defaults";
        undo.Width = 25; undo.MinHeight = 23; undo.FontSize = 16; undo.Padding = new(0); undo.Margin = new(7, 0, 0, 0);
        undo.Foreground = ColorOf("Mint"); undo.IsEnabled = custom;
        DockPanel.SetDock(undo, Dock.Right); row.Children.Add(undo);
        return () =>
        {
            undo.IsEnabled = reset.IsEnabled = true;
            if (active != null && (active.Mix == null || !active.Changed || Overrides == clip?.Mix))
                RefreshRows();
        };
    }
    void DrawControls()
    {
        levelsPanel.Children.Clear(); rows.Children.Clear();
        reset.IsEnabled = Overrides != null;
        var mix = PreviewMix;
        void SliderRow(StackPanel panel, string title, double value, double? local, double maximum, Action<double?> set,
            double minimum = 0, double step = .01, string format = "P0")
        {
            var row = new DockPanel { Margin = new(0, panel == levelsPanel ? 3 : 6, 0, 0) };
            panel.Children.Add(row);
            row.Children.Add(Text(title, 100));
            var changed = ResetButton(row, title, local.HasValue, () => set(null));
            string Display(double v) => format == "ms" ? $"{v:0} ms" : v.ToString(format);
            var label = Text(Display(value), format == "ms" ? 75 : 54); label.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(label, Dock.Right); row.Children.Add(label);
            var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = step, IsSnapToTickEnabled = true, Value = value };
            System.Windows.Automation.AutomationProperties.SetName(slider, title);
            slider.ValueChanged += (_, _) => { set(slider.Value); label.Text = Display(slider.Value); changed(); };
            row.Children.Add(slider);
        }
        void Group(string title)
        {
            var label = Heading(title); label.Margin = new(0, 7, 0, 0); levelsPanel.Children.Add(label);
        }
        Group("AUDIO");
        SliderRow(levelsPanel, "Input gain", mix.Sensitivity, draft.Sensitivity, 6, v => draft = draft with { Sensitivity = v }, step: .1, format: "0.0×");
        SliderRow(levelsPanel, "Backing level", mix.BackingLevel, draft.BackingLevel, 1, v => draft = draft with { BackingLevel = v });
        Group("PICTURE");
        SliderRow(levelsPanel, "Clip speed", mix.Speed, draft.Speed, SceneMix.MaxSpeed, v =>
        {
            draft = draft with { Speed = v };
            if (active != null) RefreshRows();
        }, SceneMix.MinSpeed, SceneMix.SpeedStep, "0.##×");
        SliderRow(levelsPanel, "Glow", mix.Glow, draft.Glow, 1, v => draft = draft with { Glow = v });
        SliderRow(levelsPanel, "Brightness", mix.Light, draft.Light, 2, v => draft = draft with { Light = v });
        SliderRow(levelsPanel, "Scanlines", mix.Lines, draft.Lines, 1, v => draft = draft with { Lines = v });

        var toggle = new CheckBox { Content = inherit == null ? "Enable reaction for the show" : "React to audio", IsChecked = mix.Reactive };
        var enableRow = new DockPanel { Margin = new(0, 8, 0, 12) };
        var enableChanged = ResetButton(enableRow, "audio reaction", draft.Reactive.HasValue, () => draft = draft with { Reactive = null });
        toggle.Click += (_, _) => { draft = draft with { Reactive = toggle.IsChecked }; enableChanged(); };
        enableRow.Children.Add(toggle); rows.Children.Add(enableRow);
        rows.Children.Add(new WrapPanel { Children = { Text("EFFECT", 100), Text("AUDIO BAND", 122), Text("AMOUNT", 112) } });
        void Effect(string title, Modulation value, Modulation? local, Action<Modulation?> set)
        {
            var row = new DockPanel { Margin = new(0, 7, 0, 0) };
            var band = new ComboBox { ItemsSource = Enum.GetValues<AudioBand>(), SelectedItem = value.Band, Width = 104, Margin = new(0, 0, 18, 0) };
            var amount = new Slider { Minimum = 0, Maximum = 1, TickFrequency = .01, IsSnapToTickEnabled = true, Value = value.Amount };
            var label = Text($"{value.Amount:P0}", 54); label.TextAlignment = TextAlignment.Right;
            row.Children.Add(Text(title, 100)); row.Children.Add(band);
            var changed = ResetButton(row, title, local.HasValue, () => set(null));
            void Update()
            {
                set(new Modulation((AudioBand)band.SelectedItem, (float)amount.Value));
                label.Text = $"{amount.Value:P0}"; changed();
            }
            amount.ValueChanged += (_, _) => Update();
            band.SelectionChanged += (_, _) => Update();
            DockPanel.SetDock(label, Dock.Right); row.Children.Add(label); row.Children.Add(amount);
            rows.Children.Add(row);
        }
        Effect("Glow", mix.Effects.Glow, draft.ReactiveGlow, m => draft = draft with { ReactiveGlow = m });
        Effect("Brightness", mix.Effects.Brightness, draft.Brightness, m => draft = draft with { Brightness = m });
        Effect("Zoom", mix.Effects.Zoom, draft.Zoom, m => draft = draft with { Zoom = m });
        Effect("Hue shift", mix.Effects.Hue, draft.Hue, m => draft = draft with { Hue = m });
        Effect("RGB split", mix.Effects.Split, draft.Split, m => draft = draft with { Split = m });
        Effect("Ripple", mix.Effects.Ripple, draft.Ripple, m => draft = draft with { Ripple = m });
        SliderRow(rows, "Release", mix.Effects.ReleaseMs, draft.ReleaseMs, 1000,
            v => draft = draft with { ReleaseMs = (int?)v }, 50, 1, "ms");
        RefreshRows();
    }
}
