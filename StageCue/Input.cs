using NAudio.Midi;
namespace StageCue;

public sealed class Inputs : IDisposable
{
    public static string? KeyName(Key key, bool repeat, ModifierKeys mods)
    {
        if (repeat || mods != ModifierKeys.None || key is Key.None or Key.System or Key.ImeProcessed or Key.Escape or Key.Tab or Key.Enter or Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return null;
        return "Key " + key;
    }
    readonly HashSet<string> held = [];
    readonly Dictionary<string, long> last = [];
    public string? MidiEdge(int raw, long ms)
    {
        int type = raw & 240, channel = (raw & 15) + 1, num = (raw >> 8) & 127, val = (raw >> 16) & 127;
        if (type is not (128 or 144 or 176)) return null;
        string key = $"Ch {channel}  {(type == 176 ? "CC" : "Note")} {num}";
        if (type == 128 || val == 0 || (type == 176 && val < 64)) { held.Remove(key); return null; }
        if (!held.Add(key) || last.TryGetValue(key, out var t) && ms - t < 85) return null;
        last[key] = ms; return key;
    }
    public static Mapping? Route(Show show, string? input, bool guarded) => guarded || input == null ? null : show.Bindings.Find(x => x.Input == input);
    public static string[] Devices()
    {
        var list = new List<string>();
        for (int i = 0; i < MidiIn.NumberOfDevices; i++)
        {
            var name = MidiIn.DeviceInfo(i).ProductName;
            string entry = name;
            for (int j = 2; list.Contains(entry); j++) entry = name + " #" + j;
            list.Add(entry);
        }
        return list.ToArray();
    }
    MidiIn? port;
    public bool Connected => port != null;
    public void Connect(string name, Dispatcher dispatcher, Action<string> fire)
    {
        Dispose();
        if (name == "") return;
        int index = Array.IndexOf(Devices(), name);
        if (index < 0) throw new IOException("MIDI device unavailable. Reconnect it and select it in Mapper.");
        var input = new MidiIn(index);
        port = input;
        input.MessageReceived += (_, e) =>
        {
            int raw = e.RawMessage; long now = Environment.TickCount64;
            int type = raw & 240;
            if (type is not (128 or 144 or 176)) return;
            dispatcher.BeginInvoke(new Action(() =>
            {
                if (port != input) return;
                var key = MidiEdge(raw, now);
                if (key != null && Environment.TickCount64 - now < 300) fire(key);
            }));
        };
        try { input.Start(); } catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        var old = port; port = null;
        try { old?.Stop(); } catch { }
        try { old?.Dispose(); } catch { }
        held.Clear(); last.Clear();
    }
}
