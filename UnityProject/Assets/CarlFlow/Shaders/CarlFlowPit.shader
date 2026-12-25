// CarlFlow: a real hole in a chest, a belly or a limb (FleshOpen, FlowCore.Open.cs). The game only dents his skin there;
// laid over that dent our own flesh had no depth and floated as soon as the dent changed. So, as with the emptied skull
// (CarlFlowHollow): a lid over the opening, lying where his skin was (uv.x = 9), marks where it can be seen; there the
// depth is put back to the far end, wherever the hole's own walls and floor are behind it; they are drawn into it (the
// rest of the mesh: CarlFlowFlesh.cginc); and the mark is taken away again.
// Drawn after everything the game draws on a body: its blood on the skin (2498) and its insides (a command buffer after
// everything solid, 2500), so those needn't be left out (FlowCore.cs sets 2502; organs are drawn once more in it, 2503).
Shader "Hidden/CarlFlow/Pit"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+502" "DisableBatching"="True" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "CarlFlowBend.cginc"
        #define PIT_PULL 0.0090     // towards the eye (m): his skin isn't perfectly where its mesh says (as little as 3 mm flickered)
        float4 _TornOut;            // the way out of it (mesh space), w = how deep it is (m)
        #define CARLFLOW_HAS_TORNOUT
        // Shot right through (FlowCore.Open.Through.cs): the game's own tunnel through him (mesh space): 0 = where it starts outside
        // him, w = how wide one sees through it; 1 = its way, w = how far along it comes out of his back; 2 = x how far along it
        // goes into his skin here, y how deep (along -_TornOut) it comes out, w = 1 if there is one.
        float4 _TornThru0, _TornThru1, _TornThru2;
        // Is the eye's line through this point of the lid one the game draws as clear through him: inside its tunnel where it
        // goes into his skin and where it comes out (between, the tunnel is straight)? There nothing of ours is drawn.
        bool SeenThrough(float3 p)
        {
            if (_TornThru2.w < 0.5) return false;
            float3 cam = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz, v = normalize(p - cam), A = _TornThru0.xyz, D = _TornThru1.xyz;
            float vd = dot(v, D), base = dot(cam - A, D), r = _TornThru0.w;
            if (vd < 0.15) return false;
            float3 x0 = cam + v * ((_TornThru2.x - base) / vd) - A - D * _TornThru2.x, x1 = cam + v * ((_TornThru1.w - base) / vd) - A - D * _TornThru1.w;
            return dot(x0, x0) < r * r && dot(x1, x1) < r * r;
        }
        // How far the lid, drawn once more as meat, goes back along the eye's line: just past the floor of the hole (it was half a
        // metre: seen through any gap it was a dark blurred wound over the real one). Over 1 = where the depth is put.
        float LidBack(float3 wp, float more)
        {
            float3 eye = wp - _WorldSpaceCameraPos, way = normalize(mul((float3x3)unity_ObjectToWorld, _TornOut.xyz) + float3(0, 1e-5, 0));
            float L = max(length(eye), 1e-3), c = max(dot(eye / L, -way), 0.25), deep = _TornOut.w * 1.3 + 0.03;
            // (shot through: past where the tunnel comes out, so one sees down it)
            if (_TornThru2.w > 0.5) deep = max(deep, _TornThru2.y + 0.03);
            return min(deep / c, 0.5) * more / L;
        }
        struct PitIn { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float4 tangent : TANGENT; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct PitV { float4 pos : SV_POSITION; float3 op : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
        PitV PitAt(PitIn v, bool lid)
        {
            PitV o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(PitV, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float kind = v.uv.x;
            float3 op = Bent(v.vertex.xyz, BendOf(v.color)), wp = mul(unity_ObjectToWorld, float4(op, 1.0)).xyz, to = _WorldSpaceCameraPos - wp;
            o.op = op;
            if (lid) wp += to * min(PIT_PULL / max(length(to), 1e-4), 0.25);
            // (the far end of the depth everywhere under the lid)
            o.pos = kind > 8.5 || !lid ? mul(UNITY_MATRIX_VP, float4(wp, 1.0)) : float4(0, 0, 0, 1);
            return o;
        }
        PitV LidVert(PitIn v) { return PitAt(v, true); }
        // The lid once more, lifted to just outside where his skin was before anything dented it (the lid's tangent: FleshOpen).
        // The game draws his ribs and insides where they are in him, before us; where our hole goes deeper than they lie, they
        // stood in front of the lid and kept it from marking the hole (owner: "the base game ribs are visible with the gore").
        // Nothing of his is in front of that cap, so where it can be seen the hole is marked whatever lies under it.
        PitV CapVert(PitIn v)
        {
            PitV o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(PitV, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 op = Bent(v.vertex.xyz + v.tangent.xyz, BendOf(v.color)), wp = mul(unity_ObjectToWorld, float4(op, 1.0)).xyz, to = _WorldSpaceCameraPos - wp;
            o.op = op;
            wp += to * min(PIT_PULL / max(length(to), 1e-4), 0.25);
            o.pos = v.uv.x > 8.5 && dot(v.tangent.xyz, v.tangent.xyz) > 1e-8 ? mul(UNITY_MATRIX_VP, float4(wp, 1.0)) : float4(0, 0, 0, 1);
            return o;
        }
        // (not the very far end: where nothing of the hole got drawn the sky was then drawn in, black flecks in the gore. Just
        // behind the lid drawn once more as meat, 0.5 m back, is far enough)
        PitV FarVert(PitIn v)
        {
            PitV o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(PitV, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 wp = mul(unity_ObjectToWorld, float4(Bent(v.vertex.xyz, BendOf(v.color)), 1.0)).xyz, eye = wp - _WorldSpaceCameraPos;
            wp += eye * LidBack(wp, 1.25);
            o.pos = v.uv.x > 8.5 ? mul(UNITY_MATRIX_VP, float4(wp, 1.0)) : float4(0, 0, 0, 1);
            return o;
        }
        // where the flesh in it will be, as fleshvert puts it (CarlFlowFlesh.cginc): only what is seen of it is shaded then
        PitV NearVert(PitIn v)
        {
            PitV o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(PitV, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 wp = mul(unity_ObjectToWorld, float4(Bent(v.vertex.xyz, BendOf(v.color)), 1.0)).xyz;
            if (v.uv.x > 8.5) wp += (wp - _WorldSpaceCameraPos) * LidBack(wp, 1.0);
            o.pos = UnityObjectToClipPos(mul(unity_WorldToObject, float4(wp, 1.0)).xyz);
            return o;
        }
        fixed4 PitFrag(PitV i) : SV_Target { return 0; }
        fixed4 LidFrag(PitV i) : SV_Target { if (SeenThrough(i.op)) clip(-1); return 0; }
        ENDCG

        // (86) first, over the lid and the cap, any marks 64 / 128 this hole didn't set are taken away (not where a hole was drawn
        // already, bit 32): set by something else (a weapon's shader?), the depth reset below went over it and the hole was seen
        // through the gun (owner)
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 0 ReadMask 32 WriteMask 192 Comp Equal Pass Zero Fail Keep }
            CGPROGRAM
            #pragma vertex LidVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 0 ReadMask 32 WriteMask 192 Comp Equal Pass Zero Fail Keep }
            CGPROGRAM
            #pragma vertex CapVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        // the cap, where it is seen: bit 64 for now (it is left over the hole for his organs only at the end)
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            Cull Back
            Stencil { Ref 64 ReadMask 32 WriteMask 64 Comp Equal Pass Replace }
            CGPROGRAM
            #pragma vertex CapVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            Cull Back
            // (not where another hole was drawn already, bit 32: two holes side by side took turns drawing this one's back over
            // the other's inside, a dark flickering patch)
            Stencil { Ref 128 ReadMask 32 WriteMask 128 Comp Equal Pass Replace }
            CGPROGRAM
            #pragma vertex LidVert
            #pragma fragment LidFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        // .. and the lid also where the cap was seen, whatever of his lies in front of the lid itself
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Back
            Stencil { Ref 192 ReadMask 96 WriteMask 128 Comp Equal Pass Replace }
            CGPROGRAM
            #pragma vertex LidVert
            #pragma fragment LidFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite On
            ZTest Always
            Cull Off
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Equal Pass Keep Fail Keep }
            CGPROGRAM
            #pragma vertex FarVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite On
            Cull Off
            Offset 1, 1
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Equal Pass Keep Fail Keep }
            CGPROGRAM
            #pragma vertex NearVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Cull Off
        Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Equal Pass Keep Fail Keep ZFail Keep }
        CGPROGRAM
        #pragma surface surf Flesh vertex:fleshvert noforwardadd novertexlights nolightmap nodynlightmap nodirlightmap noshadow
        #pragma skip_variants INSTANCING_ON
        #pragma target 3.5
        #define CARLFLOW_STILL      // (176: the lamps' light worked out by the mod, _LampRgb / _LampDir)
        #include "UnityPBSLighting.cginc"
        #include "CarlFlowGoreLight.cginc"
        #include "CarlFlowFlesh.cginc"
        ENDCG

        // the cap's bit 64 taken away again (not over a hole drawn before this one: that one's is for its organs)
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 0 ReadMask 32 WriteMask 64 Comp Equal Pass Zero Fail Keep }
            CGPROGRAM
            #pragma vertex CapVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            // (the mark is taken away; bit 64 is left there for his organs, and 32 = a hole is drawn here; CarlFlowPitEnd takes both away)
            Stencil { Ref 96 ReadMask 128 WriteMask 224 Comp NotEqual Pass Replace Fail Keep }
            CGPROGRAM
            #pragma vertex LidVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            ENDCG
        }
    }
}