using Vortice.MediaFoundation;
using static Vortice.MediaFoundation.MediaFactory;
using System.Numerics;
namespace StageCue;

internal sealed record CameraChoice(string Name, string Id)
{
    public override string ToString() => Name;
}

internal sealed record HandFrame(Vector2[]? Points, int Width, int Height, long Time);

internal interface IHandCamera : IDisposable
{
    string? Error { get; }
    HandFrame? Take();
}

// The operator must explicitly start a camera. Only landmark coordinates leave this worker.
internal sealed class HandCamera : IHandCamera
{
    const SourceReaderIndex Video = SourceReaderIndex.FirstVideoStream;
    readonly object gate = new();
    IMFMediaSource? source;
    volatile bool stopped;
    HandFrame? latest;
    volatile string? error;
    public string? Error => error;

    public static CameraChoice[] Devices()
    {
        using var devices = MFEnumVideoDeviceSources();
        return devices.Select(d => new CameraChoice(d.FriendlyName, d.SymbolicLink)).ToArray();
    }
    public HandCamera(CameraChoice choice)
    {
        _ = Task.Factory.StartNew(() => Capture(choice), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
    public HandFrame? Take() => Interlocked.Exchange(ref latest, null);
    public void Dispose()
    {
        stopped = true;
        // Unblock a synchronous ReadSample even if a camera has stopped delivering frames.
        _ = Task.Run(() =>
        {
            lock (gate)
            {
                try { source?.Shutdown(); } catch { }
            }
        });
    }
    void Capture(CameraChoice choice)
    {
        try
        {
            using var model = new HandModel();
            if (stopped) return;
            using var devices = MFEnumVideoDeviceSources();
            var camera = devices.FirstOrDefault(d => d.SymbolicLink == choice.Id);
            if (camera == null) { error = "Camera disconnected. Reopen Webcam to refresh the device list."; return; }
            using var capture = camera.ActivateObject<IMFMediaSource>();
            try
            {
                lock (gate) source = capture;
                if (stopped) return;
                using var settings = MFCreateAttributes(1);
                settings.Set(SourceReaderAttributeKeys.EnableVideoProcessing, true).CheckError();
                using var reader = MFCreateSourceReaderFromMediaSource(capture, settings);
                reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
                reader.SetStreamSelection(Video, true);
                ChooseSize(reader);
                using var type = MFCreateMediaType();
                type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
                type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
                reader.SetCurrentMediaType(Video, type);
                ReadFrames(reader, model);
            }
            finally
            {
                lock (gate) source = null;
                camera.ShutdownObject();
            }
        }
        catch (Exception ex)
        {
            if (!stopped) error = ex.HResult == unchecked((int)0x80070005)
                ? "Camera blocked. Allow desktop camera access in Windows Settings."
                : $"Camera unavailable. Close other camera apps or try another device. ({ex.HResult:X8})";
        }
    }
    static void ChooseSize(IMFSourceReader reader)
    {
        // Prefer a native 640x480 stream. Some devices only expose their current format.
        int best = -1, cost = int.MaxValue;
        for (int i = 0; i < 128; i++)
        {
            try
            {
                using var type = reader.GetNativeMediaType(Video, i);
                ulong size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                int w = (int)(size >> 32), h = (int)size;
                if (w < 320 || h < 200 || w > 4096 || h > 4096) continue;
                int score = Math.Abs(w - 640) + Math.Abs(h - 480);
                if (type.GetUInt64(MediaTypeAttributeKeys.FrameRate, out var rate).Success && (uint)rate > 0 &&
                    (rate >> 32) / (uint)rate < 15) score += 800;
                if (score < cost) { best = i; cost = score; }
                if (cost == 0) break;
            }
            catch { break; }
        }
        if (best < 0) return;
        using var chosen = reader.GetNativeMediaType(Video, best);
        try { reader.SetCurrentMediaType(Video, chosen); } catch { /* Use the camera default. */ }
    }
    void ReadFrames(IMFSourceReader reader, HandModel model)
    {
        using var fmt = reader.GetCurrentMediaType(Video);
        ulong size = fmt.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        int w = (int)(size >> 32), h = (int)size;
        if (w < 2 || h < 2 || w > 4096 || h > 4096 || (long)w * h > 8847360)
            throw new InvalidDataException("Unsupported camera size.");
        int row = w * 4;
        int stride = fmt.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out var pitch).Success ? (int)pitch : row;
        var pixels = new byte[h * row];
        long due = 0;
        while (!stopped)
        {
            using var sample = reader.ReadSample(Video, 0, out _, out var flags, out _);
            if (stopped) break;
            if ((flags & (SourceReaderFlag.Error | SourceReaderFlag.EndOfStream | SourceReaderFlag.CurrentMediaTypeChanged)) != 0)
                throw new IOException("Camera stopped.");
            long now = Environment.TickCount64;
            if (sample == null || now < due) continue;
            due = now + 50;
            using var buffer = sample.ConvertToContiguousBuffer();
            buffer.Lock(out var ptr, out _, out int length);
            try
            {
                int step = Math.Abs(stride);
                if (step < row || (long)step * (h - 1) + row > length) throw new InvalidDataException("Unexpected camera stride.");
                if (stride == row) Marshal.Copy(ptr, pixels, 0, pixels.Length);
                else for (int y = 0; y < h; y++) Marshal.Copy(ptr + (stride < 0 ? h - y - 1 : y) * step, pixels, y * row, row);
            }
            finally { buffer.Unlock(); }
            var points = model.Detect(pixels, w, h);
            Interlocked.Exchange(ref latest, new(points, w, h, now));
        }
    }
}
