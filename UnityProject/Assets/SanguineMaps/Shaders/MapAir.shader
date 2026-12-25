// (173) Sanguine's maps: light in the air. _Cone 0: a soft glow round a lamp, always facing the eye (the mesh has four points in the lamp's place, its normals
// how far out each goes, uv -1..1). _Cone 1: the faint shaft under a high lamp (a cone round it, uv.x 0 at the lamp, 1 at its end). Only adds light.
Shader "Hidden/CarlFlow/MapAir"
{
    Properties
    {
        [HDR] _Color ("Light", Color) = (0.1,0.1,0.1,1)
        _Cone ("A shaft", Float) = 0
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
            half _Cone;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 v : TEXCOORD2; float2 k : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = mul(unity_ObjectToWorld, float4(i.vertex.xyz, 1)).xyz;
                float3 vp = mul(UNITY_MATRIX_V, float4(w, 1)).xyz;
                float d = max(length(vp), 0.01);
                if (_Cone < 0.5)
                {
                    // towards the eye along the line of sight: not cut off by what the lamp hangs on
                    float s = 1 - clamp(abs(i.normal.x) * 0.55 / d, 0, 0.6);
                    vp.xy += i.normal.xy;
                    vp *= s;
                }
                o.pos = mul(UNITY_MATRIX_P, float4(vp, 1));
                o.uv = i.uv;
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = _WorldSpaceCameraPos - w;
                float f = d * unity_FogParams.x;                  // (exp2, as the maps' haze)
                o.k = float2(saturate((d - 0.35) / 1.4), exp2(-f * f));
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                half a;
                if (_Cone < 0.5) { half g = saturate(1 - length(i.uv)); a = g * g * (0.7 + 0.3 * g); }
                else { half f = abs(dot(normalize(i.n), normalize(i.v))); half t = saturate(1 - i.uv.x); a = f * f * t * t; }
                half3 c = _Color.rgb * (a * i.k.x * i.k.y);
                // (no steps in the dark)
                float r = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) - 0.5;
                return half4(max(c + r / 255.0 * step(0.0005, a), 0), 0);
            }
            ENDCG
        }
    }
    FallBack Off
}
