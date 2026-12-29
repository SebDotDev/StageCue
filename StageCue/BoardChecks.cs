namespace StageCue;

public partial class Desk
{
    // Send WPF routed events entirely inside the test window. Supply view-relative
    // positions without touching the physical pointer, foreground, or mouse capture.
    sealed class TestPointer(Point position, RoutedEvent ev, int clicks = 1) : MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
    {
        public int Clicks => clicks;
        public readonly Point Pos = position;
        public void Send(UIElement element) { RoutedEvent = ev; element.RaiseEvent(this); }
    }
    sealed class TestMove(Point position) : MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { public readonly Point Pos = position; }
    async Task BoardChecks(string path, Action<bool, string> check, Func<Func<bool>, Task> until)
    {
        var scratch = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "panel-" + Guid.NewGuid().ToString("N"));
        var original = StageCue.Show.Load(Program.Demo);
        try
        {
            Load(StageCue.Show.Load(original.CopyTo(scratch)), true);
            await until(() => transport.Live != null && transport.Standby?.Ready == true && tiles.Count == 8 && tiles.Values.All(t => t.Still.Source != null));
            var live = transport.Live!;
            var next = transport.Standby;
            var song = show.Songs.First(); var other = show.Songs[1];
            var order = song.Clips.ToArray();
            check(tiles.Values.Select(t => t.Clip).SequenceEqual(order) && tiles[0].State.Text == "● LIVE" && tiles[1].State.Text == "NEXT", "8 decoded song tiles with live and next markers");
            check(ClipScroll.ViewportHeight >= 2 * SlotHeight - 1 && ClipScroll.ViewportWidth >= 4 * SlotWidth - 1, "two complete thumbnail rows at laptop size");
            void SelectSong(int i)
            {
                var row = (DockPanel)Setlist.Children[i];
                ((Button)row.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            SelectSong(1);
            await until(() => tiles.Count == 2 && tiles.Values.All(t => t.Still.Source != null));
            check(tiles.Values.All(t => other.Clips.Contains(t.Clip)) && selected == other, "song selection shows only its assigned clips");
            check(transport.Live == live && transport.Standby == next && !transport.Waiting && !transport.Mixing && audio.PlayingFile == null && !audio.Capturing, "browsing leaves both decks and audio unchanged");
            SelectSong(0);
            await until(() => tiles.Count == 8 && tiles.Values.All(t => t.Still.Source != null));
            await Task.Delay(160);
            Point Pt(int i, double x = .5) => new((i % Columns + x) * SlotWidth, (i / Columns + .4) * SlotHeight - ClipScroll.VerticalOffset);
            void Down(int i, int clicks = 1)
            {
                new TestPointer(Pt(i), Mouse.MouseDownEvent, clicks).Send(tiles[i].Still);
                if (pressed != song.Clips[i]) throw new Exception("Pointer press did not reach tile " + i);
            }
            void Move(Point p) => ClipZone.RaiseEvent(new TestMove(p) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
            void Up(Point p) => new TestPointer(p, UIElement.PreviewMouseLeftButtonUpEvent).Send(ClipZone);
            void Click(int i) { Down(i); Up(Pt(i)); }
            void Wheel() => ClipZone.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            void Drag(int i, Point target) { Down(i); Move(target); Up(target); }
            bool Clean() => transport.Live == live && !transport.Waiting && !transport.Mixing && pressed == null;
            void Unchanged(string reason) => check(Clean() && song.Clips.SequenceEqual(order) && transport.Standby == next, reason);
            Down(3); Move(Pt(0, .2));
            check(dragging && insertSlot == 0 && Insertion.Visibility == Visibility.Visible && BoardHint.Text.Contains("04"), "visible insertion bar + move status");
            await Task.Delay(80);
            Snapshot(Path.ChangeExtension(path, "drag.png"));
            RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Up(Pt(3)); Unchanged("Escape cancels without triggering");
            Down(2); Move(Pt(4)); Move(Pt(2)); Up(Pt(2)); Unchanged("drag back to start does not click");
            Drag(2, new Point(-1, 10)); Unchanged("drop outside cancels");
            Down(3); Wheel(); Up(Pt(3)); Unchanged("scroll cancels pending click");
            Down(4); Up(Pt(6)); Unchanged("large release displacement cancels without move event");
            Down(1); Move(Pt(7)); ClipZone.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
            Up(Pt(1)); Unchanged("lost capture cancels without firing");
            Down(3); Move(Pt(2));
            check(overlay == order[2] && OverlayTarget.IsVisible && OverlayStill.Source != null &&
                !Insertion.IsVisible && insertSlot < 0, "center hover previews an overlay instead of a move");
            Snapshot(Path.ChangeExtension(path, "overlay.png"));
            Move(Pt(2, .12));
            check(overlay == null && Insertion.IsVisible && !OverlayTarget.IsVisible, "leaving center restores reorder marker");
            Move(Pt(2)); CancelPointer(); Up(Pt(2));
            check(order[2].Layers.Count == 0 && !OverlayTarget.IsVisible, "cancel clears overlay without changing target");
            Drag(3, Pt(2));
            Unchanged("overlay preserves running order, live deck and standby");
            check(order[2].Layers.Single() == Layer.FromClip(order[3]) && order[3].Layers.Count == 0,
                "center drop copies only the original video at half opacity");
            var menu = OverlayMenu(tiles[2].Frame, order[2]);
            var group = menu.Items.OfType<MenuItem>().Single(m => m.Header is TextBlock name && name.Text == other.Name);
            ((MenuItem)group.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(order[2].Layers.Last().File == other.Clips[0].File && selected == song, "add overlay from another song without browsing");
            Drag(5, Pt(2)); Drag(6, Pt(2));
            check(order[2].Layers.Count == Layer.Limit && order[2].Layers.Last().File == order[5].File &&
                song.Clips.SequenceEqual(order) && Clean(), "reject a fourth overlay without moving or cueing");
            Drag(3, Pt(1));
            await until(() => transport.Standby?.Ready == true);
            check(Clean() && transport.Standby != next && transport.Standby!.Current, "adding to Next reloads the complete scene");
            Drag(1, Pt(0));
            check(Clean() && !live.Current && live.Clip.Layers.Single().File == order[1].File, "drop on Live waits for a retake");
            SaveItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(!dirty, "File menu Save writes the working copy");
            check(StageCue.Show.Load(show.Manifest).Cues.ElementAt(2).Layers.SequenceEqual(order[2].Layers), "overlay drop persists in original order");
            foreach (var item in order) item.Layers = [];
            Changed();
            Drag(1, Pt(7, .9));
            await until(() => transport.Standby?.Ready == true);
            check(Clean() && song.Clips.Last() == order[1] && transport.Standby?.Clip == order[2] && show.Next(live.Clip) == order[2], "drag forward to end refreshes preloaded Next without replacing live");
            Drag(7, Pt(1, .15));
            await until(() => transport.Standby?.Ready == true);
            check(Clean() && song.Clips.SequenceEqual(order) && transport.Standby?.Clip == order[1], "backward drop restores order and standby");
            Drag(0, Pt(3, .8));
            await until(() => transport.Standby?.Ready == true);
            check(Clean() && song.Clips[3] == live.Clip && transport.Standby?.Clip == order[4], "moving the live clip preserves playback and updates its successor");
            Drag(3, Pt(7, .95)); await until(() => transport.Standby?.Ready == true);
            check(Clean() && transport.Standby?.Clip == other.Clips.First(), "last clip preloads across songs");
            Drag(7, Pt(0, .1)); await until(() => transport.Standby?.Ready == true);
            show.Bind(null, new("Key Z", Command.Cue, order[4].Id));
            show.Bind(null, new("Ch 1  Note 51", Command.Cue, order[2].Id));
            Drag(4, Pt(1, .1)); await until(() => transport.Standby?.Ready == true);
            SaveNow();
            var saved = StageCue.Show.Load(show.Manifest);
            check(song.Clips.Select(c => c.Id).SequenceEqual(saved.Songs[0].Clips.Select(c => c.Id)) && saved.Bindings.SequenceEqual(show.Bindings) &&
                saved.Resolve(Inputs.Route(saved, "Key Z", false)!, null)?.Id == order[4].Id && saved.Resolve(Inputs.Route(saved, "Ch 1  Note 51", false)!, null)?.Id == order[2].Id, "drag order and stable keyboard + MIDI targets survive save/reopen");
            Duration.Value = .45;
            tiles[1].Draw.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PadBrush.SelectedItem = PaintTool.Neon;
            PadInput(PaintAction.Start, 200, 150, 800, 450);
            PadInput(PaintAction.End, 600, 300, 800, 450);
            check(live.Draft == null && transport.Live == live && order[4].Drawing?.Count == 1, "private Neon Keep waits for Take live");
            PadTake.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await until(() => transport.Live?.Clip == order[4] && transport.Standby?.Ready == true);
            check(transport.Live!.Frame.Drawing != null && padClip == null, "Take live carries the kept drawing and dismisses the pad");
            order[4].Drawing = null;
            await until(() => transport.Live.Frame.Drawing == null);
            check(transport.Standby?.Clip == song.Clips[2], "global Next follows reordered cards");
            QuickDraw.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PadBrush.SelectedItem = PaintTool.Ink;
            PadInput(PaintAction.Start, 200, 200, 800, 450);
            PadInput(PaintAction.End, 400, 250, 800, 450);
            var outgoing = transport.Live!;
            var trail = padDraft!.Trail;
            await until(() => outgoing.Frame.Drawing != null && trail.Samples.Count > 0);
            Click(6);
            new TestPointer(Pt(6), Mouse.MouseDownEvent, 2).Send(tiles[6].Still);
            check(pressed == null && padClip == null && outgoing.Draft == null && trail.Samples.Count == 0 &&
                !DrawPad.IsVisible && NextView.IsVisible && Go.IsVisible, "double-click takes a scene once and immediately clears live Draw");
            Up(Pt(6));
            await until(() => transport.Mixing && transport.B > 0);
            check(outgoing.Frame.Drawing == null && transport.NextFrame.Drawing == null, "neither side of the mix carries the temporary trail");
            check(transport.A > 0 && transport.Standby?.Clip == song.Clips[6] && transport.Blend < 1, "thumbnail click runs configured crossfade to a nonadjacent clip");
            await until(() => transport.Live?.Clip == song.Clips[6] && transport.Standby?.Ready == true);
            ThroughBlack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Blackout(this, new());
            await until(() => transport.Master == 0);
            tiles[3].Draw.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Down(3); CancelPointer(); Up(Pt(3));
            check(padClip == song.Clips[3] && privateInk != null, "cancelled first press leaves private Draw alone");
            Down(3, 2); Up(Pt(3));
            check(padClip == null && privateInk == null && !PadOptions.IsVisible && NextView.IsVisible,
                "the second click can still cue and dismiss private Draw after a cancelled first press");
            await until(() => transport.Mixing && transport.Blend > .52);
            check(transport.A == 0 && transport.Master == 0 && transport.Standby?.Clip == song.Clips[3], "thumbnail dip through black respects blackout");
            await until(() => transport.Live?.Clip == song.Clips[3] && transport.Standby?.Ready == true);
            live = transport.Live!; next = transport.Standby;
            var missing = new Clip { Name = "Offline", File = "Media/disconnected.mp4" };
            song.Clips.Add(missing); RenderList();
            await until(() => tiles[8].Missing);
            Reveal(8); await until(() => ClipScroll.VerticalOffset > 0);
            Click(8);
            check(Clean() && transport.Standby == next && tiles[8].State.Text == "MISSING", "missing thumbnail cannot replace a live source");
            song.Clips.Remove(missing);
            var empty = new Song { Name = "New song" };
            show.Songs.Add(empty); Browse(empty);
            check(tiles.Count == 0 && EmptyText.Text.Contains("Drop") && Clean(), "empty song drop prompt with no cue");
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, new[] { original.PathOf(order[0].File), "unsupported.pdf", original.PathOf(order[1].File) });
            var files = DroppedVideos(data);
            AcceptDrop(empty, files, 0);
            check(files.Length == 2 && empty.Clips.Count == 2 && empty.Clips[0].Id != order[0].Id && empty.Clips.All(c => File.Exists(show.PathOf(c.File))) && Clean(), "Explorer file data filters, copies and assigns to the empty selected song");
            ImportFiles(empty, [original.PathOf(order[2].File)], false, 1);
            check(empty.Clips[1].File.Contains("Sun Circuit") && Clean(), "picker import path shares selected-song insertion");
            for (int i = 0; i < 241; i++) empty.Clips.Add(new Clip { Name = "Repeat " + i, File = empty.Clips[i % 2].File });
            RenderList(); await until(() => ClipScroll.ScrollableHeight > 3000);
            Wheel(); await until(() => ClipScroll.VerticalOffset > 0);
            check(Clean() && tiles.Count <= 20, "244 clips use bounded visible rows and wheel scrolling");
            var firstVisible = tiles.Keys.First(i => Pt(i).Y > 0 && Pt(i).Y < 200);
            var dragged = empty.Clips[firstVisible];
            BeginPointer(dragged, Pt(firstVisible)); MovePointer(new(200, ClipZone.ActualHeight - 3));
            var offset = ClipScroll.VerticalOffset;
            await until(() => ClipScroll.VerticalOffset > offset + 5);
            CancelPointer();
            check(Clean() && empty.Clips[firstVisible] == dragged, "edge auto-scroll + cancel does not move or take a clip");
            Reveal(empty.Clips.Count - 1);
            await until(() => tiles.ContainsKey(243) && tiles[243].Still.Source != null);
            check(Clean() && tiles.Count < 20, "last clip reachable with decoded thumbnail");
        }
        finally
        {
            Load(original, true);
            // Release readers before removing the temporary show this test created.
            for (int i = 0; i < 30 && Directory.Exists(scratch); i++)
            {
                await Task.Delay(90);
                try { Directory.Delete(scratch, true); } catch (IOException) when (i < 29) { }
            }
        }
    }
}
