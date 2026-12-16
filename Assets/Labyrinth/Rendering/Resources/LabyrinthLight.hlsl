#ifndef LABYRINTH_LIGHT_INCLUDED
#define LABYRINTH_LIGHT_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _SkySun;  // world-space vector to sun, daylight
    float4 _Weather; // horizontal wind m/s, rain, seconds
    float4 _Air;     // extinction per metre, amber, cover, sea level
CBUFFER_END

float CellSeed(float2 p)
{
    float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1137, 0.0973));
    q += dot(q, q.yzx + 19.19);
    return frac((q.x + q.y) * q.z);
}

float SoftField(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(CellSeed(cell), CellSeed(cell + float2(1, 0)), f.x);
    float b = lerp(CellSeed(cell + float2(0, 1)), CellSeed(cell + 1), f.x);
    return lerp(a, b, f.y);
}

float2 FoldField(float2 p)
{
    return float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x);
}

// An advected deck of clouds. Sunlight and the sky sample the same plane.
float CloudCover(float3 origin, float3 ray)
{
    float distanceToDeck = max(0, 164.0 - origin.y) / max(ray.y, 0.045);
    float2 p = (origin.xz + ray.xz * distanceToDeck - _Weather.xy * _Weather.w * 0.71) * 0.0051;
    float mass = 0.64 * SoftField(p) + 0.25 * SoftField(FoldField(p) * 2.46)
               + 0.11 * SoftField(p * 6.13);
    float edge = 0.89 - 0.63 * _Air.z;
    return smoothstep(edge - 0.085, edge + 0.095, mass);
}

half3 Horizon()
{
    half3 color = lerp(half3(0.038, 0.070, 0.118), half3(0.62, 0.755, 0.794), _SkySun.w);
    color = lerp(color, half3(0.982, 0.558, 0.293), _Air.y * (0.28 + 0.32 * _SkySun.w));
    return lerp(color, half3(0.38, 0.47, 0.55) * (0.17 + _SkySun.w * 0.83), _Weather.z * 0.77);
}

half3 Vault(float rise)
{
    half3 high = lerp(half3(0.0048, 0.0108, 0.032), half3(0.065, 0.275, 0.492), _SkySun.w);
    high = lerp(high, half3(0.171, 0.233, 0.304) * (0.11 + _SkySun.w * 0.89), _Weather.z);
    return lerp(Horizon(), high, pow(saturate(rise), 0.46));
}

half3 Haze(half3 color, float3 p, float3 view)
{
    float range = length(_WorldSpaceCameraPos - p);
    float low = saturate(1 - max(0, p.y - _Air.w) * 0.012);
    float thickness = _Air.x * (0.75 + 0.54 * low) * max(0, range - 8);
    half3 veil = lerp(Horizon(), Vault(0.38), 0.4);
    veil += half3(0.20, 0.114, 0.043) * pow(saturate(dot(-view, _SkySun.xyz)), 6) * _SkySun.w;
    return lerp(color, veil, 1 - exp2(-1.443 * thickness));
}
#endif
