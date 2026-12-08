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
        #include "CarlFlowRoom.cginc"   // AirLight (no GrabPass here: drops draw before it is taken)

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine
        float _CFOx;       // how strongly arterial / venous blood differ (0 = off)

        // uv2.x (0.5.9): the drop's oxygen, -1 venous .. +1 arterial (the same look as the pools)
        // uv2.y (0.6.4): share of the quad's pixels left out (screen-door), for drops far away that
        // are drawn a pixel wide although they are smaller than that
        struct Input { float2 corner; float ox; float thin; float4 screenPos; float3 worldPos; float3 centre; float3 axA; float3 axN; float2 halfSz; };

        // (0.6.4) a drop's uv = its corner (+-1) times its half length / half width (m), and its
        // quad is DROP_MARGIN bigger than that, so the shader knows the bead's real centre and size
        // and ray-traces it from each eye (VR: its own outline, shading and highlight per eye, a
        // solid bead instead of a painted card). Stream pieces keep u = 0 (a tube across, as before).
        #define DROP_MARGIN 1.15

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
            o.thin = v.texcoord1.y;
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 a = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
            float3 n = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
            o.axA = a;
            o.axN = n;
            o.halfSz = abs(v.texcoord.xy);
            o.centre = wp - (a * v.texcoord.x + cross(n, a) * v.texcoord.y) * DROP_MARGIN;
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
            // (0.6.4) shaded by the bead's own normal (it was one flat colour, brighter than the
            // blood around it): lit towards the light (the sun, else from above), darker on the
            // far side, and darker towards its outline, where the eye looks through more blood
            bool sun = dot(Lc, half3(0.3, 0.59, 0.11)) >= 0.01;
            half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
            half wrap = saturate(dot(n, keyL) * 0.5 + 0.5);
            half facing = saturate(dot(n, viewDir));
            half shape = lerp(0.3, 1.0, wrap * wrap) * lerp(0.55, 1.0, facing);
            c.rgb += s.Albedo * (0.75 + 0.25 * amb) * shape * 0.85;
            // (0.6.4) as lit as the spot it flies through: light probes + the sun past its shadow
            half air = AirLight(gi.indirect.diffuse, Lc);
            c.rgb *= air;
            if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half nv = saturate(dot(n, viewDir));
            half F = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.7, 0.35) * s.Gloss * air;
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
            float3 nT;
            if (IN.halfSz.x > 1e-7)
            {
                // a drop: the eye's ray against an ellipsoid (half length along its motion, half
                // width across and in depth), outline and normal from where it hits
                float3 a = normalize(IN.axA), n = normalize(IN.axN), bb = cross(n, a);
                float3 rd = normalize(IN.worldPos - _WorldSpaceCameraPos);
                float3 oc = _WorldSpaceCameraPos - IN.centre;
                float2 hs = max(IN.halfSz, 1e-6);
                float3 o3 = float3(dot(oc, a) / hs.x, dot(oc, bb) / hs.y, dot(oc, n) / hs.y);
                float3 d3 = float3(dot(rd, a) / hs.x, dot(rd, bb) / hs.y, dot(rd, n) / hs.y);
                float qa = dot(d3, d3), qb = dot(o3, d3), qc = dot(o3, o3) - 1.0;
                float disc = qb * qb - qa * qc;
                clip(disc);                                        // the ray misses the bead
                float3 h3 = o3 + d3 * ((-qb - sqrt(disc)) / qa);
                float3 nW = normalize(a * (h3.x / hs.x) + bb * (h3.y / hs.y) + n * (h3.z / hs.y));
                nT = float3(dot(nW, a), dot(nW, bb), dot(nW, n));  // tangent space (tangent a, bitangent n x a)
            }
            else
            {
                float2 c = float2(0, IN.corner.y);                  // stream piece: v = +-1 across, a tube
                float r2 = dot(c, c);
                clip(1.0 - r2);
                nT = normalize(float3(c * 0.95, sqrt(saturate(1.0 - r2)) + 0.05));
            }
            if (IN.thin > 0.001)
            {
                float2 px = IN.screenPos.xy / max(IN.screenPos.w, 1e-5) * _ScreenParams.xy;
                float ign = frac(52.9829189 * frac(dot(floor(px), float2(0.06711056, 0.00583715))));
                clip(ign - IN.thin);
            }
            // tangent space: x along the drop's motion, y across it, z towards the camera
            o.Normal = nT;
            o.Albedo = Oxygenated(_CFColor.rgb, IN.ox, _CFOx) * _CFTint.x;
            o.Specular = 0.6;
            o.Gloss = _CFTint.y;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
