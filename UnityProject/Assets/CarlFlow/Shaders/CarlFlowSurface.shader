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
        // (170) walls are drawn twice: solid first, then (_SoftPass 1, no depth, one queue later) the soft pixel round their outlines
        [HideInInspector] _SoftPass ("Soft outlines only", Float) = 0
        [HideInInspector] _ZWr ("Writes depth", Float) = 1
        // (the soft pass a hair farther back: the card leaves it out wherever the blood itself has been drawn. +2.3 ms on a wall full of it without)
        [HideInInspector] _Off ("Depth offset", Float) = -2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+20" "DisableBatching"="True" }
        Offset [_Off], [_Off]
        // fades with CARL Blood Colors' opacity slider (alpha = _CFTint.w; 1 = solid, as before)
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite [_ZWr]

        // the screen as drawn so far (everything but the pools), for mirror reflections
        GrabPass { "_CFGrab" }

        CGPROGRAM
        // (no addshadow: a 3 mm film casts no shadow worth drawing, and its shadow-caster pass put
        // every tile's full mesh through the camera's depth pre-pass a second time each frame)
        #pragma surface surf Blood vertex:vert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap keepalpha
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        float _SoftPass;
        sampler2D _CFStateTex;   // x = depth, y = stain, z = age, w = oxidation
        sampler2D _CFBedTex;     // r = surface height per cell (> 500 blocked, < -500 drop-off), g = wall offset
        sampler2D _CFShowTex;    // smoothed depth (r) and residue (g), for drawing
        sampler2D _CFWaveTex;    // visual ripples: x = surface offset (m)
        float4 _CFRipple;        // x = ripple strength, y = edge detail, z = jelly (0 real blood .. 1 thickest)
        sampler2D _CFFrothTex;   // froth (oxygenated foam) fraction of the liquid
        sampler2D _CFSkinTex;    // clot skin over the liquid, 0..1
        float4 _CFSkinP;         // z = clot skin strength (0 = off)
        sampler2D _CFWaterShow;  // rinse water: x = depth (m), y = blood in it (m), smoothed (only on tiles with _TileInfo.w = 1)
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
        float4 _CFReal;          // (126) x = drying rings on dried stains (floors), y = clots in big pools
        float4 _CFAbsorb;        // (121) floors coloured by thickness: x = on (0 = the old look), y = soaked up per mm, z = mm in which the colours the blood lacks go, w = most of the floor showing
        float  _CFCell;          // cell size in metres
        // per patch (0.6.4 perf: instanced, so the patches with the same mesh go in one draw call)
        UNITY_INSTANCING_BUFFER_START(Tile)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TileRect)   // xy = atlas uv of the tile's first texel corner, zw = atlas uv size of a tile
            UNITY_DEFINE_INSTANCED_PROP(float4, _TileMove)   // (162) xyz = how far it has been carried since its surface was scanned (the lift's car, its doors)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TileInfo)   // x = 1 on a wall tile: the mesh stands in the wall's plane (local x along the wall, y out of it, z up it)
        UNITY_INSTANCING_BUFFER_END(Tile)
        #define TILE_RECT UNITY_ACCESS_INSTANCED_PROP(Tile, _TileRect)
        #define TILE_MOVE UNITY_ACCESS_INSTANCED_PROP(Tile, _TileMove).xyz
        #define TILE_INFO UNITY_ACCESS_INSTANCED_PROP(Tile, _TileInfo)
                                 // y = 1 on a ceiling tile, z = spacing of this tile's mesh points in tile uv (coarser far away; 0 = _CFGridStep)
                                 // w = 1 while rinse water lies on it or beside it
        float  _Lift;
        float  _CFGridStep;      // spacing of the full-detail tile mesh's points in tile uv

        #define PEAK_REFL 0.45   // most of the surroundings a wet pool mirrors (was 0.65: too bright)
        #define PEAK_SOFT 0.8    // how hard the brightest highlights are held down (0 = not at all)
        #define WALL_THICK 0.6   // films on walls are drawn this much thinner than PoolThickness
        #define WALL_ROUND 0.0110    // (165) how high a run's rounded edge rises (m) ...
        #define WALL_ROUND_M 0.00020 // ... over this much depth of blood past its outline
        #define WALL_GLINT 1.6       // (165) how bright the line of light on a run is
        #define WALL_BUMP 0.10   // (98) most slope a swell inside wall blood is drawn with (deep spots in a film drew as pale rings)
        #define FLOOR_FLAT 0.5   // pools on floors too: a few mm with a short steep edge (at the full 5-9 mm, rounded, they read as jelly)
        #define WALL_EDGE 1.0    // outline threshold on walls (higher made small drops vanish)
        #define WALL_FROTH 0.6   // froth on walls clings in a flatter layer than heaps on floors

        bool OnWall() { return TILE_INFO.x > 0.5; }

        #define CARLFLOW_ROOM_SHADOWS                       // this pass has the sun's screen-space shadows
        #include "CarlFlowFire.cginc"
            #include "CarlFlowSoak.cginc"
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
            // (0.6.4 perf: only near pools, so the camera's depth texture can be off for the far ones: MirrorNear)
            float3 V = wpos - _WorldSpaceCameraPos;
            float far = saturate((8.0 - length(V)) / 2.5);
            if (far <= 0) return 0;
            V = normalize(V);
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
            float sure = e.x * e.y * (1.0 - saturate(hi / 4.0)) * far;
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
        struct Input { float2 tuv; float cliff; float3 worldPos; float3 viewDir; float heat; float soak; float fuel; };

        #define FLOOR_PULL 0.008   // m, floor blood moved towards the eye (depth only), see vert
        #define CLIFF_JUMP 0.015  // per mesh point (~1 cell): steeper than ~63 degrees
        #define EDGE 1.0e-5        // smoothed depth at a pool's outline
        #define STAIN_EDGE 1.6e-5  // smoothed residue at a trail's outline (~40 % of a wetted cell)
        #define WET_DEPTH 3e-5     // below this smoothed depth it shades as residue, not liquid

        // ---------------------------------------------------------------- sampling
        float4 Fetch(sampler2D t, float2 cell)
        {
            return tex2Dlod(t, float4(TILE_RECT.xy + (cell + 0.5) * _CFAtlas.y, 0, 0));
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
            if (TILE_INFO.y < 0.5) return 0;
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
        // (127) one layer of bubbles in boiling blood: each cell (cellM) holds one at a time, which swells over its life and bursts.
        // k (0..1): how many cells have one. x = on a bubble, yz = its dome's slope (a low dome: dh/dx = 2 x offset / radius x 0.35)
        // (127) charred blood's crust cracks into plates: distance to the nearest crack (cells 1/q m)
        float Craze(float2 q)
        {
            float2 i = floor(q), f = frac(q);
            float d1 = 8.0, d2 = 8.0;
            [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 g = float2(x, y);
                    float2 r = g + Hash22(i + g + 5.3) * 0.85 - f;
                    float d = dot(r, r);
                    d2 = d < d1 ? d1 : min(d2, d);
                    d1 = min(d1, d);
                }
            return sqrt(d2) - sqrt(d1);
        }

        // (128) branchless (four layers of it now: FXC chokes on early returns inside branches)
        float3 Boil(float2 wp, float cellM, float rate, float k)
        {
            float2 q = wp / cellM;
            float2 i = floor(q), f = q - i;
            float2 hh = Hash22(i + 17.0);
            float on = step(hh.x * 0.7 + hh.y * 0.3, k * 1.15);
            float life = frac(_Time.y * rate * (0.7 + 0.6 * hh.x) + hh.y * 7.0);
            float r = 0.44 * sqrt(life) * step(life, 0.9);
            float2 d = f - (0.5 + (hh - 0.5) * 0.2);
            float inside = on * step(dot(d, d), r * r) * step(1e-3, r);
            return inside * float3(1.0, -d / max(r, 1e-3));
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
        #define WALL_STAIN_MIN 0.000007   // (165) and never where there is less than this (m): a smear's thin side was cut into crumbs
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
        // (165) the slopes of the same two curves, so the outline's own slope (gL, gR: per metre across and up the wall) comes out of the same reads
        float4 DBSW(float t) { float u = 1.0 - t; return float4(-0.5 * u * u, 1.5 * t * t - 2.0 * t, -1.5 * t * t + t + 0.5, 0.5 * t * t); }
        float4 DCRW(float t) { return float4(-1.5 * t * t + 2.0 * t - 0.5, 4.5 * t * t - 5.0 * t, -4.5 * t * t + 4.0 * t + 0.5, 1.5 * t * t - t); }
        // (165) how long the blood here has been there (x = seconds wet, y = oxidation): of the cells round it that hold any, by how much. Bare
        // cells beside a run count from nothing, and drew its edge as fresh as the day it was made
        float2 WallAge(float2 tuv)
        {
            float R = _CFAtlas.z;
            float2 cc = clamp(tuv * R - 0.5, 0.0, R - 1.0);
            float2 i0 = floor(cc), f = cc - i0;
            float2 a = 0;
            float w = 0;
            [unroll] for (int k = 0; k < 20; k++)                   // (5 across, 4 up: what is drawn reaches a cell or two past the blood's cells)
            {
                float2 o = float2(k % 5 - 2, k / 5 - 1);
                float4 s = Fetch(_CFStateTex, clamp(i0 + o, 0.0, R - 1.0));
                float2 dq = o - f;
                float g = exp(-dot(dq, dq) * 0.9) * min(s.x + s.y, 1e-4);
                a += s.zw * g;
                w += g;
            }
            return a / max(w, 1e-12);
        }
        float2 WallShape(float2 tuv, float2 wp, float edge, float cellPx, out float2 gL, out float2 gR)
        {
            float R = _CFAtlas.z;
            float2 cc = tuv * R - 0.5;
            // runs are straight down the cells: drawn wandering a little (0 at the patch's edges, so they meet there)
            float2 inP = saturate(min(cc, R - 1.0 - cc) / 5.0);
            cc.x += 1.7 * (VNoise(float2(wp.x * 5.0, wp.y * 9.0) + 3.1) - 0.5 + 0.35 * (VNoise(float2(wp.x * 9.0, wp.y * 26.0) + 8.3) - 0.5)) * inP.x * inP.y;
            cc = clamp(cc, 0.0, R - 1.0);
            float2 i0 = floor(cc), f = cc - i0;
            gL = 0; gR = 0;
            float liq = -1.0, res = -1.0;
            // (bare wall, most of a patch: nothing in the four cells round it = no outline here either; the other reads are skipped)
            float4 mid = Fetch(_CFShowTex, i0) + Fetch(_CFShowTex, min(i0 + float2(1, 0), R - 1.0)) + Fetch(_CFShowTex, min(i0 + float2(0, 1), R - 1.0)) + Fetch(_CFShowTex, min(i0 + 1.0, R - 1.0));
            [branch] if (mid.x + mid.y > 1e-8)
            {
            float4 wx = CRW(f.x), wz = CRW(f.y), bx = BSW(f.x), bz = BSW(f.y);
            float4 dwx = DCRW(f.x), dwz = DCRW(f.y), dbx = DBSW(f.x), dbz = DBSW(f.y);
            float2 dpkx = 0, dpkz = 0;
            float2 sum = 0, pk = 0;
            [unroll] for (int j = 0; j < 4; j++)
            {
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float2 v = Fetch(_CFShowTex, clamp(i0 + float2(i - 1, j - 1), 0.0, R - 1.0)).xy;
                    sum.x += wx[i] * lerp(bz[j], wz[j], 0.45) * v.x;      // (smoother up and down: a run had a knot per cell)
                    sum.y += lerp(bx[i], wx[i], 0.75) * lerp(bz[j], wz[j], 0.75) * v.y;  // (the dried film a little smoother: pinholes)
                    pk += bx[i] * bz[j] * v;
                    gL += float2(dwx[i] * lerp(bz[j], wz[j], 0.45), wx[i] * lerp(dbz[j], dwz[j], 0.45)) * v.x;
                    gR += float2(lerp(dbx[i], dwx[i], 0.75) * lerp(bz[j], wz[j], 0.75), lerp(bx[i], wx[i], 0.75) * lerp(dbz[j], dwz[j], 0.75)) * v.y;
                    dpkx += dbx[i] * bz[j] * v;
                    dpkz += bx[i] * dbz[j] * v;
                }
            }
            // (166: not held to 0 or more: just past a run the sum dips under it, and held there that whole dip counted as the outline)
            // (0.6.4: the cut eased off from 6 pixels a cell down: from two metres away a smear kept its full,
            // fat outline however much had run out of it, and only thinned right in front of the eye)
            float near = saturate((cellPx - 0.6) / 0.8);
            float wob = lerp(0.85, 1.15, VNoise(wp * float2(75.0, 22.0) + 2.7)) * near;      // a little unevenness in the outline
            edge = EDGE;                                       // (165: not the floors' scallops: along a run they were a ripple)
            liq = sum.x - max(edge, min(WALL_REL * pk.x, WALL_REL_CAP) * wob);
            res = sum.y - max(WALL_STAIN_MIN, min(WALL_STAIN_REL * pk.y, WALL_STAIN_CAP) * wob);
            if (WALL_REL * pk.x < WALL_REL_CAP && WALL_REL * pk.x * wob > edge) gL -= WALL_REL * wob * float2(dpkx.x, dpkz.x);
            if (WALL_STAIN_REL * pk.y < WALL_STAIN_CAP) gR -= WALL_STAIN_REL * wob * float2(dpkx.y, dpkz.y);
            // (166) outside it, only where the way to more margin is the way to the blood: the dip's far side rises again, away from it, and that drew a
            // second, dotted outline a few pixels off every run's end
            // (and not where there is next to no blood: its thinnest tail, level with the least that is drawn, counted as "a pixel from the outline" all along)
            if (WALL_REL * pk.x < edge * 1.6) gL = 0.0;
            if (liq < 0.0 && dot(gL, float2(dpkx.x, dpkz.x)) <= 0.0) gL = 0.0;
            if (res < 0.0 && dot(gR, float2(dpkx.y, dpkz.y)) <= 0.0) gR = 0.0;
            gL /= _CFCell;
            gR /= _CFCell;
            }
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
            float y = b + Disp(cv, edge) * (wallT ? WALL_THICK : FLOOR_FLAT) + Bead(cv);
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

            // sharp wet glint on top (a wide soft one, pow 20, lay over the red as a pink haze, like on jelly or plastic)
            half nh = saturate(dot(n, normalize(L + viewDir)));
            // (walls: the softer one: runs a cm wide caught the sharp one in single bright pixels along their edges)
            spec += Lc * (OnWall() ? pow(nh, 120.0) * 0.55 + pow(nh, 20.0) * 0.06 : pow(nh, 300.0) * 0.85 + pow(nh, 60.0) * 0.03) * s.Gloss;

            // soft shoulder: faint sheen is kept as it is, the brightest highlights are held down
            // (at full strength they burnt to a pinkish white on the red)
            c.rgb += spec / (1.0 + spec * PEAK_SOFT);

            c.a = s.Alpha;
            return c;
        }

        inline void LightingBlood_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(OnWall() ? 0.93 : 0.97, data.worldViewDir, s.Normal, half3(0.02, 0.02, 0.02));
            gi = UnityGlobalIllumination(data, 1.0, s.Normal, g);
        }

        // ---------------------------------------------------------------- geometry
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float2 tuv = v.texcoord.xy;
            o.tuv = tuv;
            o.heat = _CFHeatK.x > 0.5 ? HeatAt(mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz) * _CFHeatK.y : 0.0;   // (127) fires near it
            o.fuel = _CFFuelK.x > 0.5 ? FuelAt(mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz) : 0.0;   // (133) spilt fuel (CarlFlowFire.cginc)
            bool wallT = OnWall();
            float b = BedSmooth(tuv);
            // floors: heights are world heights; walls: distances out of the tile's plane (local y)
            float objY = wallT ? 0.0 : unity_ObjectToWorld._m13;
            // (128) the kind of floor (CarlFlowSoak.cginc); (181) at the floor's own height, not the patch's: a bench and the snow round it are one patch
            float3 onF = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
            if (!wallT && abs(b) < 500.0) onF.y = b + TILE_MOVE.y;
            o.soak = _CFSoakK.x > 0.5 ? SoakAt(onF) : 0.0;
            float inSnow = 0.0;
            float2 wpv = PlanePos(mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz - TILE_MOVE);
            float y = objY;
            if (abs(b) < 500.0)
            {
                float cv = Bilin(_CFShowTex, tuv).r;
                float dsp = 0;
                // (bare floor, the most of every tile: no blood to lift, skip the edge noise)
                if (cv > 0)
                {
                    dsp = Disp(cv, EdgeAt(wpv) * (wallT ? WALL_EDGE : 1.0)) * (wallT ? WALL_THICK : FLOOR_FLAT) + Bead(cv);
                    // froth heaps up into mounds on top of the blood
                    if (_CFFrothLook.x > 0) dsp += FrothHeight(wpv, FrothAmount(tuv) * saturate(cv / WET_DEPTH)) * (wallT ? WALL_FROTH : 1.0);
                }
                y = b + dsp + _Lift + (wallT ? 0.0 : TILE_MOVE.y);
                // (181) blood on snow goes down with the snow that is pressed in under it
                if (!wallT && _CFSnowDeepK > 0.5)
                {
                    float2 td = SnowTopDeep(onF.xz);
                    if (abs(onF.y - td.x) < 0.10 && td.y > 0.004) { float dn = SnowDown(onF.xz, td.y); y -= dn; inSnow = saturate(abs(dn) * 12.0); }
                }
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
                wp += toEye / max(dist, 1e-4) * min(FLOOR_PULL + 0.035 * inSnow, dist * 0.25);
                v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
            }

            // compare the surface with the 8 neighbouring mesh points (inside this tile); a coarser
            // mesh (far tiles) spans more cells per step, so it may rise more before it is a cliff
            float cliff = abs(b) < 500.0 ? 0.0 : 1.0;
            float gs = TILE_INFO.z > 0 ? TILE_INFO.z : _CFGridStep;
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

        // luminol's light here: a grainy blue
        float3 LuminolGlow(float2 wp, float lumG, out float grain)
        {
            grain = lerp(0.55, 1.15, Fbm(wp * 55.0 + _CFLumi.y * 0.4));
            return float3(0.25, 0.6, 1.0) * lumG * grain * _CFLumi.z * 1.6;
        }

        // ---------------------------------------------------------------- rinse water
        // A clear liquid of its own on top of everything (FlowCore.Rinse.cs). What lies under it
        // shows through, a little darker, bent by its surface and stained by the blood it has taken
        // up; its top mirrors the room and catches the light. None of it follows the blood's
        // settings (thickness, opacity, shine, ripples), only the blood's colour.
        #define WATER_FADE 2.5e-5    // it fades in over this much depth from its outline (m)
        float2 WaterAt(float2 tuv) { return Bilin(_CFWaterShow, tuv).xy; }
        float WaterRise(float w, float edge) { return 0.0018 * (1.0 - exp(-max(w - edge, 0.0) / 0.00025)); }

        struct WaterLook
        {
            float3 through;    // how much of each colour of what is under it comes through
            float3 own;        // the light its own blood gives back
            float body;        // the same as one number, for drawing it over blood
            float3 shine;      // what it mirrors, and its glints
            float3 under;      // world position of the floor seen through it here
        };

        WaterLook LookOfWater(float2 tuv, float2 wp, float3 wpos, float2 wat, float edge, float fuel)
        {
            bool wallT = OnWall();
            float tc = 1.0 / _CFAtlas.z;
            float2 ex = float2(tc, 0), ez = float2(0, tc);
            float2 g = float2(WaterRise(WaterAt(tuv + ex).x, edge) - WaterRise(WaterAt(tuv - ex).x, edge),
                              WaterRise(WaterAt(tuv + ez).x, edge) - WaterRise(WaterAt(tuv - ez).x, edge)) / (2.0 * _CFCell);
            // ripples where drops hit it, and a faint shimmer (running down, on walls)
            float2 rp = float2(Bilin(_CFWaveTex, tuv + ex).x - Bilin(_CFWaveTex, tuv - ex).x,
                               Bilin(_CFWaveTex, tuv + ez).x - Bilin(_CFWaveTex, tuv - ez).x) * (12.0 / (2.0 * _CFCell));
            rp *= min(1.0, 0.25 / max(length(rp), 1e-5));
            float2 np = wallT ? wp * float2(70.0, 16.0) + float2(0, _Time.y * 4.0) : wp * 24.0 + float2(0.5, 0.35) * _Time.y;
            float2 sh = float2(VNoise(np + float2(0.6, 0)) - VNoise(np - float2(0.6, 0)), VNoise(np + float2(0, 0.6)) - VNoise(np - float2(0, 0.6)));
            g += rp + sh * (wallT ? 0.10 : 0.03);
            g *= min(1.0, 0.6 / max(length(g), 1e-5));
            float3 side = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
            float3 n = normalize(mul((float3x3)unity_ObjectToWorld, normalize(float3(-g.x, 1.0, -g.y))));

            WaterLook l;
            float3 eye = normalize(_WorldSpaceCameraPos - wpos);
            float F = 0.02 + 0.98 * pow(1.0 - saturate(dot(n, eye)), 5.0);
            float4 scr = ScreenReflection(wpos, n);
            float3 room = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflect(-eye, n), 1.0), unity_SpecCube0_HDR) * gRoomL;
            float3 mir = lerp(room, scr.rgb, scr.a * saturate(_CFReflect.x * 3.0)) * min(F * 1.6, 0.65);

            float3 amb = max(ShadeSH9(float4(n, 1.0)), 0.0);
            float3 L = _WorldSpaceLightPos0.xyz, Lc = _LightColor0.rgb;
            if (dot(Lc, float3(0.3, 0.59, 0.11)) < 0.01) { L = float3(0.25, 1.0, 0.35); Lc = amb * 1.2 + 0.1; }   // as LightingBlood
            float nh = saturate(dot(n, normalize(normalize(L) + eye)));
            mir += Lc * gRoomL * (pow(nh, 300.0) * 1.2 + pow(nh, 40.0) * 0.07);
            l.shine = mir / (1.0 + mir * 0.5);

            // wet things look darker, most at the film's rim, where it is steep
            float rim = exp(-max(wat.x - edge, 0.0) / 0.00012);
            float dark = 0.09 + 0.13 * rim;
            float red = 1.0 - exp(-wat.y / 6e-5);
            float3 hue = _CFColor.rgb / max(max(_CFColor.r, max(_CFColor.g, _CFColor.b)), 1e-3);
            l.through = (1.0 - dark) * exp(-wat.y / 5e-5 * lerp(1.0, 0.1, hue)) * (1.0 - 0.35 * red);
            float3 lit = _CFColor.rgb * (0.75 + 0.25 * saturate(dot(amb, float3(0.3, 0.59, 0.11)))) * gRoomL;
            l.own = lit * 0.35 * red;
            // (133) gasoline: amber, the blues soaked up, an oily sheen of colours drifting over it
            fuel = saturate(fuel) * (1.0 - red);
            l.through *= lerp(float3(1, 1, 1), float3(0.98, 0.78, 0.34), fuel);
            float3 amberL = float3(0.55, 0.38, 0.08) * (0.6 + 0.4 * saturate(dot(amb, float3(0.3, 0.59, 0.11)))) * gRoomL;
            l.own += amberL * 0.10 * fuel;
            float film = VNoise(wp * 9.0 + float2(_Time.y * 0.05, 0)) * 2.0 + VNoise(wp * 23.0) * 0.6;
            float3 irid = 0.5 + 0.5 * cos(6.2832 * (film + float3(0.0, 0.33, 0.67)));
            l.shine += irid * fuel * (0.03 + 0.10 * F);
            l.body = 1.0 - (1.0 - dark) * (1.0 - red);
            l.under = wpos - (n - side * dot(n, side)) * 0.02;
            return l;
        }

        // ---------------------------------------------------------------- surface
        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 tuv = IN.tuv;
            bool wallT = OnWall();
            // the room's light needs this pixel's derivatives (taken here, outside any branch), but
            // its 13 screen reads run below, only for pixels that draw (0.6.4 perf: they ran for
            // all, and most of every tile is bare floor thrown away by the clips)
            float3 roomDu = ddx(IN.worldPos), roomDv = ddy(IN.worldPos);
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

            float2 sm = Bilin(_CFShowTex, tuv).rg;       // smoothed depth and residue: smooth outlines
            float c = sm.x;
            float stain = sm.y;
            float2 wp = PlanePos(IN.worldPos - TILE_MOVE);
            float cellPx = _CFCell / max(length(fwidth(wp)), 1e-6);   // how many pixels a cell covers here
            // bare floor, most of nearly every tile (0.6.4 perf): out before any of the rest
            float bare = (wallT || c + stain > 1e-7 || TILE_INFO.w > 0.5 || _CFLumi.x > 0) ? 1.0 : SerumAt(tuv, wp, 0, EDGE) - 0.05;
            clip(bare);
            [branch] if (bare < 0) return;
            float4 s = Bilin(_CFStateTex, tuv);
            float edge0 = EdgeAt(wp);                    // scalloped, splashy outline
            float edge = edge0 * (wallT ? WALL_EDGE : 1.0);
            // walls: a trail or a dried speck is only a cell or two wide, so its stain shows from
            // much less residue (it vanished before)
            float bloodShows = max(c - edge, stain - STAIN_EDGE * (edge0 / EDGE) * (wallT ? 0.3 : 1.0));
            float wallLiq = 1.0;                         // walls: 0 outside the liquid's own outline (residue only)
            float wallM = -1.0, wallR = -1.0, wallAA = 1.0;
            float2 wallGL = 0, wallGR = 0;
            if (wallT)
            {
                float2 ws = WallShape(tuv, wp, edge, cellPx, wallGL, wallGR);
                wallM = ws.x;
                wallR = ws.y;
                // (165) the outline is smoothed over ONE pixel, outside it: the blood itself stays solid to its edge (smoothed inwards, from afar
                // wall showed through along it: the white line of item 53), and what is in that pixel is drawn as the blood beside it
                float mPx = _CFCell / max(cellPx, 1e-4);
                float onL = saturate(1.0 + ws.x / max(length(wallGL) * mPx, 1e-8));
                float onR = saturate(1.0 + ws.y / max(length(wallGR) * mPx, 1e-8));
                wallAA = max(onL, onR);
                // (170) that pixel is drawn afterwards, without depth: where two patches lie on one wall (a sign on it, a corner) the first one's
                // kept the blood behind it from being drawn, and the wall came through as a thin pale line wherever it is brightly lit (owner)
                bloodShows = wallAA > 0.02 && ((wallAA < 0.998) == (_SoftPass > 0.5)) ? max(max(ws.x, ws.y), 1e-9) : -1.0;
                wallLiq = onR > 0.0 ? onL : step(1e-6, onL);
            }
            float serumAmt = SerumAt(tuv, wp, c, edge);
            // luminol: glows where it was sprayed AND blood has ever been (mopped clean or not)
            float lumG = 0;
            if (_CFLumi.x > 0 && all(IN.worldPos > _CFLumiMin.xyz) && all(IN.worldPos < _CFLumiMax.xyz))
            {
                float tr = saturate(Bilin(_CFTraceTex, tuv).r / 0.03);   // (bare floor never had blood: skip)
                if (tr > 0.001) lumG = LuminolAt(IN.worldPos) * tr;
            }
            float2 wat = 0;                                   // rinse water: depth, blood in it
            float watEdge = 0, watM = -1.0;
            [branch] if (TILE_INFO.w > 0.5)
            {
                wat = WaterAt(tuv);
                watEdge = 1.2e-5 * lerp(0.6, 2.4, VNoise(wp * 60.0 + 13.0));
                watM = wat.x - watEdge;
            }
            float keep = max(max(bloodShows, watM), max(serumAmt - 0.05, lumG - 0.03));
            if (_SoftPass > 0.5) keep = bloodShows;
            clip(keep);
            [branch] if (keep < 0) return;                    // (clip alone doesn't stop the rest running)
            gRoomL = RoomLightD(IN.worldPos, roomDu, roomDv, wallT);
            bool bloodHere = bloodShows > 0;
            // water and nothing else: the floor seen through it (from the screen as drawn before the
            // pools), so none of the blood's shading below runs
            [branch] if (watM > 0 && !bloodHere && serumAmt <= 0.05)
            {
                WaterLook wl = LookOfWater(tuv, wp, IN.worldPos, wat, watEdge, IN.fuel);
                float4 gp = ComputeGrabScreenPos(mul(UNITY_MATRIX_VP, float4(wl.under, 1.0)));
                float3 under = tex2Dlod(_CFGrab, float4(gp.xy / max(gp.w, 1e-5), 0, 0)).rgb;
                float grain = 0;
                o.Normal = float3(0, 0, 1);
                o.Albedo = 0;
                o.Gloss = 0;
                o.Specular = 1;
                o.Emission = under * wl.through + wl.own + wl.shine + (lumG > 0.001 ? LuminolGlow(wp, lumG, grain) : 0);
                o.Alpha = saturate(watM / WATER_FADE);
                if (o.Alpha < 0.999) clip(0.0005 - max(max(-tuv.x, -tuv.y), max(tuv.x - 1.0, tuv.y - 1.0)));
                return;
            }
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

            // (126) clots: big fresh pools gather dark, glossy lumps of clotted blood as they age (owner picked "clots in big pools").
            // A warped noise fixed on the floor, a lump where it is high; more of them as the pool ages, only where the blood stands
            // over ~1 mm. Raised ~1.2 mm (their slope goes into the normal below), dark and glossy; once the pool has dried they
            // stay as darker spots where its stain is thick
            float clotW = 0, clotDry = 0;
            float2 clotG = 0;
            [branch] if (!wallT && _CFReal.y > 0 && (c - edge > 0.0005 || stain > 0.45 * _CFLook.z))
            {
                float2 cq = wp * 15.0 + (float2(Fbm(wp * 5.0 + 41.0), Fbm(wp * 5.0 + 7.3)) - 0.5) * 2.2;
                const float ce = 0.08;
                float n0 = Fbm(cq + 19.3), nx = Fbm(cq + float2(ce, 0) + 19.3), nz = Fbm(cq + float2(0, ce) + 19.3);
                float aged = lerp(0.4, 1.0, smoothstep(0.1, 0.75, 1.0 - fresh01));
                float thr = lerp(0.70, 0.54, saturate(_CFReal.y * 0.7) * aged);
                float m = smoothstep(thr, thr + 0.10, n0);
                float dm = (smoothstep(thr, thr + 0.10, n0 + 0.035) - smoothstep(thr, thr + 0.10, n0 - 0.035)) / 0.07;
                float deep = smoothstep(0.0005, 0.0016, c - edge) * wet;
                clotW = m * deep;
                clotG = float2(nx - n0, nz - n0) / ce * 15.0 * dm * deep * 0.0016;
                clotDry = m * smoothstep(0.45, 0.9, saturate(stain / _CFLook.z)) * (1.0 - wet) * saturate(_CFReal.y);
            }

            // (127) blood in fire (FlowCore.FireBlood.cs): it boils where a fire is (bubbles swelling and bursting all over it, more the
            // hotter) while there is liquid; cooked dark brown, and charred black once boiled dry (the sim's oxidation past 1)
            float cookK = wallT ? 0.0 : saturate((s.w - 1.0) / 0.3);
            float charK = wallT ? 0.0 : saturate((s.w - 1.3) / 0.7);
            float crushK = wallT ? 0.0 : saturate((s.w - 2.0) / 0.5);     // (128) the charred crust trodden into soot (sim: walked over)
            float charCz = 1.0;
            if (charK > 0.001) charCz = Craze(wp * 42.0 + (float2(Fbm(wp * 9.0), Fbm(wp * 9.0 + 4.3)) - 0.5) * 1.6);
            float boilK = 0, boilCover = 0;
            float2 boilG = 0;
            if (!wallT && _CFHeatK.x > 0.5)
            {
                boilK = saturate(IN.heat * 1.5) * smoothstep(0.00004, 0.0003, c - edge) * wet;
                if (boilK > 0.01)
                {
                    // (128) more of it (owner: "it could bubble more"): a rolling boil of big ones, the two before (more and faster)
                    // and a fizz of small fast ones
                    float3 b0 = Boil(wp + 0.0113, 0.021, 0.9, boilK * 0.55), b1 = Boil(wp, 0.012, 1.7, boilK);
                    float3 b2 = Boil(wp + 0.0047, 0.0075, 2.6, boilK * 0.9), b3 = Boil(wp + 0.0021, 0.0042, 3.6, boilK);
                    boilG = b0.yz * 1.4 + b1.yz + b2.yz + b3.yz * 0.7;
                    boilCover = max(max(b0.x, b1.x), max(b2.x, b3.x)) * boilK;
                }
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
            // (98) walls: a deep spot a cell or two wide in a film (a drop that landed, a bead left by a smear) had steep sides one
            // cell each way, which caught the room's reflection as a pale ring round a dark middle (owner: "beads there that don't
            // look very good, they stand out too much"). On walls the slope inside the blood is taken over 2 cells each way and
            // held low: such spots are only gentle swells; runs keep their rounded edges (the outline's rounding, below)
            if (wallT)
            {
                float hl2 = SurfaceY(tuv - float2(2.0 * tc, 0), Hc, edge, wp - float2(2.0 * cw, 0));
                float hr2 = SurfaceY(tuv + float2(2.0 * tc, 0), Hc, edge, wp + float2(2.0 * cw, 0));
                float hd2 = SurfaceY(tuv - float2(0, 2.0 * tc), Hc, edge, wp - float2(0, 2.0 * cw));
                float hu2 = SurfaceY(tuv + float2(0, 2.0 * tc), Hc, edge, wp + float2(0, 2.0 * cw));
                float2 g2 = float2(hr2 + hr - hl - hl2, hu2 + hu - hd - hd2) / (6.0 * _CFCell);
                g2 *= min(1.0, WALL_BUMP / max(length(g2), 1e-6));
                dx = g2.x;
                dz = g2.y;
            }

            // ripples from drops landing and things moving through the pool (visual only)
            float rg = 10.0 * _CFRipple.x * wet * (1.0 - 0.85 * skin) / (2.0 * _CFCell);   // a skin barely ripples
            // (0.6.3) slope held to ~25 degrees: a drop's hit is one cell, and its near-vertical kink
            // mirrored the far floor (orange squares and specks where streams landed in a pool)
            float2 wv = float2(Bilin(_CFWaveTex, tuv + float2(tc, 0)).x - Bilin(_CFWaveTex, tuv - float2(tc, 0)).x,
                               Bilin(_CFWaveTex, tuv + float2(0, tc)).x - Bilin(_CFWaveTex, tuv - float2(0, tc)).x) * rg;
            float wl = length(wv);
            wv *= min(1.0, lerp(0.35, 0.12, _CFRipple.z) / max(wl, 1e-5));   // (0.6.4) lower overall (was 0.45); jelly: low swells only
            // (123) from afar a cell's ripple is a pixel or less: it only flickers
            wv *= lerp(0.3, 1.0, saturate((cellPx - 1.5) / 3.0));
            dx += wv.x;
            dz += wv.y;

            // a very gentle, broad undulation on wet blood so reflections and glints drift across
            // it (kept small: a liquid's top is close to a mirror)
            // (123) it drifts at one steady pace; fresh blood ripples more, clotting blood stills. It drifted by time x freshness,
            // which rose and then fell again as the blood aged (the pattern slid forward, then back, each area at its own pace)
            // and jumped where new blood landed: the pulsing seen from afar. From afar it fades out (finer than a few pixels it
            // only shimmered)
            // (124) still: no drift at all (owner: still moving, close up too). A pool's top is uneven, but it doesn't travel
            float2 rp = wp * 12.0;
            const float e = 0.35;
            float rx = Fbm(rp + float2(e, 0)) - Fbm(rp - float2(e, 0));
            float rz = Fbm(rp + float2(0, e)) - Fbm(rp - float2(0, e));
            float mPerPx = _CFCell / max(cellPx, 1e-4);          // metres one pixel covers here
            float nearK = 1.0 - smoothstep(0.0015, 0.005, mPerPx);
            float ripple = 0.017 * wet * var * (1.0 - skin) * (1.0 - 0.85 * _CFRipple.z) * lerp(0.35, 1.0, fresh01) * nearK;   // jelly holds still
            dx += rx * ripple;
            dz += rz * ripple;

            // (0.6.3) a fast splat leaves a one-cell spike in the depth: its sides (up to 63 degrees)
            // caught the room's reflection / light at a grazing angle and flared as white or orange
            // squares. A liquid's top settles flat, so the slope is held to ~31 degrees (rims stay round)
            // walls (0.6.3): the outline above is narrower than the blurred depth the height comes
            // from, so its edge would be flat: round it off like a liquid bead's (rising inward
            // over the first ~0.06 mm of margin), slope from the margin's gradient on the wall
            {
                // (165) its slope comes from the outline's own curve (WallShape), not from the screen's 2 x 2 pixels, and the rounding goes
                // farther in: a run is round all the way across, so the light finds a line down it
                if (wallT)
                {
                    float2 g = wallGL * ((WALL_ROUND / WALL_ROUND_M) * exp(-max(wallM, 0.0) / WALL_ROUND_M) * wallLiq);
                    g *= min(1.0, 0.55 / max(length(g), 1e-5));
                    dx += g.x;
                    dz += g.y * 0.7;                         // (as round up and down as across, every knot in a run was a bead)
                }
            }

            dx += clotG.x + boilG.x * nearK;             // (126) clots stand proud; (127) bubbles of boiling blood
            dz += clotG.y + boilG.y * nearK;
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
            // Blood lets almost no light through: a film is red, and within half a millimetre it is a dark,
            // nearly black red. So the red is only a narrow band along a pool's edge and in thin smears (a
            // brighter film and a slow fade to a dark middle over 10 cm made it coloured jelly).
            float dense = (1.0 - exp(-max(c - edge, 0.0) / (wallT ? 0.0002 : 0.00028))) * wet;
            // (121) floors coloured by thickness: the light that goes down through the blood to the floor and back up is soaked up on the
            // way (Beer-Lambert), the colours the blood lacks within a few hundredths of a mm, all of it over ~1 mm. What comes back is the
            // floor as drawn (the grab, under the pools) times that, added below; the blood's own colour is then only its dark body
            // (what its cells scatter back), on the share the floor doesn't give. A light floor turns a thin film a clear scarlet, a dark
            // one near black; deep pools look as before. White, grey or pale blood (CARL Blood Colors) is milky: no floor through it
            float absorbOn = wallT ? 0.0 : saturate(_CFAbsorb.x);
            float3 thru = 0;
            if (absorbOn > 0.0)
            {
                float most = max(base.r, max(base.g, base.b));
                float3 hue = saturate(base / max(most, 1e-4));
                float clear = saturate(1.25 * (1.0 - min(hue.r, min(hue.g, hue.b))));
                float3 k = _CFAbsorb.y + (-log(max(hue, 0.01))) / max(_CFAbsorb.z, 1e-3);      // per mm
                // (+0.01 mm: even the outline is blood, not bare floor: without it every spot had a soft pale-pink halo, the "watery" look)
                thru = exp(-2.0 * (max(c - edge, 0.0) * 1000.0 + 0.01) * k) * _CFAbsorb.w * clear * absorbOn;
                // a clot skin is opaque, and older blood thickens and darkens as its cells settle and clot
                // (123: down to 0.2, was 0.6: a pool that had stood a while kept a bright red rim round its dark middle, the bright outline)
                thru *= (1.0 - skin) * lerp(0.2, 1.0, fresh01);
                dense = lerp(dense, wet, absorbOn);       // (the body colour is the deep one: the bright thin look comes from the floor now)
            }
            float3 fresh = base * lerp(float3(1.30, 1.15, 1.15), float3(0.72, 0.52, 0.52), dense * lerp(0.6, 1.0, saturate(var)));
            // (walls keep the look from before the pools' change (owner: it was better): a run is red, darker
            // where it stands thick, over a dark dried trail. 0.6.4 tried lighter films broken up by noise,
            // ragged, and then smooth ones, flat)
            // (165: owner: "dark, bright thin edges": by how deep it stands, from a bright red at a run's edges to a nearly black red)
            if (wallT) fresh = base * lerp(float3(0.50, 0.34, 0.36), lerp(float3(0.95, 0.8, 0.8), float3(1.5, 1.15, 1.1), exp(-max(c, 0.0) / 0.00007)), exp(-max(c, 0.0) / 0.00030));

            // Darker further into a pool: light passes through less blood near the rim than in
            // the middle. How far inside this point is: how much of a ring of points around it at
            // ~2, ~5 and ~11 cm is also covered by pool. The rim keeps the base colour; the middle
            // of a big pool is a deep, dark red.
            float nearRim = 0;                           // 1 right at a pool's edge, 0 a few cm in
            float stainMax = 0;
            {
                float Rr = _CFAtlas.z;
                float2 cc = tuv * Rr;
                float inside = 0, inside0 = 0;
                stainMax = stain;
                [unroll] for (int ring = 0; ring < 3; ring++)
                {
                    float rad = ring == 0 ? 2.5 : (ring == 1 ? 6.5 : 14.0);       // cells
                    [unroll] for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.0472 + ring * 0.5236;
                        float2 q = clamp(floor(cc + float2(cos(a), sin(a)) * rad), 0.0, Rr - 1.0);
                        // (walls' films are thin: at 0.4 mm the per-cell samples showed as shaded blocks)
                        float2 fq = Fetch(_CFShowTex, q).rg;
                        float w = saturate(fq.x / (wallT ? 6e-5 : 4e-4));
                        if (ring < 2) stainMax = max(stainMax, fq.y);      // (126) the most residue within ~5 cm: how thick this stain is at its middle
                        inside += w;
                        if (ring == 0) inside0 += w;
                    }
                }
                // a long, even ramp from the rim inwards, and a gentler darkest
                float interior = saturate((inside / 18.0 - 0.15) / 0.85) * wet;
                // walls: a deep bead is as dark as a film's middle (small ones were left the base
                // colour, so beads stood out as bright red jelly dots)
                if (wallT) interior = max(interior, saturate(c / 0.0004) * wet);
                fresh *= lerp(1.0, wallT ? 0.88 : 0.86, interior * saturate(var));
                nearRim = 1.0 - smoothstep(0.55, 1.0, inside0 / 6.0);
            }
            fresh *= lerp(1.0, 0.88, saturate(s.w));
            // walls (0.6.3): blood hanging on a wall has body: where it bulges (bead and run heads,
            // the rounded rims) the side facing up catches light and the underside, where it sags
            // and is thickest, goes darker, whatever the room's lights do (local z = up the wall)
            if (wallT)
            {
                float facing = clamp(-dz * 2.1, -1.0, 1.0) * wet * saturate(c / 0.0002);   // (a little blood left on a film is no bead)
                fresh *= 1.0 + (facing > 0 ? 0.22 : 0.3) * facing;
                fresh *= 1.0 - 0.34 * saturate(abs(dx) * 1.7) * wet;      // a run is round: its sides turn away from you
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
            // (126) a clot: dark red-black jelly, a little purple
            fresh = lerp(fresh, Browned(base * 0.62, float3(1.0, 0.75, 0.9)), clotW * 0.8);
            // (127) cooked by fire: dark brown; the bubbles' film a little lighter
            fresh = lerp(fresh, Browned(base * 0.4, float3(0.6, 0.45, 0.4)), saturate(cookK * 0.8 + charK + boilK * 0.25));
            fresh = lerp(fresh, Browned(fresh * 1.3, float3(1.0, 0.8, 0.72)), boilCover * 0.3);

            float mottle = Fbm(wp * 5.0 + 3.7);
            float speck = smoothstep(0.72, 0.86, Fbm(wp * 30.0 + 11.3)) * (1.0 - fresh01);
            float tone = lerp(1.0, lerp(0.93, 1.05, mottle) * (1.0 - 0.2 * speck), var);

            // stains stay a dark red like the game's own blood marks, darker as they build up
            float sk = saturate(stain / _CFLook.z);
            // (0.6.3) floors: thin stain is drawn see-through (dryA below), so it keeps the deep red
            // of a solid mark instead of the pale pink of the light end (pale AND see-through read as water)
            // (a first try used the dark end: brown, which over a light floor at that opacity read as mauve)
            // (0.6.4) all the way up to a solid mark, not only the thinnest: in between it turned pale again
            float3 dried = lerp(base * 0.8, Browned(base, float3(0.4, 0.7, 0.5)), sk);
            if (wallT)
            {
                // (165: owner: "brown-red, dark outlines") the film left where blood ran: thin, uneven down its way, brown-red; along its
                // outline, where the solids were left as it dried, a dark line a few mm wide. All of it comes with the drying: a film
                // just wiped on is as red as the blood on it (dark at once, every drop left on it was a bright bead)
                float2 wAge = 0;
                [branch] if (wet < 0.999 || wallM < 4e-4) wAge = WallAge(tuv);         // (deep blood shows nothing of the film under it)
                float aged = smoothstep(0.12, 0.85, max(saturate(wAge.y), saturate(wAge.x / max(_CFFluid.w, 1.0))));
                float2 wq = float2(wp.x + 0.012 * (VNoise(wp * 23.0 + 9.7) - 0.5), wp.y);
                wq = float2(0.94 * wq.x - 0.34 * wq.y * 0.12, wq.y);      // (turned a little off the noise's own grid: straight, it read as cloth)
                float grainW = VNoise(float2(wq.x * 170.0, wq.y * 9.0) + 4.1) * 0.45 + Fbm(float2(0.8 * wp.x + 0.6 * wp.y, 0.8 * wp.y - 0.6 * wp.x) * 38.0 + 1.3) * 0.55;
                float thinW = 1.0 - saturate(stain / 0.00022);
                float3 filmC = lerp(Browned(base, float3(0.52, 0.8, 0.62)), Browned(base, float3(1.0, 1.6, 0.72)), saturate(thinW * (0.1 + 0.8 * smoothstep(0.25, 0.8, grainW))));
                filmC = lerp(filmC, Browned(base, float3(0.36, 0.55, 0.42)), sk);
                float rimW = exp(-max(wallR, 0.0) / (0.9e-5 * lerp(0.6, 1.7, VNoise(wp * 90.0 + 2.2))));
                filmC = lerp(filmC, Browned(base, float3(0.30, 0.36, 0.30)), 0.9 * rimW);
                dried = lerp(base * lerp(0.80, 1.02, grainW), filmC, aged);
                // (98) a little liquid lying on a dried film (a drop that hit it, a bead a smear left): its thin edge was drawn as
                // the bright red of a run's edge, a pale ring round each one (owner: "beads ... stand out too much"). Over a film
                // the thin liquid takes the film's colour; on clean wall a run keeps its red edge
                // (165: only where the film goes on past the liquid's edge: every run wets the wall under itself, so all thin edges were dulled)
                fresh *= lerp(0.84, 1.10, saturate(grainW * 1.4 - 0.2) * exp(-max(c, 0.0) / 0.0004) + 0.5 * (1.0 - exp(-max(c, 0.0) / 0.0004)));   // (a film drains in streaks)
                float onFilm = smoothstep(4e-6, 2.2e-5, wallR) * exp(-max(wallM, 0.0) / 9e-5);
                fresh = lerp(fresh, dried, (1.0 - saturate(c / 0.0005)) * onFilm);
            }

            // (126) drying rings: as a pool or a drop dries, its solids are carried out to where its edge stays pinned, so a dried stain
            // is darker and thicker along its outline and paler, browner in its middle (owner picked "drying rings"). How far in: the
            // residue here against the most within ~5 cm (stainMax): an outline ramps up over a cell or so. Faint smears and drag marks
            // (thin all over) get none. Floors only (walls' look is the owner's)
            float ringD = 0;
            if (!wallT && _CFReal.x > 0 && IN.soak < 0.5)     // (128: not on floors that soak blood: a plank seam's or the grout's soaked blood read as a stain's middle)
            {
                float plateau = max(stainMax, stain);
                float st0 = STAIN_EDGE * (edge0 / EDGE);
                // the ring: from the outline in to where the residue reaches a quarter of the middle's (a band of a few mm, uneven)
                float band = max(0.25 * plateau, 1e-7) * lerp(0.6, 1.4, VNoise(wp * 80.0 + 5.1));
                float r0 = 1.0 - saturate((stain - st0) / band);
                float big = saturate((plateau - 2.0 * STAIN_EDGE) / (4.0 * STAIN_EDGE));
                float kr = min(_CFReal.x, 2.0);
                ringD = r0 * big;
                // its colour: darker than even a thick stain's (the thin edge was the lightest red of all)
                float3 thickC = Browned(base, float3(0.4, 0.7, 0.5));
                dried = lerp(dried, Browned(thickC, float3(0.85, 0.7, 0.75)) * 0.62, saturate(ringD * 0.95 * kr));
                // inside it a thin stain (a drop's, a thin pool's) dried lighter and browner; a thick pool's middle stays dark
                float midD = (1.0 - r0) * big * (1.0 - smoothstep(0.0006, 0.0025, plateau));
                dried = lerp(dried, Browned(lerp(base * 0.8, thickC, 0.45), float3(1.0, 1.15, 1.1)) * 1.12, saturate(midD * 0.6 * kr));
                ringD *= (1.0 - wet) * saturate(kr);
            }
            dried = lerp(dried, dried * 0.55, clotDry * 0.8);   // (126) where clots dried
            // (127) burnt: scorched brown, then a black crust, grainy
            float charCrack = 0, charAsh = 0, charGlass = 0;
            dried = lerp(dried, Browned(dried, float3(0.55, 0.42, 0.36)) * 0.6, cookK * (1.0 - charK));
            [branch] if (charK > 0.001)
            {
                float grain = Fbm(wp * 160.0 + 3.1), patch = Fbm(wp * 22.0 + 7.7);
                float3 charC = lerp(float3(0.026, 0.019, 0.015), float3(0.105, 0.068, 0.046), grain * 0.7 + patch * 0.3);
                // plates curling up at the cracks: their edges lighter brown; the cracks themselves black
                float crW = lerp(0.008, 0.045, Fbm(wp * 31.0 + 1.7));                                 // uneven, and not round every plate
                charCrack = (1.0 - smoothstep(crW, crW + 0.035, charCz)) * smoothstep(0.35, 0.8, charK) * smoothstep(0.32, 0.5, Fbm(wp * 13.0 + 2.2));
                charCrack *= 1.0 - crushK;
                float lip = (1.0 - smoothstep(0.06, 0.17, charCz)) * (1.0 - charCrack) * (1.0 - crushK);
                charC = lerp(charC, float3(0.17, 0.105, 0.068), lip * 0.55 * smoothstep(0.3, 0.8, charK));
                charC *= 1.0 - 0.75 * charCrack;
                // burnt right through in places: grey-white ash
                charAsh = smoothstep(0.85, 1.0, charK) * smoothstep(0.68, 0.82, Fbm(wp * 38.0 + 11.0)) * (1.0 - charCrack);
                charC = lerp(charC, float3(0.30, 0.28, 0.26) * lerp(0.8, 1.1, grain), charAsh * 0.5);
                // glassy where it bubbled and set
                charGlass = smoothstep(0.55, 0.72, patch) * (1.0 - charAsh);
                // (128) trodden on: the plates broken into black soot, smudged along the way it was dragged, flecks of the crust left
                [branch] if (crushK > 0.001)
                {
                    float fleck = smoothstep(0.62, 0.75, Fbm(wp * 210.0 + 5.3));
                    float3 soot = lerp(float3(0.035, 0.031, 0.029), float3(0.12, 0.106, 0.095), Fbm(wp * 95.0 + 8.1) * 0.8);
                    soot = lerp(soot, float3(0.12, 0.08, 0.055), fleck * 0.6);
                    charC = lerp(charC, soot, crushK);
                    charGlass *= 1.0 - crushK;
                    charAsh *= 1.0 - 0.6 * crushK;
                }
                float3 scorch = Browned(dried, float3(0.5, 0.38, 0.32)) * 0.45;
                dried = lerp(dried, lerp(scorch, charC, smoothstep(0.15, 0.7, charK)), saturate(charK * 3.0));
            }

            // (124) the floor through thin blood: how much of it comes back (thruA) decided here, so that what the floor doesn't give
            // the blood's own colour does. 123 held the floor back at a drying rim and over light floors only in the light added
            // below, while the colour still left room for all of it: a black line round every drying pool (owner)
            float3 thruA = thru * (1.0 - 0.9 * rimDry) * (1.0 - clotW);      // (126) nothing of the floor through a clot
            float3 underG = 0;
            [branch] if (max(thruA.r, max(thruA.g, thruA.b)) > 0.002 && wet > 0.0)
            {
                float4 gq = ComputeGrabScreenPos(mul(UNITY_MATRIX_VP, float4(IN.worldPos, 1.0)));
                underG = tex2Dlod(_CFGrab, float4(gq.xy / max(gq.w, 1e-5), 0, 0)).rgb;
                // a light floor's red held back: up to 0.3 (a grey floor's) as it is, a third of what is over that (over the white
                // ramp thin runs came out ~200 pure red, neon)
                float3 e0 = underG * thruA;
                float m0 = max(e0.r, max(e0.g, e0.b));
                thruA *= (m0 > 0.3 ? 0.3 + (m0 - 0.3) * 0.33 : m0) / max(m0, 1e-5);
            }
            else thruA = 0;
            float3 wetCol = fresh * (1.0 - thruA);
            // and a drying rim turns into the stain it leaves (it was darker than the pool and the stain both)
            wetCol = lerp(wetCol, dried, 0.7 * rimDry);
            o.Albedo = lerp(dried, wetCol, wet) * tone * _CFTint.x;
            o.Gloss = _CFTint.y * lerp(0.25, 1.0, wet) * lerp(1.0, 0.65, speck * var)
                    * lerp(1.0, 0.35, rimDry)
                    * lerp(1.0, 0.25, skin)                     // a skin is satin, not a mirror
                    * lerp(1.0, 1.35, clotW) * (1.0 + 0.5 * ringD)       // (126) clots are glossy jelly, a dried rim has a sheen
                    * lerp(1.0, (0.25 + 1.1 * charGlass) * (1.0 - 0.5 * crushK), charK) * (1.0 + 0.4 * boilCover);   // (127) a char crust is dull but glassy in patches; bubbles catch the light
            if (wallT) o.Gloss *= (1.0 + 0.35 * wet * (1.0 - saturate(Disp(c, edge) / max(_CFDepth.x, 1e-6)))) * lerp(0.5, 1.0, saturate(c / 0.00015));   // a thin film on a wall is duller than a bead

            // Mirror reflection of what is around the pool (bodies, walls, props), strongest at
            // low angles like any liquid; where nothing on screen is found, the room's reflection
            // (in the lighting) takes over.
            float3 nWorld = normalize(mul((float3x3)unity_ObjectToWorld, nW));
            float4 refl = 0;
            [branch] if (watM < WATER_FADE) refl = ScreenReflection(IN.worldPos, nWorld);   // (under water: the water mirrors instead)
            float3 toEye = normalize(_WorldSpaceCameraPos - IN.worldPos);
            float Fr = 0.02 + 0.98 * pow(1.0 - saturate(dot(nWorld, toEye)), 5.0);
            float reflW = min(Fr * 1.2, PEAK_REFL) * o.Gloss * _CFReflect.x * wet * refl.a;
            float3 mirrored = refl.rgb * reflW;
            o.Emission = mirrored / (1.0 + mirrored * PEAK_SOFT);       // same soft shoulder as the glints
            o.Specular = 1.0 - saturate(refl.a * _CFReflect.x * wet);     // the probe's share

            // (165) the sharp light on a run: a lamp up and out from the wall, a line down the side of a run rather than one bright pixel
            // (the light's own mirror needs a slope upwards, and a run has none). It moves with the eye
            if (wallT && wet > 0.0)
            {
                float3 wn = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                float3 lampW = normalize(wn + float3(0, 0.75, 0) + normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0))) * 0.55);
                float3 hv = mul((float3x3)unity_WorldToObject, normalize(lampW + toEye));
                float2 want = -hv.xz / max(hv.y, 0.2);
                float2 off = (float2(dx, dz) - want) / float2(0.06, 0.30);
                float g = exp(-dot(off, off)) * saturate(wallM / 5e-5) * wet * (1.0 - 0.8 * skin) * saturate((cellPx - 1.0) / 3.0);
                float ambW = saturate(dot(max(ShadeSH9(float4(nWorld, 1.0)), 0.0), float3(0.3, 0.59, 0.11)));
                o.Emission += (0.12 + 0.5 * ambW) * g * o.Gloss * gRoomL * WALL_GLINT * lerp(float3(1, 1, 1), base / max(max(base.r, max(base.g, base.b)), 1e-3), 0.25);
            }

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
            // (121) the floor seen through thin blood, tinted by what it soaked up (thru, above). It is the screen as drawn before the
            // pools at this very pixel, so it is lit and shadowed as the floor is; what the surface mirrors doesn't go in. Drawn here,
            // not by blending: one colour per channel, and the half-cell strip two patches both draw comes out the same twice
            [branch] if (max(thruA.r, max(thruA.g, thruA.b)) > 0.002 && wet > 0.0)
            {
                // (thruA: held back at a drying rim and over light floors, above, where the colour makes up for it)
                float share = 1.0 - min(Fr * 1.2, PEAK_REFL) * saturate(o.Gloss);
                o.Emission += underG * thruA * wet * share * (1.0 - froth) * _CFTint.x;
            }
            // (128) soaked into the floor (the test map's carpet, wood, concrete, grout, soil: CarlFlowSoak.cginc): what it holds is IN the
            // floor, so the floor itself is drawn darkened by it (the screen before the pools at this pixel, times the blood's colour),
            // matte; fresh it is wet-dark and red, dry it goes brown. Carpet's fibres, the grain, concrete's pores break it up
            float soakA = 0;
            float skind = _CFSoakK.z > 0.5 ? (IN.soak > _CFSoakK.z * 0.5 ? _CFSoakK.z : 0.0) : round(IN.soak);   // (178: snow all round and houses of kind 0: nothing between)           // (a border between two kinds: cut where the vertices' kinds meet halfway)
            [branch] if (skind > 0.5 && !wallT && stain > STAIN_EDGE)
            {
                {
                    float k1 = SoakIs(skind, 1), k2 = SoakIs(skind, 2), k3 = SoakIs(skind, 3), k4 = SoakIs(skind, 4), k5 = SoakIs(skind, 5), k6 = SoakIs(skind, 6), k8 = SoakIs(skind, 8);
                    float nearS = saturate(1.6 - length(fwidth(wp)) / 0.0012);          // fine detail only where a pixel is small enough
                    float lineIn = k2 * (1.0 - smoothstep(0.0012, 0.0028, SoakLine(wp.y, SOAK_PLANK)))
                                 + k5 * (1.0 - smoothstep(0.0026, 0.0042, min(SoakLine(wp.x, SOAK_TILE), SoakLine(wp.y, SOAK_TILE))));
                    float into = saturate(k1 + k3 + k4 + k6 + k8 + lineIn);
                    float pat = 1.0;
                    pat = lerp(pat, lerp(0.62, 1.2, Fbm(wp * 650.0 + 3.3)), k1 * nearS);
                    pat = lerp(pat, lerp(0.5, 1.4, Fbm(float2(wp.x * 160.0, wp.y * 7.0) + 1.1)), k3);
                    pat = lerp(pat, lerp(0.55, 1.35, Fbm(wp * 38.0 + 5.7)) * lerp(1.0, 1.25, smoothstep(0.7, 0.85, Fbm(wp * 210.0)) * nearS), k4);
                    pat = lerp(pat, lerp(0.8, 1.15, Fbm(wp * 24.0 + 9.2)), k6);
                    pat = lerp(pat, lerp(0.6, 1.35, Fbm(wp * 47.0 + 2.1)) * lerp(1.0, lerp(0.7, 1.25, Fbm(wp * 330.0 + 6.4)), nearS), k8);
                    float perMm = k8 * 3.4 + k1 * 5.0 + k3 * 5.0 + k4 * 7.0 + k6 * 2.0 + (k2 + k5) * 5.0;     // (a drop's 0.1 mm shows plainly in carpet, soil hides much)
                    float dark = 1.0 - exp(-stain * 1000.0 * perMm * pat);
                    // carpet: its fibres fray the edge of the patch
                    dark *= lerp(1.0, smoothstep(0.15, 0.55, dark + (Fbm(wp * 420.0 + 7.7) - 0.5) * 0.6), k1 * nearS);
                    float aged = saturate(s.w);
                    float3 hueC = base / max(max(base.r, base.g), max(base.b, 1e-3));
                    float3 deep = lerp(hueC * 0.6, Browned(hueC * 0.4, float3(0.75, 0.55, 0.5)), aged);
                    // (178) snow: the red shines out of it, pink at its thin edges; frozen it stays red, only duller
                    deep = lerp(deep, hueC * lerp(float3(0.70, 0.62, 0.62), float3(0.44, 0.36, 0.40), aged), k8);
                    deep = lerp(deep, deep * 0.55, k6);                                    // soil: near black
                    deep *= 1.0 - 0.7 * (k2 + k5);                                          // down in a seam or the grout: in shadow, as dark as a dried pool over it
                    float4 gq = ComputeGrabScreenPos(mul(UNITY_MATRIX_VP, float4(IN.worldPos, 1.0)));
                    float3 floorC = tex2Dlod(_CFGrab, float4(gq.xy / max(gq.w, 1e-5), 0, 0)).rgb;
                    soakA = into * (1.0 - wet);
                    o.Albedo *= 1.0 - soakA;
                    o.Emission = lerp(o.Emission, floorC * lerp(float3(1, 1, 1), deep, dark), soakA);
                    o.Gloss *= lerp(1.0, lerp(0.25, 0.08, aged), soakA);
                }
            }
            // Blood is nearly opaque even when thin: only the very edge of a pool or smear (the
            // last fraction of a millimetre) lets a little of the floor through. (A stronger,
            // wider see-through made it look like red-tinted water.) Wall films stay solid.
            // (0.6.4: owner: liquid blood shouldn't be see-through, only smears: floors 0.8 -> 0.95)
            float film = lerp(lerp(0.98, 1.0, saturate(c / 0.00015)), 1.0, absorbOn);    // (121: the floor through it is drawn above)
            // (0.6.3) dried stain on floors shows through by how thin it is: faint drag marks and a
            // trail's soft edge are see-through, built-up stain solid (it was ~0.92 however thin)
            // (0.6.4) only its faintest edge now (was 0.45, solid from 0.04 mm, x 0.92): over a bright floor a
            // smear read as red-tinted water
            // (walls: solid however thin: a see-through film looked like tinted water)
            float dryA = wallT ? 1.0 : lerp(0.72, 1.0, saturate((stain - STAIN_EDGE) / 0.000015));
            dryA = lerp(dryA, 1.0, ringD);                // (126) a drying ring is solid
            dryA = lerp(dryA, 1.0, soakA);               // (128) soaked in: the floor is drawn here, darkened
            dryA *= 1.0 - 0.2 * charCrack;               // (127) the floor through the char's cracks
            // (128) trodden char: scraped thin in patches, the floor showing through the soot
            dryA *= 1.0 - crushK * (0.30 + 0.55 * smoothstep(0.35, 0.7, Fbm(wp * 75.0 + 1.9)));
            // (and their outline is cut hard: made a pixel soft, from a distance single pixels of white wall showed
            // through along it and inside the blood, like a thin white line)
            float see = wallT ? lerp(dryA, 1.0, wet) : lerp(0.98 * dryA, film, wet);
            if (froth > 0.001) see = lerp(see, 1.0, froth);
            o.Alpha = saturate(_CFTint.w) * see * wallAA;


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

            // rinse water over the blood: it covers the blood's own sheen with its own, and tints it
            [branch] if (watM > 0)
            {
                WaterLook wl = LookOfWater(tuv, wp, IN.worldPos, wat, watEdge, IN.fuel);
                float cover = saturate(watM / WATER_FADE);
                float hide = cover * wl.body;
                float a = max(1.0 - (1.0 - o.Alpha) * (1.0 - hide), 1e-3);
                o.Emission = (o.Emission * o.Alpha * (1.0 - cover) + (wl.own * 2.0 + wl.shine) * cover) / a;
                o.Albedo *= o.Alpha * (1.0 - hide) / a;
                o.Gloss *= 1.0 - cover;
                o.Alpha = a;
            }

            // luminol: a grainy blue glow; on its own (blood long gone) the floor shows through it
            if (lumG > 0.001)
            {
                float grain;
                float3 glow = LuminolGlow(wp, lumG, grain);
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
