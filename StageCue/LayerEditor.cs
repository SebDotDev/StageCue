using Microsoft.Win32;
namespace StageCue;

public partial class Desk
{
    void EditLayers(Clip clip) => Dialog(() =>
    {
        if (library) return;
        if (transport.Mixing || transport.Waiting) { Status("Wait for the transition to finish"); return; }
        var editor = new LayerEditor(this, show, clip, mixer, transport.Live?.Clip == clip);
        if (editor.ShowDialog() != true || clip.Layers.SequenceEqual(editor.Layers)) return;
        var layers = editor.Layers;
        if (layers.Any(l => Path.IsPathRooted(l.File)))
        {
            if (Demo && (!Confirm("Create a working copy of the demo before importing?") || !CopyNow())) return;
            layers = CopyFiles(() => layers.Select(l => Path.IsPathRooted(l.File)
                ? l with { File = show.Import(l.File) } : l).ToList());
        }
        clip.Layers = layers;
        Changed();
        Status(transport.Live?.Clip == clip ? "Layers updated • take this clip again to show changes" : "Layers updated • save to keep changes");
    });
}

public sealed partial class LayerEditor : Sheet
{
    readonly Show show;
    readonly Mixer mixer;
    readonly Clip draft;
    public List<Layer> Layers => draft.Layers;
    readonly Surface preview = new() { Width = 384, Height = 216 };
    readonly StackPanel rows = new(), controls = new();
    readonly ComboBox sources = new() { Width = 234, DisplayMemberPath = "Title" };
    readonly TextBlock status = new() { Margin = new(0, 6, 0, 8) };
    readonly Button add, file, apply;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    Scene? scene;
    bool started, redraw;
    int selected;
    sealed record Source(string Title, Clip Clip);
    public LayerEditor(Window owner, Show show, Clip clip, Mixer mixer, bool live)
        : base(owner, "Layers   /   " + clip.Name, 832)
    {
        this.show = show; this.mixer = mixer;
        draft = new Clip { Name = clip.Name, File = clip.File, Loop = clip.Loop, Layers = clip.Layers.Select(l => l with { }).ToList() };
        selected = Layers.Count - 1;
        var panel = Add(new DockPanel());
        var left = new StackPanel { Width = 384, Margin = new(0, 0, 24, 0) };
        panel.Children.Add(left);
        left.Children.Add(preview);
        left.Children.Add(status);
        sources.ItemsSource = show.Songs.SelectMany(s => s.Clips.Where(c => c != clip)
            .Select(c => new Source(s.Name + "   /   " + c.Name, c))).ToArray();
        sources.SelectedIndex = 0;
        sources.ToolTip = "Use a clip's original video without its layers";
        add = Btn("+ Add video", () =>
        {
            if (sources.SelectedItem is Source s)
                Insert(Layer.FromClip(s.Clip));
        });
        add.Margin = new(8, 0, 0, 0);
        left.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { sources, add } });
        file = Btn("+ From file…", OpenFile);
        left.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 12),
            Children = { file, Caption("H.264 video, PNG or JPEG") } });
        left.Children.Add(Caption(live ? "Live stays unchanged until you take this clip again." : "This preview is private. Apply, then take the clip."));
        var right = new StackPanel();
        panel.Children.Add(right);
        right.Children.Add(Caption($"FRONT TO BACK    /    UP TO {Layer.Limit} OVERLAYS"));
        right.Children.Add(rows);
        right.Children.Add(controls);
        apply = Btn("Apply layers", () => DialogResult = true, true);
        Row(apply, Btn("Cancel", Close));
        RefreshStack();
        timer.Tick += Tick;
        Loaded += (_, _) => timer.Start();
        Closed += (_, _) => { timer.Stop(); scene?.Dispose(); preview.Release(); };
    }
    static TextBlock Caption(string text) => new() { Text = text, Foreground = ColorOf("Muted"), FontSize = 13 };
    void OpenFile()
    {
        var dlg = new OpenFileDialog { Title = "Choose a layer", Filter = "Video or image|*.mp4;*.mov;*.m4v;*.png;*.jpg;*.jpeg" };
        if (dlg.ShowDialog(this) != true) return;
        var layer = new Layer { File = dlg.FileName };
        if (layer.IsStill) layer.Opacity = 1;
        Insert(layer);
    }
    void Insert(Layer layer)
    {
        Layers.Add(layer);
        selected = Layers.Count - 1;
        RefreshStack();
    }
    void RefreshStack()
    {
        file.IsEnabled = Layers.Count < Layer.Limit;
        add.IsEnabled = file.IsEnabled && sources.SelectedItem != null;
        DrawControls();
        scene?.Dispose();
        scene = new Scene(draft, f => Path.IsPathRooted(f) ? f : show.PathOf(f));
        started = false; apply.IsEnabled = false;
        status.Text = "Loading preview…"; status.Foreground = ColorOf("Muted");
    }
    void Tick(object? sender, EventArgs args)
    {
        if (scene == null) return;
        try
        {
            double now = clock.Elapsed.TotalSeconds;
            scene.Update(mixer, now, redraw);
            redraw = false;
            preview.Render(mixer, scene.Image, null, 1, 0, show, default, 1);
            if (scene.Error != null) throw new InvalidDataException(scene.Error);
            if (!scene.Ready || started) return;
            scene.Play(now); started = true; apply.IsEnabled = true;
            status.Text = "PRIVATE PREVIEW    /    MUTED"; status.Foreground = ColorOf("Mint");
        }
        catch (Exception ex)
        {
            scene.Dispose(); scene = null; apply.IsEnabled = false;
            status.Text = ex.Message; status.ToolTip = ex.Message; status.Foreground = ColorOf("Red");
        }
    }
    void Move(int delta)
    {
        var item = Layers[selected];
        Layers.RemoveAt(selected);
        selected += delta;
        Layers.Insert(selected, item);
        RefreshStack();
    }
    void DrawControls()
    {
        rows.Children.Clear(); controls.Children.Clear();
        for (int i = Layers.Count - 1; i >= 0; i--)
        {
            int index = i;
            var button = Btn("", () => { selected = index; DrawControls(); });
            button.Content = new TextBlock { Text = Path.GetFileName(Layers[i].File), ToolTip = Layers[i].File };
            button.Margin = new(0, 5, 0, 0);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            if (selected == i) { button.Background = ColorOf("Ink"); button.Foreground = ColorOf("Mint"); }
            rows.Children.Add(button);
        }
        var bottom = Caption("Base    /    " + draft.Name);
        bottom.Margin = new(0, 7, 0, 7); rows.Children.Add(bottom);
        if (selected < 0)
        {
            controls.Children.Add(new TextBlock { Text = "Choose a video from the show or add a file. Each new layer starts on top.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 14, 0, 0) });
            return;
        }
        var layer = Layers[selected];
        var up = Btn("Move up", () => Move(1)); up.IsEnabled = selected < Layers.Count - 1;
        var down = Btn("Move down", () => Move(-1)); down.IsEnabled = selected > 0;
        var remove = Btn("Remove", () => { Layers.RemoveAt(selected); selected = Math.Min(selected, Layers.Count - 1); RefreshStack(); });
        controls.Children.Add(new WrapPanel { Children = { up, down, remove } });
        var blend = new ComboBox { ItemsSource = Enum.GetValues<BlendMode>(), SelectedItem = layer.Blend, Width = 114, Margin = new(0, 0, 16, 0) };
        blend.SelectionChanged += (_, _) => { layer.Blend = (BlendMode)blend.SelectedItem; redraw = true; };
        var loop = new CheckBox { Content = "Loop", IsChecked = layer.Loop, VerticalAlignment = VerticalAlignment.Center, Visibility = layer.IsStill ? Visibility.Collapsed : Visibility.Visible };
        loop.Click += (_, _) => layer.Loop = loop.IsChecked == true;
        controls.Children.Add(new WrapPanel { Margin = new(0, 10, 0, 4), Children = { Caption("Blend    "), blend, loop } });
        void Adjust(string title, float value, double min, double max, Action<float> update)
        {
            var label = Caption(title); label.Width = 82;
            var amount = Caption($"{value:P0}"); amount.Width = 60; amount.TextAlignment = TextAlignment.Right;
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = .01, IsSnapToTickEnabled = true };
            slider.ValueChanged += (_, _) => { update((float)slider.Value); amount.Text = $"{slider.Value:P0}"; redraw = true; };
            DockPanel.SetDock(amount, Dock.Right);
            controls.Children.Add(new DockPanel { Margin = new(0, 4, 0, 0), Children = { label, amount, slider } });
        }
        Adjust("Opacity", layer.Opacity, 0, 1, v => layer.Opacity = v);
        Adjust("Size", layer.Size, .05, 1, v => layer.Size = v);
        Adjust("Horizontal", layer.X, -.5, .5, v => layer.X = v);
        Adjust("Vertical", layer.Y, -.5, .5, v => layer.Y = v);
    }
}
