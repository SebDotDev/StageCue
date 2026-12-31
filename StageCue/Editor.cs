using Microsoft.Win32;
namespace StageCue;

public partial class Desk
{
    void Dirty() { dirty = true; TitleBar(); }
    void TitleBar()
    {
        Title = $"StageCue {Program.Release} • " + show.Name + (dirty ? " *" : "");
        ShowName.Text = show.Name + (Demo ? "   /   Demo" : "") + (dirty ? "   •" : "");
        ShowName.ToolTip = show.Manifest;
    }
    void Load(Show data, bool cueFirst = false)
    {
        AutoRun.IsChecked = false;
        timedClip = null;
        ResetSidebar();
        ClosePad();
        if (library) ShutdownLibrary();
        StopProjection(); audio.Stop(); backingSong = null; transport?.Dispose();
        scrollBySong.Clear(); displayed = null; ClipScroll.ScrollToTop();
        initializing = true; show = data; selected = show.Songs.FirstOrDefault(); dirty = false;
        importedBankMedia.Clear();
        LoadCollections();
        transport = new(mixer, show, Status);
        pulse = default;
        lastLive = lastStandby = null;
        Duration.Value = show.Seconds; SyncDefaults(); TitleBar(); RenderList();
        transport.Refresh(); if (cueFirst && show.Cues.Any()) transport.Request(show.Cues.First(), Now);
        int missing = show.Missing().Length;
        Status(missing > 0 ? $"{missing} missing files • Check media" : mixer.Software ? "Software rendering • test performance" :
            !cueFirst ? "Show loaded • Next takes the first cue live" : Demo ? "Demo • click Play for sound" : "Rehearsal • Edit scenes to draw or adjust the selected song");
    }
    void SyncDefaults()
    {
        initializing = true;
        ClipSpeed.Value = show.Speed; Glow.Value = show.Glow; Light.Value = show.Light; Lines.Value = show.Lines;
        Sensitivity.Value = show.Sensitivity; Reactive.IsChecked = show.Reactive;
        initializing = false; Numbers();
    }
    bool CanReplace()
    {
        if (!dirty) return true;
        var answer = MessageBox.Show(this, "Save changes to " + show.Name + "?", "StageCue", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && SaveNow();
    }
    bool Switch()
    {
        if ((projector != null || audio.State != NAudio.Wave.PlaybackState.Stopped) && !Confirm("Changing shows stops projection and backing audio. Continue?")) return false;
        return CanReplace();
    }
    string? Folder(string name)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the parent folder for your show", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return null;
        var sub = Sheet.Ask(this, "New show folder name", name);
        if (sub == null) return null;
        if (sub.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || sub.EndsWith('.') || sub == "..") throw new IOException("Choose a valid folder name.");
        var folder = Path.Combine(dialog.FolderName, sub);
        if (Directory.Exists(folder)) throw new IOException("That folder already exists. Choose a new folder name.");
        return folder;
    }
    void NewShow(object s, RoutedEventArgs e) => Dialog(() =>
    {
        if (!Switch()) return;
        var folder = Folder("My show");
        if (folder == null) return;
        var data = new Show { Name = Path.GetFileName(folder), Manifest = Path.Combine(folder, "show.json"), Songs = [new Song { Name = "Song 1" }] };
        Directory.CreateDirectory(Path.Combine(folder, "Media")); data.Save(); Load(data);
    });
    void OpenShow(object s, RoutedEventArgs e) => Dialog(() =>
    {
        if (!Switch()) return;
        var open = new OpenFileDialog { Filter = "StageCue show|*.json", Title = "Open show.json" };
        if (open.ShowDialog(this) == true) Load(StageCue.Show.Load(open.FileName));
    });
    void LoadDemo(object s, RoutedEventArgs e) => Dialog(() => { if (Switch()) Load(StageCue.Show.Load(Program.Demo), true); });
    void Save(object s, RoutedEventArgs e) => Dialog(() => SaveNow());
    bool SaveNow()
    {
        if (Demo) return CopyNow();
        show.Save(); dirty = false; TitleBar(); Status("Saved • " + show.Manifest); return true;
    }
    // Keep the render dispatcher alive while local media is copied. Editing and triggers are gated.
    T CopyFiles<T>(Func<T> copy)
    {
        busy = true;
        var frame = new DispatcherFrame();
        IsEnabled = false; Status("Copying media • please wait…");
        try
        {
            var task = Task.Run(copy);
            _ = task.ContinueWith(_ => Dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            return task.GetAwaiter().GetResult();
        }
        finally { IsEnabled = true; busy = false; }
    }
    bool CopyNow()
    {
        if (show.Missing().Length > 0) throw new IOException("Restore or remove missing items before copying.");
        var folder = Folder(show.Name + " copy"); if (folder == null) return false;
        show.Manifest = CopyFiles(() => show.CopyTo(folder));
        dirty = false; TitleBar(); Status("Working in copy • " + show.Manifest); return true;
    }
    void CopyShow(object s, RoutedEventArgs e) => Dialog(() => CopyNow());
    void RenameShow(object s, RoutedEventArgs e) => Dialog(() =>
    {
        var name = Sheet.Ask(this, "Show name", show.Name);
        if (name != null) { show.Name = name; Dirty(); }
    });
    void CheckMedia(object s, RoutedEventArgs e) => Dialog(() =>
    {
        var missing = show.Missing();
        if (!transport.Mixing) transport.Refresh();
        RenderList();
        var d = new Sheet(this, "Check media");
        d.Label($"{show.Songs.Count} songs   /   {show.Cues.Count()} clips   /   {missing.Length} missing", "Mint");
        d.Label(show.Folder);
        d.Label("This checks file presence. Rehearse each cue to verify decoding.");
        foreach (string f in missing) d.Label("Missing   •   " + f, "Red");
        d.Row(Sheet.Btn("Close", d.Close, true)); d.ShowDialog();
    });
    void AddSong(object s, RoutedEventArgs e) => Dialog(() =>
    {
        var name = Sheet.Ask(this, "New song", "Song " + (show.Songs.Count + 1)); if (name == null) return;
        show.Songs.Add(selected = new() { Name = name }); Changed();
    });
    void AddClips(object s, RoutedEventArgs e) => Import(false);
    void AddTrack(object s, RoutedEventArgs e) => Import(true);
    void Import(bool track) => Dialog(() =>
    {
        var song = selected; if (song == null) return;
        if (Demo && (!Confirm("Create a working copy of the demo before importing?") || !CopyNow())) return;
        var open = new OpenFileDialog
        {
            Multiselect = !track,
            Title = track ? "Choose a backing track" : "Choose videos or images",
            Filter = track ? "Audio files|*.wav;*.mp3;*.m4a;*.aif;*.aiff" : "Video or image|*.mp4;*.m4v;*.mov;*.png;*.jpg;*.jpeg"
        };
        if (open.ShowDialog(this) != true) return;
        ImportFiles(song, open.FileNames, track, song.Clips.Count);
    });
    void ImportFiles(Song song, string[] files, bool track, int where)
    {
        var imported = CopyFiles(() => files.Select(show.Import).ToArray());
        if (track) song.Track = imported[0];
        else song.Clips.InsertRange(Math.Clamp(where, 0, song.Clips.Count), imported.Select(f => new Clip { Name = Path.GetFileNameWithoutExtension(f), File = f }));
        Changed(); Status($"Copied {files.Length} file(s) • Save to keep changes");
        if (!track) Reveal(where);
    }
    void Changed()
    {
        show.Bindings.RemoveAll(m => !show.HasTarget(m));
        Dirty(); transport.Refresh(); RenderList();
    }
    void Edit(Item item, Song owner) => Dialog(() =>
    {
        if (transport.Mixing) { Status("Wait for the transition to finish"); return; }
        var dlg = new Sheet(this, item is Song ? "Edit song" : "Edit clip");
        var name = dlg.Add(new TextBox { Text = item.Name, MaxLength = 100 });
        var loop = new CheckBox { Content = "Loop this clip", IsChecked = (item as Clip)?.Loop, Margin = new(0, 10, 0, 2) };
        var clear = new CheckBox { Content = "Detach backing track and remove its start bindings", Margin = new(0, 8, 0, 2) };
        if (item is Clip clip)
        {
            if (!clip.IsStill) dlg.Add(loop);
            dlg.Label(clip.File);
            if (clip.Credit is { } credit)
            {
                dlg.Label(credit.Creator + "   /   " + credit.Provider + " #" + credit.Id, "Mint");
                if (credit.Provider is "Pixabay" or "Pexels")
                    dlg.Row(Sheet.Btn("Video page ↗", () => Visit(credit.SourcePage)), Sheet.Btn("Creator ↗", () => Visit(credit.Profile)));
                else if (credit.Provider == "StageCue" && StockApi.SafeHost(credit.SourcePage, "esawebb.org"))
                {
                    dlg.Label("Webb image adapted with cropping, colour grading, lighting and camera motion.");
                    dlg.Row(Sheet.Btn("Source image ↗", () => Visit(credit.SourcePage)),
                        Sheet.Btn("CC BY 4.0 ↗", () => Visit("https://creativecommons.org/licenses/by/4.0/")));
                }
            }
        }
        else if (owner.Track != null) { dlg.Label(owner.Track); dlg.Add(clear); }
        int change = 0;
        void Submit(int mode) { if (name.Text.Trim() == "" && mode != 2) return; change = mode; dlg.DialogResult = true; }
        dlg.Row(Sheet.Btn("Move up", () => Submit(-1)), Sheet.Btn("Move down", () => Submit(1)), Sheet.Btn("Remove", () => Submit(2)));
        dlg.Label("Moving also applies edits. Removing leaves copied files on disk.");
        dlg.Row(Sheet.Btn("Apply", () => Submit(0), true), Sheet.Btn("Cancel", dlg.Close));
        if (dlg.ShowDialog() != true) return;
        if (change == 2)
        {
            if (item == transport.Live?.Clip || item == show.Owner(transport.Live?.Clip)) { Warn("Take a different cue live before removing this item."); return; }
            if (!Confirm("Remove " + item.Name + " and any bindings that target it?")) return;
        }
        void Modify<T>(List<T> list, T x)
        {
            int i = list.IndexOf(x); list.RemoveAt(i);
            if (change != 2) list.Insert(Math.Clamp(i + change, 0, list.Count), x);
        }
        item.Name = name.Text.Trim();
        if (item is Clip c) { c.Loop = loop.IsChecked == true; Modify(owner.Clips, c); }
        else
        {
            if (clear.IsChecked == true) owner.Track = null;
            Modify(show.Songs, owner);
            if (!show.Songs.Contains(selected!)) selected = show.Songs.FirstOrDefault();
        }
        Changed();
    });
}
