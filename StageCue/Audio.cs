using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
namespace StageCue;

public enum AudioBand { Full, Bass, Mids, Highs }
// Explicit scene opt-in. Particle travel has its own release, independent of the picture effects.
public sealed record ParticleReaction(bool Enabled = false, AudioBand Band = AudioBand.Bass, float Push = 1, int ReturnMs = 240)
{
    public bool Valid() => Enum.IsDefined(Band) && Push is >= 0 and <= 2 && ReturnMs is >= 50 and <= 1000;
    public float Follow(float current, AudioLevels input, SceneMix mix, double dt)
    {
        if (!Enabled || !mix.Reactive || mix.Sensitivity <= 0 || Push == 0) return 0;
        float raw = new Modulation(Band, 1).Evaluate(input);
        double target = Math.Clamp(raw * mix.Sensitivity, 0, 1);
        double rate = target > current ? 48 : 1000d / ReturnMs;
        float level = (float)(target + (current - target) * Math.Exp(-rate * dt));
        return level < .0001f ? 0 : level;
    }
}
public readonly record struct Modulation(AudioBand Band, float Amount)
{
    public float Evaluate(AudioLevels levels) => Amount * (Band switch
    {
        AudioBand.Bass => levels.Bass, AudioBand.Mids => levels.Mids, AudioBand.Highs => levels.Highs, _ => levels.Full
    });
}
public readonly record struct AudioEffects()
{
    public Modulation Glow { get; init; } = new(AudioBand.Full, 1);
    public Modulation Brightness { get; init; } = new(AudioBand.Full, 1);
    public Modulation Zoom { get; init; } = new(AudioBand.Bass, 0);
    public Modulation Hue { get; init; } = new(AudioBand.Mids, 0);
    public Modulation Split { get; init; } = new(AudioBand.Highs, 0);
    public Modulation Ripple { get; init; } = new(AudioBand.Bass, 0);
    public int ReleaseMs { get; init; } = 167;
    public bool Valid() => ReleaseMs is >= 50 and <= 1000 &&
        new[] { Glow, Brightness, Zoom, Hue, Split, Ripple }.All(m => Enum.IsDefined(m.Band) && m.Amount is >= 0 and <= 1);
}
public readonly record struct AudioLevels(float Full, float Bass, float Mids, float Highs)
{
    public AudioLevels Follow(AudioLevels input, double sensitivity, int releaseMs, double dt)
    {
        double attack = Math.Exp(-dt * 32), release = Math.Exp(-dt * 1000 / releaseMs);
        float Smooth(float current, float raw)
        {
            var target = Math.Clamp(raw * sensitivity, 0, 1);
            return (float)(target + (current - target) * (target > current ? attack : release));
        }
        return new(Smooth(Full, input.Full), Smooth(Bass, input.Bass), Smooth(Mids, input.Mids), Smooth(Highs, input.Highs));
    }
}

// One writer per meter. The visual thread reads only the published envelopes.
public sealed class Spectrum
{
    readonly Complex[] bins = new Complex[1024];
    int offset;
    float peak;
    volatile float level, low, mid, high;
    long time;
    public AudioLevels Levels => Environment.TickCount64 - Interlocked.Read(ref time) < 250 ? new(level, low, mid, high) : default;
    public void Push(float x, int rate)
    {
        peak = Math.Max(peak, Math.Abs(x));
        bins[offset].X = x * (float)FastFourierTransform.HannWindow(offset, 1024);
        bins[offset].Y = 0;
        if (++offset != bins.Length) return;
        offset = 0; FastFourierTransform.FFT(true, 10, bins);
        float bass = 0, mids = 0, highs = 0;
        for (int i = 1; i < bins.Length / 2; i++)
        {
            float energy = bins[i].X * bins[i].X + bins[i].Y * bins[i].Y;
            int hz = i * rate / bins.Length;
            if (hz <= 220) bass += energy;
            else if (hz <= 2000) mids += energy;
            else highs += energy;
        }
        low = Math.Min(1, MathF.Sqrt(bass) * 3.1f);
        mid = Math.Min(1, MathF.Sqrt(mids) * 4);
        high = Math.Min(1, MathF.Sqrt(highs) * 6);
        level = Math.Clamp(low + peak * .65f, 0, 1);
        Interlocked.Exchange(ref time, Environment.TickCount64);
        peak = 0;
    }
}
public sealed class Tap(ISampleProvider source, Spectrum meter, Func<float> volume) : ISampleProvider
{
    float? previous;
    public WaveFormat WaveFormat => source.WaveFormat;
    public int Read(float[] data, int offset, int count)
    {
        int n = source.Read(data, offset, count), channels = WaveFormat.Channels;
        if (n == 0) return 0;
        // Ramp gain changes across the buffer, equally on all channels. Meter before gain.
        float target = volume(), gain = previous ?? target;
        float step = (target - gain) / n;
        for (int i = 0; i < n; i++)
        {
            if (i % channels == 0)
            {
                meter.Push(data[offset + i], WaveFormat.SampleRate);
                gain = target - step * Math.Max(0, n - i - channels);
            }
            data[offset + i] *= gain;
        }
        previous = target;
        return n;
    }
}
public sealed record Endpoint(string Id, string Name)
{
    public override string ToString() => Name;
}
public sealed class AudioEngine : IDisposable
{
    Spectrum trackMeter = new(), captureMeter = new();
    public volatile float Gain = .65f;
    public volatile string? Error;
    public AudioLevels Levels(bool mixer) => mixer ? captureMeter.Levels : trackMeter.Levels;
    WasapiOut? player;
    AudioFileReader? reader;
    WasapiCapture? capture;
    MMDevice? speakers, line;
    public string? PlayingFile { get; private set; }
    public string? CaptureId => line?.ID;
    public PlaybackState State => player?.PlaybackState ?? PlaybackState.Stopped;
    public bool Capturing => capture != null;
    public string Time => reader == null ? "" : reader.CurrentTime.ToString(@"mm\:ss") + "  /  " + reader.TotalTime.ToString(@"mm\:ss");
    public static Endpoint[] Devices(bool input)
    {
        using var e = new MMDeviceEnumerator();
        var list = new List<Endpoint>();
        foreach (var d in e.EnumerateAudioEndPoints(input ? DataFlow.Capture : DataFlow.Render, DeviceState.Active))
        {
            using (d) list.Add(new(d.ID, d.FriendlyName));
        }
        return list.ToArray();
    }
    public void PauseOrResume()
    {
        if (State == PlaybackState.Playing) player?.Pause();
        else if (State == PlaybackState.Paused) player?.Play();
    }
    public void Start(string? path, string endpoint, float initialGain)
    {
        if (path == null || !File.Exists(path)) throw new IOException("Select a song with an available backing track.");
        // Open and initialize the requested audio before replacing a playing track.
        MMDevice? device = null;
        AudioFileReader? source = null;
        WasapiOut? output = null;
        var meter = new Spectrum();
        try
        {
            using var e = new MMDeviceEnumerator();
            source = new AudioFileReader(path);
            device = endpoint == "" ? e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : e.GetDevice(endpoint);
            output = new WasapiOut(device, AudioClientShareMode.Shared, false, 90);
            output.PlaybackStopped += (_, args) => { if (args.Exception != null && output == player) Error = args.Exception.Message; };
            output.Init(new Tap(source, meter, () => Gain).ToWaveProvider());
        }
        catch { output?.Dispose(); source?.Dispose(); device?.Dispose(); throw; }
        Stop();
        Gain = initialGain;
        reader = source; speakers = device; player = output; PlayingFile = path; trackMeter = meter;
        try { player.Play(); }
        catch { Stop(); throw; }
    }
    public void Stop()
    {
        var old = player; player = null;
        try { old?.Stop(); } catch { }
        try { old?.Dispose(); } catch { }
        reader?.Dispose(); reader = null; speakers?.Dispose(); speakers = null; PlayingFile = null;
    }
    public void Listen(string id)
    {
        Disconnect();
        try
        {
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("Select an audio input first.");
            using var e = new MMDeviceEnumerator();
            line = e.GetDevice(id);
            var device = new WasapiCapture(line);
            var meter = captureMeter = new Spectrum();
            capture = device;
            var f = device.WaveFormat;
            bool floating = f.Encoding == WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible ext && ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            if (f.BitsPerSample is not (16 or 24 or 32)) throw new NotSupportedException("Use 16, 24 or 32 bit mixer input.");
            device.DataAvailable += (_, a) =>
            {
                for (int i = 0; i + f.BlockAlign <= a.BytesRecorded; i += f.BlockAlign)
                {
                    var b = a.Buffer;
                    float x = f.BitsPerSample switch
                    {
                        16 => BitConverter.ToInt16(b, i) / 32768f,
                        24 => ((b[i] << 8) | (b[i + 1] << 16) | (b[i + 2] << 24)) / 2147483648f,
                        _ => floating ? BitConverter.ToSingle(b, i) : BitConverter.ToInt32(b, i) / 2147483648f
                    };
                    meter.Push(float.IsFinite(x) ? x : 0, f.SampleRate);
                }
            };
            device.RecordingStopped += (_, a) => { if (device == capture) Error = a.Exception?.Message ?? "Mixer input stopped."; };
            device.StartRecording();
        }
        catch { Disconnect(); throw; }
    }
    public void Disconnect()
    {
        var old = capture; capture = null;
        try { old?.StopRecording(); } catch { }
        try { old?.Dispose(); } catch { }
        line?.Dispose(); line = null;
    }
    public void Dispose() { Disconnect(); Stop(); }
}
