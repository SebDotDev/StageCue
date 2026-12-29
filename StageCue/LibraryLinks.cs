namespace StageCue;

public partial class Desk
{
    void Credits(DockPanel box, Credit c)
    {
        box.Children.Clear();
        Button CreditLink(string label, string url, string color)
        {
            var button = Sheet.Btn("", () => Visit(url));
            button.Content = new TextBlock { Text = label + " ↗", MaxWidth = color == "Mint" ? 70 : 95, FontSize = 12 };
            button.ToolTip = label; button.Foreground = BrushOf(color); button.Background = Brushes.Transparent; button.Padding = new(3, 0, 3, 0); button.Margin = new(0); button.MinHeight = 18;
            return button;
        }
        if (c.Provider == "StageCue")
        {
            if (StockApi.SafeHost(c.SourcePage, "esawebb.org"))
            {
                var source = CreditLink("ESA/Webb", c.SourcePage, "Muted");
                source.ToolTip = c.Creator + "\nCC BY 4.0 • Adapted for StageCue";
                box.Children.Add(source);
                box.Children.Add(CreditLink("CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/", "Mint"));
            }
            else box.Children.Add(new TextBlock { Text = "StageCue  /  Original", FontSize = 12,
                Margin = new(4, 0, 0, 0), ToolTip = c.Creator, Foreground = BrushOf("Muted") });
            return;
        }
        var provider = CreditLink(c.Provider, c.SourcePage, "Mint");
        DockPanel.SetDock(provider, Dock.Right); box.Children.Add(provider); box.Children.Add(CreditLink(c.Creator, c.Profile, "Muted"));
    }
    void Visit(string url)
    {
        if (smoke || !StockApi.SafeHost(url, "pixabay.com", "pexels.com", "esawebb.org", "creativecommons.org")) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Status("Could not open the default browser."); }
    }
    void VisitBay(object s, RoutedEventArgs e) => Visit("https://pixabay.com/videos/");
    void VisitPex(object s, RoutedEventArgs e) => Visit("https://www.pexels.com/videos/");
    void WebClick(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Term.Text)) { Note("Enter a keyword first. The search opens in your browser."); return; }
        Visit(StockApi.WebSearch(Term.Text));
        Note("Download your chosen clip in the browser, then drag it from Explorer to your song.");
    }
    Sheet BuildKeySheet()
    {
        var dlg = new Sheet(this, "Video API keys", 590);
        dlg.Label("Stored on this PC with Windows user protection. Leave a field empty to keep its current key.");
        void Section(string provider, string help, string url)
        {
            var status = dlg.Label("", "Mint");
            void Update() => status.Text = provider + (stock.Store.Has(provider) ? "   •   Key saved" : "   •   No key");
            Update(); dlg.Label(help);
            var pass = dlg.Add(new PasswordBox { MaxLength = 512, Padding = new(8, 5, 8, 5), FontSize = 15, Foreground = Brushes.White, Background = BrushOf("Ink"), CaretBrush = Brushes.White });
            void Change(bool remove)
            {
                try
                {
                    if (remove) stock.Store.RemoveKey(provider); else stock.Store.SaveKey(provider, pass.Password);
                    Update();
                }
                catch (LibraryProblem ex) { status.Text = ex.Message; }
                catch { status.Text = "Could not change key. Check Windows profile and disk space."; }
                finally { pass.Clear(); }
            }
            dlg.Row(Sheet.Btn("Save key", () => Change(false), true), Sheet.Btn("Remove", () => Change(true)), Sheet.Btn(provider == StockApi.Bay ? "Get Pixabay key ↗" : "Pexels API status ↗", () => Visit(url)));
        }
        Section(StockApi.Bay, "Log in to Pixabay and copy the key from its API documentation.", StockApi.BaySite);
        Section(StockApi.Pex, "New Pexels keys are paused. Existing keys work. Without a key, search on the web and drop downloaded files from Explorer.", StockApi.PexSite);
        dlg.Row(Sheet.Btn("Done", dlg.Close));
        return dlg;
    }
    void KeySetup(object s, RoutedEventArgs e) => Dialog(() =>
    {
        BuildKeySheet().ShowDialog(); ResetResults();
        if (stock.Store.Has(StockApi.Bay) || stock.Store.Has(StockApi.Pex)) Providers.SelectedIndex = 0;
        else if (Providers.SelectedIndex >= 3) _ = RunSearch();
    });
}
