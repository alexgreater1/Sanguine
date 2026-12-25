// CarlFlow (87): his skin sunk in round a hole of ours (FlowCore.Crush.cs SinkRound; a chest that gave way) lies deeper
// than his ribs. The game draws his insides (ribs, organs: OrganXRay, a command buffer after everything solid) whenever
// another wound of its own is turned towards the eye, and there they stood in front of the sunk-in skin (owner: "the base
// game ribs still appear to be visible with deep wounds"). So a sheet over that skin, two materials of this shader:
//   the guard (_GuardBack 0, queue 2500, the last of the solid things): pass 1 only, at his skin as it was before anything
//     dented it, 3 mm outside: into the depth only, and a mark (stencil bit 16) where it got in. The game's insides, drawn
//     next, fail the depth test there.
//   put back (_GuardBack 1, queue 2501): pass 1 sets the depth far where the guard marked and his skin is (88), pass 2 puts
//     his skin as it is drawn back into it (a hair behind; nearest wins), pass 3 clears the mark. So what is drawn after
//     (our flaps and strips lying on him, the hole) sees him as he is.
// Nothing of its colour is drawn. Vertex = his skin as the game draws it; tangent = from there to the guard; colour = how
// it bends with his other bones (CarlFlowBend.cginc, the same property block as the hole's).
Shader "Hidden/CarlFlow/PitGuard"
{
    Properties
    {
        _GuardBack ("0 the guard, 1 the depth put back", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _GuardZTest ("Pass 1 ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CompareFunction)] _GuardComp ("Pass 1 stencil comparison", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _GuardPass ("Pass 1 stencil pass", Float) = 2
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "CarlFlowBend.cginc"
    #define GUARD_BEHIND 0.0006     // (his skin put back this far behind where it is: what lies on it is drawn, what is under it isn't)
    float _GuardBack;
    struct In { float4 vertex : POSITION; float4 color : COLOR; float4 tangent : TANGENT; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
    float4 Clip(In v, bool atGuard, bool far, bool back)
    {
        float3 op = Bent(v.vertex.xyz + (atGuard ? v.tangent.xyz : float3(0, 0, 0)), BendOf(v.color));
        float3 wp = mul(unity_ObjectToWorld, float4(op, 1.0)).xyz;
        if (back) { float3 away = wp - _WorldSpaceCameraPos; wp += away * (GUARD_BEHIND / max(length(away), 1e-4)); }
        float4 p = mul(UNITY_MATRIX_VP, float4(wp, 1.0));
        #if defined(UNITY_REVERSED_Z)
        if (far) p.z = p.w * 1e-6;
        #else
        if (far) p.z = p.w * (1.0 - 1e-6);
        #endif
        return p;
    }
    V Start(In v)
    {
        V o;
        UNITY_SETUP_INSTANCE_ID(v);
        UNITY_INITIALIZE_OUTPUT(V, o);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
        return o;
    }
    // (passes 2 and 3 only for the put-back material: the guard's draws nothing in them, all its points in one place)
    // (88: put back, pass 1 sets the depth far only where his skin as it is drawn covers, not over the guard's whole outline:
    // seen from an angle the two outlines differ, and in the slivers between them the depth stayed far, so the hole's dark
    // walls drew there: black stair-stepped lines over his belly, owner: "a weird geometrical shape thing on large chest
    // wounds". Those slivers keep the guard's depth, a few mm over his skin)
    V vertMark(In v) { V o = Start(v); o.pos = Clip(v, _GuardBack < 0.5, _GuardBack > 0.5, false); return o; }
    V vertBack(In v) { V o = Start(v); o.pos = _GuardBack > 0.5 ? Clip(v, false, false, true) : float4(0, 0, 0, 1); return o; }
    V vertClear(In v) { V o = Start(v); o.pos = _GuardBack > 0.5 ? Clip(v, true, false, false) : float4(0, 0, 0, 1); return o; }
    fixed4 frag(V i) : SV_Target { return 0; }
    ENDCG
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+500" "DisableBatching"="True" }
        Cull Off
        ColorMask 0
        // 1: the guard, or the depth far where it marked
        Pass
        {
            Tags { "LightMode"="Always" }
            ZWrite On
            ZTest [_GuardZTest]
            Stencil { Ref 16 ReadMask 16 WriteMask 16 Comp [_GuardComp] Pass [_GuardPass] Fail Keep ZFail Keep }
            CGPROGRAM
            #pragma vertex vertMark
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }
        // 2: his skin as it is drawn, back into the depth where it was marked
        Pass
        {
            Tags { "LightMode"="Always" }
            ZWrite On
            ZTest LEqual
            Stencil { Ref 16 ReadMask 16 WriteMask 16 Comp Equal Pass Keep Fail Keep ZFail Keep }
            CGPROGRAM
            #pragma vertex vertBack
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }
        // 3: the mark cleared
        Pass
        {
            Tags { "LightMode"="Always" }
            ZWrite Off
            ZTest Always
            Stencil { Ref 16 ReadMask 16 WriteMask 16 Comp Equal Pass Zero Fail Keep ZFail Keep }
            CGPROGRAM
            #pragma vertex vertClear
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDCG
        }
    }
}
