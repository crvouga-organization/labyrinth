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

// Wear across a cart road. Weeds come up on the hump between the wheels
// where the road is little used, thin at first. lane in metres from its middle.
float HumpAt(float lane, Mottle m)
{
    return smoothstep(.46, .04, lane + .26 * (m.fine - .5)) * smoothstep(.36, .74, m.wide * .6 + m.mid * .4);
}
float WornAt(float wear, float lane, Mottle m) { return wear * (1 - .70 * HumpAt(lane, m)); }

// The hump is narrower than two readings of CoverMap. So the map holds the
// turf as if the hump were everywhere near the middle of the road, and
// whatever stands there takes the rest off again.
float Strip(float lane) { return 1.23 * saturate((1.3 - lane) / .6); }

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
float KnotAt(float2 p) { return Patch(p * 2.6 + 5.7) - .5; }
float Torn(float turf, float knots)
{
    float x = turf - .5 + knots * saturate(turf * 6 - .6) * saturate((1 - turf) * 5);
    return saturate(.5 + 2 * x);
}

// Sun-bleached on dry banks, deep green in the damp. 0 dry, 1 lush.
float Lushness(float moist, Mottle m)
{
    return saturate(moist * 1.15 + .10 + .85 * (m.wide - .5) + .30 * (m.mid - .5));
}

// Mean colour of a meadow seen from far enough to lose the blades.
half3 MeadowColor(float lush, Mottle m)
{
    half3 straw = half3(.158, .136, .058), olive = half3(.086, .101, .035), green = half3(.050, .079, .024);
    half3 c = lush < .5 ? lerp(straw, olive, lush * 2) : lerp(olive, green, lush * 2 - 1);
    return c * (.82 + .36 * m.mid);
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
