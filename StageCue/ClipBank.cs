using System.Globalization;
namespace StageCue;

public partial class Desk
{
    // Preserve every cue in setlist order, including different uses of the same file.
    sealed record BankItem(Song Song, Clip Clip, int Number, string? External = null)
    {
        public string PathIn(Show show) => External ?? show.PathOf(Clip.File);
    }
    sealed record BankCard(BankItem Item, string Path, Button Button, Image Still, TextBlock Placeholder,
        Border Badge, TextBlock State)
    {
        public bool Pending { get; set; } = true;
        public bool Missing { get; set; }
    }
    readonly Dictionary<int, BankCard> bankCards = [];
    List<BankItem> bankItems = [];
    BankItem? bankSelection;
    Scene? bankPreview;
    bool bankOpen, bankPlaying;
    int BankColumns => Squares.IsChecked == true ? 6 : Columns;
    double BankWidth => SlotWidth * Columns / BankColumns;

    void ResetSidebar()
    {
        BankToggle.IsChecked = false;
        TrackToggle.IsChecked = false;
        SetToggle.IsChecked = true;
        SetScroll.ScrollToTop();
        BankSearch.Clear();
        extraClips.Clear();
        ShowOnly.IsChecked = false;
    }
    void ToggleBank(object sender, RoutedEventArgs e)
    {
        if (BankToggle.IsChecked == true)
        {
            if (closed || busy || editing || importing || initializing)
            {
                BankToggle.IsChecked = false;
                return;
            }
            if (library) HideLibrary(sender, e);
            ClosePad();
            CancelPointer();
            bankOpen = true;
            ConsoleCenter.Visibility = Visibility.Collapsed;
            BankGallery.Visibility = BankInspector.Visibility = Visibility.Visible;
            LoadCollections();
            SelectBankClip(null);
            RefreshBank(true);
            Status("Hover to preview   •   Right-click to assign to a song   •   Click to pin a preview");
        }
        else if (bankOpen)
        {
            bankOpen = false;
            BankAll.IsChecked = false;
            StopHover();
            SelectBankClip(null);
            BankGallery.Visibility = BankInspector.Visibility = Visibility.Collapsed;
            ConsoleCenter.Visibility = Visibility.Visible;
            bankCards.Clear(); BankTiles.Children.Clear(); bankItems.Clear();
            BankSearch.Clear();
            FillVisible();
            Keyboard.ClearFocus(); Focus();
            Status(dirty ? "Back on console • Save to keep changes" : "Back on console");
        }
    }
    void BackFromBank(object sender, RoutedEventArgs e) => BankToggle.IsChecked = false;
    void BankOptions(object sender, RoutedEventArgs e) => RefreshBank(true);
    void SearchBank(object sender, TextChangedEventArgs e)
    {
        bool empty = BankSearch.Text.Length == 0;
        BankPrompt.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ClearBankSearch.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (bankOpen) RefreshBank(true);
    }
    void ClearBank(object sender, RoutedEventArgs e)
    {
        BankSearch.Clear(); BankSearch.Focus();
    }
    void RefreshBank(bool resetScroll)
    {
        BankAll.IsChecked = false;
        string term = BankSearch.Text.Trim();
        StopHover();
        var all = show.Songs.SelectMany(song => song.Clips.Select(clip => (song, clip)))
            .Select((p, i) => new BankItem(p.song, p.clip, i + 1)).ToList();
        if (ShowOnly.IsChecked != true)
        {
            int offset = all.Count;
            all.AddRange(extraClips.Select((item,i) => item with { Number = offset + i + 1 }));
        }
        BankTotal.Text = (show.Cues.Count() + extraClips.Count).ToString();
        bankItems = all.Where(x => term.Length == 0 || CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            $"{x.Clip.Name} {x.Song.Name} {Path.GetFileName(x.Clip.File)}", term,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0).ToList();
        if (bankSelection != null && !bankItems.Contains(bankSelection)) SelectBankClip(null);
        BankCount.Text = term.Length > 0 ? $"{bankItems.Count} of {all.Count}" :
            bankItems.Count == 1 ? "1 clip" : $"{bankItems.Count} clips";
        BankAll.IsEnabled = bankItems.Count > 0;
        BankAdd.IsEnabled = bankSelection != null;
        BankEmpty.Text = bankItems.Count > 0 ? "" : term.Length == 0 ? "No clips in this show yet" : "No matching clips";
        bankCards.Clear(); BankTiles.Children.Clear();
        BankTiles.Height = Math.Ceiling(bankItems.Count / (double)BankColumns) * SlotHeight;
        if (resetScroll) BankScroll.ScrollToTop();
        FillBank();
    }
    void BankScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange != 0) StopHover();
        FillBank();
    }
    void BankWheel(object sender, MouseWheelEventArgs e)
    {
        BankScroll.ScrollToVerticalOffset(BankScroll.VerticalOffset - Math.Sign(e.Delta) * SlotHeight);
        e.Handled = true;
    }
    void FillBank()
    {
        if (!bankOpen) return;
        var (first, end) = VisibleSlots(BankScroll, bankItems.Count, BankColumns);
        foreach (int i in bankCards.Keys.Where(i => i < first || i >= end).ToArray())
        {
            BankTiles.Children.Remove(bankCards[i].Button);
            bankCards.Remove(i);
        }
        for (int i = first; i < end; i++)
        {
            if (bankCards.ContainsKey(i)) continue;
            var card = BuildBankCard(bankItems[i]);
            bankCards.Add(i, card);
            Canvas.SetLeft(card.Button, i % BankColumns * BankWidth + 4);
            Canvas.SetTop(card.Button, i / BankColumns * SlotHeight + 3);
            BankTiles.Children.Add(card.Button);
            MarkBankCard(card);
        }
        // Share the console's low-priority decoder. Don't enqueue the entire show.
        thumbnails.Request(bankCards.Where(kv => kv.Value.Pending)
            .OrderBy(kv => Math.Abs((kv.Key / BankColumns + .5) * SlotHeight - BankScroll.VerticalOffset - BankScroll.ViewportHeight / 2))
            .Select(kv => kv.Value.Path));
    }
    BankCard BuildBankCard(BankItem item)
    {
        var button = Sheet.Btn("", () => { StopHover(); SelectBankClip(item); });
        button.Width = BankWidth - 8; button.Height = SlotHeight - 6;
        button.Margin = new(0); button.Padding = new(2);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.MouseEnter += (_, _) => ScheduleHover(item, button);
        button.MouseLeave += (_, _) => { if (hoverItem == item) StopHover(); };
        button.ContextMenu = new ContextMenu();
        button.ContextMenuOpening += (_, _) =>
        {
            StopHover();
            FillSongMenu(button.ContextMenu, item);
        };
        System.Windows.Automation.AutomationProperties.SetName(button, $"Preview {item.Clip.Name} in {item.Song.Name}");
        var image = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var fallback = new TextBlock { Text = "Loading…", HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = BrushOf("Muted"), FontSize = 12 };
        var mark = new TextBlock { Foreground = BrushOf("Ink"), FontSize = 11, FontWeight = FontWeights.Bold };
        var badge = new Border { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(4), CornerRadius = new(4), Padding = new(5, 2, 5, 2), Child = mark };
        var number = new Border { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
            Background = numberFill, Margin = new(4), CornerRadius = new(4), Padding = new(5, 2, 5, 2),
            Child = new TextBlock { Text = item.Number.ToString("00"), FontSize = 11, FontWeight = FontWeights.Bold } };
        var preview = new Grid { Height = 76, ClipToBounds = true, Background = BrushOf("Ink"),
            Children = { image, fallback, number, badge } };
        button.Content = new Border { Background = tileFill, CornerRadius = new(5), Child = new StackPanel { Children = {
            preview,
            new TextBlock { Text = item.Clip.Name, Margin = new(7, 2, 7, 0), FontSize = 13, FontWeight = FontWeights.SemiBold },
            new TextBlock { Text = item.Song.Name, Margin = new(7, 0, 7, 2), FontSize = 11,
                FontWeight = FontWeights.Normal, Foreground = BrushOf("Muted") }
        } } };
        return new(item, item.PathIn(show), button, image, fallback, badge, mark);
    }
    void MarkBankCard(BankCard card)
    {
        bool live = card.Item.Clip == transport.Live?.Clip, next = card.Item.Clip == transport.Standby?.Clip;
        bool missing = card.Missing;
        card.State.Text = live ? "● LIVE" : missing ? "MISSING" : next ? "NEXT" : "";
        card.Badge.Visibility = card.State.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        card.Badge.Background = BrushOf(live ? "Mint" : missing ? "Red" : "Gold");
        card.Button.Background = BankAll.IsChecked == true || bankSelection == card.Item ? BrushOf("Mint") : edge;
    }
    void ReleaseBankPreview()
    {
        bankPreview?.Dispose(); bankPreview = null; bankPlaying = false;
        BankSurface.Visibility = Visibility.Collapsed;
        BankSurface.Release();
        BankTake.IsEnabled = false;
    }
    void SelectBankClip(BankItem? item)
    {
        ReleaseBankPreview();
        bankSelection = item;
        BankAdd.IsEnabled = BankAll.IsChecked == true || item != null;
        BankLocate.IsEnabled = item is { External: null };
        BankTitle.Text = item?.Clip.Name ?? "Private preview";
        BankTitle.ToolTip = BankTitle.Text;
        BankSong.Text = item?.Song.Name ?? "Live playback continues";
        BankSong.ToolTip = BankSong.Text;
        BankHint.Text = "Hover to preview\nRight-click to assign";
        foreach (var card in bankCards.Values) MarkBankCard(card);
        if (item == null) return;
        BankHint.Text = "Loading…";
        try { bankPreview = BankScene(item); }
        catch (Exception) { BankHint.Text = "Preview unavailable"; }
    }
    void BankTick(double now, double dt)
    {
        HoverTick(now, dt);
        if (bankPreview == null) return;
        try
        {
            var scene = bankPreview;
            scene.Follow(show.MixFor(scene.Song, scene.Clip), default, dt);
            scene.Update(mixer, now);
            if (scene.Error != null) throw new InvalidDataException(scene.Error);
            if (!scene.Ready) return;
            if (!bankPlaying)
            {
                scene.Play(now); bankPlaying = true;
                BankSurface.Visibility = Visibility.Visible;
            }
            BankSurface.Render(mixer, scene.Frame);
            BankTake.IsEnabled = bankSelection is { External: null } && !busy && !editing && !transport.Mixing && !transport.Waiting;
        }
        catch (Exception)
        {
            ReleaseBankPreview();
            BankHint.Text = "Preview unavailable";
        }
    }
    void LocateBankClip(object sender, RoutedEventArgs e)
    {
        if (bankSelection is not { External: null } item || busy || editing) return;
        int index = item.Song.Clips.IndexOf(item.Clip);
        if (index < 0) return;
        BankToggle.IsChecked = false;
        SetToggle.IsChecked = true;
        Browse(item.Song);
        // Wait for the song's scroll position to be restored before revealing the requested row.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (closed || selected != item.Song || bankOpen) return;
            songMarks[item.Song].BringIntoView();
            Reveal(index);
            Status($"{item.Song.Name}   •   Clip {index + 1:00}   {item.Clip.Name}");
        }));
    }
    void TakeBankClip(object sender, RoutedEventArgs e)
    {
        if (bankSelection == null || !BankTake.IsEnabled) return;
        var clip = bankSelection.Clip;
        LocateBankClip(sender, e);
        Cue(clip);
    }
}
