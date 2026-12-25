// CarlFlow (187): torn flesh and our sheets of his skin drawn once, with the lamps that reach it worked out in that one pass, instead of the whole piece
// drawn again for every lamp (CarlFlowTorn.shader, CarlFlowTornSeam.shader: fullforwardshadows). Fourteen sheets of burnt skin of 20-40 thousand points
// each, once more per lamp, took a frame from 9 to 27 ms (owner's log, subway); and those sheets write no depth and lie over one another at the joints, so what
// a lamp gave there came once or twice by the order Unity drew them in, which changes with the eye: they flickered.
// The mod gives each piece its four strongest lamps (FlowCore.Lamps.Rims.cs LampsOf): _LmP = place, 1 / range; _LmC = colour x intensity x walls; _LmD = a spot's way and
// the cosine at its cone's edge (-2: not a spot): a sheet as long as a leg lies half in it.
// What each gives is what LightingTorn gives in a lamp's own pass, term by term.
#ifndef CARLFLOW_TORNLAMPS
#define CARLFLOW_TORNLAMPS
float4 _LmP0, _LmP1, _LmP2, _LmP3, _LmC0, _LmC1, _LmC2, _LmC3, _LmD0, _LmD1, _LmD2, _LmD3;
static float3 gTornWp;
half3 TornLamp(TornOut s, half3 n, half3 viewDir, float4 P, half3 C, float4 D)
{
    float3 to = P.xyz - gTornWp;
    float far = max(length(to), 1e-3), x = saturate(far * P.w);
    half3 L = to / far, Lc = C * (1.0 / (1.0 + 25.0 * x * x) * saturate((1.0 - x) * 5.0));
    if (D.w > -1.5) Lc *= smoothstep(0.0, 1.0, saturate((dot(-L, D.xyz) - D.w) / max((1.0 - D.w) * 0.48, 1e-3)));
    half ndl = saturate(dot(n, L));
    UnityLight light; light.color = Lc; light.dir = L; light.ndotl = ndl;
    UnityIndirect none; none.diffuse = 0; none.specular = 0;
    half refl; half3 spec, dif = DiffuseAndSpecularFromMetallic(s.Albedo, s.Metallic, spec, refl);
    half3 a = BRDF2_Unity_PBS(dif, spec, refl, s.Smoothness, n, viewDir, light, none).rgb;
    half dk = _TornDown.w > 0.5 && _TornDown.w < 1.5 ? 0.78 : 1.0;
    half nh = saturate(dot(n, normalize(L + viewDir)));
    a = lerp(a, s.Albedo * dk * Lc * ndl + Lc * ndl * pow(nh, 180.0) * 0.30, s.Film);
    // (AirLight in a lamp's own pass)
    half air = min(0.5 * dot(Lc, half3(0.3, 0.59, 0.11)) / max((_CFRoom.y > 0.0 ? _CFRoom.y : 0.4) * 0.9, 1e-3), max(_CFRoom.w, 1.0));
    air = air > 1.0 ? 1.0 + (air - 1.0) * 0.3 : air;
    half3 c = (s.Albedo * 0.3 * Lc * ndl + s.Albedo * 0.75 * lerp(half3(0.62, 0.48, 0.47), half3(1.0, 1.0, 1.0), saturate(dot(n, L) * 0.5 + 0.5))) * air;
    c += Lc * (pow(nh, 160.0) * 0.6 + pow(nh, 26.0) * 0.06) * s.Gloss;
    half3 r = lerp(a, c, s.Flesh);
    return _TornDown.w > 1.5 ? r * lerp(1.0, 0.72, s.Flesh) : r;
}
half4 LightingTornLamps(TornOut s, float3 viewDir, UnityGI gi)
{
    half4 r = LightingTorn(s, viewDir, gi);
    half3 n = normalize(s.Normal - s.Bump);
    if (_LmC0.w > 0.0) r.rgb += TornLamp(s, n, viewDir, _LmP0, _LmC0.rgb, _LmD0);
    if (_LmC1.w > 0.0) r.rgb += TornLamp(s, n, viewDir, _LmP1, _LmC1.rgb, _LmD1);
    if (_LmC2.w > 0.0) r.rgb += TornLamp(s, n, viewDir, _LmP2, _LmC2.rgb, _LmD2);
    if (_LmC3.w > 0.0) r.rgb += TornLamp(s, n, viewDir, _LmP3, _LmC3.rgb, _LmD3);
    return r;
}
void LightingTornLamps_GI(TornOut s, UnityGIInput data, inout UnityGI gi) { LightingTorn_GI(s, data, gi); }
void surfLamps(Input IN, inout TornOut o) { gTornWp = IN.worldPos; surf(IN, o); }
#endif