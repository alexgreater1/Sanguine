// CarlFlow blood surface (built-in render pipeline).
// Each tile is a grid mesh with one point per simulation cell. The vertex shader lifts it onto
// the scanned floor plus the pool's thickness; the fragment shader shades it like the game's
// blood: solid saturated red with natural variation (brighter scarlet in thin films, darker
// where deep, soft mottling, a few clots), a wet shimmer, and dark red once dry.
//
// Depth: pools are drawn from a smoothed copy of the simulated depth (_CFShowTex, made by the
// sim's SHOW pass). Their thickness rises quickly from zero at the outline to PoolThickness
// (~3 mm, like a real pool) and levels off, so a pool sits on the floor with a rounded rim,
// and small drops become little beads.
//
// All texture reads are done by hand at cell centres and blended here: the hardware filter
// was not blending the float textures, which gave every pool a cell-stepped, sawtooth outline.
//
// Lighting is a custom model on purpose:
//  * The game's own blood is effectively unlit (the same on screen in every level), so most
//    of the colour is a fixed base, with lighting only adding shading.
//  * Unity's Standard model adds a blurred reflection of the room everywhere, which washed
//    the blood into a grey film; here the room is reflected sharply and mostly at low angles.
//  * Every tile is lit the same (no per-renderer lamps or probes), so there are no colour
//    jumps at tile edges.
Shader "Hidden/CarlFlow/Surface"
{
    Properties
    {
        _Lift ("Lift above floor (m)", Float) = 0.0008
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+20" "DisableBatching"="True" }
        Offset -2, -2
        // fades with CARL Blood Colors' opacity slider (alpha = _CFTint.w; 1 = solid, as before)
        Blend SrcAlpha OneMinusSrcAlpha

        // the screen as drawn so far (everything but the pools), for mirror reflections
        GrabPass { "_CFGrab" }

        CGPROGRAM
        // (no addshadow: a 3 mm film casts no shadow worth drawing, and its shadow-caster pass put
        // every tile's full mesh through the camera's depth pre-pass a second time each frame)
        #pragma surface surf Blood vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap keepalpha
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        sampler2D _CFStateTex;   // x = depth, y = stain, z = age, w = oxidation
        sampler2D _CFBedTex;     // r = surface height per cell (> 500 blocked, < -500 drop-off), g = wall offset
        sampler2D _CFShowTex;    // smoothed depth (r) and residue (g), for drawing
        sampler2D _CFWaveTex;    // visual ripples: x = surface offset (m)
        float4 _CFRipple;        // x = ripple strength, y = edge detail, z = jelly (0 real blood .. 1 thickest)
        sampler2D _CFFrothTex;   // froth (oxygenated foam) fraction of the liquid
        sampler2D _CFSkinTex;    // clot skin over the liquid, 0..1
        float4 _CFSkinP;         // z = clot skin strength (0 = off)
        sampler2D _CFTraceTex;   // most blood each cell ever held (mm), for luminol
        sampler2D _CFLumiSpots;  // 128 x 1: xyz = where luminol was sprayed, w = when (Time.time)
        float4 _CFLumi;          // x = sprayed spots, y = time now, z = glow strength, w = seconds it glows
        float4 _CFSerum;         // x = serum ring strength (0 = off), y = pool age it starts at, z = age span to full
        float4 _CFLumiMin, _CFLumiMax;   // box round every sprayed spot (+0.5 m)
        // (0.6.3) the game's open portals: nothing is drawn on them (blood goes through)
        float4 _CFPortals;       // x = how many (0..4)
        float4 _CFPortP0, _CFPortP1, _CFPortP2, _CFPortP3;   // xyz = middle, w = half width
        float4 _CFPortR0, _CFPortR1, _CFPortR2, _CFPortR3;   // xyz = right, w = half height
        float4 _CFPortU0, _CFPortU1, _CFPortU2, _CFPortU3;   // xyz = up (along it), w = corner radius
        float4 _CFFrothLook;     // x = froth strength (0 = off)
        float4 _CFAtlas;         // x = atlas px, y = 1/atlas px, z = tile res, w = tiles per row
        float4 _CFLook;          // x = depth absorption /m, y = depth that reads fully wet, z = stain depth that reads fully dark
        float4 _CFDepth;         // x = pool thickness (m), y = roundness (depth to reach ~63 % of it)
        float4 _CFTint;          // x = brightness multiplier, y = shine (reflections + glints), z = variation
        float4 _CFColor;         // rgb = fresh blood colour (linear), from the BloodColor setting
        float4 _CFFluid;         // w = clot seconds (shimmer settles as blood clots)
        float  _CFCell;          // cell size in metres
        float4 _TileRect;        // xy = atlas uv of the tile's first texel corner, zw = atlas uv size of a tile
        float4 _TileInfo;        // x = 1 on a wall tile: the mesh stands in the wall's plane (local x along the wall, y out of it, z up it)
                                 // y = 1 on a ceiling tile, z = spacing of this tile's mesh points in tile uv (coarser far away; 0 = _CFGridStep)
        float  _Lift;
        float  _CFGridStep;      // spacing of the full-detail tile mesh's points in tile uv

        #define PEAK_REFL 0.45   // most of the surroundings a wet pool mirrors (was 0.65: too bright)
        #define PEAK_SOFT 0.8    // how hard the brightest highlights are held down (0 = not at all)
        #define WALL_THICK 0.4   // films on walls are drawn this much thinner than pools on floors
        #define WALL_EDGE 1.0    // outline threshold on walls (higher made small drops vanish)
        #define WALL_FROTH 0.6   // froth on walls clings in a flatter layer than heaps on floors

        bool OnWall() { return _TileInfo.x > 0.5; }

        #define CARLFLOW_ROOM_SHADOWS                       // this pass has the sun's screen-space shadows
        #include "CarlFlowRoom.cginc"                       // _CFGrab (GrabPass) and the room's light (0.6.4)
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        float4 _CFReflect;                                  // x = strength (0 = off), y = 1 if the camera has a depth texture

        // Mirror reflection of the scene in wet blood, traced on screen: step along the reflected
        // view ray (steps growing from 2.5 cm to ~4 m) until it passes just behind something drawn
        // on screen (a body, a wall, a prop), refine, and show what is there. rgb = reflected
        // colour, a = how sure (0 where nothing was found: the room's own reflection is used).
        float4 ScreenReflection(float3 wpos, float3 nrm)
        {
            if (_CFReflect.x <= 0 || _CFReflect.y < 0.5) return 0;
            float3 V = normalize(wpos - _WorldSpaceCameraPos);
            float3 R = reflect(V, nrm);
            if (R.y < 0.03 && !OnWall()) return 0;           // into the floor (0.6.3: was -0.2, so tilted ripples mirrored the floor itself)
            // (16 steps of 1.4x reach ~4.4 m; past 4 m a reflection is faded out anyway)
            float d0 = 0.0, d = 0.02;
            bool found = false;
            [loop] for (int i = 0; i < 16; i++)
            {
                d *= 1.4;
                float4 cp = mul(UNITY_MATRIX_VP, float4(wpos + R * d, 1.0));
                if (cp.w <= 0.02) break;
                float2 uv = ComputeScreenPos(cp).xy / cp.w;
                if (any(uv < 0.0) || any(uv > 1.0)) break;
                float scene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)));
                float behind = cp.w - scene;
                if (behind > 0.0 && behind < 0.04 + d * 0.3) { found = true; break; }
                d0 = d;
            }
            if (!found) return 0;
            // refine between the last step in front and the first step behind
            float lo = d0, hi = d;
            [unroll] for (int k = 0; k < 5; k++)
            {
                float mid = 0.5 * (lo + hi);
                float4 cm = mul(UNITY_MATRIX_VP, float4(wpos + R * mid, 1.0));
                float2 um = ComputeScreenPos(cm).xy / cm.w;
                float sm = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(um, 0, 0)));
                if (cm.w > sm) hi = mid; else lo = mid;
            }
            float4 ch = mul(UNITY_MATRIX_VP, float4(wpos + R * hi, 1.0));
            float2 uvs = ComputeScreenPos(ch).xy / ch.w;
            float4 gp = ComputeGrabScreenPos(ch);
            float3 col = tex2Dlod(_CFGrab, float4(gp.xy / gp.w, 0, 0)).rgb;
            // fade out towards the screen's edges and with distance, so reflections never cut off hard
            float2 e = saturate(min(uvs, 1.0 - uvs) * 8.0);
            float sure = e.x * e.y * (1.0 - saturate(hi / 4.0));
            return float4(col, sure);
        }

        // position across the tile's own plane in metres (floors: world x, z; walls: along, up)
        float2 PlanePos(float3 w)
        {
            return float2(dot(w, unity_ObjectToWorld._m00_m10_m20), dot(w, unity_ObjectToWorld._m02_m12_m22));
        }

        // cliff: 1 at a mesh point beside a sudden height jump (a step, a ledge, or a stale scan
        // of a prop that has since moved). Triangles touching it are clipped where it exceeds
        // 0.5, so the mesh never stretches into sheets between two heights.
        struct Input { float2 tuv; float cliff; float3 worldPos; float3 viewDir; };

        #define FLOOR_PULL 0.008   // m, floor blood moved towards the eye (depth only), see vert
        #define CLIFF_JUMP 0.015  // per mesh point (~1 cell): steeper than ~63 degrees
        #define EDGE 1.0e-5        // smoothed depth at a pool's outline
        #define STAIN_EDGE 1.6e-5  // smoothed residue at a trail's outline (~40 % of a wetted cell)
        #define WET_DEPTH 3e-5     // below this smoothed depth it shades as residue, not liquid

        // ---------------------------------------------------------------- sampling
        float4 Fetch(sampler2D t, float2 cell)
        {
            return tex2Dlod(t, float4(_TileRect.xy + (cell + 0.5) * _CFAtlas.y, 0, 0));
        }
        // blended by hand between the 4 nearest cell centres, never outside the tile
        float4 Bilin(sampler2D t, float2 tuv)
        {
            float R = _CFAtlas.z;
            float2 c = clamp(tuv * R - 0.5, 0.0, R - 1.0);
            float2 i0 = floor(c), f = c - i0, i1 = min(i0 + 1.0, R - 1.0);
            float4 a = Fetch(t, i0), b = Fetch(t, float2(i1.x, i0.y));
            float4 d = Fetch(t, float2(i0.x, i1.y)), e = Fetch(t, i1);
            return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
        }
        // The surface under the blood at a cell. x = its height: floors = world height of the
        // floor; walls = how far the wall's surface stands out from the tile's plane. y = the raw
        // scan value (|y| > 500: blocked or a drop-off, no surface there).
        float2 BedAt(float2 cell)
        {
            // g: floors = the floor's true height (the sim's bed, r, also carries the tiny Relief
            // unevenness that shapes pool outlines; drawn on it, pools looked lumpy, like jelly,
            // instead of having a level liquid top); walls = the surface's offset from the plane
            float2 bg = Fetch(_CFBedTex, cell).rg;
            return float2(bg.g, bg.r);
        }
        float2 BedNearest2(float2 tuv)
        {
            float R = _CFAtlas.z;
            return BedAt(clamp(floor(tuv * R), 0.0, R - 1.0));
        }
        float BedNearest(float2 tuv) { return BedNearest2(tuv).y; }   // raw: tells surface from gaps
        // surface height, smooth where all 4 cells are open; the nearest cell's beside walls and
        // drops; the raw value (|v| > 500) where the nearest cell itself is not open
        float BedSmooth(float2 tuv)
        {
            float R = _CFAtlas.z;
            float2 c = clamp(tuv * R - 0.5, 0.0, R - 1.0);
            float2 i0 = floor(c), f = c - i0, i1 = min(i0 + 1.0, R - 1.0);
            float2 a = BedAt(i0), b = BedAt(float2(i1.x, i0.y));
            float2 d = BedAt(float2(i0.x, i1.y)), e = BedAt(i1);
            float smooth = lerp(lerp(a.x, b.x, f.x), lerp(d.x, e.x, f.x), f.y);
            float2 nearest = BedNearest2(tuv);
            if (abs(nearest.y) > 500.0) return nearest.y;
            return max(max(abs(a.y), abs(b.y)), max(abs(d.y), abs(e.y))) > 500.0 ? nearest.x : smooth;
        }

        // thickness the surface is drawn at: zero at the outline, rising steeply, levelling off
        // at the pool thickness: a short, rounded meniscus like surface tension gives real blood
        // (it used to rise over 1-2 cm, a soft pillow-like bevel)
        #define MENISCUS 2.6

        // Ceilings: where blood gathers deep enough it bulges down into a hanging drop, rounder
        // and fuller the closer it is to falling (the plugin drops it at ~0.7 mm of sim depth).
        float Bead(float c)
        {
            if (_TileInfo.y < 0.5) return 0;
            float b = smoothstep(0.00035, 0.0009, c);
            return _CFDepth.x * 0.9 * b * b * (3.0 - 2.0 * b);
        }
        float Disp(float c, float edge)
        {
            return _CFDepth.x * (1.0 - exp(-max(0.0, c - edge) * MENISCUS / _CFDepth.y));
        }

        // ---------------------------------------------------------------- noise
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
        float Fbm(float2 p)    // ~0..1
        {
            float s = 0.0, a = 0.5;
            [unroll] for (int k = 0; k < 3; k++) { s += a * VNoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
            return s / 0.875;
        }

        // Wrinkles in a clot skin: thin creases where warped noise crosses its middle, so they
        // wander and branch like a skin that has set and then been pulled. 0..1 (1 on a crease).
        float Wrinkle(float2 q)
        {
            float2 warp = float2(VNoise(q * 0.23 + 3.1), VNoise(q * 0.23 + 8.7)) * 3.0;
            float n = VNoise(q + warp) * 0.7 + VNoise(q * 2.1 + warp + 5.3) * 0.3;
            return 1.0 - abs(n * 2.0 - 1.0);
        }

        // Browning (drying, skin, stains) is a shift made for red blood. Red gets all of it; a
        // colour without a red lead (CARL Blood Colors' white, grey, black, green, blue) only
        // darkens as red would, so it keeps its hue (the green-heavy factors gave white blood
        // green rims).
        // How oxygenated blood looks: ox +1 arterial (brighter, a little more orange-scarlet),
        // -1 venous (darker, a little towards purple). The hue shifts only for red blood, so
        // other colours (CARL Blood Colors) just get lighter or darker.
        // ox below -1 is old blood (CARL Fester's rotting bodies): dark brown-red at -2, whatever
        // the strength k (BloodOxygen) is; only red blood turns brown, other colours just darken.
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

        float3 Browned(float3 col, float3 f)
        {
            float redLead = saturate(1.25 * max(col.r - max(col.g, col.b), 0.0) / max(col.r, 1e-4));
            return col * lerp(f.rrr, f, redLead);
        }

        // Cellular pattern for froth: x = distance to the nearest bubble centre, y = to the second
        // nearest (y - x is small on the walls between bubbles), zw = offset from the nearest
        // centre (used to dome each bubble so it catches its own glint). In cell units.
        float2 Hash22(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.xx + p3.yz) * p3.zy);
        }
        // One layer of scattered, separate spherical bubbles. Each cell of size cellM holds a
        // bubble with probability `density`, at a random spot with a random radius. Returns
        // x = height of the tallest bubble here (m), yz = its surface slope (dh/dx, dh/dz),
        // w = 1 on a bubble; outside one, w goes from 0 (right at a bubble's foot: its contact
        // shadow) up to 1 (open liquid). Height/edge ratio of the bubble is in `rim` (1 = top).
        float4 BubbleLayer(float2 wp, float cellM, float density, float seed, out float rim)
        {
            float2 x = wp / cellM;
            float2 n = floor(x);
            float bestH = 0, bestR = 1;
            float2 bestD = 0;
            float near = 1;
            [unroll] for (int j = -1; j <= 1; j++)
            {
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float2 g = n + float2(i, j);
                    if (Hash21(g + seed * 3.17) > density) continue;
                    float2 c = g + 0.15 + 0.7 * Hash22(g + seed);
                    float r = lerp(0.3, 0.55, Hash21(g * 1.31 + seed));
                    float2 d = x - c;
                    float dd = dot(d, d);
                    float q = r * r - dd;
                    if (q > 0)
                    {
                        float h = sqrt(q);
                        if (h > bestH) { bestH = h; bestD = d; bestR = r; }
                    }
                    else near = min(near, saturate((sqrt(dd) - r) / (0.35 * r)));
                }
            }
            rim = bestH > 0 ? bestH / bestR : 0;
            float2 slope = bestH > 0 ? clamp(-bestD / max(bestH, 0.08), -3.0, 3.0) : 0;
            return float4(bestH * cellM, slope, bestH > 0 ? 1 : near);
        }

        float4 Bubbles(float2 x)
        {
            float2 n = floor(x), f = frac(x);
            float F1 = 8.0, F2 = 8.0;
            float2 off = 0;
            [unroll] for (int j = -1; j <= 1; j++)
            {
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float2 g = float2(i, j);
                    float2 r = g + Hash22(n + g) * 0.85 + 0.075 - f;
                    float d = dot(r, r);
                    if (d < F1) { F2 = F1; F1 = d; off = r; }
                    else if (d < F2) F2 = d;
                }
            }
            return float4(sqrt(F1), sqrt(F2), off);
        }

        // Where exactly a pool's outline falls varies across the floor (~2 cm scallops and ~6 mm
        // jags), like blood's edge catching on a real surface, so pools get splashy, scalloped
        // outlines instead of smooth blobs. Thin edges move most; deep pools are unaffected.
        // (0.6.3) Walls: the outline is cut at a share of the depth there rather than at a fixed
        // hair-thin film. Before, the 3x3-blurred depth cut at 0.01 mm showed every run ~3 cm wide
        // whatever it held: fat, lumpy noodles. The data stays the blurred depth (a first try used
        // the raw cells: one-cell-wide runs then showed the 8 mm grid, square jogs, pixelated from
        // afar), rebuilt with a smooth Catmull-Rom curve and cut against a B-spline blur of the same
        // cells (smooth, so the cut never steps from cell to cell). A thin run is ~1-1.5 cm, a
        // gathered head swells wider. Where a cell is only a few pixels on screen it eases back to
        // the old soft outline (`cellPx`). Returns (liquid, residue) margins: > 0 = shows.
        #define WALL_REL 1.1         // liquid shows where it is above this share of the smoother blur there
        #define WALL_REL_CAP 0.0001  // ... at most this (m): deep heads and films show wider
        #define WALL_STAIN_REL 0.9
        #define WALL_STAIN_CAP 0.00002
        float4 BSW(float t)
        {
            float t2 = t * t, t3 = t2 * t, u = 1.0 - t;
            return float4(u * u * u, 3.0 * t3 - 6.0 * t2 + 4.0, -3.0 * t3 + 3.0 * t2 + 3.0 * t + 1.0, t3) / 6.0;
        }
        float4 CRW(float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return float4(-0.5 * t3 + t2 - 0.5 * t, 1.5 * t3 - 2.5 * t2 + 1.0,
                          -1.5 * t3 + 2.0 * t2 + 0.5 * t, 0.5 * t3 - 0.5 * t2);
        }
        float2 WallShape(float2 tuv, float2 wp, float edge, float cellPx)
        {
            float R = _CFAtlas.z;
            float2 cc = clamp(tuv * R - 0.5, 0.0, R - 1.0);
            float2 i0 = floor(cc), f = cc - i0;
            float4 wx = CRW(f.x), wz = CRW(f.y), bx = BSW(f.x), bz = BSW(f.y);
            float2 sum = 0, pk = 0;
            [unroll] for (int j = 0; j < 4; j++)
            {
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float2 v = Fetch(_CFShowTex, clamp(i0 + float2(i - 1, j - 1), 0.0, R - 1.0)).xy;
                    sum += wx[i] * wz[j] * v;
                    pk += bx[i] * bz[j] * v;
                }
            }
            sum = max(sum, 0.0);
            float near = saturate((cellPx - 2.0) / 4.0);                 // 0 when a cell is <= 2 px on screen
            float wob = lerp(0.85, 1.15, VNoise(wp * 140.0 + 2.7)) * near;   // a little unevenness in the outline
            float liq = sum.x - max(edge, min(WALL_REL * pk.x, WALL_REL_CAP) * wob);
            float res = sum.y - max(STAIN_EDGE * 0.3, min(WALL_STAIN_REL * pk.y, WALL_STAIN_CAP) * wob);
            return float2(liq, res);
        }

        float EdgeAt(float2 wp)
        {
            float en = Fbm(wp * 55.0 + 5.3) * 0.65 + Fbm(wp * 170.0 + 9.1) * 0.35;
            return EDGE * lerp(1.0, lerp(0.3, 3.4, en), _CFRipple.y);
        }

        // Froth gathers in islands rather than covering a pool: where the froth fraction is high
        // enough and a ~6 cm clump pattern allows (more of it close to the wound, where the
        // fraction is highest). 0..1.
        float FrothMask(float2 wp, float fr)
        {
            if (fr <= 0.001) return 0;
            float clump = Fbm(wp * 16.0 + 41.7);
            return smoothstep(0.12, 0.4, fr) * smoothstep(0.55, 0.78, clump + fr * 0.3);
        }
        // froth heaps up into lumpy mounds, up to ~1.3x the pool's thickness above it
        float FrothHeight(float2 wp, float fr)
        {
            float m = FrothMask(wp, fr);
            float lumps = 0.75 + 0.5 * Fbm(wp * 40.0 + 3.1);
            return _CFDepth.x * 1.1 * pow(m, 0.7) * lumps;
        }
        float FrothAmount(float2 tuv) { return Bilin(_CFFrothTex, tuv).r * _CFFrothLook.x; }

        // height of the drawn surface (floor + rounded pool profile + froth mounds; on walls,
        // out of the wall's plane: its surface + a thinner film)
        float SurfaceY(float2 tuv, float fallback, float edge, float2 wp)
        {
            float b = BedSmooth(tuv);
            if (abs(b) > 500.0) return fallback;
            float cv = Bilin(_CFShowTex, tuv).r;
            bool wallT = OnWall();
            float y = b + Disp(cv, edge) * (wallT ? WALL_THICK : 1.0) + Bead(cv);
            if (_CFFrothLook.x > 0) y += FrothHeight(wp, FrothAmount(tuv) * saturate(cv / WET_DEPTH)) * (wallT ? WALL_FROTH : 1.0);
            return y;
        }

        // ---------------------------------------------------------------- lighting
        // s.Albedo is the blood colour; s.Gloss carries the per-pixel shine (0..1).
        half4 LightingBlood(SurfaceOutput s, half3 viewDir, UnityGI gi)
        {
            half3 n = s.Normal;
            half3 L = gi.light.dir;
            half3 Lc = gi.light.color;

            half4 c;
            c.rgb = s.Albedo * 0.3 * Lc * saturate(dot(n, L));

            #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
            // base: about 1x the colour in a normally lit room, a little darker in dim ones
            half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
            c.rgb += s.Albedo * (0.75 + 0.25 * amb);
            c.rgb *= gRoomL;                                     // (0.6.4) as lit as the floor under it

            half3 spec = 0;
            // no direct light reaches the pools here: a soft light above stands in for glints
            if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01)
            {
                L = normalize(half3(0.25, 1.0, 0.35));
                Lc = (gi.indirect.diffuse * 1.2 + 0.1) * gRoomL;
            }

            // sharp reflection of the room, strong only at low angles (Fresnel, F0 of a liquid)
            half nv = saturate(dot(n, viewDir));
            half F = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
            // (s.Specular: how much of it is left to the room's probe; the rest was found on
            // screen and is already added as Emission, see ScreenReflection)
            // (the room's probe is the level's sky or a global one: it glowed in dark corners)
            spec += gi.indirect.specular * min(F * 1.2, PEAK_REFL) * s.Gloss * s.Specular * gRoomL;
            #endif

            // soft wet glint on top
            half nh = saturate(dot(n, normalize(L + viewDir)));
            spec += Lc * (pow(nh, 120.0) * 0.55 + pow(nh, 20.0) * 0.06) * s.Gloss;

            // soft shoulder: faint sheen is kept as it is, the brightest highlights are held down
            // (at full strength they burnt to a pinkish white on the red)
            c.rgb += spec / (1.0 + spec * PEAK_SOFT);

            c.a = s.Alpha;
            return c;
        }

        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(0.93, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
        }

        // ---------------------------------------------------------------- geometry
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float2 tuv = v.texcoord.xy;
            o.tuv = tuv;
            bool wallT = OnWall();
            float b = BedSmooth(tuv);
            // floors: heights are world heights; walls: distances out of the tile's plane (local y)
            float objY = wallT ? 0.0 : unity_ObjectToWorld._m13;
            float2 wpv = PlanePos(mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz);
            float y = objY;
            if (abs(b) < 500.0)
            {
                float cv = Bilin(_CFShowTex, tuv).r;
                float dsp = 0;
                // (bare floor, the most of every tile: no blood to lift, skip the edge noise)
                if (cv > 0)
                {
                    dsp = Disp(cv, EdgeAt(wpv) * (wallT ? WALL_EDGE : 1.0)) * (wallT ? WALL_THICK : 1.0) + Bead(cv);
                    // froth heaps up into mounds on top of the blood
                    if (_CFFrothLook.x > 0) dsp += FrothHeight(wpv, FrothAmount(tuv) * saturate(cv / WET_DEPTH)) * (wallT ? WALL_FROTH : 1.0);
                }
                y = b + dsp + _Lift;
            }
            v.vertex.y = y - objY;
            // (0.6.4) floors: pulled a few mm towards the eye along its line of sight (no change on
            // screen, only in depth), so thin things lying on the floor that the bake can't see (the
            // lab's dark spawn pads: no collider in the blood mask) don't hide thin blood from close
            // up. Offset -2,-2 alone only won at grazing angles: looking down, it is ~0.
            if (!wallT)
            {
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                float3 toEye = _WorldSpaceCameraPos - wp;
                float dist = length(toEye);
                wp += toEye / max(dist, 1e-4) * min(FLOOR_PULL, dist * 0.25);
                v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
            }

            // compare the surface with the 8 neighbouring mesh points (inside this tile); a coarser
            // mesh (far tiles) spans more cells per step, so it may rise more before it is a cliff
            float cliff = abs(b) < 500.0 ? 0.0 : 1.0;
            float gs = _TileInfo.z > 0 ? _TileInfo.z : _CFGridStep;
            float jump = CLIFF_JUMP * max(1.0, gs * _CFAtlas.z);
            float2 st[8] = { float2(gs, 0), float2(-gs, 0), float2(0, gs), float2(0, -gs),
                             float2(gs, gs), float2(-gs, -gs), float2(gs, -gs), float2(-gs, gs) };
            [unroll] for (int k = 0; k < 8; k++)
            {
                float2 nt = tuv + st[k];
                if (any(nt < -0.01) || any(nt > 1.01)) continue;
                float2 bn = BedNearest2(nt);
                // On walls a gap beside a cell (past a face's top edge, below it) can't stretch
                // the mesh (gaps sit on the plane), and the pixels over it are clipped anyway, so
                // blood is drawn right up to the edge, meeting the pool spilling over it.
                if (abs(bn.y) > 500.0) { if (!wallT) cliff = 1.0; }
                else if (abs(bn.x - b) > jump) cliff = 1.0;
            }
            o.cliff = cliff;
            v.normal = float3(0, 1, 0);
            v.tangent = float4(1, 0, 0, 1);
        }

        // How strongly luminol sprayed here glows, 0..1: each sprayed spot fades in over half a
        // second, glows _CFLumi.w seconds, then fades over 10.
        float LuminolAt(float3 wpos)
        {
            int n = (int)_CFLumi.x;
            float g = 0;
            [loop] for (int i = 0; i < n; i++)
            {
                float4 sp = tex2Dlod(_CFLumiSpots, float4((i + 0.5) / 128.0, 0.5, 0, 0));
                float3 d = wpos - sp.xyz;
                float d2 = dot(d, d);
                if (d2 > 0.25) continue;
                float age = _CFLumi.y - sp.w;
                float life = saturate(age / 0.5) * (1.0 - saturate((age - _CFLumi.w) / 10.0));
                g += exp(-d2 / (2.0 * 0.16 * 0.16)) * life;
            }
            return saturate(g * 1.3);
        }

        // Serum: as an old pool's clot pulls together it pushes out clear, straw-yellow serum,
        // which gathers in a ring round the pool's edge. 0..1, how much of this point is serum:
        // looks a cell and a half and three cells out for pool that has sat long enough.
        float SerumAt(float2 tuv, float2 wp, float c, float edge)
        {
            if (_CFSerum.x <= 0 || OnWall() || c > edge * 4.0) return 0;
            float Rr = _CFAtlas.z;
            float2 cc = tuv * Rr;
            float best = 0;
            float reach = 0.6 + 0.4 * _CFSerum.x;
            // bare floor away from any pool (most of every tile) leaves after 4 looks
            if (c <= 0)
            {
                float far = 3.0 * reach, near = 0;
                near = max(near, Fetch(_CFShowTex, clamp(floor(cc + float2(far, 0)), 0.0, Rr - 1.0)).r);
                near = max(near, Fetch(_CFShowTex, clamp(floor(cc - float2(far, 0)), 0.0, Rr - 1.0)).r);
                near = max(near, Fetch(_CFShowTex, clamp(floor(cc + float2(0, far)), 0.0, Rr - 1.0)).r);
                near = max(near, Fetch(_CFShowTex, clamp(floor(cc - float2(0, far)), 0.0, Rr - 1.0)).r);
                near = max(near, Fetch(_CFShowTex, clamp(floor(cc + 0.5 * far), 0.0, Rr - 1.0)).r);
                if (near < 1e-5) return 0;
            }
            float ragged = 0.5 + 0.5 * Fbm(wp * 20.0 + 5.1);         // the outer edge wanders
            [unroll] for (int sr = 0; sr < 2; sr++)
            {
                float rad = (sr == 0 ? 1.5 : 3.0) * reach;
                [unroll] for (int si = 0; si < 8; si++)
                {
                    float a = si * 0.7854 + sr * 0.3927;
                    float2 q = clamp(floor(cc + float2(cos(a), sin(a)) * rad), 0.0, Rr - 1.0);
                    float dep = Fetch(_CFShowTex, q).r;
                    float old = saturate((Fetch(_CFStateTex, q).z - _CFSerum.y) / max(_CFSerum.z, 1.0));
                    best = max(best, old * saturate(dep / 2e-4) * (sr == 0 ? 1.0 : ragged));
                }
            }
            // inside the pool it gives way to the clot within a couple of outline depths
            return best * saturate(_CFSerum.x) * (1.0 - saturate((c - edge * 2.0) / (edge * 2.0)));
        }

        // inside portal i's opening (a rounded rectangle, + 3 cm, a few cm either side of its face)?
        float InPortal(float3 w, float4 P, float4 Rt, float4 U)
        {
            float3 d = w - P.xyz;
            float3 n = cross(Rt.xyz, U.xyz);
            float2 q = abs(float2(dot(d, Rt.xyz), dot(d, U.xyz))) - float2(P.w, Rt.w) + U.w;
            float sd = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - U.w;
            return (abs(dot(d, n)) < 0.08 && sd < 0.03) ? 1.0 : 0.0;
        }

        // ---------------------------------------------------------------- surface
        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 tuv = IN.tuv;
            bool wallT = OnWall();
            gRoomL = RoomLight(IN.worldPos);                       // (before any clip / branch: derivatives)
            float2 bed2 = BedNearest2(tuv);
            clip(500.0 - abs(bed2.y));
            clip(0.5 - IN.cliff);
            if (_CFPortals.x > 0.5)
            {
                float inP = InPortal(IN.worldPos, _CFPortP0, _CFPortR0, _CFPortU0);
                if (_CFPortals.x > 1.5) inP += InPortal(IN.worldPos, _CFPortP1, _CFPortR1, _CFPortU1);
                if (_CFPortals.x > 2.5) inP += InPortal(IN.worldPos, _CFPortP2, _CFPortR2, _CFPortU2);
                if (_CFPortals.x > 3.5) inP += InPortal(IN.worldPos, _CFPortP3, _CFPortR3, _CFPortU3);
                clip(0.5 - inP);
            }
            // safety net: never draw blood on a stretch of mesh tilted more than ~63 degrees from
            // its tile (floors: from level; walls: from the wall's plane)
            float3 gn = normalize(cross(ddy(IN.worldPos), ddx(IN.worldPos)));
            clip(abs(dot(gn, normalize(unity_ObjectToWorld._m01_m11_m21))) - 0.45);

            float4 s = Bilin(_CFStateTex, tuv);
            float2 sm = Bilin(_CFShowTex, tuv).rg;       // smoothed depth and residue: smooth outlines
            float c = sm.x;
            float stain = sm.y;
            float2 wp = PlanePos(IN.worldPos);
            float edge0 = EdgeAt(wp);                    // scalloped, splashy outline
            float edge = edge0 * (wallT ? WALL_EDGE : 1.0);
            // walls: a trail or a dried speck is only a cell or two wide, so its stain shows from
            // much less residue (it vanished before)
            float bloodShows = max(c - edge, stain - STAIN_EDGE * (edge0 / EDGE) * (wallT ? 0.3 : 1.0));
            float wallLiq = 1.0;                         // walls: 0 outside the liquid's own outline (residue only)
            float wallM = -1.0;
            float cellPx = _CFCell / max(length(fwidth(wp)), 1e-6);   // how many pixels a cell covers here
            if (wallT)
            {
                float2 ws = WallShape(tuv, wp, edge, cellPx);
                wallM = ws.x;
                bloodShows = max(ws.x, ws.y);
                wallLiq = saturate(ws.x / 1e-5 + 1.0);
            }
            float serumAmt = SerumAt(tuv, wp, c, edge);
            // luminol: glows where it was sprayed AND blood has ever been (mopped clean or not)
            float lumG = 0;
            if (_CFLumi.x > 0 && all(IN.worldPos > _CFLumiMin.xyz) && all(IN.worldPos < _CFLumiMax.xyz))
            {
                float tr = saturate(Bilin(_CFTraceTex, tuv).r / 0.03);   // (bare floor never had blood: skip)
                if (tr > 0.001) lumG = LuminolAt(IN.worldPos) * tr;
            }
            clip(max(bloodShows, max(serumAmt - 0.05, lumG - 0.03)));
            bool bloodHere = bloodShows > 0;
            float bed = bed2.x;

            float wet = saturate(c / WET_DEPTH) * wallLiq;
            float fresh01 = 1.0 - saturate(s.z / max(_CFFluid.w, 1.0));   // 1 = just spilled, 0 = clotted
            float var = _CFTint.z;

            // Clot skin: how much of the surface here has skinned over, and where it was torn
            // (the edge between skin and the wet blood showing through a tear)
            float skin = 0, tornEdge = 0;
            if (_CFSkinP.z > 0)
            {
                float tcs = 1.0 / _CFAtlas.z;
                skin = saturate(Bilin(_CFSkinTex, tuv).r * _CFSkinP.z) * wet;
                float sgx = Bilin(_CFSkinTex, tuv + float2(tcs, 0)).r - Bilin(_CFSkinTex, tuv - float2(tcs, 0)).r;
                float sgz = Bilin(_CFSkinTex, tuv + float2(0, tcs)).r - Bilin(_CFSkinTex, tuv - float2(0, tcs)).r;
                tornEdge = saturate(length(float2(sgx, sgz)) * 1.2) * wet * saturate(_CFSkinP.z);
            }

            // normal from the drawn surface (floor + rounded pool profile), one cell each way
            float tc = 1.0 / _CFAtlas.z;
            float cw = _CFCell;
            float Hc = SurfaceY(tuv, bed, edge, wp);
            float hl = SurfaceY(tuv - float2(tc, 0), Hc, edge, wp - float2(cw, 0));
            float hr = SurfaceY(tuv + float2(tc, 0), Hc, edge, wp + float2(cw, 0));
            float hd = SurfaceY(tuv - float2(0, tc), Hc, edge, wp - float2(0, cw));
            float hu = SurfaceY(tuv + float2(0, tc), Hc, edge, wp + float2(0, cw));
            float dx = clamp((hr - hl) / (2.0 * _CFCell), -2.0, 2.0);
            float dz = clamp((hu - hd) / (2.0 * _CFCell), -2.0, 2.0);

            // ripples from drops landing and things moving through the pool (visual only)
            float rg = 10.0 * _CFRipple.x * wet * (1.0 - 0.85 * skin) / (2.0 * _CFCell);   // a skin barely ripples
            // (0.6.3) slope held to ~25 degrees: a drop's hit is one cell, and its near-vertical kink
            // mirrored the far floor (orange squares and specks where streams landed in a pool)
            float2 wv = float2(Bilin(_CFWaveTex, tuv + float2(tc, 0)).x - Bilin(_CFWaveTex, tuv - float2(tc, 0)).x,
                               Bilin(_CFWaveTex, tuv + float2(0, tc)).x - Bilin(_CFWaveTex, tuv - float2(0, tc)).x) * rg;
            float wl = length(wv);
            wv *= min(1.0, lerp(0.35, 0.12, _CFRipple.z) / max(wl, 1e-5));   // (0.6.4) lower overall (was 0.45); jelly: low swells only
            dx += wv.x;
            dz += wv.y;

            // a very gentle, broad undulation on wet blood so reflections and glints drift across
            // it (kept small: a liquid's top is close to a mirror)
            float2 rp = wp * 12.0 + float2(0.6, 0.4) * _Time.y * 0.12 * fresh01;
            const float e = 0.35;
            float rx = Fbm(rp + float2(e, 0)) - Fbm(rp - float2(e, 0));
            float rz = Fbm(rp + float2(0, e)) - Fbm(rp - float2(0, e));
            float ripple = 0.017 * wet * var * (1.0 - skin) * (1.0 - 0.85 * _CFRipple.z);   // jelly holds still
            dx += rx * ripple;
            dz += rz * ripple;

            // (0.6.3) a fast splat leaves a one-cell spike in the depth: its sides (up to 63 degrees)
            // caught the room's reflection / light at a grazing angle and flared as white or orange
            // squares. A liquid's top settles flat, so the slope is held to ~31 degrees (rims stay round)
            // walls (0.6.3): the outline above is narrower than the blurred depth the height comes
            // from, so its edge would be flat: round it off like a liquid bead's (rising inward
            // over the first ~0.06 mm of margin), slope from the margin's gradient on the wall
            {
                float2 jx = ddx(wp), jy = ddy(wp);           // (derivatives outside any branch)
                float mx = ddx(wallM), my = ddy(wallM);
                float det = jx.x * jy.y - jx.y * jy.x;
                if (wallT && wallM > -1e-5 && abs(det) > 1e-14)
                {
                    float2 g = float2(jy.y * mx - jx.y * my, jx.x * my - jy.x * mx) / det;
                    float k = (WALL_THICK * _CFDepth.x / 6e-5) * exp(-max(wallM, 0.0) / 6e-5);
                    dx += g.x * k;
                    dz += g.y * k;
                }
            }

            float2 sl = float2(dx, dz);
            float sll = length(sl);
            sl *= min(1.0, 0.6 / max(sll, 1e-5));
            dx = sl.x;
            dz = sl.y;

            // Froth (oxygenated foam from lung and airway wounds): islands of foam heaped into
            // mounds (the mesh itself is raised there, see FrothHeight), made of ~2.5 mm and
            // ~8 mm bubbles. Bubbles are drawn with parallax, so their tops stand up from the
            // surface as you move, are domed so each catches its own glint, and are shaded dark
            // in the crevices between them.
            float froth = 0;
            float onBubble = 0, bubbleRim = 0, openLiquid = 1;
            if (_CFFrothLook.x > 0)
            {
                froth = FrothMask(wp, FrothAmount(tuv) * wet);
                if (froth > 0.001)
                {
                    // view direction across the floor (tangent frame: x = world x, y = world -z)
                    float3 vt = normalize(IN.viewDir);
                    float2 vw = float2(vt.x, -vt.y) / max(vt.z, 0.25);
                    // Two layers of separate round bubbles: scattered large ones (~3-5 mm across)
                    // and fewer small ones in some of the gaps; the taller one wins. Parallax:
                    // look again where the bubble's top would appear from this angle, so tops
                    // stand up off the surface.
                    float r1, r2;
                    float4 L = BubbleLayer(wp, 0.0085, 0.5 * froth + 0.1, 3.7, r1);
                    float4 Sm = BubbleLayer(wp, 0.004, 0.25 * froth, 9.1, r2);
                    float h0 = max(L.x, Sm.x);
                    float2 wpp = wp + vw * h0 * 0.9;
                    L = BubbleLayer(wpp, 0.0085, 0.5 * froth + 0.1, 3.7, r1);
                    Sm = BubbleLayer(wpp, 0.004, 0.25 * froth, 9.1, r2);
                    bool big = L.x >= Sm.x;
                    float4 B = big ? L : Sm;
                    bubbleRim = big ? r1 : r2;
                    onBubble = (B.x > 0 ? 1 : 0) * froth;
                    openLiquid = min(L.w, Sm.w);
                    // a sphere's slope: steep at its edge, flat on top
                    dx += B.y * onBubble;
                    dz += B.z * onBubble;
                }
            }

            // a skin wrinkles as it sets: fine, wandering ridges (~1-2 mm apart), strongest where
            // it is fully formed, and bunched up along the edge of a tear
            if (skin + tornEdge > 0.02)
            {
                float2 wq = wp * 110.0;
                float w0 = Wrinkle(wq), wxr = Wrinkle(wq + float2(0.25, 0)), wzr = Wrinkle(wq + float2(0, 0.25));
                float amt = 0.5 * skin + 0.7 * tornEdge;
                dx += (wxr - w0) * amt;
                dz += (wzr - w0) * amt;
            }

            float3 nW = normalize(float3(-dx, 1.0, -dz));
            // tangent frame of the mesh: T = +x, B = -z, N = +y
            o.Normal = normalize(float3(nW.x, -nW.z, nW.y));

            // colour: thin films are a brighter scarlet, deep pools a darker red, a little
            // darker as it oxidises; soft mottling and a few clots once it starts to clot
            float3 base = _CFColor.rgb;
            // arterial blood a brighter scarlet, venous a darker red (0.5.9; froth texture's g)
            if (_CFFrothLook.y > 0) base = Oxygenated(base, Bilin(_CFFrothTex, tuv).g, _CFFrothLook.y);
            float thinFilm = 1.0 - saturate(c / 0.0007);
            float deepness = saturate((c - 0.0012) / 0.003);
            // (thin films a brighter, still saturated red; leaning pink read as watery)
            float3 fresh = base * lerp(1.0, float3(1.25, 1.25, 1.2), thinFilm * var);
            fresh *= lerp(1.0, 0.78, deepness * var);

            // Darker further into a pool: light passes through less blood near the rim than in
            // the middle. How far inside this point is: how much of a ring of points around it at
            // ~2, ~5 and ~11 cm is also covered by pool. The rim keeps the base colour; the middle
            // of a big pool is a deep, dark red.
            float nearRim = 0;                           // 1 right at a pool's edge, 0 a few cm in
            {
                float Rr = _CFAtlas.z;
                float2 cc = tuv * Rr;
                float inside = 0, inside0 = 0;
                [unroll] for (int ring = 0; ring < 3; ring++)
                {
                    float rad = ring == 0 ? 2.5 : (ring == 1 ? 6.5 : 14.0);       // cells
                    [unroll] for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.0472 + ring * 0.5236;
                        float2 q = clamp(floor(cc + float2(cos(a), sin(a)) * rad), 0.0, Rr - 1.0);
                        // (walls' films are thin: at 0.4 mm the per-cell samples showed as shaded blocks)
                        float w = saturate(Fetch(_CFShowTex, q).r / (wallT ? 6e-5 : 4e-4));
                        inside += w;
                        if (ring == 0) inside0 += w;
                    }
                }
                // a long, even ramp from the rim inwards, and a gentler darkest
                float interior = saturate((inside / 18.0 - 0.15) / 0.85) * wet;
                // walls: a deep bead is as dark as a film's middle (small ones were left the base
                // colour, so beads stood out as bright red jelly dots)
                if (wallT) interior = max(interior, saturate(c / 0.0004) * wet);
                fresh *= lerp(1.0, 0.74, interior * saturate(var));
                nearRim = 1.0 - smoothstep(0.55, 1.0, inside0 / 6.0);
            }
            fresh *= lerp(1.0, 0.88, s.w);
            // walls (0.6.3): blood hanging on a wall has body: where it bulges (bead and run heads,
            // the rounded rims) the side facing up catches light and the underside, where it sags
            // and is thickest, goes darker, whatever the room's lights do (local z = up the wall)
            if (wallT)
            {
                float facing = clamp(-dz * 2.5, -1.0, 1.0) * wet;
                fresh *= 1.0 + (facing > 0 ? 0.22 : 0.3) * facing;
            }
            // skinned-over blood is duller and slightly browner; the torn skin's edge catches
            // a little more light, like a lifted flap
            fresh = lerp(fresh, Browned(fresh, float3(0.72, 0.58, 0.56)), skin);
            fresh *= 1.0 + 0.22 * tornEdge * skin;

            // A pool dries from its edge in: as it ages, a darker, browner, matte ring forms
            // round its rim while the middle stays wet and glossy (the "coffee ring" of real
            // blood pools).
            float rimDry = saturate(s.z / max(_CFFluid.w * 0.6, 1.0)) * nearRim * wet * saturate(var);
            fresh = lerp(fresh, Browned(fresh, float3(0.58, 0.5, 0.46)), 0.75 * rimDry);

            float mottle = Fbm(wp * 5.0 + 3.7);
            float speck = smoothstep(0.72, 0.86, Fbm(wp * 30.0 + 11.3)) * (1.0 - fresh01);
            float tone = lerp(1.0, lerp(0.93, 1.05, mottle) * (1.0 - 0.2 * speck), var);

            // stains stay a dark red like the game's own blood marks, darker as they build up
            float sk = saturate(stain / _CFLook.z);
            // (0.6.3) floors: thin stain is drawn see-through (dryA below), so it keeps the deep red
            // of a solid mark instead of the pale pink of the light end (pale AND see-through read as water)
            float3 dried = lerp(Browned(base, float3(0.75, 1.3, 1.0)), Browned(base, float3(0.4, 0.7, 0.5)), sk);
            // (a first try used the dark end: brown, which over a light floor at that opacity read as mauve)
            if (!wallT) dried = lerp(dried, base * 0.8, saturate((0.00004 - (stain - STAIN_EDGE)) / 0.00004));

            // the rounded rim catches a little more light, like the edge of a real pool
            float rim = 1.0 - saturate(Disp(c, edge) / max(_CFDepth.x, 1e-6));

            o.Albedo = lerp(dried, fresh, wet) * tone * _CFTint.x;
            o.Gloss = _CFTint.y * lerp(0.25, 1.0, wet) * lerp(1.0, 0.65, speck * var) * (1.0 + 0.35 * rim * wet)
                    * lerp(1.0, 0.35, rimDry)
                    * lerp(1.0, 0.25, skin);                    // a skin is satin, not a mirror
            if (wallT) o.Gloss *= lerp(0.5, 1.0, saturate(c / 0.00015));   // a thin film on a wall is duller than a bead

            // Mirror reflection of what is around the pool (bodies, walls, props), strongest at
            // low angles like any liquid; where nothing on screen is found, the room's reflection
            // (in the lighting) takes over.
            float3 nWorld = normalize(mul((float3x3)unity_ObjectToWorld, nW));
            float4 refl = ScreenReflection(IN.worldPos, nWorld);
            float3 toEye = normalize(_WorldSpaceCameraPos - IN.worldPos);
            float Fr = 0.02 + 0.98 * pow(1.0 - saturate(dot(nWorld, toEye)), 5.0);
            float reflW = min(Fr * 1.2, PEAK_REFL) * o.Gloss * _CFReflect.x * wet * refl.a;
            float3 mirrored = refl.rgb * reflW;
            o.Emission = mirrored / (1.0 + mirrored * PEAK_SOFT);       // same soft shoulder as the glints
            o.Specular = 1.0 - saturate(refl.a * _CFReflect.x * wet);     // the probe's share

            if (froth > 0.001)
            {
                // Each bubble is a thin film of oxygenated blood: you see the darker blood through
                // its middle and more film (a lighter pink) towards its rim. The liquid around the
                // bubbles takes a slight pink tint and a soft contact shadow at each bubble's foot.
                float3 frothCol = saturate(base * float3(1.9, 3.2, 2.9) + float3(0.10, 0.04, 0.05)) * _CFTint.x;
                float edgeLook = pow(1.0 - bubbleRim, 1.5);                 // 0 on top, 1 at the rim
                float3 bubbleCol = lerp(base * 1.15 * _CFTint.x, frothCol * 1.1, 0.25 + 0.75 * edgeLook);
                float3 between = lerp(o.Albedo, frothCol * 0.75, 0.35 * froth) * lerp(0.55, 1.0, openLiquid);
                o.Albedo = lerp(between, bubbleCol, onBubble);
                o.Gloss = lerp(o.Gloss, _CFTint.y * 1.8, onBubble);        // one sharp glint per bubble
            }
            // Blood is nearly opaque even when thin: only the very edge of a pool or smear (the
            // last fraction of a millimetre) lets a little of the floor through. (A stronger,
            // wider see-through made it look like red-tinted water.) Wall films stay solid.
            // (0.6.4: owner: liquid blood shouldn't be see-through, only smears: floors 0.8 -> 0.95)
            float film = lerp(0.95, 1.0, saturate(c / 0.00025));
            // (0.6.3) dried stain on floors shows through by how thin it is: faint drag marks and a
            // trail's soft edge are see-through, built-up stain solid (it was ~0.92 however thin)
            float dryA = wallT ? 1.0 : lerp(0.45, 1.0, saturate((stain - STAIN_EDGE) / 0.00004));
            float see = lerp((wallT ? 0.96 : 0.92) * dryA, film, wet);
            if (froth > 0.001) see = lerp(see, 1.0, froth);
            o.Alpha = saturate(_CFTint.w) * see;

            // serum: clear straw-yellow plasma, faintly pink next to the clot, glossy and wet
            if (serumAmt > 0.001)
            {
                float3 sc = lerp(float3(0.80, 0.60, 0.24), float3(0.74, 0.40, 0.24), 0.5 * saturate(c / max(edge * 2.0, 1e-7))) * _CFTint.x;
                if (bloodHere)
                {
                    o.Albedo = lerp(o.Albedo, o.Albedo * 0.5 + sc * 0.35, 0.6 * serumAmt);
                    o.Gloss = max(o.Gloss, _CFTint.y * 0.8 * serumAmt);
                }
                else
                {
                    o.Albedo = sc;
                    o.Gloss = _CFTint.y * 0.9;
                    o.Emission = 0;
                    o.Specular = 1;
                    o.Alpha = saturate(_CFTint.w) * 0.5 * saturate(serumAmt * 1.5);
                }
            }

            // luminol: a grainy blue glow; on its own (blood long gone) the floor shows through it
            if (lumG > 0.001)
            {
                float grain = lerp(0.55, 1.15, Fbm(wp * 55.0 + _CFLumi.y * 0.4));
                float3 glow = float3(0.25, 0.6, 1.0) * lumG * grain * _CFLumi.z * 1.6;
                if (bloodHere || serumAmt > 0.05) o.Emission += glow;
                else
                {
                    o.Albedo = 0;
                    o.Gloss = 0;
                    o.Emission = glow;
                    o.Specular = 1;
                    o.Alpha = saturate(lumG * grain) * 0.9;
                }
            }
            // neighbouring tiles overlap by half a cell so no seam shows; where blood is see-through
            // that strip would be drawn twice (a faint line), so there each tile stops at its edge
            if (o.Alpha < 0.999) clip(0.0005 - max(max(-tuv.x, -tuv.y), max(tuv.x - 1.0, tuv.y - 1.0)));
        }
        ENDCG
    }
    FallBack Off
}
