// (108) Blood's heat for the game's thermal scope (ImpactLab.Thermal1086). The scope writes heat into the ALPHA of the camera's
// picture (its own pass, after everything is drawn) and its composite turns alpha > 0.01 into warm; it only knows the game's own
// (hidden) pools and stains, so our blood showed as cold floor. FlowCore.Thermal.cs draws one quad a patch over the part of the
// picture where the patch can be (its box, projected), right before the composite; each pixel finds what the camera saw there
// (_CameraDepthTexture), and if that lies on the patch's floor or wall where blood is, writes its heat (BlendOp Max, alpha only).
// Heat = _CFHeatK.x x exp(-age / _CFHeatK.y), as the game cools its pools (Thermal1086.BloodHeat / BloodTau).
Shader "Hidden/CarlFlow/Heat"
{
    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Overlay" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            ColorMask A
            BlendOp Max
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _CFHeatState;     // the patch's state: x = depth (m), y = stain (m), z = age (s)
            sampler2D _CFHeatBed;       // r = floor height over the patch's base (m; +-1000 = blocked / drop), g = walls: how far out of the plane
            float4 _CFHeatAtlas;        // x = atlas px, y = 1 / atlas px
            float4 _CFHeatRect;         // the patch in the atlas: xy = corner uv, zw = size uv
            float4 _CFHeatScreen;       // where it can be on the picture: xy = corner, zw = size (viewport uv)
            float4 _CFHeatO;            // xyz = the patch's corner in the world, w = its side (m)
            float4 _CFHeatU, _CFHeatV, _CFHeatN;   // its axes (floors: +x, +z, up); w of N: 1 on a wall
            float4 _CFHeatProj;         // the camera's projection: P00, P11, P02, P12
            float4 _CFHeatCamP, _CFHeatCamR, _CFHeatCamU, _CFHeatCamF;   // the camera's place and its right, up, forward (Material.SetMatrix is stripped in the game)
            float4 _CFHeatK;            // x = heat of fresh blood, y = cooling time (s), z = 1: the picture is stored upside down
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 vp : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                float2 vp = _CFHeatScreen.xy + v.vertex.xy * _CFHeatScreen.zw;
                o.vp = vp;
                float2 at = vp;
                if (_CFHeatK.z > 0.5) at.y = 1.0 - at.y;
                o.pos = float4(at * 2.0 - 1.0, 0.5, 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                o.pos.y = -o.pos.y;
                #endif
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(i.vp, 0, 0));
                #if defined(UNITY_REVERSED_Z)
                if (raw <= 1e-7) discard;               // nothing there (sky)
                #else
                if (raw >= 1.0 - 1e-7) discard;
                #endif
                float d = LinearEyeDepth(raw);
                float2 ndc = i.vp * 2.0 - 1.0;
                float3 vpos = float3(d * (ndc.x + _CFHeatProj.z) / _CFHeatProj.x, d * (ndc.y + _CFHeatProj.w) / _CFHeatProj.y, -d);
                float3 w = _CFHeatCamP.xyz + _CFHeatCamR.xyz * vpos.x + _CFHeatCamU.xyz * vpos.y - _CFHeatCamF.xyz * vpos.z;
                float3 l = w - _CFHeatO.xyz;
                float2 t01 = float2(dot(l, _CFHeatU.xyz), dot(l, _CFHeatV.xyz)) / _CFHeatO.w;
                if (t01.x < 0.0 || t01.y < 0.0 || t01.x > 1.0 || t01.y > 1.0) discard;
                float ln = dot(l, _CFHeatN.xyz);
                // the texel it lies in (no blending with the blocked codes beside it)
                float2 px = floor((_CFHeatRect.xy + t01 * _CFHeatRect.zw) * _CFHeatAtlas.x) + 0.5;
                float2 auv = px * _CFHeatAtlas.y;
                float4 s = tex2Dlod(_CFHeatState, float4(auv, 0, 0));
                float2 bed = tex2Dlod(_CFHeatBed, float4(auv, 0, 0)).rg;
                float surf = _CFHeatN.w > 0.5 ? bed.g : bed.r;
                if (abs(bed.r) > 100.0) discard;         // blocked or a drop: no floor of ours there
                // on the patch's own surface (within its blood and a little), not something standing over it
                if (ln < surf - 0.025 || ln > surf + max(s.x, 0.0) + 0.02) discard;
                float amount = saturate(s.x / 0.0004) + 0.7 * saturate(s.y / 0.00006);
                if (amount < 0.04) discard;
                float heat = _CFHeatK.x * exp(-max(s.z, 0.0) / max(_CFHeatK.y, 1.0)) * saturate(amount);
                if (heat < 0.012) discard;
                return float4(0, 0, 0, heat);
            }
            ENDCG
        }
    }
}
