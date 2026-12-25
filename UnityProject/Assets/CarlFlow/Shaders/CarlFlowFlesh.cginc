// CarlFlow: the flesh in a hole torn in a chest, a belly or a limb (CarlFlowPit.shader draws it; the shape and what its
// points carry: FleshOpen.Make.cs). Not the look of torn heads and limb ends (CarlFlowTorn.cginc): here one looks into it,
// at layers of him cut through, so it lives by how the light falls in: how much of it gets to each bit was worked out
// with the shape (uv2.y), dark places go deep red, not black, and what stands up catches it.
//   uv.x: 1 flesh, 2 bone, 3 where bone broke, 9 the lid (here: meat far behind everything)
//   uv.y: flesh: the layer (1 fat, 2 muscle, 3 torn up, 4 clotted blood, 5 pale: lung, sinew); bone: how far from its broken end (m)
//         (170) under skin peeled off by hand (FleshOpen.Flay.cs) uv.x = 0.998 - 0.9 t: t 0 fat .. 0.5 muscle .. 1 sinew, and tangent.xyz = cm
//         across the fibres there, cm along them, which muscle. Bone (2) with uv.y 3..4 an eye (3 + angle / 2), 5..5.5 a tooth (5.5 its root)
//   uv2:  how hollow it is there (0.5 = flat), how much light gets to it
//   tangent: the way its fibres run; how deep in him (m)
#ifndef CARLFLOW_FLESH_INCLUDED
#define CARLFLOW_FLESH_INCLUDED
#include "CarlFlowBend.cginc"
float4 _CFColor;   // blood colour, in the shader's colour space
float4 _CFTint;    // x = brightness, y = shine
float4 _CFChunkT;  // x = now (s), y = seconds to dry
float4 _TornS;     // x = seed, y = the mesh's units in cm, z = born (s)
float4 _TornWet;   // x = how bloody it has become (0..1)
float _TornDim;    // (170) how much darker (ripped apart, not cut)
float4 _TornDown;  // w = what kind of wound it is (as CarlFlowTorn.cginc; 168: 3.4 = a saw's)
float4 _TornPool;  // blood standing in it: x = 1 on, y = its level (world); z = how fat he is there, w = how dark its meat (0..1)
#ifndef CARLFLOW_HAS_TORNOUT
float4 _TornOut;   // the way out of it (in the mesh's own space), w = how deep it is (m)
#endif
float _TornAcid;   // (172) acid at work in it: foam and slime (0..1)
float4 _TornMid;   // its middle (there too), w = how wide it is (from the middle, m)

struct Input { float3 cm; float3 wn; float4 what; float4 run; float3 worldPos; float facing : VFACE; };
struct FleshOut { fixed3 Albedo; half3 Normal; half3 Emission; half Metallic; half Smoothness; half Occlusion; fixed Alpha; half3 Bump; half Gloss; half3 Broad; half Down; half Far; };

void fleshvert(inout appdata_full v, out Input o)
{
    UNITY_INITIALIZE_OUTPUT(Input, o);
    // (the lid once more, as meat, behind everything in there: seen from the side one looks in over the near edge and out
    // over the far one, past the hole's walls, and the game's own dented skin showed there)
    bool lid = v.texcoord.x > 8.5;
    if (lid) { v.texcoord.xy = float2(1.0, 3.0); v.texcoord1.xy = float2(0.5, 0.40); v.tangent = float4(1.0, 0.0, 0.0, 0.05); }
    o.cm = v.vertex.xyz * _TornS.y + _TornS.x * float3(17.0, 11.0, 5.0);
    float4 bend = BendOf(v.color);
    v.normal = normalize(BentWay(v.normal, bend) + float3(0, 1e-5, 0));
    o.wn = UnityObjectToWorldNormal(v.normal);
    o.what = float4(v.texcoord.xy, v.texcoord1.xy);
    o.run = float4(v.tangent.xyz, v.tangent.w * 100.0);
    float3 wp = mul(unity_ObjectToWorld, float4(Bent(v.vertex.xyz, bend), 1.0)).xyz;
    if (lid) wp += (wp - _WorldSpaceCameraPos) * LidBack(wp, 1.0);
    v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
}

SurfaceOutputStandard PlainFlesh(FleshOut s)
{
    SurfaceOutputStandard q;
    q.Albedo = s.Albedo; q.Normal = normalize(s.Normal - s.Bump + half3(0, 1e-4, 0)); q.Emission = s.Emission;
    q.Metallic = 0; q.Smoothness = s.Smoothness; q.Occlusion = 1; q.Alpha = 1;
    return q;
}
half4 LightingFlesh(FleshOut s, float3 viewDir, UnityGI gi)
{
    #if defined(UNITY_PASS_FORWARDBASE) || defined(UNITY_LIGHT_FUNCTION_APPLY_INDIRECT)
    const half3 lum = half3(0.3, 0.59, 0.11);
    half3 n = normalize(s.Normal - s.Bump + half3(0, 1e-4, 0)), L = gi.light.dir, Lc = gi.light.color;
    half amb = saturate(dot(gi.indirect.diffuse, lum)), sky = s.Occlusion;
    bool sun = dot(_LightColor0.rgb, lum) >= 0.01;
    half3 keyL = sun ? L : normalize(half3(0.25, 1.0, 0.15));
    half air = GoreAir(gi.indirect.diffuse, Lc);
    // it falls in through the opening, most of it from above
    half3 from = normalize(keyL * 0.80 + normalize(mul((float3x3)unity_ObjectToWorld, _TornOut.xyz) + float3(0, 1e-5, 0)) * 0.80 + half3(0, 0.001, 0));
    half wrap = saturate(dot(n, from) * 0.62 + 0.38);
    // All of it as one bowl: the wall under its upper edge lies in shadow, the one across from it is lit, and it goes dark
    // downwards. From two metres off that is all that says how deep it is.
    half bowl = saturate(dot(normalize(s.Broad), from) * 0.95 + 0.12), down = smoothstep(0.22, 0.95, s.Down);
    // (what has gone from flesh to flesh is redder, not just darker: never black in there)
    half3 ao = lerp(half3(0.52, 0.30, 0.30), half3(1, 1, 1), sky) * lerp(half3(1, 1, 1), half3(0.68, 0.50, 0.50), down);
    half3 c = s.Albedo * (0.86 + 0.25 * amb) * lerp(half3(0.40, 0.26, 0.25), half3(1.22, 1.16, 1.12), wrap * (0.45 + 0.55 * wrap)) * lerp(half3(0.60, 0.50, 0.50), half3(1.12, 1.10, 1.08), bowl) * ao;
    c += s.Albedo * 0.35 * Lc * saturate(dot(n, L)) * sky;
    // wet
    half3 Ls = sun ? Lc * 0.8 + gi.indirect.diffuse * 0.3 : gi.indirect.diffuse * 1.2 + 0.1;
    half nv = saturate(dot(n, viewDir)), F = 0.035 + 0.965 * pow(1.0 - nv, 5.0);
    half h1 = saturate(dot(n, normalize(keyL + viewDir))), h2 = saturate(dot(n, normalize(from + viewDir)));
    half seen = (0.45 + 0.55 * sky) * (0.55 + 0.55 * bowl);
    // (from afar the fine glints run together into broad ones)
    c += Ls * ((pow(h1, lerp(260.0, 36.0, s.Far)) * lerp(0.80, 0.14, s.Far) + pow(h1, 40.0) * 0.075) + pow(h2, lerp(120.0, 26.0, s.Far)) * lerp(0.30, 0.07, s.Far) + pow(h2, 24.0) * 0.030) * s.Gloss * seen;
    c += gi.indirect.specular * min(F * 0.7, 0.22) * s.Gloss * seen;
    c = c * air;
    #ifdef CARLFLOW_STILL
    // (176) the lamps (worked out by the mod, FlowCore.Lamps.cs): a hole is drawn once, without a pass a lamp, so under the operating
    // room's lamps its inside stayed black beside skin and blood that got all of their light (owner: "basically pitch black in certain
    // lighting"). What falls in through the opening, shaded as the rest of it: one bowl, darker going down
    half3 lr = _LampRgb.rgb, outW = normalize(mul((float3x3)unity_ObjectToWorld, _TornOut.xyz) + float3(0, 1e-5, 0));
    lr /= 1.0 + 0.30 * dot(lr, lum);
    lr *= lerp(0.8, smoothstep(-0.30, 0.45, dot(outW, _LampDir.xyz)), _LampDir.w);
    half3 fl = normalize(_LampDir.xyz * 0.9 + outW * 0.5 + half3(0, 0.001, 0));
    half lw = saturate(dot(n, fl) * 0.62 + 0.38), lb = saturate(dot(normalize(s.Broad), fl) * 0.95 + 0.12);
    c += s.Albedo * lr * lerp(half3(0.46, 0.30, 0.28), half3(1.0, 0.96, 0.93), lw * (0.45 + 0.55 * lw)) * lerp(half3(0.62, 0.52, 0.52), half3(1, 1, 1), lb) * ao;
    half hl = saturate(dot(n, normalize(_LampDir.xyz + viewDir)));
    c += lr * (pow(hl, lerp(200.0, 36.0, s.Far)) * lerp(0.50, 0.10, s.Far) + pow(hl, 28.0) * 0.045) * s.Gloss * seen * _LampDir.w;
    #endif
    return half4(any(isnan(c)) ? half3(0.20, 0.02, 0.02) : max(c, 0), 1);      // (never a black or white speck)
    #else
    return 0;
    #endif
}
void LightingFlesh_GI(FleshOut s, UnityGIInput data, inout UnityGI gi) { LightingStandard_GI(PlainFlesh(s), data, gi); gi.light.color *= SunShadow(); gi.indirect.diffuse = ProbeFix(gi.indirect.diffuse); }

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
float Ridge(float x) { return 1.0 - abs(2.0 * x - 1.0); }
// the fine relief: strands along the fibres (c: cm; run: along them)
float Relief(float3 c, float3 run, float3 see)
{
    float3 q = c - run * (dot(c, run) * 0.80);
    float h = 0.50 * lerp(0.62, Ridge(Noise(q * 1.7)), see.x) + 0.2698;
    if (see.y > 0.01) h += 0.33 * see.y * (Ridge(Noise(q * 4.1 + 9.0)) - 0.56);
    if (see.z > 0.01) h += 0.17 * see.z * (Noise(q * 9.0) - 0.5);
    return h;
}
// beads packed together: how high it is there (1 the top of one), its slope, the crease between two (0 in it), which one
float Beads(float3 c, out float3 slope, out float crease, out float which)
{
    float3 b = floor(c - 0.5), m1 = 0;
    float f1 = 9.0, f2 = 9.0;
    which = 0.0;
    for (int k = 0; k < 8; k++)
    {
        float3 cell = b + float3(k & 1, (k >> 1) & 1, k >> 2), h = frac(cell * float3(0.1031, 0.1030, 0.0973));
        h += dot(h, h.yxz + 33.33);
        h = frac((h.xxy + h.yxx) * h.zyx);
        float3 d = cell + 0.15 + 0.70 * h - c;
        float q = dot(d, d);
        if (q < f1) { f2 = f1; f1 = q; m1 = d; which = frac(h.x * 7.0 + h.y * 3.0); } else if (q < f2) f2 = q;
    }
    crease = saturate((sqrt(f2) - sqrt(f1)) * 1.9);
    slope = 2.0 * m1;
    return saturate(1.0 - f1 * 1.15);
}

void surf(Input IN, inout FleshOut o)
{
    float kind = IN.what.x, layer = IN.what.y, hollow = IN.what.z * 2.0 - 1.0, sky = IN.what.w;
    float3 c = IN.cm, run = normalize(IN.run.xyz + float3(1e-5, 0, 0));
    float3 blood = _CFColor.rgb * _CFTint.x;
    float red = saturate((_CFColor.r - max(_CFColor.g, _CFColor.b)) * 3.0);
    float3 nW = normalize(IN.wn + float3(0, 1e-5, 0)), geo = nW;
    nW *= IN.facing > 0 ? 1.0 : -1.0;
    // How much of him a pixel covers (cm): patterns finer than a few of those are left out, their mean instead. From where
    // one mostly stands (a pixel is 1-2 mm at 1.5 m) all of this was red static, and it glittered with every step.
    float px = max(length(ddx(IN.cm)), length(ddy(IN.cm))) * 2.6;
    float3 see = saturate(1.55 - px * float3(2.4, 5.8, 9.0)), see1 = saturate(1.55 - px * float3(2.3, 5.3, 3.1));
    float seeBead = saturate(1.55 - px * 4.2), seePore = saturate(1.55 - px * 6.2);
    float broad = 0.62 * Noise(c * 0.62 + 4.0) + 0.38 * lerp(0.5, Noise(c * 1.37 + 8.0), saturate(1.55 - px * 1.37)), fine = 0.6 * lerp(0.5, Noise(c * 2.3 + 11.0), see1.x) + 0.4 * lerp(0.5, Noise(c * 5.3 + 2.0), see1.y);
    // (170: where it lies among the fibres of a muscle laid bare: how that changes over him, per cm)
    bool laid = kind < 0.9995;
    float flay = laid ? saturate((0.998 - kind) / 0.9) : 0.0, pl = 0.0;
    float2 wl = laid ? IN.run.xy : float2(0, 0);
    float3 gW = 0, gL = 0;
    {
        float3 px1 = ddx(IN.cm), py1 = ddy(IN.cm), nn = cross(px1, py1);
        float2 wx = ddx(wl), wy = ddy(wl);
        float nl = length(nn);
        nn /= max(nl, 1e-9);
        float3 r1 = cross(py1, nn), r2 = cross(nn, px1);
        float det = dot(px1, r1);
        det = abs(det) < 1e-9 ? 1e-9 : det;
        gW = (wx.x * r1 + wy.x * r2) / det; gL = (wx.y * r1 + wy.y * r2) / det;
        pl = max(length(float2(wx.x, wy.x)), length(float2(wx.y, wy.y)) * 0.16) * 2.6;
    }
    if (laid) run = float3(1, 0, 0);
    float3 q = c - run * (dot(c, run) * 0.80), col, g;
    float h, rough, coat, gloss, burnt = 1.0;
    const float s = 0.085;
    if (kind < 1.5)
    {
        // which layer: their borders are frayed
        float l = layer < 3.5 ? layer + (broad - 0.5) * 0.75 + (fine - 0.5) * 0.45 : layer;
        float fat = layer < 3.5 ? 1.0 - smoothstep(1.34, 1.52, l) : 0.0, up = layer < 3.5 ? smoothstep(2.2, 2.7, l) : 0.0;
        float clot = layer > 3.5 && layer < 4.5 ? 1.0 : 0.0, pale = layer > 4.5 && layer < 5.5 ? 1.0 : 0.0;
        // (86: his skin cut through, a gash's top: 6 the dermis, 7 the epidermis over it)
        float derm = layer > 5.5 && layer < 6.5 ? 1.0 : 0.0, epi = layer > 6.5 && layer < 7.5 ? 1.0 : 0.0;
        // (93: 8 his brain, pushed up into a caved-in head's split: 8.3 more mashed)
        float brain = layer > 7.5 && layer < 8.8 ? 1.0 : 0.0, mash = saturate((layer - 8.0) / 0.3);
        // (101: the walls of a split in burnt skin, FleshOpen.Burn.cs: 9 the charred crust, 9.3 his skin under it cooked to leather,
        //  9.6 the fat rendered yellow and greasy, 9.85-9.9 the muscle cooked grey-brown)
        float cooked = layer > 8.8 ? 1.0 : 0.0;
        // (fresh-cut fat, a blade's gash: layer 0.7-0.75. Yellow, little blood on it; owner, "melee wounds don't show enough fat")
        float fresh = layer < 0.95 ? 1.0 - smoothstep(0.78, 0.92, layer) * 0.5 : 0.0;
        h = Relief(c, run, see);
        g = (float3(Relief(c + float3(s, 0, 0), run, see), Relief(c + float3(0, s, 0), run, see), Relief(c + float3(0, 0, s), run, see)) - h) / s;
        // muscle: dark between its strands, some of them pale
        col = lerp(float3(0.27, 0.020, 0.022), float3(0.60, 0.095, 0.080), smoothstep(0.26, 0.66, h));
        col = lerp(col, float3(0.76, 0.27, 0.22), smoothstep(0.64, 0.90, h) * 0.60);
        col *= lerp(float3(1.06, 1.02, 1.0), float3(0.70, 0.60, 0.74), _TornPool.w * (0.3 + 0.7 * broad));
        col = lerp(col, float3(0.80, 0.50, 0.43), lerp(0.08, smoothstep(0.66, 0.78, Noise(q * 3.1 + 19.0)), see1.z) * 0.40 * (1.0 - 0.5 * up));
        if (laid)
        {
            // (170) a muscle laid bare: long strands the way it pulls, a thin wet sheet over it in places, pale sinew where it ends or
            // meets the next. Patterns finer than a few pixels go to their mean here as well.
            float3 sc = float3(wl.x, wl.y * 0.16, IN.run.z * 3.7 + _TornS.x * 9.0), se = saturate(1.6 - pl * float3(1.6, 3.6, 7.5));
            const float e = 0.05;
            float n1 = Ridge(Noise(sc * float3(1.9, 1.0, 1.0))), n1b = Ridge(Noise((sc + float3(e, 0, 0)) * float3(1.9, 1.0, 1.0)));
            float n2 = Ridge(Noise(sc * float3(5.1, 1.7, 1.0) + 9.0)), n2b = Ridge(Noise((sc + float3(e, 0, 0)) * float3(5.1, 1.7, 1.0) + 9.0));
            float n3 = lerp(0.5, Noise(sc * float3(12.0, 2.6, 1.0) + 21.0), se.z);
            float hs = 0.46 * lerp(0.6, n1, se.x) + 0.34 * lerp(0.6, n2, se.y) + 0.20 * n3;
            float dw = (0.46 * (n1b - n1) * se.x + 0.34 * (n2b - n2) * se.y) / e;
            float cross1 = lerp(0.5, Noise(float3(wl.x * 0.9, wl.y * 0.55, IN.run.z * 5.1 + 40.0)), see1.x);
            float3 mc = lerp(float3(0.125, 0.010, 0.013), float3(0.345, 0.040, 0.037), smoothstep(0.28, 0.66, hs));
            mc = lerp(mc, float3(0.52, 0.145, 0.115), smoothstep(0.62, 0.86, hs) * 0.55);
            mc *= lerp(0.78, 1.10, cross1);
            // (the sheet over it: milky, in patches)
            mc = lerp(mc, float3(0.47, 0.23, 0.20) * (0.75 + 0.35 * hs), smoothstep(0.56, 0.80, 0.6 * broad + 0.4 * cross1) * 0.40);
            float3 si = lerp(float3(0.40, 0.19, 0.16), float3(0.66, 0.51, 0.44), smoothstep(0.28, 0.72, hs)) * lerp(0.78, 1.06, broad);
            si = lerp(si, float3(0.33, 0.045, 0.042), smoothstep(0.50, 0.70, 0.55 * fine + 0.45 * broad) * 0.72);
            // which it is: their borders frayed along the strands
            float fr = flay + (hs - 0.5) * 0.10 + (fine - 0.5) * 0.12 + (broad - 0.5) * 0.06, sin1 = smoothstep(0.72, 0.84, fr), on1 = smoothstep(0.17, 0.27, fr);
            float3 lc = lerp(mc, si, sin1);
            col = lerp(col, lc, on1);
            fat *= 1.0 - on1; fresh *= 1.0 - on1;
            h = lerp(h, 0.25 + 0.6 * hs + 0.12 * sin1, on1);
            g = lerp(g, gW * dw * lerp(0.85, 0.45, sin1), on1);
        }
        // torn up: bits of everything in it
        col = lerp(col, float3(0.74, 0.46, 0.27) * (0.60 + 0.5 * h), up * smoothstep(0.68, 0.74, fine) * 0.55);
        col = lerp(col, float3(0.70, 0.27, 0.24) * (0.65 + 0.5 * h), up * smoothstep(0.56, 0.68, broad) * 0.60);
        // fat: pale beads packed together, red in the creases, stained where blood ran over it
        if (fat > 0.0)
        {
            // (no two beads alike: pulled out of shape, some big, most small)
            float3 gb, w1 = float3(Noise(c * 1.3 + 40.0), Noise(c * 1.3 + 50.0), Noise(c * 1.3 + 60.0)) - 0.5;
            float crease, which, bead = Beads(c * 3.2 + w1 * 3.0, gb, crease, which), lit = lerp(0.46, saturate(0.62 * bead + 0.38 * crease), seeBead), blots = 0.45 * broad + 0.55 * fine;
            which = lerp(0.5, which, seeBead);
            gb *= seeBead;
            float3 yellow = lerp(float3(0.44, 0.17, 0.13), float3(0.70, 0.50, 0.36), smoothstep(0.05, 0.62, lit)) * lerp(0.86, 1.08, which);
            yellow = lerp(yellow, float3(0.80, 0.65, 0.49), smoothstep(0.70, 1.0, lit) * 0.40);
            // most of it red with blood: some beads all over, the rest in its creases (one or the other: between them it was orange)
            yellow = lerp(yellow, lerp(float3(0.27, 0.022, 0.023), float3(0.47, 0.070, 0.062), smoothstep(0.1, 0.9, lit)), smoothstep(0.36, 0.46, blots + 0.16 * (0.6 - lit) + 0.24 * (which - 0.5)) * lerp(0.95, 0.22, fresh));
            yellow = lerp(yellow, float3(0.84, 0.66, 0.42) * lerp(0.80, 1.05, lit), fresh * 0.45 * smoothstep(0.3, 0.8, lit));
            col = lerp(col, yellow, fat);
            g = lerp(g, gb * 0.70, fat);
            h = lerp(h, 0.35 + 0.65 * lit, fat);
        }
        col = lerp(col, lerp(float3(0.13, 0.005, 0.009), float3(0.32, 0.018, 0.020), smoothstep(0.2, 0.8, h)), clot);
        col = lerp(col, lerp(float3(0.56, 0.17, 0.16), float3(0.86, 0.50, 0.44), smoothstep(0.25, 0.8, h)), pale);
        // his brain: pale grey-pink folds, dark blood in the grooves between, torn into a mash in places
        if (brain > 0.0)
        {
            // (94: as the brain that falls out (CarlFlowOrgan, kind 0): warm pink-beige on its folds, red-brown deep between them, a net
            //  of red vessels over it, blood in patches; folds ~1 cm across. It was pale grey-pink with thin black lines on folds half that
            //  size: owner, "the brain texture inside could use a bit of work to look like the one that falls out")
            float3 bq = c * 1.3 + (float3(Noise(c * 0.6 + 70.0), Noise(c * 0.6 + 80.0), Noise(c * 0.6 + 90.0)) - 0.5) * 2.6;
            float nb = Noise(bq);
            float fold = lerp(0.6, saturate(abs(nb - 0.5) * 2.4), see1.x);
            float top = smoothstep(0.05, 0.75, fold);
            float torn = saturate(smoothstep(0.52, 0.72, broad + 0.25 * (fine - 0.5)) + mash * 0.55);
            float3 gy = lerp(float3(0.34, 0.09, 0.09), float3(0.76, 0.585, 0.545), top) * lerp(0.92, 1.05, fine);
            // the vessels over it: thin winding lines where a second noise crosses its middle, as wide on screen wherever they are
            float3 vp = c * 0.55 + 5.0 + 0.55 * float3(Noise(c * 0.7 + 3.1), Noise(c * 0.7 + 11.7), Noise(c * 0.7 + 23.3));
            float vn = Noise(vp), vs = length(float2(ddx(vn), ddy(vn))) / max(max(length(ddx(vp)), length(ddy(vp))), 1e-6);
            float vein = (1.0 - smoothstep(0.016, 0.032, abs(vn - 0.5) / clamp(vs, 0.45, 2.5))) * smoothstep(0.15, 0.4, fold) * see1.y;
            gy = lerp(gy, float3(0.50, 0.08, 0.09), vein * 0.75);
            gy = lerp(gy, lerp(float3(0.36, 0.06, 0.06), float3(0.62, 0.30, 0.29), fine), torn * 0.75);
            gy = lerp(gy, blood * 0.75, smoothstep(0.60, 0.72, 0.65 * broad + 0.35 * fine) * 0.55);      // (blood over it in patches)
            col = lerp(col, gy, brain);
            h = lerp(h, 0.20 + 0.70 * top, brain);
            float3 gf = (float3(Noise(bq + float3(0.08, 0, 0)), Noise(bq + float3(0, 0.08, 0)), Noise(bq + float3(0, 0, 0.08))) - nb) / 0.08 * 0.7 * sign(nb - 0.5);
            g = lerp(g, gf * see1.x, brain);
        }
        float cookS = 1.0;
        if (cooked > 0.0)
        {
            float cr = 1.0 - smoothstep(9.12, 9.18, layer), lea = smoothstep(9.12, 9.18, layer) * (1.0 - smoothstep(9.42, 9.48, layer));
            float gr = smoothstep(9.42, 9.48, layer) * (1.0 - smoothstep(9.72, 9.78, layer)), mus = smoothstep(9.72, 9.78, layer);
            float3 crC = lerp(float3(0.030, 0.022, 0.018), float3(0.15, 0.085, 0.055), smoothstep(0.3, 0.8, 0.5 * broad + 0.5 * fine));
            float3 leC = lerp(float3(0.48, 0.31, 0.19), float3(0.70, 0.52, 0.33), smoothstep(0.2, 0.8, broad)) * lerp(0.85, 1.05, fine);
            float3 gb2, w2 = float3(Noise(c * 1.3 + 41.0), Noise(c * 1.3 + 51.0), Noise(c * 1.3 + 61.0)) - 0.5;
            float crease2, which2, bead2 = Beads(c * 3.4 + w2 * 3.0, gb2, crease2, which2), lit2 = lerp(0.5, saturate(0.6 * bead2 + 0.4 * crease2), seeBead);
            float3 grC = lerp(float3(0.40, 0.28, 0.15), float3(0.76, 0.64, 0.44), smoothstep(0.08, 0.80, lit2)) * lerp(0.92, 1.04, which2);      // (tan, greasy: bright orange it glowed, bench 101)
            float3 muC = lerp(float3(0.28, 0.19, 0.15), float3(0.58, 0.43, 0.35), smoothstep(0.26, 0.70, h));
            // (104) burnt right through: muscle blackened (9.93), charred bone at the bottom (9.97): black-brown, grey-white where it is
            // burnt to lime, cracked across
            float blk = smoothstep(9.915, 9.925, layer) * (1.0 - smoothstep(9.955, 9.965, layer)), bon = smoothstep(9.955, 9.965, layer);
            mus *= 1.0 - blk - bon;
            float fib = lerp(0.5, Noise(c * float3(1.2, 6.5, 1.2) + 7.0), seeBead);
            float3 bkC = lerp(float3(0.045, 0.030, 0.024), float3(0.17, 0.09, 0.06), smoothstep(0.35, 0.75, 0.55 * fib + 0.45 * broad));
            float calc = smoothstep(0.44, 0.60, 0.6 * broad + 0.4 * lerp(0.5, Noise(c * 2.4 + 17.0), seeBead));
            float bcr = (1.0 - smoothstep(0.03, 0.07, abs(lerp(0.5, Noise(c * 1.7 + 29.0), seeBead) - 0.5))) * seeBead;
            float3 bnC = lerp(lerp(float3(0.07, 0.05, 0.04), float3(0.22, 0.16, 0.11), fine), lerp(float3(0.52, 0.50, 0.46), float3(0.80, 0.78, 0.72), fine), calc);
            bnC *= 1.0 - 0.75 * bcr;
            col = lerp(col, crC * cr + leC * lea + grC * gr + muC * mus + bkC * blk + bnC * bon, cooked);
            g = lerp(g, g * (1.6 * cr + 0.4 * lea + mus + 1.3 * blk + 0.8 * bon) + gb2 * 0.7 * seeBead * gr, cooked);
            h = lerp(h, lerp(h, 0.35 + 0.65 * lit2, gr), cooked);
            h = lerp(h, 0.30 + 0.35 * calc - 0.25 * bcr, bon * cooked);
            cookS = cr * 0.30 + lea * 0.55 + gr * 0.95 + mus * 0.80 + blk * 0.25 + bon * 0.15;
        }
        // the dermis: dense, pale pink-white, a speck of blood where each small vessel in it was cut; over it the epidermis, a thin
        // line of his own skin's colour
        if (derm + epi > 0.0)
        {
            float3 dermC = lerp(float3(0.72, 0.47, 0.42), float3(0.90, 0.71, 0.65), smoothstep(0.2, 0.85, 0.5 * broad + 0.5 * fine));
            dermC = lerp(dermC, blood * 0.85, smoothstep(0.70, 0.80, lerp(0.5, Noise(c * 9.0 + 5.0), see1.y)) * 0.70);
            float3 skinC = _TornSkin.rgb * 0.80 + float3(0.035, 0.0, 0.0);
            col = lerp(col, dermC, derm);
            col = lerp(col, skinC, epi);
            h = lerp(h, 0.55 + 0.12 * fine, derm + epi);
            g *= 1.0 - 0.8 * (derm + epi);
        }
        // another colour of blood, another colour of meat
        float l0 = dot(col, float3(0.3, 0.59, 0.11));
        col = lerp(lerp(blood * (0.45 + l0 * 1.6), col, red), col, max(brain, cooked));
        coat = 0.42 * (1.0 - h) + 0.36 * broad + 0.16 * fine + 0.26 * saturate(hollow) + 0.12 * (1.0 - sky) + 0.20 * _TornWet.x - 0.06 * fat - 0.30 * fresh * fat - 0.22 * derm - 0.34 * epi - 0.30 * brain * (1.0 - mash) - 0.60 * cooked;
        // (168: what a saw tore, CarlFlowTorn 3.4: blood over all of it, his skin's pale edge too)
        coat -= laid ? 0.05 * smoothstep(0.17, 0.27, flay) : 0.0;
        if (_TornDown.w > 3.36 && _TornDown.w < 3.45) coat += -0.13 + 0.24 * (derm + epi) + 0.20 * smoothstep(0.45, 0.65, broad);
        coat = smoothstep(0.54, 0.74, coat) * 0.85;
        rough = lerp(0.46, 0.20, clot);
        gloss = lerp(0.85, 1.25, max(coat, clot));
        gloss = lerp(gloss, gloss * cookS, cooked);
        burnt = lerp(1.0, clamp(cookS, 0.25, 1.15), cooked);
    }
    else
    {
        bool broke = kind > 2.5;
        // (99: his skull's outer face round a hole in his head, uv.y = 1 + how far from where it broke: ivory and dull, not the
        //  peach and gloss of a rib)
        // (170) his eyes and his teeth
        bool eye = !broke && layer > 2.9 && layer < 4.2, tooth = !broke && layer > 4.9 && layer < 5.7;
        bool skull = !broke && layer > 0.5 && !eye && !tooth;
        if (skull) layer -= 1.0;
        float pore = lerp(0.3, smoothstep(0.46, 0.24, Noise(c * 6.2)), seePore);
        h = broke ? 1.0 - 0.8 * pore : 0.6 + 0.4 * Noise(q * 2.2);
        g = 0;
        if (broke) g = (float3(Noise((c + float3(s, 0, 0)) * 6.2), Noise((c + float3(0, s, 0)) * 6.2), Noise((c + float3(0, 0, s)) * 6.2)) - Noise(c * 6.2)) / s * 0.25 * seePore;
        col = broke ? lerp(float3(0.56, 0.33, 0.24), float3(0.34, 0.035, 0.035), saturate(0.85 * pore + 0.75 * smoothstep(0.36, 0.58, broad)))
                    : (skull ? float3(0.80, 0.75, 0.65) : float3(0.76, 0.65, 0.49)) * lerp(0.80, 1.04, fine);
        // (its skin torn off it in scraps; red where it comes out of the meat)
        if (!broke)
        {
            float3 r = c - run * (dot(c, run) * 0.55);
            float strip = 0.6 * Noise(r * 1.2 + 31.0) + 0.4 * Noise(r * 3.1 + 23.0) + 0.22 * (0.75 - sky);
            col = lerp(col, float3(0.63, 0.30, 0.22), smoothstep(0.44, 0.58, strip) * 0.70);
            col = lerp(col, float3(0.38, 0.055, 0.045), smoothstep(0.55, 0.68, strip) * 0.75);
        }
        float l0 = dot(col, float3(0.3, 0.59, 0.11));
        float3 stain = blood / max(max(blood.r, max(blood.g, blood.b)), 0.02);
        col = lerp(col, col * lerp(1.0, stain, 0.8), 0.12);
        coat = 0.45 * broad + 0.30 * fine + 0.36 * (1.0 - sky) + 0.20 * _TornWet.x + (broke ? 0.12 : skull ? -0.10 : 0.0) + 0.08 * saturate(1.0 - layer / 0.006);
        coat = smoothstep(0.50, 0.64, coat) * 0.90;
        rough = 0.25;
        gloss = lerp(0.50, 1.15, coat) * (broke ? 0.6 : skull ? lerp(0.45, 0.85, coat) : 1.0);
        if (eye)
        {
            float a = (layer - 3.0) * 2.0;
            float3 ec = normalize(IN.run.xyz + float3(1e-5, 0, 0));
            float vn = Noise(ec * 7.0 + 3.0), ve = length(float2(ddx(vn), ddy(vn)));
            float veins = (1.0 - smoothstep(0.02, 0.05 + ve * 1.5, abs(vn - 0.5))) * smoothstep(0.55, 1.1, a);
            float3 white = lerp(float3(0.80, 0.75, 0.71), float3(0.72, 0.42, 0.38), smoothstep(0.75, 1.5, a));
            white = lerp(white, float3(0.60, 0.07, 0.06), veins * 0.8);
            float rays = Noise(ec * float3(26, 26, 26)), edgeA = max(fwidth(a), 0.02);
            float3 iris = lerp(float3(0.10, 0.13, 0.15), float3(0.34, 0.42, 0.44), rays) * lerp(1.15, 0.55, smoothstep(0.36, 0.50, a));
            iris = lerp(iris, float3(0.36, 0.24, 0.12), (1.0 - smoothstep(0.20, 0.32, a)) * 0.6);
            col = lerp(iris, white, smoothstep(0.50 - edgeA, 0.50 + edgeA, a));
            col = lerp(float3(0.008, 0.007, 0.007), col, smoothstep(0.20 - edgeA, 0.20 + edgeA, a));
            coat = smoothstep(0.62, 0.74, 0.5 * broad + 0.3 * fine + 0.35 * smoothstep(0.7, 1.5, a)) * 0.85;
            h = 0.7; g = 0; gloss = 1.35;
        }
        if (tooth)
        {
            float rt = saturate((layer - 5.0) * 2.0);
            col = lerp(float3(0.84, 0.79, 0.69), float3(0.74, 0.63, 0.45), smoothstep(0.25, 0.70, rt)) * lerp(0.92, 1.03, fine);
            col = lerp(col, float3(0.52, 0.15, 0.14), smoothstep(0.72, 0.82, rt + (fine - 0.5) * 0.16));
            coat = smoothstep(0.60, 0.74, 0.45 * broad + 0.35 * fine + 0.30 * rt * rt + 0.12 * (1.0 - sky)) * 0.75;
            h = 0.7; g = 0; gloss = 1.0;
        }
    }
    // blood over it: thin on what stands up, thick and dark in the hollows
    float3 wet = blood * lerp(1.40, 0.80, saturate(0.6 * saturate(hollow) + 0.8 * (0.6 - h)));
    col = lerp(col, wet, coat * 0.88);
    g *= 1.0 - 0.45 * coat;
    // (172) acid at work: what it has melted runs as a yellowish slime, and it foams
    [branch] if (_TornAcid > 0.005)
    {
        float t = _Time.y, thick = saturate(_TornAcid * 1.5 - 0.55 + 0.7 * broad);
        col = lerp(col, col * float3(0.80, 0.74, 0.34) + float3(0.060, 0.062, 0.012), thick * (kind > 1.5 ? 0.28 : 0.70));
        float3 slope; float crease, which;
        float bub = Beads(c * 2.7 + float3(0.3 * t, -0.2 * t, 0.9 * t), slope, crease, which);
        float foam = smoothstep(0.46, 0.60, Noise(c * 1.15 + float3(0.0, 0.35 * t, 0.12 * t))) * _TornAcid * lerp(0.6, smoothstep(0.02, 0.22, crease), seeBead);
        col = lerp(col, float3(0.70, 0.70, 0.46) * lerp(0.62, 1.10, bub), foam * 0.82);
        gloss = lerp(gloss, 1.5, saturate(thick * 0.6 + foam));
        coat *= 1.0 - 0.8 * foam;
    }
    float under = _TornPool.x > 0.5 ? _TornPool.y - IN.worldPos.y + (broad - 0.5) * 0.001 : -1.0, pool = smoothstep(0.0, 0.0012, under);
    col = lerp(col, blood * lerp(1.0, 0.45, saturate(under / 0.014)), pool);
    g = mul((float3x3)unity_ObjectToWorld, g) / max(length(unity_ObjectToWorld._m00_m10_m20), 1e-5);
    nW = normalize(nW - rough * (1.0 - pool) * (g - nW * dot(g, nW)));
    nW = normalize(lerp(nW, float3(0.0, 1.0, 0.0), pool * 0.96));
    o.Bump = geo - nW;
    // the bowl it all lies in: which way it faces there, and how far down that is
    float3 at = (c - _TornS.x * float3(17.0, 11.0, 5.0)) / max(_TornS.y, 1e-4) - _TornMid.xyz, away = at - _TornOut.xyz * dot(at, _TornOut.xyz);
    float wide = max(_TornMid.w, 0.004);
    o.Broad = mul((float3x3)unity_ObjectToWorld, _TornOut.xyz - away / wide * clamp(2.0 * _TornOut.w / wide, 0.9, 2.2)) + float3(0, 1e-5, 0);
    o.Down = IN.run.w / max(_TornOut.w * 100.0, 0.5);
    o.Far = saturate((px - 0.10) / 0.36);
    float dry = saturate((_CFChunkT.x - _TornS.z) / max(_CFChunkT.y, 1.0));
    // (170) ripped apart: darker, less of a shine
    gloss *= 1.0 - 0.6 * _TornDim;
    o.Albedo = saturate(col * lerp(1.0, 0.66, dry * coat)) * (1.0 - _TornDim * (kind > 1.5 ? 0.6 : 1.0));
    o.Emission = 0;
    o.Metallic = 0;
    o.Smoothness = saturate(lerp(0.72, 0.90, max(coat, pool)) * lerp(1.0, 0.5, dry) * saturate(_CFTint.y + 0.2) * burnt);
    // (small hollows between strands and beads hold less light too)
    float small = kind < 1.5 ? lerp(0.70, 1.0, smoothstep(0.05, 0.50, h)) : 1.0;
    o.Occlusion = lerp(saturate(sky * small * (1.0 - 0.22 * saturate(hollow)) * (1.0 + 0.18 * saturate(-hollow))), max(sky, 0.75), pool);
    o.Gloss = _CFTint.y * gloss * lerp(1.0, 0.45, dry);
    o.Alpha = 1;
}
#endif
