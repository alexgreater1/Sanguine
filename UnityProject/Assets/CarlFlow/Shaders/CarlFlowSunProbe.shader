// (98) The sun on our wounds, read off Unity's own shadow (FlowCore.SunProbe.cs). What draws after queue 2500 (our holes'
// skin and pit, the sheets of caved heads, gashes) gets no sun shadow from Unity, and rays towards the sun went wrong on some
// maps. So tiny quads on his skin round each wound, drawn here at 2450 where Unity still has the sun's shadow, write the
// shadow there into their own texel of the out-of-sight check's texture: (frame mod 4096) + 0.1 + 0.8 x the light (1 = sunlit).
// Draws nothing itself.
Shader "Hidden/CarlFlow/SunProbe"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowProbe" "Queue"="AlphaTest" "DisableBatching"="True" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        ColorMask 0
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            RWTexture2D<float> _CFVis : register(u1);
            float4 _CFVisInfo;         // x = frame number, z = ids per row

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };     // uv.x = its texel
            struct v2f
            {
                float4 pos : SV_POSITION;
                nointerpolation float id : TEXCOORD0;
                float3 wp : TEXCOORD1;
                UNITY_SHADOW_COORDS(2)
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.id = v.uv.x;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_SHADOW(o, float2(0, 0));
                return o;
            }

            [earlydepthstencil]
            float4 frag(v2f i) : SV_Target
            {
                if (i.id < 0.5) return 0;                                  // (a quad not used now)
                UNITY_LIGHT_ATTENUATION(atten, i, i.wp);
                uint id = (uint)(i.id + 0.5), row = (uint)_CFVisInfo.z;
                _CFVis[uint2(id % row, id / row)] = fmod(_CFVisInfo.x, 4096.0) + 0.1 + 0.8 * saturate(atten);
                return 0;
            }
            ENDCG
        }
    }
    FallBack Off
}
