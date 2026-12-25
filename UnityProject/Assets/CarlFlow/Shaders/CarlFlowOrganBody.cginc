// CarlFlow: what CarlFlowOrgan.shader and CarlFlowOrganStill.shader share (158: the second one without a pass for every lamp).
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"

        float4 _CFColor;   // blood colour, in the shader's colour space
        float4 _CFTint;    // x = brightness, y = shine
        float4 _CFChunkT;  // x = now (s), y = seconds to dry
        float4 _Organ;     // x = kind (OrganKind; 9 = jelly brain), y = seed, z = born (s), w = blood on it (0..1)
        float4 _Organ2;    // x = how far its surface wobbles (m), y = beat (0..1), z = the time (s), w = how far it lies in shadow (inside him, seen through a hole)
        float4 _OrgMid;    // its middle in the whole organ's space (cm; a torn one's lies elsewhere)
        float4 _OrgM0, _OrgM1, _OrgM2, _OrgM3, _OrgM4, _OrgM5, _OrgM6, _OrgM7, _OrgM8;
        float4 _OrgPl0, _OrgPc0, _OrgPl1, _OrgPc1;     // what it lies on: plane (normal, d), middle of the touch + its reach; about the organ's middle
        float4 _OrgRing, _OrgRingN;                    // the wound it comes out of: middle, radius (0 = out); normal

        #ifdef CARLFLOW_ROPE
        struct Input { float3 op; float3 wn; float4 mask; float2 low; float3 ax; float3 worldPos; };
        #else
        struct Input { float3 op; float3 wn; float4 mask; float2 low; float3 worldPos; };
        #endif
        struct FleshOut { half3 Albedo; half3 Normal; half3 Emission; half Specular; half Gloss; half Alpha; half3 Bump; half Sky; };

        // flat against what it lies on, bulging out round the edge of the touch
        void Press(inout float3 p, float3 wn, float4 pl, float4 pc, inout float low)
        {
            if (pc.w <= 0.0) return;
            float h = dot(p, pl.xyz) - pl.w;
            float3 lat = p - pc.xyz;
            lat -= pl.xyz * dot(lat, pl.xyz);
            float l = length(lat);
            float near = 1.0 - smoothstep(pc.w, pc.w * 1.5 + 0.02, l);
            float up = 0.5 * (h + sqrt(h * h + 2.5e-5));            // never under it (eased over ~5 mm)
            float push = max(up - h, 0.0) * near;
            p += pl.xyz * push + lat / max(l, 1e-4) * min(push, 0.03) * 0.5;
            // dark towards what it lies on: its sides and underneath, not a face turned up away from it (all of a
            // thin piece is close to the floor: half a brain lying flat was black)
            low = min(low, lerp(1.0, saturate(up / 0.035), near * saturate(0.75 - 1.1 * dot(wn, pl.xyz))));
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            #ifdef CARLFLOW_ROPE
            // (175) his intestines: the skin comes ready made from GutRope.Skin; uv = angle round it (0 = its membrane), how far along him (m); uv2 = large, torn;
            // the tangent = its way along + how much light gets there
            float ca, sa; sincos(v.texcoord.x, sa, ca);
            float rr = lerp(1.25, 2.1, v.texcoord1.x);
            o.op = float3(ca * rr, v.texcoord.y * 100.0, sa * rr);
            o.wn = v.normal;
            o.ax = v.tangent.xyz;
            o.mask = float4(ca, v.texcoord1.x, v.texcoord1.y, v.tangent.w);
            o.low = float2(1.0, sa);
            #else
            float3 q = v.vertex.xyz, n = v.normal;
            if (_Organ2.y > 0.0)                                    // a heart still twitching: the chambers draw in
                q *= 1.0 - _Organ2.y * 0.10 * saturate(1.0 - q.y * 12.0);
            if (_Organ2.x > 0.0)                                    // jelly, shaken: waves run over it
            {
                float3 a1 = float3(95.0, 130.0, 60.0), a2 = float3(-120.0, 55.0, 105.0);
                float p1 = dot(q, a1) + _Organ2.z * 39.0 + _Organ.y, p2 = dot(q, a2) - _Organ2.z * 47.0;
                float3 g = (cos(p1) * a1 + cos(p2) * a2) * (0.5 * _Organ2.x);
                q += n * (_Organ2.x * 0.5 * (sin(p1) + sin(p2)));
                n = normalize(n - (g - n * dot(g, n)));
            }
            float3 p = _OrgM0.xyz * q.x + _OrgM1.xyz * q.y + _OrgM2.xyz * q.z + _OrgM3.xyz * (q.x * q.x) + _OrgM4.xyz * (q.y * q.y) + _OrgM5.xyz * (q.z * q.z)
                     + _OrgM6.xyz * (q.x * q.y) + _OrgM7.xyz * (q.y * q.z) + _OrgM8.xyz * (q.z * q.x);
            float3 jx = _OrgM0.xyz + 2.0 * q.x * _OrgM3.xyz + q.y * _OrgM6.xyz + q.z * _OrgM8.xyz;
            float3 jy = _OrgM1.xyz + 2.0 * q.y * _OrgM4.xyz + q.x * _OrgM6.xyz + q.z * _OrgM7.xyz;
            float3 jz = _OrgM2.xyz + 2.0 * q.z * _OrgM5.xyz + q.y * _OrgM7.xyz + q.x * _OrgM8.xyz;
            float3 wn = cross(jy, jz) * n.x + cross(jz, jx) * n.y + cross(jx, jy) * n.z;
            wn *= rsqrt(max(dot(wn, wn), 1e-16));
            if (_OrgRing.w > 0.0)                                   // squeezed where it passes the wound
            {
                float3 r = p - _OrgRing.xyz;
                float h = dot(r, _OrgRingN.xyz);
                float3 lat = r - _OrgRingN.xyz * h;
                float l = length(lat), room = _OrgRing.w * (1.0 + h * h * 900.0);       // twice as wide 3.3 cm off it
                if (h < 0.0 && _OrgRingN.w > _OrgRing.w)                                // inside: within him (SoftBody.Room)
                {
                    float d = sqrt(_OrgRingN.w * _OrgRingN.w - _OrgRing.w * _OrgRing.w) + h;
                    room = sqrt(max(_OrgRingN.w * _OrgRingN.w - d * d, _OrgRing.w * _OrgRing.w * 0.2));
                }
                float k = l / max(room, 1e-4);
                if (k > 0.7)
                {
                    float to = 0.7 + 0.3 * (1.0 - exp(-(k - 0.7) / 0.3));               // eases up to the rim, never past it
                    p -= lat * (1.0 - to / k);
                    wn = normalize(wn + _OrgRingN.xyz * clamp(h * 25.0, -0.8, 0.8) * saturate(k - 0.7));
                }
            }
            float low = 1.0;
            Press(p, wn, _OrgPl0, _OrgPc0, low);
            Press(p, wn, _OrgPl1, _OrgPc1, low);
            v.vertex.xyz = p;                                       // (the object is only ever moved, not turned or scaled)
            v.normal = wn;
            o.op = v.vertex.w > 0.0 ? q * 100.0 + _OrgMid.xyz : 0.0;      // cm
            o.wn = wn;
            o.mask = float4(v.texcoord.xy, v.texcoord1.xy);
            o.low = float2(low, 0.0);
            #endif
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
        // patches with ragged natural edges (each octave turned, or the lattice shows as squares)
        float Cloud(float3 p)
        {
            float3 q = float3(dot(p, float3(0.80, 0.36, -0.48)), dot(p, float3(-0.60, 0.48, -0.64)), dot(p, float3(0.0, 0.80, 0.60)));
            return 0.5 * Noise(p + 0.35 * q.zxy) + 0.32 * Noise(q * 2.03 + 7.1) + 0.18 * Noise(p.zxy * 4.1 + q.yzx);
        }
        // thin winding lines where the noise crosses its middle: vessels (0 off them, 1 on them). Divided by
        // how fast the noise changes there, so they keep their width (else they swell into blots)
        float Veins(float3 p, float wide)
        {
            float3 w = p + 0.55 * float3(Noise(p * 1.3 + 3.1), Noise(p * 1.3 + 11.7), Noise(p * 1.3 + 23.3));
            float n = Noise(w);
            float slope = length(float2(ddx(n), ddy(n))) / max(max(length(ddx(p)), length(ddy(p))), 1e-6);
            return 1.0 - smoothstep(wide * 0.5, wide, abs(n - 0.5) / clamp(slope, 0.45, 2.5));
        }

        // the little brain's thin leaves, fanned out from its front like the pages of a book (-1 between two .. 1)
        float Leaves(float3 p)
        {
            float a = atan2(p.y + 3.0, -(p.z + 2.6));
            return sin(a * 58.0 + 3.0 * Noise(p * 0.9) + 0.25 * p.x * p.x * 0.3);
        }

        // the fine relief over the mesh's own, in cm
        float Relief(float3 p, float second, float torn)
        {
            float k = _Organ.x, h;
            if (torn > 1.7) return 0.010 * Noise(p * 2.0) + 0.004 * Noise(p * 9.0);          // a cut face: flat, wet
            float rough = 0.20 * (Noise(p * 3.6) - 0.5) * min(torn, 1.0);
            if (k < 0.5)                                            // brain: the little brain's leaves, a film of vessels
            {
                float leaf = Leaves(p);
                float tiny = saturate(second * 2.0 - 1.0);
                h = -0.045 * tiny * (1.0 - smoothstep(-0.95, -0.2, leaf)) + 0.014 * Noise(p * 5.0);
            }
            else if (k < 1.5)                                       // heart: strands of muscle, beads of fat
                h = lerp(0.020 * Noise(p * float3(2.2, 5.0, 2.2) + p.yxz), 0.075 * Noise(p * 2.6) + 0.03 * Noise(p * 6.0), second);
            else if (k < 2.5) h = 0.016 * Noise(p * 1.8) + 0.006 * Noise(p * 7.0);                              // liver: smooth
            else if (k < 3.5) h = lerp(0.05 * Noise(p * float3(1.1, 2.6, 1.1)) + 0.012 * Noise(p * 6.0), 0.10 * Noise(p * 2.2) + 0.05 * Noise(p * 5.0), second);
            else if (k < 5.5) h = lerp(0.028 * Noise(p * 3.4) + 0.02 * Noise(p * 8.0), 0.05 * smoothstep(-0.2, 0.5, sin(p.x * 12.0 + p.y * 3.0)), second);
            else if (k < 7.5) h = lerp(0.014 * Noise(p * 2.2), 0.09 * Noise(p * 2.4) + 0.04 * Noise(p * 5.5), second);
            #ifdef CARLFLOW_ROPE
            else if (k > 9.5)                                       // intestines: smooth and tight, faint rings round it, beads of fat along the membrane
            {
                float along = saturate((p.x / lerp(1.25, 2.1, second) - 0.55) * 2.6) * (1.0 - second);
                h = 0.010 * Noise(p * float3(1.4, 6.5, 1.4)) + 0.006 * Noise(p * 7.0) + along * (0.075 * Noise(p * 3.4) + 0.03 * Noise(p * 8.0)) + second * 0.02 * Noise(p * 2.2);
            }
            #endif
            else if (k > 8.5 && k < 9.5) h = 0.075 * Noise(p * 1.5) + 0.030 * Noise(p * 3.7) + 0.010 * (1.0 - second) * Noise(p * 6.0);         // jelly: smooth, wet
            else h = 0.03 * Noise(p * 1.6) + 0.01 * Noise(p * 6.0);
            return h + rough;
        }

        half4 LightingFlesh(FleshOut s, half3 viewDir, UnityGI gi)
        {
            half3 n = normalize(s.Normal - s.Bump);
            half3 L = gi.light.dir, Lc = gi.light.color;
            half ndl = dot(n, L);
            half4 c = half4(s.Albedo * 0.3 * Lc * saturate(ndl), 1);
            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            bool sun = dot(_LightColor0.rgb, half3(0.3, 0.59, 0.11)) >= 0.01;
            half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
            half wrap = saturate(dot(n, keyL) * 0.5 + 0.5);
            half jelly = saturate(s.Specular * 2.0 - 1.0);
            half air = GoreAir(gi.indirect.diffuse, Lc);
            // light soaks in and comes out red where it falls away
            half3 soak = lerp(lerp(half3(0.36, 0.20, 0.19), half3(0.30, 0.13, 0.12), jelly), half3(1.0, 1.0, 1.0), wrap * lerp(wrap, wrap * wrap, jelly * 0.4));      // (177: jelly brain was lit nearly the same all round, 0.62 at its darkest: owner, "brain bits ... dont have any shading")
            c.rgb += s.Albedo * (0.75 + 0.25 * amb) * soak;
            c.rgb *= air * s.Sky;
            half wet = s.Gloss * s.Sky;
            if (!sun)
            {
                L = normalize(half3(0.6, 0.65, 0.45));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
            }
            half nv = saturate(dot(n, viewDir));
            // jelly: thin at its edges, the light comes through there
            c.rgb += s.Albedo * half3(1.0, 0.72, 0.66) * (jelly * 0.10 * air * s.Sky * (1.0 - nv) * (1.0 - nv));
            half F = 0.035 + 0.965 * pow(1.0 - nv, 5.0);
            c.rgb += gi.indirect.specular * min(F * 0.8, 0.4) * wet * air;
            #ifdef CARLFLOW_STILL
            c.rgb += LampsOnStill(s.Albedo, n, viewDir, s.Sky, wet, 180.0);
            #endif
            #else
            // (141) a lamp: lit as his skin is by it (wrapped a little: light soaks in), only on our maps
            half wet = s.Gloss * s.Sky;
            c.rgb = s.Albedo * Lc * (saturate(ndl) * 0.8 + saturate(ndl * 0.5 + 0.5) * 0.15) * s.Sky;
            #endif
            half nh = saturate(dot(n, normalize(L + viewDir)));
            c.rgb += Lc * (pow(nh, 180.0) * 0.75 + pow(nh, 26.0) * 0.09) * wet;
            #if !(defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT))
            c.rgb *= _CFLampK;
            #endif
            return c;
        }

        inline void LightingFlesh_GI(FleshOut s, UnityGIInput data, inout UnityGI gi)
        {
            gi.light = data.light;
            gi.light.color *= data.atten * SunShadow();      // (96: the copy in holes draws after 2500, without Unity's: the mod's rays)
            gi.indirect.diffuse = ProbeFix(ShadeSHPerPixel(s.Normal, data.ambient, data.worldPos));
            half3 R = reflect(-data.worldViewDir, normalize(s.Normal - s.Bump));
            gi.indirect.specular = min(DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, R, 2), unity_SpecCube0_HDR), 2.0);
        }

        void surf(Input IN, inout FleshOut o)
        {
            float3 c = IN.op, p = c + _Organ.y * 3.7;               // cm (each one's noise from its own place)
            float k = _Organ.x, fold = IN.mask.x, second = IN.mask.y, torn = IN.mask.z, sky = IN.mask.w;
            float3 wn = normalize(IN.wn);

            float h = Relief(c, second, torn);
            const float e = 0.05;
            float3 g = (float3(Relief(c + float3(e, 0, 0), second, torn), Relief(c + float3(0, e, 0), second, torn), Relief(c + float3(0, 0, e), second, torn)) - h) / e;
            #ifdef CARLFLOW_ROPE
            float3 axis = normalize(IN.ax);
            float2 ro = normalize(float2(IN.mask.x, IN.low.y) + 1e-4);
            float3 gw = axis * g.y + cross(axis, wn) * dot(g.xz, float2(-ro.y, ro.x));
            #else
            float3 gw = _OrgM0.xyz * g.x + _OrgM1.xyz * g.y + _OrgM2.xyz * g.z;
            #endif
            gw -= wn * dot(gw, wn);
            o.Bump = gw;

            float3 blood = _CFColor.rgb * _CFTint.x;
            float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);     // other blood colours: the meat takes them on
            float broad = Cloud(p * 0.42), mid = Cloud(p * 1.15), fine = Noise(p * 6.0);
            float3 meat;
            float gloss = 1.0, coat = 0.0;
            if (k < 0.5)
            {
                float top = smoothstep(0.05, 0.75, fold);
                float tiny = saturate(second * 2.0 - 1.0), stem = saturate(1.0 - abs(second - 0.5) * 4.0);
                meat = lerp(float3(0.34, 0.09, 0.09), float3(0.76, 0.585, 0.545), top);
                meat = lerp(meat, float3(0.66, 0.43, 0.39), tiny * 0.8);
                meat = lerp(meat, float3(0.77, 0.66, 0.58), stem * 0.8);
                meat *= lerp(1.0, lerp(0.45, 1.0, smoothstep(-0.95, -0.1, Leaves(c))), tiny);
                float v = max(Veins(p * 0.50, 0.030), 0.75 * Veins(p * 1.05 + 5.0, 0.034)) * smoothstep(0.15, 0.4, fold);
                meat = lerp(meat, float3(0.50, 0.08, 0.09), v * 0.75);
                meat *= lerp(0.92, 1.05, fine);
                coat = saturate(smoothstep(0.50, 0.60, broad * 0.65 + mid * 0.35) + smoothstep(0.5, 0.05, fold) * 0.45 * (1.0 - tiny));
            }
            else if (k < 1.5)
            {
                float strands = Noise(c * float3(3.0, 7.0, 3.0) + c.yxz * 1.5);
                meat = lerp(float3(0.30, 0.045, 0.045), float3(0.56, 0.14, 0.12), 0.55 * strands + 0.45 * mid);
                float pipe = smoothstep(3.0, 4.2, c.y);
                meat = lerp(meat, float3(0.76, 0.47, 0.40), pipe * 0.8);
                meat = lerp(meat, lerp(float3(0.74, 0.50, 0.25), float3(0.90, 0.76, 0.50), smoothstep(0.35, 0.65, mid)), second * 0.9);
                float v = Veins(p * float3(0.75, 0.5, 0.75), 0.04) * (1.0 - pipe);
                meat = lerp(meat, float3(0.33, 0.03, 0.07), v * 0.8);
                coat = smoothstep(0.48, 0.60, broad * 0.6 + mid * 0.4);
            }
            else if (k < 2.5)
            {
                float lobules = Noise(p * 9.0);
                meat = lerp(float3(0.20, 0.050, 0.040), float3(0.36, 0.125, 0.085), smoothstep(0.3, 0.7, 0.6 * broad + 0.4 * mid)) * lerp(0.86, 1.1, lobules);
                meat = lerp(meat, lerp(float3(0.16, 0.20, 0.06), float3(0.36, 0.40, 0.13), mid), second);
                coat = smoothstep(0.51, 0.62, broad * 0.55 + mid * 0.45) * 0.85;
                gloss = 1.1;
            }
            else if (k < 3.5)
            {
                meat = lerp(float3(0.70, 0.40, 0.35), float3(0.84, 0.58, 0.49), 0.5 * broad + 0.5 * mid);
                float v = max(Veins(p * 0.42, 0.036), 0.8 * Veins(p * 0.95 + 9.0, 0.036));
                meat = lerp(meat, float3(0.52, 0.10, 0.11), v * 0.75 * (1.0 - second));
                float3 fat = lerp(float3(0.76, 0.52, 0.27), float3(0.92, 0.79, 0.52), smoothstep(0.35, 0.65, mid));
                fat = lerp(fat, float3(0.60, 0.13, 0.10), Veins(p * 1.3, 0.05) * 0.6);
                meat = lerp(meat, fat, second);
                coat = smoothstep(0.50, 0.61, broad * 0.6 + mid * 0.4);
            }
            else if (k < 5.5)
            {
                float patches = smoothstep(0.42, 0.62, 0.6 * broad + 0.4 * mid);
                meat = lerp(float3(0.80, 0.52, 0.50), float3(0.50, 0.20, 0.21), patches);
                float net = max(Veins(p * 1.5, 0.07), 0.7 * Veins(p * 3.1 + 4.0, 0.09));          // the fine web between its lobules
                meat = lerp(meat, float3(0.27, 0.13, 0.15), net * 0.45);
                meat = lerp(meat, lerp(float3(0.70, 0.58, 0.50), float3(0.88, 0.80, 0.71), smoothstep(-0.3, 0.4, sin(c.x * 12.0 + c.y * 3.0))), second * 0.9);
                coat = smoothstep(0.50, 0.60, broad * 0.5 + mid * 0.5);
                gloss = 0.85;
            }
            else if (k < 7.5)
            {
                meat = lerp(float3(0.33, 0.095, 0.075), float3(0.47, 0.17, 0.12), 0.5 * broad + 0.5 * mid);
                meat = lerp(meat, float3(0.24, 0.03, 0.05), Veins(p * 0.8, 0.03) * 0.4 * (1.0 - second));
                meat = lerp(meat, lerp(float3(0.76, 0.52, 0.27), float3(0.92, 0.79, 0.52), smoothstep(0.35, 0.65, mid)), second);
                float tube = smoothstep(-1.2, -3.0, c.x * (k < 6.5 ? -1.0 : 1.0)) * (1.0 - second);
                meat = lerp(meat, float3(0.74, 0.47, 0.40), tube * 0.8);
                coat = smoothstep(0.50, 0.62, broad * 0.6 + mid * 0.4);
            }
            #ifdef CARLFLOW_ROPE
            else if (k > 9.5)
            {
                float side = IN.mask.x;                               // 1 = the side its membrane is on
                float3 pale = lerp(float3(0.53, 0.255, 0.22), float3(0.68, 0.435, 0.375), smoothstep(0.3, 0.7, 0.55 * broad + 0.45 * mid));     // (176: they were salmon pink, far too bright, owner)
                pale = lerp(pale, float3(0.37, 0.135, 0.155), smoothstep(0.50, 0.73, Cloud(p * float3(0.35, 0.16, 0.35) + 21.0)) * 0.65);      // stretches gone dusky
                // vessels: out of the membrane, round it, thinner towards the far side
                float v = max(Veins(p * float3(0.30, 0.55, 0.30), 0.075) * smoothstep(-0.6, 0.7, side), 0.45 * Veins(p * float3(0.6, 1.5, 0.6) + 9.0, 0.10));
                meat = lerp(pale, float3(0.31, 0.045, 0.05), v * 0.65);
                meat *= lerp(0.80, 1.03, smoothstep(0.25, 0.6, Noise(p * float3(0.5, 5.0, 0.5) + 31.0)));      // faint rings: the folds inside it
                float3 fat = lerp(float3(0.60, 0.41, 0.24), float3(0.72, 0.57, 0.36), smoothstep(0.35, 0.65, Noise(p * 3.1)));
                fat = lerp(fat, float3(0.38, 0.07, 0.06), Veins(p * 0.8 + 3.0, 0.09) * 0.5);
                float strip = smoothstep(0.80, 1.02, side + 0.45 * (Noise(p * float3(1.0, 1.6, 1.0) + 5.0) - 0.5));
                meat = lerp(meat, fat, strip * (1.0 - second));
                // the large one: duller, three pale bands along it, what is in it shows through
                float ang = atan2(IN.low.y, side);
                float3 big = lerp(float3(0.43, 0.255, 0.20), float3(0.58, 0.40, 0.32), 0.5 * broad + 0.5 * mid);
                big = lerp(big, float3(0.23, 0.155, 0.08), smoothstep(0.45, 0.7, Cloud(p * 0.30 + 40.0)) * 0.45);
                big = lerp(big, float3(0.30, 0.045, 0.05), Veins(p * 0.6, 0.036) * 0.6);
                big = lerp(big, float3(0.58, 0.46, 0.37), smoothstep(0.90, 0.985, abs(cos(ang * 1.5))) * 0.65);
                meat = lerp(meat, big, second);
                coat = smoothstep(0.44, 0.62, broad * 0.7 + mid * 0.3) * 0.92;
                gloss = 1.35;
            }
            #endif
            else if (k > 8.5)
            {
                // jelly brain: what is left of the folds, and round that a pink-grey jelly with threads of blood and
                // clots in it. They are looked up behind its skin, so they shift as the eye moves: it looks deep
                float3 V = normalize(_WorldSpaceCameraPos - IN.worldPos);
                float3 vo = float3(dot(V, _OrgM0.xyz), dot(V, _OrgM1.xyz), dot(V, _OrgM2.xyz));
                float nv = saturate(dot(wn, V)), rim = (1.0 - nv) * (1.0 - nv);
                float3 in1 = p - vo * 0.30, in2 = p - vo * 0.75;
                float clots = smoothstep(0.60, 0.72, Cloud(in1 * 1.1 + 3.0)), deep = smoothstep(0.42, 0.66, Cloud(in2 * 0.75 + 9.0));
                float3 cortex = lerp(float3(0.42, 0.11, 0.11), float3(0.79, 0.61, 0.565), smoothstep(0.05, 0.75, fold));
                float3 goo = lerp(float3(0.84, 0.66, 0.60), float3(0.68, 0.41, 0.38), deep * 0.85);
                goo = lerp(goo, float3(0.97, 0.84, 0.77), rim);
                goo = lerp(goo, float3(0.36, 0.035, 0.04), clots * 0.55 * (1.0 - rim * 0.8));
                goo = lerp(goo, float3(0.55, 0.10, 0.10), Veins(in1 * 0.8 + 4.0, 0.085) * 0.30 + Veins(in2 * 1.3 + 9.0, 0.10) * 0.16);
                meat = lerp(cortex, goo, 0.30 + 0.70 * second) * lerp(0.95, 1.05, fine);
                coat = smoothstep(0.58, 0.70, broad * 0.6 + mid * 0.4) * 0.9 + smoothstep(0.5, 0.05, fold) * 0.30;
                gloss = 2.1;
            }
            else
            {
                meat = lerp(float3(0.20, 0.045, 0.07), float3(0.34, 0.085, 0.12), 0.5 * broad + 0.5 * mid) * lerp(0.9, 1.1, fine);
                coat = smoothstep(0.51, 0.63, broad * 0.6 + mid * 0.4);
            }
            // cut through flat (half a brain, uv2.x = 2): grey matter in a winding band under the skin and round
            // the folds, white matter inside it, wiped with blood
            float face = saturate((torn - 1.15) / 0.6);
            torn = min(torn, 1.0) * (1.0 - face);
            if (face > 0.0)
            {
                float deep = fold * 3.0;                              // cm under the skin
                // (turned against the cut: level with the noise's lattice it showed as squares)
                float3 t = float3(dot(p, float3(0.80, 0.36, -0.48)), dot(p, float3(-0.60, 0.48, -0.64)), dot(p, float3(0.0, 0.80, 0.60)));
                float winding = Cloud(t * 0.85 + 2.0);
                float wind = 0.40 + 1.2 * smoothstep(0.42, 0.68, winding);
                float sulcus = smoothstep(0.03, 0.0, abs(winding - 0.62)) * smoothstep(2.2, 1.0, deep) * 0.8;
                float grey = smoothstep(0.12, -0.12, deep - wind);
                float3 cutCol = lerp(float3(0.80, 0.66, 0.57), float3(0.64, 0.42, 0.38), grey);
                cutCol = lerp(cutCol, float3(0.40, 0.07, 0.07), max(sulcus, smoothstep(0.14, 0.0, deep)));
                float dots = smoothstep(0.80, 0.86, Noise(t * 3.1 + 31.0));       // cut vessels, bleeding
                cutCol = lerp(cutCol, float3(0.42, 0.02, 0.03), dots * 0.7);
                cutCol *= lerp(0.95, 1.04, fine);
                meat = lerp(meat, cutCol, face);
                float smear = smoothstep(0.50, 0.62, 0.7 * Cloud(t * float3(0.30, 0.75, 0.30) + 14.0) + 0.3 * Cloud(t * 1.6));
                coat = lerp(coat, smear * 0.8 + smoothstep(0.3, 0.05, deep) * 0.4, face);
                gloss = lerp(gloss, 1.15, face);
            }
            // torn ends: raw, with clots in them
            float3 raw = lerp(float3(0.20, 0.015, 0.02), float3(0.62, 0.12, 0.11), Noise(p * 3.6));
            raw = lerp(raw, meat * float3(0.95, 0.60, 0.60), 0.45);        // (its own flesh inside)
            meat = lerp(meat, raw, torn * 0.9);
            coat = saturate(coat + torn * 0.35);
            float lum = dot(meat, float3(0.3, 0.59, 0.11));
            meat = lerp(blood * (0.45 + lum * 1.6), meat, red);

            // the blood on it: thin over most of it, thicker in the creases and in runs
            float wetness = _Organ.w;
            float film = saturate(0.16 + 0.22 * mid + 0.35 * (1.0 - sky)) * saturate(wetness * 1.6) * (k > 9.5 ? 0.62 : k > 8.5 ? 0.40 : 1.0);
            film = saturate(film + _Organ2.w * 1.1);                // (in him still, seen through a hole: all over it)
            float gobs = saturate(coat * lerp(0.35, 1.15, wetness));
            float3 stained = meat * lerp(float3(1, 1, 1), blood / max(max(blood.r, max(blood.g, blood.b)), 0.02), 0.72) * 0.92;
            float3 col = lerp(meat, stained, film);
            col = lerp(col, blood * lerp(1.15, 0.8, smoothstep(0.35, 0.9, gobs)), max(gobs * 0.86, _Organ2.w * 0.6));

            float dry = saturate((_CFChunkT.x - _Organ.z) / max(_CFChunkT.y * 1.6, 1.0));
            o.Albedo = saturate(col * lerp(1.0, 0.6, dry));
            // (o.Normal is not written: the generated code would take it as tangent space)
            o.Emission = 0;
            o.Specular = k > 8.5 ? 1.0 - 0.5 * dry : 0.5;
            o.Gloss = _CFTint.y * gloss * lerp(0.8, 1.15, gobs) * lerp(1.0, 0.2, dry);
            o.Alpha = 1;
            // creases, and the dark where it meets the floor
            o.Sky = lerp(k > 8.5 && k < 9.5 ? 0.24 : 0.50, 1.0, smoothstep(0.0, k > 8.5 && k < 9.5 ? 1.0 : 0.75, sky)) * lerp(k > 8.5 && k < 9.5 ? 0.28 : 0.45, 1.0, smoothstep(0.0, 1.0, IN.low.x)) * (1.0 - _Organ2.w);
        }
