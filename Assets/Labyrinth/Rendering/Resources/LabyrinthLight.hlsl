#ifndef LABYRINTH_LIGHT_INCLUDED
#define LABYRINTH_LIGHT_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _SkySun;  // world-space vector to sun, daylight
    float4 _Weather; // horizontal wind m/s, rain, seconds
    float4 _Air;     // extinction per metre, amber, cover, sea level
    float4 _CloudDeck; // integrated travel in tiles, tiles per metre, deck height
    #if defined(LABYRINTH_DISTRICT)
        float4 _MillWater; // water level, immersion, wheel radius and axle height in metres
        float4 _GlazeRoughness; // stone, timber, linen, unused
        float4 _GroundMap; // district XZ to survey UV, scale then offset
        float4 _CoastMap; // district XZ to fixed bank relief, scale then offset
    #endif
CBUFFER_END

TEXTURE2D(_Clouds);
SAMPLER(sampler_Clouds);

float CellSeed(float2 p)
{
    float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1137, 0.0973));
    q += dot(q, q.yzx + 19.19);
    return frac((q.x + q.y) * q.z);
}

float2 FoldField(float2 p)
{
    return float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x);
}

// Intersect the same moving deck for the sky, cast shade and water reflection.
float2 CloudUV(float3 origin, float3 ray)
{
    float distanceToDeck = max(0, _CloudDeck.w - origin.y) / max(ray.y, 0.045);
    return (origin.xz + ray.xz * distanceToDeck) * _CloudDeck.z - _CloudDeck.xy;
}

half CloudCover(half mass)
{
    half edge = 0.809 - 0.566 * _Air.z;
    return smoothstep(edge - 0.056, edge + 0.081, mass);
}

// A soft shoulder shared by the sky, water and opaque materials. Preserve
// hue near white on WebGL's low-dynamic-range backbuffer.
half3 Expose(half3 color)
{
    half peak = max(color.r, max(color.g, color.b));
    half bright = max(0, peak - 0.59);
    return color * (1 - bright * bright / max(0.01, peak * (bright + 0.41)));
}

// Green tracks the broad bank, blue the rolled edge, alpha its fine structure.
half3 CloudLight(half4 field, half cover, half facing, half sunlight)
{
    half day = _SkySun.w;
    half3 shade = lerp(half3(0.021, 0.035, 0.061), half3(0.394, 0.507, 0.629), day);
    shade *= 1.32 - 0.54 * field.g - 0.33 * _Weather.z;
    half3 white = lerp(half3(1.57, 1.49, 1.32), half3(1.56, 0.94, 0.55), _Air.y);
    half silver = saturate(facing) * (1 - cover);
    half edge = saturate(0.06 + 0.63 * sunlight + 0.39 * (1 - cover) +
                         0.43 * silver + 0.41 * (field.b - 0.5) + 0.19 * (field.a - 0.5));
    return lerp(shade, white, edge * day * (1 - 0.91 * _Weather.z));
}

half3 Horizon()
{
    half3 color = lerp(half3(0.032, 0.055, 0.104), half3(0.68, 0.806, 0.879), _SkySun.w);
    color = lerp(color, half3(1.14, 0.652, 0.363), _Air.y * (0.28 + 0.37 * _SkySun.w));
    return lerp(color, half3(0.38, 0.47, 0.55) * (0.17 + _SkySun.w * 0.83), _Weather.z * 0.77);
}

half3 Vault(float rise, float facing)
{
    half3 high = lerp(half3(0.0034, 0.009, 0.028), half3(0.025, 0.171, 0.456), _SkySun.w);
    high = lerp(high, half3(0.143, 0.202, 0.285) * (0.11 + _SkySun.w * 0.89), _Weather.z);
    half air = exp2(-5.2 * saturate(rise));
    half forward = saturate(facing);
    half3 color = lerp(high, Horizon(), air);
    color += half3(0.41, 0.35, 0.257) * forward * forward * _SkySun.w * (0.35 + 0.65 * air) * (1 - _Weather.z);
    return color;
}

half3 Haze(half3 color, float3 p, float3 view)
{
    float range = length(_WorldSpaceCameraPos - p);
    float low = saturate(1 - (p.y - _Air.w) * 0.019);
    float thickness = _Air.x * (0.76 + 0.49 * low) * max(0, range - 8);
    half mist = 1 - exp2(-1.443 * thickness);
    half3 veil = Horizon() * lerp(half3(0.48, 0.57, 0.72), half3(1, 1, 1), mist);
    half sunward = saturate(dot(-view, _SkySun.xyz));
    veil += half3(0.30, 0.18, 0.067) * sunward * sunward * sunward * _SkySun.w * (1 - _Weather.z);
    return Expose(lerp(color, veil, mist));
}
#endif
