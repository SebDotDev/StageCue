using System.Text.Json.Serialization;
namespace StageCue;

// A complete, allocation-free snapshot for one side of a transition.
public readonly record struct SceneMix(double Glow, double Light, double Lines, double Sensitivity,
    double BackingLevel, bool Reactive, AudioEffects Effects, double Speed = 1)
{
    public const double MinSpeed = .25, MaxSpeed = 2, SpeedStep = .05;
    public static readonly SceneMix Neutral = new(0, 1, 0, 1, 1, false, new());
    public bool Valid() => Speed is >= MinSpeed and <= MaxSpeed &&
        Glow is >= 0 and <= 1 && Light is >= 0 and <= 2 && Lines is >= 0 and <= 1 &&
        Sensitivity is >= 0 and <= 6 && BackingLevel is >= 0 and <= 1 && Effects.Valid();
}

// An absent row follows its parent, even after the parent changes. Zero is an explicit value.
public sealed record MixOverrides
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Speed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Glow { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Light { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Lines { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Sensitivity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BackingLevel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Reactive { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? ReactiveGlow { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? Brightness { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? Zoom { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? Hue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? Split { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Modulation? Ripple { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ReleaseMs { get; init; }

    public SceneMix Apply(SceneMix parent) => new(
        Glow ?? parent.Glow, Light ?? parent.Light, Lines ?? parent.Lines, Sensitivity ?? parent.Sensitivity,
        BackingLevel ?? parent.BackingLevel, Reactive ?? parent.Reactive,
        new AudioEffects
        {
            Glow = ReactiveGlow ?? parent.Effects.Glow, Brightness = Brightness ?? parent.Effects.Brightness,
            Zoom = Zoom ?? parent.Effects.Zoom, Hue = Hue ?? parent.Effects.Hue,
            Split = Split ?? parent.Effects.Split, Ripple = Ripple ?? parent.Effects.Ripple,
            ReleaseMs = ReleaseMs ?? parent.Effects.ReleaseMs
        }, Speed ?? parent.Speed);
}
