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
            CheckMenus(path, Check);
            var firstLive = transport.Live;
            MidnightButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(midnight != null && !dirty && MidnightButton.IsVisible, "one click arms the independent midnight overlay");
            Snapshot(Path.ChangeExtension(path, "midnight.png"));
            midnight!.Update(midnight.Target.AddSeconds(-.25));
            Snapshot(Path.ChangeExtension(path, "last-second.png"));
            midnight.Update(midnight.Target.AddSeconds(.73));
            Snapshot(Path.ChangeExtension(path, "party.png"));
            await Until(() => (string)MidnightButton.Content == "End party");
            MidnightButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(midnight == null && firstLive == transport.Live && !dirty && audio.PlayingFile == null,
                "end party removes graphics without changing the running deck, show or audio");
            await CheckDrawPad(path, Until, Check);
            var layers = new ReactionEditor(this, show, mixer, transport.Live.Clip, transport.Live.Clip,
                () => default, "Backing track", transport, layers: true)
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
            Check(LastBrush is { Brush.Tool: PaintTool.Stars, Brush.Rgb: 0xFFDC45, Mode: BrushMode.Keep },
                "the scene editor remembers the brush independently of applying scene changes");
            LastBrush = null; // Exercise first-use defaults in the independent editor tests below.
            Check(transport.Live.Clip.Layers.Count == 0 && transport.Live.Current, "private edits leave live cue unchanged");
            var sceneClip = transport.Standby!.Clip;
            var effects = new ReactionEditor(this, show, mixer, sceneClip, transport.Live.Clip, () => default, "Backing track", transport)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = desk.Work.X, Top = desk.Work.Y, ShowActivated = false
            };
            try
            {
                effects.Show();
                await effects.CheckPreview(Until, Check, (surface, frame) =>
                    Snapshot(Path.ChangeExtension(path, "effects.png"), effects, surface, frame), sceneClip);
            }
            finally { effects.Close(); }
            Check(sceneClip.Mix == null && !dirty && show.Effects == new AudioEffects() && audio.PlayingFile == null && !audio.Capturing,
                "closing a private edit leaves scene, show and devices unchanged");
            await CheckPaintEditor(path, Until, Check);
            var originalLive = transport.Live;
            var originalNext = transport.Standby;
            ApplyMix(sceneClip, effects);
            await Until(() => NextFx.Text == "SCENE FX" && tiles.Values.All(t => t.Still.Source != null));
            Check(dirty && transport.Live == originalLive && transport.Standby == originalNext &&
                transport.NextFrame.Mix == effects.PreviewMix && transport.ProgramFrame.Mix == show.Defaults &&
                Math.Abs(audio.Gain - Gain.Value) < .001, "applying to Next updates only its preview and keeps live gain and playback");
            var song = show.Songs[0];
            ClipSpeed.Value = .75;
            await Until(() => transport.ProgramFrame.Mix.Speed == .75);
            Check(transport.NextFrame.Mix.Speed == .5 && transport.Live == originalLive && transport.Standby == originalNext,
                "console speed updates live without replacing decoders or overriding a custom scene");
            ClipSpeed.Value = 1;
            var songEditor = new ReactionEditor(this, show, mixer, song, originalLive.Clip, () => default, "Backing track");
            songEditor.SetLevel("Scanlines", .2);
            songEditor.SetLevel("Clip speed", 1.25);
            ApplyMix(song, songEditor); songEditor.Close();
            await Until(() => LiveFx.Text == "SONG FX" && transport.NextFrame.Mix.Lines == .2);
            Check(transport.ProgramFrame.Mix.Speed == 1.25 && transport.NextFrame.Mix.Speed == .5 &&
                transport.ProgramFrame.Mix.Lines == .2 && transport.NextFrame.Mix.Light == 1.25 &&
                show.Lines == 0 && originalLive.Clip.Mix == null, "song edits reach live and next without overwriting scene edits or show defaults");
            var general = new ReactionEditor(this, show, mixer, null, originalLive.Clip, () => default, "Backing track");
            general.SetLevel("Input gain", 2);
            ApplyMix(null, general); general.Close();
            await Until(() => transport.ProgramFrame.Mix.Sensitivity == 2);
            Check(Sensitivity.Value == 2 && transport.NextFrame.Mix.Sensitivity == 2.5, "Show FX updates console defaults and preserves scene input gain");
            Sensitivity.Value = 1.5;
            var testBox = new System.Drawing.Rectangle(desk.Work.Left - 2400, 0, 1280, 720);
            Check(Layout.Read().Screens.All(s => !s.Area.IntersectsWith(testBox)), "test rectangle fully outside desktop");
            var dummy = new Projector(new("fake", "offscreen", testBox, testBox, false), _ => { }) { Topmost = false };
            try
            {
                Check(dummy.Lock.InPlace, "borderless output positioned before showing");
                dummy.Show();
                await Task.Delay(120);
                Check(dummy.Lock.InPlace && !dummy.ShowActivated && dummy.Screen.HidePointer && dummy.Screen.PointerHandle == 0 &&
                    ProgramView.PointerHandle != 0 && NextView.PointerHandle != 0, "only the projector has a hidden pointer");
                transport.Draw(dummy.Screen);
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
            LiveDraw.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PadInput(PaintAction.Start, 200, 180, 800, 450);
            Check(padLive == transport.Live && padDraft!.Painting, "drawing on program before a keyboard take");
            var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), Environment.TickCount, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            RaiseEvent(keyEvent); Check(keyEvent.Handled, "WPF Space event consumed");
            Check(padClip == null && transport.Live.Draft == null && !DrawPad.IsVisible, "a new cue disarms the pad before the transition");
            await Until(() => transport.Mixing && transport.B >= .45);
            Check(transport.A > 0 && transport.B > 0, "Space routes to crossfade");
            Check(Math.Abs(audio.Gain - Gain.Value * (1 - .4 * transport.Blend)) < .001, "backing follows the crossfade under the local master");
            Snapshot(Path.ChangeExtension(path, "crossfade.png"));
            await Until(() => !transport.Mixing && transport.Standby?.Ready == true);
            Duration.Value = .4;
            Check(transport.Live.Clip == show.Cues.ElementAt(1), "second clip live");
            Check(Math.Abs(audio.Gain - Gain.Value * .6) < .001 && transport.Live.Mix.Sensitivity == 2.5 &&
                transport.Live.Mix.Effects == effects.PreviewMix.Effects, "scene levels and reaction follow a keyboard take");
            var revert = new ReactionEditor(this, show, mixer, sceneClip, sceneClip, () => default, "Backing track");
            revert.ResetMix();
            ApplyMix(sceneClip, revert); revert.Close();
            await Until(() => transport.Live.Mix == show.SongDefaults(song) && LiveFx.Text == "SONG FX");
            Check(sceneClip.Mix == null && transport.Live == originalNext && Math.Abs(audio.Gain - Gain.Value) < .001,
                "use song defaults clears every live override and preserves playback");
            song.Mix = null; RenderList();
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
    WriteableBitmap Snapshot(string output, Window? editor = null, Surface? preview = null, SceneFrame picture = default)
    {
        Window window = editor ?? this;
        window.UpdateLayout();
        var content = (FrameworkElement)window.Content;
        int w = (int)content.ActualWidth, h = (int)content.ActualHeight;
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(window);
        var write = new WriteableBitmap(bmp);
        void Add(Surface surface, SceneFrame frame, bool program = false)
        {
            var rc = surface.TransformToAncestor(window).TransformBounds(new Rect(surface.RenderSize));
            int rw = (int)rc.Width, rh = (int)rc.Height;
            using var rt = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.RenderTarget));
            using var view = mixer.Device.CreateRenderTargetView(rt);
            using var dest = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            if (program) mixer.Draw(view, rw, rh, frame, transport.NextFrame, transport.A, transport.B, transport.Master, midnight);
            else mixer.Draw(view, rw, rh, frame);
            mixer.Context.CopyResource(dest, rt);
            var map = mixer.Context.Map(dest, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            write.WritePixels(new Int32Rect((int)rc.Left, (int)rc.Top, rw, rh), map.DataPointer, (int)map.RowPitch * rh, (int)map.RowPitch);
            mixer.Context.Unmap(dest, 0);
        }
        if (preview != null) Add(preview, picture);
        else if (library) Add(SilentSurface, new(silent?.Image, SceneMix.Neutral));
        else
        {
            Add(ProgramView, transport.ProgramFrame, true);
            if (padClip != null) Add(PadSurface, PadFrame);
            else Add(NextView, transport.NextFrame);
        }
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(write));
        using var stream = File.Create(output); enc.Save(stream);
        return write;
    }

    void CheckMenus(string path, Action<bool, string> check)
    {
        // Arrange the real popup contents offscreen without moving focus away from the operator.
        foreach (var (menu, count) in new[] { (FileMenu, 7), (SetupMenu, 2) })
        {
            var popup = (System.Windows.Controls.Primitives.Popup)menu.Template.FindName("PART_Popup", menu);
            var panel = popup.Child;
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            panel.UpdateLayout();
            var actions = menu.Items.OfType<MenuItem>().ToArray();
            check(menu.IsVisible && menu.ActualWidth < 120 && actions.Length == count &&
                actions.All(item => item.Icon != null && item.ActualHeight >= 32 && item.ActualWidth >= 180),
                $"{menu.Header} menu has {count} labeled actions with icons");
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(panel.RenderSize.Width), (int)Math.Ceiling(panel.RenderSize.Height), 96, 96, PixelFormats.Pbgra32);
            bmp.Render(panel);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(Path.ChangeExtension(path, $"{menu.Header}.png"));
            encoder.Save(stream);
        }
    }

    async Task CheckDrawPad(string path, Func<Func<bool>, Task> until, Action<bool, string> check)
    {
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Drag(PaintAction action, int x, int y) => PadSurface.PaintInput!(action, x, y, 800, 450);
        var live = transport.Live!; var standby = transport.Standby!;
        Click(LiveDraw);
        await until(() => PadSurface.Frames > 1);
        check(PadSurface.HasBrushCursor && PadSurface.PointerHandle != 0 && PadSurface.PointerHandle != ProgramView.PointerHandle,
            "the operator pad has a native high-contrast drawing cursor");
        check(!NextView.IsVisible && !Go.IsVisible && DrawPad.IsVisible && PadOptions.IsVisible && PadFrame.Image == null
            && live.Draft == padDraft && PadTrail && PadTool == PaintTool.Ink, "Draw on LIVE opens a blank video-free pad with fading ink");
        check(DrawPad.TranslatePoint(new Point(0, DrawPad.ActualHeight), Workspace).Y <=
            PadOptions.TranslatePoint(new Point(0, 0), Workspace).Y && padDensity.IsVisible && padSpeed.IsVisible &&
            padSpeed.TranslatePoint(new Point(0, padSpeed.ActualHeight), PadOptions).Y <= PadOptions.ActualHeight,
            "all six brush settings fit between the drawing pad and audio controls");
        check(PadHex.IsVisible && padOpacity.IsVisible && PadBlack.TranslatePoint(new Point(0, PadBlack.ActualHeight), DrawPad).Y <= DrawPad.ActualHeight,
            "hex entry and opacity leave room for the live controls");
        for (int i = 0; i < 70; i++)
        {
            Drag(i == 0 ? PaintAction.Start : PaintAction.Move, 60 + i * 10, 225 + (int)(108 * Math.Sin(i * .108)));
            if (i % 4 == 0) await Task.Delay(20);
        }
        await until(() => live.Frame.Drawing != null);
        check(PadFrame.Image == live.Frame.Drawing && PadFrame.Image != live.Frame.Image && PadFrame.Stack == null &&
            transport.Standby == standby && standby.Draft == null && !dirty, "the pad uses only live ink, leaving both decoders and the show unchanged");
        Snapshot(Path.ChangeExtension(path, "pad.png"));
        Drag(PaintAction.End, 754, 310);
        PadHex.Picked!(0);
        check(PadStroke([]) is { Rgb: 0, Rainbow: false }, "solid black is distinct from the rainbow swatch");
        PadHex.Picked!(0x123ABC);
        padOpacity.Value = .42; PadFade.Value = 3.3; padSize.Value = 2.5;
        Click(PadDone);
        int before = NextView.Frames;
        await until(() => NextView.Frames > before && live.Frame.Drawing == null);
        check(NextView.IsVisible && Go.IsVisible && !DrawPad.IsVisible && live.Draft == null && live.Clip.Drawing == null,
            "Done removes the temporary trail and restores Next and the cue controls");
        Click(QuickDraw);
        check(PadStroke([]) is { Rgb: 0x123ABC, Opacity: .42f, Size: 2.5f, Rainbow: false } && PadFade.Value == 3.3,
            "reopening Draw restores custom hex, opacity, brush size and fade");
        ResetPad(this, new()); Click((Button)PadColors.Children[8]);
        PadMode.SelectedIndex = 1;
        Drag(PaintAction.Start, 200, 225);
        check(padLive == live && padDraft!.Visible.Single().Points[0] == new PaintPoint(.25f, .5f), "toolbar Draw maps pad positions to the live picture");
        Drag(PaintAction.Leave, 0, 0);
        check(padDraft!.Visible.Count == 0, "Follow lifts on leaving the pad");
        PadMode.SelectedIndex = 2;
        PadBrush.SelectedItem = PaintTool.Neon;
        Drag(PaintAction.Start, 140, 120);
        await until(() => live.Frame.Drawing != null);
        Drag(PaintAction.Move, 400, 300);
        Drag(PaintAction.End, 660, 120);
        before = PadSurface.Frames;
        await until(() => PadSurface.Frames > before && !padDensity.IsVisible && padSize.IsVisible && padNeonNote.IsVisible);
        check(PadKeep && !PadTake.IsVisible && PadFrame.Image == transport.ProgramFrame.Drawing &&
            live.Clip.Drawing?.Single().Points.Count == 3 && !padCloseness.IsVisible,
            "live Neon Keep draws on the program texture, with width and no particle sliders");
        var neon = Snapshot(Path.ChangeExtension(path, "neon.png"));
        bool HasInk(Surface surface)
        {
            var rc = surface.TransformToAncestor(this).TransformBounds(new Rect(surface.RenderSize));
            int x = (int)(rc.Left + rc.Width / 2), y = (int)(rc.Top + rc.Height * 2 / 3);
            int[] pixels = new int[121];
            neon.CopyPixels(new Int32Rect(x - 5, y - 5, 11, 11), pixels, 44, 0);
            return pixels.Count(p => (p & 255) > 205 && (p >> 8 & 255) > 205 && (p >> 16 & 255) > 205) > 2;
        }
        check(HasInk(PadSurface) && HasInk(ProgramView), "the end of the kept Neon stroke is visible in both rendered pictures");
        Click(PadDone);
        before = NextView.Frames;
        await until(() => NextView.Frames > before);
        check(live.Frame.Drawing != null && live.Clip.Drawing?.Single().Tool == PaintTool.Neon && live.Draft == null,
            "closing Draw keeps the live Neon layer on air after release");
        Click(LiveDraw); Click(PadClear);
        await until(() => live.Frame.Drawing == null);
        Click(tiles[1].Draw);
        await until(() => privateInk != null && PadSurface.IsVisible);
        check(padClip == standby.Clip && live.Draft == null && PadKeep && PadTake.IsVisible && transport.Live == live && transport.Standby == standby,
            "scene Draw targets a private scene without taking it live or changing standby");
        PadBrush.SelectedItem = PaintTool.Neon;
        Drag(PaintAction.Start, 150, 200); Drag(PaintAction.End, 580, 280);
        check(standby.Clip.Drawing?.Single().Points.Count == 2 && dirty && live.Clip.Drawing == null &&
            PadFrame.Image == privateInk && PadFrame.Image != standby.Image, "Keep stores a stroke only on the named scene");
        Click(PadUndo); check(standby.Clip.Drawing == null, "pad undo restores the scene");
        Click(PadRedo); check(standby.Clip.Drawing?.Count == 1, "pad redo restores the stroke");
        Click(PadClear); check(standby.Clip.Drawing == null, "clear removes the selected drawing");
        Click(tiles[0].Draw);
        check(live.Draft == padDraft && padLive == live && privateInk == null && PadKeep && PadTool == PaintTool.Neon,
            "switching back keeps the brush mode without carrying private marks");
        PadMode.SelectedIndex = 0;
        PadBrush.SelectedItem = PaintTool.Ink;
        check(padDensity.IsVisible && padCloseness.IsVisible && !padNeonNote.IsVisible, "Ink brings back particle settings after Neon");
        PadHex.Picked!(0x123ABC); padOpacity.Value = .42; PadFade.Value = 3.3;
        Click(tiles[0].Draw);
        dirty = false; TitleBar();
        await until(() => live.Draft == null && live.Frame.Drawing == null && standby.Frame.Drawing == null);
    }
}

public sealed partial class ReactionEditor
{
    DockPanel Level(string title) => levelsPanel.Children.OfType<DockPanel>()
        .Single(row => row.Children.OfType<TextBlock>().First().Text == title);
    internal void SetLevel(string title, double value) => Level(title).Children.OfType<Slider>().Single().Value = value;
    internal void ResetMix() => reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    internal async Task CheckPreview(Func<Func<bool>, Task> until, Action<bool, string> check, Action<Surface, SceneFrame> snapshot, Clip expected)
    {
        var preset = effectPanel.Children.OfType<StackPanel>().Last()
            .Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>()).Single(b => b.Content as string == "Bass pulse");
        preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var hue = (DockPanel)rows.Children[5];
        hue.Children.OfType<ComboBox>().Single().SelectedItem = AudioBand.Highs;
        hue.Children.OfType<Slider>().Single().Value = .6;
        SetLevel("Input gain", 2.5); SetLevel("Backing level", .6); SetLevel("Brightness", 1.25);
        SetLevel("Clip speed", 1.5);
        Level("Clip speed").Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(Overrides?.Speed == null && PreviewMix.Speed == parent.Speed && PreviewMix.Light == 1.25,
            "resetting speed restores inheritance and leaves picture settings intact");
        SetLevel("Clip speed", .5);
        SetLevel("Glow", .7);
        Level("Glow").Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(Overrides is { Glow: null, Light: 1.25, Sensitivity: 2.5, BackingLevel: .6 } && PreviewMix.Glow == parent.Glow,
            "row reset restores only the inherited control");
        simulate.IsChecked = true;
        await until(() => preview.Frames > 2 && scene?.Ready == true && pulse.Bass > .3f);
        check(scene!.Clip.Id == expected.Id && scene.Mix.Speed == .5, "private preview uses the chosen scene and its speed");
        check(PreviewMix.Effects.Zoom.Amount > 0 && PreviewMix.Effects.Hue == new Modulation(AudioBand.Highs, .6f), "preset, frequency selector, strength and private beat render");
        snapshot(preview, scene.Frame with { Mix = PreviewMix, Pulse = pulse });
    }
    internal async Task CheckEditing(Func<Func<bool>, Task> until, Action<bool, string> check, Action<Surface, SceneFrame> snapshot)
    {
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Control(string name) => controls.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<Button>())
            .Single(b => b.Content as string == name);
        Click(add);
        var cards = layerRows.Children.OfType<Border>().Select(card => (StackPanel)card.Child).ToArray();
        cards[^1].Children.OfType<Slider>().Single().Value = 0;
        var remove = cards.SelectMany(card => card.Children.OfType<DockPanel>()).SelectMany(row => row.Children.OfType<Button>()).Single();
        Click(remove);
        check(Layers.Count == 0 && Order == LayerLayout.Default(0), "Remove is available on each media row and restores a hidden base");
        Click(add);
        var first = Layers.Single();
        sources.SelectedIndex = 1; Click(add);
        var simple = layerRows.Children.OfType<Border>().Select(card => ((StackPanel)card.Child).Children.OfType<Slider>().Single()).ToArray();
        simple[^1].Value = .68; simple[^2].Value = .42; simple[^3].Value = .8;
        check(!advanced && controls.Visibility == Visibility.Collapsed && simple.Length == 5 && first.Opacity == .42f &&
            Layers[1].Opacity == .8f && Order.BaseOpacity == .68f, "Layers opens directly on one independent fader per row");
        Click(moreLayers);
        Click(Control("Move down"));
        check(Layers[1] == first && selected == 0, "move overlay behind another video");
        Click(Control("Remove"));
        check(Layers.Single() == first, "remove selected layer");
        sources.SelectedIndex = 2; Click(add);
        await until(() => applyEdits.IsEnabled && layerView.Frames > 0);
        var sliders = controls.Children.OfType<DockPanel>().SelectMany(p => p.Children.OfType<Slider>()).ToArray();
        Slider Level(int position) => layerRows.Children.OfType<DockPanel>().Reverse().ElementAt(position + 1).Children.OfType<Slider>().Single();
        Level(1).Value = .8;
        sliders[0].Value = .6; sliders[1].Value = .2;
        controls.Children.OfType<WrapPanel>().SelectMany(p => p.Children.OfType<ComboBox>()).Single().SelectedItem = BlendMode.Screen;
        await until(() => !redraw && scene!.Position > .1);
        check(Layers[1] is { Opacity: .8f, Size: .6f, X: .2f, Blend: BlendMode.Screen } && Layers[0].Opacity == .42f &&
            scene!.Frame.Order?.BaseOpacity == .68f, "visible faders independently mix the base and both overlay videos in preview");
        Click(Control("Move up"));
        check(Order.Fx == 1 && Order.Paint == 3 && selected == 2, "move a foreground clip above picture FX");
        Click(drawTab);
        await until(() => playing && canvas.Frames > 0);
        check(BrushStroke([]) is { Rgb: 0x123ABC, Opacity: .42f, Rainbow: false } && lifetime.Value == 3.3,
            "the scene editor starts with the last console brush");
        brushOpacity.Value = 1;
        Click(keepButton); ChooseTool(PaintTool.Stars); ChooseColor(6);
        for (int i = 0; i <= 75; i++)
            Paint(i == 0 ? PaintAction.Start : i == 75 ? PaintAction.End : PaintAction.Move, 100 + i * 7,
                215 - (int)(75 * Math.Sin(i * .08)), 800, 450);
        Click(layerTab);
        Click(layerRows.Children.OfType<DockPanel>().First().Children.OfType<Button>().Single());
        Click(Control("Move down"));
        check(Order.Paint == 2 && Order.Fx == 1, "the drawing can sit between two clips");
        Level(Order.Paint).Value = .9;
        await until(() => scene?.Frame.Drawing != null && playing && !redraw && applyEdits.IsEnabled);
        check(scene!.Frame.Order?.PaintOpacity == .9f && scene.Clip.Layers.Count == 2, "drawing opacity reaches the preview");
        Click(moreLayers);
        await Task.Delay(120);
        snapshot(layerView, scene.Frame);
        Click(sceneRows.Keys.Where(c => c != clip).Select(c => sceneRows[c].Button).First());
        check(Layers.Count == 0 && Order == LayerLayout.Default(0), "layer edits stay local when switching scene");
        Click(audioTab); SetLevel("Input gain", 2.5); SetLevel("Brightness", .35);
        Click(layerTab); Click(moreLayers); Click(copyFx);
        check(PreviewMix.Light == parent.Light && PreviewMix.Sensitivity == 2.5 && StackClip.ParticleAudio == null,
            "copy picture FX across scenes without copying audio controls");
        Click(sceneRows.First().Value.Button);
        await until(() => playing && scene?.Frame.Drawing != null);
        check(Order.Paint == 2 && Order.Fx == 1 && Layers.Count == 2, "returning restores private layers and drawing");
    }
}
