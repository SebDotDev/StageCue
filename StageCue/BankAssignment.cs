using System.Text.Json;

namespace StageCue;

public partial class Desk
{
    void BankAllChanged(object sender, RoutedEventArgs e)
    {
        if (!bankOpen) return;
        bool all = BankAll.IsChecked == true;
        if (all) SelectBankClip(null);
        BankAdd.IsEnabled = all || bankSelection != null;
        foreach (var card in bankCards.Values) MarkBankCard(card);
        Status(all ? $"{bankItems.Count} selected   •   Add to song to choose a destination" : "Selection cleared");
    }

    string? LocalBankFile(BankItem item)
    {
        if (item.External == null) return item.Clip.File;
        if (importedBankMedia.TryGetValue(item.External, out var path) && File.Exists(show.PathOf(path))) return path;
        return null;
    }

    // Use the whole filtered result, including tiles which haven't been drawn yet.
    BankItem[] SelectedBankItems() => BankAll.IsChecked == true ? [.. bankItems] :
        bankSelection == null ? [] : [bankSelection];

    List<BankItem> NewForSong(BankItem[] items, Song song)
    {
        var seen = new HashSet<string>(song.Clips.Select(c => show.PathOf(c.File)), StringComparer.OrdinalIgnoreCase);
        var result = new List<BankItem>();
        foreach (var item in items)
        {
            string path = LocalBankFile(item) is string local ? show.PathOf(local) : item.PathIn(show);
            if (!seen.Add(path) || !File.Exists(path) || item.Clip.Layers.Any(l => !File.Exists(show.PathOf(l.File)))) continue;
            result.Add(item);
        }
        return result;
    }

    void AddBankSelection(object sender, RoutedEventArgs e) => Dialog(() =>
    {
        var items = SelectedBankItems();
        if (items.Length == 0) return;
        if (show.Songs.Count == 0) { Warn("Create a song with + Song first."); return; }
        StopHover();
        var sheet = new Sheet(this, "Add to song", 470);
        sheet.Label(items.Length == 1 ? items[0].Clip.Name : $"{items.Length} clips selected", "Mint");
        sheet.Label("Destination song");
        var songs = sheet.Add(new ComboBox { ItemsSource = show.Songs, SelectedItem = selected ?? show.Songs[0] });
        var info = sheet.Label("");
        var add = Sheet.Btn("Add clips", () => sheet.DialogResult = true, true);
        void Count()
        {
            if (songs.SelectedItem is not Song song) return;
            var pending = NewForSong(items, song);
            int skipped = items.Length - pending.Count;
            long bytes = pending.Where(i => LocalBankFile(i) == null).Sum(i => new FileInfo(i.PathIn(show)).Length);
            add.IsEnabled = pending.Count > 0;
            add.Content = pending.Count == 1 ? "Add 1 clip" : $"Add {pending.Count} clips";
            info.Text = skipped == 0 ? "Clips will be appended in bank order." :
                $"Skipping {skipped} duplicate or unavailable {(skipped == 1 ? "clip" : "clips")}.";
            if (bytes > 0) info.Text += $"\nCopy {bytes / 1048576.0:N1} MB of media into the show.";
        }
        songs.SelectionChanged += (_, _) => Count();
        Count();
        sheet.Row(add, Sheet.Btn("Cancel", sheet.Close));
        if (sheet.ShowDialog() == true && songs.SelectedItem is Song target) AssignBankItems(items, target);
    });

    void AssignBankItems(BankItem[] items, Song song)
    {
        if (!show.Songs.Contains(song)) return;
        if (transport.Mixing || transport.Waiting) { Status("Wait for the transition to finish"); return; }
        var pending = NewForSong(items, song);
        if (pending.Count == 0) { Status("No new available clips to add"); return; }
        if (Demo && (!Confirm("Create a working copy of the demo before assigning clips?") || !CopyNow())) return;

        // Only append once the entire batch is available. Reuse one media file across songs.
        var external = pending.Where(i => LocalBankFile(i) == null).Select(i => i.External!).ToArray();
        if (external.Length > 0)
        {
            var progress = new Progress<int>(n => { if (busy) Status($"Copying media   •   {n} of {external.Length}"); });
            CopyFiles(() =>
            {
                for (int i = 0; i < external.Length; i++)
                {
                    ((IProgress<int>)progress).Report(i + 1);
                    importedBankMedia[external[i]] = show.Import(external[i]);
                }
                return true;
            });
        }
        var copies = pending.Select(item =>
        {
            var clip = JsonSerializer.Deserialize<Clip>(JsonSerializer.Serialize(item.Clip))!;
            clip.Id = Guid.NewGuid();
            clip.File = LocalBankFile(item) ?? throw new IOException("Copied media is unavailable.");
            return clip;
        }).ToArray();
        song.Clips.AddRange(copies);
        BankAll.IsChecked = false;
        Changed();
        string label = copies.Length == 1 ? copies[0].Name : $"{copies.Length} clips";
        Status($"Added {label} to {song.Name}   •   Ctrl+S to save");
    }
}
