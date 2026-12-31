namespace StageCue;

public partial class Desk
{
    void EditAutoplay(object sender, RoutedEventArgs e) => Dialog(() =>
    {
        if (selected is not { } song) return;
        var sheet = new Sheet(this, "Autoplay", 465);
        sheet.Label(song.Name, "Mint");
        sheet.Label("Seconds per scene after each transition");
        var field = sheet.Add(new TextBox { Text = song.AutoplaySeconds.ToString(), MaxLength = 4, Padding = new(8, 5, 8, 5) });
        var repeat = sheet.Add(new CheckBox
        {
            Content = "Repeat this song after the last scene", IsChecked = song.RepeatSong,
            Foreground = Brushes.WhiteSmoke, Margin = new(0, 16, 0, 6)
        });
        sheet.Label("Leave repeat off to hold the last scene. Blackout pauses the timer.");
        bool live = transport.Live?.Song == song;
        sheet.Label(live ? "Start keeps the current scene and starts its timer now." :
            "Start takes the first scene live. Enable on cue waits until you play this song.", "Gold");
        if (AutoRun.IsChecked == true) sheet.Label("Enabling song autoplay switches off Auto 12s for the full setlist.", "Gold");
        var message = sheet.Label("Choose 1 to 3,600 seconds.");
        int seconds = 0;
        bool enabled = true, start = false;
        void Apply(bool play)
        {
            if (!int.TryParse(field.Text, out seconds) || seconds is < 1 or > 3600)
            {
                message.Text = "Enter a whole number from 1 to 3,600.";
                message.Foreground = BrushOf("Red"); field.Focus(); field.SelectAll(); return;
            }
            start = play; sheet.DialogResult = true;
        }
        var run = Sheet.Btn("Start autoplay", () => Apply(true), true);
        run.IsEnabled = song.Clips.Count != 0;
        var arm = Sheet.Btn("Enable on cue", () => Apply(false));
        arm.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        sheet.Row(run, arm);
        var stop = Sheet.Btn("Turn off", () => { enabled = false; seconds = song.AutoplaySeconds; sheet.DialogResult = true; });
        stop.Visibility = song.Autoplay ? Visibility.Visible : Visibility.Collapsed;
        sheet.Row(stop, Sheet.Btn("Cancel", sheet.Close));
        sheet.Loaded += (_, _) => { field.Focus(); field.SelectAll(); };
        if (sheet.ShowDialog() != true) return;
        SetSongTimer(song, enabled, seconds, enabled ? repeat.IsChecked == true : song.RepeatSong, start);
    });

    void SetSongTimer(Song song, bool enabled, int seconds, bool repeat, bool start)
    {
        if (transport.Mixing || transport.Waiting) { Status("Wait for the transition to finish"); return; }
        if (song.Autoplay != enabled || song.AutoplaySeconds != seconds || song.RepeatSong != repeat)
        {
            song.Autoplay = enabled;
            song.AutoplaySeconds = seconds;
            song.RepeatSong = repeat;
            Dirty();
        }
        if (enabled) AutoRun.IsChecked = false;
        timedClip = transport.Live?.Clip;
        autoAt = Now + Interval;
        transport.Refresh();
        RenderList();
        if (enabled && start && song != transport.Live?.Song && song.Clips.Count != 0)
            Cue(song.Clips[0]);
        else
            Status(enabled ? $"{song.Name}   •   Autoplay every {seconds}s   •   Ctrl+S to save" : $"Autoplay off   •   {song.Name}");
    }
}
