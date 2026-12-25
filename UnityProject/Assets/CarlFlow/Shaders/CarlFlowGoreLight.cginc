// CarlFlow (158): the light torn meat, organs and bits of flesh get. AirLight (CarlFlowRoom.cginc) reads "fully lit" from a rather dim
// room on (right for dark blood, and the lab's rooms have a sun on top), so on Sanguine's own maps fat, brain and lungs glowed near
// white beside his skin, which only gets what is really there (owner: "gore is too bright on the train map"; capture 20261222-210543:
// lung 230 against his skin's 150 with the same colour). There it is held to a share of the real light as well:
// _CFGoreAir = (least, share of the light), 0 0 = not held (the lab, the game's maps).
// And (158) for what lies still: the lamps worked out once by the mod (FlowCore.Lamps.cs: how much of each reaches it, past walls), given
// as one light, instead of the whole piece drawn again for every lamp.
#ifndef CARLFLOW_GORELIGHT
#define CARLFLOW_GORELIGHT
#include "CarlFlowRoom.cginc"
float4 _CFGoreAir;
float GoreAir(half3 ambient, half3 sun)
{
    float a = AirLight(ambient, sun);
#ifndef UNITY_PASS_FORWARDADD
    if (_CFGoreAir.y > 0.0) a = min(a, _CFGoreAir.x + _CFGoreAir.y * dot(ambient + 0.5 * sun, half3(0.3, 0.59, 0.11)));
#endif
    return a;
}
#ifdef CARLFLOW_STILL
float4 _LampRgb;   // the lamps' light on it
float4 _LampDir;   // where most of it comes from; w = how much of it comes from there (0..1)
half3 LampsOnStill(half3 albedo, half3 n, half3 viewDir, half sky, half wet, float tight)
{
    half ndl = lerp(0.35, dot(n, _LampDir.xyz), _LampDir.w);
    half3 c = albedo * _LampRgb.rgb * (saturate(ndl) * 0.8 + saturate(ndl * 0.5 + 0.5) * 0.15) * sky;
    half nh = saturate(dot(n, normalize(_LampDir.xyz + viewDir)));
    return c + _LampRgb.rgb * (pow(nh, tight) * 0.6 + pow(nh, 22.0) * 0.07) * wet * _LampDir.w;
}
#endif
#endif