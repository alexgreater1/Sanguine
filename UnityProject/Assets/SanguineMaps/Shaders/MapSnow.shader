// (178) Sanguine's maps: ground under snow. As MapLit (the game's lighting, its bounced light baked into _MapLight), one surface blended by the mesh's vertex
// colours: loose snow (what is left), r = driven and trodden flat (greyer, smoother), g = icy (glazed), b = the road's grit showing through. uv = metres.
// Tracks: what the game side presses into it (FlowCore.Snow.cs): _CFSnowTex over _CFSnowRect (x0, z0, 1 / width, 1 / depth), r = how deep, 0..1.
Shader "Hidden/CarlFlow/MapSnow"
{
    Properties
    {
        _Color ("Snow tint", Color) = (1,1,1,1)
        _MainTex ("Snow", 2D) = "white" {}
        _BumpMap ("Snow normal", 2D) = "bump" {}
        _Main2 ("Grit", 2D) = "grey" {}
        _Color2 ("Grit tint", Color) = (1,1,1,1)
        _Scales ("Repeats a metre: snow, grit; sparkle", Vector) = (0.6, 0.5, 1, 0)
        _MapLight ("Baked light (uv2)", 2D) = "black" {}
        _MapLightK ("Baked light on", Float) = 0
        _MapBoost ("Baked light scale", Float) = 1
        _SkyRefl ("What it mirrors", Color) = (0.045, 0.058, 0.095, 1)
        _HighTint ("Sunlight high on the mountain (times this, where it is warm)", Color) = (1, 1, 1, 1)
        _HighY ("From, to (m)", Vector) = (20, 40, 0, 0)
        _Relief ("Shape in the baked light: towards the bright sky (x, z), how much", Vector) = (0.61, -0.79, 0.8, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf MapStd vertex:Sink tessellate:Fine fullforwardshadows addshadow nolightmap nodynlightmap nodirlightmap noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 4.6
        #include "UnityPBSLighting.cginc"
        #include "Assets/CarlFlow/Shaders/CarlFlowSnowDeep.cginc"

        sampler2D _MainTex, _BumpMap, _Main2, _MapLight;
        half4 _HighTint; float4 _HighY;
        fixed4 _Color, _Color2, _SkyRefl;
        half4 _Scales;
        half _MapLightK, _MapBoost;
        half4 _Relief;
        // (181) near the eye the mesh is made as fine as a footprint needs, and goes down where something is pressed in (vertex alpha = how deep the snow lies, 1 m = 1)
        struct SnowV { float4 vertex : POSITION; float4 tangent : TANGENT; float3 normal : NORMAL; float2 texcoord : TEXCOORD0; float2 texcoord1 : TEXCOORD1; float2 texcoord2 : TEXCOORD2; float4 color : COLOR; };
        float Fineness(float3 a, float3 b, float deep)
        {
            float d = distance((a + b) * 0.5, _WorldSpaceCameraPos), len = distance(a, b);
            float cell = 0.017 + 0.0070 * max(d - 1.5, 0.0);
            return _CFSnowDeepK > 0.5 && deep > 0.01 && d < 24.0 ? clamp(len / cell * saturate((24.0 - d) / 8.0), 1.0, 24.0) : 1.0;
        }
        float4 Fine(SnowV v0, SnowV v1, SnowV v2)
        {
            float3 a = mul(unity_ObjectToWorld, v0.vertex).xyz, b = mul(unity_ObjectToWorld, v1.vertex).xyz, c = mul(unity_ObjectToWorld, v2.vertex).xyz;
            float4 t = float4(Fineness(b, c, max(v1.color.a, v2.color.a)), Fineness(c, a, max(v2.color.a, v0.color.a)), Fineness(a, b, max(v0.color.a, v1.color.a)), 1.0);
            t.w = (t.x + t.y + t.z) / 3.0;
            return t;
        }
        // (183) snow shoved up before what goes through it (FlowCore.Snow.Deep.cs): x, z, how high (m), how wide (m); the way it goes, how far drawn out across it
        float4 _CFHeap0, _CFHeap1, _CFHeap2, _CFHeap3, _CFHeap4, _CFHeap5, _CFHeapW0, _CFHeapW1, _CFHeapW2, _CFHeapW3, _CFHeapW4, _CFHeapW5;
        float _CFHeapN;
        void Heap(float2 xz, float4 h, float4 w, inout float up, inout float2 g)
        {
            float2 d = xz - h.xy; float2 q = float2(dot(d, w.xy), dot(d, float2(-w.y, w.x)) / max(w.z, 1.0));
            q.x *= q.x > 0 ? 1.0 : 1.7;                      // (steep behind, where the leg is; running out before it)
            float r = max(h.w, 0.02), e = h.z * exp(-dot(q, q) / (r * r));
            up += e; g += (w.xy * q.x + float2(-w.y, w.x) * q.y / max(w.z, 1.0)) * (2.0 * e / (r * r));
        }
        // how much higher it lies there, and (g) how steeply it falls away
        float Heaps(float2 xz, float deep, out float2 g)
        {
            float up = 0; g = 0;
            Heap(xz, _CFHeap0, _CFHeapW0, up, g); Heap(xz, _CFHeap1, _CFHeapW1, up, g); Heap(xz, _CFHeap2, _CFHeapW2, up, g);
            Heap(xz, _CFHeap3, _CFHeapW3, up, g); Heap(xz, _CFHeap4, _CFHeapW4, up, g); Heap(xz, _CFHeap5, _CFHeapW5, up, g);
            float k = saturate((deep - 0.03) / 0.10); g *= k; return up * k;
        }
        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
        }
        void Sink(inout SnowV v)
        {
            if (_CFSnowDeepK > 0.5 && _CFSnowOn > 0.5 && v.color.a > 0.004)
            {
                float3 w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                v.vertex.y -= SnowDown(w.xz, v.color.a);
                [branch] if (_CFHeapN > 0.5) { float2 g; float up = Heaps(w.xz, v.color.a, g); v.vertex.y += up * (0.72 + 0.56 * Noise(w.xz * 13.0)); }
            }
        }

        struct Input
        {
            float2 uv_MainTex;
            float2 uv2_MapLight;
            float3 worldPos;
            float4 color : COLOR;
        };

        struct SurfaceOutputMap
        {
            fixed3 Albedo;
            float3 Normal;
            half3 Emission;
            half Metallic;
            half Smoothness;
            half Occlusion;
            fixed Alpha;
            half3 Baked;
            half BakedOn;
            half Spark;
        };

        inline SurfaceOutputStandard Std(SurfaceOutputMap s)
        {
            SurfaceOutputStandard o;
            o.Albedo = s.Albedo; o.Normal = s.Normal; o.Emission = s.Emission; o.Metallic = s.Metallic;
            o.Smoothness = s.Smoothness; o.Occlusion = s.Occlusion; o.Alpha = s.Alpha;
            return o;
        }
        inline half4 LightingMapStd(SurfaceOutputMap s, float3 viewDir, UnityGI gi)
        {
            half4 c = LightingStandard(Std(s), viewDir, gi);
            c.rgb += gi.light.color * s.Spark;                      // (single crystals that happen to face the lamp)
            return c;
        }
        inline void LightingMapStd_GI(SurfaceOutputMap s, UnityGIInput data, inout UnityGI gi)
        {
            LightingStandard_GI(Std(s), data, gi);
            gi.indirect.diffuse = lerp(gi.indirect.diffuse, s.Baked, s.BakedOn);
            half lum = dot(s.Baked, half3(0.3, 0.59, 0.11));
            // (one colour, not the reflection probes: a piece of ground took the one it had most of, also a room's, and ended in a line beside the next)
            gi.indirect.specular = _SkyRefl.rgb * lerp(1, saturate(0.3 + lum * 1.6), s.BakedOn);
        }

        float Mark(float2 uv) { return tex2D(_CFSnowTex, uv).r; }

        void surf(Input IN, inout SurfaceOutputMap o)
        {
            float2 m = IN.uv_MainTex;                       // metres
            float2 u1 = m * _Scales.x;
            half big = Noise(m * 0.23) * 0.6 + Noise(m * 0.71 + 5.3) * 0.4, clod = Noise(m * 7.0) * 0.6 + Noise(m * 19.0) * 0.4;
            half pack = saturate(IN.color.r * 1.25 - 0.12 + (big - 0.5) * 0.35), ice = saturate(IN.color.g * 1.4 - 0.2 + (big - 0.5) * 0.6), grit = saturate((IN.color.b * 1.4 - 0.55 + (clod - 0.5) * 1.1 + (big - 0.5) * 0.6) * 2.2);
            half3 snow = lerp(tex2D(_MainTex, u1).rgb, tex2D(_MainTex, float2(u1.y, -u1.x) * 0.31 + 0.27).rgb, 0.45);
            half3 n = UnpackNormal(tex2D(_BumpMap, u1)), n2 = UnpackNormal(tex2D(_BumpMap, float2(u1.y, -u1.x) * 0.31 + 0.27));
            n = normalize(half3(n.xy + n2.xy * 0.8, n.z));

            // tracks
            float d = 0; float2 slope = 0; half rough0 = 0;
            [branch] if (_CFSnowOn > 0.5)
            {
                float2 uv = (IN.worldPos.xz - _CFSnowRect.xy) * _CFSnowRect.zw;
                float2 e = _CFSnowRect.zw * 0.022;
                d = Mark(uv);
                float dx = Mark(uv + float2(e.x, 0)) - Mark(uv - float2(e.x, 0)), dz = Mark(uv + float2(0, e.y)) - Mark(uv - float2(0, e.y));
                // (181: as deep as the snow really is there; a hole's sides not steeper than ~65 degrees)
                slope = float2(dx, dz) * (lerp(0.060 * lerp(1.0, 0.62, pack), clamp(IN.color.a, 0.012, 0.30), _CFSnowDeepK) / 0.044);
                [branch] if (_CFHeapN > 0.5 && _CFSnowDeepK > 0.5)
                {
                    // (its lumps: the slope of the noise it is raised by)
                    float2 g; float up = Heaps(IN.worldPos.xz, IN.color.a, g), l0 = Noise(IN.worldPos.xz * 13.0);
                    slope += g - up * 0.56 * float2(Noise((IN.worldPos.xz + float2(0.02, 0)) * 13.0) - l0, Noise((IN.worldPos.xz + float2(0, 0.02)) * 13.0) - l0) / 0.02;
                    pack *= 1 - saturate(up * 25.0) * 0.8;                      // (loose, fresh snow)
                }
                slope /= 1.0 + 0.45 * length(slope);
                rough0 = saturate(d * 1.4);
            }
            half3 c = snow * _Color.rgb;
            c = lerp(c, c * half3(0.84, 0.88, 0.93) * lerp(0.90, 1.03, clod), pack);                        // trodden: greyer, uneven
            c *= lerp(half3(1, 1, 1), half3(0.70, 0.78, 0.88), saturate(d) * lerp(0.95, 0.62, pack));      // the bottom of a track: shaded, pressed
            half3 gr = tex2D(_Main2, m * _Scales.y).rgb * _Color2.rgb;
            c = lerp(c, gr, grit * 0.85);
            c = lerp(c, c * half3(0.72, 0.85, 0.93), ice * 0.7);
            n = normalize(lerp(n, half3(0, 0, 1), saturate(pack * 0.45 + ice * 0.8 + rough0 * 0.4)));
            // (the ground's tangents run along +x, uv = world metres: a track's walls lean in)
            half2 grain = n.xy;
            n = normalize(half3(n.xy + slope, n.z));
            o.Albedo = c;
            o.Alpha = 1;
            o.Normal = n;
            o.Smoothness = lerp(lerp(0.16, 0.30, pack), 0.82, ice) * (1 - grit * 0.7);
            o.Metallic = 0;
            o.Occlusion = 1 - 0.25 * saturate(d);
            o.Emission = 0;
            // (179) what is baked knows nothing of the grain, nor of what is pressed in later: what leans towards the bright half of the sky gets more of it, the bottom of a track less
            half lean = dot(n.xy - grain * 0.45, _Relief.xy) * _Relief.z;
            half3 baked = tex2D(_MapLight, IN.uv2_MapLight).rgb * _MapBoost * max(1 + lean * half3(1.08, 1.0, 0.90), 0.35) * (1 - 0.22 * saturate(d));
            // (181, owner: the summit's light "slightly (not too much) golder") only where it is warm already
            half high = smoothstep(_HighY.x, _HighY.y, IN.worldPos.y) * saturate((baked.r - baked.b) * 5.0);
            baked *= lerp(half3(1, 1, 1), _HighTint.rgb, high);
            // (181) the pond's bed: what is baked there is black under its ice, mended from the shore in squares: one even light instead, less the deeper
            half bed = saturate((-0.30 - IN.worldPos.y) * 5.0) * step(0.6, IN.color.b);
            baked = lerp(baked, half3(2.0, 2.3, 2.5) * lerp(1.0, 0.45, saturate((-0.3 - IN.worldPos.y) * 0.5)) * (0.85 + 0.3 * big), bed);
            o.Baked = baked;
            o.BakedOn = _MapLightK;

            // crystals: a few cells of a fine lattice turned just so, by where one looks from; none where a cell is smaller than a pixel
            float px = max(fwidth(IN.worldPos.x) + fwidth(IN.worldPos.z), 1e-5);
            float3 v = normalize(_WorldSpaceCameraPos - IN.worldPos);
            float2 cell = floor(m * 190.0);
            float h = Hash(cell), tw = frac(h * 57.31 + dot(v.xz, float2(3.7, 2.9)) * 2.3 + v.y * 1.9);
            half sp = step(0.988, Hash(cell + 17.3)) * smoothstep(0.90, 1.0, tw) * saturate(1.6 - px * 260.0) * (1 - pack * 0.75) * (1 - ice) * (1 - grit) * _Scales.z;
            o.Spark = sp * 1.6;
            o.Emission = baked * (sp * 2.6);
        }
        ENDCG
    }
    FallBack Off
}
