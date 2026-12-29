using Microsoft.ML.OnnxRuntime;
using System.Numerics;
namespace StageCue;

// One palm per frame. Both networks run on the CPU, off the render and audio threads.
internal sealed class HandModel : IDisposable
{
    readonly InferenceSession palms, joints;
    readonly float[] small = new float[192 * 192 * 3], large = new float[224 * 224 * 3];

    public HandModel()
    {
        using var options = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 };
        InferenceSession Load(string model)
        {
            using var stream = typeof(HandModel).Assembly.GetManifestResourceStream(
                $"StageCue.Models.{model}_mediapipe_2023feb.onnx") ?? throw new InvalidDataException("Missing hand model.");
            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            return new(data, options);
        }
        palms = Load("palm_detection");
        try { joints = Load("handpose_estimation"); }
        catch { palms.Dispose(); throw; }
    }
    public void Dispose() { palms.Dispose(); joints.Dispose(); }

    readonly record struct Crop(Vector2 Center, Vector2 Right, Vector2 Down, float Side)
    {
        public Vector2 Map(float x, float y) => Center + (Right * x + Down * y) * Side;
    }

    public Vector2[]? Detect(byte[] bgra, int width, int height)
    {
        if (width < 2 || height < 2 || (long)width * height * 4 > bgra.Length) return null;
        var full = new Crop(new(width * .5f, height * .5f), Vector2.UnitX, Vector2.UnitY, Math.Max(width, height));
        Sample(bgra, width, height, full, 192, small);
        using var detections = Run(palms, 192, small);
        var boxes = detections[0].GetTensorDataAsSpan<float>();
        var scores = detections[1].GetTensorDataAsSpan<float>();
        int best = 0;
        for (int i = 1; i < scores.Length; i++)
            if (scores[i] > scores[best]) best = i;
        if (scores[best] < .4f) return null; // Logit for approximately 60% probability.
        // The 192px palm network uses two anchors per cell at stride 8 and six at stride 16.
        bool fine = best < 1152;
        int grid = fine ? 24 : 12, cell = fine ? best / 2 : (best - 1152) / 6;
        var anchor = new Vector2(cell % grid + .5f, cell / grid + .5f) / grid - new Vector2(.5f);
        Span<Vector2> palm = stackalloc Vector2[7];
        for (int i = 0; i < palm.Length; i++)
        {
            int k = best * 18 + 4 + 2 * i;
            palm[i] = full.Map(anchor.X + boxes[k] / 192, anchor.Y + boxes[k + 1] / 192);
        }

        // Rotate the wrist-to-middle-knuckle axis upright and leave space for extended fingers.
        var down = Vector2.Normalize(palm[0] - palm[2]);
        var right = new Vector2(down.Y, -down.X);
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var point in palm)
        {
            var p = new Vector2(Vector2.Dot(point, right), Vector2.Dot(point, down));
            min = Vector2.Min(p, min); max = Vector2.Max(p, max);
        }
        var span = max - min;
        float side = 3 * Math.Max(span.X, span.Y);
        if (!float.IsFinite(side) || side < 24) return null;
        var center = (min + max) * .5f - new Vector2(0, .4f * span.Y);
        var crop = new Crop(right * center.X + down * center.Y, right, down, side);
        Sample(bgra, width, height, crop, 224, large);
        using var result = Run(joints, 224, large);
        if (result[1].GetTensorDataAsSpan<float>()[0] < .7f) return null;
        var coords = result[0].GetTensorDataAsSpan<float>();
        var points = new Vector2[21];
        for (int i = 0; i < points.Length; i++)
            points[i] = crop.Map(coords[3 * i] / 224 - .5f, coords[3 * i + 1] / 224 - .5f);
        return points;
    }

    static IDisposableReadOnlyCollection<OrtValue> Run(InferenceSession session, int size, float[] data)
    {
        using var image = OrtValue.CreateTensorValueFromMemory(data, [1, size, size, 3]);
        using var options = new RunOptions();
        return session.Run(options, session.InputNames, [image], session.OutputNames);
    }

    // Bilinear BGRA to normalized RGB. The out-of-image part of the square is black.
    static void Sample(byte[] data, int width, int height, Crop crop, int size, float[] rgb)
    {
        int k = 0, row = width * 4;
        for (int y = 0; y < size; y++)
        {
            var p = crop.Map(.5f / size - .5f, (y + .5f) / size - .5f) - new Vector2(.5f);
            var step = crop.Right * (crop.Side / size);
            for (int x = 0; x < size; x++, p += step)
            {
                if (p.X < 0 || p.X >= width - 1 || p.Y < 0 || p.Y >= height - 1)
                {
                    rgb[k++] = 0; rgb[k++] = 0; rgb[k++] = 0;
                    continue;
                }
                int offset = (int)p.Y * row + (int)p.X * 4;
                float dx = p.X - (int)p.X, dy = p.Y - (int)p.Y;
                for (int i = offset + 2; i >= offset; i--)
                {
                    float a = data[i] + dx * (data[i + 4] - data[i]);
                    float b = data[i + row] + dx * (data[i + row + 4] - data[i + row]);
                    rgb[k++] = (a + dy * (b - a)) / 255;
                }
            }
        }
    }
}
