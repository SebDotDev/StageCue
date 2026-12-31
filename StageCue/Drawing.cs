using System.Numerics;
namespace StageCue;

public enum PaintTool { Neon, Sparks, Fireflies, Confetti, Stars, Ripples, Ink, Dust }

public readonly record struct PaintPoint(float X, float Y)
{
    // Match Mixer.Draw's aspect fit, including pillarboxes and letterboxes.
    public static PaintPoint? FromSurface(double x, double y, double width, double height, Texture image)
    {
        double scale = Math.Min(width / image.Width, height / image.Height);
        if (scale <= 0) return null;
        var p = new PaintPoint((float)((x - width / 2) / (scale * image.Width) + .5),
                               (float)((y - height / 2) / (scale * image.Height) + .5));
        return p.Inside ? p : null;
    }
    internal bool Inside => X is >= 0 and <= 1 && Y is >= 0 and <= 1;
}

public sealed record PaintStroke
{
    public const string NeonHelp = "Size sets the Neon line width. Choose Ink or Dust to adjust particle density and closeness.";
    public const int StrokeLimit = 128, PointLimit = 8192;
    public PaintTool Tool { get; init; }
    public int Rgb { get; init; } = 0x54F4CC;
    public bool Rainbow { get; init; }
    public float Opacity { get; init; } = 1;
    public float Size { get; init; } = 1;
    public float Spread { get; init; } = 1;
    public float Speed { get; init; } = 1;
    public float Density { get; init; } = 1;
    public float Closeness { get; init; } = 1;
    public required List<PaintPoint> Points { get; init; }
    internal bool ValidBrush() => Enum.IsDefined(Tool) && Rgb is >= 0 and <= 0xFFFFFF && Opacity is >= 0 and <= 1 &&
        Size is >= .25f and <= 3 && Spread is >= .25f and <= 2.5f && Speed is >= .25f and <= 3 &&
        Density is >= .25f and <= 3 && Closeness is >= .25f and <= 3;
    public static bool Valid(List<PaintStroke> strokes)
    {
        int count = 0;
        if (strokes.Count > StrokeLimit) return false;
        foreach (var s in strokes)
        {
            if (s == null || !s.ValidBrush() || s.Points is not { Count: > 0 } ||
                (count += s.Points.Count) > PointLimit || s.Points.Any(p => !p.Inside)) return false;
        }
        return true;
    }
}

// History shares completed, immutable strokes. Only a newly started stroke can acquire more points.
internal sealed class DrawingDraft(List<PaintStroke>? saved)
{
    public List<PaintStroke> Strokes { get; private set; } = saved == null ? [] : [.. saved];
    readonly Stack<List<PaintStroke>> undo = new(), redo = new();
    PaintStroke? active;
    readonly PaintStroke?[] fingers = new PaintStroke?[5];
    List<PaintStroke>? following;
    bool handDown;
    int count;
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;
    public TrailBuffer Trail { get; } = new();
    public bool Painting => active != null || handDown || following != null || Trail.Down;
    // Both the editor and Draw live render this list. Only Strokes enters history or the show.
    public List<PaintStroke> Visible => following ?? Strokes;
    public void Follow(ReadOnlySpan<PaintPoint?> positions, Func<List<PaintPoint>, PaintStroke> brush)
    {
        following ??= [.. Strokes];
        following.RemoveRange(Strokes.Count, following.Count - Strokes.Count);
        foreach (var p in positions)
            if (p.HasValue) following.Add(brush([p.Value]));
    }
    public bool Begin(PaintStroke stroke)
    {
        count = Strokes.Sum(s => s.Points.Count);
        if (count >= PaintStroke.PointLimit || Strokes.Count >= PaintStroke.StrokeLimit) return false;
        undo.Push(Strokes); redo.Clear();
        active = stroke; Strokes = [.. Strokes, stroke]; count++;
        return true;
    }
    public bool Move(PaintPoint p, float aspect)
    {
        return active != null && Extend(active, p, aspect);
    }
    bool Extend(PaintStroke stroke, PaintPoint p, float aspect)
    {
        if (count >= PaintStroke.PointLimit) return false;
        var last = stroke.Points[^1];
        float x = (p.X - last.X) * aspect, y = p.Y - last.Y;
        if (x * x + y * y < .000036f) return true;
        stroke.Points.Add(p); count++;
        return true;
    }
    public void End() { active = null; handDown = false; following = null; Array.Clear(fingers); Trail.Lift(); }
    // A simultaneous multi-finger gesture is one undo step, with an independent path per finger.
    public bool Hand(PaintPoint?[] tips, float aspect, Func<List<PaintPoint>, PaintStroke> brush)
    {
        if (!handDown) count = Strokes.Sum(s => s.Points.Count);
        for (int i = 0; i < fingers.Length; i++)
        {
            if (tips[i] is not PaintPoint p) { fingers[i] = null; continue; }
            if (fingers[i] is { } stroke)
            {
                if (!Extend(stroke, p, aspect)) return false;
                continue;
            }
            if (Strokes.Count >= PaintStroke.StrokeLimit || count >= PaintStroke.PointLimit) return false;
            if (!handDown)
            {
                handDown = true; undo.Push(Strokes); redo.Clear(); Strokes = [.. Strokes];
            }
            Strokes.Add(fingers[i] = brush([p]));
            count++;
        }
        handDown = fingers.Any(s => s != null);
        return true;
    }
    public bool Append(List<PaintStroke> strokes)
    {
        if (strokes.Count == 0) return false;
        var combined = new List<PaintStroke>(Strokes);
        combined.AddRange(strokes);
        if (!PaintStroke.Valid(combined)) return false;
        End(); undo.Push(Strokes); redo.Clear();
        Strokes = combined;
        return true;
    }
    public int HitTest(PaintPoint point, float aspect)
    {
        // Hit-test the path rather than chasing individual moving particles.
        Vector2 Local(PaintPoint p) => new((p.X - point.X) * aspect, p.Y - point.Y);
        int hit = -1;
        float nearest = .055f * .055f;
        for (int n = Strokes.Count - 1; n >= 0; n--)
        {
            var path = Strokes[n].Points;
            var a = Local(path[0]);
            foreach (var p in path)
            {
                var b = Local(p);
                var d = b - a;
                float t = Math.Clamp(-Vector2.Dot(a, d) / Math.Max(d.LengthSquared(), 1e-10f), 0, 1);
                float dist = (a + t * d).LengthSquared();
                if (dist < nearest) { hit = n; nearest = dist; }
                a = b;
            }
        }
        return hit;
    }
    public void Replace(int index, PaintStroke stroke, bool sameDrag)
    {
        End();
        if (Strokes[index] == stroke) return;
        if (!sameDrag) undo.Push(Strokes);
        redo.Clear();
        Strokes = [.. Strokes]; Strokes[index] = stroke;
    }
    public void Erase(int hit)
    {
        End();
        undo.Push(Strokes); redo.Clear();
        Strokes = [.. Strokes]; Strokes.RemoveAt(hit);
    }
    public void Clear()
    {
        End();
        Trail.Clear();
        if (Strokes.Count == 0) return;
        undo.Push(Strokes); redo.Clear(); Strokes = [];
    }
    public void Undo()
    {
        End();
        if (undo.TryPop(out var previous)) { redo.Push(Strokes); Strokes = previous; }
    }
    public void Redo()
    {
        End();
        if (redo.TryPop(out var next)) { undo.Push(Strokes); Strokes = next; }
    }
}
