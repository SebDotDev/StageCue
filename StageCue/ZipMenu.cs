using Microsoft.Win32;

namespace StageCue;

public partial class Desk
{
    void OpenZip(object sender, RoutedEventArgs e) => Dialog(ChooseZips);

    void ChooseZips()
    {
        var picker = new OpenFileDialog
        {
            Title = "Open one or more StageCue shows or clip collections",
            Filter = "ZIP archives|*.zip", Multiselect = true
        };
        if (picker.ShowDialog(this) != true) return;

        string[] paths = picker.FileNames;
        var results = new List<ZipImports.Result>();
        var sheet = new Sheet(this, "Opening ZIP", 510);
        var archive = sheet.Label(Path.GetFileName(paths[0]), "Mint");
        var bar = sheet.Add(new ProgressBar { Height = 8, Margin = new(0, 10, 0, 4), Foreground = BrushOf("Mint"), Background = BrushOf("Line") });
        var detail = sheet.Label("Checking ZIP…");
        using var cancel = new CancellationTokenSource();
        var stop = Sheet.Btn("Cancel", sheet.Close);
        sheet.Row(stop);
        Exception? error = null;
        bool complete = false;
        sheet.Closing += (_, e) =>
        {
            if (complete) return;
            e.Cancel = true;
            stop.IsEnabled = false;
            detail.Text = "Cancelling…";
            cancel.Cancel();
        };
        sheet.Loaded += async (_, _) =>
        {
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    string path = paths[i];
                    archive.Text = $"{i + 1} of {paths.Length}   •   {Path.GetFileName(path)}";
                    int last = -1;
                    var progress = new Progress<(string Name, int Percent)>(p =>
                    {
                        if (complete || cancel.IsCancellationRequested) return;
                        bar.Value = p.Percent;
                        detail.Text = $"{p.Percent}%   •   {p.Name}";
                    });
                    void Report(string name, double fraction)
                    {
                        int percent = (int)(100 * fraction);
                        if (percent == last) return;
                        last = percent;
                        ((IProgress<(string, int)>)progress).Report((name, percent));
                    }
                    results.Add(await Task.Run(() => ZipImports.Import(path, ZipImports.Root, Report, cancel.Token)));
                }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            catch (Exception ex) { error = ex; }
            finally { complete = true; sheet.Close(); }
        };
        busy = true;
        try { sheet.ShowDialog(); }
        finally { busy = false; }

        if (results.Count > 0) { LoadCollections(); RenderList(); }
        if (error != null || cancel.IsCancellationRequested)
        {
            string note = results.Count == 0 ? "" : $" {results.Count} completed ZIP(s) are in Imported shows.";
            if (error != null) Warn($"Could not open {Path.GetFileName(paths[results.Count])}.\n{error.Message}" + note);
            else Status("Import cancelled." + note);
            return;
        }

        var first = results.FirstOrDefault(r => !r.Bank);
        if (first != null)
        {
            if (!OpenImported(first.Show)) return;
            Status($"{show.Name}   •   {show.Cues.Count()} clips   •   {BankTotal.Text} in Clip Bank   •   Reopen from File → Imported shows");
        }
        else
        {
            // A collection belongs in the bank. Leave sound, projection, edits and the active show alone.
            ShowOnly.IsChecked = false;
            BankSearch.Clear();
            Dispatcher.BeginInvoke(() =>
            {
                if (closed) return;
                BankToggle.IsChecked = true;
                Status($"Clip Bank   •   {BankTotal.Text} clips   •   Right-click a clip to assign it to a song");
            });
        }
    }

    bool OpenImported(Show data)
    {
        if (string.Equals(data.Manifest, show.Manifest, StringComparison.OrdinalIgnoreCase)) return true;
        if (!Switch()) { Status("Saved in File → Imported shows"); return false; }
        Load(data, true);
        return true;
    }

    void ImportedShows(object sender, RoutedEventArgs e) => Dialog(() =>
    {
        var sheet = new Sheet(this, "Imported shows");
        string? selectedPath = null;
        bool browse = false;
        var paths = ZipImports.Manifests(ZipImports.Root);
        sheet.Label(paths.Length == 0 ? "Open a ZIP to keep its shows and clips on this PC." :
            "Choose a show to open in rehearsal. All imported clips also appear in Clip Bank.");
        foreach (string path in paths)
        {
            try
            {
                var data = StageCue.Show.Load(path);
                var button = Sheet.Btn("", () => { selectedPath = path; sheet.Close(); });
                button.Content = new TextBlock { Text = $"{data.Name}    •    {data.Cues.Count()} clips", MaxWidth = 370 };
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Margin = new(0, 3, 0, 3);
                button.ToolTip = path;
                sheet.Add(button);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            { sheet.Label("Could not open " + path, "Red"); }
        }
        sheet.Row(Sheet.Btn("Open ZIP…", () => { browse = true; sheet.Close(); }, true), Sheet.Btn("Close", sheet.Close));
        sheet.ShowDialog();
        if (browse) ChooseZips();
        else if (selectedPath != null) OpenImported(StageCue.Show.Load(selectedPath));
    });
}
