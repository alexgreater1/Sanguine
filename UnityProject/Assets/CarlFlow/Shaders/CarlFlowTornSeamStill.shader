// CarlFlow (187): CarlFlowTornSeam.shader drawn once (CarlFlowTornLamps.cginc): burnt and crushed skin always (it flickered and was slow with a pass per
// lamp), gashes and caved-in heads a few metres off or while frames are slow.
Shader "Hidden/CarlFlow/TornSeamStill"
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
        Blend SrcAlpha OneMinusSrcAlpha, Zero One

        CGPROGRAM
        #pragma surface surfLamps TornLamps vertex:vert noforwardadd novertexlights keepalpha nolightmap nodynlightmap nodirlightmap
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #define CARLFLOW_SEAM 1
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"
        #include "CarlFlowTorn.cginc"
        #include "CarlFlowTornLamps.cginc"
        ENDCG
    }
    FallBack Off
}