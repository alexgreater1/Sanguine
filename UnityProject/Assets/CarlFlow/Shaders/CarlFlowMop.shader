// CarlFlow: the player's mop (FlowCore.Mop.cs). Built every frame from camera-facing ribbons: the
// handle, the clamp and a few dozen cotton strands splayed on the floor. uv.x = across a ribbon
// (-1..1: shaded round, like a tube), uv.y = along a strand (0 at the clamp, 1 at its tip);
// vertex colour rgb = the part's own colour, a = 1 on strands (they soak up blood), 0 elsewhere;
// uv2.x = how glossy the part is (metal handle, plastic clamp, cotton), uv2.y = a random number per strand.
// Blood climbs the strands from their tips as the mop soaks it up (_MopBlood 0..1), and a
// pink-brown stain stays in them after wringing (_MopStain). Lit like the drops and wound pools.
Shader "Hidden/CarlFlow/Mop"
{
    SubShader
    {
        // (0.6.3) before the pools and out of the depth texture, as the drops (see CarlFlowDrops)
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+18" "DisableBatching"="True" }
        Cull Off                                                   // ribbons face the camera either way

        CGPROGRAM
        #pragma surface surf Mop vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowRoom.cginc"   // AirLight

        float4 _CFColor;    // blood colour, in the shader's colour space
        float4 _CFTint;     // x = brightness, y = shine
        float _MopBlood;    // how soaked the mop is (0..1)
        float _MopStain;    // how stained its cotton is (0..1)

        struct Input { float2 rib; float4 col; float gloss; float rnd; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.rib = v.texcoord.xy;
            o.col = v.color;
            o.gloss = v.texcoord1.x;
            o.rnd = v.texcoord1.y;
        }

        half4 LightingMop(SurfaceOutput s, half3 viewDir, UnityGI gi)
        {
            half3 n = s.Normal;
            half3 L = gi.light.dir;
            half3 Lc = gi.light.color;
            half4 c;
            c.rgb = s.Albedo * 0.45 * Lc * saturate(dot(n, L));
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            c.rgb += s.Albedo * (0.55 + 0.3 * amb) * (0.75 + 0.25 * n.z);
            half air = AirLight(gi.indirect.diffuse, half3(0, 0, 0));   // (0.6.4) the level's probes
            c.rgb *= air;
            if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half nv = saturate(dot(n, viewDir));
            half F = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.6, 0.3) * s.Gloss * air;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * pow(nh, 60.0) * 0.4 * s.Gloss;
            c.a = 1;
            return c;
        }

        inline void LightingMop_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(0.8, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
            gi.indirect.diffuse = ProbeFix(gi.indirect.diffuse);
        }

        float Hash11(float x) { return frac(sin(x * 91.3458) * 47453.5453); }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float u = clamp(IN.rib.x, -1.0, 1.0), along = saturate(IN.rib.y);
            // tangent space: x across the ribbon, z towards the camera: round like a tube
            o.Normal = normalize(float3(u * 0.9, 0.0, sqrt(saturate(1.0 - u * u)) + 0.1));

            float3 col = IN.col.rgb;
            float strand = IN.col.a;
            float gloss = IN.gloss;
            if (strand > 0.5)
            {
                // twisted cotton: faint bands along it
                col *= 0.85 + 0.15 * sin(along * 90.0 + u * 2.0);
                // a lasting stain, darker towards the tips
                float stain = _MopStain * (0.35 + 0.65 * along);
                col = lerp(col, _CFColor.rgb * 0.55 + float3(0.08, 0.05, 0.04), saturate(stain) * 0.8);
                // fresh blood climbing up from the tips, ragged where it ends
                float edge = _MopBlood * 1.25 - (1.0 - along) + (IN.rnd - 0.5) * 0.15 + (Hash11(floor(along * 30.0) + IN.rnd * 17.0) - 0.5) * 0.05;
                float wet = saturate(edge * 6.0);
                col = lerp(col, _CFColor.rgb * 0.8, wet);
                gloss = lerp(gloss, _CFTint.y, wet);
            }
            o.Albedo = col * _CFTint.x;
            o.Specular = 0.5;
            o.Gloss = gloss;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
