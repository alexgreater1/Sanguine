// CarlFlow (158): CarlFlowChunk.shader for pieces lying still: the lamps' light comes from the mod as one light (FlowCore.Lamps.cs), so
// each is drawn once, not once more for every lamp near it (a hundred pieces under the lamps of one of our maps: 1-2 ms a frame).
Shader "Hidden/CarlFlow/ChunkStill"
{
    SubShader
    {
        // before the pools (Geometry+20), so a piece lying in one is seen through and mirrored in it
        Tags { "RenderType"="Opaque" "Queue"="Geometry+16" "DisableBatching"="True" }

        CGPROGRAM
        #pragma surface surf Flesh vertex:vert fullforwardshadows noforwardadd noinstancing novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #define CARLFLOW_STILL
        #include "CarlFlowChunkBody.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
