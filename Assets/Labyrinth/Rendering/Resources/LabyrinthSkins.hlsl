#ifndef LABYRINTH_SKINS_INCLUDED
#define LABYRINTH_SKINS_INCLUDED
// Scanned surfaces. Slices and their sizes come from the material library.
#define SKIN_SAND 0
#define SKIN_RIPPLES 1
#define SKIN_SHINGLE 2
#define SKIN_STONES 3
#define SKIN_LEAVES 4
#define SKIN_CLIFF 5
#define SKIN_OAK 6
#define SKIN_TURF 7
#define SKIN_GRAVEL 8
#define SKIN_MUD 9
#define SKIN_MOSS 10
#define SKIN_SOIL 11
#define SKIN_PATH 12
#define SKIN_HAY 13
#define SKIN_STRATA 14
#define SKIN_MOSSROCK 15
#define SKIN_GRANITE 16
#define SKIN_MASONRY 17
#define SKIN_COBBLES 18
#define SKIN_PLASTER 19
#define SKIN_PLANKS 20
#define SKIN_PAINT 21
#define SKIN_THATCH 22
#define SKIN_SHAKES 23
#define SKIN_PINE 24
#define SKIN_BEECH 25
#define SKIN_CLOTH 26
#define SKIN_IRON 27

TEXTURE2D_ARRAY(_LabSkin);      // colour, height
SAMPLER(sampler_LabSkin);
TEXTURE2D_ARRAY(_LabGrain);     // slope along u and v, roughness, shelter
SAMPLER(sampler_LabGrain);
TEXTURE2D(_LabShelter);         // sky lost under walls, roofs and crowns
SAMPLER(sampler_LabShelter);
TEXTURE2D(_LabLattice);
SAMPLER(sampler_LabLattice);

struct Skin
{
    half3 albedo;
    half height;
    float2 slope;
    half rough, shelter;
};

// The rocks of the survey, freshly cut: MazeStone.Fresh.
half3 FreshStone(uint rock)
{
    if (rock < 4u)
    {
        if (rock < 2u) return rock == 0u ? half3(.32, .27, .19) : half3(.42, .30, .18);
        return rock == 2u ? half3(.47, .42, .32) : half3(.13, .14, .155);
    }
    if (rock < 6u) return rock == 4u ? half3(.30, .27, .255) : half3(.085, .088, .090);
    return rock == 6u ? half3(.36, .27, .17) : half3(.32, .27, .19);
}

// The same smooth interpolation as Patch, with the four corner samples
// held in SurfaceNoise.Table. One filtered read per band of weathering.
float SurfacePatch(float2 p)
{
    float2 c = floor(p), f = p - c;
    float2 uv = (c + .5 + f * f * (3 - 2 * f)) * (1.0 / 512.0);
    return SAMPLE_TEXTURE2D_LOD(_LabLattice, sampler_LabLattice, uv, 0).r;
}

// Smooth noise in metres, 0 to 1, without a texture.
float Patch(float2 p)
{
    float2 c = floor(p), f = p - c;
    f = f * f * (3 - 2 * f);
    float a = Hash12(c), b = Hash12(c + float2(1, 0)), d = Hash12(c + float2(0, 1)), e = Hash12(c + 1);
    return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
}

// A scan at its own size, crossed with itself larger and turned, so that
// no eye finds the repeat from a hill.
Skin TakeSkin(float2 at, float2 dx, float2 dy, float away, float slice)
{
    float3 rate = _LabSkinRate[(int)slice].xyz;
    slice = rate.z;
    float2 uv = at * rate.x;
    float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv, slice, dx * rate.x, dy * rate.x);
    float4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, uv, slice, dx * rate.x, dy * rate.x);
    const float wide = .213;
    float2 far = float2(.8 * at.x + .6 * at.y, .8 * at.y - .6 * at.x) * (rate.x * wide) + .37;
    // The wide one is only a tint, so one level for the whole footprint does.
    float level = .25 * log2(max(1e-12, dot(dx, dx)) * max(1e-12, dot(dy, dy))) + log2(1024 * wide * rate.x);
    float4 c = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabSkin, sampler_LabSkin, far, slice, max(0, level));
    float blend = .28 + .45 * smoothstep(6, 60, away);
    Skin o;
    o.albedo = lerp(a.rgb, c.rgb, blend);
    o.height = lerp(a.a, c.a, blend * .6);
    o.slope = (b.xy * 2 - 1) * (rate.y * (1 - .5 * smoothstep(10, 80, away)));
    o.rough = b.z;
    o.shelter = b.w;
    return o;
}

// Lay one surface over another. The lower parts fill first.
float LaySkin(inout Skin under, Skin over, float amount)
{
    float w = saturate((amount - .5) * 2.4 + (over.height - under.height) * .9 + .5) * saturate(amount * 6);
    w = lerp(w, 1, smoothstep(.9, 1, amount));
    under.albedo = lerp(under.albedo, over.albedo, w);
    under.height = lerp(under.height, over.height, w);
    under.slope = lerp(under.slope, over.slope, w);
    under.rough = lerp(under.rough, over.rough, w);
    under.shelter = lerp(under.shelter, over.shelter, w);
    return w;
}
#endif
