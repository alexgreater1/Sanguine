// CarlFlow: organs that come out of him (FlowCore.Organs.cs; shapes from OrganShapes.cs).
// A soft body moves each one: its pose is nine vectors (turn + stretch, bend, twist: _OrgM0-8), so the
// whole mesh is bent here and never sent again. Then it is squeezed through the wound it comes out of
// (_OrgRing) and pressed flat against what it lies on (_OrgPl0/1). Tissue, vessels, fat and the blood
// on it come from noise in the organ's own space, the big folds and creases from the mesh (uv, uv2).
// Lit like the drops and the chunks (AirLight: the level's light probes + the sun).
Shader "Hidden/CarlFlow/Organ"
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
        #pragma surface surf Flesh vertex:vert addshadow fullforwardshadows noinstancing novertexlights nolightmap nodynlightmap nodirlightmap
        #pragma target 3.5
        #include "CarlFlowOrganBody.cginc"
        ENDCG
    }
    FallBack "VertexLit"
}
