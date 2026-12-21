namespace StageCue;

// The current slot is never replaced until the other slot has a GPU texture.
public sealed class Transport(Mixer mixer, Show show, Action<string> status) : IDisposable
{
    public Deck? Live { get; private set; }
    public Deck? Standby { get; private set; }
    public bool Mixing { get; private set; }
    public bool Black { get; private set; }
    public bool Waiting { get; private set; }
    public float A = 1, B, Master = 1;
    public double Blend;
    double mixStart, mixTime, blackStart, blackTime, blackFrom = 1, timeout;
    bool dip;
    string? reported;
    public void Prepare(Clip? clip)
    {
        if (Mixing) return;
        Waiting = false;
        if (Standby?.Clip == clip && Standby?.Error == null) return;
        Standby?.Dispose(); Standby = clip == null ? null : new(clip, show.PathOf(clip.File));
    }
    public void Refresh() => Prepare(show.Next(Live?.Clip));
    public void Request(Clip? clip, double now)
    {
        if (Mixing) { status("Transition in progress"); return; }
        if (clip == null) { status("End of sequence • select a cue to continue"); return; }
        if (!show.Cues.Contains(clip) || !File.Exists(show.PathOf(clip.File))) { status("Unavailable • " + clip.File); return; }
        Prepare(clip);
        Waiting = true; timeout = now + 3;
        if (Standby?.Ready == true) Take(now); else status("Loading • " + clip.Name);
    }
    void Take(double now)
    {
        Waiting = false;
        if (Standby == null || !Standby.Ready || !File.Exists(Standby.Path)) { status("Cue blocked • check media"); return; }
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
    public void Step(double now)
    {
        Live?.Update(mixer, now);
        Standby?.Update(mixer, now);
        if (Live?.Error != null && reported != Live.Error) { status("Holding frame • " + Live.Error); reported = Live.Error; }
        if (Waiting)
        {
            if (Standby?.Error != null || now > timeout)
            {
                Waiting = false; status(Standby?.Error ?? "Load timed out • try again when ready");
                if (Standby?.Clip != show.Next(Live?.Clip)) Refresh();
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
    public void Draw(Surface screen, float pulse) => screen.Render(mixer, Live?.Image, Standby?.Image, A, B, show, pulse, Master);
    public void Dispose() { Live?.Dispose(); Standby?.Dispose(); }
}
