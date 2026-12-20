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
        float4 _Tideglass; // inverse height, rib pin radius, grip radius, grip thickness
        float4 _ContactMap; // origin in world metres, reciprocal span
        float _HorizonFade; // shade lost as the direct source crosses the horizon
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

// Sky, cast shade and reflection share the same moving bank. Model a
// finite visible range of 5.65 deck heights through low air. Interpolating
// the reciprocal path preserves the exact overhead projection.
float2 CloudUV(float3 origin, float3 ray)
{
    float distanceToDeck = max(0, _CloudDeck.w - origin.y) / max(0.177 + 0.823 * ray.y, 0.177);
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

half3 Horizon()
{
    half3 color = lerp(half3(0.032, 0.055, 0.104), half3(0.54, 0.695, 0.817), _SkySun.w);
    color = lerp(color, half3(0.95, 0.49, 0.218), _Air.y * (0.27 + 0.32 * _SkySun.w));
    return lerp(color, half3(0.295, 0.382, 0.45) * (0.17 + _SkySun.w * 0.83), _Weather.z * 0.77);
}

half3 Zenith()
{
    half3 high = lerp(half3(0.0034, 0.009, 0.028), half3(0.008, 0.124, 0.347), _SkySun.w);
    high = lerp(high, half3(0.083, 0.124, 0.183) * (0.11 + _SkySun.w * 0.89), _Weather.z);
    return high;
}

half3 SkyGradient(half3 high, half3 band, half daylight, float rise, float facing)
{
    half air = exp2(-7.1 * saturate(rise));
    half forward = saturate(facing);
    half3 color = lerp(high, band, air);
    color += half3(0.301, 0.202, 0.113) * (forward * forward * forward * daylight * (0.22 + 0.78 * air));
    return color;
}

half3 Vault(float rise, float facing)
{
    return SkyGradient(Zenith(), Horizon(), _SkySun.w * (1 - _Weather.z), rise, facing);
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
