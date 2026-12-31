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

public readonly record struct SceneFrame(Texture? Image, SceneMix Mix, AudioLevels Pulse = default, Texture? Drawing = null,
    LayerLayout? Order = null, IReadOnlyList<(Layer Layer, Deck Source)>? Stack = null);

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
    internal static byte[] Compile(string entry, string target)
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
    readonly ParticleRenderer particles;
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
        particles = new(this);
        layers = Device.CreateBuffer((uint)Marshal.SizeOf<CompositeParams>(), BindFlags.ConstantBuffer);
        Context.PSSetConstantBuffer(1, layers);
        sampler = Device.CreateSamplerState(SamplerDescription.LinearClamp);
        constant = Device.CreateBuffer((uint)Marshal.SizeOf<Uniforms>(), BindFlags.ConstantBuffer);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Context.VSSetShader(vs); Context.PSSetShader(ps);
        Context.PSSetSampler(0, sampler); Context.PSSetConstantBuffer(0, constant);
    }
    struct PictureParams { public Vector4 Fx, Motion; }
    struct Uniforms { public Vector4 Mix, Scale, Overlay; public PictureParams Outgoing, Incoming; public StackParams FrontA, FrontB; }
    struct LayerParams { public Vector4 Transform, Options; }
    struct StackParams { public LayerParams First, Second, Third, Fourth; }
    struct CompositeParams { public StackParams Stack; public Vector4 Base; }
    internal void Paint(Texture target, IReadOnlyList<PaintStroke>? strokes, PaintStroke? hover, double time, float push = 0,
        PaintPoint?[]? cursors = null, TrailBuffer? trail = null)
    {
        try { particles.Render(target, strokes, hover, time, push, cursors, trail); }
        finally { EndPaint(); }
    }
    internal void Celebrate(Texture target, double time, int seconds)
    {
        try { particles.Celebrate(target, time, seconds); }
        finally { EndPaint(); }
    }
    void EndPaint()
    {
        Context.OMSetBlendState(null); Context.UnsetRenderTargets();
        Context.VSSetShader(vs); Context.PSSetShader(ps);
    }
    static readonly LayerLayout plain = LayerLayout.Default(0);
    StackParams BindLayers(SceneFrame frame, bool front, uint slot)
    {
        if (frame.Image == null) return default;
        var order = frame.Order ?? plain;
        int start = front ? order.Fx + 1 : 0;
        int end = front ? (frame.Stack?.Count ?? 0) + 2 : order.Fx;
        LayerParams Bind(int i)
        {
            int position = start + i;
            if (position >= end) return default;
            if (position == order.Paint)
            {
                if (frame.Drawing == null) return default;
                Context.PSSetShaderResource(slot + (uint)i, frame.Drawing.View);
                return new()
                {
                    Transform = new(1, 1, 0, 0),
                    Options = new(order.PaintOpacity, (int)order.PaintBlend, 1, 0)
                };
            }
            var (layer, deck) = frame.Stack![order.MediaIndex(position)];
            var image = deck.Image!;
            Context.PSSetShaderResource(slot + (uint)i, image.View);
            float ratio = (float)frame.Image.Width / frame.Image.Height * image.Height / image.Width;
            return new()
            {
                Transform = new(Math.Max(1, ratio) / layer.Size, Math.Max(1, 1 / ratio) / layer.Size, layer.X, layer.Y),
                Options = new(layer.Opacity, (int)layer.Blend, layer.IsStill ? 1 : 0, 0)
            };
        }
        return new StackParams { First = Bind(0), Second = Bind(1), Third = Bind(2), Fourth = Bind(3) };
    }
    public void Compose(Texture output, SceneFrame frame)
    {
        var c = Context;
        var data = new CompositeParams { Stack = BindLayers(frame, false, 2), Base = new(frame.Order?.BaseOpacity ?? 1, 0, 0, 0) };
        c.UpdateSubresource(in data, layers);
        c.PSSetShader(compose);
        c.RSSetViewport(0, 0, output.Width, output.Height);
        c.OMSetRenderTargets(output.Target!);
        c.PSSetShaderResource(0, frame.Image!.View);
        c.Draw(3, 0);
        c.PSUnsetShaderResources(0, 6);
        c.UnsetRenderTargets();
        c.PSSetShader(ps);
    }
    static PictureParams Picture(SceneFrame frame)
    {
        var mix = frame.Mix;
        var levels = mix.Reactive ? frame.Pulse : default;
        var effect = mix.Effects;
        return new()
        {
            Fx = new((float)mix.Glow + effect.Glow.Evaluate(levels) * .7f, (float)mix.Lines,
                (float)mix.Light * (1 + effect.Brightness.Evaluate(levels) * .85f), frame.Order?.FxOpacity ?? 1),
            Motion = new(effect.Zoom.Evaluate(levels), effect.Hue.Evaluate(levels),
                effect.Split.Evaluate(levels), effect.Ripple.Evaluate(levels))
        };
    }
    public void Draw(ID3D11RenderTargetView view, int w, int h, SceneFrame a, SceneFrame b = default,
        float wa = 1, float wb = 0, float brightness = 1, MidnightOverlay? midnight = null)
    {
        var c = Context;
        Vector2 Fit(Texture? tex)
        {
            if (tex == null) return Vector2.One;
            float ratio = (float)w / h * tex.Height / tex.Width;
            return new(Math.Max(1, ratio), Math.Max(1, 1 / ratio));
        }
        var sa = Fit(a.Image); var sb = Fit(b.Image);
        var u = new Uniforms
        {
            Mix = new(a.Image == null ? 0 : wa, b.Image == null ? 0 : wb, brightness, midnight == null ? 0 : 1),
            Overlay = midnight == null ? default : new(Fit(midnight.Title), midnight.Scale, 0),
            Outgoing = Picture(a), Incoming = Picture(b),
            FrontA = wa > 0 ? BindLayers(a, true, 2) : default,
            FrontB = wb > 0 ? BindLayers(b, true, 6) : default,
            Scale = new(sa.X, sa.Y, sb.X, sb.Y)
        };
        c.UpdateSubresource(in u, constant);
        c.RSSetViewport(0, 0, w, h); c.OMSetRenderTargets(view);
        if (a.Image != null) c.PSSetShaderResource(0, a.Image.View);
        if (b.Image != null) c.PSSetShaderResource(1, b.Image.View);
        if (midnight != null)
        {
            c.PSSetShaderResource(10, midnight.Title.View);
            c.PSSetShaderResource(11, midnight.Festive.View);
        }
        c.Draw(3, 0);
        c.PSUnsetShaderResources(0, midnight == null ? 10u : 12u);
        c.UnsetRenderTargets();
    }
    public void Dispose()
    {
        Context.ClearState(); Context.Flush();
        particles.Dispose(); vs.Dispose(); ps.Dispose(); compose.Dispose(); sampler.Dispose(); constant.Dispose(); layers.Dispose();
        Context.Dispose(); Factory.Dispose(); Device.Dispose();
    }
}

public sealed partial class Surface : HwndHost
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(int ex, string cls, string txt, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint hwnd, out RectI rect);
    [DllImport("user32.dll")] static extern nint SetCursor(nint cursor);
    public bool HidePointer { get; set; }
    protected override nint WndProc(nint hwnd, int msg, nint wp, nint lp, ref bool handled)
    {
        // A child HWND can inherit the previous surface's cursor. Capture also skips
        // WM_SETCURSOR during a drag, so reassert the operator pointer on captured moves.
        if (msg == 0x20)
        {
            if (HidePointer || PointerHandle != 0) { SetCursor(PointerHandle); handled = true; return 1; }
        }
        if (!HidePointer && msg is (0x200 or 0x201 or 0x202) && PointerHandle != 0 &&
            (GetCapture() == hwnd || GetCursor() == 0))
            SetCursor(PointerHandle);
        if (msg == 0x1f || msg == 0x18 && wp == 0) CancelPaintCapture();
        if (PaintInput != null && BrushMessage(hwnd, msg, lp, out var result)) { handled = true; return result; }
        if (msg == 0x14) { handled = true; return 1; }
        return base.WndProc(hwnd, msg, wp, lp, ref handled);
    }
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        if (PaintInput != null && !HidePointer)
            brushCursor = CreateBrushCursor((int)Math.Round(32 * VisualTreeHelper.GetDpi(this).DpiScaleX));
        return new(this, CreateWindowEx(0, "STATIC", "", 0x56000000, 0, 0, 1, 1, parent.Handle, 0, 0, 0));
    }
    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        CancelPaintCapture(); Release(); DestroyWindow(hwnd.Handle);
        if (brushCursor != 0) { DestroyCursor(brushCursor); brushCursor = 0; }
    }
    IDXGISwapChain1? chain;
    ID3D11RenderTargetView? view;
    int width, height;
    public int Frames { get; private set; }
    public void Render(Mixer mixer, SceneFrame a, SceneFrame b = default, float wa = 1, float wb = 0,
        float brightness = 1, MidnightOverlay? midnight = null)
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
        mixer.Draw(view!, width, height, a, b, wa, wb, brightness, midnight);
        var result = chain.Present(0, PresentFlags.DoNotWait);
        if (result.Code != unchecked((int)0x887A000A)) result.CheckError();
        if (result.Success) Frames++;
    }
    public void Release() { view?.Dispose(); view = null; chain?.Dispose(); chain = null; }
}
public struct RectI { public int Left, Top, Right, Bottom; }
