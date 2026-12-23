namespace StageCue;

// Keep each cue's full picture in one texture so fades and blackout apply to the stack.
public sealed class Scene : IDisposable
{
    readonly Deck background;
    readonly List<(Layer Layer, Deck Source)> stack = [];
    readonly List<Layer> layers;
    Texture? composite;
    public Clip Clip => background.Clip;
    public double Position => background.Position;
    public Texture? Image => stack.Count == 0 ? background.Image : composite;
    public bool Ready => Image != null && Error == null;
    public bool Current => layers == Clip.Layers;
    public string? Error
    {
        get
        {
            if (background.Error != null) return background.Error;
            foreach (var (_, source) in stack)
                if (source.Error is string error) return error;
            return null;
        }
    }
    public Scene(Clip clip, Func<string, string> resolve)
    {
        layers = clip.Layers;
        background = new(clip, resolve(clip.File));
        try
        {
            foreach (var layer in layers)
            {
                var media = new Clip { Name = Path.GetFileName(layer.File), File = layer.File, Loop = layer.Loop };
                stack.Add((layer, new Deck(media, resolve(layer.File), layer.IsStill)));
            }
        }
        catch { Dispose(); throw; }
    }
    public void Play(double now)
    {
        background.Play(now);
        foreach (var (_, source) in stack) source.Play(now);
    }
    public void Update(Mixer mixer, double now, bool redraw = false)
    {
        if (Error != null) return;
        bool changed = background.Update(mixer, now);
        if (stack.Count == 0) return;
        bool ready = background.Ready;
        foreach (var (layer, source) in stack)
        {
            source.Clip.Loop = layer.Loop;
            changed |= source.Update(mixer, now);
            ready &= source.Ready;
        }
        if (!ready || !(changed || redraw)) return;
        composite ??= new Texture(mixer, background.Width, background.Height, true);
        mixer.Compose(composite, background.Image!, stack);
    }
    public void Dispose()
    {
        composite?.Dispose();
        background.Dispose();
        foreach (var (_, source) in stack) source.Dispose();
    }
}
