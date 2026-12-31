using System.Numerics;
namespace StageCue;

internal sealed partial class ParticleRenderer
{
    static readonly Vector3[] festival =
    [
        new(.77f, .39f, 1), new(1, .75f, .22f), new(1, .22f, .68f), new(.34f, .85f, 1),
        new(1, .27f, .3f), new(.22f, 1, .57f), new(.5f, .36f, 1), new(1, .93f, .62f)
    ];

    // The two program outputs share this pass. Seed trajectories by launch, never by frame.
    internal void Celebrate(Texture target, double time, int seconds)
    {
        Begin(target);
        bool party = seconds == 0;
        float t = (float)time;
        uint seed = 93;
        float Rand() => ((seed = seed * 1664525u + 1013904223u) >> 8) / 16777216f;
        static Vector2 Unit(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
        static float Phase(float x) => x - MathF.Floor(x);

        for (int i = 0; i < (party ? 470 : 145); i++)
        {
            float phase = Rand() * MathF.Tau;
            float age = Phase(Rand() + t * (.075f + Rand() * .16f));
            float spin = phase + t * (1.4f + 2 * Rand());
            var pos = new Vector2(aspect * Rand() + .05f * MathF.Sin(spin * .6f), 1.1f * age - .05f);
            float size = .006f + .012f * Rand();
            var color = festival[i % (party ? festival.Length : 3)];
            if (party && i % 4 != 0)
                Add(PaintTool.Confetti, pos, Unit(spin), size, size * (.08f + .36f * MathF.Abs(MathF.Cos(2 * spin))), 0, color, .96f);
            else
            {
                pos.Y = 1 - pos.Y;
                float r = size * (1.3f + .7f * MathF.Sin(spin));
                Add(i % 3 == 0 ? PaintTool.Stars : PaintTool.Fireflies, pos, Unit(.18f * spin), r, r, 0, color, .75f);
            }
        }

        if (seconds is > 0 and <= 10)
        {
            float age = seconds + t;
            float radius = .29f + age * .38f;
            Add(PaintTool.Ripples, new(aspect / 2, .5f), Vector2.UnitX, radius, radius, .012f, festival[1], 1 - age);
        }

        void Burst(int id, float age, int side)
        {
            seed = unchecked((uint)id * 2654435761u + 17);
            float x = (.065f + Rand() * (party ? .32f : .12f)) * aspect;
            var center = new Vector2(side == 0 ? x : aspect - x, .1f + Rand() * (party ? .61f : .72f));
            var color = festival[(int)(Rand() * (party ? festival.Length : 3))];
            float radius = (.18f + Rand() * .2f) * (party ? 1 : .64f);
            float glow = MathF.Exp(-age * 4);
            Add(PaintTool.Fireflies, center, Vector2.UnitX, radius, radius, 0, color, glow);
            // Each shell expands, slows under drag and falls. Short trails follow the same arc.
            for (int j = 0; j < (party ? 94 : 48); j++)
            {
                var speed = Unit(j * 2.39996f + Rand() * .1f) * (radius * (.4f + .6f * Rand()));
                float life = 1.1f + Rand() * .9f;
                if (age >= life) continue;
                float fade = Math.Min(1, (life - age) * 1.6f);
                var tint = j % 5 == 0 ? festival[7] : color;
                for (int k = 0; k < 4; k++)
                {
                    float a = age - k * .022f;
                    if (a < 0) break;
                    float drag = MathF.Exp(-2.7f * a);
                    var p = center + speed * (1 - drag) + new Vector2(0, .112f * a * a);
                    var v = speed * (2.7f * drag) + new Vector2(0, .224f * a);
                    float length = v.Length();
                    Add(PaintTool.Sparks, p, length > 0 ? v / length : Vector2.UnitX,
                        .005f + length * .019f, .0036f, 0, tint, fade * (1 - k * .24f));
                }
            }
        }
        float interval = party ? .29f : seconds <= 10 ? .5f : 1.75f;
        int latest = (int)MathF.Floor(t / interval);
        for (int id = latest; id >= latest - 7; id--)
        {
            float age = t - id * interval;
            if (age >= 2 || (party && id < 0)) break;
            Burst(id, age, id & 1);
        }
        if (party && t < 2)
            for (int i = 0; i < 5; i++) Burst(i + 71, t, (i + 1) & 1);
        Flush();
    }
}
