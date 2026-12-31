using System.Text.Json;

namespace StageCue;

public partial class Desk
{
    readonly List<BankItem> extraClips = [];
    readonly Dictionary<string, string> importedBankMedia = new(StringComparer.OrdinalIgnoreCase);
    BankItem? hoverItem;
    Scene? hoverScene;
    double hoverDue;
    bool hoverPlaying;

    // The portable archive can sit beside the optional library on any drive.
    void LoadCollections()
    {
        extraClips.Clear();
        if (smoke) return;
        var root = AppContext.BaseDirectory;
        string[] manifests = [
            Program.Midnight, Path.Combine(root, "Bank", "Midnight", "show.json"),
            Path.Combine(root, "StageCue Bank", "show.json"),
            Path.GetFullPath(Path.Combine(root, "..", "StageCue Bank", "show.json")),
            Path.Combine(root, "Bank", "Collection", "show.json"),
            Program.Demo
        ];
        var featured = new HashSet<(long Size, string Title)>();
        var credits = new HashSet<(long Size, string Provider, long Id)>();
        bool First(Clip clip, string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists) return false;
            bool byName = featured.Add((file.Length, clip.Name));
            bool byCredit = clip.Credit is not { } credit || credits.Add((file.Length, credit.Provider, credit.Id));
            return byName && byCredit;
        }
        foreach (var clip in show.Cues) First(clip, show.PathOf(clip.File));
        foreach (string file in ZipImports.Manifests(ZipImports.Root).Concat(manifests))
        {
            if (!File.Exists(file) || string.Equals(file, show.Manifest, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var data = StageCue.Show.Load(file);
                foreach (var song in data.Songs)
                foreach (var clip in song.Clips)
                {
                    string path = data.PathOf(clip.File);
                    if (First(clip, path)) AddSource(song, clip, path);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
            { Status("Cannot read collection • " + file); }
        }
        try
        {
            foreach (var item in stock.InstalledLoops())
            {
                var path = stock.LoopFile(item.By);
                var clip = new Clip { Name = item.Title, File = Path.GetFileName(path), Credit = item.By };
                if (First(clip, path)) AddSource(new Song { Name = item.Song ?? "Installed loops" }, clip, path);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or LibraryProblem)
        { Status("Cannot read installed loops"); }
    }

    void AddSource(Song song, Clip original, string path)
    {
        // Library assets are raw media. No effects or drawing from a different show.
        var clip = new Clip { Name = original.Name, File = Path.GetFileName(path), Credit = original.Credit, Loop = original.Loop };
        extraClips.Add(new(song, clip, 0, path));
    }
    void FillSongMenu(ContextMenu menu, BankItem item)
    {
        menu.Items.Clear();
        bool available = File.Exists(item.PathIn(show));
        menu.Items.Add(new MenuItem { Header = available ? "Assign to song" : "Media unavailable", IsEnabled = false });
        string? local = LocalBankFile(item);
        foreach (var song in show.Songs)
        {
            bool assigned = song.Clips.Any(c => string.Equals(c.File, local, StringComparison.OrdinalIgnoreCase));
            var option = new MenuItem { Header = new TextBlock { Text = song.Name, MaxWidth = 340 },
                IsChecked = assigned, IsEnabled = available && !assigned, ToolTip = assigned ? "Already assigned" : "Append to this song" };
            option.Click += (_, _) => AssignBankClip(item, song);
            menu.Items.Add(option);
        }
        if (show.Songs.Count == 0) menu.Items.Add(new MenuItem { Header = "Add a song in Setlist first", IsEnabled = false });
    }
    void AssignBankClip(BankItem item, Song song) => Dialog(() => AssignBankItems([item], song));

    Scene BankScene(BankItem item) => item.External is string path
        ? new Scene(item.Clip, _ => path) : new Scene(item.Clip, show.PathOf, item.Song);

    void ScheduleHover(BankItem item, Button button)
    {
        StopHover();
        if (!bankOpen || busy || editing || button.ContextMenu?.IsOpen == true) return;
        hoverItem = item;
        hoverDue = Now + .28;
        // Keep the playing surface clear of the pointer and the right-click target.
        HoverPanel.HorizontalAlignment = Canvas.GetLeft(button) < BankScroll.ViewportWidth / 2 - button.Width / 2
            ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        HoverPanel.Margin = new(2, 0, 20, 0);
    }
    void StopHover()
    {
        hoverItem = null; hoverPlaying = false;
        hoverScene?.Dispose(); hoverScene = null;
        HoverSurface.Visibility = HoverPanel.Visibility = Visibility.Collapsed;
        HoverSurface.Release();
    }
    void HoverTick(double now, double dt)
    {
        if (hoverItem is not { } item || now < hoverDue || editing || busy) return;
        try
        {
            if (hoverScene == null)
            {
                HoverTitle.Text = item.Clip.Name;
                HoverSong.Text = item.Song.Name + "    •    Private preview";
                HoverPanel.Visibility = Visibility.Visible;
                HoverHint.Text = "Loading…";
                hoverScene = BankScene(item);
            }
            var scene = hoverScene;
            scene.Follow(show.MixFor(scene.Song, scene.Clip), default, dt);
            scene.Update(mixer, now);
            if (scene.Error != null) throw new InvalidDataException(scene.Error);
            if (!scene.Ready) return;
            if (!hoverPlaying)
            {
                scene.Play(now); hoverPlaying = true;
                HoverSurface.Visibility = Visibility.Visible;
            }
            HoverSurface.Render(mixer, scene.Frame);
        }
        catch (Exception)
        {
            hoverScene?.Dispose(); hoverScene = null;
            HoverSurface.Visibility = Visibility.Collapsed; HoverSurface.Release();
            HoverHint.Text = "Preview unavailable"; hoverDue = double.PositiveInfinity;
        }
    }
}
