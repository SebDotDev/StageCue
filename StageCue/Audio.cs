using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
namespace StageCue;

// One writer per meter. The visual thread reads only the published envelope.
public sealed class Spectrum
{
    readonly Complex[] bins = new Complex[1024];
    int offset;
    float peak;
    volatile float level;
    long time;
    public float Value => Environment.TickCount64 - Interlocked.Read(ref time) < 250 ? level : 0;
    public void Push(float x, int rate)
    {
        peak = Math.Max(peak, Math.Abs(x));
        bins[offset].X = x * (float)FastFourierTransform.HannWindow(offset, 1024);
        bins[offset].Y = 0;
        if (++offset != bins.Length) return;
        offset = 0; FastFourierTransform.FFT(true, 10, bins);
        float bass = 0;
        for (int i = 1; i <= Math.Min(510, Math.Max(2, 220 * 1024 / rate)); i++) bass += bins[i].X * bins[i].X + bins[i].Y * bins[i].Y;
        level = Math.Clamp(MathF.Sqrt(bass) * 3.1f + peak * .65f, 0, 1);
        Interlocked.Exchange(ref time, Environment.TickCount64);
        peak = 0;
    }
}
public sealed class Tap(ISampleProvider source, Spectrum meter, Func<float> volume) : ISampleProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;
    public int Read(float[] data, int offset, int count)
    {
        int n = source.Read(data, offset, count), channels = WaveFormat.Channels;
        float gain = volume();
        for (int i = 0; i < n; i++)
        {
            if (i % channels == 0) meter.Push(data[offset + i], WaveFormat.SampleRate);
            data[offset + i] *= gain;
        }
        return n;
    }
}
public sealed record Endpoint(string Id, string Name)
{
    public override string ToString() => Name;
}
public sealed class AudioEngine : IDisposable
{
    readonly Spectrum trackMeter = new(), captureMeter = new();
    public volatile float Gain = .65f;
    public volatile string? Error;
    public float Level(bool mixer) => mixer ? captureMeter.Value : trackMeter.Value;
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
    public void Toggle(string? path, string endpoint)
    {
        if (State == PlaybackState.Playing) { player?.Pause(); return; }
        if (State == PlaybackState.Paused) { player?.Play(); return; }
        if (path == null || !File.Exists(path)) throw new IOException("Select a song with an available backing track.");
        Stop();
        try
        {
            using var e = new MMDeviceEnumerator();
            speakers = endpoint == "" ? e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : e.GetDevice(endpoint);
            reader = new AudioFileReader(path);
            var output = new WasapiOut(speakers, AudioClientShareMode.Shared, false, 90);
            player = output; PlayingFile = path;
            output.PlaybackStopped += (_, args) => { if (args.Exception != null && output == player) Error = args.Exception.Message; };
            output.Init(new Tap(reader, trackMeter, () => Gain).ToWaveProvider());
            output.Play();
        }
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
                    captureMeter.Push(float.IsFinite(x) ? x : 0, f.SampleRate);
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
