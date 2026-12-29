using System.Numerics;
namespace StageCue;

public sealed partial class ReactionEditor
{
    // These checks exercise the normal frame consumer without opening a physical camera.
    sealed class TestCamera : IHandCamera
    {
        public string? Error { get; set; }
        public HandFrame? Next;
        public bool Released { get; private set; }
        public void Dispose() => Released = true;
        public HandFrame? Take() { var value = Next; Next = null; return value; }
    }
    internal async Task CheckWebcam(Func<Func<bool>, Task> until, Action<bool, string> check, Action<Surface, SceneFrame> snapshot, Scene live)
    {
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(handTab);
        await until(() => playing && cameraPanel.IsVisible);
        check(camera == null && !armed && !handBrush.IsEnabled && !particleTest.IsChecked!.Value, "Webcam opens disarmed with no device or simulated beat");
        var simulated = new TestCamera();
        devices.ItemsSource = new[] { new CameraChoice("Simulated hand", "test") }; devices.SelectedIndex = 0;
        startCamera.IsEnabled = true;
        BeginCamera(simulated);
        var art = active!.Drawing;
        int before = art.Strokes.Count;
        // Five raised digits. Move the wrist across the frame and curl the fingers to lift.
        void Send(float dx, float dy = 0, bool closed = false, bool missing = false)
        {
            Vector2[] hand = [new(500, 620), new(450, 540), new(395, 480), new(345, 450), new(310, 415),
                new(440, 450), new(421, 388), new(413, 345), new(405, 311),
                new(500, 439), new(500, 361), new(500, 315), new(500, 275),
                new(560, 449), new(570, 381), new(575, 334), new(580, 300),
                new(614, 470), new(635, 420), new(645, 390), new(658, 360)];
            if (closed) for (int i = 4; i <= 20; i += 4) hand[i] = hand[i - 3];
            for (int i = 0; i < 21; i++) hand[i] += new Vector2(dx, dy);
            simulated.Next = new(missing ? null : hand, 1000, 720, Environment.TickCount64);
            ReadHand();
        }
        Send(0); Send(0);
        check(scene!.Cursors?.Count(p => p.HasValue) == 1 && scene.Cursors[1]?.X > .5 && art.Strokes.Count == before,
            "index-only mirror previews one cursor without marking the scene");
        fingers.SelectedIndex = 1;
        Send(0); Send(0);
        check(scene.Cursors?.Count(p => p.HasValue) == 5 && live.Cursors == null, "five open fingers preview privately");
        Click(broadcast); Click(handBrush); Send(0); Send(35);
        check(live.Draft?.Visible.Count == before + 5 && art.Strokes.Count == before &&
            art.Visible.Skip(before).Select(s => s.Points.Single()).SequenceEqual(scene.Cursors!.Select(t => t!.Value)),
            "five temporary brushes replace their previous positions together on air");
        Send(0, closed: true);
        check(live.Draft?.Visible.Count == before && !art.Painting, "closing the hand clears only the temporary brushes");
        Send(0); Send(0); Click(handBrush);
        check(art.Visible.Count == before && !armed, "pausing clears temporary fingertip marks");
        Click(trailButton); Click(tools[PaintTool.Dust]); Click(handBrush);
        Send(0); Send(-35);
        check(art.Trail.Down && art.Trail.Samples.Count >= 5 && art.Trail.Samples.All(s => s.Brush.Tool == PaintTool.Dust)
            && live.Draft?.Trail == art.Trail && live.Cursors == null, "five fingertips emit dust with private cursors");
        Send(0, closed: true);
        check(!art.Trail.Down && art.Trail.Samples.Count > 0 && art.Strokes.Count == before, "closing the hand leaves only the fading trail");
        Click(handBrush);
        check(!armed && art.Trail.Samples.Count == 0, "pausing clears all fingertip trails");
        Click(broadcast); Click(keepButton);
        Click(tools[PaintTool.Neon]); Click(swatches[0]); Click(handBrush);
        for (int i = 0; i < 45; i++) Send(190 - i * 9, 40 + 70 * MathF.Sin(.14f * i));
        check(art.Strokes.Count == before + 5 && art.Strokes.Skip(before).All(s => s.Points.Count > 30) &&
            live.Draft == null && live.Clip.Drawing == null, "five independent paths are drawn in one continuous private gesture");
        await until(() => scene.Frame.Drawing != null && canvasNote.Text.Contains("5 fingertips"));
        snapshot(canvas, scene.Frame);
        Send(0, closed: true);
        check(!art.Painting && scene.Cursors == null, "closing the hand lifts all brushes");
        Click(undo);
        check(art.Strokes.Count == before && !armed, "one undo removes the entire five-finger gesture and pauses drawing");
        fingers.SelectedIndex = 0; Click(handBrush);
        Send(0); Send(0); Send(-5); Send(0, missing: true); Send(20); Send(20);
        check(art.Strokes.Count == before + 2, "lost tracking never joins distant paths");
        Click(undo); Click(undo);
        Click(broadcast); Click(handBrush); Send(0); Send(5);
        check(live.Draft?.Strokes.Count == before + 1 && live.Cursors == null, "only intentional hand strokes reach Draw live");
        Click(undo); Click(drawTab);
        check(camera == null && simulated.Released && !armed && live.Draft == null && art.Strokes.Count == before,
            "leaving Webcam releases capture, cursors and live drawing");
    }
}
