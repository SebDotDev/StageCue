using System.Numerics;
using Vortice.Direct3D11;
namespace StageCue;

// One instanced quad per line segment or particle. Work in picture-height units to keep circles round.
internal sealed partial class ParticleRenderer : IDisposable
{
    const int Batch = 1024;
    struct Stamp { public Vector4 Shape, Axes, Color; }
    readonly Stamp[] stamps = new Stamp[Batch];
    readonly ID3D11DeviceContext context;
    readonly ID3D11Buffer instances;
    readonly ID3D11VertexShader vertex;
    readonly ID3D11PixelShader pixel;
    readonly ID3D11BlendState blend;
    int used;
    float aspect;

    public ParticleRenderer(Mixer mixer)
    {
        context = mixer.Context;
        vertex = mixer.Device.CreateVertexShader(Mixer.Compile("BrushVS", "vs_4_0"));
        pixel = mixer.Device.CreatePixelShader(Mixer.Compile("BrushPS", "ps_4_0"));
        blend = mixer.Device.CreateBlendState(BlendDescription.AlphaBlend);
        instances = mixer.Device.CreateBuffer(Batch * 48, BindFlags.ConstantBuffer);
    }
    public void Dispose() { vertex.Dispose(); pixel.Dispose(); instances.Dispose(); blend.Dispose(); }

    public void Render(Texture target, IReadOnlyList<PaintStroke>? strokes, PaintStroke? hover, double time, float push,
        PaintPoint?[]? cursors, TrailBuffer? trail)
    {
        int trails = 0, rings = 0;
        void Count(PaintStroke s)
        {
            if (s.Tool == PaintTool.Ripples) rings++;
            else if (s.Tool != PaintTool.Neon) trails++;
        }
        if (strokes != null) foreach (var stroke in strokes) Count(stroke);
        if (hover != null) Count(hover);
        Begin(target);
        int index = 0;
        void Paint(PaintStroke stroke)
        {
            if (stroke.Tool == PaintTool.Neon) Line(stroke);
            else Emit(stroke, time, ++index, stroke.Tool == PaintTool.Ripples ? Math.Max(1, 72 / rings) : 4096 / trails, push);
        }
        if (strokes != null) foreach (var stroke in strokes) Paint(stroke);
        if (trail != null) PaintTrail(trail, time, push);
        if (hover != null) Paint(hover);
        if (cursors != null)
            foreach (var p in cursors)
                if (p.HasValue)
                {
                    Add(PaintTool.Ripples, At(p.Value), Vector2.UnitX, .031f, .031f, .15f, Vector3.Zero, 1);
                    Add(PaintTool.Ripples, At(p.Value), Vector2.UnitX, .027f, .027f, .1f, new(.1f, 1, .7f), 1);
                }
        Flush();
    }
    void Begin(Texture target)
    {
        aspect = (float)target.Width / target.Height;
        context.ClearRenderTargetView(target.Target!, new Vortice.Mathematics.Color4(0, 0, 0, 0));
        context.RSSetViewport(0, 0, target.Width, target.Height);
        context.OMSetRenderTargets(target.Target!);
        context.OMSetBlendState(blend);
        context.VSSetConstantBuffer(2, instances);
        context.VSSetShader(vertex); context.PSSetShader(pixel);
    }
    void Flush()
    {
        if (used == 0) return;
        context.UpdateSubresource(stamps, instances);
        context.DrawInstanced(6, (uint)used, 0, 0);
        used = 0;
    }
    void Add(PaintTool kind, Vector2 position, Vector2 axis, float w, float h, float param, Vector3 color, float alpha)
    {
        if (used == Batch) Flush();
        stamps[used++] = new()
        {
            Shape = new(position.X / aspect, position.Y, (int)kind, param),
            Axes = new(axis.X * w / aspect, axis.Y * w, -axis.Y * h / aspect, axis.X * h),
            Color = new(color, alpha)
        };
    }
    static Vector3 Color(PaintStroke stroke, float phase)
    {
        if (!stroke.Rainbow)
            return new Vector3(stroke.Rgb >> 16, stroke.Rgb >> 8 & 255, stroke.Rgb & 255) / 255;
        float a = phase * MathF.Tau;
        return new Vector3(MathF.Cos(a), MathF.Cos(a - 2.0944f), MathF.Cos(a + 2.0944f)) * .48f + new Vector3(.52f);
    }
    Vector2 At(PaintPoint point) => new(point.X * aspect, point.Y);
    void Line(PaintStroke s)
    {
        float radius = .024f * s.Size, distance = 0;
        var a = At(s.Points[0]);
        for (int i = Math.Min(1, s.Points.Count - 1); i < s.Points.Count; i++)
        {
            var b = At(s.Points[i]);
            float length = (b - a).Length();
            var axis = length > 0 ? (b - a) / length : Vector2.UnitX;
            Add(s.Tool, (a + b) * .5f, axis, radius + length / 2, radius, length / (2 * radius), Color(s, distance), s.Opacity);
            distance += length; a = b;
        }
    }
    internal static int ParticleCount(PaintStroke s, int limit)
    {
        int normal = s.Tool == PaintTool.Ripples ? Math.Min(20, 3 + s.Points.Count / 8)
            : Math.Min(480, 44 + s.Points.Count * 3);
        return Math.Min(limit, Math.Max(1, (int)MathF.Round(normal * s.Density)));
    }
    // Bias the distribution toward the path while preserving the outer edge at fraction 1.
    static float Concentration(float fraction, float closeness) => 1 / (1 + (closeness - 1) * (1 - fraction));

    void PaintTrail(TrailBuffer trail, double now, float push)
    {
        int budget = 4096, rings = 72;
        var samples = trail.Samples;
        for (int i = samples.Count - 1; i >= 0 && budget > 0; i--)
        {
            var sample = samples[i];
            var s = sample.Brush;
            float age = Math.Max(0, (float)(now - sample.Time));
            float life = Math.Min(1, age / (float)trail.Lifetime);
            if (life >= 1) continue;
            float fade = s.Opacity * (1 - life) * (1 - life) * (1 + 2 * life);
            var delta = sample.To - sample.From;
            float length = delta.Length();
            var axis = length > .00001f ? delta / length : Vector2.UnitX;
            var center = (sample.From + sample.To) * .5f;
            if (s.Tool == PaintTool.Neon)
            {
                float r = .024f * s.Size * (1 - .55f * life);
                Add(s.Tool, center, axis, r + length / 2, r, length / (2 * r), Color(s, sample.Id * .01f), fade);
                budget--;
                continue;
            }
            if (s.Tool == PaintTool.Ripples)
            {
                if (rings == 0 || (sample.Id % 7 != 1 && length > 0)) continue;
                rings--;
            }
            int count = Math.Min(budget, s.Tool == PaintTool.Ripples ? 1 :
                Math.Max(1, (int)MathF.Round((s.Tool == PaintTool.Ink ? 6 : s.Tool == PaintTool.Dust ? 11 : 2) * s.Density)));
            budget -= count;
            if (s.Tool is not (PaintTool.Ink or PaintTool.Dust))
            {
                Emit(s, now, sample.Id, count, push, center, life);
                continue;
            }
            uint seed = (uint)sample.Id * 2654435761u;
            float Random() => ((seed = seed * 1664525u + 1013904223u) >> 8) / 16777216f;
            for (int k = 0; k < count; k++)
            {
                // Nearby samples share currents. Seed each wisp once, never jitter it on a redraw.
                bool ink = s.Tool == PaintTool.Ink;
                float lane = ink ? k * 2.39996f + .36f * (Random() - .5f) : Random() * MathF.Tau;
                float width = ink ? .28f + .56f * ((k * .618034f) % 1) + .16f * Random() : MathF.Sqrt(Random());
                float grain = Random();
                // Let pigment develop gradually so the tip stays diffuse.
                float bloom = Math.Min(1, Math.Max(age, life * .36f) / (.055f + .14f * grain));
                Matter(s, center, sample.Velocity, (float)sample.Time, age * s.Speed, lane, width, grain, push,
                    fade * (.07f + .93f * bloom * bloom * (3 - 2 * bloom)), Color(s, sample.Id * .0035f + lane * .008f));
            }
        }
    }
    // Each shear preserves area. Combining them bends the cloud into folds without
    // concentrating every particle on the original path. The field varies slowly over time.
    static Vector2 Advect(Vector2 p, float t, float travel)
    {
        float amount = .036f + .088f * travel;
        p.X += amount * (.76f * MathF.Sin(12 * p.Y + t) + .20f * MathF.Cos(35 * p.Y - t * .7f));
        p.Y += amount * (.83f * MathF.Cos(14 * p.X - t * .6f) + .21f * MathF.Sin(31 * p.X + t));
        float fold = amount * .42f * MathF.Sin(18 * (p.Y + p.X) + t * .8f);
        p += new Vector2(fold, -fold);
        p.X -= amount * .52f * MathF.Sin(15 * p.Y + t * .9f);
        return p;
    }
    void Matter(PaintStroke s, Vector2 origin, Vector2 velocity, float birth, float age, float lane,
        float width, float grain, float push, float fade, Vector3 color)
    {
        bool ink = s.Tool == PaintTool.Ink;
        float travel = 1 - MathF.Exp(-age * (1.05f + .45f * grain));
        // Neighboring filaments travel through slightly different depths of the current.
        float t = .84f * birth + .52f * age + (.54f + .52f * travel) * MathF.Sin(lane);
        float phase = lane + birth * 1.25f + 1.3f * travel + .65f * MathF.Sin(8 * origin.X + 6 * origin.Y + t);
        var radial = new Vector2(MathF.Cos(phase), MathF.Sin(phase));
        // Start over a broad patch slightly behind the moving hand. After release the
        // gesture's momentum dissipates while the surrounding flow carries the pigment.
        var seed = origin + radial * (width * (.066f + .038f * travel))
            + velocity * (.057f * (1 - MathF.Exp(-age * 3)) - .032f);
        var flow = Advect(seed, t, travel);
        var drift = flow - origin - new Vector2(0, .074f * travel);
        float reach = s.Spread * Concentration(.68f * width, s.Closeness) * (1 + push);
        var pos = origin + drift * reach;
        if (ink)
        {
            // Align wisps with the local flow derivative, independent of the pen direction.
            var dir = Advect(seed + new Vector2(.008f, .004f), t, travel) - flow;
            float stretch = Math.Clamp(dir.Length() * 105, .65f, 2.2f);
            dir = dir.LengthSquared() > 1e-9f ? Vector2.Normalize(dir) : radial;
            float r = (.027f + .018f * travel) * (.72f + .5f * grain) * MathF.Sqrt(s.Size);
            float depth = .5f + .5f * MathF.Sin(22 * flow.Y - 14 * flow.X + phase + t);
            Add(s.Tool, pos, dir, r * (1 + .57f * stretch), r * (1.33f - .33f * stretch), phase + 7 * flow.Y,
                color * (.68f + .32f * depth), fade * (.19f + .27f * depth) * (1 - .46f * travel));
        }
        else
        {
            float radius = (.0012f + .0036f * grain * grain) * s.Size;
            Add(s.Tool, pos, radial, radius * 1.25f, radius, 0, color * (.64f + grain * .36f), fade * .92f);
        }
    }
    void Emit(PaintStroke s, double time, int index, int limit, float push, Vector2? point = null, float life = 0)
    {
        // Re-evaluate the same trajectories from elapsed time, independent of the display frame rate.
        uint seed = (uint)index * 2654435761u;
        float Random() => ((seed = seed * 1664525u + 1013904223u) >> 8) / 16777216f;
        int count = ParticleCount(s, limit);
        // Scale displacements around each point on the path. Keep birth times, colors and seeds stable.
        float spread = s.Spread * (1 + push);
        for (int i = 0; i < count; i++)
        {
            float f = Random() * (s.Points.Count - 1);
            int j = (int)f;
            var origin = point ?? Vector2.Lerp(At(s.Points[j]), At(s.Points[Math.Min(j + 1, s.Points.Count - 1)]), f - j);
            float rate = (.5f + Random() * .55f) * s.Speed;
            double cycles = time * rate * (s.Tool == PaintTool.Fireflies ? .35 : s.Tool == PaintTool.Ripples ? .62 : 1) + Random();
            float age = (float)(cycles - Math.Floor(cycles));
            if (point.HasValue) age = Math.Min(.999f, .035f + life * (.6f + rate * .35f));
            float angle = Random() * MathF.Tau;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            float reach = .08f + .18f * Random();
            float concentration = Concentration(reach / .26f, s.Closeness);
            float range = reach * spread * concentration;
            float radius = (.009f + .012f * Random()) * s.Size;
            var color = Color(s, Random());
            float fade = s.Opacity * MathF.Min(1, (1 - age) * 3) * MathF.Min(1, age * 12);
            if (point.HasValue) fade *= 1 - life * life;
            switch (s.Tool)
            {
                case PaintTool.Ink:
                case PaintTool.Dust:
                    Matter(s, origin, Vector2.Zero, (float)(time - age / rate), age * 1.5f, angle, Random(), Random(), push, fade, color);
                    break;
                case PaintTool.Sparks:
                    var velocity = dir * range * 1.65f;
                    var gravity = new Vector2(0, .19f * spread * concentration);
                    var v = velocity * (1 - .75f * age) + gravity * age;
                    var axis = v.LengthSquared() < .000001f ? dir : Vector2.Normalize(v);
                    Add(s.Tool, origin + velocity * age * (1 - .375f * age) + gravity * age * age / 2,
                        axis, radius * (1.6f - age), radius * .32f, 0, color, fade);
                    break;
                case PaintTool.Fireflies:
                    var drift = dir * range * .5f + new Vector2(.036f * MathF.Sin(angle + 6 * age) * concentration * (1 + push), -age * range);
                    Add(s.Tool, origin + drift, dir, radius * 1.7f, radius * 1.7f, 0, color, fade * (.72f + .28f * MathF.Cos(10 * age + angle)));
                    break;
                case PaintTool.Confetti:
                    float spin = angle + age * 8;
                    var fall = new Vector2(dir.X * age, age * (1.75f * age - 1.25f + .6f * dir.Y));
                    Add(s.Tool, origin + fall * range, new(MathF.Cos(spin), MathF.Sin(spin)),
                        radius * .72f, radius * (.08f + .32f * MathF.Abs(MathF.Cos(2 * spin))), 0, color, fade);
                    break;
                case PaintTool.Stars:
                    float twinkle = radius * (1 + .7f * MathF.Sin(12 * age + angle));
                    Add(s.Tool, origin + dir * range * age, dir, twinkle, twinkle, 0, color, fade);
                    break;
                case PaintTool.Ripples:
                    float r = (.015f + age * .18f * Concentration(age, s.Closeness)) * spread;
                    Add(s.Tool, origin, dir, r, r, Math.Min(.45f, .003f * s.Size / r), color, fade * (1 - age));
                    break;
            }
        }
    }
}
