using Box = System.Drawing.Rectangle;
namespace StageCue;

public sealed record MonitorInfo(string Id, string Name, Box Area, Box Work, bool Primary)
{
    public override string ToString() => $"{Name.Replace(@"\\.\DISPLAY", "Display ")}   •   {Area.Width} × {Area.Height}   ({Area.X}, {Area.Y}){(Primary ? "   Primary" : "")}";
}

public sealed record Layout(MonitorInfo[] Screens, int ActivePaths)
{
    public MonitorInfo? Find(string id) => Screens.FirstOrDefault(m => m.Id == id);
    public bool Safe(MonitorInfo? desk, MonitorInfo? output)
    {
        if (desk == null || output == null || desk.Id == output.Id || Find(desk.Id) != desk || Find(output.Id) != output) return false;
        if (Screens.Length != ActivePaths || Screens.Length < 2 || Screens.Select(m => m.Id).Distinct().Count() != Screens.Length) return false;
        return Screens.All(x => x.Area.Width > 0 && x.Area.Height > 0 && x.Area.Contains(x.Work) &&
            Screens.All(y => x == y || !x.Area.IntersectsWith(y.Area)));
    }
    public static Layout Read()
    {
        List<MonitorInfo> screens = [];
        bool ok = Native.EnumDisplayMonitors(0, 0, (h, _, _, _) =>
        {
            var m = new Native.Info { Size = Marshal.SizeOf<Native.Info>() };
            if (!Native.GetMonitorInfo(h, ref m)) return false;
            var dev = new Native.Device { Size = Marshal.SizeOf<Native.Device>() };
            var id = Native.EnumDisplayDevices(m.Name, 0, ref dev, 1) && !string.IsNullOrWhiteSpace(dev.Id) ? dev.Id : m.Name;
            Box B(RectI r) => Box.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            screens.Add(new(id, m.Name, B(m.Area), B(m.Work), (m.Flags & 1) != 0)); return true;
        }, 0);
        int count = ok && Native.GetDisplayConfigBufferSizes(2, out uint n, out _) == 0 ? (int)n : -1;
        return new(screens.OrderByDescending(x => x.Primary).ThenBy(x => x.Area.X).ToArray(), count);
    }
}
internal static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Info { public int Size; public RectI Area, Work; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Device
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Position { public nint Handle, After; public int X, Y, W, H; public uint Flags; }
    internal delegate bool EnumProc(nint h, nint dc, nint r, nint data);
    [DllImport("user32.dll")] internal static extern bool EnumDisplayMonitors(nint dc, nint clip, EnumProc proc, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool GetMonitorInfo(nint h, ref Info info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool EnumDisplayDevices(string name, int index, ref Device d, int flags);
    [DllImport("user32.dll")] internal static extern int GetDisplayConfigBufferSizes(int flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint h, out RectI r);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32.dll")] internal static extern nint SetCursor(nint h);
}

public sealed class Pin
{
    readonly nint hwnd;
    Box bounds;
    readonly Action<bool> change;
    readonly bool audience;
    public Pin(Window win, Box area, Action<bool> change, bool audience = false)
    {
        this.change = change; this.audience = audience;
        hwnd = new WindowInteropHelper(win).EnsureHandle();
        HwndSource.FromHwnd(hwnd).AddHook(Hook);
        bounds = area;
        if (audience) Move(area);
    }
    public void Move(Box area)
    {
        bounds = area;
        Native.SetWindowPos(hwnd, 0, area.X, area.Y, area.Width, area.Height, 0x14);
    }
    public bool InPlace => Native.GetWindowRect(hwnd, out var r) && bounds == Box.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    public void Hide() => Native.ShowWindow(hwnd, 0);
    nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x7e || msg == 0x219)
        {
            if (msg == 0x7e && audience) Hide();
            change(msg == 0x7e);
        }
        if (msg == 0x112 && ((int)w & 0xfff0) is 0xf000 or 0xf010 or 0xf020 or 0xf030) { handled = true; return 0; }
        if (audience && msg == 0x21) { handled = true; return 4; } // MA_NOACTIVATEANDEAT
        if (audience && msg == 0x20) { Native.SetCursor(0); handled = true; return 1; }
        if (msg == 0x46 && l != 0)
        {
            var p = Marshal.PtrToStructure<Native.Position>(l);
            p.X = bounds.X; p.Y = bounds.Y; p.W = bounds.Width; p.H = bounds.Height;
            Marshal.StructureToPtr(p, l, false);
        }
        return 0;
    }
}

public sealed class Projector : Window
{
    public readonly Surface Screen = new() { HidePointer = true };
    public readonly Pin Lock;
    public readonly MonitorInfo Monitor;
    public Projector(MonitorInfo m, Action<bool> change)
    {
        Monitor = m; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowActivated = false; ShowInTaskbar = false; Focusable = false; Topmost = true;
        Background = Brushes.Black; Cursor = Cursors.None; Content = Screen;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Lock = new(this, m.Area, change, true);
    }
}
