#ifndef OFFROAD_COMMON_INCLUDED
#define OFFROAD_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Shared PBR shading: builds URP InputData / SurfaceData and applies fog.
half4 OffroadShade(float3 positionWS, half3 normalWS, float4 positionCS, half3 albedo, half metallic,
                   half smoothness, half occlusion, half3 emission, half alpha, float fogCoord)
{
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.positionCS = positionCS;
    inputData.normalWS = NormalizeNormalPerPixel(normalWS);
    inputData.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(positionWS));
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
    inputData.shadowCoord = ComputeScreenPos(TransformWorldToHClip(positionWS));
#else
    inputData.shadowCoord = TransformWorldToShadowCoord(positionWS);
#endif
    inputData.fogCoord = fogCoord;
    inputData.bakedGI = SampleSH(inputData.normalWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    inputData.shadowMask = half4(1, 1, 1, 1);

    SurfaceData s = (SurfaceData)0;
    s.albedo = albedo;
    s.metallic = metallic;
    s.specular = half3(0, 0, 0);
    s.smoothness = smoothness;
    s.normalTS = half3(0, 0, 1);
    s.occlusion = occlusion;
    s.emission = emission;
    s.alpha = alpha;

    half4 c = UniversalFragmentPBR(inputData, s);
    c.rgb = MixFog(c.rgb, fogCoord);
    return c;
}

// Shadow caster helpers
float3 _LightDirection;
float3 _LightPosition;

float4 OffroadShadowPositionCS(float3 positionWS, float3 normalWS)
{
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 L = normalize(_LightPosition - positionWS);
#else
    float3 L = _LightDirection;
#endif
    float4 cs = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, L));
    return ApplyShadowClamping(cs);
}

// Hash / noise utilities
float OffroadHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float OffroadValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float a = OffroadHash(i);
    float b = OffroadHash(i + float2(1, 0));
    float c = OffroadHash(i + float2(0, 1));
    float d = OffroadHash(i + float2(1, 1));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float OffroadFbm(float2 p)
{
    float v = 0.0, a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        v += a * OffroadValueNoise(p);
        p = p * 2.03 + 17.1;
        a *= 0.5;
    }
    return v;
}

// Blend a tangent-space normal sampled with world XZ projection into world space (Y-up surfaces).
half3 OffroadTopNormal(half3 nTS, half3 geomNormalWS)
{
    // whiteout-style blend around the geometric normal
    half3 n = half3(nTS.x, nTS.z, nTS.y);
    half3 g = geomNormalWS;
    return normalize(half3(n.x + g.x, g.y, n.z + g.z));
}

#endif
