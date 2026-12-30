namespace StageCue;

// Composite everything below the FX layer once. The final mixer adds the foreground after FX.
public sealed class Scene : IDisposable
{
    readonly Deck background;
    readonly List<(Layer Layer, Deck Source)> stack = [];
    List<Layer> layers;
    bool levelsChanged;
    LayerLayout order;
    Texture? composite;
    public Clip Clip => background.Clip;
    public Song? Song { get; }
    public double Position => background.Position;
    public Texture? Image { get; private set; }
    public SceneMix Mix { get; private set; } = SceneMix.Neutral;
    public AudioLevels Pulse { get; private set; }
    Texture? drawing;
    List<PaintStroke>? staticDrawing;
    internal DrawingDraft? Draft { get; set; }
    internal PaintStroke? Hover { get; set; }
    internal PaintPoint?[]? Cursors { get; set; }
    public SceneFrame Frame => new(Image, Mix, Pulse, drawing, order, stack);
    float particleLevel;
    internal float ParticlePush { get; private set; }
    public void Follow(SceneMix mix, AudioLevels input, double dt)
    {
        Mix = mix;
        Pulse = Pulse.Follow(input, mix.Sensitivity, mix.Effects.ReleaseMs, dt);
        var reaction = Clip.ParticleAudio;
        particleLevel = reaction?.Follow(particleLevel, input, mix, dt) ?? 0;
        ParticlePush = particleLevel * (reaction?.Push ?? 0);
    }
    public bool Ready => Image != null && Error == null;
    public bool Current => layers == Clip.Layers && order == Clip.Order;
    // A fader edit can use the running decoders. A new stack still requires an explicit take.
    internal void ApplyOpacity()
    {
        var next = Clip.Order;
        if (Current || layers.Count != Clip.Layers.Count ||
            order with { PaintOpacity = next.PaintOpacity, FxOpacity = next.FxOpacity, BaseOpacity = next.BaseOpacity } != next) return;
        for (int i = 0; i < layers.Count; i++)
            if (layers[i] with { Opacity = Clip.Layers[i].Opacity } != Clip.Layers[i]) return;
        order = next; layers = Clip.Layers;
        for (int i = 0; i < layers.Count; i++) stack[i] = (layers[i], stack[i].Source);
        levelsChanged = true;
    }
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
    public Scene(Clip clip, Func<string, string> resolve, Song? song = null)
    {
        Song = song;
        layers = clip.Layers;
        order = clip.Order;
        background = new(clip, resolve(clip.File), clip.IsStill);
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
        if (redraw) order = Clip.Order;
        redraw |= levelsChanged; levelsChanged = false;
        if (Error != null)
        {
            if (Image != null) UpdateDrawing(mixer, now);
            return;
        }
        bool changed = background.Update(mixer, now, Mix.Speed);
        if (background.Ready && UpdateDrawing(mixer, now) && order.Paint < order.Fx) changed = true;
        bool ready = background.Ready;
        int belowFx = order.MediaIndex(order.Fx);
        for (int i = 0; i < stack.Count; i++)
        {
            var (layer, source) = stack[i];
            source.Clip.Loop = layer.Loop;
            if (source.Update(mixer, now, Mix.Speed) && i < belowFx) changed = true;
            ready &= source.Ready;
        }
        if (!ready || !(changed || redraw || Image == null)) return;
        if (order.BaseOpacity == 1 && belowFx == 0 && (order.Paint > order.Fx || drawing == null))
        {
            Image = background.Image;
            return;
        }
        var sourceSize = order.Paint < order.Fx && drawing != null ? drawing : background.Image!;
        if (composite == null || composite.Width != sourceSize.Width || composite.Height != sourceSize.Height)
        {
            composite?.Dispose();
            composite = new Texture(mixer, sourceSize.Width, sourceSize.Height, true);
        }
        mixer.Compose(composite, Frame with { Image = background.Image });
        Image = composite;
    }
    bool UpdateDrawing(Mixer mixer, double now)
    {
        var strokes = Draft?.Visible ?? Clip.Drawing;
        var trail = Draft?.Trail;
        if (trail?.Advance(now) != true) trail = null;
        if (staticDrawing != null && staticDrawing == strokes && Hover == null && Cursors == null && trail == null) return false;
        staticDrawing = null;
        if (strokes is not { Count: > 0 } && Hover == null && Cursors == null && trail == null)
        {
            if (drawing == null) return false;
            drawing.Dispose(); drawing = null;
            return true;
        }
        // Keep the drawing crisp even over low-resolution clips, with a bounded texture per slot.
        if (drawing == null)
        {
            double scale = Math.Min(1920d / Math.Max(background.Width, background.Height),
                1080d / Math.Min(background.Width, background.Height));
            drawing = new Texture(mixer, Math.Max(1, (int)Math.Round(background.Width * scale)),
                Math.Max(1, (int)Math.Round(background.Height * scale)), true);
        }
        mixer.Paint(drawing, strokes, Hover, now, ParticlePush, Cursors, trail);
        if (Hover == null && Cursors == null && trail == null && Draft?.Painting != true && strokes != null && strokes.All(s => s.Tool == PaintTool.Neon))
            staticDrawing = strokes;
        return true;
    }
    public void Dispose()
    {
        drawing?.Dispose();
        composite?.Dispose();
        background.Dispose();
        foreach (var (_, source) in stack) source.Dispose();
    }
}
