#ifndef LABYRINTH_BUILT_INCLUDED
#define LABYRINTH_BUILT_INCLUDED
// Everything people have built, clad in the scans. A maker's colour arrives
// with each corner as a dye. Weather, dirt, moss and wear follow from where
// the surface is, how it faces and how far it stands above the ground.
#include "LabyrinthSkins.hlsl"
#include "LabyrinthSurf.hlsl"

// Mean linear colour of each scan, then how much of the dye's hue it takes.
// How light or dark a maker left a surface comes through on every one of
// them. A plank keeps most of its own colour. Paint and cloth are mostly dye.
static const float4 CLAD_MEAN[28] =
{
    float4(.409, .320, .202, .3), float4(.229, .210, .154, .3), float4(.209, .200, .172, .3), float4(.192, .167, .137, .3),
    float4(.120, .078, .053, .3), float4(.179, .170, .149, .4), float4(.119, .109, .089, .3), float4(.076, .093, .030, .3),
    float4(.202, .165, .120, .3), float4(.092, .073, .047, .3), float4(.112, .082, .036, .3), float4(.138, .094, .051, .3),
    float4(.265, .201, .136, .5), float4(.293, .222, .125, .4), float4(.212, .199, .177, .38), float4(.124, .112, .052, .30),
    float4(.233, .221, .176, .34), float4(.241, .207, .152, .3), float4(.198, .167, .115, .3), float4(.553, .518, .442, .80),
    float4(.162, .124, .091, .50), float4(.132, .180, .186, .82), float4(.208, .164, .119, .62), float4(.193, .167, .132, .45),
    float4(.125, .090, .058, .3), float4(.206, .165, .110, .3), float4(.441, .311, .196, .90), float4(.077, .050, .040, .72)
};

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
    return half3(.75, 1, .7);
}

struct Clad
{
    float3 at, side, rise;      // where, and the frame of the face, in its own space
    float3 dx, dy;              // one pixel along the face
    float2 panel;               // across and up a separate piece, 0 to 1
    float above;                // metres over the ground
    float away;
    uint skin, kind, cut;       // the scan, the piece and its saw or quarry cut
    uint bond;                  // 0 one stone, 1 a wall of them, 2 a row, 3 a pile
    float3 world, normal;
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

Bond Course(float2 p, uint laid)
{
    const float deep = .92;
    Bond o;
    float row = 0, bed = 1, up = 0;
    o.key = 0;
    if (laid != 2u)
    {
        float pair = floor(p.y / deep), at = p.y / deep - pair, split = .40 + .20 * Hash12(float2(pair, 3.7));
        bool over = at > split;
        float below = (at - (over ? split : 0)) * deep, above = ((over ? 1 : split) - at) * deep;
        row = 2 * pair + (over ? 1 : 0);
        bed = min(below, above); up = below < above ? -1 : 1;
    }
    float stone = 0, post = 1, along = 0;
    if (laid == 3u) o.key = Hash12(float2(.5, row + 31.7));
    else
    {
        float laying = Hash12(float2(row, 11.3)), wide = .62 + .52 * laying, run = p.x / wide + 9.1 * frac(laying * 57.31);
        stone = floor(run);
        // No two joints stand the same way apart.
        float left = Hash12(float2(stone, row)), right = Hash12(float2(stone + 1, row));
        float a = stone + .44 * (left - .5), b = stone + 1 + .44 * (right - .5);
        if (run < a) { b = a; stone -= 1; left = Hash12(float2(stone, row)); a = stone + .44 * (left - .5); }
        else if (run >= b) { a = b; left = right; stone += 1; b = stone + 1 + .44 * (Hash12(float2(stone + 1, row)) - .5); }
        o.key = frac(left * 41.7);
        post = min(run - a, b - run) * wide; along = run - a < b - run ? -1 : 1;
    }
    o.edge = min(bed, post);
    o.away = bed < post ? float2(0, up) : float2(along, 0);
    return o;
}

Clothed Dress(Clad c, half3 turn)
{
    Clothed o;
    float2 uv = float2(dot(c.at, c.side), dot(c.at, c.rise));
    float2 ux = float2(dot(c.dx, c.side), dot(c.dx, c.rise)), uy = float2(dot(c.dy, c.side), dot(c.dy, c.rise));
    bool laid = c.bond != 0u;
    bool lime = c.skin == SKIN_PLASTER, iron = c.skin == SKIN_IRON, cloth = c.skin == SKIN_CLOTH;
    // Limewash goes over a whole wall. It has no joints of its own.
    bool piece = laid || c.kind >= 5u && !lime, board = c.kind == 6u || c.kind == 7u, block = laid || c.kind >= 12u, tile = c.kind == 5u;
    bool painted = c.skin == SKIN_PAINT, planks = c.skin == SKIN_PLANKS, wood = painted || planks;
    bool stone = !wood && !lime && !iron && !cloth;
    float2 flip = 1;
    float grow = 1;
    float wide = Patch(c.world.xz * .31 + c.world.y * .23), mid = Patch(uv * 1.7 + 3.1), fine = .5;
    [branch] if (c.away < 30) fine = lerp(Patch(uv * 9.1 + 7.7), .5, smoothstep(18, 30, c.away));
    Bond bond = (Bond)0;
    [branch] if (laid)
    {
        // Joints wander by a finger's width.
        bond = Course(uv + float2(.05, -.04) * (mid - .5) + float2(-.016, .022) * (fine - .5), c.bond);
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
    float3 rate = _LabSkinRate[(int)c.skin].xyz;
    float2 st = uv * (rate.x * grow);
    float2 sx = ux * (rate.x * grow), sy = uy * (rate.x * grow);
    half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, st, rate.z, sx, sy);
    half4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, st, rate.z, sx, sy);
    [branch] if (lime)
    {
        // The same bare patch must not come round every other metre. Half
        // the wall shows the scan turned on its side.
        float2 over = float2(-st.y, st.x) * .87 + float2(.37, .71), ox = float2(-sx.y, sx.x) * .87, oy = float2(-sy.y, sy.x) * .87;
        half4 a2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, over, rate.z, ox, oy);
        half4 b2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, over, rate.z, ox, oy);
        half turned = smoothstep(.40, .60, .8 * Patch(uv * .73 + 5.3) + .2 * mid);
        a = lerp(a, a2, turned);
        b = lerp(b, half4(b2.y, 1 - b2.x, b2.zw), turned);
    }
    float2 slope = (b.xy * 2 - 1) * rate.y * flip;
    half height = a.a;

    // Metres to the nearest edge of the piece.
    float edge = 1, least = 0;
    if (laid)
    {
        edge = max(bond.edge, .35 * length(c.dx) - .01);
        least = .5;
        // A stone sits a little out of true and its arrises have gone.
        half near = smoothstep(60, 25, c.away);
        slope += (.13 * (float2(bond.key, frac(bond.key * 7.31)) - .5) + bond.away * (.55 * smoothstep(.050, .006, edge))) * near;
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
    }

    float upright = saturate(1.25 - 1.6 * abs(c.normal.y));
    half3 nature = CladNature(c.skin);

    // The dye, no brighter than earth and mineral colours were.
    half4 mean = CLAD_MEAN[c.skin];
    const half3 weigh = half3(.2126, .7152, .0722);
    half grey = max(.004, dot(c.dye, weigh)), own = dot(mean.rgb, weigh);
    half3 dye = lerp(grey.xxx, c.dye, lime ? .52 : wood ? .55 : .62);
    // Nearly black is no dye. It is a hole, and a scan must not fill it.
    half value = lerp(1, grey / own, lerp(1, cloth || lime ? .92 : painted ? .85 : .74, smoothstep(.011, .022, grey)));
    half3 albedo = a.rgb * clamp(value * lerp(half3(1, 1, 1), dye * own / (grey * mean.rgb), mean.a), .06, 5);
    // A mason's green is something that grew there.
    half green = saturate((c.dye.g - max(c.dye.r, c.dye.b)) * 9) * (stone ? 1 : 0);
    half rough = b.z;
    half shelter = b.w;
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
    if (painted)
    {
        // Where the scan has lost its paint the board shows through.
        half bare = saturate(1 - (a.b - a.r) * 26 + 1.1 * smoothstep(.02, .002, edge) + .8 * (mid - .62));
        albedo = lerp(albedo, dot(a.rgb, half3(.4, .4, .2)) * half3(1.16, .96, .74), saturate(bare) * .85);
        rough = lerp(.62 * rough + .10, rough, bare);
    }
    if (tile)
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
    shelter *= lerp(1, .46, inside);
    // It has met boards and limewash on the way and lost its blue.
    albedo *= lerp(half3(1, 1, 1), half3(1.24, 1.03, .80), inside);
    _Swept = inside;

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
    if (iron)
    {
        half bronze = smoothstep(.45, .70, 1 - min(c.dye.r, c.dye.b) / max(1e-3, max(c.dye.r, c.dye.b)));
        albedo = lerp(albedo, half3(.085, .150, .115) * (.7 + .8 * height), bronze * outside * .60 * smoothstep(.42, .72, mid + .3 * (fine - .5)));
    }
    // Splashed earth and rising damp at the foot of a wall.
    half foot = upright * smoothstep(.85, .02, c.above + .55 * (mid - .5) + .25 * (fine - .5)) * step(-1.5, c.above);
    albedo *= lerp(half3(1, 1, 1), half3(.56, .47, .36), foot * nature.z * (.35 + .5 * outside));
    shelter *= lerp(1, .52 + .48 * saturate(c.above * 2.1 + .1), upright);
    [branch] if ((lime || stone) && upright * outside > .02 && c.away < 90)
    {
        // Rain has run down from sills and ledges in the same places for years.
        half run = smoothstep(.56, .92, Patch(float2(uv.x * 5.3, uv.y * .22 + wide))) * upright * outside;
        albedo *= 1 - run * smoothstep(90, 60, c.away) * half3(.26, .29, .33);
    }
    if (piece)
    {
        // An open joint is a dark line with earth in it, broken where the
        // arris has gone.
        // Small dressed stones are set closer than quarry blocks.
        if (!laid)
        {
            float2 reach = 1 / max(1e-4, float2(length(float2(ddx(c.panel.x), ddy(c.panel.x))), length(float2(ddx(c.panel.y), ddy(c.panel.y)))));
            least = min(reach.x, reach.y) * length(c.dx);
        }
        half joint = smoothstep(-.002, board ? .006 : tile ? .012 : clamp(least * .045, .006, .034) * (.6 + .8 * mid), edge);
        // Most of its length has silted up level with the face.
        joint = lerp(1, joint, block ? .30 + .70 * smoothstep(.30, .75, mid) : 1);
        shelter *= block ? .80 + .20 * joint : .62 + .38 * joint;
        if (block) albedo *= lerp(half3(.68, .63, .55), half3(1, 1, 1), joint);
        // Hands, boots and weather take the corners off first.
        half worn = smoothstep(.020, .003, edge + .022 * (mid - .5)) * joint * (iron ? 1 : .55);
        if (!painted && !tile) albedo = lerp(albedo, albedo * 1.45 + .012, worn);
        rough *= 1 - .25 * worn;
    }
    if (wood)
    {
        // Sun turns what faces it to silver.
        half pale = saturate(c.normal.y * 1.5 - .2) * outside * (.35 + .3 * mid);
        half tone = dot(albedo, half3(.3, .5, .2));
        albedo = lerp(albedo, tone * half3(1.22, 1.17, 1.08), pale);
    }
    // Moss wants a wet foot, a level top, a tree overhead or the side the
    // sun never sees. Two of those together and it covers the stone.
    half damp = saturate(foot * .30 + .44 * smoothstep(.25, .8, c.normal.y) + .05 + .45 * (cover * outside) +
                         .16 * saturate(c.normal.z) + .5 * green) * outside;
    half moss = Mossy(wide, fine, height, nature.y * damp) * saturate(c.above * 3 + 2);
    // Old moss browns where it dries out between rains.
    half3 cushion = lerp(half3(.052, .064, .018), half3(.088, .078, .034), saturate(1.5 * mid - .35));
    albedo = lerp(albedo, cushion * (.55 + 1.0 * height + .5 * fine), moss * .86);
    rough = lerp(rough, .92, moss);

    float3 bump = c.side * slope.x + c.rise * slope.y;
    if (painted) bump = c.side * slope.y + c.rise * slope.x;
    bump = TransformObjectToWorldDir(bump, false) * (1 - .4 * smoothstep(12, 70, c.away));
    float3 n = normalize(c.normal + bump - c.normal * dot(bump, c.normal));

    // Rain on whatever faces the sky or the wind. The tide keeps a dark band.
    half facing = saturate(.24 + .95 * c.normal.y - .05 * dot(c.normal.xz, _LabWind.xy));
    half soak = max(_LabWet.y * facing * outside, smoothstep(.55, .04, c.world.y - _LabHaze.w - .10 * _LabSwell.z + .3 * (mid - .5)));
    soak = max(soak, turn.x);
    albedo *= lerp(1, .50 + .2 * grey, soak * nature.x);
    rough = lerp(rough, .14 + .30 * rough, soak * (cloth ? .25 : .85));
    half pool = soak * smoothstep(.55, .28, height + .5 * (wide - .5)) * smoothstep(.96, .995, c.normal.y);
    rough = lerp(rough, .05, pool);
    o.normal = normalize(lerp(n, c.normal, .92 * pool));
    o.albedo = albedo;
    o.rough = rough;
    o.shelter = shelter;
    o.soak = soak;
    o.metal = iron ? saturate(1 - .55 * smoothstep(.45, .7, mid) * outside - moss) : 0;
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
    float ripple = sin(p.y * 5.1 + float(cut) + 1.1 * sin((p.x + p.z) * 3.7));
    float3 across = float3(n.z, 0, -n.x);
    float3 bent = normalize(n + across * (.030 * bow.x + .05 * set.x + .004 * ripple) + float3(0, .030 * bow.y + .035 * set.y, 0));
    float edge = 1 - saturate(dot(bent, eye));
    float fresnel = .05 + .95 * edge * edge * edge * edge * edge;
    float dusk = saturate(_LabWet.w * 1.3 + .35 * _LabWet.x);
    // Dust and salt on the outside.
    half dust = smoothstep(.45, .95, Patch(p.xz * 19 + p.y * 23)) * .10 + .03;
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
half3 Embers(half3 light, half3 dye, float3 p, half up, float glow)
{
    half crack = Patch(p.xz * 43 + p.y * float2(37, 29)) - .5, breath = Patch(p.xz * 2.7 + _LabWind.w * .3) - .5;
    half heat = saturate(.74 - .62 * up + 1.5 * crack + .5 * breath), hot = heat * heat;
    return light * lerp(.012, .10, saturate(up + crack)) + lerp(dye, half3(1, .52, .12), hot) * (hot * (.6 + 5 * hot) * glow);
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
half3 Opening(Clad c, float3 eye, half key, half3 lamps)
{
    float2 px = ddx(c.panel), py = ddy(c.panel);
    float turned = px.x * py.y - py.x * px.y, gain = (turned < 0 ? -1 : 1) / max(1e-9, abs(turned));
    float3 wide = (c.dx * py.y - c.dy * px.y) * gain, tall = (c.dy * px.x - c.dx * py.x) * gain;
    // Openings are cut to five centimetres, which holds a distant one still.
    float2 size = max(.10, round(20 * float2(length(wide), length(tall))) * .05);
    float3 side = normalize(cross(float3(0, 1, 0), c.normal));
    if (dot(side, TransformObjectToWorldDir(wide, false)) < 0) side = -side;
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
    half beyond = 0;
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
    half3 stone = a.rgb * clamp(dot(c.dye, weigh) / dot(CLAD_MEAN[c.skin].rgb, weigh), .3, 2);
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
