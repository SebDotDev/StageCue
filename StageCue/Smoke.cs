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
            var testBox = new System.Drawing.Rectangle(desk.Work.Left - 2400, 0, 1280, 720);
            Check(Layout.Read().Screens.All(s => !s.Area.IntersectsWith(testBox)), "test rectangle fully outside desktop");
            var dummy = new Projector(new("fake", "offscreen", testBox, testBox, false), _ => { }) { Topmost = false };
            try
            {
                Check(dummy.Lock.InPlace, "borderless output positioned before showing");
                dummy.Show();
                await Task.Delay(120);
                Check(dummy.Lock.InPlace && !dummy.ShowActivated && dummy.Screen.HidePointer, "offscreen fullscreen window and cursor policy");
                transport.Draw(dummy.Screen, 0);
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
            Duration.Value = .4;
            var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), Environment.TickCount, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            RaiseEvent(keyEvent); Check(keyEvent.Handled, "WPF Space event consumed");
            await Until(() => transport.Mixing && transport.B > .1);
            Check(transport.A > 0 && transport.B > 0, "Space routes to crossfade");
            await Until(() => !transport.Mixing && transport.Standby?.Ready == true);
            Check(transport.Live.Clip == show.Cues.ElementAt(1), "second clip live");
            Cue(show.Songs[0].Clips.Last()); await Until(() => transport.Live.Clip == show.Songs[0].Clips.Last() && transport.Standby?.Ready == true);
            Trigger("Key D1"); Check(!transport.Waiting && !transport.Mixing, "song end holds");
            Trigger("Key B"); await Until(() => transport.Master == 0);
            Check(transport.Black, "blackout reached zero");
            SwitchFade(this, new());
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
    void Snapshot(string output)
    {
        UpdateLayout();
        int w = (int)ActualWidth, h = (int)ActualHeight;
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(this);
        var write = new WriteableBitmap(bmp);
        void Add(Surface surface, Texture? t, Show? data)
        {
            var rc = surface.TransformToAncestor(this).TransformBounds(new Rect(surface.RenderSize));
            int rw = (int)rc.Width, rh = (int)rc.Height;
            using var rt = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.RenderTarget));
            using var view = mixer.Device.CreateRenderTargetView(rt);
            using var dest = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)rw, (uint)rh, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            mixer.Draw(view, rw, rh, t, null, 1, 0, data, 0, 1);
            mixer.Context.CopyResource(dest, rt);
            var map = mixer.Context.Map(dest, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            write.WritePixels(new Int32Rect((int)rc.Left, (int)rc.Top, rw, rh), map.DataPointer, (int)map.RowPitch * rh, (int)map.RowPitch);
            mixer.Context.Unmap(dest, 0);
        }
        if (library) Add(SilentSurface, silent?.Image, null);
        else { Add(ProgramView, transport.Live?.Image, show); Add(NextView, transport.Standby?.Image, null); }
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(write));
        using var stream = File.Create(output); enc.Save(stream);
    }
}
