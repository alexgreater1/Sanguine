// CarlFlow (165): the fine spray of blood on walls. The fluid's cells are 8 mm, so a drop of a few hundredths of a ml came out as a
// round blob over a centimetre wide. Each of those is a mark of its own here instead, 1-8 mm across: drawn out the way the drop was going
// (an ellipse as long as it hit at a slant, a tail off its front, sometimes a speck thrown on ahead), wet with a glint at first, then
// drying brown-red with a dark rim, like the runs. Small quads in a few meshes (FlowCore.Specks.cs), one draw call each.
Shader "Hidden/CarlFlow/Speck"
{
    SubShader
    {
        Tags { "Queue"="Geometry+19" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        ZWrite Off
        Cull Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        GrabPass { "_CFGrab" }   // shared with the pools: how lit the wall is (drawn just before them, so a run covers the specks it goes over)

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "CarlFlowRoom.cginc"

            float4 _CFColor;     // blood colour (global, follows CARL Blood Colors)
            float4 _CFTint;      // x = brightness, y = shine, w = opacity
            float4 _CFSpeckP;    // x = time now, y = 1 / seconds to go brown, z = oxygen's strength

            struct appdata
            {
                float4 vertex : POSITION;
                float3 what : NORMAL;       // x = half width (m), y = oxygen (-2..1), z = seed 0..1
                float4 along : TANGENT;     // xyz = the way it was going (world), w = tail past its body, in half widths
                float2 uv : TEXCOORD0;      // place on it, in half widths: x along, y across
                float2 uv2 : TEXCOORD1;     // x = body's half length in half widths, y = when it landed
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 q : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                float3 wpos : TEXCOORD2;
                nointerpolation float3 what : TEXCOORD3;
                nointerpolation float4 along : TEXCOORD4;
                nointerpolation float2 more : TEXCOORD5;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;      // (166: marks on things that move are laid in their own space)
                float3 at = w;
                float3 toEye = _WorldSpaceCameraPos - w;
                float dist = length(toEye);
                w += toEye / max(dist, 1e-4) * min(0.0004 + 0.0004 * dist, 0.004);   // just off the wall, under the fluid's blood
                o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.0));
                o.wpos = at;
                o.q = v.uv;
                o.what = v.what;
                o.along = float4(mul((float3x3)unity_ObjectToWorld, v.along.xyz), v.along.w);
                o.more = v.uv2;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), f.x), f.y);
            }
            float SMin(float a, float b, float k) { float h = saturate(0.5 + 0.5 * (b - a) / k); return lerp(b, a, h) - k * h * (1.0 - h); }
            float3 Browned(float3 col, float3 f)
            {
                float redLead = saturate(1.25 * max(col.r - max(col.g, col.b), 0.0) / max(col.r, 1e-4));
                return col * lerp(f.rrr, f, redLead);
            }
            float3 Oxygenated(float3 col, float ox, float k)       // as CarlFlowSurface
            {
                float old = saturate(-ox - 1.0);
                float o = clamp(clamp(ox, -1.0, 1.0) * k, -1.5, 1.5);
                float red = saturate((col.r - max(col.g, col.b)) * 3.0);
                float3 art = col * lerp(float3(1.4, 1.4, 1.4), float3(1.45, 1.6, 1.3), red);
                float3 ven = col * lerp(float3(0.6, 0.6, 0.6), float3(0.58, 0.5, 0.66), red);
                float3 c = o >= 0 ? lerp(col, saturate(art), o * 0.65) : lerp(col, ven, -o * 0.65);
                return lerp(c, lerp(col * 0.33, col.r * float3(0.46, 0.27, 0.11), red), old * 0.92);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 du = ddx(i.wpos), dv = ddy(i.wpos);
                float2 q = i.q;
                float W = i.what.x, seed = i.what.z, el = max(i.more.x, 1.0), tail = max(i.along.w, 0.0);
                float px = max(length(fwidth(q)) * 0.7071, 1e-4);           // a pixel, in half widths
                // its body: an ellipse, its edge a little uneven
                float2 e = float2(q.x / el, q.y);
                float r = length(e);
                float2 way = e / max(r, 1e-4);
                float edge = 1.0 + 0.16 * (Noise(way * 1.7 + seed * 37.0) - 0.5) + 0.12 * (Noise(way * 4.5 + seed * 71.0) - 0.5);
                float grad = length(float2(e.x / el, e.y)) / max(r, 1e-4);
                float d = (r - edge) / max(grad, 0.2);
                // its tail, thinning out to a point
                if (tail > 0.05)
                {
                    float t = saturate((q.x - 0.2 * el) / (0.8 * el + tail));
                    float hw = 0.62 * pow(1.0 - t, 1.25) * (0.8 + 0.4 * Noise(float2(q.x * 0.9, seed * 53.0)));
                    float dt = max(abs(q.y - 0.18 * (Noise(float2(q.x * 0.35, seed * 91.0)) - 0.5) * t) - hw, max(0.2 * el - q.x, q.x - (el + tail)));
                    d = SMin(d, dt, 0.25);
                    // and a speck thrown on ahead of it
                    float sr = 0.30 * Hash(float2(seed, 3.7));
                    if (sr > 0.10) d = min(d, length(q - float2(el + tail + 0.5 + sr * 3.0, 0.4 * (Hash(float2(seed, 8.1)) - 0.5))) - sr);
                }
                float a = saturate(0.5 - d / px);
                clip(a - 0.004);

                float3 base = Oxygenated(_CFColor.rgb, i.what.y, _CFSpeckP.z);
                float age = max(0.0, _CFSpeckP.x - i.more.y) * _CFSpeckP.y;
                float small = saturate(W / 0.003);                          // (a fine one dries in seconds, a big one slowly)
                float aged = smoothstep(0.15, 1.0, age / lerp(0.35, 1.0, small));
                float inside = saturate(-d);                                // 0 at its rim .. 1 well in
                float deep = inside * small;
                float3 fresh = base * lerp(float3(0.98, 0.76, 0.77), float3(0.56, 0.40, 0.42), deep);      // (166: as dark as the runs beside it; was 1.45 .. 0.72)
                float rim = 1.0 - smoothstep(0.10, 0.45, -d);
                float3 dry = lerp(Browned(base, float3(0.72, 1.25, 0.75)), Browned(base, float3(0.32, 0.42, 0.34)), saturate(rim * 0.9 + (1.0 - small) * 0.35));
                float room = RoomLightD(i.wpos, du, dv, true);
                room = min(room, 1.0 + (room - 1.0) * 0.6) * 0.86;            // (on a brightly lit wall no brighter than the runs)
                float3 col = lerp(fresh, dry, aged) * _CFTint.x * room;

                // wet: a bead with a glint (as the runs': a lamp up and out from the wall)
                float wet = (1.0 - aged) * small;
                if (wet > 0.02)
                {
                    float3 n = normalize(cross(dv, du));
                    float3 eye = normalize(_WorldSpaceCameraPos - i.wpos);
                    n *= dot(n, eye) < 0.0 ? -1.0 : 1.0;
                    float3 al = normalize(i.along.xyz), ac = cross(n, al);
                    float3 side = normalize(cross(float3(0.01, 1.0, 0.02), n));
                    float3 bead = normalize(n + (al * (e.x / el) + ac * e.y) * 0.55);
                    float3 h = normalize(normalize(n + float3(0, 0.75, 0) + side * 0.55) + eye);
                    float3 off = bead - h;
                    col += exp(-dot(off, off) / 0.012) * wet * 0.55 * _CFTint.y * room * saturate(-d * 4.0) * saturate(0.35 / px);
                }
                fixed4 c = fixed4(col, a * saturate(_CFTint.w));
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}