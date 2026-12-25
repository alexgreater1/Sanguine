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
        #pragma skip_variants INSTANCING_ON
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
            bool film = s.Specular > 0.85;                       // (97: a bubble's film: not shaded as a solid bead)
            half shape = film ? lerp(0.85, 1.0, wrap) : lerp(0.3, 1.0, wrap * wrap) * lerp(0.55, 1.0, facing);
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
            c.rgb += gi.indirect.specular * (film ? min(F * 1.3 + 0.05, 0.65) : min(F * 0.7, 0.35)) * s.Gloss * air;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * pow(nh, 120.0) * 0.5 * s.Gloss;          // a bead's small, round glint
            #if !defined(UNITY_PASS_FORWARDADD)
            if (film) c.rgb += Lc * pow(nh, 600.0) * 1.2 * s.Gloss;      // (a bubble's: sharp, like a window in it)
            #endif
            c.a = s.Alpha;
            return c;
        }

        // (0.6.4 perf) the probes' light without Unity's full path (two reflection probes blended
        // with box projection, per pixel of every drop): SH ambient + one plain reflection lookup
        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            gi.light = data.light;
            // (96: a sucking chest wound's bubbles draw past 2500, where Unity gives no sun shadow: _CFSunVis, set
            // on their own copy of this material. 1 for the flying drops: theirs is never set)
            gi.light.color *= SunShadow();
            gi.indirect.diffuse = ProbeFix(ShadeSHPerPixel(s.Normal, data.ambient, data.worldPos));
            half3 R = reflect(-data.worldViewDir, s.Normal);
            gi.indirect.specular = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, R, 1), unity_SpecCube0_HDR);
        }

        float4 Hash42(float2 p)
        {
            float4 q = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
            q += dot(q, q.wzxy + 33.33);
            return frac((q.xxyz + q.yzzw) * q.zywx);
        }

        // blood in motion as one body (BlobSkin.cs): a real surface with its own normals
        void Body(Input IN, inout SurfaceOutput o)
        {
            float ox = (IN.ox - 7.05) / 0.9 * 3.0 - 2.0;
            float3 n = normalize(IN.axN), eye = normalize(_WorldSpaceCameraPos - IN.worldPos);
            // a little redder at its rim, where light gets through
            float rim = pow(1.0 - saturate(dot(n, eye)), 3.0);
            o.Normal = float3(0, 0, 1);
            o.Albedo = Oxygenated(_CFColor.rgb, ox, _CFOx) * _CFTint.x * (1.0 + 0.5 * rim);
            o.Specular = 0.6;
            o.Gloss = _CFTint.y * 1.4;
            o.Alpha = 1;
        }

        float Hash21(float2 p)
        {
            float3 q = frac(p.xyx * 0.1031);
            q += dot(q, q.yzx + 33.33);
            return frac((q.x + q.y) * q.z);
        }
        float VNoise(float2 x)
        {
            float2 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
        }

        // (84) a string of flesh between two parts coming off, or left hanging (FlowCore.Strands.cs): one band along it,
        // uv = (along it in m, -1..1 across), rounded across. uv2.x 9..10 sinew (what is past 9: how far it is pulled out:
        // the blood on it thins and it goes pale), 10..11 meat (past 10: how bloody); uv2.y as for drops (far: in part)
        void Sinew(Input IN, inout SurfaceOutput o)
        {
            float kind = floor(IN.ox), k = IN.ox - kind;
            bool meat = kind > 9.5;
            if (IN.thin > 0.001)
            {
                float2 px = IN.screenPos.xy / max(IN.screenPos.w, 1e-5) * _ScreenParams.xy;
                float ign = frac(52.9829189 * frac(dot(floor(px), float2(0.06711056, 0.00583715))));
                clip(ign - IN.thin);
            }
            float c = clamp(IN.corner.y, -1.0, 1.0), u = IN.corner.x, r2 = c * c;
            // its fibres run along it: streaks across, long along (from afar their mean)
            float pxU = max(fwidth(u), 1e-6);
            float seeF = saturate(1.6 - pxU * (meat ? 70.0 : 110.0));
            float f1 = VNoise(float2(u * (meat ? 55.0 : 90.0), c * (meat ? 3.4 : 2.6) + kind * 3.1));
            float f2 = VNoise(float2(u * 240.0, c * 6.5 + 17.0));
            float fib = lerp(0.5, 0.65 * f1 + 0.35 * f2, seeF);
            float3 nT = normalize(float3(0, c * 0.92 + (fib - 0.5) * 0.45 * seeF, sqrt(saturate(1.0 - r2)) + 0.08));
            // blood on it in patches along it
            float patch = VNoise(float2(u * 13.0, kind * 5.0 + 3.0));
            float3 blood = Oxygenated(_CFColor.rgb, -0.45, _CFOx) * _CFTint.x;
            float3 col;
            if (!meat)
            {
                // sinew, membrane: pinkish white where it is pulled thin, pink where it isn't, wet with blood
                float3 pale = float3(0.70, 0.48, 0.44) * (0.84 + 0.30 * fib);
                float3 pink = float3(0.50, 0.13, 0.12) * (0.84 + 0.30 * fib);
                float show = saturate(k * 0.9 - 0.2 + (fib - 0.5) * 0.6) * 0.8;
                col = lerp(pink, pale, show);
                float wet = max(saturate(smoothstep(0.30, 0.70, patch) * (1.0 - 0.45 * k) + 0.45 * (1.0 - k)), 0.35);
                col = lerp(col, blood * 1.15, wet * 0.9);
                col *= 1.0 + 0.30 * r2 * show;                                  // (light through its thin edges)
            }
            else
            {
                // meat: dark between its strands, some of them pale, now and then a fleck of fat; bloody
                float3 musc = lerp(float3(0.28, 0.025, 0.025), float3(0.60, 0.11, 0.09), smoothstep(0.30, 0.75, fib));
                float fat = smoothstep(0.78, 0.86, VNoise(float2(u * 28.0, c * 1.5 + 40.0)));
                musc = lerp(musc, float3(0.74, 0.55, 0.40), fat * 0.75);
                col = lerp(musc, blood, saturate(k * 0.8 + smoothstep(0.40, 0.80, patch) * 0.55) * 0.75);
            }
            // another colour of blood, another colour of flesh (as on the organs)
            float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);
            float l0 = dot(col, float3(0.3, 0.59, 0.11));
            col = lerp(blood * (0.45 + l0 * 1.6), col, red);
            o.Normal = nT;
            o.Albedo = col;
            o.Specular = 0.6;
            o.Gloss = _CFTint.y * (meat ? 0.85 : 1.05) * (0.75 + 0.5 * fib);
            o.Alpha = 1;
        }

        // uv2.x past the water's 2: 3..4 = a puff of mist (uv2.y = how thick, the rest its seed), 5..6 = a
        // bubble of blood at the lips (FlowCore.Spray.cs, FlowCore.Choke.cs), 7..8 = blood moving in one body (its oxygen),
        // 9..11 strings of flesh (Sinew)
        void surf(Input IN, inout SurfaceOutput o)
        {
            bool mist = IN.ox > 2.5 && IN.ox < 4.5, bubble = IN.ox > 4.5 && IN.ox < 6.5;
            [branch] if (IN.ox > 8.5) { Sinew(IN, o); return; }
            [branch] if (IN.ox > 6.5) { Body(IN, o); return; }
            [branch] if (mist)
            {
                // specks 0.8-3 mm across scattered over the quad (each keeps its size as the puff spreads);
                // too small to see from here: fewer, a pixel wide
                float wide = max(IN.halfSz.x, 1e-4), seed = frac(IN.ox);
                float2 c = IN.corner / wide;
                float px1 = max(length(ddx(IN.corner)), length(ddy(IN.corner))) / wide;
                float N = 40.0 / exp2(ceil(log2(max(1.0, px1 * 40.0 * 1.1))));                // (from afar: coarser, never finer than a pixel)
                float2 q = float2(c.x * 0.82 - c.y * 0.57, c.x * 0.57 + c.y * 0.82) * N + 50.0;
                float2 id = floor(q), f = frac(q);
                float4 h = Hash42(id + floor(seed * 911.0));
                float px = px1 * N;                                  // cells a pixel
                float rad = min((0.0004 + 0.0012 * h.w * h.w * h.w) * N / wide, 0.42);
                float show = clamp(max(rad, px * 0.7), 0.0, 0.48);
                float share = saturate(rad / show);
                float2 off = f - (0.5 + (h.yz - 0.5) * (1.0 - 2.0 * show));
                float rr = dot(off, off) / (show * show);
                float keep = min(1.0 - rr, IN.thin * 4.0 * saturate(1.0 - dot(c, c)) * sqrt(share) - h.x);
                clip(keep);
                // (the fine ones let light through: redder than a drop, which is nearly black)
                float fine = saturate(1.0 - share);
                o.Normal = normalize(float3(0.8 * off / show * (1.0 - fine), 0.6));
                o.Albedo = saturate(_CFColor.rgb * _CFTint.x * lerp(1.3, 3.0, fine));
                o.Specular = 0.6;
                o.Gloss = _CFTint.y * 0.6;
                o.Alpha = 1;
                return;
            }
            // far drops drawn in part: the cheap screen-door test first (0.6.4: it ran after the ray-trace)
            if (IN.thin > 0.001 && !bubble)
            {
                float2 px = IN.screenPos.xy / max(IN.screenPos.w, 1e-5) * _ScreenParams.xy;
                float ign = frac(52.9829189 * frac(dot(floor(px), float2(0.06711056, 0.00583715))));
                clip(ign - IN.thin);
                [branch] if (ign < IN.thin) return;
            }
            float3 nT;
            float rim = 0;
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
                [branch] if (disc < 0) return;
                float3 h3 = o3 + d3 * ((-qb - sqrt(disc)) / qa);
                float3 nW = normalize(a * (h3.x / hs.x) + bb * (h3.y / hs.y) + n * (h3.z / hs.y));
                rim = 1.0 - saturate(-dot(nW, rd));
                nT = float3(dot(nW, a), dot(nW, bb), dot(nW, n));  // tangent space (tangent a, bitangent n x a)
            }
            else
            {
                float2 c = float2(0, IN.corner.y);                  // stream piece: v = +-1 across, a tube
                float r2 = dot(c, c);
                clip(1.0 - r2);
                nT = normalize(float3(c * 0.95, sqrt(saturate(1.0 - r2)) + 0.05));
            }
            // tangent space: x along the drop's motion, y across it, z towards the camera
            o.Normal = nT;
            bool water = IN.ox > 1.5 && !bubble;                                // the rinse's spray (FlowCore.Rinse.cs): none of the blood's settings
            o.Albedo = water ? (IN.ox > 2.4 ? float3(0.42, 0.86, 0.10) : IN.ox > 2.15 ? float3(0.80, 0.62, 0.20) : float3(0.58, 0.68, 0.74)) : Oxygenated(_CFColor.rgb, bubble ? 0.0 : IN.ox, _CFOx) * _CFTint.x;   // (133: 2.25 = fuel, amber)
            o.Specular = 0.6;
            o.Gloss = water ? 1.0 : _CFTint.y;
            if (bubble)
            {
                // (97: owner, "the bubbles don't look very good, they aren't realistic enough": they were shaded as solid beads, dark in the
                // middle, a broad pink band round them, darker towards the outline. A bubble is a thin film round air: through its middle
                // the blood under it, barely changed; where the film is seen edge-on, a thin pale pink ring; swirls of thicker film; and
                // a sharp window glint and the room mirrored round its edge. Specular 0.9 tells LightingBlood it is one)
                float seed = frac(IN.ox);
                float edgeF = pow(rim, 4.0);
                float swirl = VNoise(nT.xy * 2.3 + seed * 37.0) * 0.6 + VNoise(nT.yx * 5.1 + seed * 11.0) * 0.4;
                float3 under = _CFColor.rgb * lerp(0.78, 1.0, swirl) * _CFTint.x;
                float3 film = saturate(_CFColor.rgb * float3(2.1, 3.7, 3.5) + float3(0.22, 0.10, 0.11)) * _CFTint.x;
                o.Albedo = lerp(under, film, saturate(0.04 + 0.90 * edgeF + 0.12 * swirl * rim));
                o.Gloss = _CFTint.y * 1.6;
                o.Specular = 0.9;
            }
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
