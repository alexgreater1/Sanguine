// (147) Sanguine's maps: a daytime sky. The clouds are a picture painted once in the editor (MapTex.Sky, SkyPaint.shader): u = the way round,
// v = height above the horizon ^ (1 / 1.6), alpha = how much of the sun gets through. The sun's disc and its glare are drawn here.
// As MapSky: on a dome in the game (RenderSettings.skybox is stripped there), in the editor also the skybox for the bake. Gamma values.
Shader "Hidden/CarlFlow/MapSkyDay"
{
    Properties
    {
        _SkyTex ("Painted sky", 2D) = "grey" {}
        _ToSun ("Towards the sun", Vector) = (-0.5, 0.75, -0.5, 0)
        _SunCol ("Sun", Color) = (1, 0.96, 0.86, 1)
        _Sun ("Sun brightness", Float) = 3
        _Ground ("Below the horizon", Color) = (0.5, 0.52, 0.53, 1)
        _GroundSun ("Below the horizon, towards the sun (a: how much)", Color) = (0.5, 0.52, 0.53, 0)
        _Bright ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _SkyTex;
            float4 _ToSun;
            fixed4 _SunCol, _Ground, _GroundSun;
            float _Sun, _Bright;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float el = asin(clamp(d.y, -1, 1)) / (UNITY_PI * 0.5);
                float2 uv = float2(atan2(d.x, d.z) / (2 * UNITY_PI) + 0.5, pow(max(el, 0), 0.625));
                float4 t = tex2Dlod(_SkyTex, float4(uv, 0, 0));
                float3 col = t.rgb * _Bright;
                float mu = dot(d, normalize(_ToSun.xyz));
                float open = t.a * t.a;
                col += _SunCol.rgb * open * (_Sun * smoothstep(0.99985, 0.99993, mu) + 0.35 * pow(saturate(mu), 1400) + 0.10 * pow(saturate(mu), 120));
                float side = 0.5 + 0.5 * dot(normalize(d.xz + 1e-6), normalize(_ToSun.xz + 1e-6));
                col = lerp(col, lerp(_Ground.rgb, _GroundSun.rgb, _GroundSun.a * side * side * side), _GroundSun.a > 0 ? smoothstep(0.012, -0.012, d.y) : smoothstep(0.0, -0.05, d.y));
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
