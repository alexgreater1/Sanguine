// CarlFlow blood simulation.
// Shallow-water "virtual pipes" model run on a 2D atlas of square tiles.
// Each tile covers TileSize x TileSize metres of floor at TileRes x TileRes cells.
//
// Textures (all atlas-sized unless noted):
//   _CFState : x = liquid depth (m), y = dried stain (m), z = age of liquid (s), w = oxidation 0..1; (127) 1..1.3 = cooked, 1.3..2 = charred by fire
//   _CFFlux  : outflow rates towards L(-x) R(+x) D(-z) U(+z), in metres of depth per second
//   _CFBed   : r = world height of the surface under each cell (m). > 500 = blocked, < -500 = drop-off
//              (a drop-off's state .x keeps a running total of the blood drained into it).
//              g = on wall tiles, how far the wall's surface stands out from the tile's plane.
//   _CFTiles : per tile (world x, world z, base height, 1 = wall tile). Wall tiles lie in a wall's
//              plane; their bed is the wall's world height, so blood runs down them.
//   _CFNbr   : tilesPerRow x tilesPerRow, per tile the atlas index of its L R D U neighbour (-1 = none)
//   _CFSplats: 256 x 2. Row 0 = (centre px x, centre px y, sigma px, amplitude m), row 1 = (tile index),
//              sorted by tile; _CFSplatRange (tilesPerRow^2) gives each tile its (first, count)
//
// Every pass draws quads whose vertex xy is the 0..1 position inside _CFRect (in atlas uv),
// and writes clip space directly so no camera matrices are needed.
Shader "Hidden/CarlFlow/Sim"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "CarlFlowFire.cginc"                     // (127) heat of the game's fires
        #include "CarlFlowSoak.cginc"

        sampler2D _CFState;
        sampler2D _CFFlux;
        sampler2D _CFBed;
        sampler2D _CFNbr;
        sampler2D _CFSplats;
        sampler2D _CFSrc;
        sampler2D _CFShowTex;   // smoothed depth (stats only)
        sampler2D _CFPush;      // 32 x 3. Row 0 = (world x, world z, radius m, strength), row 1 = (vel x, vel z, floor y, press 0..1), row 2 = (last frame's x, z)
        sampler2D _CFPushMask;  // tiles-per-row^2: which pushers reach each tile (r = bits 0-15, g = bits 16-31)
        sampler2D _CFTiles;     // tiles-per-row^2: (world x, world z) of each tile's corner
        sampler2D _CFStateOld;  // the state before this step (ripples are excited by changes)
        sampler2D _CFWave;      // visual ripples: x = surface offset (m), y = its velocity (m/s)
        sampler2D _CFFroth;     // froth (oxygenated foam) as a fraction of the liquid, 0..1
        float4 _CFFrothP;       // x = how much froth survives a step (bubbles slowly pop)
        float _CFPushCount;
        float4 _CFWaveP;        // x = ripple speed m/s, y = excitation gain, z = damping per step
        float4 _CFHold;         // x = depth (m) a pool's edge needs to creep onto dry floor, y = factor on already-wetted floor, z = wall stick depth, w = tendrils (0..1)
        float4 _CFCoverSize;    // x = coverage map size in px, y = blocks per tile side

        float4 _CFRect;       // xy = origin, zw = size of the drawn region in target uv
        float4 _CFAtlas;      // x = atlas px, y = 1/atlas px, z = tile res, w = tiles per row
        float4 _CFSim;        // x = dt, y = gravity, z = cell size (m), w = flux damping per step
        float4 _CFFluid;      // x = yield depth, y = front depth, z = mobility power, w = clot seconds
        float4 _CFDry;        // x = evaporation m/s, y = drying m/s after clot, z = stain per wetting, w = oxidise seconds
        float4 _CFStatsSize;  // xy = stats target size in px
        // Rinse water (FlowCore.Rinse.cs): a liquid of its own over the blood, with its own depth and
        // flow and none of the blood's settings. Blood under it is taken up into it (Washed) and
        // never put back, so whatever it covers dries clean. Nothing here runs while there is none.
        float4 _CFWater;      // x = 1 while there is water, y = its speed (m/s per unit of slope, where it is ~1 mm deep), z = how deep it holds at a dry edge (m), w = how much of its momentum survives a step
        float4 _CFWaterDry;   // x = it dries this fast (m/s), y = and by this share of its depth (1/s), z = how much of its blood tint survives a step
        sampler2D _CFWaterState; // x = water (m), y = blood in it (m), before this step
        sampler2D _CFWaterOld;   // (WAVE) the water before this step, when _CFWaterState is already the new one
        sampler2D _CFWaterFlux;  // its outflow, as _CFFlux
        float  _CFSplatCount;   // splats this frame (0 on all but the frame's first step)
        sampler2D _CFSplatRange; // per tile: x = first splat, y = how many (splats are sorted by tile)
        #define MAX_SPLATS 1024.0 // width of _CFSplats (FlowCore.MaxSplats)

        #define WALL 500.0
        // a floor cell this much (m) lower than its neighbour is below a sheer drop (a step, a
        // table's edge): blood going over it is taken off (DRAIN) and run down the face instead
        #define LEDGE 0.04
        sampler2D _CFDrain;     // per cell: running total of blood that has left it over an edge (m of depth)
        sampler2D _CFSkin;      // clot skin over the liquid, 0..1
        float4 _CFSkinP;        // x = age (s) it starts forming, y = seconds to form fully, z = strength (0 = off)
        // steady-state flow speed, matched to the original tuning (damping 30/s at 180 steps/s)
        #define FLOW_GAIN 6.5
        #define MAX_PUSH 32

        // The tile a cell is in, and that tile's texel in the per-tile tables. Cells are never
        // negative, so this divides unsigned: GPUs do signed integer division the slow way, and
        // these run several times for every cell in every pass.
        int2 TileOf(int2 p) { return (int2)((uint2)p / (uint)_CFAtlas.z); }
        float4 TileTexel(int2 t) { return float4((t + 0.5) / _CFAtlas.w, 0, 0); }

        // world x/z of a cell's centre
        float2 CellWorld(int2 p)
        {
            int2 tile = TileOf(p);
            float2 origin = tex2Dlod(_CFTiles, TileTexel(tile)).xy;
            return origin + ((p - tile * (int)_CFAtlas.z) + 0.5) * _CFSim.z;
        }

        struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; };

        v2f vert(appdata v)
        {
            v2f o;
            float2 p01 = _CFRect.xy + v.vertex.xy * _CFRect.zw;
            o.pos = float4(p01 * 2.0 - 1.0, 0.5, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
            o.pos.y = -o.pos.y;
            #endif
            o.uv = p01;
            // Quads are drawn with GL immediate mode (the game strips CommandBuffer and
            // GL.TexCoord), so the 0..1 position inside the rect doubles as the local uv.
            o.local = v.vertex.xy;
            return o;
        }

        int2 Pix(float2 uv) { return (int2)floor(uv * _CFAtlas.x); }
        float4 Load(sampler2D t, int2 p) { return tex2Dlod(t, float4((p + 0.5) * _CFAtlas.y, 0, 0)); }

        int2 DirOf(int d)
        {
            if (d == 0) return int2(-1, 0);
            if (d == 1) return int2(1, 0);
            if (d == 2) return int2(0, -1);
            return int2(0, 1);
        }
        float Comp(float4 v, int d)
        {
            if (d == 0) return v.x;
            if (d == 1) return v.y;
            if (d == 2) return v.z;
            return v.w;
        }
        int Opp(int d) { return d ^ 1; } // 0<->1, 2<->3

        float TileIndexOf(int2 p)
        {
            int2 t = TileOf(p);
            return t.y * _CFAtlas.w + t.x;
        }

        // Wall tiles (flag in _CFTiles .w) lie in a wall's plane: their bed is the world height of
        // the wall at each cell, so blood runs down them like down a steep slope.
        bool TileIsWall(int2 p)
        {
            return tex2Dlod(_CFTiles, TileTexel(TileOf(p))).w > 0.5;
        }

        // Faint channels in a floor (wear, scratches, grout): thin wandering lines a few cm
        // apart, warped so they run in every direction. 0..1, 1 along a channel. A pool's edge
        // creeps along them far more easily, so pools put out tendrils instead of growing round.
        float CHash(float2 q)
        {
            q = frac(q * float2(123.34, 456.21));
            q += dot(q, q + 45.32);
            return frac(q.x * q.y);
        }
        float CNoise(float2 q)
        {
            float2 i = floor(q), f = frac(q);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(CHash(i), CHash(i + float2(1, 0)), u.x),
                        lerp(CHash(i + float2(0, 1)), CHash(i + 1.0), u.x), u.y);
        }
        float ChannelAt(float2 w)
        {
            float2 q = w / 0.09;
            float2 warp = float2(CNoise(q * 0.45 + 1.7), CNoise(q * 0.45 + 8.3)) * 1.6;
            float ridge = 1.0 - abs(2.0 * CNoise(q + warp) - 1.0);
            return smoothstep(0.7, 0.93, ridge);
        }

        float WaterDepth(int2 q) { return _CFWater.x > 0.5 ? Load(_CFWaterState, q).x : 0; }

        // Liquid depth in a cell that holds blood (0 in blocked cells and drop-offs; drop-offs
        // keep a running total of what drained into them instead, see HEIGHT).
        float LiveDepth(int2 q)
        {
            float bq = Load(_CFBed, q).r;
            return (bq > WALL || bq < -WALL) ? 0 : Load(_CFState, q).x;
        }

        // Fresh blood landing in cell p from splat k: a Gaussian around a point, or along a line
        // segment (smears, so a fast drag lays one continuous streak). Also returns its froth.
        // _CFSplats row 0 = (start px x, start px y, sigma px, amplitude m),
        //           row 1 = (tile index, froth + oxygen, end px x, end px y); end = start for a point.
        //           froth + oxygen (0.5.9): whole part = round((ox + 2) * 500), ox -1 venous (dark),
        //           0 unknown, +1 arterial (bright), -1..-2 old blood (CARL Fester's rotting bodies);
        //           fraction = froth 0..1 (x 0.999).
        //           (0.6.1) whole part >= 2500: the player's mop (amplitude < 0 takes liquid out),
        //           fraction = how much of the dried stain under its middle it scrubs off.
        //           (0.6.3) whole part 2000..2499: a dried smear mark: amplitude (m) goes straight into
        //           the stain (`dried`), no liquid (the game's own smear stains, hidden with its marks).
        //           whole part >= 3000: water (the rinse key): amplitude goes into `water`, no blood;
        //           fraction = how bloody it already is.
        //           (0.6.4) the tile index's fraction: how high it lies (0 = anywhere): (f - 0.5) x 2.1 m
        //           over the tile's height. Only cells within 6 cm of that take it: not the step below.
        //           `level` = this cell's own height over the tile's.
        float SplatAmount(int k, int2 p, float myTile, float level, out float froth, out float ox, out float scrub, out float dried, out float2 water)
        {
            float u = (k + 0.5) / MAX_SPLATS;
            float4 a = tex2Dlod(_CFSplats, float4(u, 0.25, 0, 0));
            float4 c = tex2Dlod(_CFSplats, float4(u, 0.75, 0, 0));
            float whole = floor(c.y);
            bool rinse = whole > 2999.5;
            bool mop = !rinse && whole > 2499.5;
            bool mark = !rinse && !mop && whole > 1999.5;
            bool blood = !(rinse || mop || mark);
            froth = blood ? saturate((c.y - whole) / 0.999) : 0;
            ox = blood ? clamp(whole / 500.0 - 2.0, -2.0, 1.0) : 0;
            scrub = 0;
            dried = 0;
            water = 0;
            float ofTile = floor(c.x), high = c.x - ofTile;
            if (abs(ofTile - myTile) > 0.5) return 0;
            if (high > 0.005 && abs((high - 0.5) * 2.1 - level) > 0.06) return 0;
            float2 pc = (p + 0.5) - a.xy;
            float2 se = c.zw - a.xy;
            float L2 = dot(se, se);
            float t = L2 > 1e-6 ? saturate(dot(pc, se) / L2) : 0;
            float2 dd = pc - se * t;
            float g = exp(-dot(dd, dd) / (2.0 * a.z * a.z));
            if (mop) scrub = saturate((c.y - whole) / 0.999) * g;
            if (mark) { dried = a.w * g; return 0; }
            if (rinse) { water = a.w * g * float2(1.0, (c.y - whole) / 0.999); return 0; }
            return a.w * g;
        }

        // Blood (m) the water on a cell takes up in a step: x = liquid, y = dried. A film of it
        // dissolves blood until it is full of it; water landing hard (the jet: `landed` m) knocks it
        // loose. Under a deep pool the dried layer is out of reach. Both HEIGHT passes (the blood's
        // and the water's) work it out, from the same state.
        float2 Washed(float2 blood, float w, float inIt, float landed, float dt)
        {
            float room = saturate(w / 1e-4) * saturate(1.0 - inIt / max(0.6 * (w + inIt), 1e-7));
            float2 t = float2(0.0016, 0.0005) * (dt * room) + landed * float2(1.0, 0.5);
            t.y *= 1.0 - saturate(blood.x / 2e-4);
            return min(t, max(blood, 0));
        }

        // The pushers (things moving through blood) whose path this frame comes near p's tile, as
        // bits: cells only test those, not every pusher on the level.
        uint PushMaskOf(int2 p)
        {
            float2 m = tex2Dlod(_CFPushMask, TileTexel(TileOf(p))).xy;
            return (uint)(m.x + 0.5) | ((uint)(m.y + 0.5) << 16);
        }

        // This frame's splats that land on p's tile: (first, count). Only the frame's first step
        // adds them; every other step (and a frame without any) gets (0, 0) and skips the loop.
        int2 SplatRange(int2 p)
        {
            if (_CFSplatCount < 0.5) return int2(0, 0);
            float2 r = tex2Dlod(_CFSplatRange, TileTexel(TileOf(p))).xy;
            return int2(r + 0.5);
        }

        // Neighbouring cell in direction d, crossing into the neighbour tile when needed.
        bool Nb(int2 p, int d, out int2 q)
        {
            int R = (int)_CFAtlas.z;
            int2 tile = TileOf(p);
            int2 l = (p - tile * R) + DirOf(d);
            q = tile * R + l;
            if (l.x >= 0 && l.y >= 0 && l.x < R && l.y < R) return true;
            float4 nb = tex2Dlod(_CFNbr, TileTexel(tile));
            float idx = Comp(nb, d);
            if (idx < -0.5) return false;
            uint ii = (uint)(idx + 0.5), T = (uint)_CFAtlas.w;
            int2 nt = int2(ii % T, ii / T);
            l = (int2)((uint2)(l + R) % (uint)R);
            q = nt * R + l;
            return true;
        }

        // (165) Does this wall cell stand upright (blood runs down it), or is it a ceiling? By its own bed: a wall's falls a cell per cell.
        bool Upright(int2 p, float b)
        {
            int2 q;
            float bn = Nb(p, 2, q) ? Load(_CFBed, q).r : -1e6;
            if (abs(bn) < WALL) return b - bn > 0.5 * _CFSim.z;
            bn = Nb(p, 3, q) ? Load(_CFBed, q).r : -1e6;
            return abs(bn) < WALL ? bn - b > 0.5 * _CFSim.z : true;
        }
        // (165) how hard the wall holds blood at a cell, 0 (lets go) .. 1: smooth lanes, long up and down and a few cells across, that wander
        // a little. (Before: a random number per 3 x 3 cells. Its square patches gave runs saw-toothed sides and blood that couldn't get past
        // one spread out level under it: square bars, a woven pattern in every smear)
        float GripHash(float2 i) { return frac(sin(dot(i, float2(12.9898, 78.233))) * 43758.5453); }
        float GripNoise(float2 x)
        {
            float2 i = floor(x), f = x - i;
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(GripHash(i), GripHash(i + float2(1, 0)), f.x), lerp(GripHash(i + float2(0, 1)), GripHash(i + 1.0), f.x), f.y);
        }
        float WallGrip(int2 q)
        {
            float2 c = float2(q) + 0.5;
            c.x += 3.0 * (GripNoise(float2(c.x / 37.0, c.y / 15.0) + 5.7) - 0.5);
            float n = GripNoise(c / float2(2.3, 17.0)) * 0.72 + GripNoise(c / float2(7.0, 11.0) + 31.0) * 0.28;
            return smoothstep(0.2, 0.8, n);
        }

        // (166) An upright wall isn't quite plumb nor even: in places it leans a little to one side, so a run there goes down at a slant, and in others
        // blood sticks (owner: "they all move straight downwards, some could go off to the side and some droplets could stop half way").
        // w = (metres along the wall, height): the same on both sides of a patch's edge
        float WallLean(float2 w)
        {
            float where = smoothstep(0.34, 0.62, CNoise(w / float2(0.21, 0.47) + 17.3));
            return where * 0.030 * (CNoise(w / float2(0.075, 0.24) + 3.9) - 0.5);
        }
        float WallStall(float2 w) { return 1.0 + 2.4 * smoothstep(0.62, 0.80, CNoise(w / float2(0.043, 0.030) + 61.7)); }

        // The neighbour across this edge is asleep (its index + 0.25: FlowCore.Doze.cs): nothing may
        // flow onto it, or it would be lost. Everything else reads it as usual.
        bool Asleep(int2 p, int d)
        {
            int R = (int)_CFAtlas.z;
            int2 tile = TileOf(p), l = (p - tile * R) + DirOf(d);
            if (l.x >= 0 && l.y >= 0 && l.x < R && l.y < R) return false;
            return frac(max(Comp(tex2Dlod(_CFNbr, TileTexel(tile)), d), 0.0)) > 0.1;
        }

        // Objects moving through a liquid (bodies, limbs, props, the player, the rinse's jet): what
        // they push out of a column h deep at floor cell p, per direction. Liquid under one is
        // carried along at its speed, so it piles up in front, thins behind and leaves a smear;
        // streaks across the direction of motion make the smear streaky. Something pressing down
        // squeezes it out sideways. `give` = how readily it moves (clotted blood barely).
        float4 PushFlux(int2 p, float b, float h, float give)
        {
            int np = (int)_CFPushCount;
            uint pm = np > 0 ? PushMaskOf(p) : 0u;
            if (pm == 0u) return 0;
            float2 cw = CellWorld(p);
            float4 add = 0;
            [loop] for (int k = 0; k < np; k++)
            {
                if (((pm >> (uint)k) & 1u) == 0u) continue;   // nowhere near this tile
                float u = (k + 0.5) / MAX_PUSH;
                float4 pa = tex2Dlod(_CFPush, float4(u, 1.0 / 6.0, 0, 0));
                float4 pb = tex2Dlod(_CFPush, float4(u, 0.5, 0, 0));
                float4 pp = tex2Dlod(_CFPush, float4(u, 5.0 / 6.0, 0, 0));   // where it was last frame
                if (abs(b - pb.z) > 0.35) continue;                 // another floor level
                // footprint swept along the path since last frame, so a fast drag pushes
                // every cell it crossed, not just the spots where frames happened to land
                float2 ab = pa.xy - pp.xy;
                float L2 = dot(ab, ab);
                float ts = L2 > 1e-8 ? saturate(dot(cw - pp.xy, ab) / L2) : 1.0;
                float2 dd = cw - (pp.xy + ab * ts);
                float dist = length(dd);
                float w = saturate(1.0 - dist / pa.z);
                if (w <= 0) continue;
                w = w * w * (3.0 - 2.0 * w);

                float2 v = pb.xy;
                float sp = length(v);
                float2 vn = sp > 1e-4 ? v / sp : float2(0, 0);
                float across = dot(dd, float2(-vn.y, vn.x));
                float streak = lerp(0.35, 1.3, frac(sin(floor(across / 0.006) * 12.9898 + k * 7.31) * 43758.5453));

                float rate = h / _CFSim.z * pa.w * w * give;        // whole column moves at v
                add += rate * streak * float4(max(0, -v.x), max(0, v.x), max(0, -v.y), max(0, v.y));

                float2 rd = dist > 1e-5 ? dd / dist : float2(0, 0);
                float squeeze = rate * pb.w * 0.6;                  // ~0.6 m/s outward while pressing
                add += squeeze * float4(max(0, -rd.x), max(0, rd.x), max(0, -rd.y), max(0, rd.y));
            }
            return add;
        }
        ENDCG

        // 0: FLUX ------------------------------------------------------------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float4 s = Load(_CFState, p);
                float b = Load(_CFBed, p).r;
                float h = s.x;
                if (b > WALL || b < -WALL || h <= 0) return 0;
                float H = b + h;
                float4 fo = Load(_CFFlux, p);
                bool onWall = TileIsWall(p);
                bool upright = onWall && Upright(p, b);
                float lean = upright ? WallLean(float2(CellWorld(p).x, b)) : 0.0;

                float mob = pow(saturate(h / _CFFluid.y), _CFFluid.z);
                mob *= saturate(1.0 - s.z / _CFFluid.w);           // clotting slows it to a stop
                float k = _CFSim.x * _CFSim.y / _CFSim.z * mob;

                // surface drop towards each neighbour (0 where it cannot flow)
                float dHs[4];
                bool open[4];                                      // blood may flow this way by itself
                float4 pushable = 0;                               // an object may push blood this way
                [unroll] for (int d = 0; d < 4; d++)
                {
                    dHs[d] = 0;
                    open[d] = false;
                    int2 q;
                    if (!Nb(p, d, q) || Asleep(p, d)) continue;    // no tile there yet: treat as a wall
                    float bn = Load(_CFBed, q).r;
                    if (bn > WALL) continue;                       // real wall
                    // drop-off: no floor (a ledge), the floor below a wall, or a sheer drop to lower floor
                    bool drop = bn < -WALL || (!onWall && b - bn > LEDGE);
                    if (onWall && drop && d == 3) continue;        // blood never drains upwards off a wall
                    if (d == 0) pushable.x = 1; else if (d == 1) pushable.y = 1; else if (d == 2) pushable.z = 1; else pushable.w = 1;
                    float4 sq = Load(_CFState, q);
                    float dHq = drop ? h : H - (bn + sq.x);
                    float leans = 0;                               // (166) how far it leans that way over this one cell
                    if (upright && !drop) { leans = lean - WallLean(float2(CellWorld(q).x, bn)); dHq += leans; }
                    if (onWall)
                    {
                        // Blood clings to a wall: it only runs on (onto dry wall, or off an edge)
                        // once it has gathered deep enough to overcome surface tension (half that
                        // along a trail it wetted before). So spatter stays where it lands and a
                        // run advances as a bead at its tip, thinning as it wets the wall.
                        if (drop || sq.x < 1e-5)
                        {
                            float stick = _CFHold.z * (!drop && sq.y >= _CFDry.z * 0.5 ? 0.5 : 1.0);
                            // a wall is not equally "sticky" everywhere (dust, paint, grime): in
                            // patches blood clings up to half as much again or lets go at half,
                            // so runs stall, bead up, branch and set off again at different spots
                            stick *= lerp(0.8, 2.1, WallGrip(q));
                            // (165) the side of a run is pinned where it wetted the wall: blood hardly spreads sideways onto dry wall,
                            // it gathers and goes down (thin runs, a heavy drop at each one's tip)
                            if (upright) stick *= WallStall(float2(CellWorld(q).x, bn)) * (d < 2 ? lerp(3.2, 1.25, saturate(leans / (0.28 * _CFSim.z))) : 1.0);
                            if (min(dHq, h) < stick) continue;
                        }
                    }
                    // Surface tension holds a pool's edge: blood only creeps onto DRY floor where
                    // it is deep enough (SpreadDepth) or the slope pushes it hard enough. Floor
                    // that has been wetted before (residue) is crossed far more easily, so runs
                    // follow earlier trails. Without this a pool thinned out to a film and a
                    // little blood covered a lot of floor.
                    // at an edge, surface tension holds a pool back until it is a little deep there
                    else if (drop)
                    {
                        if (h < _CFHold.x * 0.5) continue;
                    }
                    else if (sq.x < 1e-5)
                    {
                        float hold = _CFHold.x * (sq.y >= _CFDry.z * 0.5 ? _CFHold.y : 1.0);
                        // along a faint channel in the floor the edge creeps on far more easily:
                        // tendrils reaching out from the pool in different directions
                        if (_CFHold.w > 0) hold *= 1.0 - 0.8 * saturate(_CFHold.w) * ChannelAt(CellWorld(q));
                        if (dHq < hold) continue;
                    }
                    open[d] = true;
                    dHs[d] = dHq;
                }

                // Yield (blood's resistance to moving) is judged on the slope in any direction,
                // not per grid axis: per-axis thresholds stop 45-degree fronts early and made
                // small pools square. dHs[0]/[1] are towards -x/+x, [2]/[3] towards -z/+z.
                float gx = 0.5 * (dHs[0] - dHs[1]);
                float gz = 0.5 * (dHs[2] - dHs[3]);
                float gmax = max(max(dHs[0], dHs[1]), max(dHs[2], dHs[3]));
                float slope = max(sqrt(gx * gx + gz * gz), 0.5 * gmax);   // one-sided edges count too
                float yieldScale = saturate(1.0 - _CFFluid.x / max(slope, 1e-9));

                float f[4];
                [unroll] for (int d = 0; d < 4; d++)
                {
                    f[d] = 0;
                    if (!open[d]) continue;
                    float dH = dHs[d];
                    float drive = dH > 0 ? dH * yieldScale : dH;
                    // _CFSim.w is how much flow momentum survives a step. Blood is thick, so most
                    // of it is damped away (no water-like waves); (1 - w) * FLOW_GAIN keeps the
                    // steady flow speed the same whatever the damping.
                    f[d] = max(0, Comp(fo, d) * _CFSim.w + (1.0 - _CFSim.w) * FLOW_GAIN * k * drive);
                }
                float4 F = float4(f[0], f[1], f[2], f[3]);

                // things moving through it push it along (on floors only; clotted blood barely moves)
                if (!onWall) F += PushFlux(p, b, h, saturate(1.0 - 0.85 * s.z / _CFFluid.w)) * pushable;

                float tot = (F.x + F.y + F.z + F.w) * _CFSim.x;
                if (tot > h) F *= h / tot;                         // never move more than is there
                return F;
            }
            ENDCG
        }

        // 1: HEIGHT + INJECT + DRY -------------------------------------------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float4 s = Load(_CFState, p);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return float4(0, 0, 0, 0);

                float dt = _CFSim.x;
                float myTile = TileIndexOf(p);
                int2 sr = SplatRange(p);
                float inF = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q;
                    if (!Nb(p, d, q)) continue;
                    // blood going over a sheer drop above this cell is taken off there (DRAIN)
                    // and run down the face, not dropped straight in here
                    if (Load(_CFBed, q).r - b > LEDGE) continue;
                    inF += Comp(Load(_CFFlux, q), Opp(d));
                }

                float4 fo = Load(_CFFlux, p);
                float outF = fo.x + fo.y + fo.z + fo.w;
                float h = max(0, s.x + dt * (inF - outF));

                // fresh blood from the game
                float added = 0, scrubbed = 0, marked = 0, landed = 0, level = sr.y > 0 ? b - tex2Dlod(_CFTiles, TileTexel(TileOf(p))).z : 0;
                [loop] for (int k = sr.x; k < sr.x + sr.y; k++)
                {
                    float froth, ox, scrub, dried;
                    float2 water;
                    added += SplatAmount(k, p, myTile, level, froth, ox, scrub, dried, water);
                    scrubbed = max(scrubbed, scrub);
                    marked += dried;
                    landed += water.x;
                }
                h = max(0, h + added);                         // (splashes and the mop take blood out: never below empty)

                float stain = s.y * (1.0 - saturate(scrubbed)), age = s.z, oxy = s.w;   // the mop scrubs dried blood off
                // (165) walls: how long blood has been there starts when it gets there (bare wall counted on, so a run onto it was old at once)
                if (s.x < 1e-7 && s.y < 1e-7 && TileIsWall(p)) oxy = 0;
                stain = min(stain + marked, max(stain, 0.0006));  // smear marks build up, to ~0.6 mm (fully dark at 0.4)
                if (added > 0)
                {
                    float fresh = saturate(added / max(h, 1e-7));
                    age *= 1.0 - fresh;
                    oxy *= 1.0 - fresh;
                }

                // rinse water on it takes blood up, wet and dried (it goes into the water and stays out)
                if (_CFWater.x > 0.5)
                {
                    float2 wa = Load(_CFWaterState, p).xy;
                    if (wa.x + landed > 1e-7)
                    {
                        float2 off = Washed(float2(h, stain), wa.x, wa.y, landed, dt);
                        h -= off.x;
                        stain -= off.y;
                    }
                }

                // Liquid that passes leaves a thin residue behind, and that residue comes out of
                // the liquid: a running drop thins as it wets the surface and stops once spent,
                // instead of painting a full trail for free.
                // (twice as much on walls: blood coats a wall it runs down, leaving a clear trail)
                float wetting = min(max(0, _CFDry.z * (TileIsWall(p) ? 2.0 : 1.0) - stain), h);
                h -= wetting;
                stain += wetting;

                // evaporation, and faster drying once clotted
                float e = _CFDry.x * dt;
                if (age > _CFFluid.w) e += _CFDry.y * dt;
                e = min(e, h);
                h -= e;
                stain += e;

                if (h > 0) age += dt;
                oxy = max(oxy, saturate(oxy + dt / _CFDry.w));     // (over 1: cooked / charred by fire, kept)

                // (127) blood in fire: it boils off (~0.6 mm a second where the fire is hottest; what was in it stays as a crust),
                // cooks (sets at once, darkens), and once boiled dry chars black (oxidation past 1, up to 2). Floors only
                if (_CFHeatK.x > 0.5)
                {
                    float2 cw = CellWorld(p);
                    float heat = HeatAt(float3(cw.x, b, cw.y)) * _CFHeatK.y * (TileIsWall(p) ? 0.0 : 1.0);
                    float boil = min(h, heat * 0.0003 * dt);
                    h -= boil;
                    stain += boil * 0.5;
                    age += dt * heat * 30.0;
                    // darkens fast, cooks (1 .. 1.3) while wet, chars (1.3 .. 2) only once boiled dry
                    float wetK = saturate(h / 0.0002);
                    float any = step(1e-6, stain + h);
                    float cap = lerp(2.0, 1.3, wetK);
                    oxy = max(oxy, min(cap, oxy + dt * heat * lerp(0.5, 0.25, wetK) * any));
                }

                // (128) a dry charred crust (or a cooked one) breaks under things moving over it: feet, bodies dragged, the mop. Charred
                // crust is trodden into soot (oxidation 2 .. 2.5) and thinned, the floor showing through the marks; cooked crust only thins
                int np = (int)_CFPushCount;
                if (np > 0 && oxy > 1.02 && h < 0.00005 && stain > 1e-6 && !TileIsWall(p))
                {
                    uint pm = PushMaskOf(p);
                    float2 cw = CellWorld(p);
                    float crush = 0;
                    [loop] for (int n = 0; n < np; n++)
                    {
                        if (((pm >> (uint)n) & 1u) == 0u) continue;
                        float u = (n + 0.5) / MAX_PUSH;
                        float4 pa = tex2Dlod(_CFPush, float4(u, 1.0 / 6.0, 0, 0));
                        float4 pb = tex2Dlod(_CFPush, float4(u, 0.5, 0, 0));
                        float4 pp = tex2Dlod(_CFPush, float4(u, 5.0 / 6.0, 0, 0));
                        if (abs(b - pb.z) > 0.35) continue;
                        float2 ab = pa.xy - pp.xy;
                        float L2 = dot(ab, ab);
                        float ts = L2 > 1e-8 ? saturate(dot(cw - pp.xy, ab) / L2) : 1.0;
                        float w = saturate(1.1 - length(cw - (pp.xy + ab * ts)) / pa.z);
                        crush = max(crush, w * saturate(length(pb.xy) / 0.3 + pb.w));   // moving over it, or pressing down on it
                    }
                    float k = saturate(crush * dt * 10.0);
                    float charred = saturate((oxy - 1.3) / 0.3);
                    stain *= 1.0 - k * lerp(0.25, 0.45, charred);
                    oxy = lerp(oxy, max(oxy, min(2.5, max(oxy, 2.0) + k * 0.5)), charred * step(1e-4, k));
                }
                return float4(h, stain, age, oxy);
            }
            ENDCG
        }

        // 2: COPY (upload a baked tile bed into the atlas) ---------------------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target { return tex2Dlod(_CFSrc, float4(i.local, 0, 0)); }
            ENDCG
        }

        // 3: CLEAR ----------------------------------------------------------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        // 4: STATS (one pair of pixels per tile, read back by the CPU) -------
        //    even x: max depth on the L R D U edges (blood or rinse water)
        //    odd  x: (deepest rinse water, max depth, max stain, deepest as drawn)
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 sp = (int2)floor(i.uv * _CFStatsSize.xy);
                int R = (int)_CFAtlas.z;
                int2 o = int2((uint)sp.x / 3u, sp.y) * R;
                int part = (int)((uint)sp.x % 3u);
                if (part == 2)
                {
                    // how much is still going on (FlowCore.Doze.cs): x = blood changing place (ml/s: what
                    // flows into each cell less what flows out), y = the highest ripple (m)
                    float net = 0, ripple = 0;
                    [loop] for (int v = 1; v < R - 1; v += 2)
                    {
                        [loop] for (int u = 1; u < R - 1; u += 2)
                        {
                            int2 c = o + int2(u, v);
                            float4 f = Load(_CFFlux, c);
                            float inF = Load(_CFFlux, c + int2(-1, 0)).y + Load(_CFFlux, c + int2(1, 0)).x
                                      + Load(_CFFlux, c + int2(0, -1)).w + Load(_CFFlux, c + int2(0, 1)).z;
                            net += abs(inF - (f.x + f.y + f.z + f.w));
                            ripple = max(ripple, abs(Load(_CFWave, c).x));
                        }
                    }
                    return float4(net * 4.0 * _CFSim.z * _CFSim.z * 1e6, ripple, 0, 0);
                }
                if (part == 0)
                {
                    float4 e = 0;
                    [loop] for (int j = 0; j < R; j++)
                    {
                        e.x = max(e.x, LiveDepth(o + int2(0, j)) + WaterDepth(o + int2(0, j)));
                        e.y = max(e.y, LiveDepth(o + int2(R - 1, j)) + WaterDepth(o + int2(R - 1, j)));
                        e.z = max(e.z, LiveDepth(o + int2(j, 0)) + WaterDepth(o + int2(j, 0)));
                        e.w = max(e.w, LiveDepth(o + int2(j, R - 1)) + WaterDepth(o + int2(j, R - 1)));
                    }
                    return e;
                }
                float wat = 0, mx = 0, st = 0, sh = 0;
                [loop] for (int y = 0; y < R; y += 2)
                {
                    [loop] for (int x = 0; x < R; x += 2)
                    {
                        if (Load(_CFBed, o + int2(x, y)).r < -WALL) continue;   // drop-offs hold drained totals
                        float4 s = Load(_CFState, o + int2(x, y));
                        wat = max(wat, WaterDepth(o + int2(x, y))); mx = max(mx, s.x); st = max(st, s.y);
                        sh = max(sh, Load(_CFShowTex, o + int2(x, y)).r);   // for the debug log
                    }
                }
                return float4(wat, mx, st, sh);
            }
            ENDCG
        }

        // 5: SHOW (smoothed depth and residue the surface is drawn from) -------
        //    A 5x5 binomial (1-4-6-4-1) blur, across tile edges, of the liquid depth (r) and the
        //    residue stain (g). Pool outlines and the rounded rim profile come from this. The
        //    residue in particular is all-or-nothing per cell, so unblurred it drew every pool
        //    with a cell-stepped outline.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float2 DepthStainAt(int2 q, float b, bool wallT)
            {
                float bq = Load(_CFBed, q).r;
                if (bq > WALL || bq < -WALL) return 0;
                if (!wallT && abs(bq - b) > LEDGE) return 0;       // the step above or below
                return Load(_CFState, q).xy;
            }
            // walk |n| cells in direction d (0/1 = -x/+x, 2/3 = -z/+z), crossing tiles
            bool Walk(inout int2 q, int n, int dNeg, int dPos)
            {
                int d = n < 0 ? dNeg : dPos;
                int m = abs(n);
                bool ok = true;
                [unroll] for (int k = 0; k < 2; k++)
                {
                    int2 r = q;
                    if (ok && k < m)
                    {
                        ok = Nb(q, d, r);
                        if (ok) q = r;
                    }
                }
                return ok;
            }
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                // walls get a narrower 3x3 (1-2-1) blur, so runs down them stay narrow streaks
                bool wallT = TileIsWall(p);
                // (165) and, where it runs down, 5 cells up and down: a run is smooth along its way, not a knot per cell
                bool tall = !wallT || Upright(p, b);
                const float bw5[5] = { 1, 4, 6, 4, 1 };
                const float bw3[5] = { 0, 4, 8, 4, 0 };
                float2 sum = 0;
                [unroll] for (int dz = -2; dz <= 2; dz++)
                {
                    [unroll] for (int dx = -2; dx <= 2; dx++)
                    {
                        float w = (wallT ? bw3[dx + 2] : bw5[dx + 2]) * (tall ? bw5[dz + 2] : bw3[dz + 2]);
                        if (w <= 0) continue;
                        int2 q = p;
                        if (!Walk(q, dx, 0, 1)) continue;
                        if (!Walk(q, dz, 2, 3)) continue;
                        sum += w * DepthStainAt(q, b, wallT);
                    }
                }
                return float4(sum / 256.0, 0, 0);
            }
            ENDCG
        }

        // 6: WAVE (visual ripples on the liquid; no effect on how blood flows) ------
        //    A damped 2D wave equation that only lives where there is liquid, so ripples bounce
        //    off pool edges. Drops landing and objects moving through blood excite it through
        //    sudden changes in depth. The surface shader tilts its normals by it, so highlights
        //    and reflections shimmer across pools like a liquid.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #define WAVE_MIN_DEPTH 3e-5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                float hN = Load(_CFState, p).x + WaterDepth(p);        // (rinse water ripples the same way)
                if (hN < WAVE_MIN_DEPTH) return 0;
                float hO = Load(_CFStateOld, p).x + (_CFWater.x > 0.5 ? Load(_CFWaterOld, p).x : 0);
                float2 wv = Load(_CFWave, p).xy;

                float lap = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q;
                    float wn = 0;                                      // dry or missing: fixed edge
                    if (Nb(p, d, q))
                    {
                        float bq = Load(_CFBed, q).r;
                        if (bq < WALL && bq > -WALL && Load(_CFState, q).x + WaterDepth(q) >= WAVE_MIN_DEPTH)
                            wn = Load(_CFWave, q).x;
                    }
                    lap += wn - wv.x;
                }
                float dt = _CFSim.x;
                float cell = _CFSim.z;
                float vel = wv.y + _CFWaveP.x * _CFWaveP.x * lap / (cell * cell) * dt;
                // sudden depth changes kick it. (124) Only sudden ones: a pool creeping, settling or drying changes its depth a
                // little every step, and that kept a faint wave going over every pool for minutes (owner: blood "pulses", ripples
                // back and forth, near and far). A drop or a foot changes a cell by far more than 3 um in one step
                float dh = hN - hO;
                dh = sign(dh) * max(abs(dh) - 3e-6, 0.0);
                vel += _CFWaveP.y * clamp(dh, -0.002, 0.002) / dt;
                vel *= _CFWaveP.z;
                float w = clamp((wv.x + vel * dt) * 0.999, -0.002, 0.002);
                return float4(w, vel, 0, 0);
            }
            ENDCG
        }

        // 7: FROTH (oxygenated foam carried along with the blood) ---------------
        //    Froth is a fraction of the liquid in each cell. It moves with the flow (mass-
        //    weighted, using this step's fluxes), arrives with fresh blood from lung and airway
        //    wounds, and slowly fades as the bubbles pop.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                float hN = Load(_CFState, p).x;
                if (hN < 1e-7) return 0;
                float hO = Load(_CFStateOld, p).x;
                // g (0.5.9): how oxygenated the blood is, -1 venous .. +1 arterial (0 = unknown),
                // carried with the flow the same way
                float2 fO = Load(_CFFroth, p).rg;
                float dt = _CFSim.x;
                float4 fo = Load(_CFFlux, p);
                float outF = fo.x + fo.y + fo.z + fo.w;
                float2 inFroth = 0;
                float inW = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q;
                    if (!Nb(p, d, q) || Load(_CFBed, q).r - b > LEDGE) continue;   // as HEIGHT
                    float fl = Comp(Load(_CFFlux, q), Opp(d));
                    inFroth += fl * Load(_CFFroth, q).rg;
                    inW += fl;
                }
                float2 m = fO * hO + dt * (inFroth - outF * fO);
                // oxygen is a mix ratio: divided by the liquid that was mixed (old + in - out + added),
                // not by the depth after drying/draining, which pushed thin films to the end of the
                // range (with old blood at -2 that made thinning pools brown)
                float w = hO + dt * (inW - outF);

                int2 sr = SplatRange(p);
                float level = sr.y > 0 ? Load(_CFBed, p).r - tex2Dlod(_CFTiles, TileTexel(TileOf(p))).z : 0;
                float myTile = TileIndexOf(p);
                [loop] for (int k = sr.x; k < sr.x + sr.y; k++)
                {
                    float froth, ox, scrub, dried;
                    float2 water;
                    float add = SplatAmount(k, p, myTile, level, froth, ox, scrub, dried, water);
                    m.x += add * froth;
                    if (add > 0) { m.y += add * ox; w += add; }        // taking liquid out keeps the mix
                }
                float oxN = w > 1e-7 ? m.y / w : fO.y;
                return float4(saturate(m.x / hN) * _CFFrothP.x, clamp(oxN, -2.0, 1.0), 0, 0);
            }
            ENDCG
        }

        // 8: COVER (coarse wetness map read back by the CPU) -----------------------
        //    One pixel per block of cells (16 x 16 blocks per tile):
        //    r = the deepest liquid in the block (where on a tile the pools are: splashes, smears),
        //    g = all the blood that has left the block's cells over an edge so far (DRAIN),
        //    b = which of the block's cells (y * size + x) lost the most of it (where it goes over),
        //    a = which cell is deepest (on ceilings: where a drop hangs and falls from).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 cp = (int2)floor(i.uv * _CFCoverSize.x);
                int blocks = (int)_CFCoverSize.y;
                int R = (int)_CFAtlas.z;
                int bs = R / blocks;
                int2 o = (cp / blocks) * R + (cp % blocks) * bs;      // first cell of the block
                float mx = 0, drained = 0, most = 0, mostAt = 0, deepAt = 0, open = 0, charN = 0;
                [loop] for (int y = 0; y < bs; y++)
                {
                    [loop] for (int x = 0; x < bs; x++)
                    {
                        int2 q = o + int2(x, y);
                        float bq = Load(_CFBed, q).r;
                        if (bq > WALL || bq < -WALL) continue;
                        float4 sq = Load(_CFState, q);
                        float hq = sq.w > 1.02 ? 0.0 : sq.x;          // (129) cooked or charred by fire it has set: nothing to pick up, tread or splash
                        open += 1;
                        charN += (sq.w > 1.3 && sq.y > 2e-5) ? 1.0 : 0.0;   // (130) charred crust here: carried blood rubs off on it instead of being laid red
                        if (hq > mx) { mx = hq; deepAt = y * bs + x; }
                        float dr = Load(_CFDrain, q).r;
                        drained += dr;
                        if (dr > most) { most = dr; mostAt = y * bs + x; }
                    }
                }
                return float4(mx, drained, mostAt, deepAt + 0.9 * charN / max(open, 1.0));   // (130) a's fraction / 0.9 = share of the block charred
            }
            ENDCG
        }

        // 9: DRAIN --------------------------------------------------------------
        //    Running total, per cell, of the blood that has left it over an edge this step and
        //    before: off a ledge, over a sheer drop to lower floor (a step, a table's edge), or off
        //    the bottom of a wall. The plugin reads it back (COVER) and carries that blood on: down
        //    the face below the edge as wall blood, onto the floor, or as falling drips.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                float acc = Load(_CFDrain, p).r;
                float4 fo = Load(_CFFlux, p);                         // this step's outflows
                float gone = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q;
                    if (!Nb(p, d, q)) continue;
                    float bn = Load(_CFBed, q).r;
                    if (bn < -WALL || (bn < WALL && b - bn > LEDGE)) gone += Comp(fo, d);
                }

                return float4(acc + _CFSim.x * gone, 0, 0, 0);
            }
            ENDCG
        }

        // 10: SKIN -------------------------------------------------------------------
        //    A clot skin on the liquid, 0..1. It grows on blood that has sat a while (age past
        //    _CFSkinP.x, fully formed _CFSkinP.y seconds later). Blood moving or arriving thins
        //    it (a drop landing, a run passing, a splash), and anything moving through the pool
        //    tears it where it passes (the same footprints that push the blood). It forms again.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL || _CFSkinP.z <= 0) return 0;
                float4 sN = Load(_CFState, p);                       // after this step
                if (sN.x < 2e-5) return 0;                           // no liquid, no skin
                float hO = Load(_CFStateOld, p).x;                   // before it
                float k = Load(_CFSkin, p).r;
                float dt = _CFSim.x;
                if (sN.z > _CFSkinP.x) k += dt / max(_CFSkinP.y, 1.0);
                // blood moving or arriving breaks it up (settled pools change far less than this)
                k -= saturate((abs(sN.x - hO) - 4e-7) * 4e5);

                // things moving through it tear it (floors only)
                int np = (int)_CFPushCount;
                uint pm = np > 0 && !TileIsWall(p) ? PushMaskOf(p) : 0u;
                if (pm != 0u)
                {
                    float2 cw = CellWorld(p);
                    [loop] for (int n = 0; n < np; n++)
                    {
                        if (((pm >> (uint)n) & 1u) == 0u) continue;   // nowhere near this tile
                        float u = (n + 0.5) / MAX_PUSH;
                        float4 pa = tex2Dlod(_CFPush, float4(u, 1.0 / 6.0, 0, 0));
                        float4 pb = tex2Dlod(_CFPush, float4(u, 0.5, 0, 0));
                        float4 pp = tex2Dlod(_CFPush, float4(u, 5.0 / 6.0, 0, 0));
                        if (abs(b - pb.z) > 0.35) continue;
                        float2 ab = pa.xy - pp.xy;
                        float L2 = dot(ab, ab);
                        float ts = L2 > 1e-8 ? saturate(dot(cw - pp.xy, ab) / L2) : 1.0;
                        float dist = length(cw - (pp.xy + ab * ts));
                        float w = saturate(1.2 - dist / pa.z);           // a little wider than its push
                        k *= 1.0 - w;
                    }
                }
                return float4(saturate(k), 0, 0, 0);
            }
            ENDCG
        }

        // 11: TRACE ------------------------------------------------------------------
        //    The most blood (liquid + dried residue, in mm) a cell has ever held, for luminol:
        //    kept with a Max blend into one half-float target, so the mop scrubbing a floor
        //    clean leaves it as it was. Cleared only when the tile is reused.
        Pass
        {
            BlendOp Max
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                float4 s = Load(_CFState, p);
                // (bloody rinse water leaves a faint trace wherever it runs, as it does for real)
                if (_CFWater.x > 0.5) s.x += 0.1 * Load(_CFWaterState, p).y;
                return float4(min((s.x + s.y) * 1000.0, 60000.0), 0, 0, 0);
            }
            ENDCG
        }

        // 12: COPYRECT ---------------------------------------------------------------
        //    Copies one tile's region of _CFSrc (_CFSrcRect, in its uv) into the drawn region:
        //    a recycled tile's luminol trace into the ghost atlas, and back when a tile is made
        //    there again (FlowCore.Ghosts.cs). Same cell count both sides, sampled at cell centres.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 frag(v2f i) : SV_Target { return tex2Dlod(_CFSrc, float4(_CFSrcRect.xy + i.local * _CFSrcRect.zw, 0, 0)); }
            ENDCG
        }

        // 13: STAINOUT (0.6.3) ---------------------------------------------------------
        //    A recycled tile's blood as it is drawn (show: depth + residue, m) into the ghost
        //    atlas's g channel, in mm, so the ghost keeps showing it as a dried stain.
        Pass
        {
            ColorMask G
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 frag(v2f i) : SV_Target
            {
                float2 s = tex2Dlod(_CFSrc, float4(_CFSrcRect.xy + i.local * _CFSrcRect.zw, 0, 0)).rg;
                return float4(0, (max(s.x, 0) + max(s.y, 0)) * 1000.0, 0, 0);
            }
            ENDCG
        }

        // 14: STAININ (0.6.3) ----------------------------------------------------------
        //    A tile made again where a ghost lies takes its stain back: the ghost's g (mm) into
        //    the state's dried stain (y, m).
        Pass
        {
            ColorMask G
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 frag(v2f i) : SV_Target
            {
                float g = tex2Dlod(_CFSrc, float4(_CFSrcRect.xy + i.local * _CFSrcRect.zw, 0, 0)).g;
                return float4(0, max(g, 0) * 0.001, 0, 0);
            }
            ENDCG
        }

        // 15: SETTLEIN (0.6.4) ---------------------------------------------------------
        //    A settled tile woken again (FlowCore.Settled.cs): its state back from the settled
        //    store, with the time it spent settled caught up: liquid ages (so it clots and dries
        //    from there) and darkens. _CFWake: x = seconds settled, y = oxidation gained.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 _CFWake;
            float4 frag(v2f i) : SV_Target
            {
                float4 s = tex2Dlod(_CFSrc, float4(_CFSrcRect.xy + i.local * _CFSrcRect.zw, 0, 0));
                if (s.x > 0) s.z += _CFWake.x;
                s.w = max(s.w, saturate(s.w + _CFWake.y));
                return s;
            }
            ENDCG
        }

        // 16: SETTLEDRY (0.6.4) --------------------------------------------------------
        //    A settled tile dries on the live clock (no flow): one tile's state from the settled
        //    store (_CFSrc at _CFSrcRect, its bed _CFSrcBed) into an R x R target, _CFWake.x
        //    seconds on: evaporation, the faster drying once clotted (from the moment it clots
        //    within that time), ageing and darkening (_CFWake.y). Blocked / drop-off cells as they were.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 _CFWake;
            sampler2D _CFSrcBed;
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = _CFSrcRect.xy + i.local * _CFSrcRect.zw;
                float4 s = tex2Dlod(_CFSrc, float4(uv, 0, 0));
                float b = tex2Dlod(_CFSrcBed, float4(uv, 0, 0)).r;
                if (b > WALL || b < -WALL) return s;
                float dt = _CFWake.x;
                float h = s.x, stain = s.y, age = s.z;
                if (h > 0)
                {
                    float e = _CFDry.x * dt + _CFDry.y * clamp(age + dt - _CFFluid.w, 0.0, dt);
                    e = min(e, h);
                    h -= e;
                    stain += e;
                    age += dt;
                }
                return float4(h, stain, age, max(s.w, saturate(s.w + _CFWake.y)));
            }
            ENDCG
        }

        // 17: SETTLESHOW (0.6.4) -------------------------------------------------------
        //    The settled tile's drawn depth / residue follows its drying: the old show (_CFSrc3 at
        //    _CFSrcRect) plus the same blur (5x5, walls 3x3: _CFWake.z) of the change in its state
        //    (new: _CFSrc2, R x R; old: _CFSrc at _CFSrcRect), cells clamped to the tile. Adding the
        //    change keeps what the live blur took from the neighbours, so no seam at tile edges.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFSrcRect;
            float4 _CFWake;
            sampler2D _CFSrc2, _CFSrc3, _CFSrcBed;
            float4 frag(v2f i) : SV_Target
            {
                float Rr = _CFAtlas.z;
                float2 uvP = _CFSrcRect.xy + i.local * _CFSrcRect.zw;
                float b = tex2Dlod(_CFSrcBed, float4(uvP, 0, 0)).r;
                if (b > WALL || b < -WALL) return 0;
                int2 c = (int2)floor(i.local * Rr);
                bool wallT = _CFWake.z > 0.5;
                // (165) as SHOW: 5 cells up and down on an upright wall
                float2 qU = (clamp(c + int2(0, c.y > 0 ? -1 : 1), 0, (int)Rr - 1) + 0.5) / Rr;
                bool tall = !wallT || abs(tex2Dlod(_CFSrcBed, float4(_CFSrcRect.xy + qU * _CFSrcRect.zw, 0, 0)).r - b) > 0.5 * _CFSim.z;
                const float bw5[5] = { 1, 4, 6, 4, 1 };
                const float bw3[5] = { 0, 4, 8, 4, 0 };
                float2 sum = 0;
                [unroll] for (int dz = -2; dz <= 2; dz++)
                {
                    [unroll] for (int dx = -2; dx <= 2; dx++)
                    {
                        float w = (wallT ? bw3[dx + 2] : bw5[dx + 2]) * (tall ? bw5[dz + 2] : bw3[dz + 2]);
                        if (w <= 0) continue;
                        float2 q = (clamp(c + int2(dx, dz), 0, (int)Rr - 1) + 0.5) / Rr;
                        if (!wallT && abs(tex2Dlod(_CFSrcBed, float4(_CFSrcRect.xy + q * _CFSrcRect.zw, 0, 0)).r - b) > LEDGE) continue;
                        float2 now = tex2Dlod(_CFSrc2, float4(q, 0, 0)).xy;
                        float2 was = tex2Dlod(_CFSrc, float4(_CFSrcRect.xy + q * _CFSrcRect.zw, 0, 0)).xy;
                        sum += w * (now - was);
                    }
                }
                float2 old = tex2Dlod(_CFSrc3, float4(uvP, 0, 0)).xy;
                return float4(max(old + sum / 256.0, 0.0), 0, 0);
            }
            ENDCG
        }

        // 20 is at the end: DOZESKIN.
        // 18: WATER FLUX (0.6.4) -------------------------------------------------------
        //    Rinse water's outflow. It runs the faster the deeper it is (a thin film barely moves),
        //    over floor and blood alike, and holds together a little at a dry edge, more in some
        //    spots than others, so puddles get wandering outlines and walls get rivulets.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                float w = Load(_CFWaterState, p).x;
                if (w <= 1e-7 || b > WALL || b < -WALL) return 0;
                float H = b + Load(_CFState, p).x + w;
                float4 fo = Load(_CFWaterFlux, p);
                bool onWall = TileIsWall(p);
                float cell = _CFSim.z, dt = _CFSim.x;
                float thin = saturate(w / 0.0008);
                // m of depth a second for each m the surface drops (capped: it must settle, not ring)
                float k = min(_CFWater.y * thin * thin * w / (cell * cell), 0.9 / dt) * (1.0 - _CFWater.w);

                float f[4];
                float4 pushable = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    f[d] = 0;
                    int2 q;
                    if (!Nb(p, d, q)) continue;                    // no tile there (yet): a wall
                    float bn = Load(_CFBed, q).r;
                    if (bn > WALL) continue;
                    bool drop = bn < -WALL;
                    if (onWall && drop && d == 3) continue;        // never upwards off a wall
                    if (d == 0) pushable.x = 1; else if (d == 1) pushable.y = 1; else if (d == 2) pushable.z = 1; else pushable.w = 1;
                    float wq = Load(_CFWaterState, q).x;
                    float dH = drop ? w : H - (bn + Load(_CFState, q).x + wq);
                    if (!drop && wq < 1e-5)
                    {
                        float n = onWall ? frac(sin(dot(floor(float2(q) / 3.0), float2(12.9898, 78.233))) * 43758.5453)
                                         : CNoise(CellWorld(q) / 0.045);
                        float hold = _CFWater.z * lerp(0.4, 1.7, n) * (onWall ? 0.2 : 1.0);
                        if ((onWall ? min(dH, w) : dH) < hold) continue;
                    }
                    f[d] = max(0, Comp(fo, d) * _CFWater.w + k * dH);
                }
                float4 F = float4(f[0], f[1], f[2], f[3]);
                if (!onWall) F += PushFlux(p, b, w, 1.0) * pushable;

                float tot = (F.x + F.y + F.z + F.w) * dt;
                if (tot > w) F *= w / tot;                         // never move more than is there
                return F;
            }
            ENDCG
        }

        // 19: WATER HEIGHT (0.6.4) -----------------------------------------------------
        //    The water after this step: x = depth, y = the blood in it (m), which only colours it:
        //    it fades as it thins out, and both dry away to nothing. It pours straight down over
        //    steps and edges onto lower floor (blood is taken off there instead, see DRAIN).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL) return 0;
                float2 a = Load(_CFWaterState, p).xy;
                float dt = _CFSim.x;
                float4 fo = Load(_CFWaterFlux, p);
                float2 inF = 0;
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q;
                    if (!Nb(p, d, q)) continue;
                    float fl = Comp(Load(_CFWaterFlux, q), Opp(d));
                    if (fl <= 0) continue;
                    float2 aq = Load(_CFWaterState, q).xy;
                    inF += fl * float2(1.0, aq.y / max(aq.x, 1e-7));
                }
                float outF = fo.x + fo.y + fo.z + fo.w;
                float w = max(0, a.x + dt * (inF.x - outF));
                float inIt = max(0, a.y + dt * (inF.y - outF * a.y / max(a.x, 1e-7)));

                float2 landed = 0;
                float taken = 0;                                   // the mop and splashes take water too
                int2 sr = SplatRange(p);
                float level = sr.y > 0 ? Load(_CFBed, p).r - tex2Dlod(_CFTiles, TileTexel(TileOf(p))).z : 0;
                float myTile = TileIndexOf(p);
                [loop] for (int k = sr.x; k < sr.x + sr.y; k++)
                {
                    float froth, ox, scrub, dried;
                    float2 water;
                    taken += min(0, SplatAmount(k, p, myTile, level, froth, ox, scrub, dried, water));
                    landed += water;
                }
                if (w + landed.x <= 1e-7) return 0;
                float2 off = Washed(Load(_CFState, p).xy, a.x, a.y, landed.x, dt);
                w += landed.x;
                inIt = (inIt + landed.y + off.x + off.y) * _CFWaterDry.z;

                float left = w + taken;
                left -= dt * (_CFWaterDry.x + left * _CFWaterDry.y);
                if (left < 2e-6) return 0;
                return float4(left, min(inIt * left / w, 0.01), 0, 0);
            }
            ENDCG
        }

        // 20: DOZESKIN (0.6.4) ---------------------------------------------------------
        //    The clot skin of a tile that sleeps (no flow, nothing moving through it): what it grew in
        //    the _CFWake.x seconds its state (_CFState, just caught up) went on.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 _CFWake;
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float b = Load(_CFBed, p).r;
                if (b > WALL || b < -WALL || _CFSkinP.z <= 0) return 0;
                float4 s = Load(_CFState, p);
                if (s.x < 2e-5) return 0;
                return float4(saturate(Load(_CFSkin, p).r + clamp(s.z - _CFSkinP.x, 0.0, _CFWake.x) / max(_CFSkinP.y, 1.0)), 0, 0, 0);
            }
            ENDCG
        }
        // 21: SOAK (128) -------------------------------------------------------------
        // Floors that soak blood up (CarlFlowSoak.cginc): liquid goes into the floor (the stain, as much as it holds, as fast as it takes it),
        // and what it holds wicks on through it while fresh: carpet every way, planks along their seams, plywood along its grain, tiles along
        // the grout. Its own pass after HEIGHT (in HEIGHT even the soaking in alone crashed FXC); state in, state out.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                int2 p = Pix(i.uv);
                float4 s = Load(_CFState, p);
                float b = Load(_CFBed, p).r;
                [branch] if (b > WALL || b < -WALL || TileIsWall(p)) return s;
                float2 cs = CellWorld(p);
                float kind = SoakAt(float3(cs.x, b, cs.y));
                [branch] if (kind < 0.5) return s;
                float wide = _CFSim.z * 0.56;
                float4 sp = SoakP(kind, cs, wide);
                float take = min(s.x, min(max(sp.y - s.y, 0.0), sp.x * _CFSim.x));
                float4 s0 = s;
                s.x -= take;
                s.y += take;
                float freshP = 1.0 - smoothstep(0.3, 0.9, s.w);
                float flow = 0, flowL = 0;
                // (129) grout and plank seams draw the LIQUID along them too (capillary: no edge hold, no yield), so blood runs out along the lines
                float lineK = (SoakIs(kind, 2) + SoakIs(kind, 5)) * 60.0 * _CFSim.x / (_CFSim.z * _CFSim.z);
                [unroll] for (int d = 0; d < 4; d++)
                {
                    int2 q = p;
                    float ok = Nb(p, d, q) ? 1.0 : 0.0;
                    ok *= Asleep(p, d) ? 0.0 : 1.0;                        // (a sleeping one isn't drawn: it would gain nothing)
                    float2 dir = float2(DirOf(d));
                    float4 sq = Load(_CFState, q);
                    float bq = Load(_CFBed, q).r;
                    float4 pq = SoakP(kind, cs + dir * _CFSim.z, wide);
                    float dd = min(dot(sp.zw, abs(dir)), dot(pq.zw, abs(dir))) * min(freshP, 1.0 - smoothstep(0.3, 0.9, sq.w));
                    flow += ok * step(abs(bq - b), 0.01) * dd * (sq.y - s0.y);   // the same both ways (both from the state before this pass)
                    flowL += ok * step(abs(bq - b), 0.004) * min(dd * lineK, 0.2) * (sq.x - s0.x);
                }
                s.y = max(s.y + flow * _CFSim.x / (_CFSim.z * _CFSim.z), 0.0);
                s.x = max(s.x + flowL, 0.0);
                return s;
            }
            ENDCG
        }
    }
}