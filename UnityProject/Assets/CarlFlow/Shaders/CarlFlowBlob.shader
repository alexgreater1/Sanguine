// CarlFlow: blood pooled in a wound (chest/abdominal cavity).
// Drawn on a small lens-shaped mesh placed level at the wound's opening: its top is the pool's
// flat liquid surface, its skirt reaches down into the body (hidden there), so what shows is a
// level puddle filling the wound. Lit like the floor blood: mostly a fixed colour (the game's
// own blood is effectively unlit) with a sharp wet glint and a slow shimmer.
Shader "Hidden/CarlFlow/Blob"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+21" "DisableBatching"="True" }

        CGPROGRAM
        #pragma surface surf Blood noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine

        struct Input { float3 worldPos; };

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
            // stand-in light from an angle (not straight above), so a pool seen from above gets a
            // small glint rather than lighting up all over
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
            c.rgb += Lc * pow(nh, 350.0) * 0.8 * s.Gloss;          // one small, sharp wet glint
            c.a = s.Alpha;
            return c;
        }

        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(0.93, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
        }

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }
        float VNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                        lerp(Hash21(i + float2(0, 1)), Hash21(i + 1.0), u.x), u.y);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            // a slow shimmer on the pool's surface (tangent space; the mesh gives the lens shape)
            float2 wp = IN.worldPos.xz * 60.0;
            float nx = VNoise(wp + _Time.y * 0.7) - 0.5;
            float nz = VNoise(wp + 17.3 - _Time.y * 0.6) - 0.5;
            o.Normal = normalize(float3(nx * 0.08, nz * 0.08, 1.0));
            o.Albedo = _CFColor.rgb * _CFTint.x * 0.85;          // a pool in a wound is deep: a little darker
            o.Specular = 0.6;
            o.Gloss = _CFTint.y;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
