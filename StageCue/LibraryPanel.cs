namespace StageCue;

public partial class Desk
{
    StockApi stock = null!;
    bool library, searching;
    LibraryPage? results;
    LibraryQuery? lastQuery;
    int page = 1, part;
    CancellationTokenSource? searchCancel, posterCancel;
    ResultClip? chosen;
    readonly Dictionary<string, Image> posterViews = [];
    readonly Dictionary<string, Border> resultViews = [];
    HashSet<string> favorites = [];
    string[] catalogSongs = [];
    string? LibrarySong => Providers.SelectedIndex >= 6 ? catalogSongs.ElementAtOrDefault(Providers.SelectedIndex - 6) : null;
    void InitLibrary()
    {
        if (!smoke) stock = new(new LibraryStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StageCue", "Library")));
        OrientationFilter.ItemsSource = new[] { "All shapes", "Landscape", "Portrait", "Square" };
        QualityFilter.ItemsSource = new[] { "Any size", "720p or more", "1080p" };
        DurationFilter.ItemsSource = new[] { "Any length", "Up to 10 s", "11 – 30 s", "Over 30 s" };
        DurationFilter.SelectedIndex = QualityFilter.SelectedIndex = OrientationFilter.SelectedIndex = 0;
    }
    void Note(string value) { LibraryNote.Text = value; LibraryNote.ToolTip = value; }
    void OpenLibrary(object s, RoutedEventArgs e)
    {
        if (library || busy || editing) return;
        if (bankOpen) BankToggle.IsChecked = false;
        ClosePad();
        CancelPointer();
        var store = stock.Store;
        var sources = new List<string> { "Both services", "Pixabay", "Pexels", "Offline demo", "★  Favorites" };
        catalogSongs = [];
        if (stock.HasLoops)
        {
            sources.Add("Installed loops");
            try
            {
                catalogSongs = stock.InstalledLoops().Select(x => x.Song).OfType<string>()
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
                sources.AddRange(catalogSongs.Select(x => "♫  " + x));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            { Status("Could not read installed loops • " + ex.Message); }
        }
        Providers.ItemsSource = sources;
        int collection = Array.FindIndex(catalogSongs, x => x == selected?.Name);
        Providers.SelectedIndex = collection >= 0 ? 6 + collection :
            store.Has(StockApi.Bay) || store.Has(StockApi.Pex) ? 0 : stock.HasLoops ? 5 : 3;
        Term.Clear();
        library = true;
        DeckDisplays.Visibility = TransportTools.Visibility = DeskTools.Visibility = OpenStock.Visibility = Visibility.Collapsed;
        LibraryShelf.Visibility = PrivatePanel.Visibility = LibraryTools.Visibility = Visibility.Visible;
        BoardHint.Text = LibraryHint;
        Status("Library open • live video and backing continue");
        chosen = null;
        PrivateTitle.Text = "Choose a clip"; PrivateSize.Text = "Only you see this preview";
        Transfer.Text = "Idle"; PrivateLinks.Children.Clear();
        RefreshActions(); ResetResults();
        if (Providers.SelectedIndex >= 3) _ = RunSearch();
    }
    void HideLibrary(object s, RoutedEventArgs e)
    {
        if (importing) { StopPrivate(s, e); Status("Cancelling the import • wait for cleanup"); return; }
        ShutdownLibrary();
        DeckDisplays.Visibility = TransportTools.Visibility = DeskTools.Visibility = OpenStock.Visibility = Visibility.Visible;
        LibraryShelf.Visibility = PrivatePanel.Visibility = LibraryTools.Visibility = Visibility.Collapsed;
        BoardHint.Text = Instructions; Keyboard.ClearFocus(); Focus();
        Status(dirty ? "Back on console • Save to keep changes" : "Back on console • cues enabled");
    }
    void ShutdownLibrary()
    {
        library = false; CancelResult(); searchCancel?.Cancel(); posterCancel?.Cancel();
        StopMedia(); chosen = null;
    }
    void ResetResults()
    {
        searchCancel?.Cancel(); posterCancel?.Cancel(); searching = false;
        results = null; page = 1; part = 0; lastQuery = null;
        StockCards.Children.Clear(); resultViews.Clear(); posterViews.Clear();
        PageBack.IsEnabled = PageNext.IsEnabled = false; FindVideos.Content = "Search"; PageText.Text = "";
        StockEmpty.Text = "Enter a keyword and press Search";
        WebSearch.Visibility = LibrarySong == null ? Visibility.Visible : Visibility.Collapsed;
        UseSong.Visibility = LibrarySong == null ? Visibility.Collapsed : Visibility.Visible;
        RefreshActions();
        Note("Pixabay and Pexels use separate API keys. Try Offline demo without an account.");
        if (Providers.SelectedIndex is 0 or 2 && !stock.Store.Has(StockApi.Pex))
            Note("Pexels has paused new keys. Use an existing key or web search, then drop files from Explorer.");
        if (Providers.SelectedIndex == 1 && !stock.Store.Has(StockApi.Bay)) StockEmpty.Text = "Set up Pixabay under API keys to search for videos";
    }
    void ChangeProvider(object s, SelectionChangedEventArgs e)
    {
        if (!library) return;
        ResetResults();
        if (Providers.SelectedIndex >= 3) { Term.Clear(); _ = RunSearch(); }
    }
    void OpenStars(object s, RoutedEventArgs e)
    {
        if (Providers.SelectedIndex == 4) _ = RunSearch();
        else Providers.SelectedIndex = 4;
    }
    void TermChange(object s, TextChangedEventArgs e) { if (Prompt != null) Prompt.Visibility = Term.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; }
    void SearchKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.IsRepeat) { e.Handled = true; SearchClick(s, e); }
    }
    void SearchClick(object s, RoutedEventArgs e)
    {
        if (searching) { searchCancel?.Cancel(); return; }
        _ = RunSearch();
    }
    LibraryQuery Query() => new(Providers.SelectedIndex, Term.Text.Trim(), OrientationFilter.SelectedIndex, QualityFilter.SelectedIndex, DurationFilter.SelectedIndex) { Song = LibrarySong };
    async Task RunSearch(int target = 1, bool fromBack = false)
    {
        searchCancel?.Cancel(); posterCancel?.Cancel();
        var cts = searchCancel = new();
        var query = Query();
        searching = true; FindVideos.Content = "Cancel";
        PageNext.IsEnabled = PageBack.IsEnabled = false;
        StockCards.Children.Clear(); resultViews.Clear(); posterViews.Clear();
        StockEmpty.Text = "Searching…"; Note("Loading video results…");
        try
        {
            var data = await stock.Search(query, target, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (!library || searchCancel != cts) return;
            results = data; lastQuery = query; page = target; part = fromBack ? Math.Max(0, (data.Items.Count - 1) / 5) : 0;
            DisplayResults();
        }
        catch (OperationCanceledException)
        {
            if (cts == searchCancel && library) { StockEmpty.Text = "Search cancelled"; Note("Press Search to try again."); }
        }
        catch
        {
            if (cts == searchCancel && library) { StockEmpty.Text = "Could not load results"; Note("Check the connection, local storage and API keys."); }
        }
        finally
        {
            if (cts == searchCancel) { searching = false; FindVideos.Content = "Search"; searchCancel = null; }
            cts.Dispose();
        }
    }
    void PreviousPage(object s, RoutedEventArgs e)
    {
        if (Query() != lastQuery) { _ = RunSearch(); return; }
        if (part > 0) { part--; DisplayResults(); } else if (page > 1) _ = RunSearch(page - 1, true);
    }
    void ForwardPage(object s, RoutedEventArgs e)
    {
        if (Query() != lastQuery) { _ = RunSearch(); return; }
        if ((part + 1) * 5 < (results?.Items.Count ?? 0)) { part++; DisplayResults(); } else if (results?.More == true) _ = RunSearch(page + 1);
    }
    void DisplayResults()
    {
        if (results == null) return;
        posterCancel?.Cancel();
        var token = (posterCancel = new()).Token;
        StockCards.Children.Clear(); posterViews.Clear(); resultViews.Clear();
        try { favorites = stock.Store.Favorites().Select(x => x.Key).ToHashSet(); } catch { favorites = []; }
        var items = results.Items.Skip(5 * part).Take(5).ToList();
        foreach (var x in items) StockCards.Children.Add(ResultCard(x, token));
        PageText.Text = $"Page {page}" + (results.Items.Count > 5 ? $" · {part + 1}/2" : "");
        PageNext.IsEnabled = (part + 1) * 5 < results.Items.Count || results.More;
        PageBack.IsEnabled = page > 1 || part > 0;
        StockEmpty.Text = items.Count > 0 ? "" : lastQuery?.Source == 4 ? "No matching favorites • use the star on a result" :
            lastQuery?.Source >= 5 ? "No matching loops • try another keyword or check the filters" :
            lastQuery?.Source < 3 && lastQuery.Keyword == "" ? "Enter a keyword to search" :
            results.More ? "No matches on this page • try Next or broaden the filters" : "No matching videos • check the filters or API keys";
        Note(results.Status);
    }
    async void LoadPoster(ResultClip item, Image target, TextBlock label, CancellationToken token)
    {
        try
        {
            var still = await stock.Poster(item, token);
            if (token.IsCancellationRequested) return;
            target.Source = still; label.Text = still == null ? "Click to preview" : "";
        }
        catch { if (!token.IsCancellationRequested) label.Text = "Click to preview"; }
    }
    Border ResultCard(ResultClip x, CancellationToken token)
    {
        var card = new Border { CornerRadius = new(7), Margin = new(3, 0, 3, 0), Padding = new(2), Background = tileFill, BorderThickness = new(2), BorderBrush = x == chosen ? BrushOf("Mint") : edge, Cursor = Cursors.Hand };
        var pane = new DockPanel(); card.Child = pane;
        var credit = new DockPanel { Height = 22, Margin = new(0, 1, 0, 0) };
        DockPanel.SetDock(credit, Dock.Bottom); pane.Children.Add(credit);
        Credits(credit, x.By);
        var visual = new Grid { Background = BrushOf("Ink"), ClipToBounds = true };
        var still = new Image { Stretch = Stretch.UniformToFill };
        var fallback = new TextBlock { Text = "Loading…", HorizontalAlignment = HorizontalAlignment.Center, Foreground = BrushOf("Muted"), FontSize = 12 };
        visual.Children.Add(still); visual.Children.Add(fallback);
        var star = new Button();
        void ColorStar()
        {
            star.Content = favorites.Contains(x.Key) ? "★" : "☆";
            star.Foreground = favorites.Contains(x.Key) ? BrushOf("Gold") : Brushes.White;
        }
        ColorStar();
        star.Click += (_, _) =>
        {
            try
            {
                stock.Store.Toggle(x); favorites = stock.Store.Favorites().Select(r => r.Key).ToHashSet(); ColorStar();
                if (Providers.SelectedIndex == 4) _ = RunSearch();
                else Note(favorites.Contains(x.Key) ? "Added to Favorites on this PC." : "Removed from Favorites.");
            }
            catch { Note("Could not save favorites. Check local storage."); }
        };
        star.Background = numberFill; star.HorizontalAlignment = HorizontalAlignment.Right; star.VerticalAlignment = VerticalAlignment.Top;
        star.Margin = new(4); star.Padding = new(5, 0, 5, 0); star.FontSize = 19; star.MinHeight = 27; star.ToolTip = "Toggle favorite";
        visual.Children.Add(star);
        var strip = new Border { Background = numberFill, VerticalAlignment = VerticalAlignment.Bottom, Padding = new(5, 2, 5, 3) };
        var row = new DockPanel();
        var time = new TextBlock { Text = x.Duration + " s", FontSize = 11, Foreground = BrushOf("Muted"), Margin = new(4, 0, 0, 0) };
        DockPanel.SetDock(time, Dock.Right); row.Children.Add(time);
        row.Children.Add(new TextBlock { Text = x.Title, FontSize = 12, FontWeight = FontWeights.SemiBold });
        strip.Child = row; visual.Children.Add(strip); pane.Children.Add(visual);
        card.ToolTip = $"{x.Title}  •  {x.Resolution}\nClick to preview privately or drag into your song.";
        card.MouseEnter += (_, _) => card.BorderBrush = BrushOf("Mint");
        card.MouseLeave += (_, _) => card.BorderBrush = x == chosen ? BrushOf("Mint") : edge;
        card.MouseLeftButtonDown += (_, e) => PressResult(x, card, e);
        resultViews[x.Key] = card; posterViews[x.Key] = still;
        LoadPoster(x, still, fallback, token); return card;
    }
}
