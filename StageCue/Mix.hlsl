Texture2D a : register(t0);
Texture2D b : register(t1);
SamplerState bilinear : register(s0);
cbuffer Show : register(b0) {
    float4 mixParams; // outgoing, incoming, brightness, blackout multiplier
    float4 fx;        // glow, lines, FFT envelope, output height
    float4 scaleUV;
}
struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD; };
Pixel VS(uint id : SV_VertexID) {
    Pixel p;
    p.uv=float2((id<<1)&2,id&2);
    p.pos=float4(p.uv*float2(2,-2)+float2(-1,1),0,1);
    return p;
}
float3 readFrame(Texture2D tex,float2 uv,float2 scale) {
    float2 q=(uv-0.5)*scale+0.5;
    if(any(q<0)||any(q>1))return 0;
    float3 c=tex.SampleLevel(bilinear,q,0).rgb;
    float strength=fx.x+fx.z*0.7;
    if(strength>0){
        float2 dx=float2(.007,0),dy=float2(0,.012);
        float3 blur=tex.SampleLevel(bilinear,q+dx,0).rgb+tex.SampleLevel(bilinear,q-dx,0).rgb+
                    tex.SampleLevel(bilinear,q+dy,0).rgb+tex.SampleLevel(bilinear,q-dy,0).rgb;
        c+=strength*blur*blur*.043;
    }
    return c;
}
float4 PS(Pixel p) : SV_TARGET {
    float3 c=0;
    if(mixParams.x>0)c+=mixParams.x*readFrame(a,p.uv,scaleUV.xy);
    if(mixParams.y>0)c+=mixParams.y*readFrame(b,p.uv,scaleUV.zw);
    c*=mixParams.z*(1+fx.z*.85);
    c*=1-fx.y*(.32+.32*cos(p.pos.y*2.094395));
    return float4(saturate(c)*mixParams.w,1);
}
