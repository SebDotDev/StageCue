using System.Numerics;
namespace StageCue;

// Coordinates are in picture heights. Both previews and the live deck use the desk clock.
internal sealed class TrailBuffer
{
    internal readonly record struct Sample(Vector2 From, Vector2 To, Vector2 Velocity, double Time, int Id, PaintStroke Brush);
    readonly record struct Tip(Vector2 Position, Vector2 Velocity, double Time, PaintStroke Brush);
    readonly Tip?[] tips = new Tip?[5];
    readonly List<Sample> samples = new();
    public IReadOnlyList<Sample> Samples => samples;
    public double Lifetime { get; set; } = 2.4;
    public bool Down { get; private set; }
    const int Capacity = 2048;
    int serial;

    public void Lift() { Down = false; Array.Clear(tips); }
    public void Clear() { Lift(); samples.Clear(); }
    void Deposit(Vector2 start, Vector2 end, Vector2 speed, double now, PaintStroke brush)
    {
        if (samples.Count == Capacity) samples.RemoveRange(0, 64);
        samples.Add(new(start, end, speed, now, ++serial, brush));
    }
    public void Feed(ReadOnlySpan<PaintPoint?> positions, PaintStroke brush, float aspect, double now)
    {
        Down = false;
        for (int i = 0; i < tips.Length; i++)
        {
            if (i >= positions.Length || positions[i] is not PaintPoint p) { tips[i] = null; continue; }
            Down = true;
            var pos = new Vector2(p.X * aspect, p.Y);
            var velocity = Vector2.Zero;
            if (tips[i] is Tip last && now - last.Time < .25)
            {
                var delta = pos - last.Position;
                float length = delta.Length();
                if (length < .006f && now - last.Time < .04) continue;
                float dt = Math.Max(.006f, (float)(now - last.Time));
                velocity = Vector2.Lerp(last.Velocity, delta / Math.Max(dt, length / 2.5f), 1 - MathF.Exp(-24 * dt));
                // Fill gaps at fast pointer speeds and between camera frames.
                int steps = Math.Clamp((int)MathF.Ceiling(length / .011f), 1, 192);
                var start = last.Position;
                for (int n = 1; n <= steps; n++)
                {
                    var end = Vector2.Lerp(last.Position, pos, (float)n / steps);
                    Deposit(start, end, velocity, now, brush);
                    start = end;
                }
            }
            else Deposit(pos, pos, velocity, now, brush);
            tips[i] = new(pos, velocity, now, brush);
        }
    }
    public bool Advance(double now)
    {
        if (Down)
            for (int i = 0; i < tips.Length; i++)
                if (tips[i] is Tip t && now - t.Time >= .05)
                {
                    Deposit(t.Position, t.Position, Vector2.Zero, now, t.Brush);
                    tips[i] = t with { Time = now, Velocity = Vector2.Zero };
                }
        int expired = 0;
        while (expired < samples.Count && now - samples[expired].Time >= Lifetime) expired++;
        if (expired > 0) samples.RemoveRange(0, expired);
        return samples.Count > 0;
    }
}
