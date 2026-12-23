#ifndef LABYRINTH_BUILT_INCLUDED
#define LABYRINTH_BUILT_INCLUDED
// Everything people have built, clad in the scans. A maker's colour arrives
// with each corner as a dye. Weather, dirt, moss and wear follow from where
// the surface is, how it faces and how far it stands above the ground.
#include "LabyrinthSkins.hlsl"
#include "LabyrinthSurf.hlsl"

// _LabClad: the mean linear colour of each scan, then how much of the dye's
// hue it takes. _LabRock: the rocks of the survey, freshly cut. FrameFacts.cs
// fills both. As constants in here they cost the player's Mac dearly: Unity
// hands the browser a table that every single dot fills again before reading it.

// How much rain a scan drinks, how readily moss takes, and how far dirt shows.
half3 CladNature(uint skin)
{
    if (skin == SKIN_IRON) return half3(.12, .04, .5);
    if (skin == SKIN_CLOTH) return half3(.8, .03, .5);
    if (skin == SKIN_PAINT) return half3(.35, .12, .7);
    if (skin == SKIN_PLANKS) return half3(.8, .22, .7);
    if (skin == SKIN_PLASTER) return half3(.6, .30, 1);
    if (skin == SKIN_SHAKES) return half3(.8, .38, .3);
    if (skin == SKIN_THATCH) return half3(.7, .30, .3);
    if (skin == SKIN_SOIL) return half3(.8, .45, .2);
    return half3(.75, 1, .7);
}

// What each court of the maze was for: see _LabWorks in LabyrinthFrame.hlsl.
#define WORKS_RUINS 3u
#define WORKS_HALLS 5u
#define WORKS_LIBRARY 7u
#define WORKS_CRYPT 8u
#define WORKS_HEART 10u

// Who laid a stone and how: the height of two courses, the length of a block
// and how much it varies, how loosely it was set, how wide the joints are,
// how smooth it was dressed and its colour.
struct Mason
{
    uint area;
    float above;        // metres over the floor of its own court
    float4 set;
    half joint, dressed;
    half3 stone;
};

// What the court at a place was for, whoever built it.
uint CourtOf(float3 p)
{
    float4 w = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (floor(p.xz / 12 + .5) + 32.5) / 64, 0);
    return w.a < .4 ? 0u : (uint)(w.r * 255 + .5) & 15u;
}

// w is what CourtAt says.
Mason MasonOf(float3 p, float4 w)
{
    Mason o;
    o.area = w.a < .4 ? 0u : (uint)(w.r * 255 + .5) & 15u;
    o.above = p.y + 16 - floor(w.g * 255 + .5) - w.b * (255.0 / 256.0);
    o.set = float4(.92, .62, .52, .44);
    o.joint = .5; o.dressed = 0; o.stone = 0;
    uint rock = (uint)(w.a * 255 + .5) & 7u;
    // Sawn blocks of one size for a king's gallery, out of the softest rock
    // that lies under the works.
    if (o.area == WORKS_HALLS) { o.set = float4(.90, 1.02, 0, .04); o.joint = .20; o.dressed = .70; o.stone = _LabRock[rock].rgb; }
    // Nobody knows who moved these. They were split out of the ground they
    // stand on, so slate came in thinner beds than granite did, and the sea
    // wind has laid one dark crust over all of it.
    else if (o.area == WORKS_HEART)
    {
        o.set = float4(rock == 3u ? 1.76 : rock == 1u || rock == 6u ? 2.10 : 2.44, 1.75, 1.1, .46);
        o.joint = .75; o.dressed = 0; o.stone = lerp(_LabRock[rock].rgb, half3(.072, .090, .072), .58);
    }
    // Dug out of its own ground, sawn small enough for one man to carry, and
    // limewashed for the dead.
    else if (o.area == WORKS_CRYPT) { o.set = float4(.50, .46, .22, .30); o.joint = .32; o.dressed = .45; o.stone = lerp(_LabRock[rock].rgb, half3(.42, .39, .32), .62); }
    // Houses. One man laid these with what he could lift, and all of one row
    // came out of the same hole.
    else if (o.area == WORKS_RUINS) { o.set = float4(.64, .40, .42, .40); o.joint = .62; o.dressed = .25; o.stone = lerp(_LabRock[rock].rgb, half3(.37, .32, .24), .40); }
    else o.area = 0u;
    return o;
}

struct Clad
{
    float3 at, side, rise;      // where, and the frame of the face, in its own space
    float3 dx, dy;              // one pixel along the face, in the world. Every size comes from this
    float3 ax, ay;              // the same in its own space, a tenth out at arm's length. Good for directions
    float2 panel;               // across and up a separate piece, 0 to 1
    float above;                // metres over the ground
    float away;
    uint skin, kind, cut;       // the scan, the piece and its saw or quarry cut
    uint bond;                  // 0 one stone, 1 a wall of them, 2 a row, 3 a pile
    bool carved;                // cut into a wall, in a colour of its own
    float3 world, normal;
    float4 court;               // what CourtAt says of it
    half3 dye;
};

struct Clothed
{
    half3 albedo;
    half rough, shelter, soak, metal;
    float3 normal;
};

// Moss gathers where water stays. It sits in the low parts first.
half Mossy(float wide, float fine, half height, half want)
{
    return smoothstep(.40, .72, want * (.45 + .9 * wide) + .30 * (fine - .5) + .22 * (.5 - height)) * saturate(want * 4);
}

// A wall too big for one stone was laid in courses. Nobody measured them:
// two courses share .92 m between them as the quarry gave, and each stone
// is as long as it came. Courses are level in the ground's own metres, so
// they carry on round a corner and over the joins between panels.
struct Bond
{
    float edge;         // metres to the nearest joint
    float2 away;        // the way out over that joint
    float key;          // 0 to 1, the same all over one stone
};

Bond Course(float2 p, uint laid, float4 set)
{
    float deep = set.x;
    Bond o;
    float row = 0, bed = 1, up = 0;
    o.key = 0;
    if (laid != 2u)
    {
        float pair = floor(p.y / deep), at = p.y / deep - pair, split = .5 + .455 * set.w * (Hash12(float2(pair, 3.7)) - .5);
        bool over = at > split;
        float below = (at - (over ? split : 0)) * deep, above = ((over ? 1 : split) - at) * deep;
        row = 2 * pair + (over ? 1 : 0);
        bed = min(below, above); up = below < above ? -1 : 1;
    }
    float stone = 0, post = 1, along = 0;
    if (laid == 3u) o.key = Hash12(float2(.5, row + 31.7));
    else
    {
        float laying = Hash12(float2(row, 11.3)), wide = set.y + set.z * laying, run = p.x / wide + (set.w < .1 ? .5 * row : 9.1 * frac(laying * 57.31));
        stone = floor(run);
        // No two joints stand the same way apart.
        float left = Hash12(float2(stone, row)), right = Hash12(float2(stone + 1, row));
        float a = stone + set.w * (left - .5), b = stone + 1 + set.w * (right - .5);
        if (run < a) { b = a; stone -= 1; left = Hash12(float2(stone, row)); a = stone + set.w * (left - .5); }
        else if (run >= b) { a = b; left = right; stone += 1; b = stone + 1 + set.w * (Hash12(float2(stone + 1, row)) - .5); }
        o.key = frac(left * 41.7);
        post = min(run - a, b - run) * wide; along = run - a < b - run ? -1 : 1;
    }
    o.edge = min(bed, post);
    o.away = bed < post ? float2(0, up) : float2(along, 0);
    return o;
}

// What the damp has left of the painting in the long halls. The mortar went
// on from the floor to the string course, level whatever the hill does, and
// the painter worked from a red dado up to a border of waves. Above zero
// there is plaster at this place, and `paint` is the pigment on it.
half Line(float off, float wide, float pixel) { return saturate((wide - abs(off)) / pixel + .5); }

// One coil of a running wave, 1 on the line.
half Coil(float2 q, float turns, float pixel)
{
    float r = length(q), s = frac(r * turns - atan2(q.y, q.x) / 6.2831853);
    return saturate((.21 - abs(s - .5)) / max(1e-3, turns * pixel) + .5);
}

float Fresco(inout Clad c, Mason by, float2 at, float wide, float mid, float fine, out half4 paint)
{
    float h = by.above;
    // Water finds the same few ways down behind the mortar. Shoulders, carts
    // and rising damp have had the lowest two metres.
    float leak = smoothstep(.56, .80, Patch(float2(at.x * .83 + 5.1 + .10 * mid, .5 + .05 * h))) * smoothstep(5.6, 4.6, h);
    float coat = .60 * wide + .40 * mid + .10 * (fine - .5) - .465 - .32 * smoothstep(5.1, 7.2, h) - .45 * smoothstep(1.1, .2, c.above) - .06 * smoothstep(2.4, .7, h + .8 * (mid - .5)) - .17 * leak;
    paint = 0;
    if (coat <= 0) return coat;
    const half3 red = half3(.205, .064, .040), blue = half3(.060, .118, .128), soot = half3(.040, .034, .030), gold = half3(.34, .20, .065);
    c.skin = SKIN_PLASTER; c.kind = 0u; c.bond = 0u; c.cut = 0u;
    c.dye = half3(.43, .37, .27);
    float pixel = max(1e-3, max(length(c.dx), length(c.dy)));
    if (h < 1.52)
    {
        paint = half4(red, 1);
        half panel = Line(abs(frac(at.x / 1.53) - .5) * 1.53 - .62, .014, pixel) * step(.32, h) * step(h, 1.28) + Line(abs(h - .80) - .48, .014, pixel) * step(abs(frac(at.x / 1.53) - .5), .405);
        paint.rgb = lerp(paint.rgb, gold, saturate(panel) * .8);
    }
    else if (h < 4.26)
    {
        // A net of lozenges with a flower in each.
        float2 net = float2(at.x + h, at.x - h) / .94, knot = abs(frac(net) - .5), cell = frac(net + .5) - .5;
        half cord = max(Line(.5 * 0 + knot.x * .665, .011, pixel), Line(knot.y * .665, .011, pixel));
        float r = length(cell) * .665;
        half bloom = saturate((.078 - r) / pixel + .5), eye = saturate((.026 - r) / pixel + .5);
        bool odd = frac(dot(floor(net + .5), float2(.5, .5))) > .25;
        paint = half4(red, cord * .9);
        paint = lerp(paint, half4(odd ? blue : red, 1), bloom);
        paint = lerp(paint, half4(gold, 1), eye);
    }
    else if (h < 5.12)
    {
        float2 q = float2((frac(at.x / .86) - .5) * .86, h - 4.69);
        half wave = Coil(q, 6.2, pixel) * saturate((.37 - length(q)) / pixel + .5);
        paint = half4(blue, 1 - .92 * wave);
    }
    half rule = max(max(Line(h - 1.55, .034, pixel), Line(h - 1.68, .013, pixel)), max(Line(h - 4.22, .03, pixel), Line(h - 5.14, .034, pixel)));
    paint = lerp(paint, half4(soot, 1), rule);
    // Most of it has come away as powder, and the sun has eaten what it
    // reaches: high up, and on the walls that look south.
    half bleached = smoothstep(.6, 4.6, h) * saturate(.34 - .46 * c.normal.z) + .30 * leak;
    paint.rgb = lerp(paint.rgb, half3(.33, .28, .21), .50 * bleached);
    paint.a *= (.12 + .76 * smoothstep(.37, .53, .62 * Patch(float2(at.x + .4 * at.y, at.y - .4 * at.x) * .83 + 17.3) + .24 * mid + .14 * fine)) * (1 - .45 * bleached);
    return coat;
}

// The oldest walls carry one border, cut before anybody wrote: coils that
// turn against each other, hand to hand. Each was cut by eye, no two alike.
// Some have weathered to a shadow and some have dropped off with the face of
// their block. Slope along the wall, how deep, and how far it has broken out.
float4 Coils(float2 at, float h, float wall, float mid, float fine, float pixel, out half shade)
{
    const float wide = 1.30;
    float n = floor(at.x / wide), hand = frac(n * .5) > .25 ? -1 : 1;
    float a = Hash12(float2(n, wall)), b = Hash12(float2(n + 17.3, wall * 1.7 + 3.1));
    float4 luck = frac(float4(a, b, a, b) * float4(37.7, 53.3, 131.1, 91.7));
    float2 q = float2((frac(at.x / wide) - .5) * wide - .09 * (luck.x - .5), h - 3.64 - .12 * (luck.y - .5));
    float r = length(q), size = .46 + .14 * b, pitch = .142 + .045 * luck.x;
    float2 way = q / max(r, 1e-3);
    float s = r / pitch - hand * atan2(q.y, q.x) / 6.2831853 + a;
    // It wears from the edge inwards, and by patches.
    float stay = smoothstep(.06, .44, luck.w + .5 * (mid - .5)) * lerp(1, .55, smoothstep(.5, 1, r / size) * luck.y);
    float within = smoothstep(size + .04, size - .02, r) * saturate(1.4 - 5 * pixel / pitch) * stay, turn = 6.2831853 * s;
    // Between two coils the ground was cut away.
    float ground = smoothstep(size, size + .06, r) * step(abs(h - 3.64), .60) * saturate(1.4 - 3 * pixel / pitch) * (.3 + .7 * stay);
    // The face came off in one shell, deepest at its upper edge.
    float2 o = q - .5 * size * (float2(luck.y, a) * 2 - 1);
    float gone = (luck.z < .24 ? .30 + .30 * luck.x : -1) - length(o * float2(.85, 1.1)) + .30 * (mid - .5) + .15 * (fine - .5);
    float out0 = smoothstep(-.006 - pixel, .006 + pixel, gone);
    shade = out0 * smoothstep(.10, .0, gone) * saturate(.45 + 1.8 * o.y);
    float2 rim = o / max(length(o), 1e-3) * (smoothstep(.05, 0, abs(gone)) * .8);
    return float4(way * (sin(turn) * .62 * within * (1 - out0)) - rim, (within * (.5 - .5 * cos(turn)) + .8 * ground) * (1 - out0), out0);
}

Clothed Dress(Clad c, half3 turn)
{
    Clothed o;
    // Whatever is laid in courses stands still, and is laid in the ground's own metres.
    float3 at0 = c.bond == 1u ? c.world : c.at;
    float2 uv = float2(dot(at0, c.side), dot(at0, c.rise));
    float2 ux = float2(dot(c.ax, c.side), dot(c.ax, c.rise)), uy = float2(dot(c.ay, c.side), dot(c.ay, c.rise));
    float2 uv2 = 0, ux2 = 0, uy2 = 0;
    float3 side2 = 0, rise2 = 0;
    half round2 = 0, laidon = 1;
    bool laid = c.bond != 0u;
    // What a fire warms brings how much in place of a panel: Warm in
    // FittingsRound.cs. Plaster laid over a stone still has that stone's panel.
    half warm = c.kind < 2u ? .35 * c.panel.x + .65 * c.panel.y : 0;
    // Whatever was turned, modelled or rubbed smooth is round, so its stains
    // are read from where they are and not from the side they face. A figure
    // or a bowl that was then left out in the garden is dark. What was kept
    // under a roof has stayed pale.
    // Marble was rubbed too, and shows the grain of the rock it came out of.
    bool marble = c.skin == SKIN_PLASTER && c.kind == 1u, shaped = marble || c.skin == SKIN_PLASTER && c.kind == 0u;
    bool rubbed = marble || shaped && dot(c.dye, half3(.2126, .7152, .0722)) < .30;
    half grown = 0;
    float3 from = rubbed ? c.world : c.at;
    float2 at = float2(.8 * from.x + .6 * from.z, from.y + .35 * (from.z - from.x)), spot = shaped ? at : uv;
    float wide = Patch(c.world.xz * .31 + c.world.y * .23), mid = Patch(spot * (rubbed ? 2.9 : 1.7) + 3.1), fine = .5;
    [branch] if (c.away < 30) fine = lerp(Patch(spot * (rubbed ? 13 : 9.1) + 7.7), .5, rubbed ? smoothstep(12, 24, c.away) : smoothstep(18, 30, c.away));
    [branch] if (rubbed)
    {
        // The green in its dye says how much moss would like to grow here. It
        // comes in cushions, so a little of it is a few of them and no tint.
        half tone = dot(c.dye, half3(.2126, .7152, .0722)), most = saturate((c.dye.g - c.dye.r) * 28);
        half crumb = .5;
        [branch] if (most > 0 && c.away < 9) crumb = lerp(Patch(at * 41 + 1.3), .5, smoothstep(4, 9, c.away));
        grown = smoothstep(-.26, .26, most * 1.05 - (1.5 * (.34 * mid + .34 * fine + .32 * crumb) - .25)) * saturate(most * 5);
        c.dye = lerp(c.dye, tone * half3(1.05, 1, .88), saturate(most * 3)) * half3(1.05, 1, .90) * (.74 + .52 * mid);
    }
    [branch] if (shaped)
    {
        // The scan is laid on from the two sides that see this spot best and
        // fades from one to the other. Told by its corners, a whole row of
        // faces would turn over at once and leave a ruled line.
        float3 own = TransformWorldToObjectDir(c.normal, false), size = own * own;
        uint least3 = size.x < size.y ? (size.x < size.z ? 0u : 2u) : (size.y < size.z ? 1u : 2u);
        uint one = least3 == 0u ? 1u : 0u, two = least3 == 2u ? 1u : 2u;
        // size[one] would do, but Unity turns a computed pick into a table.
        float wide = least3 == 0u ? size.y : size.x, thin = least3 == 2u ? size.y : size.z;
        if (thin > wide) { uint t = one; one = two; two = t; float w = wide; wide = thin; thin = w; }
        c.rise = one == 1u ? float3(0, 0, 1) : float3(0, 1, 0); rise2 = two == 1u ? float3(0, 0, 1) : float3(0, 1, 0);
        c.side = one == 0u ? float3(0, 0, own.x < 0 ? 1 : -1) : one == 1u ? float3(own.y < 0 ? 1 : -1, 0, 0) : float3(own.z < 0 ? -1 : 1, 0, 0);
        side2 = two == 0u ? float3(0, 0, own.x < 0 ? 1 : -1) : two == 1u ? float3(own.y < 0 ? 1 : -1, 0, 0) : float3(own.z < 0 ? -1 : 1, 0, 0);
        round2 = .5 - .5 * saturate((wide - thin) / (.45 * (wide + thin)));
        uv = float2(dot(c.at, c.side), dot(c.at, c.rise)); uv2 = float2(dot(c.at, side2), dot(c.at, rise2)) + .37;
        ux = float2(dot(c.ax, c.side), dot(c.ax, c.rise)); uy = float2(dot(c.ay, c.side), dot(c.ay, c.rise));
        ux2 = float2(dot(c.ax, side2), dot(c.ax, rise2)); uy2 = float2(dot(c.ay, side2), dot(c.ay, rise2));
        // In a fold the face itself may turn away from both, and there the
        // veins would be drawn out into a comb.
        [branch] if (marble)
        {
            float3 lies = cross(c.ax, c.ay); lies *= lies;
            float first = one == 0u ? lies.x : one == 1u ? lies.y : lies.z, other = two == 0u ? lies.x : two == 1u ? lies.y : lies.z;
            laidon = smoothstep(.10, .40, lerp(first, other, round2) / max(1e-20, lies.x + lies.y + lies.z));
        }
    }
    Mason by = (Mason)0;
    by.set = float4(.92, .62, .52, .44); by.joint = .5;
    float coat = -1;
    half4 paint = 0;
    [branch] if (c.skin != SKIN_PLASTER && c.skin < SKIN_PLANKS)
    {
        by = MasonOf(c.world, c.court);
        [branch] if (by.area != 0u && !c.carved && (laid || c.kind >= 12u))
        {
            const half3 see = half3(.2126, .7152, .0722);
            half own = dot(c.dye, see), theirs = dot(by.stone, see);
            c.dye = by.stone * lerp(1, clamp(own / .19, .5, 1.5), .5);
            // A sawn wall has gone dull. Whatever was rubbed smooth before it has not.
            if (c.bond == 1u && by.area == WORKS_HALLS) c.dye *= .72;
            if (c.bond == 1u && by.area == WORKS_HALLS) coat = Fresco(c, by, uv, wide, mid, fine, paint);
        }
        else if (c.carved && by.area != 0u) by.dressed = .62;
        else by.area = 0u;
    }
    laid = c.bond != 0u;
    bool lime = c.skin == SKIN_PLASTER, iron = c.skin == SKIN_IRON, cloth = c.skin == SKIN_CLOTH;
    // Limewash goes over a whole wall. It has no joints of its own.
    bool piece = laid || c.kind >= 5u && !lime, board = c.kind == 6u || c.kind == 7u, block = laid || c.kind >= 12u, tile = c.kind == 5u;
    bool painted = c.skin == SKIN_PAINT, planks = c.skin == SKIN_PLANKS, wood = painted || planks;
    bool stone = !wood && !lime && !iron && !cloth;
    float2 flip = 1, uv0 = uv;
    float grow = 1;
    Bond bond = (Bond)0;
    [branch] if (laid)
    {
        // Joints wander by a finger's width.
        bond = Course(uv + (float2(.05, -.04) * (mid - .5) + float2(-.016, .022) * (fine - .5)) * saturate(by.set.w * 2.3), c.bond, by.set);
        c.cut = (uint)(bond.key * 31.99);
    }
    if (piece && c.kind != 11u || tile)
    {
        // Every piece was cut from somewhere else.
        uv += float(c.cut) * float2(.317, .719) + .13;
        if (block && (c.cut & 1u) != 0u) flip.x = -1;
        if (block) grow = .82 + .06 * float(c.cut & 7u);
    }
    if (painted) { uv = uv.yx; ux = ux.yx; uy = uy.yx; grow = 1.25; }
    float seam = 1, sawn = float(c.cut) * .619;
    if (planks && board)
    {
        // One plank of the scan to a board, clear of its joints. A face too wide
        // for one was made of several, side by side. Each is cut from its own
        // place, some of them the other way round, and none is ever folded.
        const float lo = .295, wide = .225;
        grow = 1.7;
        float scale = _LabSkinRate[SKIN_PLANKS].x * grow, one = wide / scale;
        float2 px = ddx(c.panel), py = ddy(c.panel);
        float gain = 1 / max(1e-9, abs(px.x * py.y - py.x * px.y));
        float2 spans = float2(length(c.dx * py.y - c.dy * px.y), length(c.dy * px.x - c.dx * py.x)) * gain;
        // The grain runs the long way.
        bool tall = spans.x < spans.y;
        float broad = max(.005, round(min(spans.x, spans.y) * 200) * .005), count = max(1, ceil(broad / one - .3));
        float at = saturate(tall ? c.panel.x : c.panel.y) * count, nth = min(floor(at), count - 1), t = at - nth;
        float luck = Hash12(float2(nth * 1.7 + .5, float(c.cut) + 3.7)), share = min(1, broad / (count * one));
        if (count > 1) { seam = min(t, 1 - t) * broad / count; sawn += luck; }
        float2 along = tall ? float2(px.x, py.x) : float2(px.y, py.y);
        flip.x = dot(float2(ux.x, uy.x), along) < 0 ? -1 : 1;
        if (luck > .5) { t = 1 - t; flip.x = -flip.x; }
        uv.x = (lo + wide * (t * share + frac(luck * 7.31) * (1 - share))) / scale;
        uv.y += 3.1 * luck;
    }
    else if (block) uv.x *= flip.x;
    // The painted plaster of the halls has come over its wall by now.
    uint scan = marble ? SKIN_STRATA : c.skin;
    if (marble) grow = 1.9;
    float3 rate = _LabSkinRate[(int)scan].xyz;
    float2 st = uv * (rate.x * grow);
    float2 sx = ux * (rate.x * grow), sy = uy * (rate.x * grow);
    // The same bare patch of limewash must not come round every other metre.
    // Part of the wall shows the scan turned on its side, and only the seams
    // between the two need both.
    half aslant = 0;
    float2 over = 0, ox = 0, oy = 0;
    [branch] if (shaped) { aslant = round2; over = uv2 * (rate.x * grow); ox = ux2 * (rate.x * grow); oy = uy2 * (rate.x * grow); }
    else if (lime)
    {
        aslant = smoothstep(.40, .60, .8 * Patch(uv * .73 + 5.3) + .2 * mid);
        over = float2(-st.y, st.x) * .87 + float2(.37, .71); ox = float2(-sx.y, sx.x) * .87; oy = float2(-sy.y, sy.x) * .87;
    }
    bool aside = aslant >= 1;
    if (aside) { st = over; sx = ox; sy = oy; }
    half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, st, rate.z, sx, sy);
    half4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, st, rate.z, sx, sy);
    if (aside) b = half4(b.y, 1 - b.x, b.zw);
    [branch] if (aslant > 0 && aslant < 1)
    {
        half4 a2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, over, rate.z, ox, oy);
        half4 b2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, over, rate.z, ox, oy);
        a = lerp(a, a2, aslant);
        if (shaped)
        {
            // Both reliefs as slopes in space, and back into one frame.
            float2 s1 = b.xy * 2 - 1, s2 = b2.xy * 2 - 1;
            float3 tilt = lerp(c.side * s1.x + c.rise * s1.y, side2 * s2.x + rise2 * s2.y, aslant);
            b = half4(float2(dot(tilt, c.side), dot(tilt, c.rise)) * .5 + .5, lerp(b.zw, b2.zw, aslant));
        }
        else b = lerp(b, half4(b2.y, 1 - b2.x, b2.zw), aslant);
    }
    float2 slope = (b.xy * 2 - 1) * rate.y * flip;
    half height = a.a;
    // Underfoot stone is met at a flat angle, and its veins and hollows are
    // squeezed into streaks. There it keeps to its own mean colour.
    [branch] if (stone && c.normal.y > .7)
    {
        half flatly = smoothstep(.40, .12, abs(dot(c.normal, normalize(_WorldSpaceCameraPos - c.world))));
        half3 usual = _LabClad[c.skin].rgb;
        half bright = dot(a.rgb, half3(.2126, .7152, .0722)) / dot(usual, half3(.2126, .7152, .0722));
        a.rgb = lerp(a.rgb * lerp(1, min(1, 1.1 / max(.01, bright)), flatly), usual, .60 * flatly);
    }
    // A dressed face keeps little of the quarry. Pottery, wax, bone and rubbed marble keep next to nothing.
    half fired = marble ? 1 - .30 * laidon : shaped ? rubbed ? .45 : .85 : 0;
    a.rgb = lerp(a.rgb, _LabClad[scan].rgb * (.86 + .28 * height), lime ? fired : by.dressed);
    slope *= 1 - (lime ? fired : .8 * by.dressed);

    // Metres to the nearest edge of the piece.
    float edge = 1, least = 0;
    if (laid)
    {
        edge = max(bond.edge, .35 * length(c.dx) - .01);
        least = by.joint;
        // A stone sits a little out of true and its arrises have gone.
        half near = smoothstep(60, 25, c.away);
        slope += .13 * (float2(bond.key, frac(bond.key * 7.31)) - .5) * near * (1 - .6 * by.dressed);
        // Only close to a joint, and on the biggest blocks a hand farther in.
        [branch] if (edge < (by.area == WORKS_HEART ? .20 : .050))
        {
            slope += bond.away * (.55 * smoothstep(.050, .006, edge)) * near * (1 - .6 * by.dressed);
            // The biggest blocks have a margin cut round them and a rough middle.
            if (by.area == WORKS_HEART && !c.carved) slope += bond.away * (.75 * smoothstep(.09, .13, edge) * smoothstep(.20, .15, edge) * near);
            // The joints of the wall run through whatever was carved from it.
            if (c.carved) slope += bond.away * (.70 * smoothstep(.030, .004, edge) * near);
        }
    }
    else if (piece)
    {
        float2 px = ddx(c.panel), py = ddy(c.panel);
        float turned = px.x * py.y - py.x * px.y;
        float gain = 1 / max(1e-9, abs(turned));
        float2 spans = float2(length(c.dx * py.y - c.dy * px.y), length(c.dy * px.x - c.dx * py.x)) * gain;
        float2 rim = min(c.panel, 1 - c.panel) * spans;
        edge = min(seam, min(rim.x, rim.y));
        // Too small to see: spread the joint over the pixel.
        edge = max(edge, .35 * length(c.dx) - .01);
        // Small dressed stones are set closer than quarry blocks.
        float2 reach = 1 / max(1e-4, float2(length(float2(px.x, py.x)), length(float2(px.y, py.y))));
        least = min(reach.x, reach.y) * length(c.dx);
    }

    float upright = saturate(1.25 - 1.6 * abs(c.normal.y));
    half3 nature = CladNature(c.skin);
    // What grows on marble starts from the moss in its dye and nowhere else.
    if (rubbed) nature.y = marble ? .3 + .7 * grown : 1;

    // Bronze, copper and brass keep a colour that iron has not.
    half bronze = 0, soot = 0;
    // The dye, no brighter than earth and mineral colours were.
    half4 mean = _LabClad[scan];
    if (by.area != 0u && !lime) mean.a = .85;
    if (marble) mean.a = 1;
    const half3 weigh = half3(.2126, .7152, .0722);
    half grey = max(.004, dot(c.dye, weigh)), own = dot(mean.rgb, weigh);
    half3 dye = lerp(grey.xxx, c.dye, lime ? .52 + .4 * fired : wood ? .55 : .62);
    // Nearly black is no dye. It is a hole, and a scan must not fill it.
    half value = lerp(1, grey / own, lerp(1, cloth || lime ? .92 : painted ? .85 : .74, smoothstep(.011, .022, grey)));
    half3 albedo = a.rgb * clamp(value * lerp(half3(1, 1, 1), dye * own / (grey * mean.rgb), mean.a), .06, 5);
    // A mason's green is something that grew there.
    half green = saturate((c.dye.g - max(c.dye.r, c.dye.b)) * 9) * (stone ? 1 : 0) + 1.3 * grown;
    half rough = b.z;
    half shelter = b.w;
    // A light grey iron is ground steel: an edge, a needle, a mirror. The scan
    // is all rust, scale and pits, which the whetstone took off. Such a dye
    // is six to ten times as light, so the clamp above let the red and the
    // spots through five times as strong, and an axe looked like pink granite.
    half honed = 0;
    float drip = 0;
    if (marble) shelter = lerp(1, shelter, .5);
    [branch] if (iron)
    {
        bronze = smoothstep(.45, .70, 1 - min(c.dye.r, c.dye.b) / max(1e-3, max(c.dye.r, c.dye.b)));
        honed = smoothstep(.26, .34, grey) * (1 - bronze);
        albedo = lerp(albedo, lerp(grey.xxx, c.dye, .4) * half3(.285, .30, .315), honed);
        rough = lerp(rough, .44 + .08 * mid, honed);
        shelter = lerp(shelter, 1, honed);
        slope *= 1 - .88 * honed;
        // Soot and charcoal are drawn as iron, so that nothing grows on them, but
        // they are no mirror. The dark water of a well is one, and is colder.
        soot = c.dye.r > c.dye.b ? smoothstep(.034, .022, grey) : 0;
        rough = lerp(rough, .95, soot);
        // Ash lies on the bed of a fire in patches. Without it the bed is a hole wherever no sun comes.
        if (c.kind == 1u) albedo = lerp(albedo, half3(.190, .176, .158) * (.5 + height), soot * (.20 + .60 * smoothstep(.42, .66, .35 * mid + .65 * fine)));
    }
    [branch] if (by.area == WORKS_HALLS)
    {
        if (lime) albedo = lerp(albedo, paint.rgb * (.55 + .9 * height), paint.a * (.45 + .55 * smoothstep(.25, .62, height)));
        // The broken edge of the mortar catches the light over its own shadow.
        albedo *= coat > 0 ? 1 + .34 * mid * smoothstep(.022, .004, coat) : 1 - .42 * smoothstep(-.034, 0, coat);
    }
    else if (by.area == WORKS_HEART && c.bond == 1u)
    {
        float pixel = max(length(c.dx), length(c.dy));
        [branch] if (!c.carved && abs(by.above - 3.64) < .72)
        {
            float3 axis = round(cross(c.rise, c.side));
            half shade;
            float4 cut = Coils(uv0, by.above, floor(dot(c.world, axis) / 6 + .5) + 7 * axis.x, mid, fine, pixel, shade);
            slope = slope * (1 + .8 * cut.w) + cut.xy;
            shelter *= (1 - .55 * cut.z) * (1 - .60 * shade);
            // The dark crust went with it, and the rock behind is still pale.
            albedo *= (1 - .30 * cut.z) * lerp(half3(1, 1, 1), half3(1.42, 1.36, 1.25) * (.62 + .76 * height), cut.w * .8) * (1 - .45 * shade);
        }
        // Bronze has bled down the stone from the two bands.
        // Each run went as far as its water did, and thin ones went beside it.
        float2 fall = float2(2.86, 4.42) - by.above;
        float down = fall.x > 0 ? fall.x : fall.y > 0 ? fall.y : 9;
        float reach = Patch(float2(uv0.x * 1.9 + 3.7 * floor(down + by.above), .5)), thread = Patch(float2(uv0.x * 13 + .6 * mid, by.above * .7));
        drip = saturate(1 - down / (.12 + 2.9 * reach * reach)) * (.25 + .75 * smoothstep(.30, .70, thread)) + .5 * smoothstep(.16, 0, down);
        albedo = lerp(albedo, half3(.090, .185, .145) * (.50 + 1.0 * height), .66 * saturate(drip));
    }
    else if (by.area == WORKS_CRYPT)
    {
        // Every lamp that burned here has left its smoke on the stone above
        // it. Salt has come out of the chalk where the smoke never reached.
        half tongue = Patch(float2(uv0.x * 1.3, by.above * .28 + 7.1));
        half smoke = c.normal.y > .7 ? .35 * wide : smoothstep(.8, 3.5, by.above + 1.6 * (tongue - .5) + .5 * (mid - .5));
        albedo *= lerp(half3(1, 1, 1), half3(.17, .155, .14), smoke * (.72 + .28 * tongue));
        albedo = lerp(albedo, half3(.47, .45, .40) * (.6 + .7 * height), .55 * (1 - smoke) * smoothstep(.55, .78, .6 * mid + .4 * fine));
        rough = lerp(rough, .95, smoke);
    }
    [branch] if (cloth && c.kind == 1u && c.away < 16)
    {
        // Three strands laid up right handed. Tar and dirt sit between them.
        float lay = (uv.x + uv.y) * 31, span = 31 * (length(ux) + length(uy));
        half strand = 1 - abs(frac(lay) * 2 - 1), seen = saturate(1.4 - 1.7 * span) * smoothstep(16, 10, c.away);
        albedo *= lerp(1, .42 + .82 * smoothstep(.02, .62, strand), seen);
        slope += (frac(lay) * 2 - 1) * .55 * seen;
        shelter *= lerp(1, .55 + .45 * strand, seen);
    }
    [branch] if (cloth && c.kind == 2u && c.away < 40)
    {
        // One panel holds several books. Each has its own width, height,
        // leather and rounded back, and some of them had gilt bands.
        float run = uv.x * 19 + .25 * sin(uv.x * 37), n = floor(run), t = run - n;
        half seen = saturate(1.6 - 26 * (length(ux) + length(uy))) * smoothstep(40, 28, c.away);
        half key = Hash12(float2(n, floor(uv.y * 2.3) + 7.7)), other = frac(key * 13.7);
        albedo *= lerp(half3(1, 1, 1), (.42 + 1.0 * key) * lerp(half3(1.16, .94, .78), half3(.84, 1.02, 1.04), other), seen);
        half gilt = smoothstep(.030, .012, abs(abs(c.panel.y - .5) - .29)) * step(.45, other);
        albedo = lerp(albedo, half3(.34, .22, .08), gilt * seen * .8);
        slope.x += (t * 2 - 1) * .85 * seen;
        half back = smoothstep(0, .20, min(t, 1 - t)) * smoothstep(.02, -.02, c.panel.y - 1 + .26 * frac(key * 5.3));
        shelter *= lerp(1, .30 + .70 * back, seen);
        albedo *= lerp(1, .16 + .84 * back, seen);
        rough = lerp(rough, .55, seen);
    }
    [branch] if (painted)
    {
        // Where the scan has lost its paint the board shows through.
        half bare = saturate(1 - (a.b - a.r) * 26 + 1.1 * smoothstep(.02, .002, edge) + .8 * (mid - .62));
        albedo = lerp(albedo, dot(a.rgb, half3(.4, .4, .2)) * half3(1.16, .96, .74), saturate(bare) * .85);
        rough = lerp(.62 * rough + .10, rough, bare);
    }
    [branch] if (tile)
    {
        // Fired clay, no two alike, freckled with lichen.
        albedo *= .72 + .56 * frac(float(c.cut) * .377 + .21);
        half lichen = smoothstep(.62, .80, .55 * fine + .45 * mid) * .55;
        albedo = lerp(albedo, half3(.30, .29, .20), lichen);
        rough = max(rough, .7);
    }
    if (board && planks) albedo *= .84 + .32 * frac(sawn);
    if (block)
    {
        // Each block came from its own bed of the quarry.
        half bed = frac(float(c.cut) * .431 + .3);
        albedo *= lerp(half3(.80, .82, .86), half3(1.16, 1.10, 1.0), bed);
    }

    // Inside a house the sky comes through the door and the windows.
    float2 open = (c.world.xz + c.normal.xz * .9) * _LabShelterMap.xy + _LabShelterMap.zw;
    half cover = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, open, 0).r;
    half inside = smoothstep(.62, .72, cover) * smoothstep(3.1, 2.5, c.above) * (stone ? saturate(1.3 - 1.6 * c.normal.y) : 1);
    // The map knows the walls of the maze as it knows a house, but nobody ever roofed them over.
    // One question inside the other: `&&` would look the court up for everybody.
    [branch] if (inside > 0) { if (CourtOf(c.world) != 0u) inside = 0; }
    // From the daylight outside a room is dim, the more the farther in, and
    // the eye opens on the way in. Beams on the outside have the open in front.
    half dim = 0;
    [branch] if (inside > 0)
    {
        float2 toward = _WorldSpaceCameraPos.xz - c.world.xz;
        float2 front = c.world.xz + toward * (2.4 / max(2.4, length(toward)));
        half deep = smoothstep(.62, .73, SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, front * _LabShelterMap.xy + _LabShelterMap.zw, 0).r);
        half within = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, _WorldSpaceCameraPos.xz * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
        dim = inside * deep * smoothstep(.70, .40, within);
    }
    shelter *= lerp(1, .46, inside) * (1 - .75 * dim);
    // It has met boards and limewash on the way and lost its blue.
    albedo *= lerp(half3(1, 1, 1), half3(1.24, 1.03, .80), inside) * (1 - .3 * dim);
    _Swept = max(inside, warm);
    _Hidden = smoothstep(.10, .60, cover);
    _Room = inside;

    half outside = 1 - inside;
    [branch] if (cloth && c.kind == 0u)
    {
        // Whatever hangs outside gives its dye to the sun. The rain leaves
        // it grey in patches, a hand's breadth or a whole width across.
        half worn = dot(albedo, weigh);
        albedo = lerp(albedo, worn * half3(1.08, 1, .84), .40 * outside);
        albedo *= lerp(half3(1, 1, 1), lerp(half3(.44, .40, .33), half3(.84, .80, .73), smoothstep(.32, .70, .55 * wide + .45 * mid)), outside);
    }
    // Bronze and copper turn green in the open, where no hand polishes them.
    [branch] if (iron)
    {
        albedo = lerp(albedo, half3(.085, .150, .115) * (.7 + .8 * height), bronze * outside * .60 * smoothstep(.42, .72, mid + .3 * (fine - .5)));
    }
    // Splashed earth and rising damp at the foot of a wall.
    half foot = 0;
    [branch] if (upright > 0 && c.above < 1.25 && c.above >= -1.5)
    {
        foot = upright * smoothstep(.85, .02, c.above + .55 * (mid - .5) + .25 * (fine - .5));
        albedo *= lerp(half3(1, 1, 1), half3(.56, .47, .36), foot * nature.z * (.35 + .5 * outside));
    }
    shelter *= lerp(1, .52 + .48 * saturate(c.above * 2.1 + .1), upright);
    [branch] if ((lime || stone) && upright * outside > .02 && c.away < 90)
    {
        // Rain has run down from sills and ledges in the same places for years.
        half run = smoothstep(.56, .92, Patch(shaped ? float2((from.x - from.z) * 4.1, from.y * .3 + wide) : float2(uv.x * 5.3, uv.y * .22 + wide))) * upright * outside;
        // It washes the dirt off smooth stone and leaves a pale streak.
        albedo *= 1 + run * smoothstep(90, 60, c.away) * (rubbed ? half3(.40, .39, .35) : -half3(.26, .29, .33));
    }
    // No joint is wider than .034 * 1.4 m, and no corner is worn farther in.
    [branch] if (piece && edge < .048)
    {
        // An open joint is a dark line with earth in it, broken where the
        // arris has gone.
        half joint = smoothstep(-.002, board ? .006 : tile ? .012 : clamp(least * .045, .006, .034) * (.6 + .8 * mid), edge);
        // Most of its length has silted up level with the face.
        joint = lerp(1, joint, block ? .30 + .70 * smoothstep(.30, .75, mid) : 1);
        shelter *= block ? .80 + .20 * joint : .62 + .38 * joint;
        if (block) albedo *= lerp(half3(.68, .63, .55), half3(1, 1, 1), joint);
        if (c.carved) albedo *= .42 + .58 * smoothstep(.003, .024 + .020 * mid, edge);
        // Hands, boots and weather take the corners off first.
        half worn = smoothstep(.020, .003, edge + .022 * (mid - .5)) * joint * (iron ? 1 : .55);
        if (!painted && !tile) albedo = lerp(albedo, albedo * 1.45 + .012, worn);
        rough *= 1 - .25 * worn;
    }
    [branch] if (wood)
    {
        // Sun turns what faces it to silver.
        half pale = saturate(c.normal.y * 1.5 - .2) * outside * (.35 + .3 * mid);
        // Among high shelves there is little sun, and readers' shoes have
        // rubbed their wax into the floor.
        [branch] if (planks && c.normal.y > .7)
        {
            if (CourtOf(c.world) == WORKS_LIBRARY) { pale *= .15; albedo *= half3(1.08, .995, .90); rough *= .82; }
        }
        half tone = dot(albedo, half3(.3, .5, .2));
        albedo = lerp(albedo, tone * half3(1.22, 1.17, 1.08), pale);
    }
    // Moss wants a wet foot, a level top, a tree overhead or the side the
    // sun never sees. Two of those together and it covers the stone.
    half damp = saturate(foot * .30 + .44 * smoothstep(.25, .8, c.normal.y) + .05 + .45 * (cover * outside) +
                         .16 * saturate(c.normal.z) + .5 * green) * outside;
    half want = nature.y * damp, moss = 0;
    // Mossy gives none below .40, and that is most of the time.
    bool flags = by.area != 0u && c.normal.y > .5;
    [branch] if (want * (.45 + .9 * wide) + (flags ? 0 : .30 * (fine - .5) + .22 * (.5 - height)) > .40)
    {
        // Between flags it has the joints first and then the hollows of the stone.
        // Nobody but the dead has swept the halls, yet boots keep most of it off.
        if (flags)
        {
            half much = Mossy(wide, .5, .5, want) * (by.area == WORKS_HALLS ? .55 : by.area == WORKS_CRYPT ? .5 : .9) * (.7 + .6 * mid);
            half low0 = .16 + .30 * much + .34 * much * smoothstep(.10, .0, edge);
            moss = smoothstep(low0 + .05, low0 - .05, height) * smoothstep(.04, .25, much);
        }
        else moss = Mossy(wide, fine, height, want) * saturate(c.above * 3 + 2);
        // Old moss browns where it dries out between rains.
        half3 cushion = lerp(half3(.052, .064, .018), half3(.088, .078, .034), saturate(1.5 * mid - .35));
        // On a figure it is thin and half dry.
        if (rubbed) cushion = lerp(cushion, half3(.066, .064, .036), .45) * .72;
        albedo = lerp(albedo, cushion * (.55 + 1.0 * height + .5 * fine), moss * .86);
        rough = lerp(rough, .92, moss);
    }

    float3 bump = c.side * slope.x + c.rise * slope.y;
    if (painted) bump = c.side * slope.y + c.rise * slope.x;
    bump = TransformObjectToWorldDir(bump, false) * (1 - .4 * smoothstep(12, 70, c.away));
    float3 n = normalize(c.normal + bump - c.normal * dot(bump, c.normal));

    // Rain on whatever faces the sky or the wind. The tide keeps a dark band.
    half soak = 0;
    float tide = c.world.y - _LabHaze.w - .10 * _LabSwell.z;
    // On a dry day, out of reach of the sea, there is nothing to work out.
    [branch] if (_LabWet.y > 0 || tide < .70 || turn.x > 0 || by.area == WORKS_HEART)
    {
        half facing = saturate(.24 + .95 * c.normal.y - .05 * dot(c.normal.xz, _LabWind.xy));
        soak = max(max(_LabWet.y * facing * outside, smoothstep(.55, .04, tide + .3 * (mid - .5))), turn.x);
        // The king's court never dries out where its floor lies low.
        if (by.area == WORKS_HEART) soak = max(soak, smoothstep(.10, -.45, by.above + .5 * (wide - .5) + .2 * (mid - .5) + (c.normal.y > .7 ? 0 : -.35)));
        albedo *= lerp(1, .50 + .2 * grey, soak * nature.x);
        rough = lerp(rough, .14 + .30 * rough, soak * (cloth ? .25 : .85));
        half pool = soak * smoothstep(.55, .28, height + .5 * (wide - .5)) * smoothstep(.96, .995, c.normal.y);
        rough = lerp(rough, .05, pool);
        // Water fills the grain of a floor long before it stands on it.
        n = normalize(lerp(n, c.normal, max(.92 * pool, .6 * soak * smoothstep(.7, .9, c.normal.y))));
    }
    o.normal = n;
    o.albedo = albedo;
    o.rough = rough;
    o.shelter = shelter;
    o.soak = soak;
    o.metal = iron ? saturate(1 - .55 * smoothstep(.45, .7, mid) * outside * (1 - honed) - .40 * honed - moss - soot) : 0;
    return o;
}

// Old window glass. It bends what it reflects, and somebody may be home.
// From inside a room it is the day that comes through.
half3 Pane(float3 p, float3 n, float3 eye, float2 panel, uint cut, half shelter)
{
    // Crown glass lies a little hollow. Each light was set by hand, so
    // neighbours never mirror quite the same piece of sky.
    float2 bow = panel - .5;
    float2 set = frac(float(cut) * float2(.37, .61)) - .5;
    float3 across = float3(n.z, 0, -n.x);
    // On the pane itself, in metres. A map laid slantwise through the world
    // drags every fleck out into a streak.
    float2 on = float2(dot(p, across), p.y) + float(cut) * float2(1.7, .9);
    float ripple = sin(on.y * 5.1 + 1.1 * sin(on.x * 3.7));
    float3 bent = normalize(n + across * (.030 * bow.x + .05 * set.x + .009 * ripple) + float3(0, .030 * bow.y + .035 * set.y + .005 * ripple, 0));
    float edge = 1 - saturate(dot(bent, eye));
    // Both faces of the glass mirror.
    float fresnel = .08 + .92 * edge * edge * edge * edge * edge;
    float dusk = saturate(_LabWet.w * 1.3 + .35 * _LabWet.x);
    // Dust and salt on the outside: a thin even film, and more of it in the
    // corners and along the foot, where nobody wipes.
    float2 brink = min(panel, 1 - panel);
    half dust = .025 + .025 * Patch(on * 2.3) + .06 * smoothstep(.16, 0, min(brink.x + .04, panel.y)) * (.4 + .6 * Patch(on * 9));
    float2 open = (p.xz + n.xz * .7) * _LabShelterMap.xy + _LabShelterMap.zw;
    half within = smoothstep(.62, .72, SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, open, 0).r);
    [branch] if (within > .5)
    {
        float3 look = -eye + across * (.05 * set.x + .03 * bow.x);
        half3 day = lerp(_LabDown.rgb * .8, Dome(normalize(float3(look.x, max(.02, look.y), look.z)), 2.5), smoothstep(-.06, .05, look.y));
        half rim = smoothstep(0, .16, min(min(panel.x, 1 - panel.x), min(panel.y, 1 - panel.y)) + .05);
        return (day * (1 - 3 * dust) + _LabUp.rgb * dust * 2) * half3(.80, .88, .82) * (.55 + .45 * rim) * (1 - .5 * fresnel);
    }
    float3 ray = reflect(-eye, bent);
    // What stands across the street is darker than the sky over it.
    half3 world = lerp(_LabDown.rgb * .55, Dome(normalize(float3(ray.x, max(.01, ray.y), ray.z)), 2), smoothstep(-.10, .16, ray.y));
    // A dim room, a little lighter low down where the floor catches the day.
    half3 room = _LabUp.rgb * half3(.030, .026, .021) * (1.35 - panel.y);
    bool home = (cut * 5u + 3u + (cut >> 3u) * 3u) % 8u < 5u;
    float flicker = 1 + .06 * sin(_LabWind.w * 7.3 + cut * 2.0) + .04 * sin(_LabWind.w * 12.9 + cut);
    half hearth = smoothstep(1.25, .1, length((panel - float2(.5, .42)) * float2(.8, 1)));
    if (home) room += half3(1, .47, .13) * (dusk * flicker * (.32 + 1.5 * hearth));
    return lerp(room, world, fresnel) * (1 - dust) + dust * AmbientLight(n, shelter) * .5;
}

// Something lit from within, in its own colour. Steady, and never quite even.
half3 Kindled(half3 dye, float3 p, half facing)
{
    half heat = saturate(.42 + .4 * facing + .9 * (Patch(p.xz * 2.6 + p.y * 1.9 + _LabWind.w * .3) - .5));
    return lerp(dye, half3(1, 1, 1), .3 * heat * heat) * (1.8 + 7 * heat * heat);
}

// Charcoal in a fire: a skin of ash where the air reaches it, red in between,
// and all of it breathes. The light comes from here, see Lantern.In.
half3 Embers(half3 light, float3 p, half up, float glow)
{
    // Ash on top, fire in the cracks and from below. It breathes with the wind.
    half crack = Patch(p.xz * 24 + p.y * float2(21, 16)) - .5, grain = Patch(p.zx * 71 + p.y * float2(47, 59)) - .5, breath = Patch(p.xz * 2.7 + _LabWind.w * .3) - .5;
    half heat = saturate(.60 - .50 * up + 1.15 * crack + .60 * grain + .45 * breath), hot = heat * heat;
    return light * half3(1.1, .96, .82) * (lerp(.02, .20, saturate(up + .5 * grain)) * (1 - heat)) + lerp(half3(.62, .055, .008), half3(1, .36, .06), hot) * (hot * (.35 + 1.5 * hot) * glow);
}

// Clean water a hand deep, never still. It shows its bed from above, and from
// low down a sky that the walls around it leave a part of.
half3 Rill(half3 bed, float3 p, float3 n, float3 eye)
{
    float2 q = p.xz * 7, t = _LabWind.w * float2(.9, .7);
    float a = Patch(q + t) - .5, b = Patch(q.yx * 1.7 - t * 1.3) - .5;
    float3 bent = normalize(n + float3(a, 0, b) * .3);
    float edge = 1 - saturate(dot(bent, eye)), fresnel = .04 + .8 * edge * edge * edge * edge * edge;
    float3 ray = reflect(-eye, bent);
    half3 sky = lerp(_LabDown.rgb * .5, Dome(normalize(float3(ray.x, max(.02, ray.y), ray.z)), 3), .55 * smoothstep(0, .5, ray.y));
    return lerp(bed * (1 + .8 * (a + b)), sky, fresnel);
}

// A way into a thick wall with no glass left in it, all on one flat panel.
// The eye runs past the jambs, the sill and the lintel into a dim room, or up
// against the back of a niche. The sun reaches in as far as it would.
// px and py are the slopes of its panel, which no branch may take.
half3 Opening(Clad c, float2 px, float2 py, float3 eye, half key, half3 lamps)
{
    float turned = px.x * py.y - py.x * px.y, gain = (turned < 0 ? -1 : 1) / max(1e-9, abs(turned));
    float3 wide = (c.dx * py.y - c.dy * px.y) * gain, tall = (c.dy * px.x - c.dx * py.x) * gain;
    // Openings are cut to five centimetres, which holds a distant one still.
    float2 size = max(.10, round(20 * float2(length(wide), length(tall))) * .05);
    float3 side = normalize(cross(float3(0, 1, 0), c.normal));
    if (dot(side, wide) < 0) side = -side;
    bool niche = (c.cut & 8u) != 0u;
    float deep = niche ? .46 : .34;
    // Metres across, up and into the wall.
    float3 at = float3(c.panel * size, 0), way = float3(-dot(eye, side), -eye.y, max(1e-3, dot(eye, c.normal)));
    way.xy += step(abs(way.xy), 1e-4) * 2e-4;
    float3 far = (float3(step(0, way.xy) * size, deep) - at) / way;
    float run = min(far.x, min(far.y, far.z));
    bool room = !niche && far.z <= run;
    if (room)
    {
        // The room is wider than its window, and the floor lies below it.
        far = (lerp(float3(-1.3, -1.1, deep), float3(size + float2(1.2, .7), deep + 2.7), step(0, way)) - at) / way;
        run = min(far.x, min(far.y, far.z));
    }
    float3 face = far.z <= run ? float3(0, 0, -1) : far.x <= run ? float3(-sign(way.x), 0, 0) : float3(0, -sign(way.y), 0);
    float3 hit = at + way * run;
    float3 sun = float3(dot(_LabSun.xyz, side), _LabSun.y, -dot(_LabSun.xyz, c.normal));
    half lit = 0;
    if (sun.z < -.02)
    {
        // Back along the light to the outer face, and to the inner one.
        float2 q = hit.xy - sun.xy * (hit.z / sun.z), r = hit.xy - sun.xy * ((hit.z - deep) / sun.z);
        float2 e = min(q, size - q);
        if (room) e = min(e, min(r, size - r));
        lit = smoothstep(-.01, .04, min(e.x, e.y)) * saturate(dot(face, sun)) * key;
    }
    // What the sky sends in falls away from the opening.
    float3 from = hit - float3(size * .5, room ? deep : 0);
    float reach = dot(from, from) + .30;
    half open = room ? .06 + .34 * size.x * size.y * from.z / (reach * sqrt(reach)) : lerp(1, niche ? .16 : .34, smoothstep(0, deep, hit.z));
    half beyond = 0, joist = 0;
    if (room)
    {
        // The far wall of most of these rooms has fallen in somewhere, each in
        // its own place. The gap moves behind the window as somebody walks by.
        float3 luck = frac((c.cut & 7u) * float3(.618, .755, .570) + .1);
        float3 gap = float3(size.x * .5 + 1.5 * (luck.x - .5), size.y * (.35 + .5 * luck.y), deep + 2.7);
        float2 torn = float2(.24 + .22 * luck.y, .34 + .34 * luck.z);
        half fallen = step(.22, luck.z);
        if (face.z < -.5)
        {
            // Whole stones have dropped out of each course, more of them the
            // higher it lies, so its edge is a flight of steps. The nearest other course softens the step.
            const float bed = .21;
            float blur = max(.005, length(c.dx) * 1.3), course = hit.y / bed + luck.x, row = floor(course), t = course - row;
            float2 rows = float2(row, t > .5 ? row + 1 : row - 1);
            float2 rise = saturate(((rows + .5 - luck.x) * bed - gap.y) / (2 * torn.y) + .5);
            float2 middle = gap.x + .10 * (frac(rows * .618 + luck.y) - .5), spread = torn.x * (.25 + 1.05 * rise + .34 * (frac(rows * .755 + luck.z) - .5));
            float2 gone = saturate(.5 - (abs(hit.x - middle) - spread) / blur) * step(abs((rows + .5 - luck.x) * bed - gap.y), torn.y);
            beyond = fallen * lerp(gone.x, gone.y, saturate(.5 - min(t, 1 - t) * bed / blur));
            // The floor above came down with it. One joist still crosses the
            // gap, another leans in it, and the stones lie heaped at its foot.
            float2 o = hit.xy - gap.xy;
            float lean = luck.x > .5 ? 1.3 : -1.3, high = o.y - .30 * torn.y - .22 * (luck.y - .5) * o.x, post = (o.y + .10 - lean * (o.x + .05)) / 1.64;
            joist = fallen * max(saturate((.052 - abs(high)) / blur + .5) * step(abs(o.x), torn.x * 1.5 + .22),
                saturate((.045 - abs(post)) / blur + .5) * step(o.y, .62 * torn.y));
            float lump = o.x / .19 + luck.z * 7, near = floor(lump), side0 = lump - near - .5;
            float heap = -torn.y + .10 + .26 * luck.x + .17 * frac(near * .618 + luck.y) - .55 * side0 * side0 * .19 - .30 * abs(o.x + .12 * (luck.y - .5)) / torn.x * torn.y;
            beyond *= saturate((o.y - heap) / blur + .5) * (1 - joist);
            // The broken edge of the wall catches the light it lets by.
            float2 q = max(abs(hit.xy - gap.xy) - torn, 0);
            open += fallen * .34 / (1 + 40 * dot(q, q));
        }
        else
        {
            float3 to = gap - hit;
            open += fallen * 1.1 * torn.x * torn.y * saturate(dot(to, face)) / pow(dot(to, to) + .25, 1.5);
        }
    }
    float2 uv = abs(face.z) > .5 ? hit.xy : abs(face.x) > .5 ? hit.zy : hit.xz;
    uv += c.cut * float2(.317, .719);
    float3 rate = _LabSkinRate[(int)c.skin].xyz;
    float pixel = length(c.dx) * rate.x * 1.3;
    half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv * rate.x, rate.z, float2(pixel, 0), float2(0, pixel));
    const half3 weigh = half3(.2126, .7152, .0722);
    half3 stone = a.rgb * clamp(dot(c.dye, weigh) / dot(_LabClad[c.skin].rgb, weigh), .3, 2);
    stone = lerp(stone, half3(.060, .046, .033) * (.6 + a.a), joist);
    // A lamp has burned on the shelves of the dead for as long as anybody came.
    if (niche && MasonOf(c.world, c.court).area == WORKS_CRYPT) stone *= lerp(half3(.62, .55, .46), half3(.22, .19, .16), saturate(hit.y / size.y * .8 + hit.z));
    if (face.y > .5)
        stone = room ? stone * half3(.62, .52, .40) : lerp(stone, half3(.060, .064, .022), .7 * smoothstep(.38, .60, Patch(hit.xz * 6 + c.world.y)));
    float3 toward = side * face.x + float3(0, face.y, 0) - c.normal * face.z;
    half3 light = lerp(AmbientLight(toward, 1), _LabSide.rgb, room ? .7 : 0) * open + _LabKey.rgb * lit;
    // Sun on the sill or the floor lights the rest a little.
    light += _LabKey.rgb * (key * saturate(-sun.z) * (room ? .035 : .07) * size.x);
    half3 seen = stone * (light + lamps * saturate(1 - hit.z * 1.6));
    // Sky in haze, and the dark tops of whatever stands on the far side.
    float2 bearing = way.xy / way.z;
    half sky = smoothstep(-.01, .03, bearing.y - .10 - .22 * Patch(float2(bearing.x * 9 + c.cut * 3.1, 2.7)));
    half3 air = AmbientLight(normalize(float3(0, .45, 0) - c.normal), 1) * lerp(half3(.24, .27, .23) * (.72 + .56 * Patch(bearing * 21 + c.cut)), half3(.82, .82, .82), sky);
    return lerp(seen, air, beyond);
}

// A flame seen from the side: white at the wick, yellow, then red and torn.
half3 Flame(float2 panel, float3 p)
{
    float up = (panel.x + panel.y) * .5, off = abs(panel.x - panel.y);
    float lick = Patch(float2(p.x * 9 + p.z * 7, p.y * 7 - _LabWind.w * 5.5));
    float heat = saturate((1 - off * .85) * (1.32 - up) + .55 * (lick - .5) - .12);
    half3 c = lerp(half3(.55, .05, .004), half3(1, .30, .035), smoothstep(.05, .4, heat));
    c = lerp(c, half3(1, .66, .22), smoothstep(.35, .75, heat));
    return c * (.7 + 7 * heat * heat);
}
#endif
