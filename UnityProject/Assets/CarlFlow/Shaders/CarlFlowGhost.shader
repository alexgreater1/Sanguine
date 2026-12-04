// Luminol on "ghost" patches: floor and wall tiles the fluid has recycled (the atlas holds 256),
// kept only as a light mesh of their surface and their luminol trace (FlowCore.Ghosts.cs).
// Draws nothing but the blue glow, where luminol was sprayed and blood had ever been.
Shader "Hidden/CarlFlow/Ghost"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Geometry+21" "DisableBatching"="True" "IgnoreProjector"="True" }
        Offset -2, -2
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            sampler2D _CFGhostTrace;   // most blood each cell ever held (mm), ghost atlas
            sampler2D _CFLumiSpots;    // 128 x 1: xyz = where luminol was sprayed, w = when
            float4 _CFLumi;            // x = sprayed spots, y = time now, z = glow strength, w = seconds it glows
            float4 _TileRect;          // xy = ghost atlas uv of this tile's corner, zw = its size
            float4 _CFGhostAtlas;      // x = 1 / ghost atlas px

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float flag : TEXCOORD1; float3 wpos : TEXCOORD2; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.flag = v.uv2.x;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // same as the surface shader's
            float LuminolAt(float3 wpos)
            {
                int n = (int)_CFLumi.x;
                float g = 0;
                [loop] for (int i = 0; i < n; i++)
                {
                    float4 sp = tex2Dlod(_CFLumiSpots, float4((i + 0.5) / 128.0, 0.5, 0, 0));
                    float3 d = wpos - sp.xyz;
                    float d2 = dot(d, d);
                    if (d2 > 0.25) continue;
                    float age = _CFLumi.y - sp.w;
                    float life = saturate(age / 0.5) * (1.0 - saturate((age - _CFLumi.w) / 10.0));
                    g += exp(-d2 / (2.0 * 0.16 * 0.16)) * life;
                }
                return saturate(g * 1.3);
            }

            float4 frag(v2f i) : SV_Target
            {
                clip(i.flag - 0.99);                  // a gap or a step under this triangle
                if (_CFLumi.x <= 0) discard;
                float2 hp = 0.5 * _CFGhostAtlas.xx;
                float2 uv = _TileRect.xy + clamp(i.uv * _TileRect.zw, hp, _TileRect.zw - hp);
                float tr = saturate(tex2Dlod(_CFGhostTrace, float4(uv, 0, 0)).r / 0.03);
                clip(tr - 0.001);
                float lu = LuminolAt(i.wpos) * tr;
                float2 gp = i.wpos.xz * 55.0 + i.wpos.y * 37.0 + _CFLumi.y * 0.4;
                float grain = lerp(0.55, 1.15, 0.6 * Noise(gp) + 0.4 * Noise(gp * 2.3 + 7.1));
                float a = saturate(lu * grain) * 0.9;
                clip(a - 0.01);
                return float4(float3(0.25, 0.6, 1.0) * lu * grain * _CFLumi.z * 1.6, a);
            }
            ENDCG
        }
    }
    FallBack Off
}
