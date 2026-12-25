// Sanguine's maps: a night sky (skybox). Dark blue zenith, a warm glow of town lights at the horizon, two layers of stars,
// the moon with a halo, thin clouds lit from below by the glow. Values in gamma space, as the game renders.
// In the game it's drawn on a dome in the map (RenderSettings.skybox is stripped there); in the editor also the skybox, for the bake.
Shader "Hidden/CarlFlow/MapSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.008, 0.012, 0.032, 1)
        _Horizon ("Horizon glow", Color) = (0.115, 0.095, 0.085, 1)
        _Ground ("Below the horizon", Color) = (0.018, 0.018, 0.022, 1)
        _MoonDir ("Moon direction", Vector) = (-0.45, 0.5, 0.74, 0)
        _Moon ("Moon brightness", Float) = 1.6
        _Fog ("(161) 1 = nothing but fog: the colours MapFog.cginc fades to, no horizon", Float) = 0
        _Stars ("Stars", Float) = 1
        _Clouds ("Clouds", Float) = 0.55
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _Zenith, _Horizon, _Ground;
            float4 _MoonDir;
            float _Moon, _Stars, _Clouds, _Fog;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;   // a skybox or the map's own dome round the camera
                return o;
            }

            float Hash(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
            float3 Hash3(float3 p)
            {
                return frac(sin(float3(dot(p, float3(127.1, 311.7, 74.7)), dot(p, float3(269.5, 183.3, 246.1)), dot(p, float3(113.5, 271.9, 124.6)))) * 43758.5453);
            }
            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }
            float Fbm(float3 p)
            {
                float s = 0, a = 0.5;
                for (int i = 0; i < 5; i++) { s += a * Noise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return s;
            }
            // one layer of stars: `cells` cells a unit of the sphere, `share` of them hold one
            float Stars(float3 d, float cells, float share)
            {
                float3 p = d * cells;
                float3 c = floor(p), f = frac(p) - 0.5;
                float h = Hash(c);
                float3 off = (Hash3(c) - 0.5) * 0.55;
                float r = length(f - off);
                float b = saturate((h - (1 - share)) / share);
                float px = max(fwidth(p.x) + fwidth(p.y), 1e-3);       // keep a star at least a pixel wide
                float w = max(0.07, px * 0.6);
                return b * b * exp(-r * r / (w * w)) * (0.07 / w) * step(1 - share, h);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float up = saturate(h);
                float3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.42));
                // the glow lies low and brightest towards the town (+z, -x a little)
                float town = saturate(dot(normalize(float3(d.x, 0, d.z) + 1e-4), normalize(float3(-0.3, 0, 1))) * 0.5 + 0.5);
                col += _Horizon.rgb * 0.55 * town * exp(-up * 9);
                // clouds: thin sheets, dark against the stars, lit from below near the horizon
                float2 cp = d.xz / (h + 0.18) * 1.6;
                float cl = saturate((Fbm(float3(cp, 3.1)) - 0.48) * 2.4) * _Clouds * saturate(h * 6);
                float3 lit = lerp(_Zenith.rgb * 1.6, _Horizon.rgb * 1.25, exp(-up * 4));
                // moon
                float3 md = normalize(_MoonDir.xyz);
                float mc = dot(d, md);
                float disc = smoothstep(0.99988, 0.99994, mc);
                float mare = 0.82 + 0.18 * Noise(d * 900);
                float3 moon = float3(0.92, 0.94, 1.0) * _Moon * disc * mare;
                float halo = pow(saturate(mc), 900) * 0.18 + pow(saturate(mc), 40) * 0.035;
                // stars, fewer near the horizon (haze) and behind clouds
                float st = (Stars(d, 260, 0.012) * 1.2 + Stars(d, 620, 0.02) * 0.6) * _Stars * smoothstep(0.02, 0.3, h) * (1 - cl * 0.95);
                col += st * float3(0.9, 0.93, 1.0) + halo * float3(0.75, 0.8, 0.95);
                col = lerp(col, lit, cl);
                col += moon * (1 - cl * 0.7);
                // below the horizon: dark land, joined smoothly
                col = lerp(col, _Ground.rgb, smoothstep(0.0, -0.06, h));
                float3 fog = lerp(_Horizon.rgb, _Zenith.rgb, saturate(h * 1.6 + 0.12)) * (1 + 0.10 * (cl / max(_Clouds, 1e-3)) * saturate(h * 3) * step(1e-3, _Clouds)) + halo * float3(0.8, 0.84, 0.9) * 1.1;
                col = lerp(col, fog, _Fog);
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
