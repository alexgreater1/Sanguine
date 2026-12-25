// CarlFlow (178): what presses into the ski town's snow (FlowCore.Snow.Tracks.cs) drawn into one texture over the whole map, r = how deep, 0..1; the map's
// snow (SanguineMaps/Shaders/MapSnow.shader) reads it as _CFSnowTex. Pass 0: one stamp, a quad of its own (GL, corners 0..1), only ever deeper (Max).
// Pass 1: snow falling into them: a step shallower everywhere.
// _SnA = (middle x, z, half width, half length), _SnB = (cos, sin of the way its length lies (sin along x), depth, kind: 0 round, 1 a boot's sole, 2 the groomer's cleats,
// 3 a lane), _SnC = (what is added along it, for the cleats' beat (m), left / right foot -1 / 1, 0, 0), _SnR = the map's (x0, z0, 1 / width, 1 / depth)
Shader "Hidden/CarlFlow/SnowStamp"
{
    SubShader
    {
        Tags { "Queue"="Overlay" }
        ZTest Always ZWrite Off Cull Off
        CGINCLUDE
        #include "UnityCG.cginc"
        float4 _SnA, _SnB, _SnC, _SnR;
        struct v2f { float4 pos : SV_POSITION; float2 q : TEXCOORD0; };
        v2f vert(float4 v : POSITION)
        {
            v2f o;
            float2 q = (v.xy * 2.0 - 1.0) * 1.12;
            float2 along = float2(_SnB.y, _SnB.x), side = float2(_SnB.x, -_SnB.y);
            float2 w = _SnA.xy + side * (q.x * _SnA.z) + along * (q.y * _SnA.w);
            float2 uv = (w - _SnR.xy) * _SnR.zw;
            o.pos = float4(uv * 2.0 - 1.0, 0.5, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
            o.pos.y = -o.pos.y;
            #endif
            o.q = q;
            return o;
        }
        v2f vertAll(float4 v : POSITION) { v2f o; o.pos = float4(v.xy * 2.0 - 1.0, 0.5, 1.0); o.q = 0; return o; }
        float Oval(float2 q, float2 c, float2 r) { float2 d = (q - c) / r; return saturate((1.0 - dot(d, d)) * 2.4); }
        float4 frag(v2f i) : SV_Target
        {
            float2 q = i.q; float k = _SnB.w;
            float round0 = saturate((1.0 - dot(q, q)) * 1.7);
            // a sole: the ball of the foot and the heel, bars across it
            float2 f = float2(q.x * _SnC.y, q.y);
            float sole = max(max(Oval(f, float2(0.06, 0.36), float2(0.92, 0.66)), Oval(f, float2(-0.02, -0.66), float2(0.72, 0.36))), Oval(f, float2(0.12, -0.18), float2(0.62, 0.5)));
            sole *= 0.72 + 0.28 * smoothstep(0.35, 0.6, abs(frac(q.y * 4.2) - 0.5) * 2.0);
            float edge = saturate((1.0 - abs(q.x)) * 9.0) * saturate((1.0 - abs(q.y)) * 4.0);
            float cleat = edge * (0.45 + 0.55 * smoothstep(0.25, 0.65, abs(frac((q.y * _SnA.w + _SnC.x) / 0.17) - 0.5) * 2.0));
            float lane = saturate((1.0 - abs(q.x)) * 6.0) * saturate((1.0 - abs(q.y)) * 3.0);
            float d = k < 0.5 ? round0 : k < 1.5 ? sole : k < 2.5 ? cleat : lane;
            return (d * _SnB.z).xxxx;
        }
        float4 fragLess(v2f i) : SV_Target { return _SnC.xxxx; }
        ENDCG
        Pass
        {
            BlendOp Max
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            BlendOp RevSub
            Blend One One
            CGPROGRAM
            #pragma vertex vertAll
            #pragma fragment fragLess
            #pragma target 3.0
            ENDCG
        }
    }
}