using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using System.Numerics;
using System.Text;
using System.Reflection;
namespace StageCue;

public sealed class Texture : IDisposable
{
    readonly Mixer mixer;
    readonly ID3D11Texture2D texture;
    public readonly ID3D11ShaderResourceView View;
    public readonly int Width, Height;
    public readonly ID3D11RenderTargetView? Target;
    public Texture(Mixer mixer, int w, int h, bool renderTarget = false)
    {
        this.mixer = mixer; Width = w; Height = h;
        var flags = BindFlags.ShaderResource;
        if (renderTarget) flags |= BindFlags.RenderTarget;
        texture = mixer.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, flags));
        if (renderTarget) Target = mixer.Device.CreateRenderTargetView(texture);
        View = mixer.Device.CreateShaderResourceView(texture);
    }
    public void Upload(byte[] pixels) => mixer.Context.UpdateSubresource(pixels, texture, 0, (uint)Width * 4);
    public void Dispose() { Target?.Dispose(); View.Dispose(); texture.Dispose(); }
}

public static class Fade
{
    public static (float a, float b) Weights(double progress, bool dip)
    {
        float f = (float)Math.Clamp(progress, 0, 1);
        return dip ? (Math.Max(0, 1 - 2 * f), Math.Max(0, 2 * f - 1)) : (1 - f, f);
    }
    public static double Progress(double now, double start, double seconds) => seconds <= 0 ? 1 : Math.Clamp((now - start) / seconds, 0, 1);
}
public sealed class Mixer : IDisposable
{
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    static extern int D3DCompile(byte[] data, nuint length, string? name, nint macros, nint include, string entry, string target, uint flags, uint flags2, out nint code, out nint error);
    static byte[] Compile(string entry, string target)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("StageCue.Mix.hlsl")!;
        using var sr = new StreamReader(stream);
        byte[] src = Encoding.UTF8.GetBytes(sr.ReadToEnd());
        int hr = D3DCompile(src, (nuint)src.Length, null, 0, 0, entry, target, 1 << 15, 0, out var code, out var err);
        if (err != 0) { using var msg = new Blob(err); if (hr < 0) throw new Exception(Marshal.PtrToStringAnsi(msg.BufferPointer)); }
        Marshal.ThrowExceptionForHR(hr);
        using var blob = new Blob(code);
        var bytes = new byte[(uint)blob.BufferSize]; Marshal.Copy(blob.BufferPointer, bytes, 0, bytes.Length); return bytes;
    }
    public readonly ID3D11Device Device;
    public readonly ID3D11DeviceContext Context;
    public readonly IDXGIFactory2 Factory;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps, compose;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11Buffer constant, layers;
    public readonly bool Software;
    public Mixer()
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
        try { Device = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels); }
        catch { Device = D3D11.D3D11CreateDevice(DriverType.Warp, DeviceCreationFlags.BgraSupport, levels); Software = true; }
        Context = Device.ImmediateContext;
        Factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
        vs = Device.CreateVertexShader(Compile("VS", "vs_4_0"));
        ps = Device.CreatePixelShader(Compile("PS", "ps_4_0"));
        compose = Device.CreatePixelShader(Compile("Compose", "ps_4_0"));
        layers = Device.CreateBuffer(96, BindFlags.ConstantBuffer);
        Context.PSSetConstantBuffer(1, layers);
        sampler = Device.CreateSamplerState(SamplerDescription.LinearClamp);
        constant = Device.CreateBuffer(64, BindFlags.ConstantBuffer);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Context.VSSetShader(vs); Context.PSSetShader(ps);
        Context.PSSetSampler(0, sampler); Context.PSSetConstantBuffer(0, constant);
    }
    struct Uniforms { public Vector4 Mix, Fx, Scale, Motion; }
    struct LayerParams { public Vector4 Transform, Options; }
    struct StackParams { public LayerParams First, Second, Third; }
    public void Compose(Texture output, Texture background, IReadOnlyList<(Layer Layer, Deck Source)> stack)
    {
        var c = Context;
        LayerParams Bind(int i)
        {
            if (i >= stack.Count) return default;
            var (layer, deck) = stack[i];
            var image = deck.Image!;
            c.PSSetShaderResource((uint)i + 1, image.View);
            float ratio = (float)output.Width / output.Height * image.Height / image.Width;
            return new()
            {
                Transform = new(Math.Max(1, ratio) / layer.Size, Math.Max(1, 1 / ratio) / layer.Size, layer.X, layer.Y),
                Options = new(layer.Opacity, (int)layer.Blend, layer.IsStill ? 1 : 0, 0)
            };
        }
        var data = new StackParams { First = Bind(0), Second = Bind(1), Third = Bind(2) };
        c.UpdateSubresource(in data, layers);
        c.PSSetShader(compose);
        c.RSSetViewport(0, 0, output.Width, output.Height);
        c.OMSetRenderTargets(output.Target!);
        c.PSSetShaderResource(0, background.View);
        c.Draw(3, 0);
        c.PSUnsetShaderResources(0, 4);
        c.UnsetRenderTargets();
        c.PSSetShader(ps);
    }
    public void Draw(ID3D11RenderTargetView view, int w, int h, Texture? a, Texture? b, float wa, float wb, Show? show, AudioLevels levels, float brightness)
    {
        var c = Context;
        Vector2 Fit(Texture? tex)
        {
            if (tex == null) return Vector2.One;
            float ratio = (float)w / h * tex.Height / tex.Width;
            return new(Math.Max(1, ratio), Math.Max(1, 1 / ratio));
        }
        var sa = Fit(a); var sb = Fit(b);
        var effect = show?.Reactive == true ? show.Effects : null;
        var u = new Uniforms
        {
            Mix = new(a == null ? 0 : wa, b == null ? 0 : wb, (float)(show?.Light ?? 1), brightness),
            Fx = new((float)(show?.Glow ?? 0), (float)(show?.Lines ?? 0),
                effect?.Glow.Evaluate(levels) ?? 0, effect?.Brightness.Evaluate(levels) ?? 0),
            Motion = effect == null ? default : new(effect.Zoom.Evaluate(levels), effect.Hue.Evaluate(levels),
                effect.Split.Evaluate(levels), effect.Ripple.Evaluate(levels)),
            Scale = new(sa.X, sa.Y, sb.X, sb.Y)
        };
        c.UpdateSubresource(in u, constant);
        c.RSSetViewport(0, 0, w, h); c.OMSetRenderTargets(view);
        if (a != null) c.PSSetShaderResource(0, a.View); if (b != null) c.PSSetShaderResource(1, b.View);
        c.Draw(3, 0);
        c.PSUnsetShaderResources(0, 2);
        c.UnsetRenderTargets();
    }
    public void Dispose()
    {
        Context.ClearState(); Context.Flush();
        vs.Dispose(); ps.Dispose(); compose.Dispose(); sampler.Dispose(); constant.Dispose(); layers.Dispose();
        Context.Dispose(); Factory.Dispose(); Device.Dispose();
    }
}

public sealed class Surface : HwndHost
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(int ex, string cls, string txt, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint hwnd, out RectI rect);
    [DllImport("user32.dll")] static extern nint SetCursor(nint cursor);
    public bool HidePointer { get; set; }
    protected override nint WndProc(nint hwnd, int msg, nint wp, nint lp, ref bool handled)
    {
        if (HidePointer && msg == 32) { SetCursor(0); handled = true; return 1; }
        if (msg == 0x14) { handled = true; return 1; }
        return base.WndProc(hwnd, msg, wp, lp, ref handled);
    }
    protected override HandleRef BuildWindowCore(HandleRef parent) => new(this, CreateWindowEx(0, "STATIC", "", 0x56000000, 0, 0, 1, 1, parent.Handle, 0, 0, 0));
    protected override void DestroyWindowCore(HandleRef hwnd) { Release(); DestroyWindow(hwnd.Handle); }
    IDXGISwapChain1? chain;
    ID3D11RenderTargetView? view;
    int width, height;
    public int Frames { get; private set; }
    public void Render(Mixer mixer, Texture? a, Texture? b, float wa, float wb, Show? show, AudioLevels env, float brightness)
    {
        if (Handle == 0 || !GetClientRect(Handle, out var r) || r.Right < 1 || r.Bottom < 1) return;
        if (chain == null || width != r.Right || height != r.Bottom)
        {
            width = r.Right; height = r.Bottom;
            view?.Dispose();
            if (chain == null)
            {
                chain = mixer.Factory.CreateSwapChainForHwnd(mixer.Device, Handle, new SwapChainDescription1((uint)width, (uint)height, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipDiscard));
                mixer.Factory.MakeWindowAssociation(Handle, WindowAssociationFlags.IgnoreAll);
            }
            else chain.ResizeBuffers(2, (uint)width, (uint)height, Format.B8G8R8A8_UNorm).CheckError();
            using var back = chain.GetBuffer<ID3D11Texture2D>(0);
            view = mixer.Device.CreateRenderTargetView(back);
        }
        mixer.Draw(view!, width, height, a, b, wa, wb, show, env, brightness);
        var result = chain.Present(0, PresentFlags.DoNotWait);
        if (result.Code != unchecked((int)0x887A000A)) result.CheckError();
        if (result.Success) Frames++;
    }
    public void Release() { view?.Dispose(); view = null; chain?.Dispose(); chain = null; }
}
public struct RectI { public int Left, Top, Right, Bottom; }
