// (178) Sanguine's maps: strings of small lights, all of an area in one mesh: each bulb a quad that faces the eye (its four points in the bulb's place, uv -1..1,
// normal.x = how far out its glow goes (m), normal.y = its own number 0..1, colour = its light), a bright core and a soft glow. Only adds light.
Shader "Hidden/CarlFlow/MapFairy"
{
    Properties
    {
        [HDR] _Color ("Strength", Color) = (1,1,1,1)
        _Twinkle ("How much they twinkle", Float) = 0.35
        _Core ("The bulb's share of the glow's width", Float) = 0.16
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            half4 _Color;
            half _Twinkle, _Core;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; fixed4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 c : TEXCOORD1; half core : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = mul(unity_ObjectToWorld, float4(i.vertex.xyz, 1)).xyz;
                float3 vp = mul(UNITY_MATRIX_V, float4(w, 1)).xyz;
                float d = max(length(vp), 0.01), n = i.normal.y;
                float size = max(i.normal.x, d * 0.006);                       // (far off: still a point of light)
                vp.xy += i.uv * size;
                vp *= 1 - clamp(0.05 / d, 0, 0.5);
                o.pos = mul(UNITY_MATRIX_P, float4(vp, 1));
                o.uv = i.uv;
                float tw = 1 + _Twinkle * (sin(_Time.y * (1.1 + 1.7 * n) + n * 113.0) * 0.6 + sin(_Time.y * (2.9 + n) + n * 41.0) * 0.4);
                float f = d * unity_FogParams.x;
                o.c = i.color.rgb * _Color.rgb * tw * exp2(-f * f) * min(1, i.normal.x / (d * 0.006) + 0.25);
                o.core = _Core;
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                half r = length(i.uv), g = saturate(1 - r);
                half core = saturate((i.core - r) / (i.core * 0.5));
                half3 c = i.c * (g * g * g * 0.30 + core * 1.1) + core * core * 0.35 * dot(i.c, 0.33);
                return half4(c, 0);
            }
            ENDCG
        }
    }
    FallBack Off
}
