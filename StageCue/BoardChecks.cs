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
    async Task CheckBank(string path, Action<bool, string> check, Func<Func<bool>, Task> until)
    {
        var live = transport.Live;
        var next = transport.Standby;
        var order = show.Songs.SelectMany(s => s.Clips).ToArray();
        check(SetScroll.IsVisible && !BankGallery.IsVisible && TrackToggle.IsChecked == false &&
            BankTotal.Text == order.Length.ToString(), "only the setlist starts expanded, with whole-show bank count");
        SetToggle.IsChecked = false;
        UpdateLayout();
        check(!SetScroll.IsVisible && SetPanel.ActualHeight < 60 &&
            BackingPanel.TranslatePoint(default, SetPanel).Y < 135, "all three headers collapse to the top");
        TrackToggle.IsChecked = BankToggle.IsChecked = true;
        SetToggle.IsChecked = true;
        await until(() => bankCards.Count == order.Length && bankCards.Values.All(t => t.Still.Source != null));
        Squares.IsChecked = true; RefreshBank(true);
        await until(() => bankCards.Count == 10 && bankCards.Values.All(t => t.Still.Source != null));
        var thumb = bankCards[1];
        thumb.Button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
        await until(() => HoverSurface.Frames >= 2 && hoverScene?.Position > 0);
        check(HoverPanel.IsVisible && hoverItem?.Clip == order[1] && bankSelection == null && transport.Live == live &&
            transport.Standby == next && BankColumns == 6, "hover alone plays a private floating preview in the compact grid");
        Snapshot(Path.ChangeExtension(path, "hover.png"), preview: HoverSurface, picture: hoverScene!.Frame);
        thumb.Button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
        check(hoverScene == null && !HoverPanel.IsVisible, "moving away dismisses the hover preview");
        Squares.IsChecked = false; RefreshBank(true);
        await until(() => bankCards.Values.All(t => t.Still.Source != null));
        bankCards[8].Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await until(() => BankSurface.Frames >= 2 && BankTake.IsEnabled && bankPreview?.Position > 0);
        Snapshot(Path.ChangeExtension(path, "bank.png"), preview: BankSurface, picture: bankPreview!.Frame);
        check(SetScroll.ViewportHeight >= 53 && BankScroll.ViewportHeight >= SlotHeight * 4 - 1 &&
            BankScroll.ViewportWidth >= Columns * SlotWidth - 1 && TrackToggle.IsChecked == true,
            $"all sections fit with four rows of clips ({SetScroll.ViewportHeight}, {BankScroll.ViewportWidth}x{BankScroll.ViewportHeight})");
        check(bankItems.Select(b => b.Clip).SequenceEqual(order) && bankPreview.Clip == order[8] &&
            transport.Live == live && transport.Standby == next && !dirty && !transport.Waiting && !transport.Mixing,
            "private preview across songs leaves the live decks and show alone");
        BankSearch.Text = "éQUinox";
        check(bankItems.Count == 2 && bankSelection?.Clip == order[8], "song filter ignores accents and case");
        BankSearch.Text = "not a clip";
        check(bankCards.Count == 0 && bankPreview == null && !BankTake.IsEnabled && BankEmpty.Text.Length > 0,
            "no matches clears private preview and disables take");
        BankSearch.Text = "afterglow.mp4";
        bankCards[0].Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        BankLocate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await until(() => tiles.Count == 2 && selected == show.Songs[1]);
        check(!bankOpen && bankPreview == null && SetScroll.IsVisible && transport.Live == live && transport.Standby == next,
            "locate a filename in its song without cueing");
        TrackToggle.IsChecked = false;
        Browse(show.Songs[0]);
        await until(() => tiles.Count == 8 && tiles.Values.All(t => t.Still.Source != null));
    }
    async Task BoardChecks(string path, Action<bool, string> check, Func<Func<bool>, Task> until)
    {
        var scratch = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "panel-" + Guid.NewGuid().ToString("N"));
        var original = StageCue.Show.Load(Program.Demo);
        try
        {
            Load(StageCue.Show.Load(original.CopyTo(scratch)), true);
            await until(() => transport.Live != null && transport.Standby?.Ready == true && tiles.Count == 8 && tiles.Values.All(t => t.Still.Source != null));
            await CheckBank(path, check, until);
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
            PadMode.SelectedIndex = (int)BrushMode.Keep;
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
            PadMode.SelectedIndex = (int)BrushMode.Trail;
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
            BankToggle.IsChecked = true;
            BankSearch.Text = "disconnected.mp4";
            await until(() => bankCards.TryGetValue(0, out var card) && !card.Pending);
            bankCards[0].Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await until(() => bankPreview == null);
            check(bankCards[0].Missing && !BankTake.IsEnabled && Clean(), "an offline bank clip cannot be taken live");
            BankToggle.IsChecked = false;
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
            BankToggle.IsChecked = true;
            await until(() => BankScroll.ScrollableHeight > 3000);
            BankScroll.ScrollToBottom();
            await until(() => bankCards.ContainsKey(bankItems.Count - 1));
            check(bankCards.Count <= 28 && bankItems.Count == 254 && Clean(), "bank keeps repeated files and loads a bounded set of tiles");
            BankSearch.Text = "Repeat 240";
            await until(() => bankCards.Count == 1 && bankCards.ContainsKey(0));
            bankCards[0].Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await until(() => BankTake.IsEnabled);
            BankTake.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await until(() => transport.Live?.Clip == empty.Clips[^1]);
            check(!bankOpen && bankPreview == null && selected == empty, "explicit bank take switches to the chosen clip");
            AutoRun.IsChecked = true;
            autoAt = Now - .01;
            RunSet(Now);
            check(transport.Black && autoAt > Now && !transport.Waiting && !transport.Mixing, "blackout pauses automatic playback");
            Blackout(this, new());
            autoAt = Now - .01;
            await until(() => transport.Live?.Clip == song.Clips[0] && transport.Standby?.Ready == true);
            AutoRun.IsChecked = false;
            check(transport.Live!.Clip == show.Cues.First(), "automatic playback wraps from the last cue to the first");
            var clipSource = new Song { Name = "External collection" };
            BankToggle.IsChecked = true;
            AddSource(clipSource, order[1], original.PathOf(order[1].File));
            BankSearch.Text = "external collection";
            check(bankItems.Count == 1 && bankItems[0].External != null && bankSelection == null, "external sources are searchable without preselection");
            ShowOnly.IsChecked = true; RefreshBank(true);
            check(bankItems.Count == 0, "show filter hides external media");
            ShowOnly.IsChecked = false; RefreshBank(true);
            var menuBank = new ContextMenu();
            var currentLive = transport.Live;
            void Assign(int i)
            {
                FillSongMenu(menuBank, bankItems[0]);
                ((MenuItem)menuBank.Items[i + 1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            Assign(1); Assign(2);
            var assigned = other.Clips[^1]; var reused = empty.Clips[^1];
            check(assigned.File == reused.File && assigned.Id != reused.Id && assigned.Layers != reused.Layers &&
                File.Exists(show.PathOf(assigned.File)) && transport.Live == currentLive && !transport.Waiting && !transport.Mixing,
                "right-click shares one local video across songs with independent editable cues and no take");
            FillSongMenu(menuBank, bankItems[0]);
            check(((MenuItem)menuBank.Items[2]).IsChecked && !((MenuItem)menuBank.Items[2]).IsEnabled, "assigned songs are marked in the menu");

            BankSearch.Text = "Repeat ";
            BankAll.IsChecked = true;
            check(BankAdd.IsEnabled && SelectedBankItems().Length == 241 && bankCards.Count < 30,
                "select all includes matching results outside the visible rows");
            BankSearch.Text = "Repeat 24";
            check(BankAll.IsChecked == false && !BankAdd.IsEnabled, "a new search clears the previous bulk selection");
            BankSearch.Text = "Repeat ";
            var destination = new Song { Name = "Autoplay test" };
            show.Songs.Add(destination);
            BankAll.IsChecked = true;
            var batch = SelectedBankItems();
            AssignBankItems(batch, destination);
            check(destination.Clips.Count == 2 && destination.Clips[0].Name == "Repeat 0" &&
                destination.Clips[1].Name == "Repeat 1" && NewForSong(batch, destination).Count == 0 &&
                transport.Live == currentLive && !transport.Mixing && !transport.Waiting && BankAll.IsChecked == false,
                "bulk assignment collects distinct files in filter order and preserves the live cue");
            BankSearch.Clear();
            BankAll.IsChecked = true;
            check(SelectedBankItems().Length == bankItems.Count && bankItems.Count > 250, "clear search selects the complete bank");
            BankToggle.IsChecked = false;
            Browse(destination);
            SetSongTimer(destination, true, 7, true, false);
            check(transport.Live == currentLive && AutoplayButton.IsEnabled && AutoplayButton.Content.ToString()!.Contains("7s"),
                "arming a song does not change the current cue");
            SetSongTimer(destination, true, 7, true, true);
            await until(() => transport.Live?.Clip == destination.Clips[0] && transport.Standby?.Ready == true);
            double start = Now;
            timedClip = null;
            RunSet(start);
            RunSet(start + 6.9);
            check(autoAt == start + 7 && !transport.Mixing && !transport.Waiting, "song timer waits the chosen interval");
            RunSet(start + 7);
            await until(() => transport.Live?.Clip == destination.Clips[1] && transport.Standby?.Ready == true);
            check(transport.Standby?.Clip == destination.Clips[0], "autoplay preloads the start of the same song");
            SetSongTimer(destination, true, 5, false, false);
            RunSet(Now + 6);
            check(transport.Live?.Clip == destination.Clips[1] && !transport.Mixing && !transport.Waiting,
                "autoplay can hold the last scene");
            SetSongTimer(destination, true, 5, true, false);
            RunSet(Now + 6);
            await until(() => transport.Live?.Clip == destination.Clips[0] && transport.Standby?.Ready == true);
            show.Save();
            var reopened = StageCue.Show.Load(show.Manifest);
            check(reopened.Songs[^1] is { Autoplay: true, AutoplaySeconds: 5, RepeatSong: true } &&
                !reopened.Songs[0].Autoplay, "song playback loops locally and timing persists separately per song");
            SetSongTimer(destination, false, 5, true, false);
            RunSet(Now + 99);
            check(!transport.Mixing && !transport.Waiting, "switching off a song timer restores manual playback");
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
