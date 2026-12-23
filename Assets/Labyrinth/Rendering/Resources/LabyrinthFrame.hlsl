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
float4 _LabSwell;   // the way the open swell travels, its height m, metres of sea over the eye
float4 _LabField;   // world to coast field: rotation and offset
float4 _LabFieldTo; // offset, metres the air has blown along x and z
float4 _LabBed;     // world to height map: scale then offset
float4 _LabDeck;    // cloud drift in tiles of 10 km, cover, how far the eye has opened in the shade
float4 _LabSlide;   // km the clouds have moved since the dome was drawn, halvings of its size, metres a dot covers at one metre
float4 _LabShelterMap;   // world to shelter map: scale then offset
float4 _LabLand;         // snow and ash lying on it, how much of that falls now, ice on still water
float4 _LabSkinRate[32]; // tiles a metre, relief and layer of each scan
float4 _LabGlow;         // light a wall gains by facing a low sun's side of the sky, and loses by facing away, and how golden the hour is
float4 _LabGather;       // the circle in which all of these stand: middle, reach
float4 _LabStand[8];     // who stands near the eye: place and reach
float4 _LabClad[28];     // mean linear colour of each scan, how much of a dye it takes
float4 _LabRock[8];      // the rocks of the survey, freshly cut
float4 _LabLaunch;       // where the launch lies, metres its deck is lifted, its bow up in radians
float4 _LabShip;         // where the home ship lies, the launch's starboard down in radians, 1 once both are known
FRAME_END

TEXTURE2D(_LabDome);
SAMPLER(sampler_LabDome);

// The courts of the maze. MazeStone.cs fills one texel a court: the area and how
// high its roof hangs, its floor in metres over -16 in two parts, then its rock
// and its roof.
TEXTURE2D(_LabWorks);
SAMPLER(sampler_LabWorks);
// The court a face looks into. A surface that asks for its own reasons hands the
// answer on to KeyShade, which wants the same texel for its roof.
float4 CourtAt(float3 p, float3 n) { return SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (floor((p.xz + n.xz * .3) / 12 + .5) + 32.5) / 64, 0); }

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
    return SAMPLE_TEXTURE2D_LOD(_LabDome, sampler_LabDome, DomeUV(ray), mip - _LabSlide.z).rgb;
}

// The picture is exposed for the ground, and an eye that looks up
// opens again for the sky. Clear blue is lifted by that much: most
// near the skyline, under a high sun. A low sun has already lit
// that part, and smoke, fog or rain keep it shut. Only what is
// seen is lifted. The light on the land is Atmosphere.cs.
float3 Opened(float rise, float sun, float mist)
{
    float open = smoothstep(.10, .55, sun) * (1 - smoothstep(2.4, 4, mist));
    float low = 1 - smoothstep(.12, 1, rise);
    return (1 + open * (.35 + .85 * low)) * (1 + open * float3(-.05, 0, .05));
}

// Scene light to screen light. AgX, after Troy Sobotka, in Benjamin
// Wrensch's compact fit. Bright colours run to white the way film does.
half3 Develop(float3 c)
{
    c = max(c * _LabDeck.w, 1e-6);
    c = float3(dot(c, float3(.842479, .0784336, .0792237)),
               dot(c, float3(.0423282, .8784686, .0791661)),
               dot(c, float3(.0423757, .0784336, .879143)));
    c = saturate((log2(c) + 12.47393) / 16.5);
    float3 s = c * c, q = s * s;
    c = 15.5 * q * s - 40.14 * q * c + 31.96 * q - 6.868 * s * c + .4298 * s + .1191 * c - .00232;
    // A little more contrast and colour than the neutral curve.
    // x^1.2 to a third of a step in 255.
    c = max(0, c);
    c *= .40549 + .81057 * sqrt(c) - .21701 * c;
    float grey = dot(c, float3(.2126, .7152, .0722));
    c = grey + (c - grey) * 1.14;
    c = float3(dot(c, float3(1.196879, -.0980209, -.0990297)),
               dot(c, float3(-.0528969, 1.151903, -.0989612)),
               dot(c, float3(-.0529716, -.0980435, 1.151074)));
    return pow(saturate(c), 2.2);
}

// Light that water sends back along a ray, darker further down.
half3 Depths(float3 ray)
{
    half3 fall = _LabUp.rgb + _LabKey.rgb * (.8 * saturate(_LabSun.y)) * (1 + .9 * pow(saturate(dot(ray, _LabSun.xyz)), 6));
    return half3(.022, .118, .122) * fall * (.62 + .38 * ray.y) * exp(-.16 * _LabSwell.w);
}

// Air between the eye and a point, thinner with height, or the sea: the
// light it adds, and the share of what lies behind that comes through.
half4 Air(float3 p)
{
    float3 d = p - _WorldSpaceCameraPos;
    float range = length(d);
    float3 ray = d / max(1e-3, range);
    [branch] if (_LabSwell.w > 0)
    {
        half3 left = exp(-range * float3(.46, .150, .135));
        return half4(Depths(ray) * (1 - left), dot(left, .3333));
    }
    float fall = _LabHaze.y, low = max(0, _WorldSpaceCameraPos.y - _LabHaze.w);
    float climb = ray.y * fall;
    float run = abs(climb) > 1e-5 ? (1 - exp(-climb * range)) / climb : range;
    // The air is clear for the first hundred metres and gathers further off,
    // so that near and far stand apart. Only rain hangs before the eye.
    run = max(0, run) * lerp(range * range / (range * range + 14400), 1, _LabWet.x);
    float thick = _LabHaze.x * exp(-low * fall) * run;
    // Within a few metres clear air changes nothing the eye can see.
    [branch] if (thick < .0015) return half4(0, 0, 0, 1);
    half clear = exp(-thick);
    half3 veil = Dome(normalize(float3(ray.x, .03 + max(0, ray.y), ray.z)), 5 + _LabGlow.w);
    half sunward = saturate(dot(ray, _LabSun.xyz));
    // It is gold towards the sun, and a little warmer on every side. The red
    // of the low sun itself would lie on the slopes like dust.
    veil *= lerp(1, half3(1.08, .97, .72), _LabGlow.w * (.35 + .65 * sunward));
    veil += lerp(_LabKey.rgb, dot(_LabKey.rgb, half3(.2126, .7152, .0722)) * half3(1.12, .98, .72), _LabGlow.w) * (_LabHaze.z * .22 * pow(sunward, 10) + _LabGlow.w * (.05 + .10 * sunward * sunward * sunward));
    // Thin haze has the soft light of the whole sky. Only where it is thick
    // does it take the glow of the skyline behind it, and meet it in the end.
    half3 soft = (_LabSide.rgb + _LabUp.rgb) * lerp(.5, half3(.56, .50, .44), _LabGlow.w);
    veil = lerp(veil, soft, lerp(.5, .7, _LabGlow.w) * clear);
    return half4(veil * (1 - clear), clear);
}

half3 Through(half3 color, float3 p)
{
    half4 air = Air(p);
    // Water takes the red out of things first.
    [branch] if (_LabSwell.w > 0) return color * exp(-distance(p, _WorldSpaceCameraPos) * float3(.46, .150, .135)) + air.rgb;
    return color * air.w + air.rgb;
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

// What a body that stands beside this place leaves it of the light from
// around. A surface sets it before it asks for its light.
static half _Beside = 1;

// What of the light off the ground is there. Whoever stands between it and the sun sets it first.
static half3 _Below = 1;

// How much of the sky walls and roofs hide here, and whether this is a room
// that has done all this for itself, both set by a surface that knows. Then
// how far the blue has gone out of the light from above. By day the open
// sky is no more than one part of what lights the shade: the rest has met
// walls, boards and earth on its way.
static half _Hidden = 0, _Room = 0, _Calm = 0;

// How far this place lies under a roof of the maze. KeyShade sets it, since
// whatever is lit asks for the sun first.
static half _Roofed = 0;
// How well that keeps the snow off it.
static half _Dry = 0;

// A roof covers one court of twelve metres and lies on the walls to both
// sides. The day comes in at its two ends, unless the next court is roofed as
// well or a wall stands there.
half RoofOver(float3 p, float3 n, float4 w)
{
    uint roof = (uint)(w.a * 255 + .5) >> 3u & 15u;
    half roofed = 0;
    // An early return would not do: the compiler works out both ways after one.
    [branch] if (w.a >= .4 && (roof & 1u) != 0u)
    {
        float above = p.y + 16 - floor(w.g * 255 + .5) - w.b * (255.0 / 256.0);
        // Metres from each end, and how much of the sky before it is seen there.
        float2 at = (p.xz + n.xz * .3) / 12 + .5;
        float along = 12 * frac((roof & 2u) != 0u ? at.y : at.x);
        float2 far = float2(along, 12 - along), seen = 1 - far / sqrt(far * far + 10);
        half open = dot(seen, float2((roof & 4u) != 0u ? 1 : 0, (roof & 8u) != 0u ? 1 : 0));
        // Walls go on above it, and it has a top of its own.
        float hangs = 3.2 + .4 * floor((w.r * 255 + .5) / 16);
        roofed = saturate(1.3 - 1.3 * open) * (n.y > .5 && above > hangs ? 0 : 1 - smoothstep(hangs + .46, hangs + .70, above));
    }
    return roofed;
}
half RoofOver(float3 p, float3 n) { return RoofOver(p, n, CourtAt(p, n)); }

// What falls from the sky stays out there. The wind drives a little of it in at
// the open ends, in tongues a stride wide that are ragged at the rim.
half Dry(half roofed, float2 at)
{
    [branch] if (roofed <= 0) return 0;
    float2 far = sin(1.9 * at + .8 * sin(1.3 * at.yx + 1.7)), mid = sin(7.3 * at.yx + 2.6 * far), near = sin(23 * at + 2.4 * mid.yx);
    return smoothstep(.36, .54, roofed + .08 * (far.x + far.y) + .035 * (mid.x + mid.y) + .05 * near.x * near.y);
}

// Two thirds of the sky's light find their way in under a roof. The eye opens for the
// evening, and for what the low sun reaches. There is none of that in here,
// and it stays as dim as by day.
half Indoors()
{
    half around = dot(_LabSide.rgb, half3(.2126, .7152, .0722));
    return (1 - .34 * _Roofed) * (1 - _Roofed * smoothstep(0, .15, _LabGlow.w) * (1 - min(1, .27 / max(.01, around))));
}

half3 AmbientLight(float3 n, half shelter)
{
    half3 down = _LabDown.rgb * _Below * (1 - .34 * _Roofed), sky = n.y > 0 ? lerp(_LabSide.rgb, _LabUp.rgb, n.y) : lerp(_LabSide.rgb, down, -n.y);
    sky = max(sky * .35, sky + _LabGlow.rgb * dot(n.xz, _LabSun.xz));
    sky = lerp(sky, dot(sky, half3(.2126, .7152, .0722)) * half3(1.0, 1.01, .92), _Calm * saturate(.6 + (n.y > 0 ? .4 : .6) * n.y));
    sky *= Indoors();
    // Light that has already met the neighbours comes back a little warmer.
    // What hides the sky stands in the same day, and sends some of it on.
    return (sky * lerp(half3(.14, .135, .105) + .86 * shelter, 1, shelter) + down * (1.6 * shelter * (1 - shelter))) * _Beside;
}

// Least between their feet, less the higher they leap, and a soft trail on
// the side away from a low sun.
half Beside(float3 p)
{
    half open = 1;
    [branch] if (distance(p, _LabGather.xyz) < _LabGather.w)
        for (int k = 0; k < 8; k++)
        {
            float3 d = p - _LabStand[k].xyz;
            float r = _LabStand[k].w;
            // Empty places, and whoever is too far off, above or below, are left out. Going on
            // to the next one early would not do: the compiler works out both ways after that.
            [branch] if (dot(d.xz, d.xz) < 19 * r * r && d.y <= .6 && d.y >= -1.47)
            {
                float trail = saturate(-dot(d.xz, _LabSun.xz) / (2.6 * r));
                float2 off = d.xz + _LabSun.xz * (trail * 1.7 * r);
                float near = dot(off, off) / (r * r);
                half held = (.54 - .20 * trail) * exp(-.85 * near) + .28 * exp(-5 * near);
                open *= 1 - held * saturate(d.y > 0 ? 1.3 - 2.2 * d.y : 1.1 + .75 * d.y);
            }
        }
    return open;
}

// Where feet, water or a body keep the ground clear. A surface sets it
// before it asks for its light.
static half _Swept = 0;

// Snow or ash lies on whatever faces the sky and stands in the open. The
// scans draw their hollows dark, and those fill first.
Matter Settled(Matter m)
{
    half pale = dot(m.albedo, half3(.2126, .7152, .0722)), swept = max(_Swept, _Dry);
    half lie = smoothstep(.34, .78, m.normal.y - .9 * (pale - .10) - .9 * swept) * smoothstep(.16, .52, m.shelter);
    half snow = lie * _LabLand.x, ash = lie * .8 * _LabLand.y;
    // A film of grey dulls every face the wind can reach.
    m.albedo = lerp(m.albedo, half3(.17, .163, .155), max(ash, .30 * _LabLand.y * m.shelter * (1 - swept)));
    // Fresh snow is white. The shade gives it its blue, and the hollows of what
    // it lies on still show through as soft relief.
    m.albedo = lerp(m.albedo, half3(.80, .82, .84) * (.62 + .38 * saturate(pale * 8)), snow);
    m.normal = normalize(m.normal + float3(0, .40 * (snow + ash), 0));
    m.rough = lerp(m.rough, .82, max(snow, ash));
    m.shine = lerp(m.shine, .02, max(snow, ash));
    m.through *= 1 - max(snow, ash);
    return m;
}

half3 Shine(Matter m, float3 eye, half shade)
{
    [branch] if (_LabLand.x + _LabLand.y > 0) m = Settled(m);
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
    [branch] if (m.through > 0)
    {
        // Light that has crossed a leaf, a petal or an ear is the deeper for
        // it. The whole sky shines through, and the sun most against the eye.
        half behind = saturate(-dot(eye, l));
        behind *= behind;
        half3 dyed = m.albedo * lerp(1, m.albedo / max(.02, dot(m.albedo, half3(.2126, .7152, .0722))), .55);
        color += dyed * m.through * (key * (saturate(.35 - .9 * nl) * (.75 + 1.9 * behind * behind)) + .75 * AmbientLight(-n, m.shelter));
    }

    // Only in the shade. The night keeps its blue, and evening is warm already.
    _Calm = lerp(.35, .8, max(max(_Hidden, _Roofed), 1 - m.shelter)) * (1 - saturate(shade)) * (1 - _LabWet.w) * (1 - .6 * _LabGlow.w) * (1 - .8 * _Room);
    half3 ambient = AmbientLight(n, m.shelter);
    color += m.albedo * ambient;
    // Karis' fit of the environment term.
    float4 r = m.rough * float4(-1, -.0275, -.572, .022) + float4(1, .0425, 1.04, -.04);
    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    float2 ab = float2(-1.04, 1.04) * a004 + r.zw;
    float3 back = reflect(-eye, n);
    // The dome is finest at the horizon, so even its small copies draw a line
    // there. A rough surface gathers half the sky at once, and then there is
    // no need to look the dome up.
    half3 seen = AmbientLight(back, 1);
    half gathered = smoothstep(.35, .70, m.rough);
    [branch] if (gathered < 1)
        seen = lerp(Dome(back, 2 + 6 * m.rough) * (saturate(1 + 2.2 * back.y) * Indoors()) + _LabDown.rgb * saturate(-2 * back.y), seen, gathered);
    // Between walls a floor mirrors them more than the sky.
    seen = lerp(seen, dot(seen, half3(.2126, .7152, .0722)) * half3(1.0, 1.01, .92), _Calm * _Hidden);
    // Loose foliage has no edge for the sky to glance off.
    ab.y *= saturate(m.shine * 40);
    color += seen * ((m.shine * ab.x + ab.y) * m.shelter * lerp(1, .35, m.rough));
    return color;
}

// The key light's shadow. ShadowPlace gives the map's coordinates and which
// cascade they fall in, ShadowTap one filtered comparison.
#ifndef LABYRINTH_STUDIO
float3 ShadowPlace(float3 p, out half cascade)
{
    cascade = _MAIN_LIGHT_SHADOWS_CASCADE ? ComputeCascadeIndex(p) : 0;
    return mul(_MainLightWorldToShadow[cascade], float4(p, 1)).xyz;
}
half ShadowTap(float2 at, float z)
{
    return SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(at, z));
}
#endif

// Tents over the map, after Ignacio Castano's "Shadow Mapping Summary".
half ShadowEdge(float3 at, half cascade)
{
    float2 texel = _MainLightShadowmapSize.xy, st = at.xy * _MainLightShadowmapSize.zw - .5;
    float2 base = floor(st) + .5, f = frac(st);
    [branch] if (cascade >= 1)
    {
        // Farther out a texel is wide already: 3 x 3 from four comparisons.
        float2 w0 = 3 - 2 * f, w1 = 1 + 2 * f;
        float2 a = (base + (2 - f) / w0 - 1) * texel, b = (base + f / w1 + 1) * texel;
        return (w0.x * w0.y * ShadowTap(a, at.z) + w1.x * w0.y * ShadowTap(float2(b.x, a.y), at.z) +
                w0.x * w1.y * ShadowTap(float2(a.x, b.y), at.z) + w1.x * w1.y * ShadowTap(b, at.z)) / 16;
    }
    // Underfoot 5 x 5. The middle and the corners nearly always agree, and
    // then the four between them can only say the same.
    float2 w0 = 4 - 3 * f, w2 = 1 + 3 * f;
    float2 near = (base + (3 - 2 * f) / w0 - 2) * texel, mid = (base + (3 + f) / 7) * texel, far = (base + f / w2 + 2) * texel;
    half middle = ShadowTap(mid, at.z);
    half4 corner = half4(ShadowTap(near, at.z), ShadowTap(float2(far.x, near.y), at.z),
                         ShadowTap(float2(near.x, far.y), at.z), ShadowTap(far, at.z));
    half all = dot(corner, 1) + middle;
    [branch] if (all == 0 || all == 5) return middle;
    float sum = 49 * middle + dot(corner, float4(w0.x * w0.y, w2.x * w0.y, w0.x * w2.y, w2.x * w2.y));
    sum += 7 * (w0.y * ShadowTap(float2(mid.x, near.y), at.z) + w0.x * ShadowTap(float2(near.x, mid.y), at.z) +
                w2.x * ShadowTap(float2(far.x, mid.y), at.z) + w2.y * ShadowTap(float2(mid.x, far.y), at.z));
    return sum / 144;
}

// "past" is how far beyond the edge of the light a surface still shows it:
// 0 for solid things, 1 for leaves and cloth. Beyond that nothing is looked up.
half KeyShade(float3 p, float3 n, half past, float4 court)
{
    _Roofed = RoofOver(p, n, court);
    [branch] if (_LabLand.x + _LabLand.y > 0) _Dry = Dry(_Roofed, p.xz);
    half facing = dot(n, _LabSun.xyz);
    [branch] if (facing <= -past || !MainLightShadowsAvailable()) return facing <= -past ? 0 : 1;
    half fade = GetMainLightShadowFade(p);
    [branch] if (fade >= 1) return 1;
    // Look from a little off the surface, more where the light grazes it.
    p += n * (.012 + .05 * (1 - saturate(facing))) + _LabSun.xyz * .02;
    half cascade;
    float3 at = ShadowPlace(p, cascade);
    [branch] if (at.z <= 0 || at.z >= 1) return 1;
    return lerp(1 - _MainLightShadowParams.x * (1 - ShadowEdge(at, cascade)), 1, fade);
}
half KeyShade(float3 p, float3 n, half past) { return KeyShade(p, n, past, CourtAt(p, n)); }
half KeyShade(float3 p, float3 n) { return KeyShade(p, n, 1.1); }

// A program costs the player's Mac what it carries, run or not. So all that is lit
// has one with the lamps and one without, and LitPrograms.cs says which is drawn.
// The offline studio draws the whole one, or this other to compare them.
#if defined(LABYRINTH_STUDIO) && !defined(LABYRINTH_STUDIO_SHORT)
#define _LAB_LAMPS 1
#endif
#if defined(_LAB_LAMPS)
// Every lamp whose light reaches the picture, from LampSheet. All that is drawn
// reads the same list, so two pieces side by side can't disagree about a lamp.
// Two entries each: where it burns and 1 over its reach squared, then its light.
// The first one's also says how many there are.
#ifndef LABYRINTH_STUDIO
float4 _LabLamps[64];
#endif

// Lamps are set for the eye at night. In full day it does not see them.
half LampsSeen() { return _LabWet.z * .18 * smoothstep(.30, .42, _LabWet.z); }

// How much of a lamp arrives, and from where. 0 beyond its reach.
float LampNear(uint k, float3 p, out float3 way)
{
    float4 at = _LabLamps[2 * k];
    way = at.xyz - p;
    float squared = dot(way, way), part = squared * at.w, near = 0;
    [branch] if (part < 1)
    {
        squared = max(1e-4, squared);
        way *= rsqrt(squared);
        part = 1 - part * part;
        near = part * part / squared;
    }
    return near;
}

// Lamps and fires. Few of them, near the eye.
half3 LampLight(float3 p, float4 clip, float3 n, half3 albedo)
{
    half3 sum = 0;
    half seen = LampsSeen();
    [branch] if (seen <= 0) return 0;
    // The ground and the walls it lights throw some of it back, most of it from
    // below. So what faces away from a lamp is dim, and not black.
    half back = .10 - .05 * n.y;
    uint count = (uint)_LabLamps[1].w;
    for (uint k = 0; k < count; k++)
    {
        float3 way;
        float near = LampNear(k, p, way);
        [branch] if (near > 0)
        {
            half wrap = saturate(.85 * dot(n, way) + .15);
            wrap += (1 - wrap) * back;
            // The closer the flame, the less each step adds, as the eye gives way
            // to it. A lamp in the hand leaves skin its colour and bone its shape,
            // and what lies two metres off is no darker for it.
            sum += _LabLamps[2 * k + 1].rgb * (1.2 * near / (1 + .5 * near) * wrap);
        }
    }
    return albedo * sum * seen;
}

// What a lamp leaves on an eye, a tongue or slime. It goes where the lamp goes.
half3 LampGlint(float3 p, float4 clip, float3 n, float3 eye)
{
    half3 sum = 0;
    half seen = LampsSeen();
    [branch] if (seen <= 0) return 0;
    uint count = (uint)_LabLamps[1].w;
    for (uint k = 0; k < count; k++)
    {
        float3 way;
        float near = LampNear(k, p, way);
        [branch] if (near > 0) sum += _LabLamps[2 * k + 1].rgb * (2.4 * near / (1 + near) * pow(saturate(dot(n, normalize(way + eye))), 60));
    }
    return sum * seen;
}
#else
half3 LampLight(float3 p, float4 clip, float3 n, half3 albedo) { return 0; }
half3 LampGlint(float3 p, float4 clip, float3 n, float3 eye) { return 0; }
#endif
#endif
