using Vortice.DXGI;
using Vortice.Direct3D11;
namespace StageCue;

public static class Checks
{
    public static void Run(string path)
    {
        using var log = new StreamWriter(path) { AutoFlush = true };
        void Check(bool pass, string text) { if (!pass) throw new Exception("FAIL " + text); log.WriteLine("PASS " + text); }
        var show = Show.Load(Program.Demo);
        Check(show.Missing().Length == 0, "demo media");
        using var mixer = new Mixer();
        log.WriteLine("D3D11 hardware " + !mixer.Software);
        var scratch = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "stagecue-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try { MoreChecks.Run(scratch, Check, log.WriteLine, mixer); } finally { Directory.Delete(scratch, true); }
        var gpu = mixer.Device;
        using var tex = gpu.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 320, 180, 1, 1, BindFlags.RenderTarget));
        using var target = gpu.CreateRenderTargetView(tex);
        using var staging = gpu.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 320, 180, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        double Read(Texture? a, Texture? b, float wa, float wb, float light, float pulse = 0)
        {
            var ctx = mixer.Context;
            mixer.Draw(target, 320, 180, a, b, wa, wb, show, pulse, light);
            ctx.CopyResource(staging, tex);
            var map = ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            byte[] buf = new byte[320 * 4]; long sum = 0;
            for (int row = 0; row < 180; row++)
            {
                Marshal.Copy(map.DataPointer + (int)map.RowPitch * row, buf, 0, buf.Length);
                for (int j = 0; j < buf.Length; j += 4) sum += buf[j] + buf[j + 1] + buf[j + 2];
            }
            ctx.Unmap(staging, 0); return sum / (320 * 180 * 3.0);
        }
        foreach (var clip in show.Cues)
        {
            using var deck = new Deck(clip, show.PathOf(clip.File));
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 5 && !deck.Ready && deck.Error == null) { Thread.Sleep(5); deck.Update(mixer, 0); }
            Check(deck.Ready, clip.Name + " decoded " + deck.Error);
            double value = Read(deck.Image, null, 1, 0, 1);
            Check(value > 2 && Read(deck.Image, null, 1, 0, 0) == 0 && Read(deck.Image, null, 1, 0, 1, .8f) > value, "brightness, reactive and black • " + value);
            deck.Play(0);
            while (sw.Elapsed.TotalSeconds < 7 && deck.Loops < 1 && deck.Error == null) { deck.Update(mixer, 6.05); Thread.Sleep(2); }
            Check(deck.Loops == 1 && deck.Error == null, "seek + loop " + deck.Error);
        }
    }
}
