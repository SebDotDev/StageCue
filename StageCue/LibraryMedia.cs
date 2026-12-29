namespace StageCue;

public partial class Desk
{
    const string LibraryHint = "Drag to a song or between clips   ·   Cue triggers paused";
    Deck? silent;
    bool runningPreview, importing;
    CancellationTokenSource? mediaCancel;
    string? temporaryPreview;
    void RefreshActions()
    {
        if (!library) return;
        AddLabel.Text = selected == null ? "Select a song" : "＋  Add to " + selected.Name;
        AddResult.ToolTip = selected == null ? "Select a song" : $"Append to {show.Songs.IndexOf(selected) + 1:00}   •   {selected.Name}";
        AddResult.IsEnabled = selected != null && chosen != null && !importing;
        UseSong.IsEnabled = !importing && LibrarySong != null;
        UseSong.Content = show.Songs.Any(song => song.Name == LibrarySong) ? "Show in setlist" : "+ Add full song";
        LibrarySave.IsEnabled = !importing; ImportClips.IsEnabled = selected != null && !importing;
        AbortMedia.IsEnabled = silent != null || mediaCancel != null;
        AbortMedia.Content = mediaCancel != null ? "Cancel" : "Stop";
    }
    void SelectResult(ResultClip x)
    {
        chosen = x;
        foreach (var pair in resultViews) pair.Value.BorderBrush = pair.Key == x.Key ? BrushOf("Mint") : edge;
        PrivateTitle.Text = x.Title; PrivateTitle.ToolTip = x.Title;
        PrivateSize.Text = $"{x.Resolution}   /   {x.Duration} s   /   {x.By.Provider}";
        Credits(PrivateLinks, x.By); RefreshActions();
    }
    void LibraryTick(double now)
    {
        StudioLive.Text = transport.Black ? "●  BLACKOUT" : "●  LIVE    " + (transport.Live?.Clip.Name ?? "No video");
        LibraryBlack.Content = transport.Black ? "Restore visuals" : "Blackout";
        if (silent == null) return;
        try
        {
            silent.Update(mixer, now);
            if (silent.Error != null) throw new InvalidDataException();
            if (!silent.Ready) return;
            if (!runningPreview)
            {
                silent.Play(now); runningPreview = true; SilentSurface.Visibility = Visibility.Visible;
            }
            SilentSurface.Render(mixer, new(silent.Image, SceneMix.Neutral));
            if (mediaCancel == null) Transfer.Text = $"Playing   {silent.Position:0.0} s   ↻";
        }
        catch
        {
            ReleasePreview(); Transfer.Text = "Preview unavailable"; RefreshActions();
        }
    }
    static async Task DeleteTemp(string path, Task? worker = null)
    {
        if (worker != null) try { await worker.ConfigureAwait(false); } catch { }
        for (int i = 0; i < 8; i++)
        {
            try { File.Delete(path); return; } catch { await Task.Delay(100).ConfigureAwait(false); }
        }
    }
    Task previewCleanup = Task.CompletedTask;
    void ReleasePreview()
    {
        var old = silent; silent = null; runningPreview = false;
        SilentSurface.Visibility = Visibility.Collapsed;
        old?.Dispose();
        if (temporaryPreview != null)
        {
            previewCleanup = Task.WhenAll(previewCleanup, DeleteTemp(temporaryPreview, old?.Worker));
            temporaryPreview = null;
        }
    }
    void StopMedia()
    {
        mediaCancel?.Cancel();
        ReleasePreview();
    }
    void StopPrivate(object s, RoutedEventArgs e)
    {
        StopMedia(); Transfer.Text = mediaCancel != null ? "Cancelling…" : "Stopped"; RefreshActions();
    }
    void AppendStock(object s, RoutedEventArgs e)
    {
        if (selected != null && chosen != null) _ = Acquire(chosen, selected, selected.Clips.Count);
    }
    void UseLibrarySong(object s, RoutedEventArgs e)
    {
        if (!library || busy || importing || editing || LibrarySong is not string title) return;
        Dialog(() =>
        {
            if (show.Songs.Find(x => x.Name == title) is Song existing)
            {
                Browse(existing);
                HideLibrary(s, e);
                return;
            }
            var items = stock.InstalledLoops(title);
            if (items.Count == 0) { Note("This collection is unavailable."); return; }
            if (Demo && (!Confirm("Create a working copy of the demo before adding the song?") || !CopyNow())) return;
            StopMedia();
            var clips = CopyFiles(() => items.Select(item => new Clip
            {
                Name = item.Title, File = show.Import(stock.LoopFile(item.By)), Credit = item.By
            }).ToList());
            var song = new Song { Name = title, Clips = clips };
            show.Songs.Add(song);
            Dirty();
            if (!transport.Waiting && !transport.Mixing) transport.Refresh();
            Browse(song);
            HideLibrary(s, e);
            Status($"{title} • {clips.Count} loops added • Save to keep this song");
        });
    }
    bool CurrentImport(Show original, string manifest, Song destination, Guid[] prior)
    {
        return library && !closed && show == original && show.Manifest == manifest && show.Songs.Contains(destination)
            && destination.Clips.Select(x => x.Id).SequenceEqual(prior);
    }
    async Task Acquire(ResultClip item, Song? song = null, int index = 0)
    {
        if (busy || editing || importing || !library) return;
        bool preview = song == null;
        if (song != null)
        {
            if (!show.Songs.Contains(song)) return;
            if (Demo)
            {
                bool ready = false;
                Dialog(() => { if (Confirm("Create a working copy of the demo for this clip?")) ready = CopyNow(); });
                if (!ready) return;
            }
        }
        StopMedia();
        var original = show;
        string manifest = show.Manifest;
        var order = song?.Clips.Select(x => x.Id).ToArray() ?? [];
        string folder = preview ? Path.Combine(stock.Store.Root, "Preview") : Path.Combine(show.Folder, "Media");
        string path = Path.Combine(folder, $".{Guid.NewGuid():N}.partial.mp4");
        var cts = mediaCancel = new();
        importing = !preview;
        SelectResult(item);
        Transfer.Text = preview ? "Loading preview…" : item.Offline ? "Copying…" : "Downloading…";
        if (song != null) Status($"Adding {item.Title} to {song.Name} at {index + 1:00}…");
        bool ownFile = false;
        try
        {
            Directory.CreateDirectory(folder);
            var progress = new Progress<long>(n => { if (cts == mediaCancel) Transfer.Text = $"{n / 1048576.0:0.0} MB  •  {(preview ? "Preview" : "Import")}"; });
            await stock.Fetch(item, path, preview, progress, cts.Token);
            ownFile = true;
            cts.Token.ThrowIfCancellationRequested();
            if (cts != mediaCancel || closed || !library || show != original) throw new OperationCanceledException();
            if (song == null)
            {
                temporaryPreview = path; silent = new Deck(new Clip { Name = item.Title }, path);
                ownFile = false; Transfer.Text = "Opening preview…";
            }
            else
            {
                if (!CurrentImport(original, manifest, song, order)) throw new LibraryProblem("Destination changed. No clip added. Drop again.");
                var stem = $"{item.By.Provider}-{item.By.Id}";
                string file = stem + ".mp4";
                for (int i = 2; File.Exists(Path.Combine(folder, file)); i++) file = $"{stem} ({i}).mp4";
                var clip = new Clip { Name = item.Title, File = "Media/" + file, Credit = item.By };
                index = Math.Clamp(index, 0, song.Clips.Count);
                File.Move(path, Path.Combine(folder, file), false);
                ownFile = false;
                song.Clips.Insert(index, clip);
                Dirty();
                // Importing can change standby, never program or a pending take.
                if (!transport.Waiting && !transport.Mixing) transport.Refresh();
                selected = song; RenderList(); Reveal(index);
                Transfer.Text = "Added offline";
                Status($"Added {item.Title} to {song.Name} at {index + 1:00} • Save show to keep changes");
            }
        }
        catch (OperationCanceledException)
        {
            if (mediaCancel == cts) { Transfer.Text = cts.IsCancellationRequested ? "Cancelled" : "Timed out"; Status("Transfer stopped • no clip added"); }
        }
        catch (Exception ex)
        {
            if (mediaCancel == cts)
            {
                Transfer.Text = "Transfer failed";
                Status(ex is LibraryProblem ? ex.Message : ex is System.Net.Http.HttpRequestException ? "Offline or link unavailable. Check the connection." : "Could not save or open video. Check disk space and permissions.");
            }
        }
        finally
        {
            if (ownFile) await DeleteTemp(path);
            if (mediaCancel == cts) { mediaCancel = null; importing = false; RefreshActions(); }
            cts.Dispose();
        }
    }
}
