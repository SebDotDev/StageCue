namespace StageCue;

public partial class Desk
{
    ResultClip? heldResult;
    Point resultStart;
    bool resultDrag;
    Song? resultSong;
    int resultSlot;
    DockPanel? overRow;
    Point ResultPoint(MouseEventArgs e) => smoke && e is TestPointer p ? p.Pos : smoke && e is TestMove m ? m.Pos : e.GetPosition(Workspace);
    void PressResult(ResultClip x, Border card, MouseButtonEventArgs e)
    {
        if (e.Handled || e.ClickCount != 1 || !library || importing || busy || editing || (!IsActive && !Simulated(e))) return;
        if (e.OriginalSource is DependencyObject child && IsChildOfButton(child, card)) return;
        e.Handled = true; CancelResult(); CancelPointer();
        heldResult = x; resultStart = ResultPoint(e);
        if (!Simulated(e) && !Workspace.CaptureMouse()) CancelResult();
    }
    void ClearRow()
    {
        if (overRow != null) { overRow.ClearValue(Panel.BackgroundProperty); overRow = null; }
    }
    void CancelResult()
    {
        if (heldResult == null) return;
        if (resultViews.TryGetValue(heldResult.Key, out var view)) view.Opacity = 1;
        heldResult = null; resultDrag = false; resultSong = null; resultSlot = -1;
        ClearRow();
        if (Workspace.IsMouseCaptured) Workspace.ReleaseMouseCapture();
        Workspace.ClearValue(CursorProperty); CancelPointer();
    }
    void ResultLost(object sender, MouseEventArgs e) { if (!Workspace.IsMouseCaptured) CancelResult(); }
    void ResultMove(object sender, MouseEventArgs e)
    {
        if (heldResult == null) return;
        if (!Simulated(e) && e.LeftButton != MouseButtonState.Pressed) { CancelResult(); return; }
        e.Handled = true; LocateDrop(ResultPoint(e));
    }
    void LocateDrop(Point p)
    {
        if (heldResult == null) return;
        if (!resultDrag && !Slipped(p, resultStart)) return;
        resultDrag = true; resultSong = null; resultSlot = -1; ClearRow();
        if (resultViews.TryGetValue(heldResult.Key, out var view)) view.Opacity = .5;
        pointer = Workspace.TranslatePoint(p, ClipZone);
        Workspace.Cursor = Cursors.SizeAll;
        if (selected != null && Inside(pointer))
        {
            fileHover = true; PositionMarker(pointer); resultSong = selected; resultSlot = insertSlot;
            BoardHint.Text = $"Drop at {resultSlot + 1:00}    •    Esc cancels";
            return;
        }
        fileHover = false; Insertion.Visibility = Visibility.Collapsed;
        var hit = Workspace.InputHitTest(p) as DependencyObject;
        while (hit is Visual && hit != Workspace)
        {
            if (hit is DockPanel row && row.Parent == Setlist)
            {
                var i = Setlist.Children.IndexOf(row);
                if (i >= 0 && i < show.Songs.Count)
                {
                    overRow = row; overRow.Background = BrushOf("Mint");
                    resultSong = show.Songs[i]; resultSlot = resultSong.Clips.Count;
                    BoardHint.Text = $"Append to song {i + 1:00}   •   {resultSong.Name}";
                    BoardHint.Foreground = BrushOf("Mint"); return;
                }
            }
            hit = VisualTreeHelper.GetParent(hit);
        }
        BoardHint.Text = "Drop on a song or between clips   ·   Esc cancels";
    }
    void ResultUp(object sender, MouseButtonEventArgs e)
    {
        if (heldResult == null) return;
        e.Handled = true;
        if (!Simulated(e) && (!IsActive || !Workspace.IsMouseCaptured)) { CancelResult(); return; }
        var x = heldResult;
        var p = ResultPoint(e); LocateDrop(p);
        var dest = resultSong; int at = resultSlot;
        bool drag = resultDrag;
        CancelResult();
        if (drag)
        {
            if (dest != null && at >= 0) _ = Acquire(x, dest, at);
            else Status("Drop cancelled • no clip added");
        }
        else if (resultViews.TryGetValue(x.Key, out var card) && new Rect(card.RenderSize).Contains(Workspace.TranslatePoint(p, card))) _ = Acquire(x);
    }
}
