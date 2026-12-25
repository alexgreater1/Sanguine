// CarlFlow: torn flesh: what CarlFlowTorn.shader (what stands on him) and CarlFlowPit.shader (the hole in him) share.
// CARLFLOW_PIT: in the hole: darker the deeper, and blood can stand in it.
#ifndef CARLFLOW_TORN_INCLUDED
#define CARLFLOW_TORN_INCLUDED
#include "CarlFlowBend.cginc"
float4 _CFColor;   // blood colour, in the shader's colour space
float4 _CFTint;    // x = brightness, y = shine
float4 _CFChunkT;  // x = now (s), y = seconds to dry
float4 _TornS;     // x = seed, y = the mesh's units in cm, z = born (s), w = 1 before it folded open .. 0
float4 _TornSwing; // how far loose ends are swung now (m, world)

float _TornDim;    // (170) how much darker its flesh is (ripped apart, not cut or shot)
float4 _TornWet;   // x = how bloody it has become (0..1), y = 1: _TornFilm is there (tangent = where on it), z = planes, w = spots
float4 _TornDown;  // the way blood runs, in the mesh's space; w = 1: tangent.w = how far above the cut (m); 2: that, and a wound's edge
float4 _TornGap;   // (94) the middle of the gap where his jaw was (the mesh's space; w = 1 known)
float4 _TornHeat;  // (104) burnt skin: x = how hot it still is (0..1: embers glow in the char's cracks), y = seed
float4 _TornBX, _TornBY, _TornBZ;   // (109) burnt skin: its bone's space -> his skin's bind space (rows; all 0: not set)
sampler2D _TornFilm;   // the game's blood on this body's skin (r = how thick)
float4 _TornFilmSize;  // .. its size: w, h, 1/w, 1/h
// The game's blood on his skin, smooth between its texels (B-spline, four filtered reads), as the game reads it.
// How the game draws blood on his skin (read from its BloodSkin shader): from a hundredth of a millimetre on it covers, with
// an edge a hair wide, and his skin shows through it the less the thicker it is: r barely, g and b hardly at all. Ours came in
// softly between 0.035 and 0.2 mm, so the same blood stopped along the line where our skin begins (owner: "the blood cutoff
// is still there"). t = the game's texture: r and b wet, g dried, a = when it got there.
float _SkinCoverFrom, _SkinCoverSpan, _SkinClock;   // (the game's, where it sets them for everything)
float4 _CarlGoreSheen;                              // (CARL Blood Colors: x = how much darker thick blood is drawn)
float4 FilmTexel(float2 uv)
{
    float2 st = uv * _TornFilmSize.xy - 0.5, f = frac(st);
    st -= f;
    float4 nx = float4(1.0, 2.0, 3.0, 4.0) - f.x, ny = float4(1.0, 2.0, 3.0, 4.0) - f.y, sx3 = nx * nx * nx, sy3 = ny * ny * ny;
    float4 cx = float4(sx3.x, sx3.y - 4.0 * sx3.x, sx3.z - 4.0 * sx3.y + 6.0 * sx3.x, 0.0), cy = float4(sy3.x, sy3.y - 4.0 * sy3.x, sy3.z - 4.0 * sy3.y + 6.0 * sy3.x, 0.0);
    cx.w = 6.0 - cx.x - cx.y - cx.z; cy.w = 6.0 - cy.x - cy.y - cy.z;
    float4 c = st.xxyy + float2(-0.5, 1.5).xyxy, s = float4(cx.xz + cx.yw, cy.xz + cy.yw);
    float4 off = (c + float4(cx.yw, cy.yw) / max(s, 1e-5)) * _TornFilmSize.zzww;
    float sx = s.x / (s.x + s.y), sy = s.z / (s.z + s.w);
    return lerp(lerp(tex2Dlod(_TornFilm, float4(off.yw, 0, 0)), tex2Dlod(_TornFilm, float4(off.xw, 0, 0)), sx),
                lerp(tex2Dlod(_TornFilm, float4(off.yz, 0, 0)), tex2Dlod(_TornFilm, float4(off.xz, 0, 0)), sx), sy);
}
// its blood over a colour; returns how much of it is blood
float GameBlood(float4 t, float fray, float known, float3 hue, float red, inout float3 col)
{
    float film = min(max(t.r, t.b) + t.g, 1.5), span = _SkinCoverSpan > 1e-4 ? _SkinCoverSpan : 0.05, from = _SkinCoverSpan > 1e-4 ? _SkinCoverFrom : 0.005;
    float z = smoothstep(0.0, 1.0, saturate((saturate((film - from) / span) - 0.55 * fray) * 3.3333)) * known;
    if (z <= 0.0) return 0.0;
    float old = _SkinClock > 0.0 ? saturate((_SkinClock - t.a) / (0.7 * max(30.0, film * 1200.0))) : 0.0;
    old *= 2.0 - old;
    float3 len = lerp(float3(0.5, 0.038, 0.04) * lerp(1.0, 0.65, saturate(_CarlGoreSheen.x)), float3(0.22, 0.05, 0.045), old);
    float3 lit = lerp(float3(0.13, 0.006, 0.008) * (1.0 - exp(-4.0 * film)) + float3(0.21, 0.006, 0.006) * (1.0 - exp(-film)), float3(0.055, 0.018, 0.013) * (1.0 - exp(-4.0 * film)), old);
    // (blood of another colour)
    len = lerp(0.04 + 0.35 * hue * hue, len, red);
    lit = lerp(hue * max(lit.r, 0.02), lit, red);
    col = lerp(col, col * exp(-film / len) + lit, z);
    return z;
}
float4 _TornB0, _TornB1, _TornB2, _TornB3, _TornB4, _TornB5, _TornB6, _TornB7, _TornB8, _TornB9, _TornB10, _TornB11;   // spots of blood: place in the mesh's space, size
float4 _TornPlM0, _TornPlM1, _TornPlM2;   // .. round where, how far (0 = everywhere)
float4 _TornPl0, _TornPl1, _TornPl2;   // the floor or walls it lies on (world: normal, distance)

struct Input
{
    float3 cm; float3 wn; float4 what; float4 map; float facing : VFACE; float3 worldPos;
};
// (86) CARLFLOW_SEAM (CarlFlowTornSeam.shader): a sheet of his skin laid over him (a gash's, a caved-in head's) is see-through
// where it is to show him as the game drew him (Seam: alpha = 1 - Seam over what is on the screen already), so it goes on
// into his skin without a line, whatever light he stands in and however bloody he is: drawn our own way to the very edge
// it was darker (capture 20261216-165359: 75-115 against the game's 165-180 red) and ended in a line. Owner: "there's a
// visible outline around the gore ... from now on, check for it".
#ifdef CARLFLOW_PIT
float4 _TornPool;  // blood standing in it: x = 1 on, y = its level (world); z = how fat he is there, w = how dark its meat (0..1)
#endif
struct TornOut { fixed3 Albedo; half3 Normal; half3 Emission; half Metallic; half Smoothness; half Occlusion; fixed Alpha; half3 Bump; half Flesh; half Gloss; half Film; half Seam; };      // (Film: how much of it lies under the game's blood; Seam: how much of what is under it shows instead)

// what would reach into the floor spreads out on it, layer over layer as before
// (106: near: how close to a floor it ends up, for the pull to the eye. The blood on the floor is drawn 8 mm nearer the eye, so
// what lay just over it, not in it, went under that pool: owner, "some of the head gore models also clip into the ground, still")
void LieOn(float4 pl, float4 round, float on, float thick, float3 mid, inout float3 wp, inout float3 wn, inout float pressed, inout float near)
{
    float d = dot(wp, pl.xyz) - pl.w, under = (thick - d) * on, m = 1.0;
    // (one of two steps: only over its own part)
    if (round.w > 0.0)
    {
        float3 off = wp - round.xyz;
        m = smoothstep(round.w + 0.015, round.w - 0.005, length(off - pl.xyz * dot(off, pl.xyz)));
    }
    near = max(near, on * m * step(0.5, pl.y) * saturate((0.035 - d) / 0.02));
    if (under <= 0.0) return;
    if (round.w > 0.0)
    {
        under *= m;
        if (under <= 0.0) return;
        d = thick - under;
    }
    float3 out1 = wp - mid;
    out1 -= pl.xyz * dot(out1, pl.xyz);
    wp += pl.xyz * (thick / (1.0 + under / 0.05) - d) + out1 / max(length(out1), 1e-4) * min(under, 0.12) * 0.30;
    float up = dot(wn, pl.xyz), k = saturate(under / 0.03);
    wn = normalize(lerp(wn, pl.xyz * (up < 0.0 ? -1.0 : 1.0) + wn * 0.35, k));
    pressed = max(pressed, k);
}

void vert(inout appdata_full v, out Input o)
{
    UNITY_INITIALIZE_OUTPUT(Input, o);
    o.cm = v.vertex.xyz * _TornS.y + _TornS.x * float3(17.0, 11.0, 5.0);
    // (109) burnt skin: its fine pattern in his skin's bind space (_TornBX/BY/BZ: its bone's space -> there), the same on every part's sheet:
    // each sheet's own space drew a line where two met (owner, "still sort of segmented")
    if (_TornDown.w > 3.75 && dot(_TornBX.xyz, _TornBX.xyz) > 0.25)
    {
        float4 lv = float4(v.vertex.xyz, 1.0);
        o.cm = float3(dot(_TornBX, lv), dot(_TornBY, lv), dot(_TornBZ, lv)) * _TornS.y + _TornS.x * float3(17.0, 11.0, 5.0);
    }
    float4 bend = BendOf(v.color);
    float3 bentN = BentWay(v.normal, bend);
    float straight = length(bentN);      // (shorter the more the bones there are turned against one another)
    v.normal = bentN / max(straight, 1e-4);
    o.wn = UnityObjectToWorldNormal(v.normal);
    o.what = float4(v.texcoord.xy, v.texcoord1.xy);
    // (a wound: skin folded into the crease of a raised leg is seen in the hole from its clean side: covered in blood)
    // (103: not burnt skin: its uv2.y is how much of it shows there, the rest left to the sheet of the part beside it)
    if (_TornDown.w > 1.5 && _TornDown.w < 3.75 && v.texcoord.x < 0.5) o.what.w = smoothstep(0.84, 0.95, straight);
    o.map = float4(v.tangent.xyz * _TornWet.y, v.tangent.w * 100.0);      // (w: how far above the cut, cm)
    float3 wp = mul(unity_ObjectToWorld, float4(Bent(v.vertex.xyz + v.tangent.xyz * _TornS.w, bend), 1.0)).xyz + _TornSwing.xyz * v.texcoord1.x;
    if (_TornWet.z > 0.5)
    {
        float3 mid = unity_ObjectToWorld._m03_m13_m23;
        // (a caved-in head: the flaps of its split lie on things; the rest, his skin, only where it would be in the floor:
        // owner, "some of the head gore still clips into the ground")
        float pressed = 0, near = 0, thick = _TornDown.w > 2.5 ? lerp(0.0015, 0.016, step(0.001, v.texcoord1.x)) : 0.016;
        LieOn(_TornPl0, _TornPlM0, 1.0, thick, mid, wp, o.wn, pressed, near);
        LieOn(_TornPl1, _TornPlM1, step(1.5, _TornWet.z), thick, mid, wp, o.wn, pressed, near);
        LieOn(_TornPl2, _TornPlM2, step(2.5, _TornWet.z), thick, mid, wp, o.wn, pressed, near);
        // (a little to the eye, as the blood on the floor is: else that covers it; 106: also what lies just over a floor, and 1.1 cm)
        float3 eye = _WorldSpaceCameraPos - wp;
        #if !defined(UNITY_PASS_SHADOWCASTER)
        wp += eye / max(length(eye), 1e-3) * min(0.011, length(eye) * 0.25) * max(pressed, near);
        #endif
        v.normal = normalize(mul((float3x3)unity_WorldToObject, o.wn));
    }
    #if !defined(UNITY_PASS_SHADOWCASTER)
    // (a wound: what of its edge lies under his own skin stays there, also where the game draws that a little lower)
    if (_TornDown.w > 1.5 && _TornDown.w < 3.75 && v.texcoord.x < 0.5)
    {
        float3 eye = wp - _WorldSpaceCameraPos;
        wp += eye * min(0.007 * saturate(1.0 - v.tangent.w / 0.004) / max(length(eye), 1e-3), 0.2);
    }
    // (109) burnt skin lies on his skin as the game draws it (tessellated, not the flat triangles we read it off): where his drew a hair in
    // front, it lost the depth test and the game's burn showed through, in patches that changed as he or the eye moved (owner: "parts of
    // them flicker"). A little to the eye along the line of sight: the same place on screen, only nearer
    if (_TornDown.w > 3.75)
    {
        float3 eye = _WorldSpaceCameraPos - wp;
        float d = length(eye);
        wp += eye / max(d, 1e-3) * min(0.003 + d * 0.0015, 0.008);
    }
    #endif
    v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
}

SurfaceOutputStandard Plain(TornOut s)
{
    SurfaceOutputStandard q;
    q.Albedo = s.Albedo; q.Normal = normalize(s.Normal - s.Bump); q.Emission = s.Emission;
    q.Metallic = s.Metallic; q.Smoothness = s.Smoothness; q.Occlusion = s.Occlusion; q.Alpha = s.Alpha;
    return q;
}
half4 LightingTorn(TornOut s, float3 viewDir, UnityGI gi)
{
    // (94) his skin, ours: no more mirrored than his room lights him. In a dark room the reflection probe (made somewhere lit) gave our skin a
    // bright sheen where it rolls into a wound, ~1.6x his own skin beside it (owner, capture 20261217-185821: "outlines around wounds appear
    // to be back, especially in dark lighting")
    UnityGI gs = gi;
    half ambL = dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)), envL = dot(gi.indirect.specular, half3(0.3, 0.59, 0.11));
    // (106: 1.4 -> 0.9 of the room's ambient: "a little visible in dark lighting", owner)
    // (125: not on heads' torn rims and limb ends: there our skin carries on from his, and his skin shader is Unity's Standard with the
    // probe whole (two cube maps, box-projected). Held down, ours was darker and warmer than his beside it in a lit room, a line where his
    // skin ends (capture 20261220-201140: 183 161 142 against his 191 171 156). Seen edge-on it is still cut, below)
    if (!(_TornDown.w > 0.5 && _TornDown.w < 1.5))
        gs.indirect.specular *= min(1.0, (ambL * 0.9 + 0.006) / max(envL, 1e-4));
    // (95) round a wound (holes, exits, caves, gashes, the jaw's gap) his skin as ours stays matte, as his is: where it turns over the edge it
    // faces sideways, and the probe's grazing (Fresnel) reflection drew a pale line along every hole (capture 20261217-200746: 185 on the
    // turn against 135 on his skin; the game's skin shader has no such sheen). Only where it is seen edge-on: face-on, the probe is part of
    // what makes ours match his (cut everywhere, the caved-head sheet drew darker than his skin, bench 95)
    // (106: on heads' torn rims and limb ends too, a little less)
    if (_TornDown.w > 0.5)
    {
        half nv0 = saturate(dot(normalize(s.Normal - s.Bump), viewDir));
        gs.indirect.specular *= lerp(1.0, _TornDown.w > 1.5 ? 0.12 : 0.3, smoothstep(0.45, 0.85, 1.0 - nv0));
    }
    half4 a = LightingStandard(Plain(s), viewDir, gs);
    half3 n = normalize(s.Normal - s.Bump), L = gi.light.dir, Lc = gi.light.color;
    // (the game's blood on skin covers what his skin mirrors as well: a deep red, with a small glint of its own)
    // (125: its diffuse x0.78, as Unity's Standard lights a dielectric (what it doesn't mirror): ours was a third brighter than the
    // game's blood on his skin beside it, capture 20261220-201140: 158 against 119-134, owner: "the color is still off")
    // (only heads' torn rims and limb ends: round wounds it is passed)
    half dif = _TornDown.w > 0.5 && _TornDown.w < 1.5 ? 0.78 : 1.0;
    half3 under = s.Albedo * dif * Lc * saturate(dot(n, L)) + Lc * saturate(dot(n, L)) * pow(saturate(dot(n, normalize(L + viewDir))), 180.0) * 0.30;
    #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
    half away = 1.0 - saturate(dot(n, viewDir));
    under += s.Albedo * dif * gi.indirect.diffuse + gi.indirect.specular * (0.02 + 0.5 * pow(away, 5.0)) * 0.3;
    #endif
    a.rgb = lerp(a.rgb, under, s.Film);
    #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
    half4 c = half4(s.Albedo * 0.3 * Lc * saturate(dot(n, L)), 1);
    half amb = saturate(dot(gi.indirect.diffuse, half3(0.3, 0.59, 0.11)));
    bool sun = dot(_LightColor0.rgb, half3(0.3, 0.59, 0.11)) >= 0.01;
    half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
    half wrap = saturate(dot(n, keyL) * 0.5 + 0.5), air = GoreAir(gi.indirect.diffuse, Lc);
    c.rgb += s.Albedo * (0.75 + 0.25 * amb) * lerp(half3(0.62, 0.48, 0.47), half3(1.0, 1.0, 1.0), wrap);
    c.rgb *= air;
    if (!sun)
    {
        L = normalize(half3(0.6, 0.65, 0.45));
        Lc = (gi.indirect.diffuse * 1.2 + 0.1) * air;
    }
    half F = 0.035 + 0.965 * pow(1.0 - saturate(dot(n, viewDir)), 5.0);
    c.rgb += gi.indirect.specular * min(F * 0.6, 0.25) * s.Gloss * air;
    half nh = saturate(dot(n, normalize(L + viewDir)));
    c.rgb += Lc * (pow(nh, 160.0) * 0.6 + pow(nh, 26.0) * 0.06) * s.Gloss;
    #ifdef CARLFLOW_PIT
    c.rgb *= s.Occlusion;
    #endif
    half4 res = lerp(a, c, s.Flesh);
    #ifdef UNITY_PASS_FORWARDADD
    // (176) a lamp's own pass runs this part as well (149), never the one below: a sheet's blood gave its whole light where it fades into
    // his skin or isn't to be seen at all: a neon red band with a pink edge round every cut under a lamp (owner: "all wounds in the
    // surgery room ... have bright red outlines"; bench TempOpen.Layers with BENCH_LAMP). And round wounds a little less of each lamp
    if (_TornDown.w > 1.5) res.rgb *= lerp(1.0, 0.72, s.Flesh);
    #ifdef CARLFLOW_SEAM
    res.rgb *= 1.0 - s.Seam;      // (Blend One One here: what is under it has had every light already)
    #endif
    #else
    #ifdef CARLFLOW_SEAM
    res.a = 1.0 - s.Seam;         // (Blend SrcAlpha OneMinusSrcAlpha: the rest is what lies under it on the screen)
    #endif
    #endif
    return res;
    #else
    half4 res = a * (1.0 - 0.75 * (1.0 - 0.85 * _CFLampK) * s.Flesh);   // (141: on our maps the lamps light the meat as his skin)
    #ifdef CARLFLOW_SEAM
    res.rgb *= 1.0 - s.Seam;      // (Blend One One here: what is under it has had every light already)
    #endif
    return res;
    #endif
}
void LightingTorn_GI(TornOut s, UnityGIInput data, inout UnityGI gi) { LightingStandard_GI(Plain(s), data, gi); gi.light.color *= SunShadow(); gi.indirect.diffuse = ProbeFix(gi.indirect.diffuse); }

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
// (101) one layer of burnt skin over what lies under it (colours not premultiplied): a soft edge keeps its own colour, not the one under
void BurnOver(inout float3 col, inout float a, float3 c, float k) { float an = k + a * (1.0 - k); col = (c * k + col * a * (1.0 - k)) / max(an, 1e-4); a = an; }
float Cloud(float3 p)
{
    float3 q = float3(dot(p, float3(0.80, 0.36, -0.48)), dot(p, float3(-0.60, 0.48, -0.64)), dot(p, float3(0.0, 0.80, 0.60)));
    return 0.5 * Noise(p + 0.35 * q.zxy) + 0.32 * Noise(q * 2.03 + 7.1) + 0.18 * Noise(p.zxy * 4.1 + q.yzx);
}
// the fine relief of meat: strands and beads of fat
float Meat(float3 c) { return 0.62 * Cloud(c * 1.25) + 0.38 * abs(Noise(c * float3(1.5, 3.6, 1.5) + 3.0) * 2.0 - 1.0); }

// a spot of blood, and what runs down from it
float Spot(float3 p, float4 b, float ragged, float run)
{
    float3 v = p - b.xyz;
    float r = max(b.w, 1e-4), down = dot(v, _TornDown.xyz);
    float3 side = v - _TornDown.xyz * down;
    float d = length(v) / r + (ragged - 0.5) * 1.1;
    float s = length(side) / (r * (0.30 + 0.45 * run)) + saturate(-down / r) * 4.0 + saturate(down / r - 2.0 - 3.0 * run) * 4.0;
    return max(smoothstep(1.0, 0.86, d), smoothstep(1.0, 0.75, s));
}
float Spots(float3 p, float ragged, float run)
{
    float n = _TornWet.w, b = 0;
    if (n > 0.5) b = max(b, Spot(p, _TornB0, ragged, run));
    if (n > 1.5) b = max(b, Spot(p, _TornB1, ragged, run));
    if (n > 2.5) b = max(b, Spot(p, _TornB2, ragged, run));
    if (n > 3.5) b = max(b, Spot(p, _TornB3, ragged, run));
    if (n > 4.5) b = max(b, Spot(p, _TornB4, ragged, run));
    if (n > 5.5) b = max(b, Spot(p, _TornB5, ragged, run));
    if (n > 6.5) b = max(b, Spot(p, _TornB6, ragged, run));
    if (n > 7.5) b = max(b, Spot(p, _TornB7, ragged, run));
    if (n > 8.5) b = max(b, Spot(p, _TornB8, ragged, run));
    if (n > 9.5) b = max(b, Spot(p, _TornB9, ragged, run));
    if (n > 10.5) b = max(b, Spot(p, _TornB10, ragged, run));
    if (n > 11.5) b = max(b, Spot(p, _TornB11, ragged, run));
    return b;
}
// (130) shot holes in our head gore (FlowCore.Heads.Holes.cs): place in the mesh's space, radius; how far from the nearest, in its radii
float4 _TornH0, _TornH1, _TornH2, _TornH3, _TornH4, _TornH5, _TornH6, _TornH7;
float _TornHN;
// (no branches: with them the bundle build sat over half an hour on this shader's last variants)
float HoleOne(float3 p, float4 h, float k) { return length(p - h.xyz) / max(h.w, 1e-4) + step(_TornHN, k) * 9.0; }
float ShotHoleD(float3 p)
{
    float d = min(min(HoleOne(p, _TornH0, 0.5), HoleOne(p, _TornH1, 1.5)), min(HoleOne(p, _TornH2, 2.5), HoleOne(p, _TornH3, 3.5)));
    return min(d, min(min(HoleOne(p, _TornH4, 4.5), HoleOne(p, _TornH5, 5.5)), min(HoleOne(p, _TornH6, 6.5), HoleOne(p, _TornH7, 7.5))));
}

#ifndef CARLFLOW_PIT
// (87) His trunk cut in two (FlowCore.Limbs.Clean.cs, TornLimb.Rim trunk; owner: "if you cut him in half, the base game gore shows").
// The face is flat; each point's edge = how far in from his skin (cm, the nearest place his skin meets the cut), and what lies there is
// worked out here from where it is in his own frame: skin, fat, the muscle wall with the ribs in it (sloping down to the front, cartilage
// by the breastbone), his backbone (body, canal and cord, its arches) in the thick muscle of his back; in his chest the lungs, the heart,
// the mediastinum (aorta, gullet, windpipe), under the diaphragm his liver and stomach; in his belly a dark wet cavity, the great vessels,
// the psoas, kidneys, the hip bones (no guts: owner). His organs are where the game's own anatomy has them (_TornOrg0-4).
// _TornSec0 = the middle (mesh space), w = 1 chest, 2 belly; _TornSec1 = his right, w = a seed; _TornSec2 = up, w = how far his front's
// skin is (m, < 0 not known); _TornSec3 = his back, w = how far behind the middle the backbone's body is (m).
// (Split into small functions that return early: one long else-if chain overflowed the HLSL parser's stack.)
float4 _TornSec0, _TornSec1, _TornSec2, _TornSec3;
float4 _TornOrg0, _TornOrg1, _TornOrg2, _TornOrg3, _TornOrg4;   // heart, liver, stomach, kidneys left / right: x his right, y up, z his back (m); w 1 known
float Ell(float3 p, float3 c, float3 r) { return length((p - c) / r); }
float SeeN(float3 p, float freq, float px) { return lerp(0.5, Noise(p * freq), saturate(1.8 - px * freq * 1.6)); }
struct TrunkCut { float3 col; float sm, bump, blood; };
void TSet(inout TrunkCut c, float3 col, float sm, float bump, float blood) { c.col = col; c.sm = sm; c.bump = bump; c.blood = blood; }
float3 Vessel(float r, float wall) { return r > wall ? float3(0.84, 0.64, 0.58) : float3(0.22, 0.020, 0.020); }

// his backbone and the long muscles along it; false: not there
bool TBackbone(float x, float bz, float y, float e, float inner, bool chest, float rb, float seed, float broad, float grain, float3 bone, float3 marrow, float3 muscle, inout TrunkCut c)
{
    float ax = abs(x), r = length(float2(x, bz)), canalZ = rb + 0.0085, canal = length(float2(x, bz - canalZ));
    if (r < rb)
    {
        // (its body: spongy bone in a thin hard shell; cut along it, the discs between)
        float disc = smoothstep(0.80, 0.86, frac(y / (chest ? 0.026 : 0.034) + seed * 7.0));
        float3 b = lerp(lerp(bone * 0.92, marrow, 0.30 + 0.35 * grain), bone, smoothstep(rb - 0.0030, rb - 0.0012, r));
        TSet(c, lerp(b, float3(0.80, 0.82, 0.78), disc), 0.45, 0.3, 0.10);
        return true;
    }
    if (canal < 0.0085) { TSet(c, lerp(float3(0.84, 0.76, 0.66), float3(0.20, 0.04, 0.04), smoothstep(0.0048, 0.0056, canal)), 0.85, 0.2, 0.05); return true; }      // (the cord, the dark round it)
    // (its arch round the canal, the spine sticking back from it, the bits sticking out sideways: bone, a little rounded)
    float arch = abs(canal - 0.0118) - 0.0034, spine = max(ax - 0.0036, abs(bz - canalZ - 0.026) - 0.020), wing = max(abs(bz - canalZ) - 0.0036, abs(ax - (chest ? 0.020 : 0.023)) - (chest ? 0.010 : 0.013));
    float boneAt = min(min(arch, spine), wing);
    if (boneAt < 0.0) { TSet(c, lerp(bone, marrow, smoothstep(-0.0015, -0.003, boneAt) * 0.6), 0.45, 0.3, 0.15); return true; }
    if (!chest && Ell(float3(ax, 0, bz), float3(0.040, 0, -0.012), float3(0.024, 1, 0.022)) < 1.0) { TSet(c, muscle * 1.06, 0.72, 1.0, 0.30); return true; }      // (the psoas)
    // (the long muscles along his back: a rounded mass each side of the spine, a pale sheet round each)
    float m = Ell(float3(ax, 0, bz), float3(chest ? 0.030 : 0.036, 0, canalZ + 0.012), float3(chest ? 0.030 : 0.040, 1, 0.026));
    if (m < 1.0 && e < inner + 5.0) { TSet(c, lerp(muscle * 0.94, float3(0.74, 0.52, 0.46), smoothstep(0.90, 0.97, m) * 0.6), 0.72, 1.0, 0.2); return true; }
    return false;
}

// the wall: muscle; in his chest the ribs at its inner side, sloping down to the front, cartilage by the breastbone and the breastbone
// itself; in his belly the sheets between the side muscles and his hip bones low down. false: inside it
bool TWall(float x, float y, float z, float e, float fatCm, float inner, bool chest, float zs, float front, float side, float seed, float fine, float broad, float3 bone, float3 marrow, float3 muscle, inout TrunkCut c)
{
    if (e >= inner + (chest ? 0.40 : 0.0)) return false;
    float ax = abs(x);
    TSet(c, muscle, 0.72, 1.0, 0.30);
    if (chest)
    {
        bool sternum = front > 0.6 && ax < 0.024;
        if (sternum)
        {
            // (the breastbone: a flat oval of bone, spongy and red inside)
            float q = length(float2(x / 0.020, (e - (inner - 0.45)) / 0.62));
            if (q < 1.0) TSet(c, lerp(lerp(marrow, bone, smoothstep(0.55, 0.75, q)), muscle, smoothstep(0.88, 1.0, q)), 0.45, 0.3, 0.12);
            return true;
        }
        // (each rib cut aslant: a rounded oval of bone in the wall, red marrow in its middle, the muscle between)
        float rib = frac((y + 0.06 * front - 0.02 * saturate(z / 0.06)) / 0.026 + seed * 3.1);
        float q = length(float2((e - (inner - 0.30)) / 0.52, (rib - 0.20) / 0.17));
        if (q < 1.0)
        {
            float3 rc = lerp(marrow * 0.9, bone, smoothstep(0.45, 0.72, q));
            if (front > 0.55 && ax < 0.09) rc = float3(0.72, 0.74, 0.72) * lerp(0.92, 1.04, fine);      // (cartilage)
            TSet(c, lerp(rc, muscle, smoothstep(0.86, 1.0, q)), 0.45, 0.3, 0.15);
        }
        return true;
    }
    float layer = e - fatCm + 0.12 * (broad - 0.5);
    if (side > 0.45 && (abs(layer - 0.45) < 0.04 || abs(layer - 0.95) < 0.04)) c.col = lerp(c.col, float3(0.80, 0.66, 0.60), 0.4);      // (faint sheets between the side muscles)
    if (y < 0.065 + 0.01 * broad && ax > 0.075 && z > -0.06 && z < zs + 0.03 && e > inner - 0.4) TSet(c, e > inner ? marrow : bone, 0.45, 0.3, 0.12);      // (his hip bone)
    return true;
}

// a cavity: its pale lining, dark and wet in it, fat hanging in it
void TCavity(float e, float inner, float broad, float fine, float lob, float3 fat, inout TrunkCut c)
{
    float lin = smoothstep(inner + 0.55, inner + 0.15, e);
    float3 col = lerp(lerp(float3(0.13, 0.018, 0.018), float3(0.24, 0.04, 0.04), fine), float3(0.70, 0.46, 0.43), lin);
    col = lerp(col, fat * 0.92, smoothstep(0.58, 0.78, broad + 0.25 * (lob - 0.5)) * (1.0 - lin) * 0.8);
    TSet(c, col, 0.9, 0.5, 0.45 * (1.0 - lin));
}

void TLiver(float fine, inout TrunkCut c) { TSet(c, lerp(float3(0.26, 0.05, 0.04), float3(0.36, 0.08, 0.06), fine), 0.86, 0.35, 0.25); }

// under his diaphragm, in the chest's part: the liver, the stomach (a thick pink wall, folds in it), the aorta
void TUnder(float3 P, float3 op, float px, float e, float inner, float aorta, float3 L, float3 S, float broad, float fine, float lob, float3 fat, inout TrunkCut c)
{
    if (Ell(P, L, float3(0.095, 0.070, 0.070)) < 1.0) { TLiver(fine, c); return; }
    float st = Ell(P, S, float3(0.055, 0.060, 0.042));
    if (st < 1.0)
    {
        float3 col = st > 0.78 ? float3(0.70, 0.36, 0.34) : lerp(float3(0.30, 0.07, 0.07), float3(0.58, 0.26, 0.24), smoothstep(0.35, 0.65, SeeN(op, 150.0, px)));
        TSet(c, col, 0.88, 1.0, 0.2);
        return;
    }
    if (aorta < 0.012) { TSet(c, Vessel(aorta, 0.009), 0.85, 0.3, 0.30); return; }
    TCavity(e, inner, broad, fine, lob, fat, c);
}

// his lungs: pink and spongy, darker where they lay low, the airways and vessels cut across
void TLung(float3 op, float px, float broad, float fine, inout TrunkCut c)
{
    // (pink and spongy, mottled finely, darker and redder where they lay low; now and then an airway or a vessel cut across)
    float pores = SeeN(op, 420.0, px), mott = SeeN(op, 170.0, px), vessel = SeeN(op + 3.1, 95.0, px);
    float3 col = lerp(float3(0.76, 0.44, 0.44), float3(0.52, 0.16, 0.17), saturate(smoothstep(0.35, 0.80, broad) * 0.65 + 0.35 * mott));
    col *= lerp(1.0, 0.84, smoothstep(0.50, 0.78, pores));
    float ring = abs(vessel - 0.90);
    if (ring < 0.018) col = lerp(col, float3(0.86, 0.72, 0.66), 0.8);              // (an airway's pale wall)
    else if (vessel > 0.90) col = lerp(col, float3(0.34, 0.05, 0.06), 0.85);         // (.. and what is in it)
    TSet(c, col, 0.6, 1.2, 0.15);
}

void TChest(float3 P, float3 op, float px, float e, float inner, float zs, float rb, float3 H, float3 L, float3 S, float broad, float fine, float lob, float3 fat, inout TrunkCut c)
{
    float x = P.x, y = P.y, z = P.z;
    float yd = lerp(S.y + 0.045, L.y + 0.055, smoothstep(-0.04, 0.04, x)) + 0.012 * (broad - 0.5);      // (the diaphragm)
    float mz0 = zs - rb, hr = Ell(P, H, float3(0.046, 0.052, 0.040));
    float aorta = length(float2(x + 0.022, z - (mz0 - 0.004)));
    if (y < yd) { TUnder(P, op, px, e, inner, aorta, L, S, broad, fine, lob, fat, c); return; }
    if (abs(y - yd) < 0.0035 && hr > 1.0) { TSet(c, float3(0.62, 0.20, 0.17), 0.7, 1.0, 0.3); return; }      // (the diaphragm itself)
    if (hr < 1.0)
    {
        // the heart: thick dark muscle; the left chamber a small round hole in it, the right a crescent in front, both clotted; fat on it in patches
        float3 col = lerp(float3(0.34, 0.06, 0.06), float3(0.46, 0.09, 0.08), fine);
        float sm = 0.7, bump = 1.0, blood = 0.2;
        float lvC = Ell(P, H + float3(-0.010, 0.0, 0.006), float3(0.014, 0.030, 0.012));
        float rvC = Ell(P, H + float3(0.016, 0.0, -0.014), float3(0.024, 0.034, 0.010));
        if (min(lvC, rvC) < 1.0) { col = lerp(float3(0.16, 0.02, 0.02), float3(0.26, 0.04, 0.04), fine); sm = 0.9; bump = 0.3; blood = 0.0; }
        if (hr > 0.90 && broad > 0.52) col = lerp(col, fat * 0.95, smoothstep(0.90, 0.95, hr) * 0.85);
        TSet(c, col, sm, bump, blood);
        return;
    }
    if (aorta < 0.0125) { TSet(c, Vessel(aorta, 0.0095), 0.85, 0.3, 0.30); return; }
    float gullet = length(float2((x - 0.002) * 0.8, z - (mz0 - 0.010)));
    if (gullet < 0.008) { TSet(c, gullet < 0.003 ? float3(0.25, 0.06, 0.06) : float3(0.74, 0.40, 0.38), 0.8, 1.0, 0.3); return; }
    float pipe = length(float2(x, z - (mz0 - 0.030)));
    if (y > H.y + 0.06 && pipe < 0.0105) { TSet(c, pipe > 0.0078 ? float3(0.84, 0.82, 0.76) : float3(0.07, 0.02, 0.02), 0.8, 0.4, 0.05); return; }      // (the windpipe)
    if (abs(x - H.x * 0.35) < 0.016 + 0.006 * broad && z > -0.07 && z < mz0)
    {
        // (the tissue between his lungs: pale pink, fat in patches)
        TSet(c, lerp(float3(0.70, 0.42, 0.38), fat * 0.92, smoothstep(0.55, 0.75, lob) * 0.7), 0.65, 1.0, 0.25);
        return;
    }
    TLung(op, px, broad, fine, c);
}

void TBelly(float3 P, float e, float inner, float zs, float rb, float3 L, float3 KL, float3 KR, float broad, float fine, float lob, float3 fat, float3 bone, float3 marrow, inout TrunkCut c)
{
    float x = P.x, y = P.y, z = P.z, ax = abs(x);
    if (y < 0.065 + 0.01 * broad && ax > 0.075 && z > -0.06 && z < zs + 0.03 && e < inner + 1.4) { TSet(c, e < inner + 1.0 ? marrow : bone, 0.45, 0.3, 0.12); return; }      // (his hip bone)
    float mz0 = zs - rb;
    float aorta = length(float2(x + 0.014, z - (mz0 - 0.010)));
    if (aorta < 0.0115) { TSet(c, Vessel(aorta, 0.0085), 0.85, 0.3, 0.30); return; }
    float cava = length(float2((x - 0.024) * 0.8, z - (mz0 - 0.008)));
    if (cava < 0.0125) { TSet(c, cava > 0.0105 ? float3(0.55, 0.30, 0.36) : float3(0.16, 0.03, 0.06), 0.88, 0.3, 0.30); return; }
    float k = min(Ell(P, KL, float3(0.028, 0.052, 0.022)), Ell(P, KR, float3(0.028, 0.052, 0.022)));
    if (k < 1.0)
    {
        float3 col = lerp(float3(0.36, 0.08, 0.07), float3(0.46, 0.12, 0.10), fine);
        if (k < 0.45) col = float3(0.62, 0.30, 0.28);
        if (k > 0.88) col = fat * 0.95;
        TSet(c, col, 0.8, 1.0, 0.3);
        return;
    }
    if (Ell(P, L, float3(0.095, 0.070, 0.070)) < 1.0) { TLiver(fine, c); return; }
    TCavity(e, inner, broad, fine, lob, fat, c);
}

float3 TrunkInside(float3 op, float e, float px, float broad, float fine, inout float coated, inout float smooth, inout float3 g)
{
    float3 d = op - _TornSec0.xyz;
    float x = dot(d, _TornSec1.xyz), y = dot(d, _TornSec2.xyz), z = dot(d, _TornSec3.xyz);
    float3 P = float3(x, y, z);
    bool chest = _TornSec0.w < 1.5;
    float zs = _TornSec3.w, rb = chest ? 0.0165 : 0.021, seed = _TornSec1.w;
    float3 H = _TornOrg0.w > 0.5 ? _TornOrg0.xyz : float3(-0.018, -0.01, -0.03);
    float3 L = _TornOrg1.w > 0.5 ? _TornOrg1.xyz : float3(0.055, -0.13, -0.01);
    float3 S = _TornOrg2.w > 0.5 ? _TornOrg2.xyz : float3(-0.05, -0.14, -0.02);
    float3 KL = _TornOrg3.w > 0.5 ? _TornOrg3.xyz : float3(-0.055, -0.20, zs - 0.004);
    float3 KR = _TornOrg4.w > 0.5 ? _TornOrg4.xyz : float3(0.055, -0.21, zs - 0.004);
    float front = saturate(-z / 0.08), side = saturate(abs(x) / 0.12);
    float fatCm = (chest ? lerp(0.6, 1.2, max(front, side * 0.7)) : lerp(1.1, 2.6, max(front, side * 0.8))) * (0.8 + 0.4 * broad);
    float wallCm = chest ? lerp(1.0, 2.2, front * (1.0 - side * 0.5)) : lerp(1.5, 0.9, front);
    float inner = fatCm + wallCm;
    float fib = SeeN(op * float3(1.0, 0.3, 1.0), 240.0, px), lob = SeeN(op, 260.0, px), grain = SeeN(op, 330.0, px);
    float3 bone = float3(0.80, 0.72, 0.60) * lerp(0.9, 1.05, fine), marrow = lerp(float3(0.62, 0.26, 0.20), float3(0.45, 0.12, 0.10), grain);
    float3 muscle = lerp(float3(0.36, 0.05, 0.05), float3(0.55, 0.11, 0.09), smoothstep(0.3, 0.7, fine));
    muscle = lerp(muscle, float3(0.66, 0.40, 0.34), smoothstep(0.66, 0.80, fib) * 0.35);
    float3 fat = lerp(float3(0.88, 0.78, 0.56), float3(0.95, 0.88, 0.66), fine);
    TrunkCut c;
    TSet(c, muscle, 0.72, 1.0, 0.30);
    if (e < 0.10) TSet(c, float3(0.86, 0.62, 0.55), 0.5, 1.0, 0.2);                                      // (his skin itself, a pale line)
    else if (e < fatCm) TSet(c, lerp(fat, fat * float3(0.92, 0.70, 0.55), smoothstep(0.6, 0.8, lob) * 0.35), 0.55, 1.0, 0.15);      // (fat, its lobules)
    else if (!TBackbone(x, z - zs, y, e, inner, chest, rb, seed, broad, grain, bone, marrow, muscle, c))
    {
        if (!TWall(x, y, z, e, fatCm, inner, chest, zs, front, side, seed, fine, broad, bone, marrow, muscle, c))
        {
            if (chest) TChest(P, op, px, e, inner, zs, rb, H, L, S, broad, fine, lob, fat, c);
            else TBelly(P, e, inner, zs, rb, L, KL, KR, broad, fine, lob, fat, bone, marrow, c);
        }
    }
    g *= c.bump;
    smooth = c.sm;
    coated = max(coated * 0.5, c.blood * smoothstep(0.50, 0.70, broad + 0.25 * (fine - 0.5)));
    return c.col;
}
#endif

void surf(Input IN, inout TornOut o)
{
    float kind = IN.what.x, edge = IN.what.y * 100.0, sky = IN.what.w;      // (edge in cm)
    float claimA = 1.0;
    if (_TornDown.w > 3.75) { claimA = sky; sky = 1.0; }      // (103: burnt skin: how much of it is this part's, the rest the next part's sheet)
    float3 c = IN.cm;
    float3 blood = _CFColor.rgb * _CFTint.x;
    float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);
    float3 nW = normalize(IN.wn), geo = nW;
    // (which side of it is seen, from the triangle as it lies on screen, not from which way round it is wound: sheets given their
    // normals by hand (pieces of scalp) were wound the other way, so their outside was lit as if from inside, grey or near black:
    // owner, "skin that comes off of him appears to be black/grey")
    float3 fn = cross(ddx(IN.worldPos), ddy(IN.worldPos));
    float behind = dot(fn, _WorldSpaceCameraPos - IN.worldPos) * dot(fn, nW) < 0.0 ? 1.0 : 0.0;
    nW *= 1.0 - 2.0 * behind;
    float broad = Cloud(c * 0.55 + 4.0), fine = Cloud(c * 1.9 + 11.0), see = 1.0, seeSpeck = 1.0;
    if (_TornDown.w > 1.5)
    {
        // (a wound: what is finer than a few pixels left out, as in the hole: CarlFlowFlesh.cginc)
        float px = max(length(ddx(IN.cm)), length(ddy(IN.cm))) * 2.6;
        see = saturate(1.55 - px * 3.1);
        seeSpeck = saturate(1.55 - px * 5.0);
        fine = lerp(0.5, fine, saturate(1.55 - px * 2.8));
    }
    float3 col;
    float wet, smooth, gameB = 0;
    const float s = 0.10;
    float3 g = 0;
    float3 local = (c - _TornS.x * float3(17.0, 11.0, 5.0)) / max(_TornS.y, 1e-4);
    float pxM = max(length(ddx(local)), length(ddy(local)));      // (how much of him a pixel is, m)
    float soak = _TornWet.x, spots = Spots(local, fine, broad);
    // (130: a shot's hole here: ragged, in its radii)
    float hole = ShotHoleD(local) + 0.38 * (Noise(c * 2.3 + 5.0) - 0.5) + 0.18 * (fine - 0.5), holeShow = 0.0;
    float scrape = 0.0;       // (168: a saw's cut: his skin scraped raw beside it)
    float sheetA = -1.0;      // (a gash's sheet: how much of ours shows, the rest is him as the game drew him; < 0: not one)
    float caveShow = 1.0;     // (92: a caved head's sheet: the same, but our skin where it shows)
    float3 burnCol = 0, burnG = 0, burnGlow = 0; float burnS = -1.0, wetB = 0.0;      // (101: burnt skin: its own colour, bump and gloss; < 0: not burnt skin)
    if (kind < 0.5)
    {
        // skin: bloody and bruised towards the tear, speckled farther off
        float3 skin = _TornSkin.rgb;
        float run = Noise(float3(c.x * 1.7, c.y * 0.35, c.z * 1.7) + 2.0);
        float b = smoothstep(1.5, 0.1, edge + 2.6 * (broad - 0.45));
        b = max(b, smoothstep(0.60, 0.66, fine) * smoothstep(4.0, 0.6, edge));
        b = max(b, smoothstep(0.62, 0.70, run) * smoothstep(3.6, 0.6, edge) * 0.95);
        // what got on it since: spots, and what came from the edges
        b = max(b, spots);
        // (down from the torn edge in streaks, each as long as it got)
        float3 q = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.88;
        float far = smoothstep(0.30, 0.78, 0.7 * Noise(q * 0.95 + 8.0) + 0.3 * Noise(q * 2.6 + 3.0));
        b = max(b, smoothstep(0.35, -0.15, edge + 0.5 * (fine - 0.5) - soak * lerp(1.2, 19.0, far)) * step(0.02, soak));
        float bruise = smoothstep(1.1, 0.0, edge) * 0.55;
        // none of that right at the cut, where his own skin goes on below (a line showed there); the game's own
        // blood on his skin runs on over it
        float high = _TornDown.w > 0.5 ? saturate(IN.map.w / max(min(3.0, IN.map.w + edge), 0.05)) : 1.0;
        bool wound = _TornDown.w > 1.5, cave = _TornDown.w > 2.5;
        float speck = lerp(0.5, Noise(c * 5.0 + 3.0), seeSpeck), split = 0;
        // (a head caved in, FleshOpen.Cave.cs: his skin is whole but for the splits, bruised dark over the dent, with blood
        // round the splits and run down from them; edge = from the nearest split, cm)
        if (cave)
        {
            // (lit as Standard it matches his skin (capture 20261215-194139: 204 against 213); the outline was its bruise, pink over
            // all of it: 0.7 darker made it a grey patch instead)
            split = smoothstep(1.7, 0.0, edge + 1.1 * (broad - 0.5) + 0.5 * (fine - 0.5));
            // (a blade's gash, FleshOpen.Gash.cs: a clean cut, the blood close along it)
            bool clean = _TornDown.w > 3.45;
            if (clean) split = smoothstep(0.8, 0.0, edge + 0.5 * (broad - 0.5) + 0.3 * (fine - 0.5));
            b = max(b * smoothstep(0.30, 0.70, split + 0.25 * fine), split * smoothstep(0.32, 0.52, 0.55 * fine + 0.45 * broad + 0.45 * split));
            b = max(b, spots);
            b *= smoothstep(0.04, 0.30, high);
            // (stretched over the dent's walls, kind = 0.4 x how far, it tears: raw and bloody in streaks, not pale sheets)
            float taut = saturate(kind / 0.4);
            float big = Noise(c * float3(0.42, 0.26, 0.42) + 41.0), torn1 = smoothstep(0.52, 0.66, taut * 0.50 + 0.85 * (big - 0.5) + 0.50 * (broad - 0.5) + 0.22 * (fine - 0.5) + 0.12 * run + 0.22 * split) * smoothstep(0.15, 0.6, high);
            b = max(b, torn1);
            // (its outer edge, over the last of the game's dent (< 1.2 mm deep there): his own skin shows through in a ragged line,
            // and the bruise starts right inside it. Our skin went on plain and paler than his to a clean edge: owner, "the head
            // outline is still there")
            float rag = 0.55 + 1.15 * broad + 0.35 * (fine - 0.5);
            #ifndef CARLFLOW_SEAM
            if (edge > 2.2 && kind < 0.05) clip(IN.map.w - rag);
            #endif
            // (bruised round the splits and where it is stretched, and in blotches farther in; the outer 2.5 cm his own skin, so it
            // goes on into his without a line: bruised all over from 1 cm in, it was a pink patch with an outline)
            float inB = smoothstep(rag, rag + 1.4 + 0.8 * fine, IN.map.w);
            float blot = smoothstep(0.40, 0.66, broad + 0.35 * (fine - 0.5));
            float inner = smoothstep(2.5, 6.0, IN.map.w + 2.2 * (broad - 0.5) + 0.8 * (fine - 0.5));
            bruise = max(bruise, max(max(split, taut) * 0.85, inner * blot * 0.75)) * smoothstep(1.2, 2.8, IN.map.w + 1.2 * (fine - 0.5));
            if (clean) bruise *= 0.3;
            // (94) round the gap where his jaw was (3.05): stretched over the deep dent it was torn and blotted all over, dark dots in it: a
            // leopard's skin, nothing like the jaw that came off (owner). One wet coat close to the gap, thinning out over his skin in runs
            // down from it (_TornDown), raw tears only where it is stretched most, a narrow red bruise at its edge
            if (_TornDown.w > 3.02 && _TornDown.w < 3.1)
            {
                float e3 = edge + 0.9 * (broad - 0.5) + 0.35 * (fine - 0.5);
                float3 qd = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.9;
                float streak = smoothstep(0.58, 0.74, 0.7 * Noise(qd * 1.25 + 5.0) + 0.3 * Noise(qd * 3.1 + 9.0));
                // (only down from it: up over his face too they were bars standing on the gap, bench)
                if (_TornGap.w > 0.5) streak *= smoothstep(-0.012, 0.012, dot(c / max(_TornS.y, 1e-4) - _TornGap.xyz, _TornDown.xyz) + 0.006 * (broad - 0.5));
                torn1 *= smoothstep(0.55, 0.85, taut);
                b = max(max(smoothstep(2.0, 0.25, e3), streak * smoothstep(5.5, 0.8, e3)), max(torn1, spots));
                b *= smoothstep(0.04, 0.30, high);
                bruise = 0.6 * smoothstep(1.6, 0.2, e3) * smoothstep(0.1, 0.5, high);
            }
            // (95) a caved head (3.0): the same. Blotches of blood with holes in them and dark dots over all the stretched skin, and bruise
            // in blotches farther in, read as a rash (owner, "the sort of rash texture appears around caved in heads", capture
            // 20261217-200441). Now a wet rim along each split, runs from it, raw tears only where it is stretched most, bruise at the splits
            else if (!clean && _TornDown.w < 3.02)
            {
                float e3 = edge + 0.8 * (broad - 0.5) + 0.3 * (fine - 0.5);
                float3 qd = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.9;
                // (96: owner, "the new effect around caved heads doesn't look very good" (capture 20261217-211958): all the stretched skin was
                // one coat of blood, bumpy at 3 mm, a red sponge cap over his crown. Now: blood welling out of each split, wider in places
                // (a sharp edge: wet blood. Faded over a cm, dark red into his pale skin mixed to a grey haze, bench 95), runs down from
                // it; the rest his skin, bruised darker where it is stretched most)
                float wide = Noise(c * 0.55 + 61.0);
                float W = lerp(0.45, 1.5, wide);
                float rimB = smoothstep(W, W - 0.25, e3);
                float streak = smoothstep(0.64, 0.69, 0.7 * Noise(qd * 1.25 + 5.0) + 0.3 * Noise(qd * 3.1 + 9.0) - 0.30 * smoothstep(0.6, 3.0, e3) - 0.30 * smoothstep(2.8, 1.6, IN.map.w));      // (they end before the sheet's see-through outer band: cut off there they were a line, bench 95)
                if (_TornGap.w > 0.5) streak *= smoothstep(-0.015, 0.015, dot(c / max(_TornS.y, 1e-4) - _TornGap.xyz, _TornDown.xyz) + 0.008 * (broad - 0.5));
                // (no tears of its own: lines along a noise's middle drew loops and squiggles, like letters on him, bench 96)
                torn1 = 0.0;
                b = max(max(rimB, streak), spots);
                b *= smoothstep(0.04, 0.30, high);
                // (bruised: mottled, darkest at the splits and over the most stretched skin, gone before the sheet's outer band so no ring
                // shows; light: wider and darker it drew as grey smudges round the blood, bench 95)
                float mott = smoothstep(0.30, 0.75, 0.6 * broad + 0.4 * fine);
                bruise = (0.40 * smoothstep(2.4, 0.2, e3) + 0.38 * smoothstep(0.55, 0.95, taut) * lerp(0.45, 1.0, mott)) * smoothstep(0.1, 0.5, high);
                bruise *= smoothstep(1.4, 3.4, IN.map.w + 1.0 * (broad - 0.5));
            }
            high = max(high, inB);
            // (92: owner, "there's an outline around caving" (capture 20261217-134949: a 25 cm sheet over a 1.5 cm dent, a shade paler than
            // his skin and blotched pink, its edge a ring round his head). Only our blood, the tears and the bruise by the splits show;
            // elsewhere the sheet is see-through, his skin as the game draws it)
            caveShow = smoothstep(0.04, 0.45, max(max(b, torn1), bruise * 1.3 * smoothstep(0.1, 0.5, max(split, taut))));
            // (a gash, 3.3 an axe's, 3.6 a blade's: only a wet rim of blood along its lips is ours, the rest of the sheet is
            // see-through (sheetA, CARLFLOW_SEAM): his skin, and the blood the game runs from the wound, as the game draws them.
            // Our specks, blots and bruise round the cut looked "like he has a severe rash" (owner, 86); before that the spots and
            // soak streaks of a torn rim reached out in big speckled patches that ended in a hard line)
            if (_TornDown.w > 3.15 && _TornDown.w < 3.75)
            {
                float e2 = edge + (clean ? 0.24 : 0.32) * (broad - 0.5) + (clean ? 0.10 : 0.14) * (fine - 0.5) + (clean ? 0.26 : 0.36) * (Noise(c * 1.9 + 31.0) - 0.5);
                b = smoothstep(clean ? 0.36 : 0.62, clean ? 0.08 : 0.18, e2);
                b *= smoothstep(0.5, 1.8, IN.map.w + 0.5 * (broad - 0.5));
                split = smoothstep(clean ? 0.5 : 0.9, 0.0, e2);
                // (168) a saw's (3.4): bitten and scraped raw along both lips, blood wide in places and run down from it, as round our torn
                // holes (owner: "with the saw cuts, i feel like it could be made more gruesome, it doesnt look like our cuts")
                if (_TornDown.w > 3.36 && !clean)
                {
                    float wide = Noise(c * 0.62 + 61.0);
                    float e4 = edge + 0.80 * (wide - 0.5) + 0.36 * (broad - 0.5) + 0.24 * (fine - 0.5), W = lerp(0.30, 1.15, wide);
                    float3 qd = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.9;
                    float streak = smoothstep(0.63, 0.68, 0.7 * Noise(qd * 1.25 + 5.0) + 0.3 * Noise(qd * 3.1 + 9.0) - 0.20 * smoothstep(0.5, 3.4, e4));
                    if (_TornGap.w > 0.5) streak *= smoothstep(-0.010, 0.020, dot(c / max(_TornS.y, 1e-4) - _TornGap.xyz, _TornDown.xyz) + 0.006 * (broad - 0.5));
                    b = max(smoothstep(W, W - 0.22, e4), streak * step(e4, 3.4));
                    b *= smoothstep(0.6, 1.6, IN.map.w + 0.5 * (broad - 0.5));
                    scrape = smoothstep(0.55, 0.20, edge + 0.40 * (broad - 0.5) + 0.34 * (fine - 0.5)) * smoothstep(0.36, 0.50, 0.4 * wide + 0.6 * fine);
                    split = smoothstep(1.2, 0.0, e4);
                }
                bruise = 0.0;
                high = 1.0;
                sheetA = saturate(b);
            }
            // (101) burnt skin (FleshOpen.Burn.cs, _TornDown.w 3.9): the game draws the burn's own colours (red, then pale and leathery,
            // then black); ours over that is see-through but for what the game has none of: blisters (uv2.x = + their height share x 0.0009;
            // burst: -), the dead skin come off in patches (map.w 5..35: raw under it; 2..5: its loose edge curled up), and the charred crust
            // curled up along the splits (edge = from the nearest split, cm). kind = 0.08 x how burnt (the game's stage 0..5)
            // (113) crushed skin (FleshOpen.Burn.cs with Crush, _TornDown.w 4.4): over a part a machine pressed flat, covering the game's own
            // flattened look (clay-like facets). kind = 0.08 x how far it is pressed in (0..5); edge = from the nearest split (cm); map.w as a
            // burn's peeled patches: the skin torn off the mashed flesh (5..35 under it, 2..5 its torn edge)
            if (_TornDown.w > 4.2)
            {
                float stage = kind / 0.08, mw = IN.map.w;
                clip(dot(normalize(IN.wn), normalize(_WorldSpaceCameraPos - IN.worldPos)) + 0.15);
                float fB = lerp(0.5, Cloud(c * 2.2 + 9.0), see);
                float mott = smoothstep(0.25, 0.80, 0.55 * broad + 0.45 * fine);
                float sN = stage + 0.35 * (fB - 0.5) + 0.5 * (mott - 0.5);
                float3 skinC = _TornSkin.rgb;
                float3 tint = lerp(blood / max(max(blood.r, max(blood.g, blood.b)), 0.02), float3(1.0, 0.42, 0.60), red);      // (a bruise is blood under his skin)
                // reddened, then bruised purple-red in blotches, dark and taut where it is pressed flattest
                float3 baseC = lerp(skinC, skinC * float3(1.0, 0.74, 0.72), smoothstep(0.2, 1.2, sN));
                // (115: owner, "it looks a bit weird ... could be more gruesome": a pale pink sheet with grey-purple blotches. Darker, sooner)
                baseC = lerp(baseC, skinC * tint * lerp(0.54, 0.36, mott), smoothstep(0.8, 2.2, sN));
                // (bench 113: one even dark maroon read as a stain: blotches of near-black blood under it and redder purple between)
                float blotD = smoothstep(0.40, 0.70, Cloud(c * 0.9 + 37.0) + 0.3 * (fB - 0.5));
                baseC = lerp(baseC, skinC * tint * lerp(lerp(0.38, 0.28, fB), 0.12, blotD) * float3(1.0, 0.80, 1.0), smoothstep(2.1, 3.6, sN));
                // scraped where it was dragged under the plate: the top of his skin rubbed off, raw pink-red and wet, in streaks
                float scrape = smoothstep(0.60, 0.70, Cloud(float3(c.x * 0.9, c.y * 2.6, c.z * 0.9) + 71.0) + 0.15 * (fine - 0.5)) * smoothstep(1.9, 3.0, sN);
                baseC = lerp(baseC, lerp(float3(0.58, 0.15, 0.12), float3(0.40, 0.06, 0.05), fine), scrape * 0.85);      // (115: raw and wet, not pale: pale pink flecks read as chipped paint, bench)
                // burst vessels: fine dark red dots, thick where it is bruised (none finer than a few pixels: far off they go)
                float pet = smoothstep(0.70, 0.78, lerp(0.5, Cloud(c * 7.5 + 19.0), seeSpeck)) * smoothstep(0.9, 1.9, sN) * (1.0 - 0.5 * smoothstep(3.6, 4.6, sN));
                baseC = lerp(baseC, skinC * tint * 0.22, pet * 0.8);
                // blood seeping out where it is crushed hardest, in smears
                float3 coatC = (blood - 0.75 * min(blood.r, min(blood.g, blood.b))) * lerp(1.25, 0.95, fine);
                float seep = smoothstep(0.48, 0.56, 0.55 * broad + 0.45 * fine + 0.25 * (sN - 3.0)) * smoothstep(2.0, 3.0, sN);
                // (115) blood squeezed into the creases of his flattened skin, and run along them
                float crease = smoothstep(0.40, 0.30, Cloud(c * 2.4 + 13.0) + 0.10 * (fine - 0.5)) * smoothstep(1.8, 3.0, sN);
                seep = max(seep, crease * 0.9);
                baseC = lerp(baseC, coatC, seep * 0.92);
                float baseS = lerp(0.36, 0.52, smoothstep(2.0, 4.0, sN));      // (taut, shiny)
                baseS = lerp(baseS, 0.74, seep);
                baseS = lerp(baseS, 0.66, scrape * (1.0 - seep));
                float baseA = smoothstep(0.03, 0.32, stage);      // (113 bench: from ~1 mm pressed in solid: the game's flattened edge showed through a fading sheet)
                float wM = max(fwidth(mw) * 0.9, 0.06);
                float raw = smoothstep(5.0 - wM, 5.0 + wM, mw);
                float lipE = smoothstep(2.25 - wM, 2.25 + wM, mw) * (1.0 - raw);
                float crust = smoothstep(0.42, 0.22, edge + 0.12 * (fine - 0.5) + 0.08 * (broad - 0.5));
                // the flesh it was torn off: mashed dark red meat, yellow fat squeezed up through it in places, blood over it
                float3 rawC = lerp(float3(0.40, 0.055, 0.05), float3(0.62, 0.15, 0.12), smoothstep(0.30, 0.75, broad + 0.3 * (fine - 0.5)));
                rawC = lerp(rawC, float3(0.86, 0.70, 0.40), smoothstep(0.70, 0.80, lerp(0.5, Cloud(c * 3.3 + 47.0), see)) * 0.75);
                rawC = lerp(rawC, coatC * 0.8, smoothstep(0.55, 0.70, Cloud(c * 1.4 + 23.0)) * 0.6);
                float3 lipC = lerp(skinC * tint * 0.45, coatC, 0.55);      // (its torn edge: bruised skin, bloody at the tear)
                float3 crustC = coatC * lerp(0.75, 0.55, fine);             // (a split's rim: torn skin wet with blood)
                float aAcc = baseA;
                burnCol = baseC;
                BurnOver(burnCol, aAcc, rawC, raw);
                BurnOver(burnCol, aAcc, lipC, lipE * 0.95);
                BurnOver(burnCol, aAcc, crustC, crust);
                burnS = lerp(baseS, 0.80, raw);
                burnS = lerp(burnS, 0.62, lipE);
                burnS = lerp(burnS, 0.78, crust);
                // rumpled where it is pressed flat, a grain on the mashed flesh
                float wr = Cloud(c * 2.4 + 13.0), wr2 = Noise(c * 9.5 + 7.0);
                float3 gw = (float3(Cloud((c + float3(s, 0, 0)) * 2.4 + 13.0), Cloud((c + float3(0, s, 0)) * 2.4 + 13.0), Cloud((c + float3(0, 0, s)) * 2.4 + 13.0)) - wr) / s;
                float3 gr2 = (float3(Noise((c + float3(s, 0, 0)) * 9.5 + 7.0), Noise((c + float3(0, s, 0)) * 9.5 + 7.0), Noise((c + float3(0, 0, s)) * 9.5 + 7.0)) - wr2) / s;
                burnG = (gw * (0.35 * smoothstep(2.0, 4.0, sN) * (1.0 - raw) * (1.0 - seep * 0.6) + 0.6 * lipE + 0.5 * crust) + gr2 * (0.30 * raw)) * see;
                b = 0.0; bruise = 0.0; split = 0.0; high = 1.0;
                sheetA = saturate(aAcc) * claimA;
                wetB = max(max(raw, seep), max(crust, scrape * 0.7));
            }
            else if (_TornDown.w > 3.75)
            {
                float stage = kind / 0.08, bl = IN.what.z / 0.0009, mw = IN.map.w;
                // (103: seen from behind (the far side of a blister seen low, the sheet past his outline): nothing. It writes no depth, and
                // drawn after the near side it painted over it)
                // (only what clearly faces away: edge-on, at his outline, the game's burn under it showed as a dark line, bench 103)
                clip(dot(normalize(IN.wn), normalize(_WorldSpaceCameraPos - IN.worldPos)) + 0.15);
                // (103) the burn itself, ours over all of the part (owner: "replacing all the burning for the base game"): his skin reddened,
                // a wet deep red, mottled red and white, waxy white, leathery tan, brown, then charred black with grey ash; a slow mottle and a
                // finer one moving the stage about, so it is uneven and its edge ragged. Nothing finer than a few pixels (far off: static)
                // (104: the slow mottle is in the stage itself now, worked out in his skin's bind space, the same on both sheets where two parts
                // meet; each sheet's own here differed and drew a line between them: owner, "the burns seem segmented". Only a fine one is left)
                float mB = Cloud(c * 0.8 + 3.0), fB = lerp(0.5, Cloud(c * 2.2 + 9.0), see);
                float sN = stage + 0.16 * (fB - 0.5);
                float3 skinC = _TornSkin.rgb;
                float3 baseC = lerp(skinC, skinC * float3(1.0, 0.66, 0.60), smoothstep(0.15, 1.1, sN));
                baseC = lerp(baseC, float3(0.78, 0.34, 0.30), smoothstep(1.0, 2.0, sN));
                // (deeper: mottled red and pale, waxy, then yellowish leather: a plain white read as his own unburnt skin, bench 103)
                float waxy = smoothstep(2.5, 3.4, sN + 0.7 * (fB - 0.5));
                baseC = lerp(baseC, lerp(float3(0.70, 0.25, 0.22), float3(0.86, 0.72, 0.58), waxy), smoothstep(1.9, 2.5, sN));
                baseC = lerp(baseC, float3(0.70, 0.54, 0.35) * lerp(0.92, 1.06, fB), smoothstep(3.3, 4.1, sN));
                baseC = lerp(baseC, float3(0.30, 0.17, 0.10) * lerp(0.90, 1.06, fB), smoothstep(3.9, 4.5, sN));
                baseC = lerp(baseC, float3(0.030, 0.025, 0.022), smoothstep(4.35, 4.85, sN));
                float leath = smoothstep(3.3, 4.2, sN), charK = smoothstep(4.4, 4.9, sN);
                if (sN > 4.3)
                {
                    // grey ash in patches, and the char crazed in places: fine cracks between plates (cells ~1.3 cm), cooked meat dark red-brown
                    // in them (everywhere and redder it was a net over all of it, bench 103)
                    baseC = lerp(baseC, float3(0.26, 0.25, 0.24), smoothstep(0.66, 0.78, Cloud(c * 1.3 + 71.0)) * smoothstep(4.7, 5.0, sN) * 0.45);
                    float3 cp = c * 0.78 + 5.0, ci = floor(cp), cf = cp - ci;
                    float f1 = 9.0, f2 = 9.0;
                    for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                    {
                        float3 cc = ci + float3(x, y, z);
                        float3 pt = float3(x, y, z) + 0.15 + 0.7 * float3(Hash(cc), Hash(cc + 17.31), Hash(cc + 41.77)) - cf;
                        float dd = dot(pt, pt);
                        if (dd < f1) { f2 = f1; f1 = dd; } else if (dd < f2) f2 = dd;
                    }
                    float gapC = sqrt(f2) - sqrt(f1);      // (0 on a crack, in cells)
                    float wC = 0.035 + 0.04 * fB;
                    float crk0 = (1.0 - smoothstep(wC * 0.4, wC, gapC)) * charK * see * smoothstep(0.42, 0.62, Cloud(c * 0.45 + 33.0));
                    baseC = lerp(baseC, lerp(float3(0.28, 0.09, 0.05), float3(0.13, 0.06, 0.04), smoothstep(4.6, 5.0, sN)), crk0 * 0.70);
                    // (104) ash: white-grey flakes lying on the char in small drifts, more on what faces up (it settles there), a paler dust
                    // between; owner, "the fully burnt, blackened effect could look a little better (maybe some bits of white or such, like ash)"
                    float up = saturate(normalize(IN.wn).y * 0.8 + 0.35);
                    float drift = smoothstep(0.50, 0.70, Cloud(c * 0.9 + 91.0) + 0.25 * (up - 0.5));
                    float flake = smoothstep(0.65, 0.72, lerp(0.5, Cloud(c * 4.2 + 57.0), see)) * (1.0 - crk0);
                    float ashK = smoothstep(4.55, 4.95, sN);
                    baseC = lerp(baseC, float3(0.36, 0.35, 0.33), drift * 0.22 * ashK);
                    baseC = lerp(baseC, lerp(float3(0.58, 0.56, 0.52), float3(0.80, 0.78, 0.74), Hash(floor(c * 4.2) + 3.0)), flake * (0.45 + 0.5 * drift) * ashK * up);
                    // embers: while the part is still hot the cracks glow orange, flickering, and die down over half a minute
                    float hot = _TornHeat.x * charK;
                    if (hot > 0.002)
                    {
                        float fl = 0.65 + 0.35 * Noise(float3(c.xy * 0.6, _Time.y * 1.7 + _TornHeat.y));
                        float deepC = 1.0 - smoothstep(wC * 0.15, wC * 0.6, gapC);
                        float3 eC = lerp(float3(0.9, 0.18, 0.02), float3(1.0, 0.55, 0.12), deepC * fl);
                        burnGlow = eC * (crk0 * deepC * 2.2 + 0.25 * smoothstep(0.72, 0.9, Cloud(c * 1.6 + 5.0)) * (1.0 - drift)) * hot * fl;
                    }
                }
                float baseS = lerp(0.34, 0.56, smoothstep(1.0, 1.8, sN));
                baseS = lerp(baseS, 0.30, smoothstep(2.3, 3.0, sN));
                baseS = lerp(baseS, 0.14, leath);
                baseS = lerp(baseS, 0.12, charK);
                float weep = smoothstep(1.3, 1.9, sN) * (1.0 - smoothstep(2.4, 3.0, sN)) * 0.6;
                float baseA = smoothstep(0.10, 0.80, stage);
                // (blister: bl 0.5 at its foot, 1 its middle; burst: the same negative. Straight across the foot, so cut there per pixel)
                float wB = max(fwidth(bl) * 0.9, 0.015), wM = max(fwidth(mw) * 0.9, 0.06);
                float aD = smoothstep(0.5 - wB, 0.5 + wB, bl), dome = saturate((bl - 0.5) * 2.0);
                float aB = smoothstep(0.47 - wB, 0.47 + wB, -bl), burst = saturate((-bl - 0.47) * 2.0);
                float raw = smoothstep(5.0 - wM, 5.0 + wM, mw);
                float lipE = smoothstep(2.25 - wM, 2.25 + wM, mw) * (1.0 - raw);
                float crust = smoothstep(0.42, 0.22, edge + 0.12 * (fine - 0.5) + 0.08 * (broad - 0.5));      // (whole over the split's lid round its edge: a red halo, bench 101)
                float wr = Cloud(c * 2.4 + 13.0), wr2 = Noise(c * 9.5 + 7.0);      // (wrinkles off a rotated noise: the plain one drew a grid, bench 101)
                float mott = smoothstep(0.25, 0.80, 0.55 * broad + 0.45 * fine);
                // blister: a thin roof over pale yellow fluid, see-through (the burn under it shows, the thinner the more: round its foot),
                // a whitish rim where the roof lifts off, wet and glossy (bench 101: opaque and matte they looked like grains of rice)
                float3 blis = lerp(float3(0.93, 0.78, 0.58), float3(0.96, 0.86, 0.68), smoothstep(0.3, 1.0, dome));
                float footR = smoothstep(0.0, 0.06, dome) * (1.0 - smoothstep(0.10, 0.30, dome));
                blis = lerp(blis, float3(0.95, 0.91, 0.86), footR * 0.7);
                // the raw base where it came off: pink-red, wet, a little darker in patches, a yellow film of fibrin over some, fine
                // pinpricks of blood (bench 101: dark blots all over it looked like a cut sausage)
                float3 rawC = lerp(float3(0.88, 0.46, 0.42), float3(0.76, 0.28, 0.25), mott * 0.8);
                rawC = lerp(rawC, float3(0.86, 0.72, 0.50), smoothstep(0.66, 0.80, Noise(c * 1.2 + 33.0)) * 0.30);
                rawC = lerp(rawC, blood, smoothstep(0.76, 0.82, lerp(0.5, Cloud(c * 6.0 + 5.0), seeSpeck)) * 0.40);
                rawC = lerp(rawC, float3(0.48, 0.20, 0.14) * lerp(0.85, 1.1, broad), smoothstep(3.9, 4.8, stage) * 0.65);      // (burning on: it cooks, dull dark red-brown)
                // a burst one: its roof fallen in, wrinkled grey-white, torn off the raw base in a few big holes (bench 101: a fine noise
                // cut there drew a checkerboard)
                float roof = smoothstep(0.40, 0.50, Cloud(c * 1.7 + 21.0) + 0.30 * (0.6 - burst));
                float3 burstC = lerp(rawC, lerp(float3(0.70, 0.62, 0.50), float3(0.82, 0.74, 0.60), smoothstep(0.3, 0.7, wr)), roof);      // (103: yellowish, dull: grey-white and glossy over its wrinkles it was tin foil, bench 103)
                // the loose edge of dead skin: thin, white-grey, browner the deeper the burn; whole (bench 101: holes in it drew confetti)
                float3 lipC = lerp(float3(0.86, 0.82, 0.75), float3(0.55, 0.42, 0.30), smoothstep(3.2, 4.4, stage)) * lerp(0.88, 1.04, broad);
                // the crust along a split: black-brown, dull
                float3 crustC = lerp(float3(0.035, 0.026, 0.020), float3(0.17, 0.095, 0.060), smoothstep(0.30, 0.80, 0.5 * wr + 0.5 * fine));
                float aL = lipE * lerp(0.78, 0.95, smoothstep(0.3, 0.7, broad));
                // (each over the last, its soft edge in its own colour: mixed with the next one's it drew a pale ring round each split and a dark
                // one round each blister, bench 101)
                // (103: over our own burn now, not the game's: a blister's roof shows the burn under it, the thinner the more)
                float aAcc = baseA;
                burnCol = baseC;
                BurnOver(burnCol, aAcc, blis, saturate(aD * lerp(0.60, 0.82, dome) + footR * 0.15));
                BurnOver(burnCol, aAcc, burstC, aB);
                BurnOver(burnCol, aAcc, rawC, raw);
                BurnOver(burnCol, aAcc, lipC, aL);
                BurnOver(burnCol, aAcc, crustC, crust);
                // its gloss: fluid under a taut roof and the weeping base shine; dead skin and char are dull
                burnS = lerp(baseS, lerp(0.92, lerp(0.70, 0.38, roof), aB), max(aD, aB));
                burnS = lerp(burnS, 0.78, raw);
                burnS = lerp(burnS, 0.30, aL);
                burnS = lerp(burnS, 0.12, crust);
                // wrinkles: burst roofs and loose edges; a fine grain on the raw base; the char cracked; leathery skin and char uneven
                float featA = saturate(max(max(aD, aB), max(max(raw, aL), crust)));
                float3 gw = (float3(Cloud((c + float3(s, 0, 0)) * 2.4 + 13.0), Cloud((c + float3(0, s, 0)) * 2.4 + 13.0), Cloud((c + float3(0, 0, s)) * 2.4 + 13.0)) - wr) / s;
                float3 gr2 = (float3(Noise((c + float3(s, 0, 0)) * 9.5 + 7.0), Noise((c + float3(0, s, 0)) * 9.5 + 7.0), Noise((c + float3(0, 0, s)) * 9.5 + 7.0)) - wr2) / s;
                burnG = (gw * (0.55 * aB * roof + 1.0 * aL + 1.6 * crust + (0.30 * leath + 0.22 * charK) * (1.0 - featA)) + gr2 * (0.12 * raw + 0.15 * aB)) * see;
                b = 0.0; bruise = 0.0; split = 0.0; high = 1.0;
                sheetA = saturate(aAcc) * claimA;
                wetB = max(raw, weep * (1.0 - featA));
                burnGlow *= 1.0 - featA;
            }
        }
        // (a wound: no clean red band round it, but blood in blots that thin out over his skin; what hangs loose is covered)
        else if (wound)
        {
            // (more of it on one side than on another)
            // (92: owner, "the rash thing is gone around melee, but around gunshot wounds it's still there": blots of blood with dark
            // clots and a bruise all over the rim. Now as a gash's: a wet ragged rim along the torn edge, a few spots near it, a little
            // bruise right at it, his skin beyond; thinning out towards the cut, where his own skin goes on)
            float e2 = edge + 0.40 * (broad - 0.5) + 0.22 * (fine - 0.5) + 0.12 * (speck - 0.5);
            b = smoothstep(0.95, 0.30, e2);
            b = max(b, spots * smoothstep(1.6, 0.5, e2));
            // (95: owner, "just a sort of red line around the wounds": the same width all round. Now wide in places, down to the torn
            // edge alone in others, and runs down from its lower side as the blood came out)
            if (_TornDown.w < 2.1)
            {
                float wide = Noise(c * 0.55 + 61.0);
                float e4 = edge + 1.10 * (wide - 0.5) + 0.30 * (broad - 0.5) + 0.20 * (fine - 0.5);
                float W = lerp(0.45, 1.35, wide);
                b = smoothstep(W, W - 0.30, e4);      // (a sharp edge, as on the caved heads: a soft one mixed to grey)
                float3 qd = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.9;
                float streak = smoothstep(0.64, 0.69, 0.7 * Noise(qd * 1.25 + 5.0) + 0.3 * Noise(qd * 3.1 + 9.0) - 0.16 * smoothstep(0.6, 4.5, e4));
                if (_TornGap.w > 0.5) streak *= smoothstep(-0.010, 0.020, dot(c / max(_TornS.y, 1e-4) - _TornGap.xyz, _TornDown.xyz) + 0.006 * (broad - 0.5));
                b = max(b, streak * step(e4, 4.5) * step(0.45, wide + 0.3 * (fine - 0.5)));
                b = max(b, spots * smoothstep(1.4, 0.4, e4));
            }
            b *= smoothstep(0.04, 0.30, high + 0.15 * (broad - 0.5));
            b = max(b, 1.0 - sky);
            bruise = 0.55 * smoothstep(1.1, 0.2, e2 + 0.3 * (broad - 0.5)) * smoothstep(0.05, 0.4, high);
            // (87: where a round went out of him, _TornDown.w 2.2: only a wet rim of blood along its turned-out lips is ours, the
            // rest of the sheet is see-through (sheetA, CARLFLOW_SEAM): his skin and the game's blood on it as the game draws them.
            // Bruised and blotted like a torn hole, its rim stood out pale round it in the bench)
            if (_TornDown.w > 2.1)
            {
                // (its lips are his skin turned out: blood only at their torn ends, a few mm. Blood all over them drew a dark band
                // round it like a rubber ring, bench 87)
                float e2 = edge + 0.08 * (broad - 0.5) + 0.05 * (fine - 0.5);
                b = smoothstep(0.26, 0.05, e2);
                b = max(b, spots * smoothstep(0.8, 0.2, e2));
                b = max(b, 1.0 - sky);
                bruise = 0.0;
                // (sheetA here: how much of ours shows. None where it comes up out of his skin (~0.33 cm above the cut, map.w), all of
                // it from a mm or two above that, so no line shows where the one ends and the other begins. Its lips stay whole: see-
                // through, those in front of the hole showed what lay behind them, bench 87)
                sheetA = smoothstep(0.33, 0.50, IN.map.w + 0.06 * (broad - 0.5) + 0.03 * (fine - 0.5));
            }
        }
        // (towards the cut, where his own skin goes on: it thins out in blots, none right at it. Cut off along one ragged line,
        // a solid red stopped there as if painted on: owner, "a visible blood cutoff line at head wounds")
        // (107: soaked through, lying in a pool, the blood still ended in one long even line where his own skin takes over: owner, "there's
        // a visible cutoff where the head gore ends and the original carl's head was" (capture 20261218-195112). The slow noise hardly changes
        // along the cut. Now it ends in runs of different lengths (a noise that keeps along the way blood runs), 0.3-3 cm short of the cut,
        // thinning a little before it stops)
        else
        {
            float3 qr = c - _TornDown.xyz * dot(c, _TornDown.xyz) * 0.85;
            float runs = 0.6 * Noise(qr * 1.4 + 23.0) + 0.4 * Noise(qr * 3.3 + 5.0);
            float lvl = high * 0.80 - 0.13 - (0.40 * broad + 0.20 * fine + 0.55 * (runs - 0.5));
            b *= smoothstep(-0.03, 0.03, lvl) * lerp(0.6, 1.0, smoothstep(0.0, 0.22, lvl)) * smoothstep(0.01, 0.08, high);
        }
        bruise *= smoothstep(0.0, 0.6, high);
        float filmB = 0, filmOwn = 0;
        float4 gameFilm = 0;
        if (_TornWet.y > 0.5)
        {
            // (only where it is known on the game's map, fading out where it isn't, and not on bits of it stretched across a seam of
            // that map: those drew stripes)
            float perCm = length(fwidth(IN.map.xy)) / max(length(fwidth(IN.cm)), 1e-5);
            float known = smoothstep(0.55, 0.95, IN.map.z) * smoothstep(0.08, 0.04, perCm);
            filmOwn = known;
            gameFilm = FilmTexel(IN.map.xy);
        }
        skin = lerp(skin, skin * (cave ? lerp(float3(0.70, 0.40, 0.46), float3(0.46, 0.17, 0.21), split * 0.8 + 0.2 * broad) : wound ? float3(0.80, 0.34, 0.31) : float3(0.72, 0.36, 0.38)), bruise * red);
        // (as the game's blood on skin: a deep, clean red)
        float3 coat = (blood - 0.75 * min(blood.r, min(blood.g, blood.b))) * lerp(1.60, 1.30, fine);
        if (wound)
        {
            // (thick in places, so thin in others that his skin shows; it stands in beads, and catches the light)
            float thin = smoothstep(0.42, 0.62, 0.40 * broad + 0.60 * fine), lump = lerp(0.5, Noise(c * 3.1), see), clot = smoothstep(0.56, 0.68, 0.55 * lump + 0.45 * Noise(c * 1.5 + 27.0));
            // (a gash's lips: one wet rim, not dark dots in it: bench 87)
            if (sheetA >= 0.0) { thin = 0.0; clot *= 0.2; }
            else if (_TornDown.w < 2.1) { thin *= 0.4; clot *= 0.3; }      // (92: a hole's rim: no dark dots in it either)
            else if (_TornDown.w > 2.9 && _TornDown.w < 3.1) { thin *= 0.3; clot *= 0.12; coat *= lerp(1.0, 0.80, smoothstep(0.45, 0.75, broad)); }      // (94: round his jaw's gap: a coat, no dots; 95: a caved head's too)
            coat = lerp(coat * 0.82, lerp(coat, skin * float3(0.80, 0.20, 0.17), red), thin * 0.75);
            coat *= lerp(1.0, 0.42, clot);
            g = (float3(Noise((c + float3(s, 0, 0)) * 3.1), Noise((c + float3(0, s, 0)) * 3.1), Noise((c + float3(0, 0, s)) * 3.1)) - Noise(c * 3.1)) / s * lerp(0.8, 1.3, clot) * saturate(b) * see;
            if (_TornDown.w > 2.9 && _TornDown.w < 3.02) g *= 0.15;      // (96: a caved head's blood smooth and wet, as the game's on his skin: bumpy at 3 mm it was a red sponge)
            if (burnS >= 0.0) g = burnG;                                 // (101: burnt skin: its own wrinkles and grain)
        }
        // (the game's blood here just as it draws it on his skin beside, our own over it)
        float3 hueB = blood / max(max(blood.r, max(blood.g, blood.b)), 0.02);
        float frayB = 0.5 + 0.30 * (fine - 0.5) + 0.20 * (broad - 0.5);
        if (!wound)
        {
            // (124) heads' torn rims and limb ends: our blood on his skin laid INTO the game's film and drawn as it draws its own (its
            // colour, edge and light): one blood. Our own deep red coat over it, lit as flesh, was darker than the game's blood beside it
            // (capture 20261220-185340: 115 against its 160) and both showed at once, the game's spots and our blotches (owner: "a blood
            // effect that plays on head gore that doesnt match the fluid blood the base game puts on his body ... both effects appear at
            // the same time and overlap")
            float ours = saturate(b) * lerp(0.05, 0.45, saturate(0.55 * broad + 0.45 * fine));
            float4 t = gameFilm * filmOwn;
            float had = max(t.r, t.b) + t.g;
            t.r = max(t.r, t.b) + ours; t.b = 0.0;
            t.a = had > ours ? gameFilm.a : _SkinClock - max(_CFChunkT.x - _TornS.z, 0.0);
            filmB = GameBlood(t, frayB, 1.0, hueB, red, skin);
            b = 0.0;
        }
        else if (filmOwn > 0.0) filmB = GameBlood(gameFilm, frayB, filmOwn, hueB, red, skin);
        col = lerp(skin, coat, saturate(b) * 0.97);
        wet = saturate(b);
        if (burnS >= 0.0) { col = burnCol; wet = wetB; }
        #ifdef CARLFLOW_SEAM
        // (a gash's: how much of it shows is its alpha, none of our skin, on either side. An exit wound's lips are his skin)
        if (sheetA >= 0.0 && _TornDown.w > 2.5)
        {
            float3 rawS = lerp(float3(0.50, 0.105, 0.090), float3(0.80, 0.42, 0.35), smoothstep(0.35, 0.80, 0.55 * fine + 0.45 * broad));
            rawS = lerp(blood * (0.45 + dot(rawS, float3(0.3, 0.59, 0.11)) * 1.6), rawS, red);
            col = burnS >= 0.0 ? burnCol : lerp(coat, rawS, scrape * 0.90); filmB = 0.0;
        }
        else
        #endif
        if (behind > 0.5)
        {
            // (its underside, where a flap or a piece is turned over: the inside of his skin, raw and bloody)
            float3 raw = lerp(float3(0.78, 0.50, 0.38), float3(0.56, 0.16, 0.13), smoothstep(0.35, 0.70, broad + 0.35 * (fine - 0.5)));
            col = lerp(raw, blood * lerp(1.1, 0.8, fine), smoothstep(0.50, 0.80, 0.6 * fine + 0.4 * broad) * 0.85);
            wet = max(wet, 0.75);
            filmB = 0;
        }
        smooth = max(lerp(0.22, 0.78, wet), 0.42 * filmB);
        gameB = filmB;
    }
    else
    {
        float h = Meat(c);
        g = (float3(Meat(c + float3(s, 0, 0)), Meat(c + float3(0, s, 0)), Meat(c + float3(0, 0, s))) - h) / s;
        float3 meat = lerp(float3(0.20, 0.018, 0.020), float3(0.50, 0.085, 0.070), smoothstep(0.30, 0.72, h));
        float strand = smoothstep(0.66, 0.78, Noise(c * float3(2.2, 5.5, 2.2) + 19.0));
        meat = lerp(meat, float3(0.66, 0.40, 0.34), strand * 0.5);
        float coated = smoothstep(0.44, 0.62, broad + 0.25 * (fine - 0.5));
        float jawLin = 0.0;
        smooth = 0.72;
        #ifndef CARLFLOW_PIT
        if (kind < 1.5 && _TornSec0.w > 0.5)             // his trunk cut in two: what lies where (87)
        {
            meat = TrunkInside(local, edge, pxM, broad, fine, coated, smooth, g);
        }
        else
        #endif
        if (kind < 1.5)                                  // the torn edge: skin, a little fat, meat
        {
            float3 fat = lerp(float3(0.62, 0.40, 0.22), float3(0.82, 0.64, 0.42), smoothstep(0.3, 0.7, fine));
            float fatty = 0.34;
            #ifdef CARLFLOW_PIT
            fatty = lerp(0.20, 0.62, _TornPool.z);
            meat *= lerp(float3(1.12, 1.05, 1.0), float3(0.50, 0.42, 0.62), _TornPool.w * (0.45 + 0.75 * broad));
            #endif
            // (a limb cut off by a blade, _TornDown.w 1.2: a thick ring of fat round it, hardly any blood on the face)
            bool cutEnd = _TornDown.w > 1.1 && _TornDown.w < 1.5;
            if (cutEnd) fatty = 0.95;
            float f = smoothstep(0.02, 0.07, edge) * smoothstep(fatty, fatty - 0.20, edge + 0.20 * (broad - 0.5));
            f = max(f, smoothstep(0.60, 0.68, fine) * 0.75);
            #ifndef CARLFLOW_PIT
            if (_TornDown.w > 1.5) { f *= lerp(0.45, 1.0, smoothstep(0.35, 0.60, broad)); fat *= float3(0.95, 0.80, 0.74); }
            #endif
            meat = lerp(meat, fat, f * (cutEnd ? 0.95 : 0.8));
            coated *= cutEnd ? lerp(0.55, 0.20, f) : 0.85;
        }
        else if (kind < 2.5)                             // bone, streaked with blood, its skin torn off in patches
        {
            meat = float3(0.78, 0.70, 0.57) * lerp(0.82, 1.04, fine);
            meat = lerp(meat, float3(0.52, 0.16, 0.13), smoothstep(0.50, 0.62, Cloud(c * 0.9 + 31.0)) * 0.75);
            g *= 0.25;
            coated = max(smoothstep(0.50, 0.60, broad), smoothstep(0.35, 0.0, edge) * 0.6);
            #ifdef CARLFLOW_PIT
            // (bone far down lies in blood: bare it looked grey)
            coated = max(coated, smoothstep(0.80, 0.42, sky + 0.25 * (fine - 0.5)));
            meat = lerp(meat, float3(0.58, 0.22, 0.17), smoothstep(0.36, 0.60, broad) * 0.55);
            #endif
            smooth = 0.45;
        }
        else if (kind < 3.6)                             // where it broke: spongy, soaked
        {
            float pore = smoothstep(0.46, 0.26, Noise(c * 5.5));
            meat = lerp(float3(0.74, 0.58, 0.45), float3(0.44, 0.09, 0.07), saturate(0.8 * pore + 0.95 * smoothstep(0.40, 0.56, fine)));
            g *= 0.8;
            coated *= 0.85;
            smooth = 0.5;
        }
        else if (kind < 4.5)                             // the inside: its lining, scraps of brain still on it
        {
            meat = lerp(float3(0.60, 0.40, 0.35), float3(0.42, 0.13, 0.12), smoothstep(0.35, 0.65, broad));
            float scrap = smoothstep(0.52, 0.60, Cloud(c * 1.1 + 17.0));
            float fold = 1.0 - smoothstep(0.0, 0.16, abs(Noise(c * 2.6 + 5.0) - 0.5));
            meat = lerp(meat, lerp(float3(0.74, 0.52, 0.48), float3(0.40, 0.10, 0.10), fold), scrap);
            g *= 0.6 + 0.6 * scrap;
            coated *= 0.8;
        }
        #ifndef CARLFLOW_PIT
        else if (kind > 9.3)                             // (168) the smooth end of a bone out of its joint, or the joint's cup: pale gristle, wet, hardly any blood holds on it
        {
            meat = lerp(float3(0.80, 0.75, 0.66), float3(0.70, 0.62, 0.56), smoothstep(0.35, 0.75, broad));
            meat = lerp(meat, float3(0.62, 0.24, 0.20), smoothstep(0.60, 0.72, Cloud(c * 0.8 + 41.0)) * 0.55);
            g *= 0.10;
            coated = max(smoothstep(0.60, 0.68, broad + 0.10 * (fine - 0.5)) * 0.8, smoothstep(0.45, 0.05, edge));
            smooth = 0.80;
        }
        else if (kind > 8.8)                             // (168) muscle his skin was pulled off: long fibres along it (edge: how far round, cm; g across them), pale sheets between bundles
        {
            float across = edge * 1.0, along = dot(local, normalize(cross(cross(nW, float3(0.31, 0.90, 0.29)), nW) + 1e-4)) * 100.0;
            float wav = 0.35 * Noise(float3(along * 0.55, across * 0.5, 3.0));
            float big = Noise(float3((across + wav) * 1.15, along * 0.13, 7.0)), fib = Noise(float3((across + wav) * 6.5, along * 0.45, 17.0)), thr = Noise(float3((across + wav) * 17.0, along * 0.9, 27.0));
            float gap = smoothstep(0.09, 0.0, abs(big - 0.5));
            meat = lerp(float3(0.25, 0.030, 0.028), float3(0.54, 0.105, 0.085), saturate(0.15 + 0.55 * fib + 0.45 * thr - 0.1));
            meat = lerp(meat, float3(0.74, 0.50, 0.42), smoothstep(0.62, 0.80, 0.6 * thr + 0.4 * fib) * 0.45 * see);
            meat = lerp(meat, float3(0.70, 0.46, 0.36), gap * smoothstep(0.42, 0.60, broad) * 0.7);
            float lobes = smoothstep(0.60, 0.68, fine) * smoothstep(0.45, 0.62, Cloud(c * 0.7 + 51.0));
            meat = lerp(meat, float3(0.80, 0.60, 0.36), lobes * 0.75);
            g *= 0.35;
            coated *= 0.55;
            smooth = 0.70;
        }
        #endif
        else if (kind > 5.5 && kind < 6.5)               // (8) the underside of his skin peeled off (FleshOpen.PeelFlap): fat in yellow lobules, thin and red
        {                                                //     between them; pale where it tore off the fat (his skin's own underside); red meat at its torn edge
            float3 q = c * 2.2 + 0.9 * float3(Noise(c * 1.1), Noise(c * 1.1 + 5.0), Noise(c * 1.1 + 9.0)), i0 = floor(q), f0 = frac(q), v1 = 0;      // (bent: not a honeycomb)
            float d1 = 9.0, d2 = 9.0, id1 = 0;
            for (int iz = -1; iz <= 1; iz++)
                for (int iy = -1; iy <= 1; iy++)
                    for (int ix = -1; ix <= 1; ix++)
                    {
                        float3 o3 = float3(ix, iy, iz), cell = i0 + o3, h3 = float3(Hash(cell), Hash(cell + 17.0), Hash(cell + 41.0));
                        float3 v = o3 + 0.15 + 0.7 * h3 - f0;
                        float d = dot(v, v);
                        if (d < d1) { d2 = d1; d1 = d; v1 = v; id1 = h3.x; } else if (d < d2) d2 = d;
                    }
            d1 = sqrt(d1); d2 = sqrt(d2);
            float sept = (1.0 - smoothstep(0.03, 0.12, d2 - d1)) * see * lerp(0.25, 0.65, Noise(c * 0.8 + 3.0));
            float3 lob = lerp(float3(0.70, 0.52, 0.36), float3(0.80, 0.66, 0.48), lerp(0.5, id1, see));      // (as the fat in the hole: CarlFlowFlesh.cginc)
            float bare = smoothstep(0.54, 0.68, broad + 0.20 * (fine - 0.5));
            meat = lerp(lob, float3(0.50, 0.17, 0.14), sept);
            meat = lerp(meat, lerp(float3(0.72, 0.46, 0.40), float3(0.55, 0.20, 0.17), smoothstep(0.55, 0.75, fine)), bare);
            float tornE = smoothstep(0.45, 0.05, edge + 0.25 * (broad - 0.5));
            meat = lerp(meat, float3(0.52, 0.11, 0.09), tornE * 0.75);
            g = v1 * (2.0 * 2.2 * 0.30) * (1.0 - bare) * (1.0 - tornE) * see + g * 0.25;
            coated = max(max(coated, tornE * 0.7), smoothstep(0.42, 0.52, 0.45 * broad + 0.55 * fine) * 0.75);      // (as bloody as the hole)
            // (93: his scalp torn back off a caved-in head (and his jaw's): little fat under it, soaked in blood: bright orange read as leaves)
            if (_TornDown.w > 2.9 && _TornDown.w < 3.15) { meat = lerp(meat, float3(0.46, 0.13, 0.11), 0.45); coated = max(coated, 0.50 + 0.30 * smoothstep(0.3, 0.7, fine)); }
            smooth = 0.66;
        }
        else if (kind > 6.5 && kind < 7.5)               // (91) a tooth (his jaw broken loose, FleshOpen.Jaw.cs): ivory, blood from the gum round its root (edge: cm from it)
        {
            float3 ivory = lerp(float3(0.70, 0.62, 0.47), float3(0.88, 0.83, 0.70), smoothstep(0.30, 0.75, fine));
            meat = ivory * lerp(0.90, 1.03, Noise(c * 1.7 + 11.0));
            float gum = smoothstep(0.30, 0.0, edge + 0.12 * (broad - 0.5));
            coated = max(gum * 0.85, smoothstep(0.60, 0.72, 0.55 * broad + 0.45 * fine) * 0.55);
            g *= 0.12;
            smooth = 0.80;
        }
        else if (kind > 8.5 && kind < 8.7)               // (94) inside the gap where his jaw was (FleshOpen.Jaw.cs): torn muscle where it hung on, the lining of his mouth
        {                                                //     above it, the one going over into the other per pixel (map.w = 10 + cm on the lining's side; edge = cm in)
            float sd = (IN.map.w - 10.0) + 0.30 * (broad - 0.5) + 0.18 * (fine - 0.5);
            jawLin = smoothstep(-0.10, 0.10, sd);
            float deep = edge;
            // the lining: wet, pink-red, darker going down his throat; ridges across the roof of his mouth behind his teeth
            float3 lining = lerp(float3(0.62, 0.22, 0.22), float3(0.80, 0.40, 0.38), smoothstep(0.30, 0.70, broad + 0.20 * (fine - 0.5)));
            float rid = (0.5 + 0.5 * sin((deep * 2.1 + 0.35 * Noise(c * 1.6 + 7.0)) * 6.2832)) * smoothstep(2.6, 0.8, deep) * see;
            lining *= lerp(0.90, 1.08, rid);
            lining *= lerp(1.0, 0.28, smoothstep(0.6, 3.6, deep + 0.4 * (broad - 0.5)));
            // torn muscle: bundles running down (as it hung), dark between them, pale sinew here and there, clots
            float al = dot(c, _TornDown.xyz);
            float3 ac = c - _TornDown.xyz * al;
            float bundle = smoothstep(0.30, 0.62, Noise(ac * 3.4 + al * 0.35 + 13.0));
            // (as the jaw's own torn meat, which the owner liked: lumps light and dark, pale strands, a little fat; murky under a coat of blood before)
            float3 mus = meat * lerp(0.78, 1.12, bundle);
            mus = lerp(mus, float3(0.70, 0.46, 0.40), smoothstep(0.70, 0.80, Noise(ac * 6.0 + al * 0.5 + 3.0)) * 0.40 * see);
            mus = lerp(mus, float3(0.74, 0.52, 0.34), smoothstep(0.63, 0.71, fine) * smoothstep(0.35, 0.6, broad) * 0.55);
            float clotM = smoothstep(0.62, 0.74, Noise(c * 1.3 + 51.0));
            mus = lerp(mus, float3(0.17, 0.012, 0.012), clotM * 0.7);
            meat = lerp(mus, lining, jawLin);
            g = lerp(g * 0.9, g * 0.35, jawLin);
            coated = lerp(max(coated * 0.6, 0.12 + 0.30 * smoothstep(0.45, 0.75, fine)), coated * 0.3, jawLin);
            smooth = lerp(0.50, 0.86, jawLin);           // (the meat duller: on the dent's steep walls its glints were white scribbles, bench)
        }
        else if (kind > 7.5 && kind < 8.5)               // (91) his gums, tongue, the roof of his mouth and his throat: wet, pink-red, dark going down the throat (edge: cm in)
        {
            float3 lining = lerp(float3(0.62, 0.22, 0.22), float3(0.80, 0.40, 0.38), smoothstep(0.30, 0.70, broad + 0.20 * (fine - 0.5)));
            // (93: rough only on his tongue, kind 8.3; gums and lining smooth and wet, blood in a few runs over them, not blotched all over)
            float tongue = saturate((kind - 8.12) * 8.0), papillae = smoothstep(0.45, 0.80, Noise(c * 19.0 + 23.0)) * see * tongue;
            meat = lerp(lining, lining * 0.86, papillae);
            meat *= lerp(1.0, lerp(0.92, 1.06, smoothstep(0.35, 0.65, broad)), tongue);
            meat *= lerp(1.0, 0.30, smoothstep(0.5, 3.5, edge));
            g *= 0.5;
            coated *= 0.30;
            smooth = 0.84;
        }
        else                                             // a shred: sinew and meat
        {
            meat = lerp(meat, float3(0.70, 0.40, 0.36), smoothstep(0.40, 0.62, fine) * 0.7);
            coated *= 0.7;
        }
        float lum = dot(meat, float3(0.3, 0.59, 0.11));
        bool tooth = kind > 6.5 && kind < 7.5 || kind > 9.3;           // (91: stays ivory whatever colour the blood is)
        if (kind < 1.5 || (kind > 3.6 && !tooth)) meat = lerp(blood * (0.45 + lum * 1.6), meat, red);
        // (105: bone and its broken edge too, but only what is red on them (blood streaks, soaked marrow): with CARL Blood Colors these stayed
        // red bands along a purple skull, owner: "some of the gore remains uncolored"; ivory stays ivory)
        else if (!tooth) meat = lerp(meat, blood * (0.45 + lum * 1.6), (1.0 - red) * smoothstep(0.12, 0.30, meat.r - max(meat.g, meat.b)));
        float3 stain = blood / max(max(blood.r, max(blood.g, blood.b)), 0.02);
        meat = lerp(meat, meat * stain, tooth ? 0.06 : 0.25);
        // (soaked: more and more of it under blood, in the end dripping with it)
        float over = lerp(0.80, 0.34, soak);
        float more = max(spots, smoothstep(over, over + 0.12, broad + 0.22 * (fine - 0.5)) * step(0.02, soak));
        if (tooth) more *= 0.5;
        if (kind > 7.5 && kind < 8.5) more *= 0.45;
        if (kind > 8.5 && kind < 8.7) more *= lerp(0.9, 0.45, jawLin);
        coated = max(coated, more);
        col = lerp(meat, blood * lerp(1.15, 0.8, fine), coated * 0.9);
        // (96: down a hole in him, the sky nearly shut (his backbone pulled out of his neck, a bone's hollow): dark, whatever light falls
        // in; lit, the hole his spine came out of drew pale grey in the bench. No other meat has its sky that low)
        if (kind < 1.5) col *= lerp(1.0, 0.16, smoothstep(0.30, 0.04, sky));
        g *= 1.0 - 0.35 * more;
        wet = max(coated, 0.6);
        smooth = lerp(smooth, 0.84, coated);
        if (_TornDown.w > 2.5) smooth *= 0.72;           // (a caved-in head's flaps: wide and smooth, they mirrored the sky like glass)
    }
    #ifdef CARLFLOW_PIT
    float under = _TornPool.x > 0.5 ? _TornPool.y - IN.worldPos.y + (broad - 0.5) * 0.001 : -1.0, pool = smoothstep(0.0, 0.0012, under);
    col = lerp(col, blood * lerp(1.0, 0.55, saturate(under / 0.014)), pool);
    g *= 1.0 - pool;
    wet = max(wet, pool);
    smooth = lerp(smooth, 0.95, pool);
    #endif
    // (130) a shot's hole: a torn rim of his head is shot right through (a ring of torn meat and blood round it); a sheet of ours over his
    // dents shows the hole's dark inside and its torn edge, ours even in its see-through band (the game's crater under it is held small)
    {
        float ringH = smoothstep(2.1, 1.05, hole), insideH = smoothstep(1.0, 0.70, hole);
        float3 meatH = blood * lerp(float3(0.42, 0.30, 0.30), float3(0.62, 0.40, 0.38), fine);
        col = lerp(col, meatH, ringH * 0.85);
        col = lerp(col, blood * 0.05 + 0.008, insideH);
        wet = max(wet, ringH);
        smooth = lerp(smooth, 0.82, ringH);
        g *= 1.0 - insideH;
        holeShow = smoothstep(2.0, 1.6, hole) * step(1.5, _TornDown.w);
    }
    g = mul((float3x3)unity_ObjectToWorld, g);
    g /= max(length(unity_ObjectToWorld._m00_m10_m20), 1e-5);
    nW = normalize(nW - 0.30 * (g - nW * dot(g, nW)));
    #ifdef CARLFLOW_PIT
    nW = normalize(lerp(nW, float3(0.0, 1.0, 0.0), pool * 0.96));
    #endif
    o.Bump = geo - nW;
    float dry = saturate((_CFChunkT.x - _TornS.z) / max(_CFChunkT.y, 1.0));
    o.Albedo = saturate(col * lerp(1.0, 0.62, dry * wet));
    o.Emission = burnGlow;
    o.Metallic = 0;
    if (kind < 0.5 && _TornDown.w > 1.5) smooth = max(lerp(0.22, 0.78, smoothstep(0.35, 0.95, wet)), 0.42 * gameB);
    if (kind < 0.5 && burnS >= 0.0) smooth = burnS;
    o.Smoothness = smooth * lerp(1.0, 0.45, dry * wet) * saturate(_CFTint.y + 0.2);
    o.Occlusion = lerp(0.45, 1.0, sky);
    #ifdef CARLFLOW_PIT
    o.Occlusion = lerp(sky, max(sky, 0.75), pool);
    #endif
    o.Flesh = kind < 0.5 ? wet : 1.0;      // (blood on skin as blood: the other way it mirrored the sky, and was purple)
    if (kind < 0.5 && _TornDown.w > 1.5) o.Flesh = smoothstep(0.35, 0.95, wet);      // (a wound: bare skin lit as his is; pale patches stood out where he is in shadow)
    if (behind > 0.5) o.Flesh = 1.0;
    #ifdef CARLFLOW_SEAM
    if (sheetA >= 0.0 && _TornDown.w > 2.5) o.Flesh = 1.0;
    #endif
    if (burnS >= 0.0) o.Flesh = 0.0;      // (103: burnt skin lit as his skin is, our burn now all of it: lit as flesh it glowed in a dark room)
    o.Gloss = _CFTint.y * smooth * lerp(1.0, 0.4, dry * wet) * (kind < 0.5 && burnS < 0.0 ? 0.35 : 1.0);      // (101: blisters and raw burns shine)
    // (170) ripped apart: darker, less of a shine (owner: "The ripping wounds appear too bright")
    { float dimK = _TornDim * ((kind > 6.5 && kind < 7.5) || kind > 9.3 ? 0.4 : kind < 0.5 ? saturate(max(wet, sheetA)) : 1.0); o.Albedo *= 1.0 - dimK; o.Gloss *= 1.0 - 0.6 * dimK; }
    o.Film = gameB;
    o.Alpha = 1;
    o.Seam = 0;
    #ifdef CARLFLOW_SEAM
    // (a sheet of his skin over him, not its flaps nor its underside. A caved head's: its outer band shows him as the game drew
    // him, ours from ~1.45 cm in; ragged, so no ring shows where the one gives way to the other (bench TempOpen.Outline, bloody
    // skin: step 110 at the edge, 8-15 with the band). Its sheet reaches only 2 cm past the game's dent (FleshOpen.Cave
    // Reaches): a wider band showed the dent in its inner part, bench green. A gash's: only the blood along its lips (sheetA);
    // the game's blade wound under it is held flat and small (HoldDent). Seen from behind too: where it stands a hair off his
    // skin at his outline, its back showed as a dotted line, bench 87)
    if ((_TornDown.w > 2.5 || sheetA >= 0.0) && kind < 0.5 && IN.what.z < 0.001)
    {
        float into = IN.map.w + 0.55 * (broad - 0.5) + 0.25 * (fine - 0.5);
        // (92: a caved head's sheet see-through but for blood, tears and bruise where the game draws its dent shallow (what.z = its
        // depth m x 0.01 + 1e-6, FleshOpen.Cave); where it is deeper all ours, so the game's gore in it never shows. 0 = not known)
        float gameMm = (IN.what.z - 1e-6) * 1e5, seeOk = IN.what.z > 5e-7 ? smoothstep(2.7, 0.4, gameMm + 0.6 * (broad - 0.5)) : 0.0;
        // (93: never see-through where the game draws its dent deep, band or not: a sheet that reached a deep dent with its outer band
        // (the caves' sheet beside his jaw's gap, a sector of short reach beside one of long) showed the game's gore there, bench green)
        float deepHere = IN.what.z > 5e-7 ? smoothstep(3.5, 6.0, gameMm) : 0.0;
        o.Seam = sheetA >= 0.0 ? 1.0 - sheetA : 1.0 - max(smoothstep(0.5, 1.45, into), deepHere) * lerp(1.0, caveShow, seeOk);
        o.Seam *= 1.0 - holeShow;      // (130: a shot's hole on it is ours, wherever it is)
        // (88: none of it where none of it shows, in any pass: a faint red over the whole sheet round melee wounds, owner: "a
        // transparent, barely visible bright red tint")
        clip(0.995 - o.Seam);
    }
    #endif
}
#endif
