#ifndef LABYRINTH_FRAME_INCLUDED
#define LABYRINTH_FRAME_INCLUDED
// The light, air, weather and sea of this frame, shared by every surface.
// FrameFacts.cs fills it in the same order. The offline studio wraps the
// block in a buffer of its own; in the game these are global properties.
#ifndef LABYRINTH_STUDIO
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#define FRAME_START
#define FRAME_END
#endif

FRAME_START
float4 _LabSun;     // towards the key light, 1 for sun and 0 for moon
float4 _LabKey;     // key light on a facing white surface, share cut by broken cloud
float4 _LabUp;      // light from the sky above, radiance of a unit of sun
float4 _LabSide;    // light from the horizon, haze of the air
float4 _LabDown;    // light off the ground, height of the sun in radians
float4 _LabHaze;    // loss per metre at sea level, fall per metre up, glow, sea level
float4 _LabWind;    // m/s along x and z, speed, seconds
float4 _LabWet;     // rain, soaked ground, exposure, night
float4 _LabSwell;   // the way the open swell travels, its height m, unused
float4 _LabField;   // world to coast field: rotation and offset
float4 _LabFieldTo; // offset, metres the air has blown along x and z
float4 _LabBed;     // world to height map: scale then offset
float4 _LabDeck;    // cloud drift in tiles of 10 km, cover
float4 _LabSlide;   // km the clouds have moved since the dome was drawn
float4 _LabShelterMap;   // world to shelter map: scale then offset
float4 _LabSkinRate[32]; // tiles a metre, relief and layer of each scan
FRAME_END

TEXTURE2D(_LabDome);
SAMPLER(sampler_LabDome);

float Hash12(float2 p)
{
    float3 q = frac(float3(p.xyx) * .1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// The dome keeps most of its rows near the horizon.
float2 DomeUV(float3 ray)
{
    float turn = atan2(ray.z, ray.x) * .15915494;
    float rise = asin(clamp(ray.y, -1, 1)) * .63661977;
    return float2(turn, .125 + .875 * sqrt(max(0, rise)) - .125 * sqrt(max(0, -rise)) * step(rise, 0));
}

half3 Dome(float3 ray, float mip)
{
    return SAMPLE_TEXTURE2D_LOD(_LabDome, sampler_LabDome, DomeUV(ray), mip).rgb;
}

// Scene light to screen light. AgX, after Troy Sobotka, in Benjamin
// Wrensch's compact fit. Bright colours run to white the way film does.
half3 Develop(float3 c)
{
    c = max(c, 1e-6);
    c = float3(dot(c, float3(.842479, .0784336, .0792237)),
               dot(c, float3(.0423282, .8784686, .0791661)),
               dot(c, float3(.0423757, .0784336, .879143)));
    c = saturate((log2(c) + 12.47393) / 16.5);
    float3 s = c * c, q = s * s;
    c = 15.5 * q * s - 40.14 * q * c + 31.96 * q - 6.868 * s * c + .4298 * s + .1191 * c - .00232;
    // A little more contrast and colour than the neutral curve.
    c = pow(max(0, c), 1.30);
    float grey = dot(c, float3(.2126, .7152, .0722));
    c = grey + (c - grey) * 1.30;
    c = float3(dot(c, float3(1.196879, -.0980209, -.0990297)),
               dot(c, float3(-.0528969, 1.151903, -.0989612)),
               dot(c, float3(-.0529716, -.0980435, 1.151074)));
    return pow(saturate(c), 2.2);
}

// Air between the eye and a point, thinner with height.
half3 Through(half3 color, float3 p)
{
    float3 d = p - _WorldSpaceCameraPos;
    float range = length(d);
    float3 ray = d / max(1e-3, range);
    float fall = _LabHaze.y, low = max(0, _WorldSpaceCameraPos.y - _LabHaze.w);
    float climb = ray.y * fall;
    float run = abs(climb) > 1e-5 ? (1 - exp(-climb * range)) / climb : range;
    float thick = _LabHaze.x * exp(-low * fall) * max(0, run);
    half clear = exp(-thick);
    half3 veil = Dome(normalize(float3(ray.x, .03 + max(0, ray.y), ray.z)), 5);
    half sunward = saturate(dot(ray, _LabSun.xyz));
    veil += _LabKey.rgb * (_LabHaze.z * .22 * pow(sunward, 10));
    return color * clear + veil * (1 - clear);
}

struct Matter
{
    half3 albedo;
    half rough;
    float3 normal;
    half shelter;   // share of the sky that reaches it
    half shine;     // reflectance at a right angle
    half through;   // light let through a leaf
};

half3 AmbientLight(float3 n, half shelter)
{
    half3 sky = n.y > 0 ? lerp(_LabSide.rgb, _LabUp.rgb, n.y) : lerp(_LabSide.rgb, _LabDown.rgb, -n.y);
    // Light that has already met the neighbours comes back a little warmer.
    return sky * lerp(half3(.055, .05, .042) + .945 * shelter, 1, shelter);
}

half3 Shine(Matter m, float3 eye, half shade)
{
    float3 n = m.normal, l = _LabSun.xyz;
    float nl = dot(n, l), nv = max(.02, dot(n, eye));
    float3 h = normalize(l + eye);
    float nh = saturate(dot(n, h)), lh = saturate(dot(l, h));
    float a = max(.02, m.rough * m.rough), a2 = a * a;
    float d = nh * nh * (a2 - 1) + 1;
    float spread = a2 / (d * d);
    // Karis' mobile fit: visibility and the rise at the edge in one term.
    half f = m.shine;
    float v = 1 / (max(.1, lh * lh) * (4 * a + 2));
    half lit = saturate(nl);
    half3 key = _LabKey.rgb * shade;
    half3 color = m.albedo * key * lit;
    color += key * (min(24, spread * v) * f * lit);
    color += m.albedo * key * (m.through * saturate(.35 - .9 * nl) * (.45 + 1.1 * pow(saturate(-dot(eye, l)), 4)));

    half3 ambient = AmbientLight(n, m.shelter);
    color += m.albedo * ambient;
    // Karis' fit of the environment term.
    float4 r = m.rough * float4(-1, -.0275, -.572, .022) + float4(1, .0425, 1.04, -.04);
    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    float2 ab = float2(-1.04, 1.04) * a004 + r.zw;
    float3 back = reflect(-eye, n);
    half3 seen = Dome(back, 2 + 6 * m.rough) * saturate(1 + 2.2 * back.y) + _LabDown.rgb * saturate(-2 * back.y);
    color += seen * ((m.shine * ab.x + ab.y) * m.shelter * lerp(1, .35, m.rough));
    return color;
}

half KeyShade(float3 p, float3 n)
{
    // Look from a little off the surface, more where the light grazes it.
    float graze = 1 - saturate(dot(n, _LabSun.xyz));
    p += n * (.012 + .05 * graze) + _LabSun.xyz * .02;
    float4 at = TransformWorldToShadowCoord(p);
    half cast = GetMainLight(at).shadowAttenuation;
    return lerp(cast, 1, GetMainLightShadowFade(p));
}

// Lamps and fires. Few of them, near the eye.
half3 LampLight(float3 p, float4 clip, float3 n, half3 albedo)
{
    half3 sum = 0;
    InputData inputData = (InputData)0;
    inputData.positionWS = p;
    inputData.normalWS = n;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(clip);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light lamp = GetAdditionalLight(lightIndex, p);
        half wrap = saturate(.85 * dot(n, lamp.direction) + .15);
        sum += lamp.color * (min(12, lamp.distanceAttenuation) * wrap);
    LIGHT_LOOP_END
    // Lamps are set for the eye at night. By day it hardly sees them.
    return albedo * sum * (_LabWet.z * .18);
}
#endif
