// CarlFlow: the empty skull behind a cut through a head whose brain is out (FlowCore.Organs.Hollows.cs).
// The game paints the brain onto its cut faces and has no way to leave it out, so a real hole is made there:
// the hole's own triangles (uv.y = 0, lying on the game's face) first mark where that face can be seen, then set
// the depth there back to the far end, and the skull's inside (uv.y = 1) and the torn lip round the hole
// (uv.y = 2), and what is left of the brain in there (uv.y = 3), an ordinary mesh lying behind and round it, are
// drawn into it. What comes after (the brain's
// halves, flesh, blood) goes in and out of it like anywhere else.
Shader "Hidden/CarlFlow/Hollow"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+12" "DisableBatching"="True" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #define HOL_PULL 0.004     // towards the eye (m): the game's face isn't perfectly where its mesh says
        float4 Pulled(float4 vertex, float by)
        {
            float3 wp = mul(unity_ObjectToWorld, vertex).xyz, to = _WorldSpaceCameraPos - wp;
            wp += to * min(by / max(length(to), 1e-4), 0.25);
            return float4(wp, 1.0);
        }
        struct HoleIn { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct HoleV { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
        HoleV HoleVert(HoleIn v)
        {
            HoleV o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(HoleV, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.pos = v.uv.y > 0.5 ? float4(0, 0, 0, 1) : mul(UNITY_MATRIX_VP, Pulled(v.vertex, HOL_PULL));
            return o;
        }
        HoleV FarVert(HoleIn v)
        {
            HoleV o = HoleVert(v);
            #if defined(UNITY_REVERSED_Z)
            o.pos.z = o.pos.w * 1e-7;
            #else
            o.pos.z = o.pos.w * 0.9999999;
            #endif
            return o;
        }
        fixed4 HoleFrag(HoleV i) : SV_Target { return 0; }
        ENDCG

        // (86) a mark 128 it didn't set itself taken away first: set by something else in front of it (a weapon's shader?), the
        // depth reset went over that and the skull's inside was seen through the gun (owner)
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 0 WriteMask 128 Comp Always Pass Zero }
            CGPROGRAM
            #pragma vertex HoleVert
            #pragma fragment HoleFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            Cull Off
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex HoleVert
            #pragma fragment HoleFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite On
            ZTest Always
            Cull Off
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Equal Pass Zero Fail Keep }
            CGPROGRAM
            #pragma vertex FarVert
            #pragma fragment HoleFrag
            #pragma multi_compile_instancing
            ENDCG
        }

        Cull Off
        CGPROGRAM
        #pragma surface surf Flesh vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap noshadow
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #define CARLFLOW_STILL      // (176: the lamps' light worked out by the mod, _LampRgb / _LampDir)
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine
        float4 _HolS;      // x = seed

        struct Input { float3 worldPos; float3 wn; float3 cm; float2 what; };
        struct FleshOut { half3 Albedo; half3 Normal; half3 Emission; half Specular; half Gloss; half Alpha; half3 Bump; half Sky; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.what = v.texcoord.xy;
            o.cm = v.vertex.xyz * 100.0 + _HolS.x * float3(17.0, 11.0, 5.0);
            o.wn = UnityObjectToWorldNormal(v.normal);
            // (187) the hole itself drawn once more as dark meat far behind the skull's inside: where nothing of that inside lay behind it (a head caved in or
            // broken past the cut) one looked right through his head at the ground (owner's capture 20261224-223319)
            if (v.texcoord.y < 0.5)
            {
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz, eye = wp - _WorldSpaceCameraPos;
                float d = max(length(eye), 1e-3);
                wp += eye * (0.35 / d);
                v.vertex = mul(unity_WorldToObject, float4(wp, 1.0));
                o.wn = -eye / d;
            }
            else if (v.texcoord.y > 1.5 && v.texcoord.y < 2.5) v.vertex = mul(unity_WorldToObject, Pulled(v.vertex, HOL_PULL));
        }

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }
        float Noise(float3 x)
        {
            float3 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                             lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                             lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float Cloud(float3 p)
        {
            float3 q = float3(dot(p, float3(0.80, 0.36, -0.48)), dot(p, float3(-0.60, 0.48, -0.64)), dot(p, float3(0.0, 0.80, 0.60)));
            return 0.5 * Noise(p + 0.35 * q.zxy) + 0.32 * Noise(q * 2.03 + 7.1) + 0.18 * Noise(p.zxy * 4.1 + q.yzx);
        }

        half4 LightingFlesh(FleshOut s, half3 viewDir, UnityGI gi)
        {
            half3 n = normalize(s.Normal - s.Bump);
            half3 L = gi.light.dir, Lc = gi.light.color;
            half4 c = half4(s.Albedo * 0.3 * Lc * saturate(dot(n, L)) * s.Sky, 1);
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            bool sun = dot(_LightColor0.rgb, half3(0.3, 0.59, 0.11)) >= 0.01;
            half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
            half wrap = saturate(dot(n, keyL) * 0.5 + 0.5);
            half air = GoreAir(gi.indirect.diffuse, Lc);
            c.rgb += s.Albedo * (0.75 + 0.25 * amb) * lerp(half3(0.62, 0.48, 0.47), half3(1.0, 1.0, 1.0), wrap);
            c.rgb *= air * s.Sky;
            half wet = s.Gloss * s.Sky;
            if (!sun)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half nv = saturate(dot(n, viewDir));
            half F = 0.035 + 0.965 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.6, 0.25) * wet * air;
            c.rgb += LampsOnStill(s.Albedo, n, viewDir, s.Sky, wet, 160.0) / (1.0 + 0.30 * dot(_LampRgb.rgb, half3(0.3, 0.59, 0.11)));
            #else
            half wet = s.Gloss * s.Sky;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * (pow(nh, 160.0) * 0.6 + pow(nh, 26.0) * 0.06) * wet;
            return c;
        }
        inline void LightingFlesh_GI(FleshOut s, UnityGIInput data, inout UnityGI gi)
        {
            gi.light = data.light;
            gi.light.color *= data.atten;
            gi.indirect.diffuse = ProbeFix(ShadeSHPerPixel(s.Normal, data.ambient, data.worldPos));
            half3 R = reflect(-data.worldViewDir, normalize(s.Normal - s.Bump));
            gi.indirect.specular = min(DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, R, 2), unity_SpecCube0_HDR), 2.0);
        }

        void surf(Input IN, inout FleshOut o)
        {
            float left = IN.what.y > 2.5 ? 1.0 : 0.0, lip = left > 0.5 ? 0.0 : saturate(IN.what.y - 1.0), deep = IN.what.x;
            // (never its outer side: where the game dents his skin in to behind this, it stood there as a dark dome)
            float3 face = cross(ddy(IN.worldPos), ddx(IN.worldPos));
            face *= dot(face, _WorldSpaceCameraPos - IN.worldPos) < 0.0 ? -1.0 : 1.0;
            bool stop = IN.what.y < 0.5;
            clip(lip > 0.5 || stop ? 1.0 : dot(face, normalize(IN.wn)) * rsqrt(max(dot(face, face), 1e-20)) + 0.2);
            float3 hc = IN.cm;
            const float s = 0.12;
            float n0 = Cloud(hc * 0.9);
            float3 g = (float3(Cloud((hc + float3(s, 0, 0)) * 0.9), Cloud((hc + float3(0, s, 0)) * 0.9), Cloud((hc + float3(0, 0, s)) * 0.9)) - n0) / s;
            g = mul((float3x3)unity_ObjectToWorld, g);
            float3 nW = normalize(IN.wn);
            nW = normalize(nW - lerp(lerp(0.5, 0.8, lip), 0.25, left) * (g - nW * dot(g, nW)));
            // (the brain's own folds, finer than its mesh)
            float fold = 0.0;
            if (left > 0.5)
            {
                const float e = 0.05;
                float3 fc = hc * 1.25 + 3.0;
                float f0 = abs(Noise(fc) - 0.5);
                float3 fg = (float3(abs(Noise(fc + float3(e, 0, 0)) - 0.5), abs(Noise(fc + float3(0, e, 0)) - 0.5), abs(Noise(fc + float3(0, 0, e)) - 0.5)) - f0) / e;
                fold = smoothstep(0.13, 0.0, f0);
                fg = mul((float3x3)unity_ObjectToWorld, fg) * smoothstep(0.20, 0.04, f0);
                nW = normalize(nW - 0.55 * (fg - nW * dot(fg, nW)));
            }
            o.Bump = IN.wn - nW;                                 // (the lighting takes it off again: a world normal of our own)

            float3 blood = _CFColor.rgb * _CFTint.x;
            float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);
            // the skull's lining: a pale, pinkish skin over bone, wet with blood, the more the lower
            float broad = Cloud(hc * 0.35 + 4.0);
            float3 lining = lerp(float3(0.60, 0.40, 0.35), float3(0.42, 0.15, 0.13), smoothstep(0.35, 0.65, broad));
            lining = lerp(lining, float3(0.30, 0.03, 0.04), smoothstep(0.045, 0.0, abs(Noise(hc * 0.7 + 9.0) - 0.5)) * 0.7);
            lining = lerp(blood * (0.45 + 1.6 * dot(lining, float3(0.3, 0.59, 0.11))), lining, red);
            float wetOn = saturate(smoothstep(0.46, 0.66, 0.6 * n0 + 0.4 * broad + 0.25 * nW.y) + smoothstep(0.55, 0.95, nW.y) * (1.0 - lip));
            float3 col = lerp(lining, blood * lerp(1.1, 0.75, smoothstep(0.5, 1.0, wetOn)), wetOn * 0.92);
            // the lip: torn lining and clots along the bone, and blood just under it
            float3 torn = lerp(blood * 0.85, lining * 0.8, smoothstep(0.5, 0.7, Cloud(hc * 2.3 + 2.0)) * 0.6);
            col = lerp(lerp(col, blood * 0.85, smoothstep(0.012, 0.0, deep) * 0.6), torn, lip);
            if (left > 0.5)
            {
                // grey matter, the paler white matter where it is torn, blood in its folds and over much of it
                float tear = smoothstep(0.50, 0.62, Cloud(hc * 0.55 + 21.0));
                float3 grey = lerp(float3(0.66, 0.44, 0.41), float3(0.78, 0.58, 0.53), smoothstep(0.35, 0.7, Cloud(hc * 1.6 + 13.0)));
                float3 white = lerp(float3(0.80, 0.68, 0.58), float3(0.70, 0.44, 0.40), smoothstep(0.45, 0.62, Cloud(hc * float3(2.4, 3.6, 2.4) + 8.0)));
                float3 brain = lerp(grey, white, tear * 0.8);
                brain = lerp(brain, float3(0.34, 0.06, 0.07), fold * (0.8 - 0.55 * tear));
                brain = lerp(brain, float3(0.42, 0.05, 0.06), smoothstep(0.06, 0.0, abs(Noise(hc * 0.9 + 31.0) - 0.5)) * 0.5);      // (vessels)
                brain = lerp(blood * (0.45 + 1.6 * dot(brain, float3(0.3, 0.59, 0.11))), brain, red);
                float soak = smoothstep(0.47, 0.63, 0.55 * broad + 0.45 * n0 + 0.10 * saturate(deep * 12.0));
                wetOn = max(soak, fold * 0.5);
                col = lerp(lerp(brain, brain * lerp(1.0, blood / max(blood.r, 0.02), 0.45), 0.6), blood * lerp(1.15, 0.8, n0), soak * 0.85);
            }
            if (stop) { col = blood * lerp(0.30, 0.55, n0); wetOn = 0.4; }
            o.Albedo = saturate(col);
            o.Emission = 0;
            o.Specular = 0.5;
            o.Gloss = _CFTint.y * lerp(0.5, 1.1, max(max(wetOn, lip * 0.7), left * 0.6));
            o.Alpha = 1;
            o.Sky = lerp(1.0, 0.5, smoothstep(0.0, 0.085, deep));
        }
        ENDCG
    }
    FallBack Off
}
