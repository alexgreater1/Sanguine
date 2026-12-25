// CarlFlow (187): CarlFlowTorn.shader drawn once (CarlFlowTornLamps.cginc): torn ends a few metres off, or while frames are slow.
// Near by the other one stays: there the lamps' own shadows fall on it as on his skin.
Shader "Hidden/CarlFlow/TornStill"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+14" "DisableBatching"="True" }
        Cull Off

        CGPROGRAM
        #pragma surface surfLamps TornLamps vertex:vert noforwardadd novertexlights addshadow nolightmap nodynlightmap nodirlightmap
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"
        #include "CarlFlowTorn.cginc"
        #include "CarlFlowTornLamps.cginc"
        ENDCG
    }
    FallBack Off
}