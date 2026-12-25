// CarlFlow (0.6.4): how brightly the room lights a spot, for blood that used to be near self-lit.
// Blood lying on something (pools, films, wall runs, stains, prints): the game has already drawn
// the floor or wall under it with every light, shadow, light probe and lightmap it has, so its
// brightness there (the pools' GrabPass, a few taps a few cm apart, so the floor's own pattern
// doesn't show through) divided by what a normally lit floor reads is the light the blood gets.
// Things in the air (drops, wound pools on bodies) have nothing under them: they use the level's
// light probes and the sun (with its shadow), like the game's own props.
#ifndef CARLFLOW_ROOM
#define CARLFLOW_ROOM

// (139) 1 on Sanguine's own maps: their light probes are stored in gamma already (the game's skin shader takes them as they are),
// and Unity's ShadeSH9 / ShadeSHPerPixel turn them to gamma once more in a gamma project: our gore came out far too bright. Undone here.
float _CFProbeGamma;
half3 ProbeFix(half3 c) { half3 l = pow(max((c + 0.055) / 1.055, 0.0), 2.4); return lerp(c, l, _CFProbeGamma); }

// (141) our maps are lit by lamps (point / spot lights, drawn in the forward-add pass) and their probes hold only the bounce: organs and
// chunks had no add pass and torn meat took 0.3 of it, so gore lying on the floor there drew near black against his lamp-lit skin.
// 1 on our maps (OurMaps night), 0 elsewhere (the add pass then adds nothing: the lab's look as it was)
float _CFLampK;
sampler2D _CFGrab;   // GrabPass: the scene behind/around the pools
float4 _CFRoom;      // x = strength (0 = old even look), y = floor brightness that reads as full light, z = darkest, w = brightest

static float gRoomL = 1.0;   // set in surf, read by the lighting function (same pixel)

float3 RoomRgb(float3 w)
{
    float4 cp = mul(UNITY_MATRIX_VP, float4(w, 1.0));
    float4 gp = ComputeGrabScreenPos(cp);
    return tex2Dlod(_CFGrab, float4(gp.xy / max(gp.w, 1e-5), 0, 0)).rgb;
}
float RoomLum(float3 w) { return dot(RoomRgb(w), float3(0.3, 0.59, 0.11)); }

// blood over a white floor isn't lit more than over a grey one: past full light it only gains a little
// (at 1.6x the dark red turned a bright raspberry: "the colour of jello")
float RoomScale(float l)
{
    l = clamp(l, _CFRoom.z, _CFRoom.w);
    return l > 1.0 ? 1.0 + (l - 1.0) * 0.3 : l;
}
// the main directional light's shadow at w (1 lit, 0 shadowed) from Unity's screen-space shadow
// map, where this pass has one (the pools' surface shader); else 1 everywhere
float ShadowAt(float3 w)
{
#if defined(CARLFLOW_ROOM_SHADOWS) && defined(SHADOWS_SCREEN) && !defined(UNITY_NO_SCREENSPACE_SHADOWS)
    float4 sp = ComputeScreenPos(mul(UNITY_MATRIX_VP, float4(w, 1.0)));
    return UNITY_SAMPLE_SCREEN_SHADOW(_ShadowMapTexture, float4(sp.xy / max(sp.w, 1e-5), 0, 1));
#else
    return 1.0;
#endif
}

// (96) the sun's shadow for what draws after queue 2500 (a wound's skin and sheets, its pit, organs in it: they must come after
// the game's insides). Unity gives nothing past 2500 the sun's shadow, so where the sun can't reach him (indoors) our skin round a
// hole got the sun his own skin doesn't: a pale ring (owner, "the outlines are still visible"; capture 20261217-211936: 200-227
// against 120-150 all round; bench TempOpen.LipLight "shade": 111 against 42). Its shadow map can't be read then either (bench:
// past 2500 `_ShadowMapTexture` read the same in sun and shade, 0.29; at 2450 1 and 0). So the mod looks itself, with rays from
// each wound towards the sun (FlowCore.Sun.cs), and gives each renderer _CFSunVis: x = how much of the sun reaches it (0..1),
// y = 1 when given (not given: 0, 0 = the full sun, as before). Where Unity gives the shadow itself it is left to Unity.
float4 _CFSunVis;
half SunShadow()
{
#if defined(SHADOWS_SCREEN) || !defined(UNITY_PASS_FORWARDBASE)
    return 1.0;
#else
    return 1.0 - _CFSunVis.y * (1.0 - saturate(_CFSunVis.x));
#endif
}

// w = world position of the blood; taps 4 cm apart along the surface (from the screen-space
// derivatives of w, so it works on floors, walls and ceilings alike)
float RoomLightD(float3 w, float3 du, float3 dv, bool wall);
float RoomLightD(float3 w, float3 du, float3 dv) { return RoomLightD(w, du, dv, false); }

float RoomLight(float3 w) { return RoomLightD(w, ddx(w), ddy(w)); }

// (0.6.4 perf) the derivatives passed in, so a shader can take them up front and run this only
// for pixels it keeps (the floor shader threw most of each tile's pixels away after doing it)
// `wall`: what is painted on it (a sign's letters: dark strokes cm wide) must not show through, so the
// taps lie farther out and the spot's own reading counts for no more than any other
float RoomLightD(float3 w, float3 du, float3 dv, bool wall)
{
    float3 u = du * rsqrt(max(dot(du, du), 1e-12));
    float3 v = dv * rsqrt(max(dot(dv, dv), 1e-12));
    if (_CFRoom.x <= 0.0) return 1.0;
    // the spot itself, a ring of 6 taps 1.2 cm out and two of 4 at 3.5 and 7 cm: only light and
    // shadow come through, not the floor's texture
    float t[15];
    float3 here = RoomRgb(w);
    t[0] = dot(here, float3(0.3, 0.59, 0.11));
    // (perf: the taps' screen places by adding the steps' clip-space offsets to the spot's: one
    // matrix product for all of them instead of one each)
    float4 c0 = mul(UNITY_MATRIX_VP, float4(w, 1.0)), cu = mul(UNITY_MATRIX_VP, float4(u, 0.0)), cv = mul(UNITY_MATRIX_VP, float4(v, 0.0));
    [unroll] for (int k = 0; k < 14; k++)
    {
        float ang = k < 6 ? k * 1.0472 : k * 1.5708 + (k < 10 ? 0.4 : 1.1854);
        float rad = k < 6 ? (wall ? 0.06 : 0.012) : (k < 10 ? (wall ? 0.10 : 0.035) : (wall ? 0.15 : 0.07));
        float4 gp = ComputeGrabScreenPos(c0 + (cu * cos(ang) + cv * sin(ang)) * rad);
        t[k + 1] = dot(tex2Dlod(_CFGrab, float4(gp.xy / max(gp.w, 1e-5), 0, 0)).rgb, float3(0.3, 0.59, 0.11));
    }
    // the MEDIAN of them: a thin bright line (tile grout, a painted stripe) or a dark crack only
    // reaches a few taps and is ignored, while a real shadow's edge stays sharp. (Means of offset
    // taps printed a copy of every line and shadow edge per tap: striped pools, a smeared shadow.)
    // (perf: by a sorting network, Batcher's for 16 less the 16th, 59 compare-swaps of which the
    // compiler keeps those the middle one needs; it counted ranks before: 225 compares a pixel)
    float s[15];
    [unroll] for (int i = 0; i < 15; i++) s[i] = t[i];
    #define CF_CS(a, b) { float lo_ = min(s[a], s[b]); s[b] = max(s[a], s[b]); s[a] = lo_; }
    CF_CS(0,1) CF_CS(2,3) CF_CS(4,5) CF_CS(6,7) CF_CS(8,9) CF_CS(10,11) CF_CS(12,13) CF_CS(0,2) CF_CS(1,3) CF_CS(4,6) CF_CS(5,7) CF_CS(8,10) CF_CS(9,11) CF_CS(12,14)
    CF_CS(1,2) CF_CS(5,6) CF_CS(9,10) CF_CS(13,14) CF_CS(0,4) CF_CS(1,5) CF_CS(2,6) CF_CS(3,7) CF_CS(8,12) CF_CS(9,13) CF_CS(10,14) CF_CS(2,4) CF_CS(3,5) CF_CS(10,12)
    CF_CS(11,13) CF_CS(1,2) CF_CS(3,4) CF_CS(5,6) CF_CS(9,10) CF_CS(11,12) CF_CS(13,14) CF_CS(0,8) CF_CS(1,9) CF_CS(2,10) CF_CS(3,11) CF_CS(4,12) CF_CS(5,13) CF_CS(6,14)
    CF_CS(4,8) CF_CS(5,9) CF_CS(6,10) CF_CS(7,11) CF_CS(2,4) CF_CS(3,5) CF_CS(6,8) CF_CS(7,9) CF_CS(10,12) CF_CS(11,13) CF_CS(1,2) CF_CS(3,4) CF_CS(5,6) CF_CS(7,8)
    CF_CS(9,10) CF_CS(11,12) CF_CS(13,14)
    #undef CF_CS
    float med = s[7];
    // a shadow only ever darkens: where this spot reads clearly darker than the median round it
    // (15 % darker, fully at 30 %) it is in a shadow's edge or a thin shadow (a cat's ears), which
    // the median would wash out, so its own reading is used. Not for what isn't a shadow, or the
    // pool looks like coloured glass with the floor showing in it: a dark line under 2 cm wide
    // (brighter on both sides of it), or something lying under the blood (a bit of flesh, an
    // organ: its hue isn't the floor's).
    if (wall)
    {
        // (a little more of a bright room's light than pools take: near black over a white wall)
        float l = clamp(med / max(_CFRoom.y, 1e-3), _CFRoom.z, _CFRoom.w);
        return lerp(1.0, l > 1.0 ? 1.0 + (l - 1.0) * 0.6 : l, saturate(_CFRoom.x));
    }
    float own = t[0];
    [unroll] for (int q = 1; q < 4; q++) own = max(own, min(t[q], t[q + 3]));
    float3 round4 = RoomRgb(w + u * 0.05) + RoomRgb(w - u * 0.05);
    float3 ca = here / max(here.r + here.g + here.b, 1e-3), cb = round4 / max(round4.r + round4.g + round4.b, 1e-3);
    float redder = smoothstep(0.06, 0.16, ca.r - min(cb.r, 0.45));
    float sh = saturate((0.85 * med - own) / max(0.15 * med, 1e-4)) * (1.0 - redder);
    return lerp(1.0, RoomScale(lerp(med, own, sh) / max(_CFRoom.y, 1e-3)), saturate(_CFRoom.x));
}
// things in the air: ambient (light probes) + the sun where it isn't shadowed
float AirLight(half3 ambient, half3 sun)
{
#ifdef UNITY_PASS_FORWARDADD
    // (149) a lamp's own pass: what this lamp gives here and no more. (Unity's UNITY_LIGHT_FUNCTION_APPLY_INDIRECT is always defined, so the
    // lighting functions' base part runs in these passes too: 142's floor below, and the darkest light, were added once per lamp, also for
    // lamps that don't reach the piece at all; Unity culls spot lamps roughly, and on Night Shift five or six of them counted: the gore glowed.)
    float g = 0.5 * dot(sun, half3(0.3, 0.59, 0.11)) / max((_CFRoom.y > 0.0 ? _CFRoom.y : 0.4) * 0.9, 1e-3);
    g = min(g, max(_CFRoom.w, 1.0));
    return g > 1.0 ? 1.0 + (g - 1.0) * 0.3 : g;
#endif
    if (_CFRoom.x <= 0.0) return 1.0;
    float l = (dot(ambient, half3(0.3, 0.59, 0.11)) + 0.5 * dot(sun, half3(0.3, 0.59, 0.11))) / max(_CFRoom.y * 0.9, 1e-3);
    // (142) on our maps (dark rooms lit by a few lamps) never under half: dark red meat in the dark read as black (owner)
    l = max(l, 0.5 * _CFLampK);
    return lerp(1.0, RoomScale(l), saturate(_CFRoom.x));
}

#endif
