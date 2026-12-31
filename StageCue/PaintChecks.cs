using Vortice.Direct3D11;
using Vortice.DXGI;
namespace StageCue;

internal static class PaintChecks
{
    public static void Gpu(Mixer mixer, Action<bool, string> check, string scratch)
    {
        const int w = 320, h = 180;
        using var black = new Texture(mixer, w, h);
        black.Upload(new byte[w * h * 4]);
        using var drawing = new Texture(mixer, w, h, true);
        using var output = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget));
        using var view = mixer.Device.CreateRenderTargetView(output);
        using var stage = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1,
            BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        var plain = new SceneFrame(black, SceneMix.Neutral);
        var painted = plain with { Drawing = drawing };
        int[] Read(SceneFrame a, SceneFrame b = default, float left = 1, float right = 0, float master = 1, MidnightOverlay? midnight = null)
        {
            mixer.Draw(view, w, h, a, b, left, right, master, midnight);
            mixer.Context.CopyResource(stage, output);
            var map = mixer.Context.Map(stage, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            int[] pixels = new int[w * h];
            try
            {
                for (int y = 0; y < h; y++) Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, pixels, y * w, w);
            }
            finally { mixer.Context.Unmap(stage, 0); }
            return pixels;
        }
        check(PaintPoint.FromSurface(50, 50, 100, 100, black) == new PaintPoint(.5f, .5f) &&
            PaintPoint.FromSurface(50, 5, 100, 100, black) == null &&
            PaintPoint.FromSurface(2, 50, 500, 100, black) == null, "brush maps to the fitted picture and ignores both kinds of black bar");
        var baseline = Read(plain);
        var start = new DateTimeOffset(2026, 12, 31, 14, 59, 49, TimeSpan.FromHours(-5));
        using (var overlay = new MidnightOverlay(mixer, start))
        {
            overlay.Update(start);
            check(overlay.Seconds == 11 && overlay.Target.Year == 2027 && overlay.Target.UtcDateTime.Hour == 20,
                "next midnight in Mauritius is independent of the operator time zone");
            var countdown = Read(plain, midnight: overlay);
            check(!countdown.SequenceEqual(baseline) && countdown.SequenceEqual(Read(plain, plain, .5f, .5f, midnight: overlay))
                && countdown.SequenceEqual(Read(plain, plain, 0, 0, midnight: overlay)),
                "countdown is above both decks through fades and dips");
            overlay.Update(overlay.Target.AddMilliseconds(-1));
            check(overlay.Seconds == 1 && !countdown.SequenceEqual(Read(plain, midnight: overlay)), "last fraction displays one");
            overlay.Update(overlay.Target);
            var party = Read(plain, midnight: overlay);
            overlay.Update(overlay.Target.AddMinutes(5));
            check(overlay.Seconds == 0 && !party.SequenceEqual(Read(plain, midnight: overlay)), "animated party begins at midnight and keeps going");
            overlay.Update(start);
            check(overlay.Seconds == 0 && baseline.SequenceEqual(Read(plain, master: 0, midnight: overlay)) && baseline.SequenceEqual(Read(plain)),
                "party stays latched, obeys blackout and leaves private previews clean");
            using var tomorrow = new MidnightOverlay(mixer, overlay.Target);
            tomorrow.Update(overlay.Target);
            check(tomorrow.Seconds == 86400, "rearming at midnight targets the following day");
        }
        var fade = new TrailBuffer { Lifetime = 2 };
        var ink = new PaintStroke { Tool = PaintTool.Ink, Points = [], Rgb = 0x9BC4DB };
        fade.Feed([new(.15f, .5f)], ink, (float)w / h, 1);
        fade.Feed([new(.85f, .5f)], ink, (float)w / h, 1.12);
        fade.Lift();
        int[] InkAt(double now, float push = 0)
        {
            fade.Advance(now);
            mixer.Paint(drawing, null, null, now, push, trail: fade);
            return Read(painted);
        }
        var fresh = InkAt(1.12);
        var drift = InkAt(1.67);
        long pigment = 0, offPath = 0;
        for (int i = 0; i < fresh.Length; i++)
        {
            int green = fresh[i] >> 8 & 255;
            pigment += green;
            if (Math.Abs(i / w + .5 - h / 2) > .02 * h) offPath += green;
        }
        check(offPath > .45 * pigment && pigment > 0, "fresh ink spreads away from the pointer even on a perfectly straight drag");
        var repeat = new TrailBuffer { Lifetime = 2 };
        repeat.Feed([new(.15f, .5f)], ink, (float)w / h, 5);
        repeat.Feed([new(.85f, .5f)], ink, (float)w / h, 5.12);
        repeat.Lift();
        mixer.Paint(drawing, null, null, 5.67, trail: repeat);
        check(!drift.SequenceEqual(Read(painted)), "repeating the same drag later gives a different current");
        check(drift.SequenceEqual(InkAt(1.67)), "rendering the same instant twice preserves the flow");
        check(fade.Samples.Count > 90 && !fade.Down && !fresh.SequenceEqual(baseline) && !fresh.SequenceEqual(drift),
            "a fast drag fills the path and ink continues flowing after release");
        check(!drift.SequenceEqual(InkAt(1.67, 1)) && drift.SequenceEqual(InkAt(1.67)),
            "a transient trail responds to audio and returns to the same flow without a second simulation");
        check(!InkAt(2.6).SequenceEqual(baseline) && InkAt(3.2).SequenceEqual(baseline) && fade.Samples.Count == 0,
            "released pigment fades completely at the selected lifetime");
        fade.Feed([new(.2f, .4f), new(.7f, .6f)], ink, 1, 4);
        fade.Feed([null, new(.75f, .6f)], ink, 1, 4.04);
        fade.Feed([new(.9f, .4f), null], ink, 1, 4.08);
        check(fade.Samples.All(s => (s.To - s.From).Length() < .012), "separate fingers and tracking gaps never draw a connecting line");
        var legacy = System.Text.Json.JsonSerializer.Deserialize<PaintStroke>(
            """{"Tool":"Stars","Points":[{"X":0.5,"Y":0.5}]}""", Show.Json)!;
        check(legacy is { Density: 1, Closeness: 1, Opacity: 1 } && ParticleRenderer.ParticleCount(legacy, 1024) == 47,
            "older strokes retain their original particle count and distribution");
        check(!PaintStroke.Valid([legacy with { Opacity = -.01f }]) && !PaintStroke.Valid([legacy with { Opacity = 1.01f }]),
            "invalid stroke opacity is rejected");
        check(HexButton.TryHex(" #aBc ", out int shortRgb) && shortRgb == 0xAABBCC &&
            HexButton.TryHex("00fe42", out int rgb) && rgb == 0x00FE42 && HexButton.TryHex("#000000", out int blackRgb) && blackRgb == 0 &&
            !HexButton.TryHex("1234", out _) && !HexButton.TryHex("#QWERTY", out _) && !HexButton.TryHex("##fff", out _),
            "custom colors support short and full hex, optional # and solid black");
        var brushPath = Path.Combine(scratch, "brush.json");
        var preset = new BrushPreset(ink with { Opacity = .43f, Density = 2, Closeness = 3, Size = 2.5f, Speed = .25f, Spread = 2.45f },
            BrushMode.Follow, 3.1);
        preset.Save(brushPath);
        var loaded = BrushPreset.Read(brushPath);
        check(loaded is { Mode: BrushMode.Follow, Fade: 3.1, Brush.Points.Count: 0 } &&
            (loaded.Brush with { Points = preset.Brush.Points }) == preset.Brush, "brush settings survive a restart without strokes");
        (preset with { Fade = -1 }).Save(brushPath);
        check(BrushPreset.Read(brushPath) == null, "invalid brush preferences fall back to defaults");
        File.WriteAllText(brushPath, "{");
        check(BrushPreset.Read(brushPath) == null, "a damaged preference file never prevents opening Draw");
        var draft = new DrawingDraft([legacy]);
        draft.Replace(0, legacy with { Density = 1.5f }, false);
        draft.Replace(0, legacy with { Density = 2 }, true);
        draft.Undo();
        check(!draft.CanUndo && draft.Strokes.Single() == legacy, "a slider drag restores the saved stroke in one undo");
        check(!PaintStroke.Valid([legacy with { Density = 0 }]) && !PaintStroke.Valid([legacy with { Closeness = 3.1f }]),
            "invalid density and closeness are rejected");
        double MeanRadius(PaintStroke stroke, float push = 0)
        {
            mixer.Paint(drawing, [stroke], null, .42, push);
            var pixels = Read(painted);
            double distance = 0, weight = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                int green = pixels[i] >> 8 & 255;
                double dx = i % w + .5 - w / 2, dy = i / w + .5 - h / 2;
                distance += green * Math.Sqrt(dx * dx + dy * dy); weight += green;
            }
            return distance / weight;
        }
        foreach (var tool in Enum.GetValues<PaintTool>())
        {
            var stroke = new PaintStroke { Tool = tool, Points = [new(.5f, .5f)], Size = 2 };
            mixer.Paint(drawing, [stroke], null, .2);
            var picture = Read(painted);
            mixer.Paint(drawing, [stroke with { Opacity = .4f }], null, .2);
            var dim = Read(painted);
            mixer.Paint(drawing, [stroke with { Opacity = 0 }], null, .2);
            check(dim.Sum(p => p >> 8 & 255) < picture.Sum(p => p >> 8 & 255) &&
                !dim.SequenceEqual(baseline) && Read(painted).SequenceEqual(baseline), $"GPU {tool} honors partial and zero opacity");
            var hidden = new TrailBuffer { Lifetime = 2 };
            hidden.Feed([new(.5f, .5f)], stroke with { Opacity = 0 }, 1, 0);
            mixer.Paint(drawing, null, null, .2, trail: hidden);
            check(Read(painted).SequenceEqual(baseline), $"GPU {tool} trails respect zero opacity");
            mixer.Paint(drawing, [stroke], null, .55);
            check(!baseline.SequenceEqual(picture) && (tool == PaintTool.Neon) == Read(painted).SequenceEqual(picture),
                $"GPU {tool} draws in the correct static or animated mode");
            mixer.Paint(drawing, [stroke], null, .2, 1);
            check(tool == PaintTool.Neon ? Read(painted).SequenceEqual(picture) : MeanRadius(stroke, 1) > MeanRadius(stroke) * 1.35,
                $"GPU {tool} responds to a hit only for animated brushes");
            if (tool == PaintTool.Neon) continue;
            var dense = stroke with { Density = 3 };
            var tight = dense with { Closeness = 3 };
            check(ParticleRenderer.ParticleCount(dense, 1024) > ParticleRenderer.ParticleCount(stroke, 1024) &&
                ParticleRenderer.ParticleCount(dense, 2) == 2 &&
                ParticleRenderer.ParticleCount(dense, 1024) == ParticleRenderer.ParticleCount(tight, 1024) &&
                MeanRadius(tight) < MeanRadius(dense with { Closeness = .25f }),
                $"{tool} density respects the render budget and closeness moves particles inward at fixed count");
        }
        mixer.Paint(drawing, [new() { Tool = PaintTool.Neon, Rgb = 0xFF0000, Points = [new(.2f, .5f), new(.8f, .5f)] }], null, 1);
        int center = (h / 2) * w + w / 2;
        int red = Read(painted)[center];
        check((red >> 16 & 255) > (red & 255) && Read(plain, painted, 0, 1)[center] == red &&
            Read(plain, painted, .5f, .5f)[center] != red && Read(painted, master: 0).SequenceEqual(baseline),
            "neon joins points with the selected color, fades on either deck and obeys blackout");
        var many = Enumerable.Range(0, 20).Select(i => new PaintStroke { Tool = PaintTool.Stars, Rainbow = true,
            Points = Enumerable.Repeat(new PaintPoint(.05f * i, .5f), 40).ToList() }).ToList();
        mixer.Paint(drawing, many, null, 1);
        check(!Read(painted).SequenceEqual(baseline) && Read(plain).SequenceEqual(baseline),
            "multiple GPU batches restore the normal mixer state");
        check(PaintStroke.Valid(many) && !PaintStroke.Valid([new() { Points = [new(-.1f, .5f)] }]) &&
            !PaintStroke.Valid([new() { Points = [], Speed = 0 }]) &&
            !PaintStroke.Valid([new() { Points = Enumerable.Repeat(new PaintPoint(.5f, .5f), PaintStroke.PointLimit + 1).ToList() }]),
            "drawing validation rejects out-of-frame and oversized data");
        CheckStack(mixer, scratch, a => Read(a), b => Read(plain, b, 0, 1), check);
    }

    static void CheckStack(Mixer mixer, string scratch, Func<SceneFrame, int[]> outgoing, Func<SceneFrame, int[]> incoming,
        Action<bool, string> check)
    {
        var show = new Show { Manifest = Path.Combine(scratch, "stack.json"), Glow = 0, Light = 0, Sensitivity = 1 };
        Directory.CreateDirectory(Path.Combine(scratch, "Media"));
        const string file = "Media/blue.png";
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
            System.Windows.Media.Imaging.BitmapSource.Create(320, 180, 96, 96, PixelFormats.Bgra32, null,
                Enumerable.Repeat(unchecked((int)0xFF0000FF), 320 * 180).ToArray(), 320 * 4)));
        using (var dst = File.Create(show.PathOf(file))) png.Save(dst);
        check(Thumbnails.Decode(show.PathOf(file)).IsFrozen, "still image base decodes on the thumbnail worker");
        var first = new Clip { Name = "Photo", File = file, Layers = [new() { File = file, Opacity = 1 }],
            Drawing = [new() { Tool = PaintTool.Neon, Size = 3, Points = [new(.5f, .5f)] }] };
        var second = new Clip { Name = "Reaction", File = file, ParticleAudio = new(true, AudioBand.Bass, 1.5f, 100),
            Drawing = [new() { Tool = PaintTool.Stars, Size = 2, Points = [new(.5f, .5f)] }] };
        show.Songs = [new Song { Name = "Test", Clips = [first, second] }];
        int[] Pixels(LayerLayout order)
        {
            first.Layout = order;
            using var scene = new Scene(first, show.PathOf);
            var watch = Stopwatch.StartNew();
            scene.Follow(show.Defaults, default, 0);
            while (!scene.Ready && scene.Error == null && watch.Elapsed.TotalSeconds < 5)
            {
                scene.Update(mixer, 0); Thread.Sleep(2);
            }
            if (!scene.Ready) throw new Exception(scene.Error ?? "Image stack timeout");
            var result = outgoing(scene.Frame);
            check(result.SequenceEqual(incoming(scene.Frame)), "both sides of the mixer respect layer order");
            return result;
        }
        int center = 90 * 320 + 160;
        var top = Pixels(new(2, 1));
        var under = Pixels(new(1, 2));
        var cover = Pixels(new(0, 1));
        var bypass = Pixels(new(0, 2, FxOpacity: 0));
        check((top[center] & 0xffffff) != 0 && (top[0] & 0xffffff) == 0 && under.All(p => (p & 0xffffff) == 0),
            "moving the FX layer above the drawing affects its pixels");
        check(cover.All(p => (p & 0xffffff) == 255) && cover.SequenceEqual(bypass),
            "an opaque photo can cover the drawing or bypass a black FX layer");
        var half = Pixels(new(2, 1, .5f));
        check((half[center] >> 8 & 255) is >= 125 and <= 130, "drawing layer opacity controls the rendered alpha");
        var covered = Pixels(new(2, 0, 0, FxOpacity: 0, BaseOpacity: .4f));
        first.Layers[0].Opacity = 0;
        var faded = Pixels(new(2, 1, 0, FxOpacity: 0, BaseOpacity: .4f));
        var off = Pixels(new(2, 0, 0, FxOpacity: 0, BaseOpacity: 0));
        check((covered[0] & 255) == 255 && (faded[0] & 255) is >= 101 and <= 103 && (off[0] & 255) == 0,
            "base opacity fades the base alone and preserves a full-strength overlay");
        first.Layers[0].Opacity = 1;
        first.Layout = new(2, 0, .8f, BlendMode.Screen, .4f, .75f);
        show.Save();
        var restored = Show.Load(show.Manifest);
        check(restored.Cues.First().Layout == first.Layout && restored.Cues.Last().ParticleAudio == second.ParticleAudio &&
            restored.Cues.First().ParticleAudio == null, "scene layer layout and particle reaction survive a save and reload");
        foreach (var invalid in new LayerLayout[] { new(0, 0), new(-1, 1), new(3, 0), new(0, 1, 1.1f), new(0, 1, 1, (BlendMode)40), new(0, 1, BaseOpacity: -1) })
        {
            first.Layout = invalid;
            bool rejected = false;
            try { show.Save(); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "reject invalid layer order or blend");
        }
        foreach (var invalid in new ParticleReaction[] { new(true, (AudioBand)30), new(Push: 2.1f), new(ReturnMs: 1) })
            check(!invalid.Valid(), "reject invalid particle audio controls");
        using var transport = new Transport(mixer, restored, _ => { });
        transport.Request(restored.Cues.First(), 0);
        var timeout = Stopwatch.StartNew();
        while (transport.Standby?.Ready != true && timeout.Elapsed.TotalSeconds < 6)
        {
            transport.Step(0); Thread.Sleep(2);
        }
        var tone = new Spectrum();
        for (int i = 0; i < 1024; i++) tone.Push(MathF.Sin(2 * MathF.PI * 94 * i / 48000), 48000);
        var bass = tone.Levels;
        var next = transport.Standby!;
        var program = transport.Live!;
        var decoder = program.Frame.Stack!.Single().Source;
        var original = outgoing(program.Frame);
        program.Clip.Layout = program.Clip.Order with { BaseOpacity = .25f };
        program.Clip.Layers = [program.Clip.Layers[0] with { Opacity = .35f }];
        program.ApplyOpacity();
        transport.Step(0);
        check(program.Current && program.Frame.Stack!.Single().Source == decoder && !original.SequenceEqual(outgoing(program.Frame)),
            "applying only opacity updates the live picture without reopening the decoder");
        program.Clip.Layers = [program.Clip.Layers[0] with { Blend = BlendMode.Add }];
        program.ApplyOpacity();
        check(!program.Current && program.Frame.Stack!.Single().Layer.Blend == BlendMode.Normal,
            "other stack changes stay off air until a new take");
        var resting = incoming(next.Frame);
        transport.Step(0, new(1, 0, 1, 1), .3);
        check(next.ParticlePush == 0, "mids and highs do not move a bass-only drawing");
        transport.Step(0, bass, .2);
        check(next.ParticlePush > 1 && transport.Live!.ParticlePush == 0 && !resting.SequenceEqual(incoming(next.Frame)),
            "a measured bass hit moves the opted-in scene only, on the same frame");
        transport.Step(0, default, .15);
        check(next.ParticlePush is > 0 and < .4f, "particle return eases back after the hit");
        transport.Step(0, default, 1);
        check(next.ParticlePush == 0 && resting.SequenceEqual(incoming(next.Frame)), "silence restores the undisturbed trajectories");
        restored.Reactive = false;
        transport.Step(0, bass, .2);
        check(next.ParticlePush == 0, "master bypass prevents particle motion");
        restored.Reactive = true;
        next.Clip.Mix = new() { Reactive = false };
        transport.Step(0, bass, .2);
        check(next.ParticlePush == 0, "scene bypass prevents particle motion");
        next.Clip.Mix = new() { Sensitivity = 0 };
        transport.Step(0, bass, .2);
        check(next.ParticlePush == 0, "zero input gain prevents particle motion");
    }
}

public partial class Desk
{
    async Task CheckPaintEditor(string path, Func<Func<bool>, Task> until, Action<bool, string> check)
    {
        var live = transport.Live!; var next = transport.Standby!;
        var studio = new ReactionEditor(this, show, mixer, live.Clip, live.Clip, () => default, "Backing track", transport, true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = desk.Work.X, Top = desk.Work.Y, ShowActivated = false
        };
        try
        {
            studio.Show();
            await studio.CheckTrail(until, check, (surface, frame) =>
                Snapshot(Path.ChangeExtension(path, "trail.png"), studio, surface, frame), live);
            await studio.CheckPainting(until, check, (surface, frame) =>
                Snapshot(Path.ChangeExtension(path, "drawing.png"), studio, surface, frame), live, next);
            await studio.CheckWebcam(until, check, (surface, frame) =>
                Snapshot(Path.ChangeExtension(path, "webcam.png"), studio, surface, frame), live);
        }
        finally { studio.Close(); }
        check(live.Clip.Drawing == null && next.Clip.Drawing == null && live.Clip.ParticleAudio == null && live.Draft == null && transport.Live == live &&
            transport.Standby == next && !transport.Mixing && !dirty, "private scene navigation and cancel preserve the show and both decks");
        check(studio.CommitScenes() == 2 && live.Clip.Drawing?.Count == 3 &&
            live.Clip.Drawing[2] is { Density: 1.5f, Closeness: 2 } && next.Clip.Drawing?.Count == 1 &&
            live.Clip.ParticleAudio is { Enabled: true, Band: AudioBand.Bass, Push: 1.25f, ReturnMs: 180 } &&
            next.Clip.ParticleAudio == null && next.Clip.Mix?.Sensitivity == 2, "apply commits separate drawings and audio edits across scenes");
        await until(() => live.Frame.Drawing != null && next.Frame.Drawing != null);
        live.Clip.Drawing = next.Clip.Drawing = null; next.Clip.Mix = null; live.Clip.ParticleAudio = null;
        await until(() => live.Frame.Drawing == null && next.Frame.Drawing == null);
    }
}

public sealed partial class ReactionEditor
{
    internal async Task CheckTrail(Func<Func<bool>, Task> until, Action<bool, string> check,
        Action<Surface, SceneFrame> snapshot, Scene live)
    {
        await until(() => playing && canvas.Frames >= 2);
        var art = active!.Drawing;
        check(canvas.HasBrushCursor && canvas.PointerHandle != 0, "the editor supplies a visible brush cursor");
        check(mode == BrushMode.Trail && tool == PaintTool.Ink && lifetimeRow.IsVisible && lifetime.Value == 2.4,
            "scene drawing opens with the fading ink brush and duration control");
        for (int i = 0; i <= 60; i++)
        {
            double t = i / 60d;
            Paint(i == 0 ? PaintAction.Start : i == 60 ? PaintAction.End : PaintAction.Move,
                100 + 10 * i, 210 + (int)(90 * Math.Sin(7 * t - .9)), 800, 450);
            if (i % 3 == 0) await Task.Delay(23);
        }
        await until(() => scene?.Frame.Drawing != null);
        check(!art.Painting && !active.Changed && !art.CanUndo && live.Frame.Drawing == null && art.Trail.Samples.Count > 0,
            "private trail lingers after mouse-up without changing the show or its history");
        snapshot(canvas, scene!.Frame);
        SwitchLive();
        check(art.Trail.Samples.Count == 0, "arming Draw live discards private trails");
        lifetime.Value = .7;
        Paint(PaintAction.Start, 260, 200, 800, 450);
        await until(() => live.Frame.Drawing != null);
        Paint(PaintAction.End, 470, 260, 800, 450);
        check(live.Draft?.Trail == art.Trail && !art.Trail.Down && art.Trail.Lifetime == .7, "live trail continues after lift");
        await until(() => live.Frame.Drawing == null && scene.Frame.Drawing == null);
        check(art.Trail.Samples.Count == 0 && art.Strokes.Count == 0, "both views expire the transient trail");
        SwitchLive();
        lifetime.Value = 2.4;
        followButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint SendMessage(nint hwnd, int msg, nint w, nint l);
    internal async Task CheckPainting(Func<Func<bool>, Task> until, Action<bool, string> check,
        Action<Surface, SceneFrame> snapshot, Scene live, Scene next)
    {
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Input(PaintAction action, int x, int y) => canvas.PaintInput!(action, x, y, 800, 450);
        await until(() => playing && canvas.Frames >= 2);
        density.Value = .75; closeness.Value = 1.25;
        // Deliver a hover to our own hidden HWND without moving or capturing the real pointer.
        SendMessage(canvas.Handle, 0x200, 0, (120 << 16) | 210);
        check(scene?.Hover is { Density: .75f, Closeness: 1.25f } && active!.Drawing.Strokes.Count == 0,
            "native mouse hover previews particle settings without adding a stroke");
        SendMessage(canvas.Handle, 0x2a3, 0, 0);
        // TrackMouseEvent can also post a real leave because the test HWND is off screen.
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        check(scene?.Hover == null, "leaving the drawing surface clears the hover preview");
        var art = active!.Drawing;
        check(mode == BrushMode.Follow && !art.CanUndo && !active.Changed, "selecting Follow begins with a clean scene");
        Click(broadcast);
        Input(PaintAction.Start, 200, 225);
        check(live.Draft == art && art.Visible.Count == 1 && art.Painting, "Follow adds a single temporary mark to Draw live");
        await until(() => live.Frame.Drawing != null);
        Input(PaintAction.Move, 600, 225);
        check(live.Draft?.Visible.Single().Points.Single() == new PaintPoint(.75f, .5f) && !active.Changed &&
            !art.CanUndo && art.Strokes.Count == 0, "a live drag replaces the previous position without recording any path");
        Input(PaintAction.End, 600, 225);
        await until(() => live.Frame.Drawing == null && scene!.Frame.Drawing == null);
        Input(PaintAction.Move, 300, 200);
        check(art.Visible.Count == 0 && scene!.Hover != null && live.Hover == null, "release removes the live mark and the next hover stays private");
        Input(PaintAction.Start, 200, 100);
        Input(PaintAction.Leave, 200, 100);
        check(!art.Painting && !art.CanUndo && art.Visible.Count == 0, "leaving the canvas clears the temporary mark");
        Click(broadcast);
        Click(keepButton);
        void Arc(PaintTool kind, int color, double offset)
        {
            Click(tools[kind]); Click(swatches[color]);
            for (int i = 0; i <= 100; i++)
            {
                double t = i / 100d;
                Input(i == 0 ? PaintAction.Start : i == 100 ? PaintAction.End : PaintAction.Move,
                    96 + i * 6, (int)(224 - Math.Sin(t * 6 - .75) * 88 + offset));
            }
        }
        Arc(PaintTool.Neon, 2, 0);
        check(!density.IsEnabled && !closeness.IsEnabled, "neon disables particle controls");
        Arc(PaintTool.Stars, 3, -13); Arc(PaintTool.Sparks, 6, 17);
        Click(erase);
        Input(PaintAction.Start, 96, (int)(224 - Math.Sin(-.75) * 88));
        check(active!.Drawing.Strokes.Count == 2 && active.Drawing.Strokes.All(s => s.Tool != PaintTool.Neon),
            "eraser removes only the closest stroke");
        Click(undo); Click(tools[PaintTool.Sparks]);
        Click(clear); check(active!.Drawing.Strokes.Count == 0, "clear removes the private artwork");
        Click(undo); Click(undo); Click(redo);
        check(active.Drawing.Strokes.Count == 3 && active.Drawing.Strokes[0].Points.Count > 80 && live.Draft == null,
            "undo and redo restore paths, tools and colors privately");
        var path = active.Drawing.Strokes[2].Points;
        Click(editStroke);
        Input(PaintAction.Start, 96, (int)(224 - Math.Sin(-.75) * 88 - 13));
        check(selectedStroke == 1 && tool == PaintTool.Stars, "select an earlier stroke by its path");
        Input(PaintAction.Start, 96, (int)(224 - Math.Sin(-.75) * 88 + 17));
        brushHex.Picked!(0xDC244B); brushOpacity.Value = .37;
        check(active.Drawing.Strokes[2] is { Rgb: 0xDC244B, Opacity: .37f, Rainbow: false } &&
            active.Drawing.Strokes[1].Opacity == 1, "a custom hex color and opacity affect only the selected stroke");
        density.Value = 1.5; closeness.Value = 2;
        check(active.Drawing.Strokes[2] is { Density: 1.5f, Closeness: 2 } && active.Drawing.Strokes[2].Points == path &&
            active.Drawing.Strokes[1] is { Density: .75f, Closeness: 1.25f }, "adjust the chosen particles without redrawing or changing other strokes");
        Click(undo);
        check(active.Drawing.Strokes[2] is { Density: 1.5f, Closeness: 1.25f } && density.Value == .75,
            "undo one adjustment and restore next-stroke settings");
        Click(redo); Click(editStroke);
        check(brushHex.Rgb == 0xDC244B && (float)brushOpacity.Value == .37f, "editing an existing stroke restores its custom color and opacity");
        await until(() => scene?.Frame.Drawing != null);
        check(reactParticles.IsChecked == false && !particlePush.IsEnabled && scene!.ParticlePush == 0,
            "drawing is independent of audio by default");
        reactParticles.IsChecked = true;
        reactParticles.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        particleBand.SelectedItem = AudioBand.Highs;
        particleBand.SelectedItem = AudioBand.Bass;
        particlePush.Value = 1.25; particleReturn.Value = 180;
        particleTest.IsChecked = true;
        await until(() => scene!.ParticlePush > .5f);
        check(live.ParticlePush == 0 && live.Clip.ParticleAudio == null && scene!.Clip.ParticleAudio?.ReturnMs == 180,
            "silent test beat expands preview particles without reaching the program");
        snapshot(canvas, scene!.Frame);
        Click(broadcast);
        await until(() => live.Frame.Drawing != null);
        check(live.Draft == active.Drawing && live.Clip.Drawing == null && particleTest.IsChecked == false && live.ParticlePush == 0,
            "explicit Draw live publishes only a temporary drawing");
        density.Value = .5;
        check(live.Draft?.Strokes[2].Density == .5f && live.Clip.Drawing == null, "live adjustment stays in the temporary drawing");
        density.Value = 1.5;
        Click(sceneRows[next.Clip].Button);
        await until(() => playing && live.Frame.Drawing == null);
        check(!broadcast.IsEnabled && active.Drawing.Strokes.Count == 0 && live.Draft == null, "switching scenes disarms Draw live and restores the live picture");
        check(reactParticles.IsChecked == false && !particlePush.IsEnabled && particleTest.IsChecked == false,
            "an adjacent scene does not inherit the particle reaction or test beat");
        Click(tools[PaintTool.Confetti]); Click(swatches[^1]);
        Input(PaintAction.Start, 270, 180); Input(PaintAction.End, 270, 180);
        Click(audioTab); SetLevel("Input gain", 2); Click(drawTab);
        Click(layerTab); Click(moreLayers); sources.SelectedIndex = 0;
        Click(addDrawing);
        check(active.Drawing.Strokes.Count == 4 && StackClip.ParticleAudio == null && !broadcast.IsEnabled,
            "import the original scene’s draft strokes without opting the recipient into audio");
        Click(drawTab); Click(undo);
        check(active.Drawing.Strokes.Count == 1, "undo a drawing transfer in one step");
        Click(sceneRows[live.Clip].Button);
        check(active.Drawing.Strokes.Count == 3 && reactParticles.IsChecked == true && particlePush.Value == 1.25 &&
            particleReturn.Value == 180 && !drawingPanel.IsMouseCaptured, "returning to a scene restores its draft");
        await until(() => playing);
        Click(followButton);
        Input(PaintAction.Start, 500, 180);
        check(art.Visible.Count == 4 && art.Strokes.Count == 3, "Follow paints above existing strokes");
        Input(PaintAction.End, 500, 180);
        check(art.Visible == art.Strokes && art.Strokes.Count == 3, "lifting the brush leaves existing artwork intact");
    }
}
