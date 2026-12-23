namespace StageCue;

public partial class Desk
{
    void EditEffects(object sender, RoutedEventArgs e) => Dialog(() =>
    {
        var editor = new ReactionEditor(this, show, mixer, () => transport.Live?.Image ?? transport.Standby?.Image,
            () => audio.Levels(local.AnalyzeMixer), local.AnalyzeMixer ? "Live mixer" : "Backing track");
        if (editor.ShowDialog() != true) return;
        show.Effects = editor.Effects;
        show.Reactive = true; Reactive.IsChecked = true;
        Dirty(); Status("Audio effects enabled • save to keep changes");
    });
}

public sealed partial class ReactionEditor : Sheet
{
    readonly Surface preview = new() { Width = 352, Height = 198 };
    readonly StackPanel rows = new();
    readonly CheckBox simulate = new() { Content = "Test beat", Margin = new(0, 0, 10, 0) };
    readonly Show draft;
    AudioLevels pulse;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    public AudioEffects Effects => draft.Effects;
    public ReactionEditor(Window owner, Show show, Mixer mixer, Func<Texture?> image, Func<AudioLevels> levels, string source)
        : base(owner, "Audio reaction", 876)
    {
        draft = new Show { Light = show.Light, Glow = show.Glow, Lines = show.Lines, Effects = show.Effects with { } };
        var content = Add(new DockPanel());
        var left = new StackPanel { Width = 352, Margin = new(0, 0, 24, 0) };
        content.Children.Add(left);
        left.Children.Add(preview);
        var note = Text("PRIVATE PREVIEW", 350); note.Foreground = ColorOf("Mint");
        note.Margin = new(0, 6, 0, 8); left.Children.Add(note);
        Border Meter(string band)
        {
            var bar = new Border { Background = ColorOf("Mint"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            left.Children.Add(new DockPanel { Margin = new(0, 3, 0, 3), Children = { Text(band, 60),
                new Border { Background = ColorOf("Line"), Height = 6, VerticalAlignment = VerticalAlignment.Center, Child = bar } } });
            return bar;
        }
        var bass = Meter("Bass"); var mids = Meter("Mids"); var highs = Meter("Highs");
        left.Children.Add(new WrapPanel { Margin = new(0, 12, 0, 0), Children = { simulate, Text("Silent preview only", 170) } });
        var right = new StackPanel(); content.Children.Add(right);
        right.Children.Add(new WrapPanel { Children = { Text("EFFECT", 100), Text("AUDIO BAND", 122), Text("AMOUNT", 112) } });
        right.Children.Add(rows);
        DrawControls();
        right.Children.Add(new WrapPanel { Margin = new(0, 12, 0, 0), Children =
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
        Label("Choose a band for each effect. Set its amount to zero to turn it off. Release controls how quickly effects fade after a sound.");
        Row(Btn("Apply & enable", () => DialogResult = true, true), Btn("Cancel", Close));
        var clock = Stopwatch.StartNew();
        double last = 0;
        timer.Tick += (_, _) =>
        {
            try
            {
                var now = clock.Elapsed.TotalSeconds;
                var texture = image();
                bool test = simulate.IsChecked == true;
                var input = levels();
                if (test)
                {
                    float Beat(double phase) => (float)Math.Exp(-10 * ((now + phase) % .8));
                    input = new(Beat(0), Beat(0), Beat(.5), Beat(.25));
                }
                pulse = pulse.Follow(input, show.Sensitivity, Effects.ReleaseMs, now - last); last = now;
                bass.Width = 292 * pulse.Bass; mids.Width = 292 * pulse.Mids; highs.Width = 292 * pulse.Highs;
                note.Text = texture == null ? "Load a video cue to preview effects" :
                    "PRIVATE PREVIEW    /    " + (test ? "Test beat" : source);
                preview.Render(mixer, texture, null, 1, 0, draft, pulse, 1);
            }
            catch (Exception ex) { timer.Stop(); note.Text = ex.Message; note.ToolTip = ex.Message; note.Foreground = ColorOf("Red"); }
        };
        Loaded += (_, _) => timer.Start();
        Closed += (_, _) => { timer.Stop(); preview.Release(); };
    }
    static TextBlock Text(string value, double width) => new() { Text = value, Width = width, FontSize = 13, Foreground = ColorOf("Muted") };
    void Preset(AudioEffects effects) { draft.Effects = effects; DrawControls(); }
    void DrawControls()
    {
        rows.Children.Clear();
        void Effect(string title, Modulation value, Action<Modulation> set)
        {
            var band = new ComboBox { ItemsSource = Enum.GetValues<AudioBand>(), SelectedItem = value.Band, Width = 104, Margin = new(0, 0, 18, 0) };
            var amount = new Slider { Minimum = 0, Maximum = 1, TickFrequency = .01, IsSnapToTickEnabled = true, Value = value.Amount };
            var label = Text($"{value.Amount:P0}", 58); label.TextAlignment = TextAlignment.Right;
            void Update()
            {
                set(new((AudioBand)band.SelectedItem, (float)amount.Value));
                label.Text = $"{amount.Value:P0}";
            }
            amount.ValueChanged += (_, _) => Update();
            band.SelectionChanged += (_, _) => Update();
            DockPanel.SetDock(label, Dock.Right);
            rows.Children.Add(new DockPanel { Margin = new(0, 9, 0, 0), Children = { Text(title, 100), band, label, amount } });
        }
        Effect("Glow", Effects.Glow, m => Effects.Glow = m);
        Effect("Brightness", Effects.Brightness, m => Effects.Brightness = m);
        Effect("Zoom", Effects.Zoom, m => Effects.Zoom = m);
        Effect("Hue shift", Effects.Hue, m => Effects.Hue = m);
        Effect("RGB split", Effects.Split, m => Effects.Split = m);
        Effect("Ripple", Effects.Ripple, m => Effects.Ripple = m);
        var release = new Slider { Minimum = 50, Maximum = 1000, TickFrequency = 1, IsSnapToTickEnabled = true, Value = Effects.ReleaseMs };
        var ms = Text($"{Effects.ReleaseMs} ms", 75); ms.TextAlignment = TextAlignment.Right;
        release.ValueChanged += (_, _) => { Effects.ReleaseMs = (int)release.Value; ms.Text = $"{Effects.ReleaseMs} ms"; };
        DockPanel.SetDock(ms, Dock.Right);
        rows.Children.Add(new DockPanel { Margin = new(0, 14, 0, 0), Children = { Text("Release", 100), ms, release } });
    }
}
