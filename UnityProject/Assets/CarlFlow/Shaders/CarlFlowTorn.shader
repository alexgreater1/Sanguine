// CarlFlow: where part of a head was blown away (TornHead, FlowCore.Torn.cs): the ragged rim standing round the break,
// and the pieces of scalp and skull that flew off. uv.x: 0 skin, 1 meat, 2 the skull's outside, 3 its broken edge,
// 4 its inside, 5 a shred; uv.y: how far from the torn edge (m; meat: how deep under the skin);
// uv2.x: how freely it swings, uv2.y: 1 in the open .. 0 deep inside.
// The skin is lit by Unity's own Standard lighting, as the game's bodies are: it has to go on without a seam. The
// meat is lit as the other flesh (chunks, the skull's inside).
Shader "Hidden/CarlFlow/Torn"
{
    SubShader
    {
        // after the holes in cut faces (CarlFlowHollow, +12), before the organs (+16)
        Tags { "RenderType"="Opaque" "Queue"="Geometry+14" "DisableBatching"="True" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Torn vertex:vert fullforwardshadows addshadow nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"

        #include "CarlFlowTorn.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
