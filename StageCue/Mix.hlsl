Texture2D a : register(t0);
Texture2D b : register(t1);
Texture2D overlay2 : register(t2);
Texture2D overlay3 : register(t3);
SamplerState bilinear : register(s0);
cbuffer Show : register(b0) {
    float4 mixParams; // outgoing, incoming, brightness, blackout multiplier
    float4 fx;        // glow, lines, reactive glow, reactive brightness
    float4 scaleUV;
    float4 motion;    // zoom, hue rotation, RGB split, ripple
}
struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD; };
struct LayerParams {
    float4 transform; // UV scale, center offset
    float4 options;   // opacity, blend mode, premultiplied alpha flag
};
cbuffer Layers : register(b1) { LayerParams layers[3]; }
float3 over(float3 below, Texture2D tex, float2 uv, LayerParams layer) {
    float2 q = (uv - .5 - layer.transform.zw) * layer.transform.xy + .5;
    if (layer.options.x == 0 || any(q < 0) || any(q > 1)) return below;
    float4 src = tex.SampleLevel(bilinear, q, 0);
    float alpha = layer.options.z > 0 ? src.a : 1;
    float3 top = src.rgb * layer.options.x;
    if (layer.options.y == 2) return saturate(below + top);
    if (layer.options.y == 1) return below + (1 - below) * top;
    return below * (1 - alpha * layer.options.x) + top;
}
float4 Compose(Pixel p) : SV_TARGET {
    float3 c = a.SampleLevel(bilinear, p.uv, 0).rgb;
    c = over(c, b, p.uv, layers[0]);
    c = over(c, overlay2, p.uv, layers[1]);
    c = over(c, overlay3, p.uv, layers[2]);
    return float4(c, 1);
}
Pixel VS(uint id : SV_VertexID) {
    Pixel p;
    p.uv=float2((id<<1)&2,id&2);
    p.pos=float4(p.uv*float2(2,-2)+float2(-1,1),0,1);
    return p;
}
float3 readFrame(Texture2D tex,float2 uv,float2 scale) {
    float2 q=(uv-0.5)*scale+0.5;
    if(any(q<0)||any(q>1))return 0;
    q=(q-.5)/(1+motion.x*.30)+.5;
    if(motion.w>0) {
        float2 d=q-.5;
        q+=d*(q*(1-q))*motion.w*.55*sin(54*length(d)-6*motion.w);
    }
    float3 c=tex.SampleLevel(bilinear,q,0).rgb;
    if(motion.z>0) {
        float2 shift=float2(.022*motion.z,0);
        c.r=tex.SampleLevel(bilinear,q+shift,0).r;
        c.b=tex.SampleLevel(bilinear,q-shift,0).b;
    }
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
    float3 outgoing=0, incoming=0;
    if(mixParams.x>0)outgoing=readFrame(a,p.uv,scaleUV.xy);
    if(mixParams.y>0)incoming=readFrame(b,p.uv,scaleUV.zw);
    float3 c;
    // Mix the two completed scenes in approximate linear light. Blending encoded
    // video values directly dims details against the other scene's dark areas.
    if(mixParams.x>0 && mixParams.y>0) {
        float3 light=mixParams.x*pow(outgoing,2.2)+mixParams.y*pow(incoming,2.2);
        c=pow(light,1.0/2.2);
    } else {
        c=mixParams.x*outgoing+mixParams.y*incoming;
    }
    if(motion.y>0) {
        // Rotate around the gray axis so neutral colors stay neutral.
        float3 axis=float3(.57735027,.57735027,.57735027);
        float s, k;
        sincos(motion.y*3.14159265,s,k);
        c=max(0,c*k+cross(axis,c)*s+axis*dot(axis,c)*(1-k));
    }
    c*=mixParams.z*(1+fx.w*.85);
    c*=1-fx.y*(.32+.32*cos(p.pos.y*2.094395));
    return float4(saturate(c)*mixParams.w,1);
}
