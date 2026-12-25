// CarlFlow: after his organs were drawn into a hole (CarlFlowPit.shader left bit 64 of the stencil over it for them), the
// bit is taken away again: the hole's lid once more.
Shader "Hidden/CarlFlow/PitEnd"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Geometry+504" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="Always" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 0 ReadMask 96 WriteMask 96 Comp NotEqual Pass Zero Fail Keep }
            CGPROGRAM
            #pragma vertex LidVert
            #pragma fragment PitFrag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CarlFlowBend.cginc"
            #define PIT_PULL 0.0090     // (as in CarlFlowPit.shader)
            struct PitIn { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct PitV { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            PitV LidVert(PitIn v)
            {
                PitV o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(PitV, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wp = mul(unity_ObjectToWorld, float4(Bent(v.vertex.xyz, BendOf(v.color)), 1.0)).xyz, to = _WorldSpaceCameraPos - wp;
                wp += to * min(PIT_PULL / max(length(to), 1e-4), 0.25);
                o.pos = v.uv.x > 8.5 ? mul(UNITY_MATRIX_VP, float4(wp, 1.0)) : float4(0, 0, 0, 1);
                return o;
            }
            fixed4 PitFrag(PitV i) : SV_Target { return 0; }
            ENDCG
        }
    }
}