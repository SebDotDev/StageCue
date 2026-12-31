using System.Globalization;
using System.Text.Json;
namespace StageCue;

internal enum BrushMode { Trail, Follow, Keep }

// Operator preference, separate from the strokes and media stored in a show.
internal sealed record BrushPreset(PaintStroke Brush, BrushMode Mode, double Fade)
{
    static string Location => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StageCue", "brush.json");

    public static BrushPreset? Read(string? path = null)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<BrushPreset>(File.ReadAllText(path ?? Location), Show.Json);
            return saved is { Fade: >= .3 and <= 5, Brush.Points.Count: 0 } && Enum.IsDefined(saved.Mode) &&
                saved.Brush.ValidBrush() ? saved : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    public void Save(string? path = null)
    {
        path ??= Location;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Show.Write(path, this);
    }
}

public partial class Desk
{
    internal BrushPreset? LastBrush { get; private set; }
    internal void RememberBrush(BrushPreset preset)
    {
        LastBrush = preset;
        if (smoke) return;
        try { preset.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("Brush settings kept in memory only. " + e.Message);
        }
    }
}

// Keep keyboard shortcuts out of the color entry field while the console is live.
public sealed class HexButton : Button
{
    public int Rgb { get; private set; }
    public bool Rainbow { get; private set; }
    public Action<int>? Picked { get; set; }
    public HexButton()
    {
        SetResourceReference(StyleProperty, typeof(Button));
        MinHeight = Height = 24; Padding = new(6, 1, 6, 1); FontSize = 12;
        ToolTip = "Enter a custom hex color";
        System.Windows.Automation.AutomationProperties.SetName(this, "Edit brush hex color");
        Click += (_, _) => EditColor();
    }
    static Brush Tint(int rgb) => new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    public int SelectColor(int rgb, bool rainbow)
    {
        Rgb = rgb;
        Rainbow = rainbow;
        var palette = ReactionEditor.Colors;
        var chip = new Border { Width = 14, Height = 14, CornerRadius = new(3), Margin = new(0, 0, 7, 0),
            BorderThickness = new(1), BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            Background = Tint(rgb), Visibility = rainbow ? Visibility.Collapsed : Visibility.Visible };
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children =
            { chip, new TextBlock { Text = rainbow ? "Hex color…" : $"Hex  #{rgb:X6}" } } };
        return rainbow ? palette.Length - 1 : Array.FindIndex(palette, 0, palette.Length - 1, c => c.Rgb == rgb);
    }
    internal static bool TryHex(string text, out int rgb)
    {
        rgb = 0;
        var digits = text.Trim();
        if (digits.StartsWith('#')) digits = digits[1..];
        if (digits.Length == 3) digits = string.Concat(digits.Select(c => new string(c, 2)));
        return digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
    }
    void EditColor()
    {
        var dlg = new Sheet(Window.GetWindow(this), "Brush color", 370);
        var chip = new Border { Width = 42, Margin = new(0, 0, 10, 0), CornerRadius = new(5),
            BorderThickness = new(1), BorderBrush = (Brush)FindResource("Muted") };
        var input = new TextBox { FontSize = 18, FontFamily = new FontFamily("Consolas") };
        System.Windows.Automation.AutomationProperties.SetName(input, "Hex color");
        dlg.Add(new DockPanel { Children = { chip, input } });
        var hint = dlg.Label("Enter #RRGGBB or #RGB. The # is optional.");
        var apply = Sheet.Btn("Apply", () => dlg.DialogResult = true, true);
        apply.IsDefault = true;
        dlg.Row(apply, Sheet.Btn("Cancel", dlg.Close));
        int value = 0;
        input.TextChanged += (_, _) =>
        {
            apply.IsEnabled = TryHex(input.Text, out value);
            chip.Background = apply.IsEnabled ? Tint(value) : Brushes.Transparent;
            hint.Foreground = (Brush)FindResource(apply.IsEnabled ? "Muted" : "Gold");
        };
        input.Text = Rainbow ? "#FFFFFF" : $"#{Rgb:X6}";
        dlg.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        if (dlg.ShowDialog() == true) Picked?.Invoke(value);
    }
}
