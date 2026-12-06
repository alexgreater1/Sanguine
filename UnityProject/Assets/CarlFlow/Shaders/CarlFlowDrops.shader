// CarlFlow: the game's airborne blood droplets, drawn as the same fluid as the pools.
// One camera-facing quad per drop (FlowCore.Drops.cs), stretched along the drop's motion; the
// quad's corners carry (+-1, +-1) in uv, and the pixel shader rounds it off into a glossy bead
// with a sphere's normals, so each drop catches light and the room's reflection like a pool does.
// Lit like the wound pools (CarlFlowBlob): mostly a fixed colour with a sharp wet glint.
Shader "Hidden/CarlFlow/Drops"
{
    SubShader
    {
        // (0.6.3) drawn BEFORE the pools (Geometry+20) so they are in the pools' GrabPass, and a
        // RenderType of its own so the camera's depth (normals) texture leaves these quads out: the
        // pools' screen reflections found them in the depth but not in the grab, and mirrored the
        // floor behind them (white / orange stream-shaped patches where streams met a pool)
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+18" "DisableBatching"="True" }
        Cull Off                                                   // the quads face the camera either way

        CGPROGRAM
        #pragma surface surf Blood vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine
        float _CFOx;       // how strongly arterial / venous blood differ (0 = off)

        // uv2.x (0.5.9): the drop's oxygen, -1 venous .. +1 arterial (the same look as the pools)
        struct Input { float2 corner; float ox; };

        // as in CarlFlowSurface: ox below -1 = old blood (CARL Fester), dark brown-red at -2
        float3 Oxygenated(float3 col, float ox, float k)
        {
            float old = saturate(-ox - 1.0);
            float o = clamp(clamp(ox, -1.0, 1.0) * k, -1.5, 1.5);
            float red = saturate((col.r - max(col.g, col.b)) * 3.0);
            float3 art = col * lerp(float3(1.4, 1.4, 1.4), float3(1.45, 1.6, 1.3), red);
            float3 ven = col * lerp(float3(0.6, 0.6, 0.6), float3(0.58, 0.5, 0.66), red);
            float3 c = o >= 0 ? lerp(col, saturate(art), o * 0.65) : lerp(col, ven, -o * 0.65);
            float3 putrid = lerp(col * 0.33, col.r * float3(0.46, 0.27, 0.11), red);   // red turns a real brown (multiplying red alone stays red)
            return lerp(c, putrid, old * 0.92);
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.corner = v.texcoord.xy;
            o.ox = v.texcoord1.x;
        }

        half4 LightingBlood(SurfaceOutput s, half3 viewDir, UnityGI gi)
        {
            half3 n = s.Normal;
            half3 L = gi.light.dir;
            half3 Lc = gi.light.color;
            half4 c;
            c.rgb = s.Albedo * 0.3 * Lc * saturate(dot(n, L));
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            c.rgb += s.Albedo * (0.75 + 0.25 * amb);
            if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = gi.indirect.diffuse * 1.2 + 0.1;
            }
            half nv = saturate(dot(n, viewDir));
            half F = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.7, 0.35) * s.Gloss;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * pow(nh, 120.0) * 0.5 * s.Gloss;          // a bead's small, round glint
            c.a = s.Alpha;
            return c;
        }

        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(0.93, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 c = IN.corner;
            float r2 = dot(c, c);
            clip(1.0 - r2);                                        // round it off
            // tangent space: x along the drop's motion, y across it, z towards the camera
            o.Normal = normalize(float3(c * 0.95, sqrt(saturate(1.0 - r2)) + 0.05));
            o.Albedo = Oxygenated(_CFColor.rgb, IN.ox, _CFOx) * _CFTint.x;
            o.Specular = 0.6;
            o.Gloss = _CFTint.y;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
