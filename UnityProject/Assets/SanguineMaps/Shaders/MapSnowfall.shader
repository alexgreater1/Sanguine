// (178) Sanguine's maps: snow falling. One mesh of small quads, each a flake: its place in a box of _Box m (uv2 = where across, uv3 = height and its own number)
// moves down and drifts by time, and the box is wrapped round the eye, so there is always snow round whoever looks. None in the houses: _In0-7 (x0, z0, x1, z1)
// with their roofs' heights in _InY0 / _InY1.
Shader "Hidden/CarlFlow/MapSnowfall"
{
    Properties
    {
        _Color ("Flake", Color) = (0.8,0.86,0.95,1)
        _Box ("Box (m), fall (m/s), drift (m/s), flake size (m)", Vector) = (21, 0.80, 0.35, 0.0085)
        _In0 ("House 0", Vector) = (0,0,0,0)
        _In1 ("House 1", Vector) = (0,0,0,0)
        _In2 ("House 2", Vector) = (0,0,0,0)
        _In3 ("House 3", Vector) = (0,0,0,0)
        _In4 ("House 4", Vector) = (0,0,0,0)
        _In5 ("House 5", Vector) = (0,0,0,0)
        _In6 ("House 6", Vector) = (0,0,0,0)
        _In7 ("House 7", Vector) = (0,0,0,0)
        _InY0 ("Roofs 0-3", Vector) = (0,0,0,0)
        _InY1 ("Roofs 4-7", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+30" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            half4 _Color;
            float4 _Box, _In0, _In1, _In2, _In3, _In4, _In5, _In6, _In7, _InY0, _InY1;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 at : TEXCOORD1; float2 more : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; UNITY_FOG_COORDS(2) UNITY_VERTEX_OUTPUT_STEREO };
            float In(float3 w, float4 b, float y) { return step(b.x, w.x) * step(w.x, b.z) * step(b.y, w.z) * step(w.z, b.w) * step(w.y, y); }
            v2f vert(appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float B = _Box.x, n = i.more.y, t = _Time.y;
                float3 eye = _WorldSpaceCameraPos;
                float3 p = float3(i.at.x, i.more.x, i.at.y) * B;
                p.y -= t * _Box.y * (0.7 + 0.6 * n);
                p.x += _Box.z * t * 0.6 + sin(t * (0.6 + n) + n * 40.0) * 0.28;
                p.z += _Box.z * t * 0.25 + cos(t * (0.5 + 0.8 * n) + n * 71.0) * 0.28;
                float3 w = eye + (frac((p - eye) / B + 0.5) - 0.5) * B;
                float3 vp = mul(UNITY_MATRIX_V, float4(w, 1)).xyz;
                float dist = length(vp);
                float hid = In(w, _In0, _InY0.x) + In(w, _In1, _InY0.y) + In(w, _In2, _InY0.z) + In(w, _In3, _InY0.w)
                          + In(w, _In4, _InY1.x) + In(w, _In5, _InY1.y) + In(w, _In6, _InY1.z) + In(w, _In7, _InY1.w);
                // never under a pixel wide: then fainter instead
                float s = _Box.w * (0.6 + 0.8 * frac(n * 13.7)), px = dist * 0.0011, big = max(s, px);
                vp.xy += (i.uv - 0.0) * big;
                o.pos = hid > 0.5 ? float4(0, 0, -10, 1) : mul(UNITY_MATRIX_P, float4(vp, 1));
                o.uv = i.uv;
                o.k = float2(saturate(s / px) * saturate((dist - 0.35) / 0.5) * saturate((B * 0.5 - dist) / (B * 0.18)), n);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                half a = saturate((1 - dot(i.uv, i.uv)) * 1.6) * i.k.x * _Color.a;
                half4 c = half4(_Color.rgb * (0.8 + 0.3 * i.k.y), a);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
