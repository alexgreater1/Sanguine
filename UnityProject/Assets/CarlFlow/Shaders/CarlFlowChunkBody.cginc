// CarlFlow: what CarlFlowChunk.shader and CarlFlowChunkStill.shader share (158: the second one without a pass for every lamp).
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine
        float4 _CFChunkT;  // x = now (s), y = seconds to dry
        float4 _Chunk;     // x = kind (0 flesh, 1 brain, 2 bone, 3 a tooth, 5 a vertebra of his spine pulled out, 6 a shard of him frozen through and smashed), y = seed, z = born (s), w = size (m)
        float4 _ChunkN;    // what it lies on: normal (0 = nothing), how far that is from its middle (m)

        float4 _ChunkSkin; // (172) a frozen shard: his skin's colour, w = how frozen still (1 .. 0 thawed)
        struct Input { float3 op; float3 wn; float4 mask; float3 worldPos; };
        struct FleshOut { half3 Albedo; half3 Normal; half3 Emission; half Specular; half Gloss; half Alpha; half3 Bump; half Sky; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.op = v.vertex.xyz;
            float3 wn = UnityObjectToWorldNormal(v.normal);
            float low = 1.0;
            if (dot(_ChunkN.xyz, _ChunkN.xyz) > 0.5)
            {
                // soft meat: flat against what it lies on, bulging out a little at the foot
                float3 mid = unity_ObjectToWorld._m03_m13_m23, p = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz), n = _ChunkN.xyz;
                float h = dot(p, n) - _ChunkN.w, soft = _Chunk.w * (_Chunk.x > 1.5 ? 0.02 : 0.10);
                float up = 0.5 * (h + sqrt(h * h + soft * soft));
                float3 lat = p - n * dot(p, n);
                p += n * (up - h) + lat * saturate((up - h) / _Chunk.w) * (_Chunk.x > 1.5 ? 0.0 : 0.35);
                low = up / _Chunk.w;
                v.vertex.xyz = mul(unity_WorldToObject, float4(mid + p, 1.0)).xyz;
                wn = normalize(wn + n * 0.5 * saturate(1.0 - low * 4.0) * saturate(dot(wn, n) + 1.0));
            }
            // drawn a little nearer the eye, as the blood on the floor is (CarlFlowSurface, FLOOR_PULL): without
            // it the pool covered the lower 8 mm of every piece, whatever its depth
            if (dot(_ChunkN.xyz, _ChunkN.xyz) > 0.5)
            {
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz, toEye = _WorldSpaceCameraPos - wp;
                float dist = length(toEye);
                v.vertex.xyz = mul(unity_WorldToObject, float4(wp + toEye / max(dist, 1e-4) * min(0.008, dist * 0.25), 1.0)).xyz;
            }
            o.wn = wn;
            o.mask = float4(v.texcoord.x, v.texcoord1.y, low, v.texcoord.y);      // (w: a vertebra's torn discs; 0 on the rest)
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
        // the fine relief over the mesh's own: muscle in strands (along x), fat in beads
        float Relief(float3 p, float fat)
        {
            if (_Chunk.x > 5.5) return 0.30 * Noise(p * 6.0) + 0.14 * Noise(p * 17.0);
            // (a vertebra, made in cm: pitted bone; the muscle on it in strands along him)
            if (_Chunk.x > 4.5) return lerp(0.45 * Noise(p * 5.0) + 0.22 * Noise(p * 13.0), 0.85 * Noise(p * float3(8.0, 2.4, 8.0)) + 0.25 * Noise(p * 16.0), fat);
            if (_Chunk.x > 2.5) return Noise(p * float3(3.0, 11.0, 11.0)) * 0.08;
            if (_Chunk.x > 1.5) return Noise(p * 9.0) * 0.35;
            if (_Chunk.x > 0.5) return 0.35 * Noise(p * 7.0);
            return lerp(0.75 * Noise(p * float3(1.6, 13.0, 13.0)) + 0.25 * Noise(p * float3(3.0, 24.0, 24.0)), 0.8 * Noise(p * 6.0), fat);
        }

        half4 LightingFlesh(FleshOut s, half3 viewDir, UnityGI gi)
        {
            half3 n = normalize(s.Normal - s.Bump);
            half3 L = gi.light.dir, Lc = gi.light.color;
            half4 c = half4(s.Albedo * 0.3 * Lc * saturate(dot(n, L)), 1);
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            bool sun = dot(_LightColor0.rgb, half3(0.3, 0.59, 0.11)) >= 0.01;
            half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
            half wrap = saturate(dot(n, keyL) * 0.5 + 0.5);
            half air = GoreAir(gi.indirect.diffuse, Lc);
            c.rgb += s.Albedo * (0.75 + 0.25 * amb) * lerp(half3(0.34, 0.20, 0.19), half3(1.0, 1.0, 1.0), wrap * wrap);
            c.rgb *= air * s.Sky;
            half wet = s.Gloss * s.Sky;
            if (!sun)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half F = 0.035 + 0.965 * pow(1.0 - saturate(dot(n, viewDir)), 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.8, 0.4) * wet * air;
            #ifdef CARLFLOW_STILL
            c.rgb += LampsOnStill(s.Albedo, n, viewDir, s.Sky, wet, 140.0);
            #endif
            #else
            // (141) a lamp: lit as his skin is by it, only on our maps
            half wet = s.Gloss * s.Sky;
            half ndl = dot(n, L);
            c.rgb = s.Albedo * Lc * (saturate(ndl) * 0.8 + saturate(ndl * 0.5 + 0.5) * 0.15) * s.Sky;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * (pow(nh, 140.0) * 0.6 + pow(nh, 22.0) * 0.07) * wet;
            #if !(defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT))
            c.rgb *= _CFLampK;
            #endif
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
            float3 p = IN.op + _Chunk.y * 7.31;                    // (mesh units: ~1 across its radius)
            float fat = IN.mask.x, sky = IN.mask.y, low = IN.mask.z;
            float h = Relief(p, fat);
            const float e = 0.03;
            float3 g = float3(Relief(p + float3(e, 0, 0), fat), Relief(p + float3(0, e, 0), fat), Relief(p + float3(0, 0, e), fat)) - h;
            float3 gw = mul((float3x3)unity_ObjectToWorld, g) / max(length(unity_ObjectToWorld._m00_m10_m20), 1e-5);
            float3 wn = normalize(IN.wn);
            gw -= wn * dot(gw, wn);
            o.Bump = gw / e * 0.06;

            float3 blood = _CFColor.rgb * _CFTint.x;
            // other blood colours (CARL Blood Colors): the meat takes the colour on too
            float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);
            float coat = Noise(p * 1.7 + 4.0) * 0.6 + Noise(p.zxy * 3.9) * 0.4;
            float3 meat;
            float coated;
            float frz = 0.0;
            if (_Chunk.x > 5.5)                                     // frozen: his layers from the skin (uv.x 0) to the middle (1), white with frost; uv.y: 1 his skin, 2 a face with no bone in it
            {
                frz = saturate(_ChunkSkin.w);
                float dn = fat + (Noise(p * 3.1) - 0.5) * 0.07, wob = Noise(p * 9.0);
                float3 fatc = lerp(float3(0.74, 0.57, 0.32), float3(0.86, 0.75, 0.52), wob), musc = lerp(float3(0.26, 0.030, 0.036), float3(0.50, 0.095, 0.085), wob);
                meat = lerp(fatc, musc, smoothstep(0.18, 0.21, dn));
                float bone = IN.mask.w > 1.5 ? 0.0 : smoothstep(0.70, 0.725, dn);
                meat = lerp(meat, lerp(float3(0.84, 0.79, 0.68), float3(0.46, 0.11, 0.09), smoothstep(0.86, 0.89, dn)), bone);
                float ml = dot(meat, float3(0.3, 0.59, 0.11));
                meat = lerp(lerp(blood * (0.45 + ml * 1.6), meat, smoothstep(0.05, 0.2, dn) > 0.5 ? red : 1.0), _ChunkSkin.rgb, max(IN.mask.w > 0.5 && IN.mask.w < 1.5 ? 1.0 : 0.0, 1.0 - smoothstep(0.035, 0.055, dn)));
                float rime = smoothstep(0.30, 0.72, 0.55 * Noise(p * 5.3 + 3.0) + 0.45 * Noise(p * 14.0));
                meat = lerp(meat, float3(0.78, 0.89, 1.00) * lerp(0.82, 1.08, rime), frz * lerp(0.34, 0.74, rime));
                coated = smoothstep(0.44, 0.62, coat) * 0.8 * (1.0 - frz);
            }
            else if (_Chunk.x > 4.5)                                // a vertebra: yellowish bone, its torn discs pale pink gristle, red muscle torn off with it
            {
                float gr = IN.mask.w;
                float3 bone = float3(0.80, 0.68, 0.56) * lerp(0.84, 1.04, Noise(p * 2.2));
                float3 disc = lerp(float3(0.70, 0.55, 0.52), float3(0.86, 0.79, 0.73), smoothstep(0.2, 0.8, Noise(p * 4.0)));
                float3 musc = lerp(float3(0.20, 0.018, 0.022), float3(0.46, 0.075, 0.065), smoothstep(0.25, 0.75, Noise(p * float3(8.0, 2.4, 8.0))));
                float ml = dot(musc, float3(0.3, 0.59, 0.11));
                musc = lerp(blood * (0.45 + ml * 1.6), musc, red);
                meat = lerp(lerp(bone, disc, gr), musc, fat);
                // (blood in smaller, softer streaks and down in every hollow; big hard patches drew it like a cow's hide, bench 96)
                float streak = Noise(p * 3.3 + 11.0) * 0.55 + Noise(p.yzx * 8.1) * 0.45;
                coated = saturate(smoothstep(0.42, 0.78, streak) * 0.7 + 0.45 * fat + 0.6 * smoothstep(0.75, 0.25, sky));
            }
            else if (_Chunk.x > 2.5)                                // a tooth: enamel, a duller yellow root, blood on the root
            {
                meat = lerp(float3(0.66, 0.53, 0.35), float3(0.86, 0.81, 0.69), fat) * lerp(0.93, 1.03, Noise(p * 3.0));
                coated = smoothstep(0.50, 0.66, coat + 0.20 * (1.0 - fat)) * lerp(0.95, 0.7, fat);
            }
            else if (_Chunk.x > 1.5)                                // bone: off-white, bloody in patches and at the broken edges
            {
                meat = float3(0.74, 0.66, 0.53) * lerp(0.85, 1.05, h * 2.5);
                coated = saturate(smoothstep(0.40, 0.56, coat) + 0.5 * smoothstep(0.8, 0.4, sky));
            }
            else if (_Chunk.x > 0.5)                                // brain: pinkish grey, paler where it tore, blood in the folds
            {
                meat = lerp(float3(0.36, 0.11, 0.11), float3(0.72, 0.52, 0.48), smoothstep(0.35, 0.95, sky));
                meat = lerp(meat, float3(0.80, 0.68, 0.60) * lerp(0.85, 1.05, h * 2.5), fat * 0.8);
                coated = smoothstep(0.46, 0.60, coat) * 0.9;
            }
            else                                                    // muscle: dark red strands, a little pale sinew between, some fat
            {
                meat = lerp(float3(0.16, 0.014, 0.018), float3(0.44, 0.070, 0.060), smoothstep(0.25, 0.75, h));
                float sinew = smoothstep(0.70, 0.80, Noise(p * float3(1.1, 7.0, 7.0) + 19.0));
                meat = lerp(meat, float3(0.60, 0.33, 0.28), sinew * 0.45);
                float3 yellow = lerp(float3(0.52, 0.30, 0.17), float3(0.80, 0.64, 0.43), smoothstep(0.3, 0.7, h));
                meat = lerp(meat, yellow, fat * 0.85);
                coated = smoothstep(0.42, 0.60, coat) * lerp(0.9, 0.75, fat);
            }
            float lum = dot(meat, float3(0.3, 0.59, 0.11));
            if (_Chunk.x < 1.5) meat = lerp(blood * (0.45 + lum * 1.6), meat, red);
            // blood drawn up round its foot: it grows out of the blood it lies in, no hard line between the two
            float foot = 1.0 - smoothstep(0.02, 0.42, low + 0.25 * (coat - 0.5));
            float3 stain = blood / max(max(blood.r, max(blood.g, blood.b)), 0.02);
            float3 col = lerp(meat, meat * stain, _Chunk.x > 5.5 ? 0.25 * (1.0 - frz) : _Chunk.x > 4.5 ? 0.30 : _Chunk.x > 2.5 ? 0.07 + 0.2 * (1.0 - fat) : 0.22);            // (a film of it over everything)
            col = lerp(col, blood * lerp(1.1, 0.8, smoothstep(0.5, 0.75, coat)), coated * 0.9);
            col = lerp(col, blood * 0.85, foot * (_Chunk.x > 5.5 ? 0.8 * (1.0 - frz) : _Chunk.x > 4.5 ? 0.6 : _Chunk.x > 2.5 ? 0.35 : 0.85));

            float dry = saturate((_CFChunkT.x - _Chunk.z) / max(_CFChunkT.y, 1.0));
            o.Albedo = saturate(col * lerp(1.0, 0.55, dry));
            // (o.Normal is not written: the generated code would take it as tangent space, and these meshes
            // have no tangents, so pieces were lit from the wrong side whenever they faced the camera's way)
            o.Emission = 0;
            o.Specular = 0.5;
            o.Gloss = _CFTint.y * lerp(1.0, 0.15, dry) * (_Chunk.x > 5.5 ? lerp(0.8, 0.55, frz) : _Chunk.x > 4.5 ? lerp(0.45, 1.05, max(coated, max(fat, IN.mask.w * 0.8))) : _Chunk.x > 2.5 ? lerp(0.45, 1.0, max(fat, coated)) : _Chunk.x > 1.5 ? lerp(0.35, 1.0, max(coated, foot)) : lerp(0.85, 1.1, max(coated, foot)));
            o.Alpha = 1;
            o.Sky = lerp(0.40, 1.0, smoothstep(0.1, 0.9, sky)) * lerp(0.75, 1.0, smoothstep(0.0, 0.35, low));
        }
