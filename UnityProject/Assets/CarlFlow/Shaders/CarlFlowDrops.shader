// CarlFlow: the game's airborne blood droplets, drawn as the same fluid as the pools.
// One camera-facing quad per drop (FlowCore.Drops.cs), stretched along the drop's motion; the
// quad's corners carry (+-1, +-1) in uv, and the pixel shader rounds it off into a glossy bead
// with a sphere's normals, so each drop catches light and the room's reflection like a pool does.
// Lit like the wound pools (CarlFlowBlob): mostly a fixed colour with a sharp wet glint.
Shader "Hidden/CarlFlow/Drops"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+22" "DisableBatching"="True" }
        Cull Off                                                   // the quads face the camera either way

        CGPROGRAM
        #pragma surface surf Blood vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine

        struct Input { float2 corner; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.corner = v.texcoord.xy;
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
            o.Albedo = _CFColor.rgb * _CFTint.x;
            o.Specular = 0.6;
            o.Gloss = _CFTint.y;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
