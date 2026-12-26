#ifndef LABYRINTH_LAND_INCLUDED
#define LABYRINTH_LAND_INCLUDED
// What grows where. The ground paints its turf and the blades take root by
// the same sums, so a meadow ends where its soil begins to show. Needs
// Patch() from LabyrinthSkins.hlsl.

struct Mottle { float wide, mid, fine, all; };   // each 0 to 1

Mottle MottleAt(float2 p)
{
    Mottle m;
    m.wide = Patch(p * .043);
    m.mid = Patch(p * .21 + 7.3);
    m.fine = Patch(p * .9 + 3.1);
    m.all = m.wide * .5 + m.mid * .33 + m.fine * .17;
    return m;
}

// Where the beach gives way to soil, by height above the sea. No sod lives
// where the waves still run, whatever the soil behind it, and none on sand
// below the highest tide.
float ShoreEdge(float sand, float above, Mottle m)
{
    float run = above + .5 * (m.mid - .5);
    float salt = max(smoothstep(.95, .50, run), saturate(sand * 10) * smoothstep(1.15, .70, run + .4 * (m.fine - .5)));
    return max(salt, sand * smoothstep(3.2, 1.5, above + 1.5 * (m.all - .5) + .8 * (m.fine - .5)));
}

// How far uphill the last high water turned back, in metres, and how much it
// left there: weed comes ashore in heaps. CoverScatter lays it by these too.
float TideMark(float2 p, float above, float grade)
{
    return (above - .70 - .07 * sin(p.x * .53 + 1.7 * sin(p.y * .37))) / max(.03, grade);
}
float HeapAt(float2 p)
{
    return .5 + .25 * (sin(p.x * 1.9 + 2.1 * sin(p.y * 1.3)) + sin(p.y * 2.3 + 1.3 * sin(p.x * 1.1)));
}

// One cover byte for two mutually exclusive surfaces. The first
// 207 cm are three half axles. Taller blades and a beaten path
// share a signed height. Near the cart wheels keep their distance
// separate, including when a filtered sample spans a junction.
float RoadLane(float route) { return route * (255.0 / 69.0); }
float FootWear(float route) { return saturate((route * 255.0 - 207.0) / 48.0); }
float Shoots(float rise) { return saturate((rise * 255.0 - 48.0) / 207.0); }
// A bilinear footprint can overlap the adjacent wheel. Only its
// part beyond the 79 cm pressure edge can expose the road shoulder.
float Boot(float rise, float lane)
{
    return saturate(1 - rise * (255.0 / 48.0)) * smoothstep(.79, .88, lane * .69);
}

// Road distance is in half axles, with a wheel centred on one.
// A contact repeated over soft earth polishes the bed between its lips.
float Wheel(float lane, float mid, float fine)
{
    float side = lane - 1 + .19 * (mid - .5) + .14 * (fine - .5);
    return smoothstep(.48, .075, max(side, -side));
}

// Where exposed rock breaks the root mat and the next patch dries out.
// Also evaluated at half-metre intervals by RegionalCover.
float TurfLoss(float rock, float moist)
{
    return rock * (.95 + .65 * rock) + .55 * smoothstep(0, .37, .53 - moist);
}

// Share of closed turf. wear, tilled, litter and edge from 0 to 1.
float TurfShare(float wear, float tilled, float litter, float edge, float slope, float loss, Mottle m)
{
    float turf = saturate(1.30 - loss - 1.05 * litter - 2.1 * wear - 1.4 * tilled - 1.35 * edge + .7 * (m.all - .5));
    return turf * smoothstep(.62, .40, slope + .2 * (m.mid - .5));
}

// Sod does not end at a line. It breaks up into tussocks as wide as a knot,
// with holes on the near side and loose clumps on the far side.
// Ground, blades and distant tufts share the same metre coordinates.
// Triangles avoid lining the roots up in rows. Each corner contributes
// a gradient that fades to zero at the opposite edge.
float KnotAt(float2 p)
{
    float2 q = p * 1.15 + 5.7;
    float2 cell = float2(q.x - .57735027 * q.y, 1.15470054 * q.y);
    float2 base = floor(cell), f = cell - base;
    float side = step(1, f.x + f.y);
    float3 x = f.x + .5 * f.y - float3(1, .5, 1.5 * side);
    float3 z = .8660254 * (f.y - float3(0, 1, side));
    float3 w = saturate(1 - (4.0 / 3.0) * (x * x + z * z));
    float3 h = 4 * float3(Hash12(base + float2(1, 0)), Hash12(base + float2(0, 1)), Hash12(base + side));
    // Fold one random turn per corner around a diamond.
    float3 across = abs(h - 2) - 1, along = 1 - abs(abs(h - 1) - 2);
    w *= w;
    return 2.48 * dot(w * w, x * across + z * along);
}
float Torn(float turf, float knots)
{
    // Fade out clumps before the blade and ground passes stop
    // sampling them on bare soil and in unbroken grass.
    float edge = saturate((turf - .1) / .87);
    float x = turf - .5 + knots * (3.4 * edge * (1 - edge));
    return smoothstep(-.46, .46, x);
}

// Sun-bleached on dry banks, deep green in the damp. 0 dry, 1 lush.
float Lushness(float moist, Mottle m)
{
    return saturate(moist * 1.33 - .113 + .62 * (m.wide - .5) + .29 * (m.mid - .5));
}

// Shared footprint of tufted patches, see RegionalCover.Rough.
float RoughGrass(Mottle m)
{
    return .1 + .9 * smoothstep(0, 1, (.35 * m.wide + .65 * m.mid - .33) * 3.65);
}

// Family seven alone means plain ground on an older chart. New
// ground vertices pack the living share above it in the same byte.
float HerbCover(float tag)
{
    return saturate((255 * tag - 8) / 247);
}

// The surveyed grazing station keeps .35 of the ground free of tall
// leaves, less where the hooves have already worn it away. See Landscape.
float StandingGrass(float herbs, float tilled, float wear, Mottle m)
{
    return smoothstep(.04, .48, herbs) * RoughGrass(m) * saturate(1 - 3 * (tilled + wear));
}

// Mean colour of a meadow seen from far enough to lose the blades.
half3 MeadowColor(float lush, Mottle m)
{
    half3 straw = half3(.233, .155, .068), olive = half3(.093, .102, .039), green = half3(.040, .079, .033);
    half3 c = lush < .5 ? lerp(straw, olive, lush * 2) : lerp(olive, green, lush * 2 - 1);
    return c * (.75 + .50 * m.mid);
}

// The square of land that CoverMap keeps round the eye.
#define COVER_METRES 96.0

// From the mean of a scan to the colour that surface has on this land.
half3 Dye(float slice, half3 meadow, float moist, Mottle m)
{
    if (slice == SKIN_TURF) return meadow / half3(.076, .093, .030);
    half damp = saturate(moist + .5 * (m.mid - .5));
    if (slice == SKIN_LEAVES) return lerp(half3(1.08, 1.15, 1.00), half3(.78, .80, .67), damp);
    if (slice == SKIN_SOIL) return lerp(half3(.84, .92, 1.02), half3(.44, .50, .56), damp);
    if (slice == SKIN_PATH) return half3(.84, .82, .77) * (.80 + .32 * m.mid);
    // Packed by the sea, but the same sand.
    if (slice == SKIN_RIPPLES) return half3(1.09, .96, .86);
    if (slice == SKIN_GRAVEL) return half3(.80, .84, .86) * (.80 + .36 * m.mid);
    return 1;
}
#endif
