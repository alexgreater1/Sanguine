// (98) Bubbles of blood: a sucking chest wound's froth (FlowCore.Sucking.cs) and the bubbles at a choking mouth (FlowCore.Choke.cs).
// Owner of the 97 look (solid beads shaded as a film): "mostly unchanged ... they should be entirely different". A bubble is air in
// a film of blood a hair thick, so it is drawn as one: see-through. Pass 1 multiplies what lies behind by the light that gets
// through two films (hardly any change through its middle, deep red where the film is seen edge-on); pass 2 adds what the films
// give off: the room mirrored in the front film (strong at the edge, Fresnel), weaker in the back one from inside, the light's
// sharp glint on each and a faint pink sheen of the film itself. Quads as the drops' beads (CarlFlowDrops): uv = corner x half
// sizes, DROP_MARGIN bigger; the eye's ray against the ellipsoid gives both films.
Shader "Hidden/CarlFlow/Bubble"
{
    SubShader
    {
        Tags { "RenderType"="CarlFlowDrop" "Queue"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "DisableBatching"="True" }
        Cull Off
        ZWrite Off
        ZTest LEqual

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "UnityLightingCommon.cginc"
        #ifndef UNITY_PASS_FORWARDBASE
        #define UNITY_PASS_FORWARDBASE
        #endif
        #include "CarlFlowRoom.cginc"

        float4 _CFColor;   // blood colour
        float4 _CFTint;    // x = brightness, y = shine
        #define DROP_MARGIN 1.15

        struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
        struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 centre : TEXCOORD1; float3 axA : TEXCOORD2; float3 axN : TEXCOORD3; float3 hs : TEXCOORD4; };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 a = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
            float3 n = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
            o.wp = wp;
            o.axA = a;
            o.axN = n;
            o.hs = float3(abs(v.uv), frac(v.uv2.x));
            o.centre = wp - (a * v.uv.x + cross(n, a) * v.uv.y) * DROP_MARGIN;
            return o;
        }

        // the eye's ray through the bubble: where it goes in (n: the film's outer normal there) and where it comes out (nb)
        bool Through(v2f i, out float3 n, out float3 nb, out float3 rd)
        {
            float3 a = normalize(i.axA), nn = normalize(i.axN), bb = cross(nn, a);
            rd = normalize(i.wp - _WorldSpaceCameraPos);
            float3 oc = _WorldSpaceCameraPos - i.centre;
            float2 hs = max(i.hs.xy, 1e-6);
            float3 o3 = float3(dot(oc, a) / hs.x, dot(oc, bb) / hs.y, dot(oc, nn) / hs.y);
            float3 d3 = float3(dot(rd, a) / hs.x, dot(rd, bb) / hs.y, dot(rd, nn) / hs.y);
            float qa = dot(d3, d3), qb = dot(o3, d3), qc = dot(o3, o3) - 1.0;
            float disc = qb * qb - qa * qc;
            n = nb = float3(0, 0, 1);
            if (disc <= 0.0) return false;
            float s = sqrt(disc);
            float3 h1 = o3 + d3 * ((-qb - s) / qa), h2 = o3 + d3 * ((-qb + s) / qa);
            n = normalize(a * (h1.x / hs.x) + bb * (h1.y / hs.y) + nn * (h1.z / hs.y));
            nb = normalize(a * (h2.x / hs.x) + bb * (h2.y / hs.y) + nn * (h2.z / hs.y));
            return true;
        }

        // how much of the light one film takes, seen at this slant (its thickness along the ray)
        float FilmTakes(float ndv, float seed) { return 1.0 - exp(-(0.17 + 0.07 * seed) / max(ndv, 0.05)); }   // (99: thicker: 0.09 read as glass)
        ENDCG

        // 1: what lies behind, seen through its two films
        Pass
        {
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                float3 n, nb, rd;
                if (!Through(i, n, nb, rd)) discard;
                float t1 = FilmTakes(saturate(-dot(n, rd)), i.hs.z), t2 = FilmTakes(saturate(dot(nb, rd)), i.hs.z);
                float takes = 1.0 - (1.0 - t1) * (1.0 - t2);
                // (blood lets red through: whatever colour it is set to, its brightest channel passes)
                float3 c = max(_CFColor.rgb, 1e-3);
                float3 lets = saturate(c / max(c.r, max(c.g, c.b))) * 0.85 + 0.15;
                return float4(lerp(float3(1, 1, 1), lets * (0.82 - 0.45 * takes), saturate(0.38 + takes * 1.5)), 1);   // (99: tinted through its middle too)
            }
            ENDCG
        }

        // 2: what the films give off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                float3 n, nb, rd;
                if (!Through(i, n, nb, rd)) discard;
                float3 v = -rd;
                float ndv = saturate(dot(n, v)), ndvB = saturate(dot(nb, rd));
                half3 amb = ProbeFix(max(ShadeSH9(float4(n, 1.0)), 0.0));
                half3 Lc = _LightColor0.rgb * SunShadow();
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float air = AirLight(amb, Lc);
                if (dot(Lc, half3(0.3, 0.59, 0.11)) < 0.01) { L = normalize(float3(0.6, 0.65, 0.45)); Lc = amb * 1.2 + 0.1; }   // (no sun: a light from above)
                // the room mirrored: in the front film, and (fainter, blurrier) in the back one seen from inside
                float F = 0.04 + 0.96 * pow(1.0 - ndv, 5.0), Fb = 0.04 + 0.96 * pow(1.0 - ndvB, 5.0);
                half3 env = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflect(rd, n), 0.6), unity_SpecCube0_HDR);
                half3 envB = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflect(rd, -nb), 2.0), unity_SpecCube0_HDR);
                float3 c = env * F * 0.45 + envB * Fb * 0.12;   // (99: was 0.85 / 0.30: too bright)
                // the light's glints: a sharp window on the front, a softer one on the back's inner face
                float3 H = normalize(L + v);
                float g = _CFTint.y;
                c += Lc * (pow(saturate(dot(n, H)), 900.0) * 1.3 + pow(saturate(dot(n, H)), 90.0) * 0.04) * g;
                c += Lc * pow(saturate(dot(-nb, H)), 260.0) * 0.2 * g;
                // the film itself: a little light scattered in it, pink where it is seen edge-on, swirled
                float takes = FilmTakes(ndv, i.hs.z);
                float swirl = 0.75 + 0.25 * sin(dot(n, float3(17.0, 23.0, 11.0)) + i.hs.z * 40.0);
                float3 film = saturate(_CFColor.rgb * float3(1.7, 2.0, 2.0) + 0.02);
                c += film * (amb * 0.8 + Lc * 0.25 * saturate(dot(n, L) * 0.5 + 0.5)) * (0.25 + takes) * 0.30 * swirl;
                return float4(c * air * _CFTint.x, 0);
            }
            ENDCG
        }
    }
    FallBack Off
}
