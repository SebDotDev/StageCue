using System.Globalization;
using System.Windows.Media.Imaging;
namespace StageCue;

public partial class Desk
{
    MidnightOverlay? midnight;

    void ToggleMidnight(object sender, RoutedEventArgs e)
    {
        if (midnight != null) { ClearMidnight(); Status("Midnight overlay off"); return; }
        Try(() =>
        {
            midnight = new(mixer, DateTimeOffset.UtcNow);
            MidnightButton.Content = "Stop countdown";
            MidnightButton.Foreground = BrushOf("Gold");
            Status("Counting to midnight in Mauritius • UTC+4 • all live scenes");
            UpdateMidnight();
        });
    }

    void ClearMidnight()
    {
        midnight?.Dispose();
        midnight = null;
        MidnightButton.Content = "Count to midnight";
        MidnightButton.Foreground = new SolidColorBrush(Color.FromRgb(242, 223, 255));
    }

    void UpdateMidnight()
    {
        if (midnight == null) return;
        try
        {
            midnight.Update(DateTimeOffset.UtcNow);
            if (midnight.Seconds == 0 && (string)MidnightButton.Content != "End party")
            {
                MidnightButton.Content = "End party";
                Status("Happy New Year! • End party clears the celebration");
            }
        }
        catch (Exception ex)
        {
            // An overlay failure must not stop the rest of the show.
            ClearMidnight();
            Status("Midnight overlay stopped • " + ex.Message);
        }
    }
}

// One instance per activation. The target is fixed even when the desk changes songs or shows.
public sealed class MidnightOverlay : IDisposable
{
    const int Width = 1600, Height = 900;
    readonly Mixer mixer;
    readonly RenderTargetBitmap bitmap = new(Width, Height, 96, 96, PixelFormats.Pbgra32);
    readonly byte[] pixels = new byte[Width * Height * 4];
    internal DateTimeOffset Target { get; }
    internal Texture Title { get; }
    internal Texture Festive { get; }
    internal int Seconds { get; private set; } = -1;
    internal float Scale { get; private set; } = 1;

    internal MidnightOverlay(Mixer mixer, DateTimeOffset now)
    {
        this.mixer = mixer;
        var mauritius = now.ToOffset(TimeSpan.FromHours(4));
        Target = new DateTimeOffset(mauritius.Date.AddDays(1), mauritius.Offset);
        Title = new(mixer, Width, Height);
        try { Festive = new(mixer, Width, Height, true); }
        catch { Title.Dispose(); throw; }
    }

    internal void Update(DateTimeOffset now)
    {
        double time = (now - Target).TotalSeconds;
        // Latch the celebration. A wall-clock correction cannot restart the count.
        if (Seconds == 0) time = Math.Max(0, time);
        int left = (int)Math.Ceiling(Math.Max(0, -time));
        if (Seconds != left)
        {
            Seconds = left;
            DrawTitle();
        }
        Scale = left switch
        {
            0 => 1 + .035f * MathF.Sin((float)time * MathF.Tau / 1.6f) + .16f * MathF.Exp(-6 * (float)time),
            <= 10 => 1 + .23f * MathF.Exp(-5 * (float)(left + time)),
            _ => 1
        };
        mixer.Celebrate(Festive, time, left);
    }

    void DrawTitle()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var gold = new LinearGradientBrush(Color.FromRgb(255, 249, 206), Color.FromRgb(255, 179, 58), 90);
            var pearl = new LinearGradientBrush(Colors.White, Color.FromRgb(198, 136, 255), 90);
            pearl.GradientStops.Add(new(Colors.White, .42));
            var violet = new SolidColorBrush(Color.FromRgb(50, 8, 93));
            var edge = new Pen(violet, 9) { LineJoin = PenLineJoin.Round };
            var haze = new RadialGradientBrush(Color.FromArgb(202, 29, 3, 67), Color.FromArgb(0, 65, 8, 112));
            haze.GradientStops.Add(new(Color.FromArgb(145, 65, 8, 112), .53));
            dc.DrawEllipse(haze, null, new(800, 450), 797, Seconds == 0 ? 440 : 355);

            void Text(string value, double x, double y, double size, Brush fill, double maxWidth, bool heavy = true)
            {
                var type = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                    heavy ? FontWeights.Black : FontWeights.Bold, FontStretches.Normal);
                var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, size, fill, 1);
                var geometry = text.BuildGeometry(new Point());
                var rect = geometry.Bounds;
                double k = Math.Min(1, maxWidth / rect.Width);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(k, k));
                dc.PushTransform(new TranslateTransform(-rect.X - rect.Width / 2, -rect.Y - rect.Height / 2));
                dc.DrawGeometry(null, edge, geometry);
                dc.DrawGeometry(fill, null, geometry);
                dc.Pop(); dc.Pop(); dc.Pop();
            }

            void Mauritius(double y)
            {
                Text("M A U R I T I U S", 800, y, 42, gold, 410, false);
                var line = new Pen(gold, 3);
                foreach (int side in new[] { -1, 1 })
                {
                    double x = 800 + side * 223;
                    dc.DrawLine(line, new(x, y), new(x + side * 142, y));
                    dc.PushTransform(new RotateTransform(45, x, y));
                    dc.DrawRectangle(gold, null, new(x - 6, y - 6, 12, 12));
                    dc.Pop();
                }
            }

            if (Seconds == 0)
            {
                Text("HAPPY NEW YEAR!", 800, 278, 168, gold, 1300);
                Text(Target.Year.ToString(CultureInfo.InvariantCulture), 800, 505, 354, pearl, 990);
                Mauritius(716);
            }
            else if (Seconds <= 10)
            {
                Text(Seconds.ToString(CultureInfo.InvariantCulture), 800, 450, 545, pearl, 950);
            }
            else
            {
                Mauritius(263);
                int[] values = [Seconds / 3600, Seconds / 60 % 60, Seconds % 60];
                string[] labels = ["H O U R S", "M I N U T E S", "S E C O N D S"];
                for (int i = 0; i < 3; i++)
                {
                    int x = 376 + 424 * i;
                    Text(values[i].ToString("00", CultureInfo.InvariantCulture), x, 443, 279, pearl, 358);
                    Text(labels[i], x, 608, 34, Brushes.White, 300, false);
                    if (i < 2) foreach (int y in new[] { 405, 481 })
                        dc.DrawEllipse(gold, new Pen(violet, 3), new(x + 212, y), 17, 17);
                }
            }
        }
        bitmap.Clear();
        bitmap.Render(visual);
        bitmap.CopyPixels(pixels, Width * 4, 0);
        Title.Upload(pixels);
    }

    public void Dispose() { Festive.Dispose(); Title.Dispose(); }
}
