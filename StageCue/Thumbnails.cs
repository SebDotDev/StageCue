using Vortice.MediaFoundation;
using System.Windows.Media.Imaging;
using static Vortice.MediaFoundation.MediaFactory;
namespace StageCue;

// One low-priority MTA reader for the visible rows. No deck, audio endpoint,
// D3D resource, or dispatcher work is used while opening and decoding files.
internal sealed class Thumbnails : IDisposable
{
    internal sealed record Preview(BitmapSource? Frame, string? Problem = null);
    readonly object gate = new();
    readonly Dictionary<string, BitmapSource> cache = new(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> age = new();
    readonly Dispatcher ui;
    readonly Action<string, Preview> receive;
    readonly Thread worker;
    Queue<string> pending = new();
    string? active;
    bool done;
    public Thumbnails(Dispatcher dispatcher, Action<string, Preview> callback)
    {
        ui = dispatcher; receive = callback;
        worker = new(Run) { IsBackground = true, Name = "StageCue still frames", Priority = ThreadPriority.BelowNormal };
        worker.Start();
    }
    public void Request(IEnumerable<string> paths)
    {
        lock (gate)
        {
            pending = new(paths.Where(p => p != active).Distinct(StringComparer.OrdinalIgnoreCase));
            Monitor.Pulse(gate);
        }
    }
    void Run()
    {
        while (true)
        {
            string path;
            lock (gate)
            {
                while (!done && pending.Count == 0) Monitor.Wait(gate);
                if (done) return;
                path = active = pending.Dequeue();
            }
            Preview result;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) result = new(null, "Missing file");
                else
                {
                    var key = $"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
                    if (!cache.TryGetValue(key, out var still))
                    {
                        still = Decode(path);
                        if (age.Count >= 96) cache.Remove(age.Dequeue());
                        cache[key] = still; age.Enqueue(key);
                    }
                    result = new(still);
                }
            }
            catch (Exception) { result = new(null, "Preview unavailable"); }
            lock (gate)
            {
                active = null;
                if (done || ui.HasShutdownStarted) return;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(() => receive(path, result)));
            }
        }
    }
    internal static BitmapSource Decode(string path)
    {
        if (Layer.IsImage(path))
        {
            using var stream = File.OpenRead(path);
            var photo = new BitmapImage();
            photo.BeginInit();
            photo.StreamSource = stream;
            photo.CacheOption = BitmapCacheOption.OnLoad;
            photo.DecodePixelWidth = 320;
            photo.EndInit();
            photo.Freeze();
            return photo;
        }
        const SourceReaderIndex video = SourceReaderIndex.FirstVideoStream;
        using var attrs = MFCreateAttributes(1);
        attrs.Set(SourceReaderAttributeKeys.EnableVideoProcessing, true).CheckError();
        using var reader = MFCreateSourceReaderFromURL(path, attrs);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(video, true);
        using var mt = MFCreateMediaType();
        mt.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        mt.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
        reader.SetCurrentMediaType(video, mt);
        using var fmt = reader.GetCurrentMediaType(video);
        ulong size = fmt.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        int width = (int)(size >> 32), height = (int)size;
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || (long)width * height > 8847360) throw new InvalidDataException();
        int w = Math.Clamp((int)Math.Round(Math.Min(320.0, 180.0 * width / height)), 1, 320);
        int h = Math.Clamp((int)Math.Round(Math.Min(180.0, 320.0 * height / width)), 1, 180);
        byte[]? pixels = null; int best = -1;
        // A short, bounded sample avoids many black opening frames. No continuous playback.
        for (int i = 0; i < 13; i++)
        {
            using var sample = reader.ReadSample(video, 0, out _, out var flags, out _);
            if (flags.HasFlag(SourceReaderFlag.Error)) break;
            if (sample != null && (pixels == null || i % 4 == 0))
            {
                using var current = reader.GetCurrentMediaType(video);
                int fullH = (int)current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                if (fullH < height || fullH > height + 64 || current.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.Rgb32) break;
                int stride = current.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out uint v).Success ? (int)v : width * 4;
                int pitch = Math.Abs(stride);
                using var buffer = sample.ConvertToContiguousBuffer();
                buffer.Lock(out var ptr, out _, out int length);
                try
                {
                    if (pitch < width * 4 || (long)(fullH - 1) * pitch + width * 4 > length) throw new InvalidDataException();
                    byte[] frame = new byte[w * h * 4];
                    int score = 0;
                    for (int y = 0; y < h; y++)
                    {
                        int source = y * height / h;
                        var row = ptr + (stride < 0 ? fullH - 1 - source : source) * pitch;
                        for (int x = 0; x < w; x++)
                        {
                            int bgr = Marshal.ReadInt32(row, x * width / w * 4);
                            int pos = (y * w + x) * 4;
                            frame[pos] = (byte)bgr; frame[pos + 1] = (byte)(bgr >> 8); frame[pos + 2] = (byte)(bgr >> 16);
                            score += frame[pos] + frame[pos + 1] + frame[pos + 2];
                        }
                    }
                    if (score > best) { best = score; pixels = frame; }
                }
                finally { buffer.Unlock(); }
                if (best > w * h * 26) break;
            }
            if (flags.HasFlag(SourceReaderFlag.EndOfStream)) break;
        }
        if (pixels == null) throw new InvalidDataException();
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        bmp.Freeze(); return bmp;
    }
    public void Dispose() { lock (gate) { done = true; pending.Clear(); Monitor.Pulse(gate); } }
}
