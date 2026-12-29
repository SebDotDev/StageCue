using System.Numerics;
namespace StageCue;

// Wrist and each finger's four landmarks are in camera pixels, so the tests work with a rotated hand.
internal sealed class Fingertips
{
    readonly Vector2?[] previous = new Vector2?[5];
    public long LastTime { get; private set; }
    public void Reset() { Array.Clear(previous); LastTime = 0; }
    public static bool IsOpen(Vector2[] joints, int finger)
    {
        int tip = 4 + finger * 4;
        Vector2 root = joints[tip - 3], middle = joints[tip - 2], end = joints[tip];
        var first = middle - root;
        var last = end - middle;
        float straight = Vector2.Dot(first, last) / Math.Max(.0001f, first.Length() * last.Length());
        if (straight < .55f || last.Length() < .45f * first.Length()) return false;
        if (finger == 0)
            return Vector2.Distance(end, joints[5]) > .48f * Vector2.Distance(joints[0], joints[9]) &&
                Vector2.Distance(end, joints[17]) > Vector2.Distance(middle, joints[17]);
        return Vector2.Distance(end, joints[0]) > 1.12f * Vector2.Distance(middle, joints[0]);
    }
    public PaintPoint?[] Track(HandFrame frame, bool all, bool mirror)
    {
        if (frame.Time - LastTime > 250) Reset();
        LastTime = frame.Time;
        var tips = new PaintPoint?[5];
        for (int i = 0; i < 5; i++)
        {
            if (frame.Points is not { Length: 21 } hand || (!all && i != 1) || !IsOpen(hand, i))
            {
                previous[i] = null; continue;
            }
            var p = hand[4 * (i + 1)] / new Vector2(frame.Width, frame.Height);
            if (!(p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1)) { previous[i] = null; continue; }
            if (mirror) p.X = 1 - p.X;
            // Reach the edges of the scene while keeping the whole hand in view.
            p = Vector2.Clamp((p - new Vector2(.1f)) / .8f, Vector2.Zero, Vector2.One);
            if (previous[i] is not { } last || Vector2.DistanceSquared(last, p) > .09f)
            {
                // Require two consecutive detections and never connect across a lost hand.
                previous[i] = p; continue;
            }
            p = Vector2.Lerp(last, p, Math.Clamp(.23f + Vector2.Distance(last, p) * 5, .23f, .82f));
            previous[i] = p;
            tips[i] = new PaintPoint(p.X, p.Y);
        }
        return tips;
    }
}
