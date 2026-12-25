// CarlFlow: bits of flesh, brain and bone thrown out of big wounds (FlowCore.Chunks.cs).
// Lumpy little meshes; the meat, fat, folds and the blood on them come from noise in object space.
// Lit like the drops (AirLight: the level's light probes + the sun), with a wet glint that dulls
// as they dry.
Shader "Hidden/CarlFlow/Chunk"
{
    SubShader
    {
        // before the pools (Geometry+20), so a piece lying in one is seen through and mirrored in it
        Tags { "RenderType"="Opaque" "Queue"="Geometry+16" "DisableBatching"="True" }

        CGPROGRAM
        #pragma surface surf Flesh vertex:vert fullforwardshadows noinstancing novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "CarlFlowChunkBody.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
