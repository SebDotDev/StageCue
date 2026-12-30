using NAudio.Wave;
using Box = System.Drawing.Rectangle;
namespace StageCue;

public static class MoreChecks
{
    public static void Run(string folder, Action<bool, string> check, Action<string> log, Mixer mixer)
    {
        var layout = Layout.Read();
        log($"Display inventory • {layout.Screens.Length} logical, {layout.ActivePaths} active paths");
        log("Eligible extended pairs • " + layout.Screens.Sum(x => layout.Screens.Count(y => layout.Safe(x, y))));
        check(layout.Screens.Length > 0, "enumerate real display topology");
        MonitorInfo a = new("a", "A", new(0, 0, 1920, 1080), new(0, 0, 1920, 1040), true);
        MonitorInfo b = new("b", "B", new(-1280, -25, 1280, 720), new(-1280, -25, 1280, 720), false);
        Layout extended = new([a, b], 2);
        check(extended.Safe(a, b) && extended.Safe(b, a), "extended pair with negative coordinates");
        check(!extended.Safe(a, a) && !extended.Safe(a, null) && !new Layout([a], 1).Safe(a, b), "same, unassigned, disconnected denied");
        var mirror = b with { Area = a.Area, Work = a.Work };
        check(!new Layout([a, mirror], 2).Safe(a, mirror) && !new Layout([a, b], 3).Safe(a, b) && !new Layout([a, b], -1).Safe(a, b), "overlap, clone paths and failed topology denied");
        check(!extended.Safe(a, b with { Name = "swapped" }) && !extended.Safe(a, b with { Id = "unknown" }), "changed display identity denied");

        var show = Show.Load(Program.Demo);
        string legacyDir = Path.Combine(folder, "Legacy");
        Directory.CreateDirectory(Path.Combine(legacyDir, "Media"));
        var legacyFile = Path.Combine(legacyDir, "show.json");
        using (var stream = typeof(Show).Assembly.GetManifestResourceStream("StageCue.Legacy.json")!)
        using (var dst = File.Create(legacyFile)) stream.CopyTo(dst);
        var legacy = Show.Load(legacyFile);
        check(legacy.BackingLevel == 1 && legacy.Cues.All(c => legacy.MixFor(legacy.Owner(c), c) == legacy.Defaults),
            "legacy scenes inherit the show and keep full backing level");
        foreach (var file in legacy.Files) File.Copy(show.PathOf(file), legacy.PathOf(file));
        var oldBindings = legacy.Bindings.ToArray();
        legacy.Songs[0].Clips.Reverse(); legacy.Save();
        legacy = Show.Load(legacyFile);
        check(legacy.Cues.First().Name == "Tidal Ring" && legacy.Missing().Length == 0 && oldBindings.SequenceEqual(legacy.Bindings), "0.1 original show opens, reorders, saves and retains mappings");
        CheckTransition(legacy, mixer, check);
        var song = show.Songs.First();
        var first = song.Clips[0]; var second = song.Clips[1]; var third = show.Songs[1].Clips.First(); var last = song.Clips.Last();
        var jump = new Mapping("Key Z", Command.Cue, first.Id);
        var step = new Mapping("Key F4", Command.SongNext, song.Id);
        check(show.Next(null) == first && show.Next(last) == third && show.Next(show.Cues.Last()) == null, "global next crosses songs and holds at end");
        check(show.Resolve(step, third) == first && show.Resolve(step, first) == second && show.Resolve(step, last) == null, "song start, local advance, boundary");
        show.Bind(null, jump); show.Bind(null, step);
        check(Inputs.Route(show, Inputs.KeyName(Key.Z, false, 0), false) == jump && Inputs.Route(show, "Key Z", true) == null, "keyboard routing + edit guard");
        check(Inputs.KeyName(Key.Z, true, 0) == null && Inputs.KeyName(Key.Z, false, ModifierKeys.Control) == null && Inputs.KeyName(Key.Escape, false, 0) == null, "repeat, modifier and safety-key guards");
        bool duplicate = false;
        try { show.Bind(null, new("Key Z", Command.Next)); } catch (InvalidOperationException) { duplicate = true; }
        check(duplicate, "duplicate blocked");
        using var inputs = new Inputs();
        var note = inputs.MidiEdge(0x643c90, 0)!;
        check(note == "Ch 1  Note 60" && inputs.MidiEdge(0x643c90, 20) == null && inputs.MidiEdge(0x403c80, 25) == null &&
              inputs.MidiEdge(0x643c90, 50) == null && inputs.MidiEdge(0x003c90, 65) == null && inputs.MidiEdge(0x643c90, 200) == note, "MIDI edge, release, bounce and zero velocity");
        var cc = inputs.MidiEdge(0x7f1ab1, 400)!;
        check(cc == "Ch 2  CC 26" && inputs.MidiEdge(0x651ab1, 600) == null && inputs.MidiEdge(0x001ab1, 615) == null && inputs.MidiEdge(0x401ab1, 700) == cc, "CC threshold and rearm");
        show.Bind(jump, jump with { Input = note });
        show.Bind(null, new(cc, Command.Blackout));
        check(Inputs.Route(show, note, false)?.Target == first.Id && Inputs.Route(show, "Key Z", false) == null && Inputs.Route(show, cc, false)?.Action == Command.Blackout, "replace key with MIDI, CC blackout");
        var start = new Mapping("Ch 3  Note 65", Command.StartBacking, song.Id);
        show.Bind(null, start);
        show.Effects = new() { Zoom = new(AudioBand.Bass, .4f), Split = new(AudioBand.Highs, .35f), ReleaseMs = 450 };
        check(show.Speed == 1, "legacy shows play at normal speed");
        show.BackingLevel = .8; show.Speed = 1.25;
        song.Mix = new() { Speed = .75, Sensitivity = 3, Light = .75, Reactive = false, Zoom = new(AudioBand.Mids, .8f) };
        first.Mix = new() { Speed = 1, Sensitivity = 0, BackingLevel = 0, Reactive = true, ReleaseMs = 60, Hue = new(AudioBand.Highs, .4f) };
        first.Drawing = [new() { Tool = PaintTool.Stars, Rgb = 0x0011FF, Spread = 2, Speed = .5f, Density = .75f, Closeness = 2,
            Points = [new(.25f, .3f), new(.42f, .7f)] }];
        show.Songs.Reverse(); song.Clips.Reverse();
        string copy = show.CopyTo(Path.Combine(folder, "Rehearsal ①"));
        var moved = Show.Load(copy);
        moved.Save(); moved = Show.Load(copy);
        check(moved.Missing().Length == 0 && moved.Bindings.SequenceEqual(show.Bindings) && !File.ReadAllText(copy).Contains(show.Folder), "copy, relative paths and mapping save/load");
        check(moved.Resolve(Inputs.Route(moved, note, false)!, null)?.Id == first.Id && moved.Resolve(step, null)?.Id == last.Id, "reordered stable clip and song IDs");
        var mapped = Inputs.Route(moved, inputs.MidiEdge(0x644192, 1200), false);
        var assigned = moved.BackingSong(mapped?.Target);
        check(mapped == start && assigned?.Track == song.Track && assigned != moved.Songs[0] && moved.Resolve(start, null) == null,
            "MIDI backing start follows assigned song after reorder and reload without cueing video");
        assigned!.Track = "Media/replacement.wav";
        check(moved.BackingSong(start.Target)?.Track == assigned.Track && moved.HasTarget(start), "replacing a track preserves MIDI start");
        assigned.Track = null;
        check(!moved.HasTarget(start), "detached track invalidates MIDI start");
        assigned.Track = song.Track;
        check(moved.Effects == show.Effects, "audio effect amounts, release and bands persist");
        var cue = moved.Cues.Single(c => c.Id == first.Id);
        check(cue.Drawing?.Single() is { Tool: PaintTool.Stars, Rgb: 0x0011FF, Spread: 2, Speed: .5f, Density: .75f, Closeness: 2 } stroke &&
            stroke.Points.SequenceEqual(first.Drawing[0].Points) && moved.Cues.Count(c => c.Drawing != null) == 1,
            "scene artwork, brush settings and path stay with the cue after copy, reorder and reload");
        check(assigned.Mix == song.Mix && cue.Mix == first.Mix && moved.BackingLevel == .8,
            "song defaults and scene overrides survive reorder, copy and reload by ID");
        var mix = moved.MixFor(assigned, cue);
        check(moved.Speed == 1.25 && moved.SongDefaults(assigned).Speed == .75 && mix.Speed == 1,
            "show, song and explicit normal scene speed survive copy and reload");
        check(mix is { Sensitivity: 0, BackingLevel: 0, Reactive: true, Light: .75 } &&
            mix.Effects == moved.Effects with { Zoom = new(AudioBand.Mids, .8f), Hue = new(AudioBand.Highs, .4f), ReleaseMs = 60 },
            "explicit zero and effect rows override only the chosen song and show defaults");
        moved.Reactive = false;
        check(!moved.MixFor(assigned, cue).Reactive && cue.Mix!.Reactive == true, "master bypass preserves the scene switch");
        moved.Reactive = true;
        moved.Glow = .9; assigned.Mix = assigned.Mix! with { Light = .5 };
        check(moved.MixFor(assigned, cue) == mix with { Glow = .9, Light = .5 } &&
            moved.MixFor(assigned, assigned.Clips[0]) is { Sensitivity: 3, Reactive: false, BackingLevel: .8 } &&
            moved.MixFor(moved.Songs[0], moved.Cues.First()) == moved.Defaults, "parent edits flow through without affecting sibling overrides");
        cue.Mix = null;
        check(moved.MixFor(assigned, cue) == moved.SongDefaults(assigned), "clearing scene overrides follows the song again");
        foreach (var invalidMix in new MixOverrides[] { new() { Speed = .24 }, new() { Speed = 2.01 },
            new() { BackingLevel = 1.01 }, new() { Sensitivity = -1 },
            new() { Lines = 2 }, new() { ReleaseMs = 20 }, new() { Hue = new((AudioBand)99, .5f) } })
        {
            cue.Mix = invalidMix;
            bool rejected = false;
            try { moved.Save(); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "reject out-of-range scene mix setting");
        }
        cue.Mix = null;
        foreach (var (band, hz) in new[] { (AudioBand.Bass, 94), (AudioBand.Mids, 937), (AudioBand.Highs, 6000) })
        {
            var tone = new Spectrum();
            for (int i = 0; i < 1024; i++) tone.Push(.5f * MathF.Sin(2 * MathF.PI * hz * i / 48000), 48000);
            var levels = tone.Levels;
            check(new Modulation(band, 1).Evaluate(levels) > .4f &&
                new[] { AudioBand.Bass, AudioBand.Mids, AudioBand.Highs }.Where(b => b != band)
                    .All(b => new Modulation(b, 1).Evaluate(levels) < .02f), $"FFT separates {hz} Hz into {band}");
        }
        var peak = new AudioLevels(1, 1, 1, 1);
        check(peak.Follow(default, 1, 50, .2).Bass < .05 && peak.Follow(default, 1, 800, .2).Bass > .7, "release shapes audio decay");
        bool invalid = false;
        try { moved.PathOf("Media/../../other.wav"); } catch (InvalidDataException) { invalid = true; }
        check(invalid, "reject path escape");
        var created = new Show { Name = "Import", Manifest = Path.Combine(folder, "import", "show.json") };
        var x = created.Import(show.PathOf(first.File)); var y = created.Import(show.PathOf(first.File));
        check(x != y && File.Exists(created.PathOf(y)), "media import preserves both same-name files");
        created.Songs.Add(new Song { Name = "S", Clips = [new() { Name = "Missing", File = "Media/gone.mp4" }, new() { Name = "Unreadable", File = "Media/invalid.mp4" }] });
        File.WriteAllText(created.PathOf("Media/invalid.mp4"), "bad");
        created.Save(); check(Show.Load(created.Manifest).Missing().SequenceEqual(["Media/gone.mp4"]), "missing media preflight");
        using (var tr = new Transport(mixer, created, _ => { }))
        {
            tr.Request(created.Cues.First(), 0);
            check(!tr.Waiting && tr.Live == null, "missing source refused");
            tr.Request(created.Cues.Last(), 0);
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 4 && tr.Waiting) { tr.Step(watch.Elapsed.TotalSeconds); Thread.Sleep(5); }
            check(!tr.Waiting && !tr.Mixing && tr.Live == null, "corrupt source cannot go live");
        }
        using var reader = new AudioFileReader(moved.PathOf(song.Track!));
        var meter = new Spectrum();
        float volume = .5f;
        var tap = new Tap(reader, meter, () => volume);
        var data = new float[8192];
        check(tap.Read(data, 0, data.Length) == data.Length && meter.Levels.Full > .01f && data.Max() < .5, "backing read, gain and FFT without sound device");
        volume = 0;
        tap.Read(data, 0, data.Length);
        check(data.Any(x => x != 0) && data[^1] == 0, "backing gain ramps to zero within a buffer");
        tap.Read(data, 0, data.Length);
        check(data.All(x => x == 0) && meter.Levels.Full > .01f, "muted backing keeps feeding the visual analysis");
        var pair = Fade.Weights(.5, false); var black = Fade.Weights(.5, true);
        check(pair == (.5f, .5f) && black == (0, 0) && Fade.Weights(1, true) == (0, 1) && Fade.Progress(5, 5, 0) == 1, "crossfade, dip, zero duration");
        string extra = Path.Combine(Path.GetDirectoryName(folder)!, "full hd test.mp4");
        if (File.Exists(extra))
        {
            using var deck = new Deck(new() { Name = "HD" }, extra);
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 5 && !deck.Ready && deck.Error == null) { deck.Update(mixer, 0); Thread.Sleep(5); }
            check(deck.Ready && deck.Width == 1920 && deck.Height == 1080, "1080p H.264 with embedded AAC • video only " + deck.Error);
        }
    }
    static void CheckTransition(Show show, Mixer mixer, Action<bool, string> check)
    {
        var song = show.Songs[0];
        var a = song.Clips[0]; var b = song.Clips[1];
        song.Mix = new() { Speed = 1.5, BackingLevel = .8, Sensitivity = 2, ReleaseMs = 800 };
        b.Mix = new() { Speed = .5, BackingLevel = .2, Sensitivity = .5, ReleaseMs = 50 };
        show.Seconds = 2; show.Dip = true;
        using var tr = new Transport(mixer, show, _ => { });
        tr.Request(a, 0);
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 6 && (tr.Live == null || tr.Standby?.Ready != true))
        {
            tr.Step(0); Thread.Sleep(5);
        }
        tr.Step(0, new(.5f, .5f, .5f, .5f), .5);
        check(tr.Live?.Clip == a && tr.Standby?.Clip == b && tr.BackingLevel == .8 &&
            tr.ProgramFrame.Pulse.Full > .99 && Math.Abs(tr.NextFrame.Pulse.Full - .25) < .001,
            "live and preloaded scenes use separate input gain without changing live backing");
        tr.Request(b, 0);
        tr.Step(1, default, .2);
        check(tr.Mixing && tr.A == 0 && tr.B == 0 && Math.Abs(tr.BackingLevel - .5) < .001 &&
            tr.ProgramFrame.Pulse.Full > .7 && tr.NextFrame.Pulse.Full < .01,
            "separate release envelopes and continuous backing through the black midpoint");
        // Pump the bounded decoder queues without advancing the show clock.
        void At(double now, double outgoing, double incoming)
        {
            watch.Restart();
            while (watch.Elapsed.TotalSeconds < 5 &&
                (tr.Live!.Position < outgoing - .06 || tr.Standby!.Position < incoming - .06))
            {
                tr.Step(now); Thread.Sleep(2);
            }
            check(Math.Abs(tr.Live!.Position - outgoing) < .07 && Math.Abs(tr.Standby!.Position - incoming) < .07,
                $"independent clip speeds during a fade at {now}s");
        }
        At(1, 1.5, .5);
        b.Mix = b.Mix with { Speed = 2 };
        At(1.5, 2.25, 1.5);
        tr.ToggleBlack(1.5); tr.Step(3.5);
        check(tr.Live?.Clip == b && tr.Master == 0 && tr.BackingLevel == .2, "blackout retains incoming backing level");
        b.Mix = null;
        tr.Step(3.5);
        check(tr.BackingLevel == .8 && tr.ProgramFrame.Mix.Sensitivity == 2 && tr.Live!.Mix.Speed == 1.5,
            "live reset takes effect without reloading video");
    }
}
