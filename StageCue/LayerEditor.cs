using Microsoft.Win32;
namespace StageCue;

public sealed partial class ReactionEditor
{
    DockPanel layerPanel = null!;
    Surface layerView = null!;
    TextBlock layerStatus = null!;
    Button layerTab = null!, add = null!, file = null!, addDrawing = null!, copyFx = null!;
    readonly ComboBox sources = new();
    readonly StackPanel layerRows = new(), controls = new();
    Button moreLayers = null!;
    bool advanced;
    sealed record Source(string Title, Clip Clip, Song Song)
    {
        public override string ToString() => Title;
    }
    Source[] available = [];
    int selected;
    bool redraw;
    Clip StackClip => active!.Preview;
    List<Layer> Layers => StackClip.Layers;
    LayerLayout Order => StackClip.Order;

    DockPanel BuildLayers(Show show)
    {
        var panel = new DockPanel
        {
            Resources = new ResourceDictionary { Source = new Uri("/StageCue;component/ChoiceStyles.xaml", UriKind.Relative) }
        };
        var left = new StackPanel { Width = 472, Margin = new(0, 0, 24, 0) };
        panel.Children.Add(left);
        layerView = new Surface { Height = 266 };
        left.Children.Add(layerView);
        layerStatus = Text("", double.NaN);
        layerStatus.Margin = new(0, 6, 0, 10);
        left.Children.Add(layerStatus);
        available = show.Songs.SelectMany(s => s.Clips.Select(c => new Source(s.Name + "   /   " + c.Name, c, s))).ToArray();
        sources.ToolTip = "Choose a source scene to use its media, drawing or picture effects";
        sources.SelectionChanged += (_, _) => SourceButtons();
        add = Btn("+ Add layer", () =>
        {
            if (sources.SelectedItem is Source s) Insert(Layer.FromClip(s.Clip));
        });
        add.ToolTip = "Use just the original video or image from the selected scene";
        addDrawing = Btn("+ Drawing", () =>
        {
            if (SourceDrawing() is not { Count: > 0 } strokes) return;
            if (!active!.Drawing.Append(strokes))
            {
                layerStatus.Text = "Drawing too large for this scene. Remove some strokes first.";
                layerStatus.Foreground = ColorOf("Gold");
                return;
            }
            selected = Order.Paint;
            Edited(); DrawStack();
            LayerMessage("Drawing added. Undo in Draw & particles.");
        });
        addDrawing.ToolTip = "Add all strokes from the selected scene. Keep this scene’s audio settings.";
        copyFx = Btn("Copy picture FX", () =>
        {
            if (sources.SelectedItem is not Source s) return;
            var basis = show.SongDefaults(s.Song);
            var local = edits.TryGetValue(s.Clip, out var edit) ? edit.Mix : s.Clip.Mix;
            var mix = local?.Apply(basis) ?? basis;
            draft = draft with { Light = mix.Light, Glow = mix.Glow, Lines = mix.Lines };
            Preset(mix.Effects);
            selected = Order.Fx; DrawStack();
            LayerMessage("Picture FX copied. Audio levels and particle settings kept.");
        });
        copyFx.ToolTip = "Replace this scene’s picture effects with the selected scene’s settings. Keep input gain, backing level and audio switches.";
        file = Btn("+ From file…", OpenFile);
        file.ToolTip = "Select one or more H.264 videos, PNGs or JPEGs";
        add.Margin = new(8, 0, 0, 0);
        add.Background = ColorOf("Mint"); add.Foreground = ColorOf("Ink");
        DockPanel.SetDock(add, Dock.Right);
        left.Children.Add(new DockPanel { Children = { add, sources } });
        moreLayers = Btn("More controls", () => { advanced = !advanced; DrawStack(); });
        moreLayers.ToolTip = "Reorder, resize, blend or remove a layer";
        moreLayers.Margin = new(0);
        DockPanel.SetDock(moreLayers, Dock.Right);
        left.Children.Add(new DockPanel { Margin = new(0, 10, 0, 0), LastChildFill = false,
            Children = { moreLayers, file, addDrawing, copyFx } });
        var right = new StackPanel();
        panel.Children.Add(right);
        var opacity = Heading("OPACITY");
        opacity.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(opacity, Dock.Right);
        right.Children.Add(new DockPanel { Children = { opacity, Heading("LAYERS") } });
        right.Children.Add(layerRows);
        right.Children.Add(controls);
        return panel;
    }
    void LayerMessage(string text)
    {
        if (!playing) return;
        layerStatus.Text = text; layerStatus.Foreground = ColorOf("Mint");
    }
    List<PaintStroke>? SourceDrawing() => sources.SelectedItem is Source s
        ? edits.TryGetValue(s.Clip, out var edit) ? edit.Drawing.Strokes : s.Clip.Drawing : null;
    void SourceButtons()
    {
        add.IsEnabled = file.IsEnabled && sources.SelectedItem != null;
        copyFx.IsEnabled = sources.SelectedItem != null;
        addDrawing.IsEnabled = SourceDrawing() is { Count: > 0 };
    }
    void SelectStack()
    {
        sources.ItemsSource = available.Where(s => s.Clip != clip).ToArray();
        sources.SelectedIndex = 0;
        selected = Layers.Count + 1;
        DrawStack();
    }
    void OpenFile()
    {
        int free = Layer.Limit - Layers.Count;
        var dlg = new OpenFileDialog { Title = $"Choose up to {free} media overlays", Multiselect = free > 1,
            Filter = "Video or image|*.mp4;*.mov;*.m4v;*.png;*.jpg;*.jpeg" };
        if (dlg.ShowDialog(this) != true) return;
        if (dlg.FileNames.Length > free)
        {
            MessageBox.Show(this, $"This scene has room for {free} more overlays. Select fewer files.", "StageCue");
            return;
        }
        foreach (var path in dlg.FileNames)
            selected = StackClip.AddLayer(new Layer { File = path, Opacity = Layer.IsImage(path) ? 1 : .5f });
        ReloadLayers();
    }
    void Insert(Layer layer)
    {
        if (Layers.Count >= Layer.Limit) return;
        selected = StackClip.AddLayer(layer);
        ReloadLayers();
    }
    void ReloadLayers()
    {
        active!.LayersReady = false;
        ResetPreview(); DrawStack(); RefreshRows();
    }
    void AdjustLayer()
    {
        redraw = true;
        RefreshRows();
    }
    void RemoveLayer(int position)
    {
        StackClip.RemoveLayer(position);
        selected = Math.Min(position, Layers.Count + 1);
        ReloadLayers();
    }
    void OpacityRow(FrameworkElement label, string title, float value, Action<float> update, int? mediaPosition = null)
    {
        var amount = Text($"{value:P0}", 47);
        amount.TextAlignment = TextAlignment.Right;
        var slider = new Slider { Minimum = 0, Maximum = 1, Value = value,
            TickFrequency = .01, IsSnapToTickEnabled = true, SmallChange = .01, LargeChange = .1,
            ToolTip = title + " opacity" };
        System.Windows.Automation.AutomationProperties.SetName(slider, title + " opacity");
        slider.ValueChanged += (_, _) =>
        {
            update((float)slider.Value);
            amount.Text = $"{slider.Value:P0}";
            AdjustLayer();
        };
        DockPanel.SetDock(amount, Dock.Right);
        if (!advanced)
        {
            amount.Foreground = ColorOf("Mint"); amount.FontWeight = FontWeights.SemiBold;
            var name = new TextBlock { Text = title, ToolTip = title, FontSize = 14, FontWeight = FontWeights.SemiBold };
            var row = new DockPanel();
            if (mediaPosition is int position)
            {
                var remove = Btn("Remove", () => RemoveLayer(position));
                remove.MinHeight = 22; remove.FontSize = 12; remove.Padding = new(8, 2, 8, 2);
                remove.Margin = new(9, 0, 0, 0); remove.Foreground = ColorOf("Red");
                remove.ToolTip = $"Remove {title} from this scene. The source file stays in place.";
                System.Windows.Automation.AutomationProperties.SetName(remove, "Remove layer " + title);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
            }
            row.Children.Add(amount); row.Children.Add(name);
            var card = new StackPanel { Children = { row, slider } };
            layerRows.Children.Add(new Border { Background = ColorOf("Line"), Padding = new(12, 8, 12, 4),
                CornerRadius = new(7), Margin = new(0, 7, 0, 0), Child = card });
            return;
        }
        slider.Width = 100; slider.Margin = new(8, 0, 3, 0);
        DockPanel.SetDock(slider, Dock.Right);
        layerRows.Children.Add(new DockPanel { Height = 32, Margin = new(0, 4, 0, 0), Children = { amount, slider, label } });
    }
    void Move(int delta)
    {
        int other = selected + delta;
        var order = Order;
        bool Media(int i) => i != order.Paint && i != order.Fx;
        if (Media(selected) && Media(other))
        {
            int a = order.MediaIndex(selected), b = order.MediaIndex(other);
            (Layers[a], Layers[b]) = (Layers[b], Layers[a]);
        }
        else StackClip.Layout = order.Swap(selected, other);
        selected = other;
        ReloadLayers();
    }
    void DrawStack()
    {
        controls.Visibility = addDrawing.Visibility = copyFx.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
        moreLayers.Content = advanced ? "Less" : "More controls";
        file.IsEnabled = Layers.Count < Layer.Limit;
        file.Content = file.IsEnabled ? "+ From file…" : "Stack full";
        SourceButtons();
        layerRows.Children.Clear(); controls.Children.Clear();
        var order = Order;
        for (int i = Layers.Count + 1; i >= 0; i--)
        {
            int index = i;
            var button = Btn("", () => { selected = index; DrawStack(); });
            string type, title;
            float level;
            Action<float> change;
            if (i == order.Paint)
            {
                type = "DRAW";
                int count = active!.Drawing.Strokes.Count;
                title = count == 0 ? "Particles & drawing" : $"Drawing  ·  {count} " + (count == 1 ? "stroke" : "strokes");
                level = order.PaintOpacity;
                change = value => StackClip.Layout = Order with { PaintOpacity = value };
            }
            else if (i == order.Fx)
            {
                type = "FX"; title = "Picture FX";
                level = order.FxOpacity;
                change = value => StackClip.Layout = Order with { FxOpacity = value };
            }
            else
            {
                var media = Layers[order.MediaIndex(i)];
                type = media.IsStill ? "IMAGE" : "VIDEO";
                // A layered scene may reuse this video as its base under a different name.
                title = available.FirstOrDefault(s => s.Clip.File == media.File && s.Clip.Layers.Count == 0)?.Clip.Name
                    ?? Path.GetFileNameWithoutExtension(media.File);
                button.ToolTip = media.File;
                level = media.Opacity;
                change = value => media.Opacity = value;
            }
            button.Content = new DockPanel { Children =
            {
                new TextBlock { Text = type, FontSize = 11, FontWeight = FontWeights.Bold, Width = 48,
                    Foreground = ColorOf(i == selected ? "Ink" : "Muted") },
                new TextBlock { Text = title }
            } };
            button.Margin = new(0);
            button.Padding = new(10, 4, 10, 4);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (selected == i) { button.Background = ColorOf("Mint"); button.Foreground = ColorOf("Ink"); }
            OpacityRow(button, title, level, change, i == order.Paint || i == order.Fx ? null : i);
        }
        var bottom = Text("BASE     /     " + StackClip.Name, double.NaN);
        bottom.Margin = new(10, 0, 0, 0);
        bottom.ToolTip = StackClip.File;
        OpacityRow(bottom, StackClip.Name + "   ·   Base", order.BaseOpacity, v => StackClip.Layout = Order with { BaseOpacity = v });
        if (!advanced) return;
        controls.Margin = new(0, 9, 0, 0);

        bool paint = selected == order.Paint, fx = selected == order.Fx;
        var layer = paint || fx ? null : Layers[order.MediaIndex(selected)];
        var up = Btn("Move up", () => Move(1)); up.IsEnabled = selected < Layers.Count + 1;
        var down = Btn("Move down", () => Move(-1)); down.IsEnabled = selected > 0;
        var edit = layer == null ? Btn(paint ? "Draw & particles" : "Audio & FX", () => Tab(paint)) : Btn("Remove", () => RemoveLayer(selected));
        controls.Children.Add(new WrapPanel { Children = { up, down, edit } });
        if (!fx)
        {
            var blend = new ComboBox { ItemsSource = Enum.GetValues<BlendMode>(), SelectedItem = layer?.Blend ?? order.PaintBlend,
                Width = 114, Margin = new(0, 0, 16, 0) };
            blend.SelectionChanged += (_, _) =>
            {
                var mode = (BlendMode)blend.SelectedItem;
                if (layer != null) layer.Blend = mode;
                else StackClip.Layout = Order with { PaintBlend = mode };
                AdjustLayer();
            };
            var loop = new CheckBox { Content = "Loop", IsChecked = layer?.Loop, VerticalAlignment = VerticalAlignment.Center,
                Visibility = layer is { IsStill: false } ? Visibility.Visible : Visibility.Collapsed };
            loop.Click += (_, _) => { layer!.Loop = loop.IsChecked == true; AdjustLayer(); };
            controls.Children.Add(new WrapPanel { Margin = new(0, 10, 0, 4), Children = { Text("Blend", 82), blend, loop } });
        }
        void Adjust(string title, float value, double min, double max, Action<float> update)
        {
            var amount = Text($"{value:P0}", 60); amount.TextAlignment = TextAlignment.Right;
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = .01, IsSnapToTickEnabled = true };
            slider.ValueChanged += (_, _) => { update((float)slider.Value); amount.Text = $"{slider.Value:P0}"; AdjustLayer(); };
            DockPanel.SetDock(amount, Dock.Right);
            controls.Children.Add(new DockPanel { Margin = new(0, 4, 0, 0), Children = { Text(title, 82), amount, slider } });
        }
        if (layer == null)
        {
            var hint = Text(paint ? "One layer holds all the strokes in this scene. Set opacity to zero to hide them."
                : "Adjust the strength of the picture effects here. Particle audio and backing volume stay independent.", double.NaN);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new(0, 12, 0, 0); controls.Children.Add(hint);
            return;
        }
        Adjust("Size", layer.Size, .05, 1, v => layer.Size = v);
        Adjust("Horizontal", layer.X, -.5, .5, v => layer.X = v);
        Adjust("Vertical", layer.Y, -.5, .5, v => layer.Y = v);
    }
}
