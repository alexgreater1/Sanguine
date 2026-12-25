// Which blood patches can be seen at all (FlowCore.Seen.cs): every patch gets an invisible box a
// little bigger than itself, drawn after everything solid. Where a box isn't hidden behind
// something solid, it writes the frame number into its own texel of _CFVis, which the CPU reads
// back a few frames later: patches nobody has seen for a while aren't drawn. Draws nothing itself.
// Nothing see-through (glass) writes depth, so blood behind a window counts as seen.
Shader "Hidden/CarlFlow/Vis"
{
    SubShader
    {
        // last of the solid queue (bodies and their blood included); its own RenderType and no
        // shadow caster pass, so it stays out of depth passes
        Tags { "RenderType"="CarlFlowVis" "Queue"="Geometry+499" "DisableBatching"="True" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        ColorMask 0
        ZWrite Off
        ZTest LEqual
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #include "UnityCG.cginc"

            RWTexture2D<float> _CFVis : register(u1);
            float4 _CFVisInfo;         // x = frame number, y = shown patches are only tested every y-th frame, z = ids per row, w = the canary's id

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };   // uv = (id, 1 = hidden now: tested every frame)
            struct v2f { float4 pos : SV_POSITION; nointerpolation float id : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.id = v.uv.x;
                if (v.uv.x > _CFVisInfo.w - 0.5)
                {
                    // the canary: a few pixels at the near plane, always seen; as long as it comes
                    // back the whole thing works (the boxes are drawn and the writes arrive)
                    o.pos = float4(v.vertex.xy * 0.02, UNITY_NEAR_CLIP_VALUE, 1);
                    return o;
                }
                float turn = fmod(v.uv.x + _CFVisInfo.x, _CFVisInfo.y);
                if (v.uv.y < 0.5 && turn > 0.5) { o.pos = float4(2, 2, 2, 1); return o; }   // not its turn: off screen
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            [earlydepthstencil]
            float4 frag(v2f i) : SV_Target
            {
                uint id = (uint)(i.id + 0.5), row = (uint)_CFVisInfo.z;
                _CFVis[uint2(id % row, id / row)] = _CFVisInfo.x;
                return 0;
            }
            ENDCG
        }
    }
    FallBack Off
}
