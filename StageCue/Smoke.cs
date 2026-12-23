using System.Windows.Media.Imaging;
using Vortice.DXGI;
using Vortice.Direct3D11;
namespace StageCue;

public partial class Desk
{
    // Tests never start device I/O or use any real screen for projection.
    public async void SmokeTest(string path)
    {
        using var log = new StreamWriter(path) { AutoFlush = true };
        void Check(bool ok, string line)
        {
            if (!ok) throw new InvalidOperationException("FAIL " + line); log.WriteLine("PASS " + line);
        }
        async Task Until(Func<bool> test)
        {
            double stop = Now + 6;
            while (!test() && Now < stop) await Task.Delay(40);
            if (!test()) throw new TimeoutException(Message.Text);
        }
        int result = 1;
        try
        {
            await Until(() => transport.Live != null && transport.Standby?.Ready == true && ProgramView.Frames >= 5);
            Check(pin.InPlace, "pinned offscreen console at " + ActualWidth + " × " + ActualHeight);
            Check(projector == null && !audio.Capturing && audio.PlayingFile == null && !inputs.Connected, "silent boot, no projection or devices");
            Check(NextView.Frames > 0, "both DXGI surfaces present");
            Check(transport.Live!.Clip == show.Cues.First(), "demo auto-take");
            var handle = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(handle, 0, desk.Work.X - 70, desk.Work.Y - 50, 600, 450, 0x14);
            Check(pin.InPlace, "reject accidental resize + move");
            await Until(() => tiles.Count == 8 && tiles.Values.All(t => t.Still.Source != null));
            await Task.Delay(250);
            Snapshot(Path.ChangeExtension(path, "png"));
            var layers = new LayerEditor(this, show, transport.Live.Clip, mixer, true)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = desk.Work.X, Top = desk.Work.Y, ShowActivated = false
            };
            try
            {
                layers.Show();
                await layers.CheckEditing(Until, Check, (surface, picture) =>
                    Snapshot(Path.ChangeExtension(path, "layers.png"), layers, surface, picture));
            }
            finally { layers.Close(); }
            Check(transport.Live.Clip.Layers.Count == 0 && transport.Live.Current, "private edits leave live cue unchanged");
            var effects = new ReactionEditor(this, show, mixer, () => transport.Live?.Image, () => default, "Backing track")
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = desk.Work.X, Top = desk.Work.Y, ShowActivated = false
            };
            try
            {
                effects.Show();
                await effects.CheckPreview(Until, Check, (surface, settings, levels) =>
                    Snapshot(Path.ChangeExtension(path, "effects.png"), effects, surface, transport.Live.Image, settings, levels));
            }
            finally { effects.Close(); }
            Check(show.Effects == new AudioEffects() && audio.PlayingFile == null && !audio.Capturing, "test beat leaves show and audio devices unchanged");
            var testBox = new System.Drawing.Rectangle(desk.Work.Left - 2400, 0, 1280, 720);
            Check(Layout.Read().Screens.All(s => !s.Area.IntersectsWith(testBox)), "test rectangle fully outside desktop");
            var dummy = new Projector(new("fake", "offscreen", testBox, testBox, false), _ => { }) { Topmost = false };
            try
            {
                Check(dummy.Lock.InPlace, "borderless output positioned before showing");
                dummy.Show();
                await Task.Delay(120);
                Check(dummy.Lock.InPlace && !dummy.ShowActivated && dummy.Screen.HidePointer, "offscreen fullscreen window and cursor policy");
                transport.Draw(dummy.Screen, default);
                Check(dummy.Screen.Frames == 1, "third swap chain renders offscreen");
                dummy.Lock.Hide();
            }
            finally { dummy.Close(); }
            var m = new Mapper(this, show, "", _ => { }, () => { });
            m.Measure(new Size(680, 660)); m.Arrange(new Rect(0, 0, 680, 660)); m.CheckLearning(Check); m.Close();
            var d = new DeviceSheet(this, local, desk, audio);
            d.Measure(new Size(640, 660)); d.Arrange(new Rect(0, 0, 640, 660)); d.Close();
            Check(!audio.Capturing, "settings and mapper construct with capture off");
            var first = transport.Live.Clip;
            Check(!transport.Mixing && first == show.Cues.First(), "learning does not take a cue");
            var bad = new Show { Manifest = show.Manifest, Songs = [new Song { Name = "Test", Clips = [new Clip { Name = "Missing", File = "Media/missing.mp4" }] }] };
            var item = bad.Cues.First();
            show.Songs[1].Clips.Add(item);
            transport.Request(item, Now);
            Check(transport.Live.Clip == first && !transport.Mixing && !transport.Waiting, "missing cue preserves active live deck");
            show.Songs[1].Clips.Remove(item);
            editing = true; Trigger("Key Space"); editing = false;
            Check(!transport.Mixing && transport.Live.Clip == first, "guarded input during editing");
            ThroughBlack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(show.Dip, "Through black selects a dip");
            Crossfade.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Crossfade.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!show.Dip, "reselecting Crossfade keeps both scenes overlapping");
            Duration.Value = 1.2;
            var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), Environment.TickCount, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            RaiseEvent(keyEvent); Check(keyEvent.Handled, "WPF Space event consumed");
            await Until(() => transport.Mixing && transport.B >= .45);
            Check(transport.A > 0 && transport.B > 0, "Space routes to crossfade");
            Snapshot(Path.ChangeExtension(path, "crossfade.png"));
            await Until(() => !transport.Mixing && transport.Standby?.Ready == true);
            Duration.Value = .4;
            Check(transport.Live.Clip == show.Cues.ElementAt(1), "second clip live");
            Cue(show.Songs[0].Clips.Last()); await Until(() => transport.Live.Clip == show.Songs[0].Clips.Last() && transport.Standby?.Ready == true);
            Trigger("Key D1"); Check(!transport.Waiting && !transport.Mixing, "song end holds");
            Trigger("Key B"); await Until(() => transport.Master == 0);
            Check(transport.Black, "blackout reached zero");
            ThroughBlack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var edge = inputs.MidiEdge(0x643c90, 1000)!;
            show.Bind(null, new(edge, Command.SongNext, show.Songs[1].Id));
            Trigger(edge); await Until(() => transport.Mixing && transport.Blend > .52);
            Check(transport.A == 0 && transport.B > 0, "MIDI song advance through black");
            await Until(() => !transport.Mixing && transport.Standby?.Ready == true);
            Check(transport.Live.Clip == show.Songs[1].Clips.First() && transport.Master == 0, "switch cues under blackout");
            Trigger("Key B"); await Until(() => transport.Master == 1);
            Trigger("Key A"); await Until(() => transport.Live.Clip == show.Cues.Last());
            Check(transport.Standby == null, "direct mapped cue and end of set");
            transport.Request(new Clip { File = "Media/Missing.mp4" }, Now);
            Check(!transport.Waiting && !transport.Mixing && transport.Live.Clip == show.Cues.Last(), "missing cue not taken");
            Go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(transport.Live.Clip == show.Cues.Last(), "global end holds");
            Check(ProgramView.Frames > 20, "console render count " + ProgramView.Frames);
            await BoardChecks(path, Check, Until);
            await LibraryChecks(path, Check, Until);
            result = 0;
        }
        catch (Exception ex) { log.WriteLine(ex); }
        finally { log.Flush(); Application.Current.Shutdown(result); }
    }
    void Snapshot(string output, Window? editor = null, Surface? preview = null, Texture? picture = null,
        Show? previewSettings = null, AudioLevels previewLevels = default)
    {
        Window window = editor ?? this;
        window.UpdateLayout();
        int w = (int)window.ActualWidth, h = (int)window.ActualHeight;
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(window);
        var write = new WriteableBitmap(bmp);
        void Add(Surface surface, Texture? t, Show? data, bool program = false)
        {
            var rc = surface.TransformToAncestor(window).TransformBounds(new Rect(surface.RenderSize));
            int rw = (int)rc.Width, rh = (int)rc.Height;
            using var rt = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.RenderTarget));
            using var view = mixer.Device.CreateRenderTargetView(rt);
            using var dest = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            if (program) mixer.Draw(view, rw, rh, t, transport.Standby?.Image, transport.A, transport.B, data, pulse, transport.Master);
            else mixer.Draw(view, rw, rh, t, null, 1, 0, data, previewLevels, 1);
            mixer.Context.CopyResource(dest, rt);
            var map = mixer.Context.Map(dest, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            write.WritePixels(new Int32Rect((int)rc.Left, (int)rc.Top, rw, rh), map.DataPointer, (int)map.RowPitch * rh, (int)map.RowPitch);
            mixer.Context.Unmap(dest, 0);
        }
        if (preview != null) Add(preview, picture, previewSettings ?? show);
        else if (library) Add(SilentSurface, silent?.Image, null);
        else { Add(ProgramView, transport.Live?.Image, show, true); Add(NextView, transport.Standby?.Image, null); }
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(write));
        using var stream = File.Create(output); enc.Save(stream);
    }
}

public sealed partial class ReactionEditor
{
    internal async Task CheckPreview(Func<Func<bool>, Task> until, Action<bool, string> check, Action<Surface, Show, AudioLevels> snapshot)
    {
        var preset = ((DockPanel)Body.Children[1]).Children.OfType<StackPanel>().Last()
            .Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>()).Single(b => b.Content as string == "Bass pulse");
        preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var hue = (DockPanel)rows.Children[3];
        hue.Children.OfType<ComboBox>().Single().SelectedItem = AudioBand.Highs;
        hue.Children.OfType<Slider>().Single().Value = .6;
        simulate.IsChecked = true;
        await until(() => preview.Frames > 2 && pulse.Bass > .3f);
        check(Effects.Zoom.Amount > 0 && Effects.Hue == new Modulation(AudioBand.Highs, .6f), "preset, frequency selector, strength and private beat render");
        snapshot(preview, draft, pulse);
    }
}

public sealed partial class LayerEditor
{
    internal async Task CheckEditing(Func<Func<bool>, Task> until, Action<bool, string> check, Action<Surface, Texture> snapshot)
    {
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Control(string name) => controls.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>())
            .Single(b => b.Content as string == name);
        Click(add);
        var first = Layers.Single();
        sources.SelectedIndex = 1; Click(add);
        Click(Control("Move down"));
        check(Layers[1] == first && selected == 0, "move overlay behind another video");
        Click(Control("Remove"));
        check(Layers.Single() == first, "remove selected layer");
        sources.SelectedIndex = 2; Click(add);
        await until(() => apply.IsEnabled && preview.Frames > 0);
        var sliders = controls.Children.OfType<DockPanel>().SelectMany(p => p.Children.OfType<Slider>()).ToArray();
        sliders[0].Value = .8; sliders[1].Value = .6; sliders[2].Value = .2;
        controls.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<ComboBox>()).Single().SelectedItem = BlendMode.Screen;
        await until(() => !redraw && scene!.Position > .1);
        check(Layers[1] is { Opacity: .8f, Size: .6f, X: .2f, Blend: BlendMode.Screen } && Layers[0].Opacity == .5f,
            "private preview plays with independent layer controls");
        snapshot(preview, scene!.Image!);
    }
}
