// The body of Hidden/CarlFlow/MapLit and MapLitFog (161: the same surface, the second with a fog of its own): textures, baked light, blood on moving things.
#include "UnityPBSLighting.cginc"

sampler2D _MainTex, _BumpMap, _RoughMap, _OccMap, _EmissionMap, _MapLight, _MetalMap, _OpacityMap;
fixed4 _Color, _Ambient;
half4 _AmbSun, _AmbToSun;       // (180) things that aren't baked, out in the low sun: its colour (as much of it as gets there) and where it stands
half _BumpScale, _Metallic, _OccStrength, _MapLightK, _MapBoost, _Cutoff, _SunK, _ProbeGain;
float _Sink; half _VCol;
half4 _Rough, _EmissionColor;

struct Input
{
    float2 uv_MainTex;
    float2 uv2_MapLight;
    float3 worldPos;
    fixed4 color : COLOR;
};

// (149) blood on things that move (the crane's blocks): up to 8 round patches in the thing's own space (xyz, radius; m), set by the game
// side for each one (FlowCore.Site.Blood.cs). In its surface, not a decal over it: it goes round the edges and soaks in
float _SplatN, _SplatAt;
float4 _Splat0, _Splat1, _Splat2, _Splat3, _Splat4, _Splat5, _Splat6, _Splat7;
float4 _CFColor;
float SpHash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float SpNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(SpHash(i), SpHash(i + float3(1, 0, 0)), f.x), lerp(SpHash(i + float3(0, 1, 0)), SpHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(SpHash(i + float3(0, 0, 1)), SpHash(i + float3(1, 0, 1)), f.x), lerp(SpHash(i + float3(0, 1, 1)), SpHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}
float SpOne(float3 p, float4 s, float i) { return i < _SplatN ? 1.0 - length(p - s.xyz) / max(s.w, 1e-4) : -9.0; }
// x = how much it is covered (sharp, ragged edge), y = how thick
float2 Splats(float3 wp)
{
    float3 p = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
    float b = max(max(max(SpOne(p, _Splat0, 0.5), SpOne(p, _Splat1, 1.5)), max(SpOne(p, _Splat2, 2.5), SpOne(p, _Splat3, 3.5))),
                  max(max(SpOne(p, _Splat4, 4.5), SpOne(p, _Splat5, 5.5)), max(SpOne(p, _Splat6, 6.5), SpOne(p, _Splat7, 7.5))));
    float n = 0.52 * SpNoise(p * 42.0 + 3.7) + 0.31 * SpNoise(p * 105.0) + 0.17 * SpNoise(p * 260.0);
    b += (n - 0.5) * 0.95;
    // (uneven: thicker in blots, thin and see-through between them)
    float blot = SpNoise(p * 24.0 + 11.3) * 0.65 + SpNoise(p * 61.0 + 5.1) * 0.35;
    return float2(smoothstep(0.0, 0.05, b), saturate(b * 1.35 + 0.10) * lerp(0.45, 1.15, blot));
}

void vert(inout appdata_full v) { v.vertex.xyz -= v.normal * _Sink; }

struct SurfaceOutputMap
{
    fixed3 Albedo;
    float3 Normal;
    half3 Emission;
    half Metallic;
    half Smoothness;
    half Occlusion;
    fixed Alpha;
    half3 Baked;
    half BakedOn;
};

inline SurfaceOutputStandard Std(SurfaceOutputMap s)
{
    SurfaceOutputStandard o;
    o.Albedo = s.Albedo; o.Normal = s.Normal; o.Emission = s.Emission; o.Metallic = s.Metallic;
    o.Smoothness = s.Smoothness; o.Occlusion = s.Occlusion; o.Alpha = s.Alpha;
    return o;
}

inline half4 LightingMapStd(SurfaceOutputMap s, float3 viewDir, UnityGI gi)
{
    #ifdef UNITY_PASS_FORWARDBASE
    gi.light.color *= _SunK;
    #endif
    return LightingStandard(Std(s), viewDir, gi);
}

inline void LightingMapStd_GI(SurfaceOutputMap s, UnityGIInput data, inout UnityGI gi)
{
    LightingStandard_GI(Std(s), data, gi);
    half3 baked = s.Baked * s.Occlusion;
    half3 amb = _Ambient.a > 0 ? (_Ambient.rgb + _AmbSun.rgb * saturate(dot(s.Normal, _AmbToSun.xyz) * 0.85 + 0.15)) * s.Occlusion : gi.indirect.diffuse;    // things that move: the light round them, set by the builder
    gi.indirect.diffuse = lerp(amb, baked, s.BakedOn);
    // reflections only as bright as the light there: dark corners don't mirror the bright canopy
    half lum = dot(s.Baked, half3(0.3, 0.59, 0.11));
    gi.indirect.specular *= _ProbeGain * lerp(1, saturate(0.15 + lum * 2.2), s.BakedOn);
}

void surf(Input IN, inout SurfaceOutputMap o)
{
    float2 uv = IN.uv_MainTex;
    fixed4 c = tex2D(_MainTex, uv) * _Color;
    clip(tex2D(_OpacityMap, uv).r * c.a - _Cutoff);
    o.Albedo = c.rgb * lerp(fixed3(1, 1, 1), IN.color.rgb, _VCol);      // (177: shade and tint at the points: rows of small things that aren't baked)
    o.Alpha = 1;
    o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
    half r = lerp(_Rough.x, _Rough.y, tex2D(_RoughMap, uv).r);
    o.Smoothness = 1 - r;
    o.Metallic = _Metallic * tex2D(_MetalMap, uv).r;
    o.Occlusion = lerp(1, tex2D(_OccMap, uv).r, _OccStrength);
    o.Emission = tex2D(_EmissionMap, uv).rgb * _EmissionColor.rgb;
    o.Baked = tex2D(_MapLight, IN.uv2_MapLight).rgb * _MapBoost;
    o.BakedOn = _MapLightK;
    [branch] if (_SplatN > 0.5)
    {
        float2 sp = Splats(IN.worldPos);
        half3 bl = dot(_CFColor.rgb, 1.0) > 0.01 ? _CFColor.rgb : half3(0.314, 0.04, 0.04);
        half wet = exp(-max(_Time.y - _SplatAt, 0.0) / 70.0);
        half3 soaked = o.Albedo * (bl / max(max(bl.r, max(bl.g, bl.b)), 0.02)) * lerp(0.34, 0.46, wet);
        half3 col = lerp(soaked, bl * lerp(0.36, 0.62, wet), saturate(0.12 + 1.05 * sp.y));
        o.Albedo = lerp(o.Albedo, col, sp.x * 0.97);
        o.Smoothness = lerp(o.Smoothness, lerp(0.12, 0.22 + 0.42 * sp.y, wet), sp.x);
        o.Normal = normalize(lerp(o.Normal, float3(0.0, 0.0, 1.0), sp.x * sp.y * 0.45 * wet));
        o.Metallic *= 1.0 - sp.x;
    }
}
