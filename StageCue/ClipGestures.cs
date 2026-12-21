namespace StageCue;

public partial class Desk
{
    // Internal moves stay on the operator surface. Only Explorer drops use OLE.
    // Once drag threshold is crossed, returning to the start cannot become a click.
    Clip? pressed;
    Point origin, pointer;
    bool dragging, fileHover;
    double lastScroll;
    int insertSlot = -1;
    bool Inside(Point p) => p.X >= 0 && p.Y >= 0 && p.X < Math.Min(Columns * SlotWidth + 5, ClipScroll.ViewportWidth) && p.Y < ClipZone.ActualHeight;
    int IndexAt(Point p)
    {
        if (!Inside(p)) return -1;
        int column = (int)(p.X / SlotWidth), row = (int)((p.Y + ClipScroll.VerticalOffset) / SlotHeight);
        if (column >= Columns) return -1;
        return row * Columns + column;
    }
    static bool Slipped(Point p, Point from) => Math.Abs(p.X - from.X) >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(p.Y - from.Y) >= SystemParameters.MinimumVerticalDragDistance;
    void BeginPointer(Clip clip, Point p)
    {
        CancelPointer();
        if (editing || busy || selected == null || !selected.Clips.Contains(clip)) return;
        pressed = clip; origin = pointer = p;
    }
    void MovePointer(Point p)
    {
        if (pressed == null) return;
        pointer = p;
        if (!dragging && Slipped(p, origin))
        {
            dragging = true;
            ClipZone.Cursor = Cursors.SizeAll;
            Markers();
        }
        if (dragging) PositionMarker(p);
    }
    void EndPointer(Point p)
    {
        if (pressed == null || selected == null) { CancelPointer(); return; }
        var song = selected; var clip = pressed;
        int start = song.Clips.IndexOf(clip);
        bool move = dragging;
        if (move) PositionMarker(p);
        int slot = insertSlot;
        bool click = !move && !Slipped(p, origin) && start >= 0 && IndexAt(p) == start;
        CancelPointer();
        if (editing || busy || song != selected || start < 0) return;
        if (move)
        {
            if (slot < 0 || slot > song.Clips.Count) return;
            int dest = slot > start ? slot - 1 : slot;
            if (dest == start) return;
            song.Clips.RemoveAt(start); song.Clips.Insert(dest, clip);
            Changed(); Reveal(dest);
            Status($"Moved {clip.Name} to {dest + 1:00}   •   Save to keep this order");
        }
        else if (click) Cue(clip);
    }
    void CancelPointer()
    {
        bool changed = dragging;
        pressed = null; dragging = false; fileHover = false; insertSlot = -1;
        if (ClipZone.IsMouseCaptured) ClipZone.ReleaseMouseCapture();
        ClipZone.ClearValue(CursorProperty);
        Insertion.Visibility = Visibility.Collapsed; BoardHint.Text = library ? LibraryHint : Instructions;
        BoardHint.Foreground = BrushOf("Muted");
        if (changed) Markers();
    }
    void PositionMarker(Point p)
    {
        if (selected == null) return;
        int n = selected.Clips.Count;
        if (!Inside(p))
        {
            insertSlot = fileHover ? n : -1;
            Insertion.Visibility = Visibility.Collapsed;
            BoardHint.Text = fileHover ? "Drop to append videos" : "Release outside to cancel";
            return;
        }
        int row = (int)((p.Y + ClipScroll.VerticalOffset) / SlotHeight);
        int col = Math.Clamp((int)(p.X / SlotWidth + .5), 0, Columns);
        int at = row * Columns + col;
        if (at >= n && n > 0) { row = (n - 1) / Columns; col = (n - 1) % Columns + 1; at = n; }
        if (n == 0) at = row = col = 0;
        insertSlot = at;
        Canvas.SetLeft(Insertion, Math.Max(0, col * SlotWidth - 2));
        Canvas.SetTop(Insertion, row * SlotHeight - ClipScroll.VerticalOffset + 4);
        Insertion.Visibility = Visibility.Visible;
        int start = pressed == null ? -1 : selected.Clips.IndexOf(pressed);
        int dest = start >= 0 && at > start ? at - 1 : at;
        BoardHint.Foreground = BrushOf("Mint");
        BoardHint.Text = fileHover ? $"Add at {dest + 1:00}" : $"Move {start + 1:00}  →  {dest + 1:00}    ·    Esc cancels";
    }
    void AutoScroll(double now)
    {
        if (!(dragging || fileHover) || !Inside(pointer) || now - lastScroll < .035) return;
        int dy = pointer.Y < 22 ? -15 : pointer.Y > ClipZone.ActualHeight - 22 ? 15 : 0;
        if (dy == 0) return;
        lastScroll = now;
        ClipScroll.ScrollToVerticalOffset(ClipScroll.VerticalOffset + dy);
    }
    void BoardScroll(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange != 0 && pressed != null && !dragging) CancelPointer();
        FillVisible();
        if (dragging || fileHover) PositionMarker(pointer);
    }
    void BoardWheel(object sender, MouseWheelEventArgs e)
    {
        CancelPointer();
        ClipScroll.ScrollToVerticalOffset(ClipScroll.VerticalOffset - Math.Sign(e.Delta) * SlotHeight);
        e.Handled = true;
    }
    void BoardLost(object sender, MouseEventArgs e) { if (pressed != null && !ClipZone.IsMouseCaptured) CancelPointer(); }
    bool Simulated(MouseEventArgs e) => smoke && e is TestPointer or TestMove;
    Point PointFor(MouseEventArgs e) => smoke && e is TestPointer test ? test.Pos : smoke && e is TestMove move ? move.Pos : e.GetPosition(ClipZone);
    void BoardMove(object sender, MouseEventArgs e)
    {
        if (pressed == null) return;
        if (!Simulated(e) && e.LeftButton != MouseButtonState.Pressed) { CancelPointer(); return; }
        MovePointer(PointFor(e)); e.Handled = true;
    }
    void BoardUp(object sender, MouseButtonEventArgs e)
    {
        if (pressed == null) return;
        e.Handled = true;
        if (!Simulated(e) && (!IsActive || !ClipZone.IsMouseCaptured)) CancelPointer();
        else EndPointer(PointFor(e));
    }
    void VideoOver(object sender, DragEventArgs e)
    {
        e.Handled = true; e.Effects = DragDropEffects.None;
        if (selected == null || importing || busy || editing || !e.Data.GetDataPresent(DataFormats.FileDrop) || !e.AllowedEffects.HasFlag(DragDropEffects.Copy)) return;
        if (pressed != null) CancelPointer();
        fileHover = true; e.Effects = DragDropEffects.Copy;
        pointer = e.GetPosition(ClipZone); PositionMarker(pointer);
    }
    void VideoLeave(object sender, DragEventArgs e) { if (fileHover) CancelPointer(); }
    void VideoDrop(object sender, DragEventArgs e)
    {
        e.Handled = true; e.Effects = DragDropEffects.None;
        var song = selected;
        try
        {
            if (song == null || importing || busy || editing || !e.AllowedEffects.HasFlag(DragDropEffects.Copy)) return;
            fileHover = true; PositionMarker(e.GetPosition(ClipZone));
            int slot = insertSlot;
            var files = DroppedVideos(e.Data);
            if (files.Length == 0) { Status("Drop local MP4, M4V or MOV files"); return; }
            e.Effects = DragDropEffects.Copy;
            Dispatcher.BeginInvoke(new Action(() => Dialog(() => AcceptDrop(song, files, slot))));
        }
        catch (Exception ex) { Status("Drop failed • " + ex.Message); }
        finally { CancelPointer(); }
    }
    static string[] DroppedVideos(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] paths) return [];
        return paths.Where(p => Path.GetExtension(p).ToLowerInvariant() is ".mp4" or ".m4v" or ".mov").ToArray();
    }
    void AcceptDrop(Song song, string[] files, int slot)
    {
        if (selected != song || files.Length == 0) return;
        if (Demo && (!Confirm("Create a working copy of the demo before importing?") || !CopyNow())) return;
        ImportFiles(song, files, false, slot);
    }
}
