// Dried stains on "ghost" patches (0.6.3): floor and wall tiles the fluid has recycled (its atlas
// holds a few hundred) keep showing the blood they held as a dried stain, so a map covered in blood
// stays covered. The ghost atlas's g = blood drawn there when it was recycled (depth + residue, mm);
// coloured like the surface shader's dried stains. Kept as a light mesh (FlowCore.Ghosts.cs).
Shader "Hidden/CarlFlow/Stain"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Geometry+19" "DisableBatching"="True" "IgnoreProjector"="True" }
        Offset -2, -2
        ZWrite Off
        Cull Off
        GrabPass { "_CFGrab" }                 // (0.6.4) shared with the pools: how lit the floor is

        CGPROGRAM
        #pragma surface surf Stain vertex:vert alpha:fade noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap noshadow nofog
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowRoom.cginc"
        #include "CarlFlowSnowDeep.cginc"

        // lit like the surface shader's stains (0.6.4): about the colour itself in a normally lit room,
        // a little darker in dim ones. Plain Lambert left them to the ambient light alone (the game's
        // rooms have little direct light), so a map's old stains went pitch black.
        half4 LightingStain(SurfaceOutput s, half3 viewDir, UnityGI gi)
        {
            half4 c;
            c.rgb = s.Albedo * 0.3 * gi.light.color * saturate(dot(s.Normal, gi.light.dir));
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            c.rgb += s.Albedo * (0.75 + 0.25 * amb);
            c.rgb *= gRoomL;
            #endif
            c.a = s.Alpha;
            return c;
        }

        inline void LightingStain_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            gi = UnityGlobalIllumination(data, 1.0, s.Normal);
        }

        sampler2D _CFGhostTrace;   // ghost atlas: r = luminol trace (mm), g = stain (mm)
        float4 _CFColor;           // rgb = fresh blood colour
        float4 _CFTint;            // x = brightness, z = variation, w = opacity (CARL Blood Colors)
        float4 _CFLook;            // z = stain depth that reads fully dark (m)

        struct Input { float2 tuv; float2 flag; float3 worldPos; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.tuv = v.texcoord.xy;
            o.flag = v.texcoord1.xy;
            // (181) on snow: down with it, as the live blood
            if (_CFSnowDeepK > 0.5)
            {
                float3 w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                float2 td = SnowTopDeep(w.xz);
                if (abs(w.y - td.x) < 0.10 && td.y > 0.004) { w.y -= SnowDown(w.xz, td.y) - 0.004; v.vertex.xyz = mul(unity_WorldToObject, float4(w, 1.0)).xyz; }
            }
        }

        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // same as the surface shader's: a full brown shift for red blood only
        float3 Browned(float3 col, float3 f)
        {
            float redLead = saturate(1.25 * max(col.r - max(col.g, col.b), 0.0) / max(col.r, 1e-4));
            return col * lerp(f.rrr, f, redLead);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            // (0.6.4 perf: the derivatives here, the light's 15 screen reads below only where there is a stain:
            // they ran for every pixel of every old patch, bare floor too)
            float3 du = ddx(IN.worldPos), dv = ddy(IN.worldPos);
            clip(min(IN.flag.x, IN.flag.y) - 0.99); // a gap or a step under this triangle; or its stain was cleared
            // (merged patches: the vertex carries its place in the ghost atlas, the mesh stops half a texel
            // short of the patch's edge there)
            float mm = tex2Dlod(_CFGhostTrace, float4(IN.tuv, 0, 0)).g;
            clip(mm - 0.005);
            [branch] if (mm < 0.005) return;
            // the plane's position for noise (floors: xz; walls: any two axes do)
            float2 wp = IN.worldPos.xz + IN.worldPos.y * float2(0.71, 0.37);
            float edge = 0.016 * lerp(0.6, 1.4, Noise(wp * 55.0 + 5.3));     // ~ the surface shader's stain outline
            clip(mm - edge);
            [branch] if (mm < edge) return;
            gRoomL = RoomLightD(IN.worldPos, du, dv);
            float var = _CFTint.z;
            float sk = saturate(mm * 0.001 / max(_CFLook.z, 1e-6));
            float3 base = _CFColor.rgb;
            float3 dried = lerp(base * 0.85, Browned(base, float3(0.4, 0.7, 0.5)), sk);
            float tone = lerp(1.0, lerp(0.93, 1.05, Noise(wp * 5.0 + 3.7)), var);
            o.Albedo = dried * tone * _CFTint.x;
            o.Alpha = saturate(_CFTint.w) * 0.92 * saturate((mm - edge) / edge * 3.0 + 0.4);
        }
        ENDCG
    }
    FallBack Off
}
