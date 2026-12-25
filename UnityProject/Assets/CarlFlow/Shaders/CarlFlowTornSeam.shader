// CarlFlow: a sheet of his skin laid over him (a gash, a caved-in head; FlowCore.Open.cs seamMat, queue 2503), as
// CarlFlowTorn.shader, but see-through where it is to show him as the game drew him (CARLFLOW_SEAM in CarlFlowTorn.cginc:
// alpha = 1 - Seam, blended with what is on the screen already: his skin and the game's blood on it, queue 2000 / 2498). So it
// goes on into his own skin without an outline. (86 read that through a GrabPass: in the game it came back plain white,
// owner: "a bright, white outline around caved in wounds", "all melee wounds have a very bright, white outline too".)
// A hole's edge doesn't need it (its skin starts under his) and keeps woundMat.
// (103) burnt skin uses it too (burnMat, queue 2460, _ZWr 0): among the solid things, so Unity's sun shadow falls on it as on his
// skin; it writes no depth, so the game's blood on his skin (2498) still draws over it.
Shader "Hidden/CarlFlow/TornSeam"
{
    Properties
    {
        [HideInInspector] _ZWr ("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+14" "DisableBatching"="True" }
        Cull Off
        ZWrite [_ZWr]
        // (the surface shader's own add pass sets Blend One One, and its light is scaled down there)
        Blend SrcAlpha OneMinusSrcAlpha, Zero One

        CGPROGRAM
        #pragma surface surf Torn vertex:vert fullforwardshadows addshadow keepalpha nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #define CARLFLOW_SEAM 1
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"

        #include "CarlFlowTorn.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
