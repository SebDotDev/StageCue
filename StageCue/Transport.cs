namespace StageCue;

// The current slot is never replaced until the other slot has a GPU texture.
public sealed class Transport(Mixer mixer, Show show, Action<string> status) : IDisposable
{
    public Scene? Live { get; private set; }
    public Scene? Standby { get; private set; }
    public bool Mixing { get; private set; }
    public bool Black { get; private set; }
    public bool Waiting { get; private set; }
    public float A = 1, B, Master = 1;
    public double Blend;
    public SceneFrame ProgramFrame => Live?.Frame ?? default;
    public SceneFrame NextFrame => Standby?.Frame ?? default;
    // Backing is continuous, even through a dip or a manual blackout.
    public double BackingLevel => Mixing && Standby != null && Live != null
        ? Live.Mix.BackingLevel * (1 - Blend) + Standby.Mix.BackingLevel * Blend
        : Live?.Mix.BackingLevel ?? show.BackingLevel;
    double mixStart, mixTime, blackStart, blackTime, blackFrom = 1, timeout;
    bool dip;
    string? reported;
    public void Prepare(Clip? clip)
    {
        if (Mixing) return;
        Waiting = false;
        if (Standby is { Current: true, Error: null } && Standby.Clip == clip) return;
        Standby?.Dispose(); Standby = clip == null ? null : new(clip, show.PathOf, show.Owner(clip));
    }
    public bool RepeatSet { get; set; }
    // Keep the ready deck and manual Next in sync with the timer, even on the last scene.
    public Clip? NextCue => RepeatSet ? show.Next(Live?.Clip) ?? show.Cues.FirstOrDefault() :
        Live?.Song is { Autoplay: true, RepeatSong: true } song ? song.AutoNext(Live.Clip) :
        show.Next(Live?.Clip);
    public void Refresh() => Prepare(NextCue);
    public void Request(Clip? clip, double now)
    {
        if (Mixing) { status("Transition in progress"); return; }
        if (clip == null) { status("End of sequence • select a cue to continue"); return; }
        if (!show.Cues.Contains(clip)) { status("Unavailable • " + clip.File); return; }
        var missing = clip.Files.FirstOrDefault(f => !File.Exists(show.PathOf(f)));
        if (missing != null) { status("Unavailable • " + missing); return; }
        Prepare(clip);
        Waiting = true; timeout = now + 3;
        if (Standby?.Ready == true) Take(now); else status("Loading • " + clip.Name);
    }
    void Take(double now)
    {
        Waiting = false;
        if (Standby == null || !Standby.Ready || Standby.Clip.Files.Any(f => !File.Exists(show.PathOf(f)))) { status("Cue blocked • check media"); return; }
        Standby.Play(now); Mixing = true;
        mixStart = now; mixTime = Live == null ? 0 : show.Seconds; dip = show.Dip;
        if (mixTime == 0) Finish();
    }
    void Finish()
    {
        Live?.Dispose(); Live = Standby; Standby = null; Mixing = false; A = 1; B = 0; Blend = 0; reported = null;
        status("Live • " + Live!.Clip.Name);
        Refresh();
    }
    public void ToggleBlack(double now)
    {
        Black = !Black; blackStart = now; blackFrom = Master; blackTime = show.Seconds;
        status(Black ? "Blackout • audio continues" : "Returning to live visuals");
    }
    public void Step(double now, AudioLevels input = default, double dt = 0)
    {
        void Update(Scene? scene)
        {
            if (scene == null) return;
            scene.Follow(show.MixFor(scene.Song, scene.Clip), input, dt);
            scene.Update(mixer, now);
        }
        Update(Live);
        Update(Standby);
        if (Live?.Error != null && reported != Live.Error) { status("Holding frame • " + Live.Error); reported = Live.Error; }
        if (Waiting)
        {
            if (Standby?.Error != null || now > timeout)
            {
                Waiting = false; status(Standby?.Error ?? "Load timed out • try again when ready");
                if (Standby?.Clip != NextCue) Refresh();
            }
            else if (Standby?.Ready == true) Take(now);
        }
        if (Mixing)
        {
            if (Standby?.Error != null)
            {
                status("Transition cancelled • " + Standby.Error);
                A = 1; B = 0; Blend = 0; Mixing = false; Standby.Dispose(); Standby = null; Refresh();
            }
            else
            {
                Blend = Fade.Progress(now, mixStart, mixTime);
                (A, B) = Fade.Weights(Blend, dip);
                if (Blend >= 1) Finish();
            }
        }
        Master = (float)(blackFrom + ((Black ? 0 : 1) - blackFrom) * Fade.Progress(now, blackStart, blackTime));
    }
    public void Draw(Surface screen, MidnightOverlay? midnight = null) =>
        screen.Render(mixer, ProgramFrame, NextFrame, A, B, Master, midnight);
    public void Dispose() { Live?.Dispose(); Standby?.Dispose(); }
}
