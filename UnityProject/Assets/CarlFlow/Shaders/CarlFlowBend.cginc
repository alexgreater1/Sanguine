// CarlFlow: torn flesh bends with him. A wound on a chest goes with his neck and arms too, one on a belly with his
// thighs: each bit of it with the same bones, and as much with each, as his skin there. (With one or two bones its edge
// stayed behind in the air wherever another one moved his skin.)
// The mesh lies in the space of the part it is on; the vertex colour says how far it goes with each of four other bones
// (the rest: with its own), when _TornSkin.w > 1.5.
#ifndef CARLFLOW_BEND_INCLUDED
#define CARLFLOW_BEND_INCLUDED
float4 _TornSkin;  // the skin's colour; w = 2: bends
float4 _TornO0, _TornO1, _TornO2, _TornO3, _TornO4, _TornO5, _TornO6, _TornO7, _TornO8, _TornO9, _TornO10, _TornO11;   // the other bones' ways, in the mesh's own space: three rows each
float4 BendOf(float4 color) { return _TornSkin.w < 1.5 ? float4(0, 0, 0, 0) : color; }
float3 Bent(float3 p, float4 w)
{
    float4 q = float4(p, 1.0);
    return p * (1.0 - w.x - w.y - w.z - w.w)
        + w.x * float3(dot(_TornO0, q), dot(_TornO1, q), dot(_TornO2, q))
        + w.y * float3(dot(_TornO3, q), dot(_TornO4, q), dot(_TornO5, q))
        + w.z * float3(dot(_TornO6, q), dot(_TornO7, q), dot(_TornO8, q))
        + w.w * float3(dot(_TornO9, q), dot(_TornO10, q), dot(_TornO11, q));
}
float3 BentWay(float3 n, float4 w)
{
    return n * (1.0 - w.x - w.y - w.z - w.w)
        + w.x * float3(dot(_TornO0.xyz, n), dot(_TornO1.xyz, n), dot(_TornO2.xyz, n))
        + w.y * float3(dot(_TornO3.xyz, n), dot(_TornO4.xyz, n), dot(_TornO5.xyz, n))
        + w.z * float3(dot(_TornO6.xyz, n), dot(_TornO7.xyz, n), dot(_TornO8.xyz, n))
        + w.w * float3(dot(_TornO9.xyz, n), dot(_TornO10.xyz, n), dot(_TornO11.xyz, n));
}
#endif