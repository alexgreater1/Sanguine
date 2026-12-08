// CarlFlow (0.6.4): how brightly the room lights a spot, for blood that used to be near self-lit.
// Blood lying on something (pools, films, wall runs, stains, prints): the game has already drawn
// the floor or wall under it with every light, shadow, light probe and lightmap it has, so its
// brightness there (the pools' GrabPass, a few taps a few cm apart, so the floor's own pattern
// doesn't show through) divided by what a normally lit floor reads is the light the blood gets.
// Things in the air (drops, wound pools on bodies) have nothing under them: they use the level's
// light probes and the sun (with its shadow), like the game's own props.
#ifndef CARLFLOW_ROOM
#define CARLFLOW_ROOM

sampler2D _CFGrab;   // GrabPass: the scene behind/around the pools
float4 _CFRoom;      // x = strength (0 = old even look), y = floor brightness that reads as full light, z = darkest, w = brightest

static float gRoomL = 1.0;   // set in surf, read by the lighting function (same pixel)

float RoomLum(float3 w)
{
    float4 cp = mul(UNITY_MATRIX_VP, float4(w, 1.0));
    float4 gp = ComputeGrabScreenPos(cp);
    return dot(tex2Dlod(_CFGrab, float4(gp.xy / max(gp.w, 1e-5), 0, 0)).rgb, float3(0.3, 0.59, 0.11));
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

// w = world position of the blood; taps 4 cm apart along the surface (from the screen-space
// derivatives of w, so it works on floors, walls and ceilings alike)
float RoomLight(float3 w)
{
    float3 du = ddx(w), dv = ddy(w);
    float3 u = du * rsqrt(max(dot(du, du), 1e-12));
    float3 v = dv * rsqrt(max(dot(dv, dv), 1e-12));
    if (_CFRoom.x <= 0.0) return 1.0;
    // two rings of 6 taps, 9 and 22 cm out (the first try, 4 cm, carried the floor's own pattern
    // into the blood, so pools looked see-through): only light and shadow come through, not the
    // floor's texture
    float t[13];
    t[0] = RoomLum(w);
    float s0 = ShadowAt(w);
    [unroll] for (int k = 0; k < 12; k++)
    {
        float ang = k * 1.0472 + (k >= 6 ? 0.5236 : 0.0);
        float rad = k >= 6 ? 0.07 : 0.035;
        float3 tw = w + (u * cos(ang) + v * sin(ang)) * rad;
        t[k + 1] = RoomLum(tw);
        // (sun shadows) a tap on the other side of a shadow's edge from this spot is left out,
        // half of those pushed to each end so the median of the rest is kept: the shadow's own
        // shape (a cat's ears, its sharp edge) comes from the shadow map, not from the taps
        if (abs(ShadowAt(tw) - s0) > 0.5) t[k + 1] = (k & 1) ? 1e4 : -1e4;
    }
    // the MEDIAN of the 13: a thin bright line (tile grout, a painted stripe) or a dark crack only
    // reaches a few taps and is ignored, while a real shadow's edge stays sharp. (Means of offset
    // taps printed a copy of every line and shadow edge per tap: striped pools, a smeared shadow.)
    float med = t[0];
    [unroll] for (int i = 0; i < 13; i++)
    {
        int below = 0;
        [unroll] for (int j = 0; j < 13; j++)
            below += (t[j] < t[i] || (t[j] == t[i] && j < i)) ? 1 : 0;
        if (below == 6) med = t[i];
    }
    // a shadow only ever darkens: where this spot reads clearly darker than the median round it
    // (15 % darker, fully at 30 %) it is in a shadow's edge or a thin shadow (a cat's ears), which
    // the median would wash out, so its own reading is used. Bright thin lines (grout, stripes)
    // read brighter, so they still drop out. (The shadow map test above never ran in the game.)
    float sh = saturate((0.85 * med - t[0]) / max(0.15 * med, 1e-4));
    float l = lerp(med, t[0], sh) / max(_CFRoom.y, 1e-3);
    return lerp(1.0, clamp(l, _CFRoom.z, _CFRoom.w), saturate(_CFRoom.x));
}

// things in the air: ambient (light probes) + the sun where it isn't shadowed
float AirLight(half3 ambient, half3 sun)
{
    if (_CFRoom.x <= 0.0) return 1.0;
    float l = (dot(ambient, half3(0.3, 0.59, 0.11)) + 0.5 * dot(sun, half3(0.3, 0.59, 0.11))) / max(_CFRoom.y * 0.9, 1e-3);
    return lerp(1.0, clamp(l, _CFRoom.z, _CFRoom.w), saturate(_CFRoom.x));
}

#endif
