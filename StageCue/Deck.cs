using Vortice.MediaFoundation;
using System.Buffers;
using System.Collections.Concurrent;
using System.Windows.Media.Imaging;
using static Vortice.MediaFoundation.MediaFactory;
namespace StageCue;

// The decoder never calls D3D. The dispatcher uploads only the newest due frame.
public sealed class Deck : IDisposable
{
    public readonly Clip Clip;
    public readonly string Path;
    public readonly Task Worker;
    public volatile string? Error;
    public int Width, Height, Loops;
    public double Position, Duration;
    public bool Ready => Image != null && Error == null;
    public Texture? Image;
    readonly CancellationTokenSource quit = new();
    readonly BlockingCollection<Frame> pending = new(6);
    sealed record Frame(double At, double Local, int Cycle, byte[] Pixels);
    Frame? head;
    double lastTick = -1, due;
    const SourceReaderIndex Video = SourceReaderIndex.FirstVideoStream;
    public Deck(Clip clip, string path, bool still = false)
    {
        Clip = clip; Path = path;
        Worker = Task.Factory.StartNew(() => Read(still), TaskCreationOptions.LongRunning);
    }
    void ReadStill()
    {
        using var stream = File.OpenRead(Path);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand).Frames[0];
        Width = frame.PixelWidth; Height = frame.PixelHeight;
        if (Width > 4096 || Height > 4096 || (long)Width * Height > 8847360)
            throw new InvalidDataException("Use an image up to 4K.");
        var bitmap = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
        var data = ArrayPool<byte>.Shared.Rent(Width * Height * 4);
        try
        {
            bitmap.CopyPixels(data, Width * 4, 0);
            pending.Add(new(0, 0, 0, data), quit.Token);
        }
        catch { ArrayPool<byte>.Shared.Return(data); throw; }
    }
    void Read(bool still)
    {
        try
        {
            if (!File.Exists(Path)) throw new FileNotFoundException("Missing media • " + Clip.File);
            if (still) { ReadStill(); return; }
            using var attrs = MFCreateAttributes(1);
            attrs.Set(SourceReaderAttributeKeys.EnableVideoProcessing, true).CheckError();
            using var reader = MFCreateSourceReaderFromURL(Path, attrs);
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(Video, true);
            using var mt = MFCreateMediaType();
            mt.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            mt.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
            reader.SetCurrentMediaType(Video, mt);
            using var fmt = reader.GetCurrentMediaType(Video);
            ulong size = fmt.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            Width = (int)(size >> 32); Height = (int)(size & 0xffffffff);
            if (Width <= 0 || Height <= 0 || Width > 4096 || Height > 4096 || (long)Width * Height > 8847360) throw new InvalidDataException("Use a clip up to 4K.");
            int stride = fmt.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out var s).Success ? (int)s : Width * 4;
            int storedHeight = Height; int row = Width * 4, bytes = row * Height, pitch = Math.Abs(stride);
            double fps = 30;
            if (fmt.GetUInt64(MediaTypeAttributeKeys.FrameRate, out var rate).Success && (uint)rate > 0) fps = Math.Clamp((double)(rate >> 32) / (uint)rate, 1, 240);
            double offset = 0;
            for (int cycle = 0; !quit.IsCancellationRequested; cycle++)
            {
                long? start = null; double local = 0;
                while (!quit.IsCancellationRequested)
                {
                    using var sample = reader.ReadSample(Video, 0, out _, out var flags, out var stamp);
                    if (flags.HasFlag(SourceReaderFlag.Error)) throw new InvalidDataException("Video read error.");
                    if (flags.HasFlag(SourceReaderFlag.CurrentMediaTypeChanged))
                    {
                        using var current = reader.GetCurrentMediaType(Video);
                        var padded = current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                        storedHeight = (int)padded;
                        if ((int)(padded >> 32) < Width || (int)(padded >> 32) > Width + 64 || storedHeight < Height || storedHeight > Height + 64 || current.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.Rgb32)
                            throw new InvalidDataException($"Video format changed. {size:x} {current.GetUInt64(MediaTypeAttributeKeys.FrameSize):x} {current.GetGUID(MediaTypeAttributeKeys.Subtype)} vs {VideoFormatGuids.Rgb32}");
                        if (current.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out var d).Success) { stride = (int)d; pitch = Math.Abs(stride); }
                    }
                    if (sample != null)
                    {
                        start ??= stamp; local = Math.Max(local, (stamp - start.Value) / 1e7);
                        using var buffer = sample.ConvertToContiguousBuffer();
                        buffer.Lock(out var ptr, out _, out int length);
                        byte[]? data = null;
                        try
                        {
                            if (pitch < row || (long)(storedHeight - 1) * pitch + row > length) throw new InvalidDataException("Invalid video stride.");
                            data = ArrayPool<byte>.Shared.Rent(bytes);
                            if (stride == row) Marshal.Copy(ptr, data, 0, bytes);
                            else for (int y = 0; y < Height; y++) Marshal.Copy(ptr + (stride < 0 ? storedHeight - 1 - y : y) * pitch, data, y * row, row);
                        }
                        finally { buffer.Unlock(); }
                        try { pending.Add(new(offset + local, local, cycle, data), quit.Token); }
                        catch { ArrayPool<byte>.Shared.Return(data); throw; }
                    }
                    if (flags.HasFlag(SourceReaderFlag.EndOfStream)) break;
                }
                if (quit.IsCancellationRequested) return;
                if (start == null) throw new InvalidDataException("No video frames.");
                Duration = local + 1 / fps; offset += Duration;
                reader.SetCurrentPosition(0);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!quit.IsCancellationRequested) Error = $"{Clip.Name} • {ex.Message}";
        }
    }
    public void Play(double now) { lastTick = now; due = 0; }
    public bool Update(Mixer mixer, double now, double speed = 1)
    {
        // Scale only new time. A live speed edit must never retime frames already played.
        if (lastTick >= 0 && now > lastTick)
        {
            due += (now - lastTick) * speed;
            lastTick = now;
        }
        Frame? frame = null;
        for (int i = 0; i < 7; i++)
        {
            if (head == null && !pending.TryTake(out head)) break;
            if (head.At > due || !Clip.Loop && head.Cycle > Loops) break;
            if (frame != null) ArrayPool<byte>.Shared.Return(frame.Pixels);
            frame = head; head = null;
            if (lastTick < 0) break;
        }
        if (frame == null) return false;
        try
        {
            Image ??= new Texture(mixer, Width, Height);
            Image.Upload(frame.Pixels); Position = frame.Local; Loops = frame.Cycle;
        }
        finally { ArrayPool<byte>.Shared.Return(frame.Pixels); }
        return true;
    }
    public void Dispose()
    {
        quit.Cancel();
        Image?.Dispose(); Image = null;
        if (head != null) ArrayPool<byte>.Shared.Return(head.Pixels);
        head = null;
        _ = Worker.ContinueWith(_ =>
        {
            while (pending.TryTake(out var f)) ArrayPool<byte>.Shared.Return(f.Pixels);
            pending.Dispose(); quit.Dispose();
        }, TaskScheduler.Default);
    }
}
