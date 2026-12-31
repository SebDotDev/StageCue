Texture2D a : register(t0);
Texture2D b : register(t1);
Texture2D a0 : register(t2);
Texture2D a1 : register(t3);
Texture2D a2 : register(t4);
Texture2D a3 : register(t5);
Texture2D b0tex : register(t6);
Texture2D b1tex : register(t7);
Texture2D b2tex : register(t8);
Texture2D b3tex : register(t9);
Texture2D midnightTitle : register(t10);
Texture2D midnightEffects : register(t11);
SamplerState bilinear : register(s0);
struct LayerParams {
    float4 transform; // UV scale, center offset
    float4 options;   // opacity, blend mode, premultiplied alpha flag
};
struct PictureParams {
    float4 fx;        // glow, lines, brightness, adjustment opacity
    float4 motion;    // zoom, hue rotation, RGB split, ripple
};
cbuffer Show : register(b0) {
    float4 mixParams; // outgoing, incoming, blackout multiplier, midnight enabled
    float4 scaleUV;
    float4 overlay;   // title aspect fit and animation scale
    PictureParams sceneA, sceneB;
    LayerParams frontA[4], frontB[4];
}
struct Pixel { float4 pos : SV_POSITION; float2 uv : TEXCOORD; };
cbuffer Layers : register(b1) { LayerParams layers[4]; float baseOpacity; }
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
float3 stackOver(float3 c, float2 uv, LayerParams params[4], Texture2D t0, Texture2D t1, Texture2D t2, Texture2D t3) {
    c = over(c, t0, uv, params[0]);
    c = over(c, t1, uv, params[1]);
    c = over(c, t2, uv, params[2]);
    return over(c, t3, uv, params[3]);
}
float4 Compose(Pixel p) : SV_TARGET {
    float3 c = a.SampleLevel(bilinear, p.uv, 0).rgb * baseOpacity;
    return float4(stackOver(c, p.uv, layers, a0, a1, a2, a3), 1);
}
Pixel VS(uint id : SV_VertexID) {
    Pixel p;
    p.uv=float2((id<<1)&2,id&2);
    p.pos=float4(p.uv*float2(2,-2)+float2(-1,1),0,1);
    return p;
}
float3 readFrame(Texture2D tex,Pixel p,float2 scale,PictureParams scene,LayerParams front[4],
                 Texture2D t0, Texture2D t1, Texture2D t2, Texture2D t3) {
    float4 motion=scene.motion;
    float2 q=(p.uv-0.5)*scale+0.5;
    if(any(q<0)||any(q>1))return 0;
    float2 canvas=q;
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
    float strength=scene.fx.x;
    if(strength>0){
        float2 dx=float2(.007,0),dy=float2(0,.012);
        float3 blur=tex.SampleLevel(bilinear,q+dx,0).rgb+tex.SampleLevel(bilinear,q-dx,0).rgb+
                    tex.SampleLevel(bilinear,q+dy,0).rgb+tex.SampleLevel(bilinear,q-dy,0).rgb;
        c+=strength*blur*blur*.043;
    }
    if(motion.y>0) {
        // Rotate around the gray axis so neutral colors stay neutral.
        float3 axis=float3(.57735027,.57735027,.57735027);
        float s, k;
        sincos(motion.y*3.14159265,s,k);
        c=max(0,c*k+cross(axis,c)*s+axis*dot(axis,c)*(1-k));
    }
    c*=scene.fx.z*(1-scene.fx.y*(.32+.32*cos(p.pos.y*2.094395)));
    if(scene.fx.w<1) c=lerp(tex.SampleLevel(bilinear,canvas,0).rgb,c,scene.fx.w);
    return stackOver(c,canvas,front,t0,t1,t2,t3);
}
float4 PS(Pixel p) : SV_TARGET {
    float3 outgoing=0, incoming=0;
    if(mixParams.x>0)outgoing=readFrame(a,p,scaleUV.xy,sceneA,frontA,a0,a1,a2,a3);
    if(mixParams.y>0)incoming=readFrame(b,p,scaleUV.zw,sceneB,frontB,b0tex,b1tex,b2tex,b3tex);
    float3 c;
    // Mix the two completed scenes in approximate linear light. Blending encoded
    // video values directly dims details against the other scene's dark areas.
    if(mixParams.x>0 && mixParams.y>0) {
        float3 light=mixParams.x*pow(outgoing,2.2)+mixParams.y*pow(incoming,2.2);
        c=pow(light,1.0/2.2);
    } else {
        c=mixParams.x*outgoing+mixParams.y*incoming;
    }
    // Premultiplied show-wide graphics stay above both decks, below master blackout.
    if (mixParams.w > 0) {
        float4 sparks = midnightEffects.SampleLevel(bilinear, p.uv, 0);
        c = c * (1 - sparks.a) + sparks.rgb;
        float2 uv = (p.uv - .5) * overlay.xy / overlay.z + .5;
        if (all(uv >= 0) && all(uv <= 1)) {
            float4 title = midnightTitle.SampleLevel(bilinear, uv, 0);
            c = c * (1 - title.a) + title.rgb;
        }
    }
    return float4(saturate(c)*mixParams.z,1);
}

// Draw an oriented rectangle around each stroke segment or particle.
struct Stamp { float4 shape, axes, color; };
cbuffer Brushes : register(b2) { Stamp stamps[1024]; }
struct BrushPixel {
    float4 pos : SV_POSITION;
    float2 q : TEXCOORD0;
    nointerpolation float2 style : TEXCOORD1;
    nointerpolation float4 color : COLOR;
};
BrushPixel BrushVS(uint vertex : SV_VertexID, uint instance : SV_InstanceID) {
    Stamp stamp=stamps[instance];
    float2 corner=float2(vertex==1 || vertex==4 || vertex==5 ? 1 : -1,
                         vertex==0 || vertex==1 || vertex==4 ? -1 : 1);
    float2 pos=stamp.shape.xy+corner.x*stamp.axes.xy+corner.y*stamp.axes.zw;
    BrushPixel p;
    p.pos=float4(pos*float2(2,-2)+float2(-1,1),0,1);
    p.q=corner; p.style=stamp.shape.zw; p.color=stamp.color;
    return p;
}
float4 BrushPS(BrushPixel p) : SV_TARGET {
    float2 q=abs(p.q);
    float kind=p.style.x, param=p.style.y;
    float d=length(q);
    float core=0, opacity=0;
    if(kind==0) { // Neon tube with rounded caps
        d=length(float2(max(0,q.x*(1+param)-param),q.y));
        core=1-smoothstep(.04,.15,d);
        opacity=1-smoothstep(.15,.26,d)+.55*exp(-5*d*d);
    } else if(kind==1) { // Sparks
        core=1-smoothstep(.05,.32,d);
        opacity=1-smoothstep(.24,1,d);
    } else if(kind==2) { // Fireflies
        core=1-smoothstep(.03,.17,d);
        opacity=exp(-5*d*d);
    } else if(kind==3) { // Confetti
        opacity=1-smoothstep(.79,1,max(q.x,q.y));
    } else if(kind==4) { // Stars
        float ray=min(q.x,q.y)*6+max(q.x,q.y);
        core=1-smoothstep(.03,.26,d);
        opacity=1-smoothstep(.25,1,ray)+.72*exp(-7*d*d);
    } else if(kind==5) { // Ripples
        float edge=abs(d-(1-2*param));
        opacity=1-smoothstep(.2*param,1.9*param,edge);
        core=1-smoothstep(0,param,edge);
    } else if(kind==6) { // Translucent pigment with a narrow folded edge
        float y=p.q.y+.2*sin(param+p.q.x*2.4);
        float ridge=y+.18*sin(param*1.7-p.q.x*3.1);
        float falloff=saturate(1-dot(q,q));
        opacity=falloff*falloff*(.52*exp(-4*y*y)+.48*exp(-90*ridge*ridge));
    } else { // Fine diffuse dust
        opacity=saturate(1-d*d);
        opacity*=opacity;
    }
    float alpha=saturate(opacity)*p.color.a;
    return float4(lerp(p.color.rgb,1,core*.72)*alpha,alpha);
}
