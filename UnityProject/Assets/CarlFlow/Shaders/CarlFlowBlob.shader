// CarlFlow: blood pooled in a wound (FlowCore.Cavities.cs).
// A level liquid surface inside the wound's hollow, drawn on a mesh FlowCore builds over the
// hollow each frame: flat at the blood's level, uv.x = how deep the blood is over the hollow's
// floor at each point (m; below 0 outside it), so the edge falls where the floor comes up through
// the level and the blood is solid everywhere else (0.5.7's first meshes faded out over a whole
// grid cell at the edge and looked see-through). It moves like the floor blood: drops falling in send out rings, the body's movements
// slosh it (the surface leans and swings back), and slow ripples run over it all the time. While
// the camera has a depth texture it also knows how deep the blood is over the flesh under each
// pixel: thin and lighter where it meets the flesh, darker where deep, and hidden where nothing is
// close under it (it would hang in the air). Lit like the floor blood: mostly a fixed colour with
// a sharp wet glint.
Shader "Hidden/CarlFlow/Blob"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "IgnoreProjector"="True" "DisableBatching"="True" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Blood vertex:vert alpha:fade noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap noshadow
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowRoom.cginc"   // AirLight

        float4 _CFColor;    // blood colour, in the shader's colour space
        float4 _CFTint;     // x = brightness, y = shine, w = opacity (CARL Blood Colors)
        float4 _CFRipple;   // x = how much pools ripple (the Ripples setting; less when thick)
        float4 _CFReflect;  // y = 1 while the camera has a depth texture
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

        // this pool (a MaterialPropertyBlock per pool)
        float4 _CFPoolC;    // xyz = middle of the wet surface (world), w = about how wide (m)
        float4 _CFPool;     // x = hidden where nothing is this far under it (m), z = seed, w = how deep it is at its deepest (m)
        float4 _CFSlosh;    // xy = the surface's slope from sloshing (rise per metre along world x, z)
        float4 _CFRip0, _CFRip1, _CFRip2, _CFRip3;   // drops fallen in: xy = world x, z; z = when; w = strength (m)

        struct Input { float3 worldPos; float4 screenPos; float wet; };

        // a ring running out from where a drop fell in; adds its slope to g
        float Ring(float2 xz, float4 rp, inout float2 g)
        {
            float age = _Time.y - rp.z;
            if (rp.w <= 0.0 || age < 0.0 || age > 2.5) return 0.0;
            float2 d = xz - rp.xy;
            float r = length(d) + 1e-5;
            float x = r - 0.12 * age;                                   // runs out at 12 cm/s
            float env = rp.w * exp(-age * 1.8) * exp(-x * x * 2500.0);  // a band of waves ~2 cm wide
            float k = 420.0;                                            // ~1.5 cm apart
            float c = cos(k * x), s = sin(k * x);
            g += env * (-k * s - 5000.0 * x * c) * d / r;
            return env * c;
        }

        // height of the surface above its level (m), and its slope
        float Height(float2 xz, out float2 g)
        {
            g = _CFSlosh.xy;
            float h = dot(xz - _CFPoolC.xz, _CFSlosh.xy);               // sloshing: the surface leans
            // slow ripples crossing it all the time (as on the floor's pools)
            float t = _Time.y, a = 0.00008 * _CFRipple.x, ph = _CFPool.z;
            float2 d1 = float2(0.8, 0.6), d2 = float2(-0.55, 0.83), d3 = float2(0.1, -0.99);
            float p1 = 190.0 * dot(xz, d1) - t * 2.3 + ph;
            float p2 = 260.0 * dot(xz, d2) - t * 2.9 + ph * 1.7;
            float p3 = 330.0 * dot(xz, d3) - t * 3.4 + ph * 2.3;
            h += a * (sin(p1) + 0.7 * sin(p2) + 0.5 * sin(p3));
            g += a * (190.0 * cos(p1) * d1 + 182.0 * cos(p2) * d2 + 165.0 * cos(p3) * d3);
            h += Ring(xz, _CFRip0, g);
            h += Ring(xz, _CFRip1, g);
            h += Ring(xz, _CFRip2, g);
            h += Ring(xz, _CFRip3, g);
            return h;
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float4 wp = mul(unity_ObjectToWorld, v.vertex);
            float2 g;
            wp.y += Height(wp.xz, g);
            v.vertex = mul(unity_WorldToObject, wp);
            o.wet = v.texcoord.x;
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
            // (0.6.4) as lit as the spot it is in: the level's light probes (no sun: this shader
            // gets no shadows, so the sun would light pools in dark rooms)
            half air = AirLight(gi.indirect.diffuse, half3(0, 0, 0));
            c.rgb *= air;
            // stand-in light from an angle (not straight above), so a pool seen from above gets a
            // small glint rather than lighting up all over
            if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half nv = saturate(dot(n, viewDir));
            half F = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.5, 0.22) * s.Gloss * air;   // (more made it look pale, like milky water)
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * pow(nh, 260.0) * 0.75 * s.Gloss;           // small, sharp wet glints that move with the ripples
            c.a = s.Alpha;
            return c;
        }

        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(0.93, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
            gi.indirect.diffuse = ProbeFix(gi.indirect.diffuse);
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
            float2 g;
            Height(IN.worldPos.xz, g);
            float2 wp = IN.worldPos.xz * 60.0;                          // a fine, slow shimmer on top
            g += (float2(VNoise(wp + _Time.y * 0.7), VNoise(wp + 17.3 - _Time.y * 0.6)) - 0.5) * 0.06 * saturate(_CFRipple.x);
            // tangent space of the mesh: x = world x, y = -world z, z = up
            o.Normal = normalize(float3(-g.x, g.y, 1.0));

            // where the hollow's floor is under the level: solid blood, with a sharp edge where the
            // floor comes up through it
            float a = saturate(IN.wet / 0.0012);
            float deep = clamp(IN.wet, 0.0, max(_CFPool.w, 0.001));    // how deep it is here (by the hollow's floor)
            if (_CFReflect.y > 0.5)
            {
                // the flesh seen through the surface, and how far under it that is
                float2 uv = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float sceneZ = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                float3 under = _WorldSpaceCameraPos + (IN.worldPos - _WorldSpaceCameraPos) * (sceneZ / max(IN.screenPos.w, 1e-5));
                float drop = IN.worldPos.y - under.y;
                if (drop > -0.004)                                      // (further above it: the depth texture lacks that flesh; ignore it)
                {
                    a *= saturate(drop / 0.001);                        // ends where it meets the flesh
                    deep = clamp(drop, 0.0, max(_CFPool.w, 0.001));
                }
                a *= 1.0 - smoothstep(_CFPool.x * 0.7, _CFPool.x, drop);   // nothing close under it: no pool there
            }
            // a thin layer over the flesh is a little lighter, deep blood dark
            o.Albedo = _CFColor.rgb * _CFTint.x * lerp(0.95, 0.62, saturate(deep / 0.006));
            o.Specular = 0.6;
            o.Gloss = _CFTint.y;
            o.Alpha = a * saturate(_CFTint.w);
        }
        ENDCG
    }
    FallBack Off
}
