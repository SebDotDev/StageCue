namespace StageCue;

public class Sheet : Window
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(22, 16, 22, 20) };
    protected static Brush ColorOf(string name) => (Brush)Application.Current.FindResource(name);
    public Sheet(Window owner, string title, double width = 520, double heightLimit = 640)
    {
        Owner = owner; Title = "StageCue   /   " + title; Width = width;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height; ShowInTaskbar = false;
        Background = ColorOf("Card"); Foreground = Brushes.White; FontSize = 14;
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(
            (nint h, int msg, nint w, nint l, ref bool handled) =>
            {
                if ((msg == 0x112 && ((int)w & 0xfff0) == 0xf010) || (msg == 0xa1 && w == 2)) handled = true;
                return 0;
            });
        MaxHeight = Math.Max(230, Math.Min(heightLimit, owner.ActualHeight - 18));
        MaxWidth = Math.Max(320, owner.ActualWidth - 20);
        Content = new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 22, Margin = new(0, 0, 0, 8) });
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }
    public T Add<T>(T x) where T : UIElement { Body.Children.Add(x); return x; }
    public TextBlock Label(string value, string brush = "Muted") => Add(new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Foreground = ColorOf(brush), Margin = new(0, 6, 0, 6) });
    public static Button Btn(string title, Action act, bool main = false)
    {
        var b = new Button { Content = title, Margin = new(0, 0, 7, 0) };
        if (main) b.Style = (Style)Application.Current.FindResource("Primary");
        b.Click += (_, _) => act(); return b;
    }
    public void Row(params UIElement[] elements)
    {
        var row = Add(new WrapPanel { Margin = new(0, 8, 0, 2) });
        foreach (var el in elements) row.Children.Add(el);
    }
    public static string? Ask(Window owner, string title, string initial)
    {
        var dlg = new Sheet(owner, title, 440);
        var edit = dlg.Add(new TextBox { Text = initial, MaxLength = 100 });
        var ok = Btn("Apply", () => { if (edit.Text.Trim() != "") dlg.DialogResult = true; }, true);
        ok.IsDefault = true;
        dlg.Row(ok, Btn("Cancel", dlg.Close));
        dlg.Loaded += (_, _) => { edit.Focus(); edit.SelectAll(); };
        return dlg.ShowDialog() == true ? edit.Text.Trim() : null;
    }
}

public sealed class DeviceSheet : Sheet
{
    readonly ComboBox desk, output, source, mic, speaker;
    readonly TextBlock note;
    readonly Layout layout;
    public MonitorInfo Console => (MonitorInfo)desk.SelectedItem;
    public MonitorInfo? Project => output.SelectedItem as MonitorInfo;
    public string Playback => (speaker.SelectedItem as Endpoint)?.Id ?? "";
    public string Capture => (mic.SelectedItem as Endpoint)?.Id ?? "";
    public bool Mixer => source.SelectedIndex == 1;
    public readonly CheckBox Listen;
    public DeviceSheet(Window owner, Settings s, MonitorInfo current, AudioEngine audio) : base(owner, "Audio & screens", 640, 680)
    {
        layout = Layout.Read();
        ComboBox Choice(string name, IEnumerable<object> options, object? initial)
        {
            Label(name);
            var box = Add(new ComboBox { ItemsSource = options.ToArray(), SelectedIndex = 0 });
            if (initial != null) box.SelectedItem = initial;
            return box;
        }
        desk = Choice("Locked operator screen", layout.Screens, layout.Find(current.Id));
        output = Choice("Projector • use a separate extended display", new object[] { "Off • rehearse on one screen" }.Concat(layout.Screens), layout.Find(s.Output));
        note = Label("", "Gold");
        void Verify()
        {
            note.Text = Project == null ? "Projection is off. Select a display, apply, then click Project." : layout.Safe(Console, Project) ? "Ready to assign. Project starts only from the console." : "Unsafe assignment. Use Extend and select two different displays.";
        }
        desk.SelectionChanged += (_, _) => Verify(); output.SelectionChanged += (_, _) => Verify(); Verify();
        var devices = owner is Desk { OffscreenTest: true } ? new List<Endpoint>() : AudioEngine.Devices(false).ToList();
        devices.Insert(0, new("", "Windows default output"));
        if (devices.All(x => x.Id != s.Playback)) devices.Add(new(s.Playback, "Unavailable output • select another"));
        speaker = Choice("Backing output • takes effect on the next fresh play", devices, devices.Find(x => x.Id == s.Playback));
        source = Choice("Analysis source", new[] { "Backing track", "Live mixer • analysis only" }, null);
        source.SelectedIndex = s.AnalyzeMixer ? 1 : 0;
        var inputs = owner is Desk { OffscreenTest: true } ? new List<Endpoint>() : AudioEngine.Devices(true).ToList();
        inputs.Insert(0, new("", "No input selected"));
        mic = Choice("Mixer / interface input", inputs, inputs.Find(x => x.Id == s.Capture));
        Listen = Add(new CheckBox { Content = "Enable mixer capture for this session", IsChecked = audio.Capturing, Margin = new(0, 12, 0, 2) });
        Label("Input is never routed to the speakers. Capture starts only when enabled and applied.");
        Row(Btn("Apply", () =>
        {
            if (desk.SelectedItem == null || Project != null && !Layout.Read().Safe(Console, Project)) { note.Text = "Check the two displays again."; return; }
            if (Listen.IsChecked == true && (!Mixer || Capture == "")) { note.Text = "Select Live mixer and an input, or clear Enable."; return; }
            DialogResult = true;
        }, true), Btn("Cancel", Close));
    }
}

public sealed class Mapper : Sheet
{
    readonly Show data;
    readonly ListBox list;
    readonly ComboBox action;
    readonly TextBlock prompt;
    readonly Button learn;
    readonly Action changed;
    readonly List<Destination> options = [];
    Mapping? editing;
    string? input;
    bool learning;
    sealed record Destination(string Label, Command Action, Guid? Id = null)
    {
        public override string ToString() => Label;
    }
    public Mapper(Window owner, Show show, string midi, Action<string> select, Action save) : base(owner, "Key & MIDI mapper", 680, 680)
    {
        data = show; changed = save;
        Label("MIDI input on this PC • reconnect by selecting the device again");
        var ports = owner is Desk { OffscreenTest: true } ? Array.Empty<string>() : Inputs.Devices();
        var box = Add(new ComboBox { ItemsSource = new[] { "Off" }.Concat(ports), SelectedIndex = Array.IndexOf(ports, midi) + 1 });
        var portStatus = Label("Show triggers are paused while this window is open.");
        box.SelectionChanged += (_, _) =>
        {
            try { select(box.SelectedIndex > 0 ? ports[box.SelectedIndex - 1] : ""); portStatus.Text = "Device choice applied on this PC."; }
            catch (Exception e) { portStatus.Text = e.Message; }
        };
        list = Add(new ListBox { Height = 154, Background = ColorOf("Ink"), Foreground = Brushes.White, BorderBrush = ColorOf("Line"), Padding = new(4), FontSize = 15 });
        options.AddRange([new("Global next cue", Command.Next), new("Toggle blackout", Command.Blackout), new("Play / pause backing", Command.PlayPause), new("Stop backing", Command.Stop), new("Toggle audio reaction", Command.ToggleReactive)]);
        for (int i = 0; i < show.Songs.Count; i++)
        {
            var s = show.Songs[i]; var label = $"{i + 1:00}  {s.Name}";
            options.Add(new("Next in song  /  " + label, Command.SongNext, s.Id));
            if (s.Track != null) options.Add(new("Start backing  /  " + label, Command.StartBacking, s.Id));
            for (int j = 0; j < s.Clips.Count; j++)
            {
                var c = s.Clips[j]; options.Add(new($"Cue  /  {label}  /  {j + 1:00}  {c.Name}", Command.Cue, c.Id));
            }
        }
        Row(Btn("+  New binding", Reset), Btn("Remove selected", () =>
        {
            if (editing == null) return;
            data.Bindings.Remove(editing); changed(); Reset();
        }));
        Label("Start backing plays the assigned song from the beginning and replaces current audio.");
        action = Add(new ComboBox { ItemsSource = options, SelectedIndex = 0, MaxDropDownHeight = 240 });
        prompt = Label("", "Mint");
        learn = Btn("Learn input", () =>
        {
            learning = !learning;
            prompt.Text = learning ? "Press a single PC key, MIDI note or CC button…" : "Learning cancelled.";
            learn!.Content = learning ? "Cancel learn" : "Learn input";
        });
        Row(learn, Btn("Apply binding", Apply, true), Btn("Done", Close));
        Label("Select a row to edit. CC fires at 64 or higher, then resets below 64. Save the show to keep changes.");
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            editing = data.Bindings[list.SelectedIndex];
            action.SelectedItem = Find(editing); input = editing.Input;
            learning = false; learn.Content = "Learn input"; prompt.Text = "Editing   •   " + input;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (!learning || e.Key == Key.Escape) return;
            e.Handled = true;
            var key = Inputs.KeyName(e.Key, e.IsRepeat, Keyboard.Modifiers);
            if (key != null) Receive(key);
        };
        Reset();
    }
    Destination Find(Mapping m) => options.First(o => o.Action == m.Action && o.Id == m.Target);
    public void Receive(string value)
    {
        if (!IsActive) return;
        Learn(value);
    }
    void Learn(string value)
    {
        if (!learning) return;
        input = value; learning = false; learn.Content = "Learn input";
        bool duplicate = data.Bindings.Any(m => m != editing && m.Input == value);
        prompt.Text = value + (duplicate ? "   •   Already bound. Select the existing row to edit." : "   •   Ready to apply");
    }
    internal void CheckLearning(Action<bool, string> check)
    {
        int count = data.Bindings.Count;
        void Arm() => learn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Arm(); Learn("Key Z"); Apply();
        check(data.Bindings.Count == count + 1 && data.Bindings.Last().Input == "Key Z", "mapper learns PC key");
        Arm(); Learn("Key Z"); Apply();
        check(data.Bindings.Count == count + 1 && prompt.Text.Contains("already"), "mapper duplicate has no effect");
        list.SelectedIndex = count;
        action.SelectedIndex = 5;
        Arm(); Learn("Ch 2  Note 61"); Apply();
        check(data.Bindings.Count == count + 1 && data.Bindings.Last() == new Mapping("Ch 2  Note 61", Command.SongNext, data.Songs.First().Id), "mapper edits to MIDI song advance");
        list.SelectedIndex = count;
        action.SelectedItem = options.First(o => o.Action == Command.StartBacking);
        Arm(); Learn("Ch 2  Note 62"); Apply();
        check(data.Bindings.Last() == new Mapping("Ch 2  Note 62", Command.StartBacking, data.Songs.First().Id)
            && !options.Any(o => o.Action == Command.StartBacking && o.Id == data.Songs.Last().Id), "mapper offers backing start only for songs with audio");
        list.SelectedIndex = count;
        Body.Children.OfType<WrapPanel>().SelectMany(r => r.Children.OfType<Button>()).First(b => (string)b.Content == "Remove selected").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(data.Bindings.Count == count, "mapper removes binding");
    }
    void Reset()
    {
        learning = false; editing = null; input = null; learn.Content = "Learn input";
        prompt.Text = "New binding   •   choose an action, then click Learn input";
        list.ItemsSource = data.Bindings.Select(m => m.Input + "     →     " + Find(m).Label).ToList();
        list.SelectedIndex = -1; action.SelectedIndex = 0;
    }
    void Apply()
    {
        if (learning || input == null || action.SelectedItem is not Destination target) { prompt.Text = "Learn an input and choose an action first."; return; }
        try { data.Bind(editing, new(input, target.Action, target.Id)); changed(); Reset(); prompt.Text = "Binding applied. Save the show to keep it."; }
        catch (Exception ex) { prompt.Text = ex.Message; }
    }
}
