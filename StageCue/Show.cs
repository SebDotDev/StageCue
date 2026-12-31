using System.Text.Json;
using System.Text.Json.Serialization;
namespace StageCue;

public class Item
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MixOverrides? Mix { get; set; }
    public override string ToString() => Name;
}
public sealed class Clip : Item
{
    public string File { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Credit? Credit { get; set; }
    public bool Loop { get; set; } = true;
    public List<Layer> Layers { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public LayerLayout? Layout { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PaintStroke>? Drawing { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ParticleReaction? ParticleAudio { get; set; }
    [JsonIgnore] public bool IsStill => Layer.IsImage(File);
    [JsonIgnore] public LayerLayout Order => Layout ?? LayerLayout.Default(Layers.Count);
    public int AddLayer(Layer layer)
    {
        // Keep any frontmost drawing and adjustment layers above the new media.
        var order = Order;
        int slot = Layers.Count + 2;
        while (slot - 1 == order.Paint || slot - 1 == order.Fx) slot--;
        Layers = [.. Layers, layer];
        if (Layout != null) Layout = order with
        {
            Paint = order.Paint >= slot ? order.Paint + 1 : order.Paint,
            Fx = order.Fx >= slot ? order.Fx + 1 : order.Fx
        };
        return slot;
    }
    public void RemoveLayer(int position)
    {
        var order = Order;
        if (position < 0 || position >= Layers.Count + 2 || position == order.Paint || position == order.Fx)
            throw new ArgumentOutOfRangeException(nameof(position));
        Layers.RemoveAt(order.MediaIndex(position));
        var next = order.RemoveMedia(position);
        // Don't leave an invisible base after removing its last replacement.
        if (Layers.Count == 0 && next.BaseOpacity == 0) next = next with { BaseOpacity = 1 };
        Layout = next == LayerLayout.Default(Layers.Count) ? null : next;
    }
    [JsonIgnore] public IEnumerable<string> Files => Layers.Select(l => l.File).Prepend(File);
}
// Positions run from the base toward the viewer. The media list fills the two special layers' gaps.
public sealed record LayerLayout(int Paint, int Fx, float PaintOpacity = 1, BlendMode PaintBlend = BlendMode.Normal,
    float FxOpacity = 1, float BaseOpacity = 1)
{
    public static LayerLayout Default(int media) => new(media + 1, media);
    public bool Valid(int count) => Paint != Fx && Paint >= 0 && Fx >= 0 && Math.Max(Paint, Fx) <= count + 1 &&
        PaintOpacity is >= 0 and <= 1 && FxOpacity is >= 0 and <= 1 && BaseOpacity is >= 0 and <= 1 && Enum.IsDefined(PaintBlend);
    public int MediaIndex(int position) => position - (position > Paint ? 1 : 0) - (position > Fx ? 1 : 0);
    public LayerLayout Swap(int a, int b)
    {
        int Move(int i) => i == a ? b : i == b ? a : i;
        return this with { Paint = Move(Paint), Fx = Move(Fx) };
    }
    public LayerLayout RemoveMedia(int position) => this with
    {
        Paint = Paint > position ? Paint - 1 : Paint, Fx = Fx > position ? Fx - 1 : Fx
    };
}
public enum BlendMode { Normal, Screen, Add }
public sealed record Layer
{
    public const int Limit = 3;
    public static Layer FromClip(Clip clip) => new() { File = clip.File, Credit = clip.Credit, Loop = clip.Loop, Opacity = clip.IsStill ? 1 : .5f };
    public required string File { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Credit? Credit { get; init; }
    public bool Loop { get; set; } = true;
    public BlendMode Blend { get; set; }
    public float Opacity { get; set; } = .5f;
    public float Size { get; set; } = 1;
    public float X { get; set; }
    public float Y { get; set; }
    public static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";
    [JsonIgnore] public bool IsStill => IsImage(File);
}
public sealed class Song : Item
{
    public string? Track { get; set; }
    public List<Clip> Clips { get; set; } = [];
    public bool Autoplay { get; set; }
    public int AutoplaySeconds { get; set; } = 12;
    public bool RepeatSong { get; set; } = true;

    internal Clip? AutoNext(Clip current)
    {
        int index = Clips.IndexOf(current);
        if (index < 0 || Clips.Count < 2) return null;
        return index + 1 < Clips.Count ? Clips[index + 1] : RepeatSong ? Clips[0] : null;
    }
}
public enum Command { Next, Blackout, Cue, SongNext, PlayPause, Stop, ToggleReactive, StartBacking }
public sealed record Mapping(string Input, Command Action, Guid? Target = null);
public sealed class Show
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "Untitled";
    public List<Song> Songs { get; set; } = [];
    public double Seconds { get; set; } = 1.2;
    public bool Dip { get; set; }
    public bool Reactive { get; set; } = true;
    public double Glow { get; set; } = .25;
    public double Light { get; set; } = 1;
    public double Lines { get; set; }
    public double Sensitivity { get; set; } = 1.5;
    public double BackingLevel { get; set; } = 1;
    public double Speed { get; set; } = 1;
    public AudioEffects Effects { get; set; } = new();
    [JsonIgnore] public SceneMix Defaults
    {
        get => new(Glow, Light, Lines, Sensitivity, BackingLevel, Reactive, Effects, Speed);
        set
        {
            Glow = value.Glow; Light = value.Light; Lines = value.Lines; Sensitivity = value.Sensitivity;
            BackingLevel = value.BackingLevel; Reactive = value.Reactive; Effects = value.Effects; Speed = value.Speed;
        }
    }
    // The show switch (including its MIDI binding) bypasses all reactions without erasing local choices.
    public SceneMix SongDefaults(Song? song)
    {
        var basis = Defaults with { Reactive = true };
        return song?.Mix?.Apply(basis) ?? basis;
    }
    public SceneMix MixFor(Song? song, Clip? clip)
    {
        var parent = SongDefaults(song);
        var mix = clip?.Mix?.Apply(parent) ?? parent;
        return Reactive ? mix : mix with { Reactive = false };
    }
    public List<Mapping> Bindings { get; set; } = [new("Key Space", Command.Next), new("Key B", Command.Blackout)];
    [JsonIgnore] public string Manifest { get; set; } = "";
    [JsonIgnore] public string Folder => Path.GetDirectoryName(Manifest)!;
    [JsonIgnore] public IEnumerable<Clip> Cues => Songs.SelectMany(s => s.Clips);
    [JsonIgnore] public IEnumerable<string> Files => Cues.SelectMany(c => c.Files).Concat(Songs.Select(s => s.Track).OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase);
    public Song? Owner(Clip? c) => c == null ? null : Songs.Find(s => s.Clips.Contains(c));
    public Clip? Resolve(Mapping m, Clip? live)
    {
        if (m.Action == Command.Cue) return Cues.FirstOrDefault(c => c.Id == m.Target);
        if (m.Action == Command.SongNext)
        {
            var song = Songs.Find(s => s.Id == m.Target);
            if (song == null) return null;
            int i = live == null ? -1 : song.Clips.IndexOf(live);
            return song.Clips.ElementAtOrDefault(i + 1);
        }
        if (m.Action != Command.Next) return null;
        return live == null ? Cues.FirstOrDefault() : Cues.SkipWhile(c => c != live).Skip(1).FirstOrDefault();
    }
    public Clip? Next(Clip? live) => Resolve(new("", Command.Next), live);
    public Song? BackingSong(Guid? target) => Songs.Find(s => s.Id == target && s.Track != null);
    public bool HasTarget(Mapping m) => m.Action switch
    {
        Command.SongNext => Songs.Any(x => x.Id == m.Target),
        Command.StartBacking => BackingSong(m.Target) != null,
        Command.Cue => Cues.Any(x => x.Id == m.Target),
        _ => Enum.IsDefined(m.Action) && m.Target == null
    };
    public void Bind(Mapping? old, Mapping m)
    {
        if (Bindings.Any(x => x != old && x.Input == m.Input)) throw new InvalidOperationException("That input is already assigned. Select its row to change it.");
        if (!HasTarget(m) || string.IsNullOrWhiteSpace(m.Input)) throw new InvalidOperationException("Choose an input and a valid action.");
        if (old != null) Bindings.Remove(old);
        Bindings.Add(m);
    }
    public string PathOf(string file)
    {
        var parts = file.Replace('\\', '/').Split('/');
        if (parts.Length != 2 || parts[0] != "Media" || string.IsNullOrWhiteSpace(parts[1]) || parts[1] is "." or ".." ||
            parts[1].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || parts[1].EndsWith('.') || parts[1].EndsWith(' '))
            throw new InvalidDataException("Use relative Media/filename paths.");
        return Path.Combine(Folder, parts[0], parts[1]);
    }
    public string Import(string source)
    {
        var stem = Path.GetFileNameWithoutExtension(source); var ext = Path.GetExtension(source);
        var file = "Media/" + Path.GetFileName(source);
        Directory.CreateDirectory(Path.Combine(Folder, "Media"));
        if (string.Equals(Path.GetFullPath(source), PathOf(file), StringComparison.OrdinalIgnoreCase)) return file;
        for (int n = 2; File.Exists(PathOf(file)); n++) file = $"Media/{stem} ({n}){ext}";
        File.Copy(source, PathOf(file)); return file;
    }
    public string[] Missing() => Files.Where(x => !File.Exists(PathOf(x))).ToArray();
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static Show Load(string path)
    {
        var data = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(data);
        if (!doc.RootElement.TryGetProperty("Version", out var v) || v.GetInt32() != 1) throw new InvalidDataException("Unsupported show version.");
        var show = JsonSerializer.Deserialize<Show>(data, Json) ?? throw new InvalidDataException();
        show.Manifest = Path.GetFullPath(path); show.Validate(); return show;
    }
    void Validate()
    {
        var ids = new HashSet<Guid>();
        if (Songs == null || Bindings == null || Songs.Any(x => x == null || x.Clips == null || x.Clips.Contains(null!)) || Bindings.Contains(null!))
            throw new InvalidDataException("Incomplete song or binding data.");
        if (Songs.Any(x => x.AutoplaySeconds is < 1 or > 3600))
            throw new InvalidDataException("Choose an autoplay interval between 1 and 3,600 seconds.");
        if (Version != 1 || string.IsNullOrWhiteSpace(Name) || Songs.Cast<Item>().Concat(Cues).Any(x => x.Id == Guid.Empty || !ids.Add(x.Id) || string.IsNullOrWhiteSpace(x.Name)) ||
           Bindings.Any(x => !HasTarget(x) || string.IsNullOrWhiteSpace(x.Input)) || Bindings.Select(m => m.Input).Distinct().Count() != Bindings.Count)
            throw new InvalidDataException("Invalid show names, IDs or input mappings.");
        if (Cues.Any(c => c.Layers == null || c.Layers.Count > Layer.Limit || !c.Order.Valid(c.Layers.Count) || c.Layers.Any(l =>
            l == null || string.IsNullOrWhiteSpace(l.File) || !Enum.IsDefined(l.Blend) ||
            l.Opacity is not (>= 0 and <= 1) || l.Size is not (>= .05f and <= 1) ||
            l.X is not (>= -.5f and <= .5f) || l.Y is not (>= -.5f and <= .5f))))
            throw new InvalidDataException("Invalid clip layers.");
        if (Cues.Any(c => c.Drawing != null && !PaintStroke.Valid(c.Drawing)))
            throw new InvalidDataException("Invalid scene drawing or too many drawing points.");
        if (Cues.Any(c => c.ParticleAudio?.Valid() == false))
            throw new InvalidDataException("Invalid particle audio settings.");
        foreach (var f in Files) _ = PathOf(f);
        if (!Defaults.Valid() || Seconds is not (>= 0 and <= 8) ||
            Songs.Cast<Item>().Concat(Cues).Any(item => item.Mix != null && !item.Mix.Apply(Defaults).Valid()))
            throw new InvalidDataException("Show settings out of range.");
    }
    public static void Write<T>(string path, T data)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(data, Json)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public void Save() { Validate(); Write(Manifest, this); }
    public string CopyTo(string folder)
    {
        if (Directory.Exists(folder)) throw new IOException("Choose a new folder name.");
        Validate();
        Directory.CreateDirectory(Path.Combine(folder, "Media"));
        foreach (var f in Files) File.Copy(PathOf(f), Path.Combine(folder, f));
        var path = Path.Combine(folder, "show.json"); Write(path, this); return path;
    }
}
public sealed class Settings
{
    public string Operator { get; set; } = "";
    public string Output { get; set; } = "";
    public string Midi { get; set; } = "";
    public string Capture { get; set; } = "";
    public string Playback { get; set; } = "";
    public bool AnalyzeMixer { get; set; }
    public double Volume { get; set; } = .65;
    static string Location => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StageCue", "devices.json");
    public static Settings Read()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Location)) ?? new(); } catch { return new(); }
    }
    public void Save() { Directory.CreateDirectory(Path.GetDirectoryName(Location)!); Show.Write(Location, this); }
}
