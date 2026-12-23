#ifndef LABYRINTH_SURF_INCLUDED
#define LABYRINTH_SURF_INCLUDED
// The picture's half of Contracts/Sea/Swell.cs. The authority floats boats on
// the same numbers: between the two marks the text of both files is the same,
// and `lab check water` compares it.
TEXTURE2D(_LabCoast);           // seconds late, depth, share of the swell, metres to the shore
SAMPLER(sampler_LabCoast);
TEXTURE2D(_LabRipple);          // foam: web, bubbles, clouds. Light gathered by ripples
SAMPLER(sampler_LabRipple);
#define RIPPLE_SIDE 512
TEXTURE3D(_LabWaves);           // a wind sea over time: slope along and across the wind
SAMPLER(sampler_LabWaves);
TEXTURE3D(_LabHeaves);          // the same: height, and crests that fold
SAMPLER(sampler_LabHeaves);
TEXTURE2D(_LabGround);          // metres of ground above the sea, from the fitted mesh
SAMPLER(sampler_LabGround);

#define SWELL_PERIOD 7.6
#define SWELL_SHEET .13
#define SWELL_SPEED 11.866

// <twin>
// The crest of one wave as it passes a place. Lengths in metres, part in
// cycles from the crest, negative while it is still on its way.
struct Wave { float part, order, tall, high, sharp, lean, pitch, broken, wash; };

// Crests are neither straight nor evenly spaced. In cycles, and slow.
float SwellWander(float x, float z, float t)
{
    return .095f * sin(x * .047f + z * .031f + t * .053f + 1.7f * sin(z * .023f - t * .031f)) +
           .050f * sin(z * .103f - x * .087f - t * .083f + 1.3f * sin(x * .041f + .9f));
}

Wave SwellWave(float x, float z, float t, float arrival, float depth, float open, float size)
{
    Wave w;
    float cycles = (t - arrival) / 7.6f + SwellWander(x, z, t);
    float n = floor(cycles);
    w.order = n;
    w.part = cycles - n - .5f;
    // Waves come in sets, and none is as tall all the way along.
    float set = .66f + .34f * sin(n * 1.27f) * sin(n * .37f + 1);
    float u = x * .058f + n * 2.39f, v = z * .058f + n * 1.71f;
    float along = .5f + .27f * sin(u * 1.7f + 1.3f * sin(v * 1.1f)) + .23f * sin(v * 1.9f + 1.7f * sin(u * .9f + 2));
    float d = max(depth, .05f);
    w.tall = size * open * set * (.46f + .92f * along) * min(1.75f, pow(12 / max(d, .6f), .25f));
    // It breaks where it is about as tall as the water is deep, and
    // goes on as a lower roller.
    float ratio = w.tall / (.78f * d);
    w.high = min(w.tall, .78f * d * lerp(1, .64f, smoothstep(1, 2.4f, ratio)));
    w.lean = smoothstep(.45f, 1, ratio);
    w.pitch = smoothstep(.78f, .98f, ratio) * (1 - smoothstep(1.12f, 1.75f, ratio));
    w.broken = smoothstep(.93f, 1.3f, ratio);
    // Over a shoal crests draw together and troughs lie flat, as in a
    // solitary wave of the same height.
    float run = 7.6f * sqrt(9.81f * clamp(d, .3f, 14.7f));
    w.sharp = clamp(.2f * run * sqrt(w.high / (d * d * d)), 1.5f, 8.5f);
    w.wash = 1 - smoothstep(0, .45f, depth);
    return w;
}

// 1 at the crest and 0 half a cycle away on either side.
float SwellCrest(float part, float sharp, float lean)
{
    float a = sharp * (part < 0 ? 1 + 1.7f * lean : 1 - .40f * lean);
    float s = a * sin(3.14159265f * part), q = 1 + s * s, m = 1 + a * a;
    q = 1 / (q * q);
    m = 1 / (m * m);
    return (q - m) / (1 - m);
}

// What is left of it climbs the sand quickly and slides back slowly.
float SwellRush(float part)
{
    float s = saturate((part + .17f) / .67f), x = pow(s, .56f);
    return 4 * x * (1 - x) * smoothstep(0, .12f, s);
}

// Metres above still water. Land is the height of the bed there. What runs
// up the sand is a sheet about so thick at most. It follows the slope and
// thins out to its edge, as in Shen and Meyer 1963.
float SwellLevel(Wave w, float part, float depth, float open, float size, float land, float thick)
{
    float level = w.high * SwellCrest(part, w.sharp, w.lean) - min(.20f * size * open, .12f * max(depth, 0));
    float sheet = .46f * w.tall * SwellRush(part) - .05f - land;
    float climb = land + sheet / (1 + max(0, sheet) / (thick + 1.2f * max(0, -land)));
    return lerp(level, climb, w.wash);
}

// Where a brook freezes: the share of the way from its middle to the
// bank that stays open. Still water closes over, quick water keeps a
// dark lead between two shelves of ice.
float BrookOpen(float speed)
{
    return .64f * smoothstep(.40f, 1.5f, speed);
}
// </twin>

// <hulls>
// Half the width of a deck so far ahead of its middle, for the launch
// at 0 and the home ship at 1. Harbor.cs has the true lines, and this
// is nowhere narrower.
float HullBeam(float along, float ship)
{
    float s = along / 4.5f, t = along / 10.5f, fore = max(t, 0), aft = max(-t, 0);
    float slim = 2.04f * (1 - .215f * s * s * s * s - .055f * s);
    float wide = max(3.31f * (1 - .72f * fore * fore * fore * fore - .31f * aft * aft * aft), 1.34f);
    return lerp(slim, wide, ship);
}

// Metres from a place to the side of a hull, 0 inside of it.
float HullOff(float across, float along, float ship)
{
    float ends = lerp(4.5f, 10.5f, ship), past = max(0, abs(along) - ends);
    float beside = max(0, abs(across) - HullBeam(clamp(along, -ends, ends), ship));
    return sqrt(past * past + beside * beside);
}

// The level of the sea so far off a deck, both in metres over still
// water: a hand under the deck at most, and less and less held down
// further out.
float HullKept(float level, float deck, float off)
{
    float over = level - (deck - .10f + .10f * off + .03f * off * off);
    return level - .5f * (over + sqrt(over * over + .004f));
}
// </hulls>
#define HULL_DECK .74
#define HULL_SPARE 1.5

// Metres over still water where the sea would stand at this level, drawn with
// cells of this size. It stays out of the home ship and the launch.
float SeaKept(float2 p, float level, float cell)
{
    float2 a = p - _LabLaunch.xy, b = p - _LabShip.xy;
    float spare = HULL_SPARE * cell, reach = 20 + spare;
    [branch] if (_LabShip.w > 0 && min(dot(a, a), dot(b, b)) < reach * reach)
    {
        float deck = HULL_DECK + _LabLaunch.z + _LabLaunch.w * a.y - _LabShip.z * a.x;
        level = HullKept(level, deck, max(0, HullOff(a.x, a.y, 0) - spare));
        level = HullKept(level, HULL_DECK, max(0, HullOff(b.x, b.y, 1) - spare));
    }
    return level;
}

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

Wave WaveAt(float4 coast, float2 p, float seconds)
{
    return SwellWave(p.x, p.y, seconds, coast.x, coast.y, coast.z, SwellSize());
}

// Sand is never quite even. The thin edge of a wave runs ahead in the
// hollows, in fingers, and stays in them last. Metres, a few hundredths.
float SandRelief(float2 p)
{
    float2 q = p + .35 * sin(p.yx * 1.3 + float2(0, 2));
    float broad = sin(q.x * 2.1 + sin(q.y * 1.7)) * sin(q.y * 2.4 + 1.1 * sin(q.x * 1.1));
    float small = sin(q.x * 5.7 + 1.3 * sin(q.y * 4.1)) * sin(q.y * 6.3 + 1.2 * sin(q.x * 3.7));
    float fine = sin(q.x * 14.3 + 1.5 * sin(q.y * 9.7)) * sin(q.y * 12.9 + 1.4 * sin(q.x * 11.3));
    return .026 * broad + .014 * small + .005 * fine;
}

// Height of the last run up the sand here, and the share of its water that
// the sand still holds. For the ground.
float2 Washed(float4 coast, float2 p, float land, float seconds)
{
    Wave w = WaveAt(coast, p, seconds);
    float now = SwellLevel(w, w.part, coast.y, coast.z, SwellSize(), land, SWELL_SHEET);
    float most = .46 * w.tall - .05, since = saturate((w.part - .03) / .47);
    float held = w.part < .03 ? lerp(most * .6, now, smoothstep(-.17, .03, w.part)) : most * (1 - .4 * since);
    return float2(now, max(now, held * w.wash));
}

// The wind sea at one size of tile, already turned to the wind. Longer tiles
// roll slower. xy slope, z height in tiles / 100, w folding crests.
float2 WindHeave(float2 p, float tile, float seconds, float lod)
{
    float beat = seconds / (4 * sqrt(.6405 * tile));
    return SAMPLE_TEXTURE3D_LOD(_LabHeaves, sampler_LabHeaves, float3(p / tile, beat), lod).xy;
}
float2 WindTile(float2 p, float tile, float seconds, float lod)
{
    float beat = seconds / (4 * sqrt(.6405 * tile));
    return SAMPLE_TEXTURE3D_LOD(_LabWaves, sampler_LabWaves, float3(p / tile, beat), lod).xy;
}

// Drops that reach the ground. In the cold they come down as snow.
float Drops() { return _LabWet.x * (1 - _LabLand.x); }

// Rings where drops fall. Slope only.
float2 RainRings(float2 p, float seconds)
{
    float2 sum = 0;
    // Heavier rain strikes more of the cells, not harder.
    float often = .25 + .75 * Drops();
    for (int k = 0; k < 2; k++)
    {
        float2 q = p * (3.1 + 1.3 * k) + k * 7.7, c = floor(q);
        float a = Hash12(c + k * 31), beat = seconds * 1.6 + a * 9, n = floor(beat), age = beat - n;
        float2 at = c + .25 + .5 * float2(Hash12(c + n * .37), Hash12(c.yx + n * .73 + 5)), d = q - at;
        float r = length(d), front = age * .62;
        float wave = sin((r - front) * 34) * exp(-140 * (r - front) * (r - front)) * (1 - age);
        sum += d / max(.02, r) * wave * step(frac(a * 57.3 + n * .618), often);
    }
    return sum * smoothstep(0, .12, Drops());
}

float2 Downwind() { return normalize(_LabWind.xy + 1e-3); }

#define TILE_A 47.0
#define TILE_B 10.3
#define TILE_C 2.45
#define TILE_D .59
#define RISE .0393
float4 WindSlopes()
{
    float u = _LabWind.z;
    return float4(.018 + .0072 * u, .030 + .0078 * u, .045 + .0075 * u, .028 + .0105 * u);
}

// The longest wind waves at a place, and the metres they lift the surface.
float4 SeaWind(float2 p, float seconds, float lod)
{
    float2 d = Downwind();
    p = float2(dot(p, d), d.x * p.y - d.y * p.x);
    return float4(WindTile(p, TILE_A, seconds, lod), WindHeave(p, TILE_A, seconds, lod));
}
float SeaChop(float4 wind, float4 coast)
{
    return wind.z * (6.667 * RISE * TILE_A) * WindSlopes().x * coast.z * saturate(coast.y * .45);
}

// Sunlight gathered by the surface onto the bed below.
half Caustic(float2 p, float seconds, float2 dx, float2 dy)
{
    float2 u = p * .31 + float2(.021, .034) * seconds, v = float2(.6 * p.x - .8 * p.y, .8 * p.x + .6 * p.y) * .37 - float2(.027, .019) * seconds;
    half a = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, u, dx * .31, dy * .31).a;
    half b = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, v, dx * .37, dy * .37).a;
    return min(a, b);
}

// The same for a surface that is dear enough already: one level of detail for
// both layers, for a pixel so many metres wide. One layer alone draws a net.
half CausticFast(float2 p, float seconds, float print)
{
    float lod = log2(max(1e-4, print * (.2 * RIPPLE_SIDE)));
    float2 u = p * .31 + float2(.021, .034) * seconds, v = float2(.6 * p.x - .8 * p.y, .8 * p.x + .6 * p.y) * .37 - float2(.027, .019) * seconds;
    return min(SAMPLE_TEXTURE2D_LOD(_LabRipple, sampler_LabRipple, u, lod).a, SAMPLE_TEXTURE2D_LOD(_LabRipple, sampler_LabRipple, v, lod).a);
}

// The key light on open water: one comparison. Waves break up its edge.
half WaterShade(float3 p)
{
    [branch] if (!MainLightShadowsAvailable()) return 1;
    half fade = GetMainLightShadowFade(p);
    [branch] if (fade >= 1) return 1;
    half cascade;
    float3 at = ShadowPlace(p + _LabSun.xyz * .05, cascade);
    [branch] if (at.z <= 0 || at.z >= 1) return 1;
    return lerp(1 - _MainLightShadowParams.x * (1 - ShadowTap(at.xy, at.z)), 1, fade);
}

// How much light is left after a path through water, by colour.
half3 WaterClear(float metres, float murk)
{
    return exp(-metres * lerp(float3(.42, .085, .062), float3(.95, .52, .62), murk));
}

// Metres of water that somebody looks through. The look bends down at the
// surface, so even a low one goes through half as much again and no more.
float WaterLook(float depth, float up) { return depth / sqrt(1 - .5625 * saturate(1 - up * up)); }

// Foam that thins into a web and then into threads. Amount 0 to 1, thick
// from the texture.
float Froth(float amount, float thick, float soft)
{
    return smoothstep(1 - amount - soft, 1 - amount + soft, thick) * saturate(amount * 12);
}
#endif
