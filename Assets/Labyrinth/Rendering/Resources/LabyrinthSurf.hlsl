#ifndef LABYRINTH_SURF_INCLUDED
#define LABYRINTH_SURF_INCLUDED
// The picture's half of Contracts/Sea/Swell.cs. Keep the two in step: the
// authority floats boats on the same numbers.
TEXTURE2D(_LabCoast);           // seconds late, depth, share of the swell, metres to the shore
SAMPLER(sampler_LabCoast);
TEXTURE2D(_LabRipple);          // slope along x and z, lace, light through ripples
SAMPLER(sampler_LabRipple);
TEXTURE2D(_LabGround);          // metres of ground above the sea, from the fitted mesh
SAMPLER(sampler_LabGround);

#define SWELL_PERIOD 7.6
#define SWELL_SPEED 11.866

float2 SwellHeading() { return _LabSwell.xy; }
float SwellSize() { return _LabSwell.z; }

float4 CoastAt(float2 p)
{
    float2 uv = float2(dot(p, _LabField.xy), dot(p, _LabField.zw)) + _LabFieldTo.xy;
    float4 c = SAMPLE_TEXTURE2D_LOD(_LabCoast, sampler_LabCoast, uv, 0);
    // Beyond the chart the sea is deep and open.
    float2 off = max(0, abs(uv - .5) - .496);
    float past = saturate(400 * max(off.x, off.y));
    c = lerp(c, float4(0, 24, 1, 200), past);
    c.x += dot(p, SwellHeading()) / SWELL_SPEED;
    return c;
}

float GroundAt(float2 p)
{
    float2 uv = p * _LabBed.xy + _LabBed.zw;
    float h = SAMPLE_TEXTURE2D_LOD(_LabGround, sampler_LabGround, uv, 0).r;
    float2 off = max(0, abs(uv - .5) - .49);
    return lerp(h, -24, saturate(200 * max(off.x, off.y)));
}

float Along(float2 p, float wave)
{
    float u = p.x * .031 + wave * 17.3, v = p.y * .031 + wave * 5.7;
    float a = sin(u * 1.7 + 1.3 * sin(v * 1.1)), b = sin(v * 1.9 + 1.7 * sin(u * .9 + 2));
    return .5 + .25 * (a + b);
}

struct Breaker { float height, broken, part, tall, steep; };

Breaker SwellAt(float4 coast, float2 p, float seconds)
{
    Breaker o;
    float cycles = (seconds - coast.x) / SWELL_PERIOD, wave = floor(cycles), part = cycles - wave;
    float along = Along(p, wave);
    float set = .62 + .38 * sin(wave * 1.9) * sin(wave * .37 + 1);
    float tall = SwellSize() * coast.z * set * (.72 + .56 * along);
    float deep = max(coast.y, .02);
    tall *= min(1.9, pow(12 / max(.5, deep), .25));
    float most = .78 * deep;
    o.broken = smoothstep(0, 1, (tall / most - .82) / .5);
    float height = min(tall, most * 1.06);
    float steep = saturate(height / (deep * .7));
    float lean = pow(part, 1 - .42 * steep);
    float hump = sin(3.14159265 * lean);
    float power = 2 + 7 * steep;
    float crest = pow(max(0, hump), power), mean = .5 - .27 * steep;
    float level = height * (crest - mean);
    float rush = saturate(1.55 * part);
    float climb = tall * .52 * (4 * rush * (1 - rush)) - .02;
    o.height = lerp(level, climb, smoothstep(0, 1, (.55 - coast.y) / .55));
    o.part = part;
    o.tall = tall;
    o.steep = steep;
    return o;
}

// Shorter waves that ride on the swell. Only looked at: under 12 cm.
float3 WindSea(float2 p, float seconds, float open)
{
    float2 d = normalize(_LabWind.xy + 1e-3), e = float2(d.x * .82 - d.y * .57, d.x * .57 + d.y * .82), f = float2(d.x * .74 + d.y * .67, d.y * .74 - d.x * .67);
    float gain = open * saturate(_LabWind.z / 11);
    float a = dot(p, d) * .62 - 2.47 * seconds, b = dot(p, e) * 1.03 - 3.18 * seconds, c = dot(p, f) * 1.71 - 4.1 * seconds;
    float h = .085 * sin(a) + .055 * sin(b + .7 * sin(a * .5)) + .030 * sin(c);
    float2 slope = d * (.0527 * cos(a)) + e * (.0567 * cos(b)) + f * (.0513 * cos(c));
    return float3(slope, h) * gain;
}

// Two trains of ripples, small enough that only light notices them.
float2 Ripples(float2 p, float seconds, float2 dx, float2 dy, out float2 more)
{
    float2 d = normalize(_LabWind.xy + 1e-3);
    float2 u = p * .137 - d * (.052 * seconds), v = float2(.8 * p.x + .6 * p.y, .8 * p.y - .6 * p.x) * .391 - d.yx * (.071 * seconds);
    float4 a = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, u, dx * .137, dy * .137);
    float4 b = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, v, dx * .391, dy * .391);
    more = float2(a.z, b.z);
    float2 s = b.xy - .5;
    return (a.xy - .5) * 1.1 + float2(.8 * s.x - .6 * s.y, .6 * s.x + .8 * s.y);
}

// Sunlight gathered by the surface onto the bed below.
half Caustic(float2 p, float seconds, float2 dx, float2 dy)
{
    float2 u = p * .31 + float2(.021, .034) * seconds, v = float2(.6 * p.x - .8 * p.y, .8 * p.x + .6 * p.y) * .37 - float2(.027, .019) * seconds;
    half a = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, u, dx * .31, dy * .31).a;
    half b = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, v, dx * .37, dy * .37).a;
    return min(a, b);
}

// How much light is left after a path through water, by colour.
half3 WaterClear(float metres, float murk)
{
    return exp(-metres * lerp(float3(.42, .085, .062), float3(.95, .52, .62), murk));
}
#endif
