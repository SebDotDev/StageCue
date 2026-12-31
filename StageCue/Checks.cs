using Vortice.DXGI;
using Vortice.Direct3D11;
using System.Windows.Media.Imaging;
namespace StageCue;

public static class Checks
{
    public static void Run(string path)
    {
        using var log = new StreamWriter(path) { AutoFlush = true };
        void Check(bool pass, string text) { if (!pass) throw new Exception("FAIL " + text); log.WriteLine("PASS " + text); }
        var show = Show.Load(Program.Demo);
        Check(show.Missing().Length == 0, "demo media");
        using (var hand = new HandModel())
            Check(hand.Detect(new byte[320 * 240 * 4], 320, 240) == null, "local CPU hand models load and ignore an empty frame");
        using var mixer = new Mixer();
        log.WriteLine("D3D11 hardware " + !mixer.Software);
        var scratch = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "stagecue-tests-" + Guid.NewGuid().ToString("N"));
        void Cleanup()
        {
            // Deck disposal cancels asynchronous readers. Let them release their last media handles.
            for (int i = 0; Directory.Exists(scratch); i++)
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) when (i < 29) { Thread.Sleep(90); }
            }
        }
        Directory.CreateDirectory(scratch);
        try
        {
            ZipChecks.Run(scratch, Check);
            PaintChecks.Gpu(mixer, Check, scratch);
            MoreChecks.Run(scratch, Check, log.WriteLine, mixer);
        }
        finally { Cleanup(); }
        var gpu = mixer.Device;
        using var tex = gpu.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 320, 180, 1, 1, BindFlags.RenderTarget));
        using var target = gpu.CreateRenderTargetView(tex);
        using var staging = gpu.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 320, 180, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        void Render(Texture? a, Texture? b, float wa, float wb, Show? settings, float light, float pulse)
        {
            var mix = settings?.Defaults ?? SceneMix.Neutral;
            var levels = new AudioLevels(pulse, pulse, pulse, pulse);
            mixer.Draw(target, 320, 180, new(a, mix, levels), new(b, mix, levels), wa, wb, light);
            mixer.Context.CopyResource(staging, tex);
        }
        using (var red = new Texture(mixer, 16, 9))
        using (var blue = new Texture(mixer, 16, 9))
        {
            var pixels = new byte[16 * 9 * 4];
            for (int i = 0; i < pixels.Length; i += 4) pixels[i + 2] = 255;
            red.Upload(pixels);
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = 0; pixels[i] = 255; }
            blue.Upload(pixels);
            foreach (double progress in new[] { 0, .25, .5, .75, 1 })
            {
                var (a, b) = Fade.Weights(progress, false);
                Render(red, blue, a, b, null, 1, 0);
                var map = mixer.Context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                byte r = Marshal.ReadByte(map.DataPointer, 2), bl = Marshal.ReadByte(map.DataPointer);
                mixer.Context.Unmap(staging, 0);
                Check(Math.Abs(Math.Pow(r / 255d, 2.2) - (1 - progress)) < .01 &&
                    Math.Abs(Math.Pow(bl / 255d, 2.2) - progress) < .01,
                    $"GPU crossfade {progress:P0} • outgoing red {r}, incoming blue {bl}");
            }
            var dim = SceneMix.Neutral with { Light = .25 };
            var react = SceneMix.Neutral with { Reactive = true, Light = .5, Effects = new() { Glow = default } };
            mixer.Draw(target, 320, 180, new(red, dim), new(blue, react, new(1, 0, 0, 0)), .5f, .5f);
            mixer.Context.CopyResource(staging, tex);
            var both = mixer.Context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            int outgoing = Marshal.ReadByte(both.DataPointer, 2), incoming = Marshal.ReadByte(both.DataPointer);
            mixer.Context.Unmap(staging, 0);
            double weight = 255 * Math.Pow(.5, 1 / 2.2);
            Check(Math.Abs(outgoing - .25 * weight) < 1 && Math.Abs(incoming - .5 * 1.85 * weight) < 1,
                "GPU mixes outgoing brightness and incoming audio reaction independently");
        }
        double Read(Texture? a, Texture? b, float wa, float wb, float light, float pulse = 0)
        {
            var ctx = mixer.Context;
            Render(a, b, wa, wb, show, light, pulse);
            var map = ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            byte[] buf = new byte[320 * 4]; long sum = 0;
            for (int row = 0; row < 180; row++)
            {
                Marshal.Copy(map.DataPointer + (int)map.RowPitch * row, buf, 0, buf.Length);
                for (int j = 0; j < buf.Length; j += 4) sum += buf[j] + buf[j + 1] + buf[j + 2];
            }
            ctx.Unmap(staging, 0); return sum / (320 * 180 * 3.0);
        }
        Directory.CreateDirectory(scratch);
        try { LayerChecks(show, scratch, mixer, t => Read(t, null, 1, 0, 1), Check); }
        finally { Cleanup(); }
        foreach (var clip in show.Cues)
        {
            using var deck = new Deck(clip, show.PathOf(clip.File));
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 5 && !deck.Ready && deck.Error == null) { Thread.Sleep(5); deck.Update(mixer, 0); }
            Check(deck.Ready, clip.Name + " decoded " + deck.Error);
            double value = Read(deck.Image, null, 1, 0, 1);
            if (clip == show.Cues.First())
            {
                int[] Pixels(AudioEffects effects, AudioLevels levels, bool enabled = true)
                {
                    var settings = new Show { Glow = 0, Effects = effects, Reactive = enabled };
                    mixer.Draw(target, 320, 180, new(deck.Image, settings.Defaults, levels));
                    mixer.Context.CopyResource(staging, tex);
                    var map = mixer.Context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                    var result = new int[320 * 180];
                    try
                    {
                        for (int y = 0; y < 180; y++) Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, result, y * 320, 320);
                    }
                    finally { mixer.Context.Unmap(staging, 0); }
                    return result;
                }
                var off = new AudioEffects { Glow = default, Brightness = default };
                var baseline = Pixels(off, default);
                var bass = new Modulation(AudioBand.Bass, .75f);
                foreach (var (name, effect) in new[] {
                    ("glow", off with { Glow = bass }), ("brightness", off with { Brightness = bass }),
                    ("zoom", off with { Zoom = bass }), ("hue", off with { Hue = bass }),
                    ("RGB split", off with { Split = bass }), ("ripple", off with { Ripple = bass }) })
                {
                    Check(!Pixels(effect, new(0, 1, 0, 0)).SequenceEqual(baseline) &&
                        Pixels(effect, new(1, 0, 1, 1)).SequenceEqual(baseline) &&
                        Pixels(effect, new(1, 1, 1, 1), false).SequenceEqual(baseline), $"GPU {name} follows assigned band and master enable");
                }
            }
            Check(value > 2 && Read(deck.Image, null, 1, 0, 0) == 0 && Read(deck.Image, null, 1, 0, 1, .8f) > value, "brightness, reactive and black • " + value);
            deck.Play(0);
            while (sw.Elapsed.TotalSeconds < 7 && deck.Loops < 1 && deck.Error == null) { deck.Update(mixer, 6.05); Thread.Sleep(2); }
            Check(deck.Loops == 1 && deck.Error == null, "seek + loop " + deck.Error);
        }
    }
    static void LayerChecks(Show show, string scratch, Mixer mixer, Func<Texture?, double> read, Action<bool, string> check)
    {
        var clips = show.Cues.Take(3).ToArray();
        var test = new Show { Manifest = Path.Combine(scratch, "show.json"), Songs = [new() { Name = "Test", Clips = [clips[0], clips[1]] }] };
        foreach (var c in clips) test.Import(show.PathOf(c.File));
        // A translucent white overlay exercises premultiplied alpha and all three shader slots.
        var png = new PngBitmapEncoder();
        var pixels = Enumerable.Repeat((byte)255, 16 * 9 * 4).ToArray();
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 128;
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(16, 9, 96, 96, PixelFormats.Bgra32, null, pixels, 64)));
        using (var file = File.Create(test.PathOf("Media/test.png"))) png.Save(file);
        clips[0].Layers = [new() { File = clips[1].File, Blend = BlendMode.Screen, Size = .4f, X = -.2f },
            new() { File = clips[2].File, Opacity = 1 }, new() { File = "Media/test.png", Opacity = 1 }];
        var moved = Show.Load(test.CopyTo(Path.Combine(scratch, "copy")));
        var cue = moved.Cues.First();
        check(moved.Missing().Length == 0 && moved.Files.Count() == 4 && cue.Layers.SequenceEqual(clips[0].Layers)
            && moved.Cues.Last().Layers.Count == 0, "overlay-only files, order and per-cue settings survive show relocation");
        clips[0].Layers = [];
        var glow = show.Glow; show.Glow = 0;
        using var tr = new Transport(mixer, moved, _ => { });
        void WaitReady()
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 6 && tr.Standby is { Ready: false, Error: null }) { tr.Step(0); Thread.Sleep(5); }
            check(tr.Standby?.Ready == true, "full layer stack prepared " + tr.Standby?.Error);
        }
        tr.Refresh(); WaitReady();
        var bright = read(tr.Standby!.Image);
        moved.Speed = .5;
        var layered = tr.Standby;
        var stack = layered.Frame.Stack!;
        tr.Step(8);
        check(layered.Position == 0 && stack.All(s => s.Source.Position == 0), "standby holds the first frame at any speed");
        layered.Play(8);
        var wait = Stopwatch.StartNew();
        while (wait.Elapsed.TotalSeconds < 5 && (layered.Position < .44 || stack.Take(2).Any(s => s.Source.Position < .44)))
        {
            tr.Step(9); Thread.Sleep(2);
        }
        check(Math.Abs(layered.Position - .5) < .07 && stack.Take(2).All(s => Math.Abs(s.Source.Position - .5) < .07)
            && stack[2].Source.Position == 0, "video layers share the scene speed and images remain still");
        moved.Speed = 1;
        cue.Layers = [cue.Layers[0], cue.Layers[2], cue.Layers[1]];
        tr.Refresh(); WaitReady();
        var opaque = read(tr.Standby!.Image);
        check(Math.Abs(bright - (128 + opaque * 127 / 255)) < 1.5, "GPU layer order, alpha and opaque video");
        var settings = cue.Layers;
        cue.Layers = [settings[0]];
        tr.Refresh(); WaitReady();
        var screen = read(tr.Standby!.Image);
        cue.Layers = [];
        tr.Refresh(); WaitReady();
        check(screen > read(tr.Standby!.Image), "scaled screen blend brightens the base");
        tr.Request(cue, 0);
        var live = tr.Live!;
        cue.Layers = settings;
        tr.Request(cue, 0);
        check(!live.Current && live == tr.Live && tr.Waiting, "editing and reloading a live cue preserves its current picture");
        moved.Cues.Last().Layers = [new() { File = "Media/gone.png" }];
        tr.Refresh(); tr.Request(moved.Cues.Last(), 0);
        check(tr.Live == live && !tr.Waiting && moved.Missing().SequenceEqual(["Media/gone.png"]), "missing overlay blocks a take");
        show.Glow = glow;
    }
}
