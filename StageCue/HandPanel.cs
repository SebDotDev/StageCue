namespace StageCue;

public sealed partial class ReactionEditor
{
    DockPanel cameraPanel = null!, reactionRow = null!;
    Button handTab = null!, startCamera = null!, handBrush = null!;
    readonly ComboBox devices = new() { ToolTip = "Choose a webcam", MaxDropDownHeight = 180 };
    readonly CheckBox mirror = new() { Content = "Mirror", IsChecked = true, Margin = new(10, 0, 10, 0) };
    readonly ComboBox fingers = new() { ItemsSource = new[] { "Index only", "All fingers" }, SelectedIndex = 0, Width = 110 };
    readonly Fingertips tracker = new();
    IHandCamera? camera;
    bool cameraMode, armed;
    string cameraMessage = "";
    int search;
    long lastHand;

    DockPanel BuildCameraBar()
    {
        var row = new DockPanel
        {
            Height = 32, Margin = new(0, 9, 0, 0),
            Resources = new ResourceDictionary { Source = new Uri("/StageCue;component/ChoiceStyles.xaml", UriKind.Relative) }
        };
        startCamera = Btn("Start camera", ToggleCamera);
        startCamera.Width = 116; startCamera.Margin = new(8, 0, 8, 0);
        startCamera.ToolTip = "Track one hand locally. Webcam video is never saved or projected.";
        handBrush = Btn("Start drawing", () =>
        {
            if (armed) PauseHand();
            else if (camera != null)
            {
                armed = true; full = false; EndStroke();
                handBrush.Content = "Pause";
                handBrush.Background = ColorOf("Red");
                handBrush.Foreground = ColorOf("Ink");
            }
        });
        handBrush.Margin = new(0); handBrush.Width = 120;
        handBrush.ToolTip = "Draw with extended fingers. Close your hand to lift the brush.";
        handBrush.IsEnabled = false;
        fingers.SelectionChanged += (_, _) => ResetTracking();
        mirror.Click += (_, _) => ResetTracking();
        foreach (var control in new Control[] { handBrush, mirror, fingers, startCamera })
        {
            DockPanel.SetDock(control, Dock.Right); row.Children.Add(control);
        }
        row.Children.Add(devices);
        return row;
    }
    async void DiscoverCameras()
    {
        int token = ++search;
        cameraMessage = "Looking for webcams…";
        startCamera.IsEnabled = false;
        try
        {
            // Diagnostic windows never enumerate or open physical cameras.
            var choices = Owner is Desk { OffscreenTest: true } ? Array.Empty<CameraChoice>() : await Task.Run(HandCamera.Devices);
            if (search != token || !cameraMode || !IsVisible) return;
            devices.ItemsSource = choices; devices.SelectedIndex = 0;
            startCamera.IsEnabled = choices.Length > 0;
            cameraMessage = choices.Length == 0 ? "No webcam found. Connect a camera and reopen Webcam. You can still draw with the mouse."
                : "Start the camera to preview your fingertips. Your video stays off the screen.";
        }
        catch { cameraMessage = "Could not list webcams. Check Windows camera settings and reopen Webcam."; }
    }
    void ToggleCamera()
    {
        if (camera != null) { StopCamera(); return; }
        if (devices.SelectedItem is not CameraChoice choice || !playing || Owner is Desk { OffscreenTest: true }) return;
        BeginCamera(new HandCamera(choice));
    }
    void BeginCamera(IHandCamera connection)
    {
        FinishAdjustment(); EndStroke();
        if (erasing) ChooseTool(tool);
        camera = connection;
        lastHand = Environment.TickCount64;
        devices.IsEnabled = false;
        startCamera.Content = "Stop camera";
        startCamera.Foreground = ColorOf("Red");
        cameraMessage = "Starting webcam…";
        UndoState();
    }
    void PauseHand()
    {
        if (!armed) return;
        active?.Drawing.Trail.Clear();
        armed = false; EndStroke();
        handBrush.Content = "Start drawing";
        handBrush.Background = ColorOf("Line"); handBrush.Foreground = Brushes.White;
    }
    void ResetTracking()
    {
        PauseHand(); EndStroke(); tracker.Reset();
        if (scene != null) scene.Cursors = null;
    }
    void StopCamera()
    {
        if (camera == null) return;
        camera.Dispose(); camera = null;
        ResetTracking();
        startCamera.Content = "Start camera"; startCamera.Foreground = Brushes.White;
        devices.IsEnabled = true; handBrush.IsEnabled = false;
        cameraMessage = "Camera off. Start the camera to preview your fingertips.";
        UndoState();
    }
    void ReadHand()
    {
        if (camera == null || !playing) return;
        if (camera.Error is string error) { StopCamera(); cameraMessage = error; return; }
        var frame = camera.Take();
        long now = Environment.TickCount64;
        if (frame == null || now - frame.Time > 250)
        {
            if (now - lastHand > 250 && tracker.LastTime != 0)
            {
                ResetTracking(); cameraMessage = "Camera paused. Waiting for a fresh frame…";
            }
            if (now - lastHand > 8000) { StopCamera(); cameraMessage = "No camera frames. Try another camera."; }
            return;
        }
        lastHand = now;
        handBrush.IsEnabled = true;
        TrackHand(frame);
    }
    void TrackHand(HandFrame frame)
    {
        var tips = tracker.Track(frame, fingers.SelectedIndex == 1, mirror.IsChecked == true);
        int n = tips.Count(p => p.HasValue);
        scene!.Cursors = n == 0 ? null : tips;
        string state = armed ? (broadcasting != null ? "DRAWING LIVE" : "Drawing privately") : "Preview only";
        string hint = frame.Points == null ? "Show one hand to the camera."
            : n == 0 ? "Raise your index finger or open your hand."
            : (n == 1 ? "1 fingertip" : $"{n} fingertips") + (!armed ? "   ·   Choose Start drawing to paint."
                : mode == BrushMode.Follow ? "   ·   Close your hand to clear the brush." : "   ·   Close your hand to lift.");
        cameraMessage = full ? "Drawing limit reached. Undo or clear to make room." : $"{state}   ·   {hint}";
        if (!armed || scene.Image == null || active == null) return;
        var art = active.Drawing;
        if (n == 0) { art.End(); return; }
        if (mode == BrushMode.Trail) { TrailInput(tips, scene.Image); return; }
        if (!keepStrokes) { art.Follow(tips, BrushStroke); return; }
        int before = art.Strokes.Count;
        if (!art.Hand(tips, (float)scene.Image.Width / scene.Image.Height, BrushStroke))
        {
            full = true; PauseHand();
        }
        if (before != art.Strokes.Count) RefreshRows();
    }
}
