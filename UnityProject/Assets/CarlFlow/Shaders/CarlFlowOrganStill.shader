// CarlFlow (158): CarlFlowOrgan.shader for pieces lying still: the lamps' light comes from the mod as one light (FlowCore.Lamps.cs), so
// each is drawn once, not once more for every lamp near it (a hundred pieces under the lamps of one of our maps: 1-2 ms a frame).
Shader "Hidden/CarlFlow/OrganStill"
{
    Properties
    {
        // (those still in him, seen through a hole: only where CarlFlowPit.shader marked one, 64 and 3 = Equal)
        _SeenRef ("", Float) = 0
        _SeenComp ("", Float) = 8
    }
    SubShader
    {
        Stencil { Ref [_SeenRef] ReadMask 64 Comp [_SeenComp] Pass Keep Fail Keep ZFail Keep }
        // before the pools (Geometry+20), so one lying in blood is seen through and mirrored in it
        Tags { "RenderType"="Opaque" "Queue"="Geometry+16" "DisableBatching"="True" }

        CGPROGRAM
        #pragma surface surf Flesh vertex:vert addshadow fullforwardshadows noforwardadd noinstancing novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #define CARLFLOW_STILL
        #include "CarlFlowOrganBody.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
