using NAudio.Wave;
using System.ComponentModel;
namespace StageCue;

public partial class Desk : Window
{
    readonly Mixer mixer;
    readonly Settings local;
    readonly Inputs inputs = new();
    readonly AudioEngine audio = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
    readonly bool smoke;
    internal bool OffscreenTest => smoke;
    MonitorInfo desk;
    Pin pin = null!;
    Projector? projector;
    Mapper? mapper;
    Show show = null!;
    Transport transport = null!;
    Song? selected;
    bool dirty, editing, busy, initializing = true, closed, resetPending, displayChanged, started;
    Clip? lastLive, lastStandby;
    double lastLabels = -1, lastCheck = -1, lastTick;
    AudioLevels pulse;
    double Now => clock.Elapsed.TotalSeconds;
    Brush BrushOf(string key) => (Brush)FindResource(key);
    bool Demo => StringComparer.OrdinalIgnoreCase.Equals(show.Manifest, Program.Demo);
    public Desk(bool smoke = false, string? manifest = null)
    {
        this.smoke = smoke;
        local = smoke ? new() : Settings.Read();
        mixer = new Mixer();
        var layout = Layout.Read(); desk = layout.Find(local.Operator) ?? layout.Screens.First();
        InitializeComponent(); InitLibrary();
        thumbnails = new(Dispatcher, PreviewReady);
        Deactivated += (_, _) => { CancelResult(); CancelPointer(); };
        if (smoke)
        {
            ShowActivated = false; ShowInTaskbar = false;
            var off = new System.Drawing.Rectangle(layout.Screens.Min(x => x.Area.Left) - 4000, 0, 1366, 720);
            desk = desk with { Area = off, Work = off }; Left = off.X; Top = off.Y;
        }
        SourceInitialized += (_, _) => { pin = new Pin(this, desk.Work, DeviceChange); pin.Move(desk.Work); };
        Loaded += (_, _) =>
        {
            if (started) return;
            started = true;
            pin.Move(desk.Work);
            Gain.Value = Math.Clamp(local.Volume, 0, 1); audio.Gain = (float)Gain.Value;
            try { Load(StageCue.Show.Load(manifest ?? Program.Demo), manifest == null); }
            catch (Exception e) when (!smoke)
            {
                Load(new Show { Manifest = Program.Demo, Name = "Empty show" });
                Status("Show unavailable • create or open a show • " + e.Message);
            }
            if (local.Midi != "") Try(() => ConnectMidi(local.Midi));
            timer.Tick += Tick; timer.Start();
        };
        Closing += ClosingDesk;
        Closed += (_, _) =>
        {
            closed = true; timer.Stop(); StopProjection(); ShutdownLibrary(); SilentSurface.Release(); stock?.Dispose();
            thumbnails.Dispose(); inputs.Dispose(); audio.Dispose(); transport?.Dispose();
            ProgramView.Release(); NextView.Release(); mixer.Dispose();
            if (!smoke) try { local.Save(); } catch { }
        };
    }
    void ClosingDesk(object? sender, CancelEventArgs e)
    {
        if (smoke) return;
        if (mediaCancel != null) { StopMedia(); e.Cancel = true; Status("Cancelling transfer • close when complete"); return; }
        if (busy || editing) { e.Cancel = true; return; }
        editing = true;
        try
        {
            if ((projector != null || audio.State != PlaybackState.Stopped) && !Confirm("Stop projection and sound, then exit?") || !CanReplace()) e.Cancel = true;
        }
        catch (Exception ex) { e.Cancel = true; Warn(ex.Message); }
        finally { editing = false; }
    }
    void ExitApp(object s, RoutedEventArgs e) => Close();
    void Status(string text) { Message.Text = text.ReplaceLineEndings(" "); Message.ToolTip = text; }
    void Warn(string text) { Status(text); MessageBox.Show(this, text, "StageCue", MessageBoxButton.OK, MessageBoxImage.Warning); }
    bool Confirm(string text) => MessageBox.Show(this, text, "StageCue", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    void Try(Action action)
    {
        try { action(); } catch (Exception ex) { Status(ex.Message); }
    }
    void Dialog(Action action)
    {
        if (editing || busy) return;
        editing = true;
        try { action(); }
        catch (Exception ex) { Warn(ex.Message); }
        finally { editing = false; Keyboard.ClearFocus(); Focus(); }
    }
    void DeviceChange(bool changed)
    {
        if (smoke || closed) return;
        displayChanged |= changed;
        if (changed) projector?.Lock.Hide();
        if (resetPending) return;
        resetPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
        {
            resetPending = false; bool changed = displayChanged; displayChanged = false;
            if (!closed) VerifyDisplays(changed);
        }));
    }
    void VerifyDisplays(bool changed)
    {
        var layout = Layout.Read();
        var found = layout.Find(desk.Id) ?? layout.Screens.FirstOrDefault();
        if (projector != null && (changed || !pin.InPlace || !projector.Lock.InPlace || !layout.Safe(desk, projector.Monitor)))
        {
            StopProjection(); Status("Projection stopped • recheck display assignments");
        }
        if (found != null && (found != desk || !pin.InPlace)) { desk = found; pin.Move(desk.Work); }
    }
    void StopProjection()
    {
        var old = projector; projector = null;
        if (old == null) return;
        old.Lock.Hide(); old.Screen.Release(); old.Close(); Topmost = false;
        Project.Content = "Project"; Project.Foreground = BrushOf("Mint");
    }
    void Projection(object s, RoutedEventArgs e)
    {
        if (projector != null) { StopProjection(); Status("Projection stopped"); return; }
        if (smoke) return;
        Dialog(() =>
        {
            if (!timer.IsEnabled) throw new InvalidOperationException("Restart StageCue before projecting.");
            var layout = Layout.Read();
            var output = layout.Find(local.Output);
            if (!layout.Safe(desk, output) || !pin.InPlace) { Status("Assign a separate extended display, then click Project again."); Configure(); return; }
            if (!Confirm($"Start fullscreen output on {output}?\n\nThe console stays on {desk}.")) return;
            if (!Layout.Read().Safe(desk, output) || !pin.InPlace) throw new IOException("Display layout changed. Check assignments.");
            try
            {
                var win = new Projector(output!, DeviceChange);
                projector = win;
                win.Closed += (_, _) => { if (projector == win) { projector = null; Topmost = false; Project.Content = "Project"; } };
                if (!win.Lock.InPlace || !Layout.Read().Safe(desk, output)) throw new IOException("Output position failed validation.");
                win.Show();
                if (!win.Lock.InPlace || !Layout.Read().Safe(desk, output)) throw new IOException("Output moved. Projection blocked.");
                Topmost = true; Activate(); Focus();
                Project.Content = "Stop output"; Project.Foreground = BrushOf("Red"); Status("Projection active • Esc stops output");
            }
            catch { StopProjection(); throw; }
        });
    }
    void Setup(object s, RoutedEventArgs e) => Dialog(Configure);
    void Configure()
    {
        var d = new DeviceSheet(this, local, desk, audio);
        if (d.ShowDialog() != true) return;
        var layout = Layout.Read();
        if (layout.Find(d.Console.Id) != d.Console || d.Project != null && !layout.Safe(d.Console, d.Project)) throw new InvalidOperationException("Screen layout changed. Reopen settings.");
        if (desk != d.Console || projector != null && d.Project != projector.Monitor) StopProjection();
        desk = d.Console; pin.Move(desk.Work); local.Operator = desk.Id; local.Output = d.Project?.Id ?? "";
        local.AnalyzeMixer = d.Mixer; local.Playback = d.Playback; local.Capture = d.Capture; local.Save();
        if (!d.Mixer || d.Listen.IsChecked != true) audio.Disconnect();
        else if (!audio.Capturing || audio.CaptureId != d.Capture) audio.Listen(d.Capture);
        Status("Settings saved on this PC");
    }
    void ConnectMidi(string device)
    {
        inputs.Connect(device, Dispatcher, key =>
        {
            if (mapper != null) { mapper.Receive(key); return; }
            Trigger(key);
        });
        local.Midi = device; if (!smoke) local.Save();
    }
    void MapInputs(object s, RoutedEventArgs e) => Dialog(() =>
    {
        try
        {
            mapper = new Mapper(this, show, inputs.Connected ? local.Midi : "", ConnectMidi, Dirty);
            mapper.ShowDialog();
        }
        finally { mapper = null; }
    });
    void Keys(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && heldResult != null) { e.Handled = true; CancelResult(); return; }
        if (e.Key == Key.Escape && pressed != null) { e.Handled = true; CancelPointer(); return; }
        if (e.Key == Key.Escape) { e.Handled = true; if (projector != null) StopProjection(); return; }
        if (library)
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && !importing && !e.IsRepeat) { e.Handled = true; Save(this, e); }
            return;
        }
        if (editing || busy || initializing || pressed != null || fileHover || Keyboard.FocusedElement is TextBox or ComboBox) return;
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (!e.IsRepeat) Save(this, e); return; }
        var name = Inputs.KeyName(e.Key, false, Keyboard.Modifiers);
        if (name == null) return;
        if (show.Bindings.Any(m => m.Input == name) || e.Key == Key.Space)
        {
            e.Handled = true;
            if (!e.IsRepeat) Trigger(name);
        }
    }
    void Trigger(string name)
    {
        var m = Inputs.Route(show, name, library || editing || busy || pressed != null || fileHover || (!smoke && !IsActive) || !IsEnabled || closed || Keyboard.FocusedElement is TextBox or ComboBox);
        if (m == null) return;
        Try(() =>
        {
            switch (m.Action)
            {
                case Command.Blackout: transport.ToggleBlack(Now); break;
                case Command.PlayPause: ToggleSound(); break;
                case Command.StartBacking:
                    var song = show.BackingSong(m.Target);
                    if (song?.Track == null) { Status("No backing assigned to this song"); break; }
                    audio.Start(show.PathOf(song.Track), local.Playback);
                    Status("Backing started • " + song.Name);
                    break;
                case Command.Stop: audio.Stop(); break;
                case Command.ToggleReactive: Reactive.IsChecked = !show.Reactive; React(this, new()); break;
                default: Cue(show.Resolve(m, transport.Live?.Clip)); break;
            }
        });
    }
    void Cue(Clip? c)
    {
        if (busy) return;
        transport.Request(c, Now);
    }
    void Advance(object s, RoutedEventArgs e) => Cue(show.Next(transport.Live?.Clip));
    void Blackout(object s, RoutedEventArgs e) => transport.ToggleBlack(Now);
    void SelectFade(object sender, RoutedEventArgs e)
    {
        bool dip = sender == ThroughBlack;
        if (show.Dip == dip) return;
        show.Dip = dip; Dirty(); Numbers();
    }
    void React(object s, RoutedEventArgs e) { show.Reactive = Reactive.IsChecked == true; Dirty(); }
    void ToggleSound() => audio.Toggle(selected?.Track == null ? null : show.PathOf(selected.Track), local.Playback);
    void PlayAudio(object s, RoutedEventArgs e) => Try(ToggleSound);
    void StopAudio(object s, RoutedEventArgs e) => audio.Stop();
    void Adjust(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (initializing) return;
        if (s == Gain) { audio.Gain = (float)(local.Volume = Gain.Value); }
        else
        {
            show.Seconds = Duration.Value; show.Glow = Glow.Value; show.Light = Light.Value;
            show.Lines = Lines.Value; show.Sensitivity = Sensitivity.Value; Dirty();
        }
        Numbers();
    }
    void Numbers()
    {
        SecondsText.Text = $"{show.Seconds:0.0} s"; GlowPct.Text = $"{show.Glow * 100:0}%";
        LightPct.Text = $"{show.Light * 100:0}%"; LinesPct.Text = $"{show.Lines * 100:0}%";
        SensePct.Text = $"{show.Sensitivity:0.0}×"; VolPct.Text = $"{Gain.Value * 100:0}%";
        Crossfade.Background = BrushOf(show.Dip ? "Line" : "Mint");
        Crossfade.Foreground = BrushOf(show.Dip ? "Muted" : "Ink");
        ThroughBlack.Background = BrushOf(show.Dip ? "Mint" : "Line");
        ThroughBlack.Foreground = BrushOf(show.Dip ? "Ink" : "Muted");
    }
    void Tick(object? s, EventArgs e)
    {
        try
        {
            double now = Now;
            if (!smoke && now - lastCheck > .5) { lastCheck = now; VerifyDisplays(false); }
            if (audio.Error is string err) { audio.Error = null; Status("Audio • " + err); if (audio.Capturing) audio.Disconnect(); }
            double dt = now - lastTick; lastTick = now;
            pulse = pulse.Follow(audio.Levels(local.AnalyzeMixer), show.Sensitivity, show.Effects.ReleaseMs, dt);
            transport.Step(now); AutoScroll(now);
            if (projector != null)
            {
                if (!projector.Lock.InPlace || !pin.InPlace) StopProjection();
                else transport.Draw(projector.Screen, pulse);
            }
            if (library) LibraryTick(now);
            else
            {
                transport.Draw(ProgramView, pulse);
                NextView.Render(mixer, transport.Standby?.Image, null, 1, 0, null, default, 1);
            }
            if (lastLive != transport.Live?.Clip || lastStandby != transport.Standby?.Clip)
            {
                lastLive = transport.Live?.Clip; lastStandby = transport.Standby?.Clip;
                Markers();
            }
            if (now - lastLabels > .08) { lastLabels = now; Labels(); }
        }
        catch (Exception ex)
        {
            StopProjection(); timer.Stop(); Status("Video stopped • restart StageCue • " + ex.Message);
            if (smoke) throw;
        }
    }
    void Labels()
    {
        Scene? live = transport.Live, next = transport.Standby;
        LiveLabel.Text = transport.Black ? "●  BLACK" : "●  LIVE";
        LiveLabel.Foreground = BrushOf(transport.Black ? "Red" : "Mint");
        LiveName.Text = live?.Clip.Name ?? "No cue on air"; NextName.Text = next?.Clip.Name ?? "End of set";
        LiveTime.Text = live == null ? "" : $"{live.Position:0.0}s    {(live.Clip.Loop ? "↻  LOOP" : "ONCE")}";
        LiveSong.Text = show.Owner(live?.Clip)?.Name ?? "Click a clip or press Next";
        NextSong.Text = show.Owner(next?.Clip)?.Name ?? "";
        ReadyText.Text = next == null ? "" : next.Error != null ? "UNAVAILABLE" : transport.Mixing ? $"MIX   {transport.Blend:P0}" : next.Ready ? "●   READY" : "LOADING";
        ReadyText.ToolTip = next?.Error; ReadyText.Foreground = BrushOf(next?.Error != null ? "Red" : "Gold");
        Go.IsEnabled = !busy && !transport.Mixing && show.Next(live?.Clip) != null;
        Dark.Content = transport.Black ? "Restore visuals" : "Blackout";
        Dark.Background = transport.Black ? BrushOf("Red") : new SolidColorBrush(Color.FromRgb(60, 41, 52));
        Dark.Foreground = BrushOf(transport.Black ? "Ink" : "Red");
        Meter.Width = 208 * pulse.Full;
        if (next?.Clip != null) foreach (var tile in tiles.Values) if (tile.Clip == next.Clip) SetMarker(tile);
        AudioSource.Text = local.AnalyzeMixer ? audio.Capturing ? "●   MIXER   /   ANALYSIS ONLY" : "MIXER OFF   /   Enable in settings" : "BACKING TRACK   /   FFT";
        Play.Content = audio.State switch { PlaybackState.Playing => "Ⅱ   Pause", PlaybackState.Paused => "▶   Resume", _ => "▶   Play" };
        TrackTime.Text = audio.State == PlaybackState.Stopped ? selected?.Name ?? "" : audio.Time;
        string? path = audio.State == PlaybackState.Stopped ? selected?.Track : audio.PlayingFile;
        TrackTitle.Text = path == null ? "No track for selected song" : Path.GetFileName(path);
        TrackTitle.ToolTip = path;
        InputStatus.Text = library ? "PRIVATE PREVIEW    /    MUTED" : (inputs.Connected ? "MIDI ON    •    " : "") + string.Join("     ", show.Bindings.Where(m => m.Input.StartsWith("Key ") && m.Action is Command.Next or Command.Blackout).Take(2).Select(m => m.Input[4..] + "  " + m.Action));
        DisplayStatus.Text = projector == null ? "▣   CONSOLE LOCKED    /    REHEARSAL" : "▣   CONSOLE LOCKED    /    PROJECTING";
    }
}
