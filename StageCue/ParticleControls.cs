namespace StageCue;

public sealed partial class ReactionEditor
{
    readonly CheckBox reactParticles = new() { Content = "Audio spread", ToolTip = "React to sound in this scene only" };
    readonly CheckBox particleTest = new() { Content = "Test beat", ToolTip = "Try a silent beat in the private preview" };
    readonly ComboBox particleBand = new() { ItemsSource = Enum.GetValues<AudioBand>(), Width = 78, ToolTip = "Audio band" };
    readonly Slider particlePush = new() { Maximum = 2, TickFrequency = .05, IsSnapToTickEnabled = true };
    readonly Slider particleReturn = new() { Maximum = 1000, Minimum = 50, TickFrequency = 10, IsSnapToTickEnabled = true };
    bool loadingReaction;

    DockPanel BuildReaction()
    {
        var row = new DockPanel
        {
            Margin = new(0, 9, 0, 0), Height = 32,
            Resources = new ResourceDictionary { Source = new Uri("/StageCue;component/ChoiceStyles.xaml", UriKind.Relative) }
        };
        reactParticles.Width = 116;
        particleTest.Margin = new(9, 0, 0, 0);
        DockPanel.SetDock(particleTest, Dock.Right);
        row.Children.Add(reactParticles); row.Children.Add(particleTest);
        var settings = new DockPanel();
        row.Children.Add(settings);
        settings.Children.Add(particleBand);
        var strength = Text("", 49); var duration = Text("", 58);
        void AddSlider(string title, Slider slider, TextBlock value, string hint, double width)
        {
            value.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(value, Dock.Right);
            var label = Text(title, double.NaN);
            label.Margin = new(9, 0, 6, 0);
            System.Windows.Automation.AutomationProperties.SetName(slider, title);
            settings.Children.Add(new DockPanel { Width = width, Children = { label, value, slider }, ToolTip = hint });
        }
        AddSlider("Push", particlePush, strength, "Extra spread at the loudest point. 100% doubles the travel distance.", 149);
        AddSlider("Return", particleReturn, duration, "How quickly particles settle back after a hit", double.NaN);
        void Update()
        {
            bool enabled = reactParticles.IsChecked == true;
            settings.IsEnabled = enabled;
            settings.Opacity = enabled ? 1 : .5;
            particleTest.IsEnabled = enabled && broadcasting == null;
            if (!enabled) particleTest.IsChecked = false;
            strength.Text = $"{particlePush.Value:P0}";
            duration.Text = $"{particleReturn.Value:0} ms";
            if (loadingReaction || active == null) return;
            var value = new ParticleReaction(enabled, (AudioBand)particleBand.SelectedItem, (float)particlePush.Value, (int)particleReturn.Value);
            StackClip.ParticleAudio = value == new ParticleReaction() ? null : value;
            RefreshRows();
        }
        reactParticles.Click += (_, _) => Update();
        particleBand.SelectionChanged += (_, _) => Update();
        particlePush.ValueChanged += (_, _) => Update();
        particleReturn.ValueChanged += (_, _) => Update();
        refreshReaction = Update;
        return row;
    }
    Action refreshReaction = null!;
    void LoadReaction()
    {
        var value = StackClip.ParticleAudio ?? new();
        loadingReaction = true;
        reactParticles.IsChecked = value.Enabled;
        particleBand.SelectedItem = value.Band;
        particlePush.Value = value.Push;
        particleReturn.Value = value.ReturnMs;
        refreshReaction();
        loadingReaction = false;
    }
}
