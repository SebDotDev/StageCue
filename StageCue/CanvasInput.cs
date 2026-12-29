namespace StageCue;

internal enum PaintAction { Start, Move, End, Leave }

// The Direct3D preview is a child HWND. Its mouse messages do not bubble to WPF.
public sealed partial class Surface
{
    [StructLayout(LayoutKind.Sequential)]
    struct MouseTracking { public uint Size, Flags; public nint Window; public uint Time; }
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref MouseTracking tracking);
    [DllImport("user32.dll")] static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetCapture();
    [DllImport("user32.dll")] static extern nint GetCursor();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadCursor(nint instance, nint id);
    [DllImport("user32.dll")] static extern nint CreateIconFromResourceEx(byte[] data, uint length,
        bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyCursor(nint cursor);
    static readonly nint arrow = LoadCursor(0, 32512);
    nint brushCursor;
    internal Action<PaintAction, int, int, int, int>? PaintInput;
    bool trackingMouse;

    // A native pointer stays separate from both the brush texture and the audience output.
    // Give the light ring a dark rim on both sides so it survives white ink and black video.
    static nint CreateBrushCursor(int size)
    {
        const int n = 32, center = 15;
        using var stream = new MemoryStream();
        using var file = new BinaryWriter(stream);
        file.Write((ushort)center); file.Write((ushort)center); // RT_CURSOR hotspot
        file.Write(40); file.Write(n); file.Write(2 * n); // DIB height includes the AND mask
        file.Write((ushort)1); file.Write((ushort)32);
        file.Write(new byte[24]);
        var mask = new byte[n * 4];
        for (int row = 0; row < n; row++)
        for (int x = 0; x < n; x++)
        {
            int dx = x - center, dy = n - 1 - row - center;
            int r2 = dx * dx + dy * dy;
            uint pixel = r2 is >= 64 and <= 100 or <= 2 ? 0xffffffffu :
                r2 is >= 43 and <= 134 or <= 8 ? 0xff070b11u : 0;
            file.Write(pixel);
            if (pixel == 0) mask[row * 4 + x / 8] |= (byte)(128 >> (x % 8));
        }
        file.Write(mask);
        return CreateIconFromResourceEx(stream.ToArray(), (uint)stream.Length, false, 0x30000, size, size, 0);
    }
    internal nint PointerHandle => HidePointer ? 0 : PaintInput != null && brushCursor != 0 ? brushCursor : arrow;
    internal bool HasBrushCursor => brushCursor != 0;
    internal void CancelPaintCapture()
    {
        if (Handle != 0 && GetCapture() == Handle) ReleaseCapture();
        if (brushCursor != 0 && GetCursor() == brushCursor && arrow != 0) SetCursor(arrow);
        trackingMouse = false;
    }

    bool BrushMessage(nint hwnd, int msg, nint lp, out nint result)
    {
        const int hitTest = 0x84, move = 0x200, down = 0x201, up = 0x202,
            doubleClick = 0x203, leave = 0x2a3, lost = 0x215;
        result = 0;
        if (msg == hitTest) { result = 1; return true; } // HTCLIENT even for a STATIC control
        if (msg is not (move or down or up or doubleClick or leave or lost)) return false;
        if (msg == leave) trackingMouse = false;
        if (!trackingMouse && msg == move)
        {
            MouseTracking track = new() { Window = hwnd, Size = (uint)Marshal.SizeOf<MouseTracking>(), Flags = 2 };
            trackingMouse = TrackMouseEvent(ref track);
        }
        if (msg is down or doubleClick) SetCapture(hwnd);
        var action = msg switch
        {
            down or doubleClick => PaintAction.Start,
            move => PaintAction.Move,
            up => PaintAction.End,
            _ => PaintAction.Leave
        };
        GetClientRect(hwnd, out var rect);
        PaintInput?.Invoke(action, (short)(int)lp, (short)((int)lp >> 16), rect.Right, rect.Bottom);
        if (msg == up && GetCapture() == hwnd) ReleaseCapture();
        return true;
    }
}
