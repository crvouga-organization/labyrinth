#ifndef LABYRINTH_TREES_INCLUDED
#define LABYRINTH_TREES_INCLUDED
// What near and far trees share: where one stands, how the wind moves it and
// where one level of care hands over to the next.
TEXTURE2D_ARRAY(_LabPage);
SAMPLER(sampler_LabPage);
TEXTURE2D_ARRAY(_LabVein);
SAMPLER(sampler_LabVein);
TEXTURE2D(_LabBough);           // whole boughs made of the same leaves
SAMPLER(sampler_LabBough);
TEXTURE2D(_LabBoughLie);
SAMPLER(sampler_LabBoughLie);
TEXTURE2D(_LabMarks);           // a: small ragged patches, see ScanTextures.cs
SAMPLER(sampler_LabMarks);
#define TREE_BOUGH 64
#define TREE_AFAR 128          // on top of that, for a bough that is lit at its corners

// The level of a page or of the boughs, both 1024 dots wide, that a dot of the
// picture needs. Worked out once, a level is far cheaper to read at than the
// two slopes of the picture.
float LeafLevel(float2 du, float2 dv) { return .5 * log2(max(1e-12, max(dot(du, du), dot(dv, dv))) * 1048576); }

// Root and scale; bearing as sine and cosine, level, a draw of the tree.
static float4 treePlace = float4(0, 0, 0, 1), treeTurn = float4(0, 1, 0, 0);
#ifdef LABYRINTH_STUDIO
#define TREE_INSTANCE float4 place : TEXCOORD6; float4 turn : TEXCOORD7;
#define TREE_PLACE(v) treePlace = v.place; treeTurn = v.turn
#else
// ForestView.cs fills the matrix: a turn about the stem, a scale, and the draw
// where such a turn leaves a zero. Level, and the scales of the shadow map
// that this draw belongs to.
float4 _TreeDraw;
#define TREE_INSTANCE UNITY_VERTEX_INPUT_INSTANCE_ID
#define TREE_PLACE(v) UNITY_SETUP_INSTANCE_ID(v); TreeTake()
void TreeTake()
{
    float4x4 m = UNITY_MATRIX_M;
    treePlace = float4(m._m03, m._m13, m._m23, m._m11);
    treeTurn = float4(m._m02 / m._m11, m._m00 / m._m11, _TreeDraw.x, m._m10 * 100);
}
#endif

// Every caster is offered to every shadow map. True where it is not meant.
bool TreeElsewhere()
{
#ifdef LABYRINTH_STUDIO
    return false;
#else
    float scale = length(UNITY_MATRIX_VP[0].xyz);
    return scale < _TreeDraw.y || scale >= _TreeDraw.z;
#endif
}

float3 TreeTurned(float3 p)
{
    return float3(p.x * treeTurn.y + p.z * treeTurn.x, p.y, p.z * treeTurn.y - p.x * treeTurn.x);
}

// Metres where the near, middle and far build give way. Forest.cs says the same.
static const float3 TreeReach = float3(18, 40, 84);
static const float TreeBlend = .14;

// How much of a level shows at this distance. Negative means it is an
// opening share, so that two levels cut the same noise from both sides.
float Handover(float3 root, float level)
{
    if (level < 0) return 1;                        // drawn whole, for shadows
    float away = distance(root, _WorldSpaceCameraPos);
    int k = (int)(level + .5);
    float leave = 1, enter = 1;
    if (k < 3) leave = saturate((TreeReach[k] - away) / (TreeReach[k] * TreeBlend));
    if (k > 0) enter = saturate((TreeReach[k - 1] - away) / (TreeReach[k - 1] * TreeBlend));
    if (k > 0 && enter > 0) return enter >= 1 ? 0 : 2 - enter;     // 1..2: opens where the other closes
    return leave;
}

// A crown hides the boughs on its far side, and they cost as much as the ones
// in front. Those that hang well behind the stem are left out, and thin away or
// fill in as somebody walks around the tree. The second card across a bough
// goes as soon as the bough hangs behind the stem. Shadows are cast by all of
// them. TreeShape.cs packs the side into the phase of the limb, which this unpacks.
static const float2 TreeBack = float2(-.55, -.3), TreeSecond = float2(-.3, 0);
float InFront(float share, inout float limb)
{
    float code = round(limb * 32767), side = fmod(code, 256), aside = fmod(side, 8), bearing = floor(side / 8) * (3.14159265 / 16);
    limb = floor(code / 512) / 63;
    if (treeTurn.z < 0) return share;
    float2 eye = normalize(_WorldSpaceCameraPos.xz - treePlace.xz + 1e-4);
    float2 back = fmod(floor(code / 256), 2) > .5 ? TreeSecond : TreeBack;
    float seen = smoothstep(back.x, back.y, dot(TreeTurned(float3(cos(bearing), 0, sin(bearing))).xz, eye) * aside / 7);
    return seen <= 0 ? 0 : share > 1 ? 1.001 + (share - 1) * seen : share * seen;
}

// Leaves go one spray after another, so that no pattern shows. A spray goes at
// once: a cover in between, over all of it, is a grid of dots. Bark changes
// over at half way.
half Shed(half cover, float share, float draw)
{
    float shown = share > 1 ? share - 1 : share;
    return shown * 1.0834 - draw > .042 ? cover : 0;
}
half Barked(float share)
{
    return (share > 1 ? share - 1 : share) >= .5;
}

// A plate opens with its bark, which the near tree drops at half way, and then
// from the deep of the crown out to its tips. Its rim is a pixel wide at any
// distance: a cover in between, over a whole crown, is a grid of dots.
half Opened(half cover, half4 lie, float shown)
{
    half deep = lie.a * saturate(lie.b * 3);
    half rim = saturate((cover - .38) / max(fwidth(cover), .06) + .5), front = (lerp(.1, 1.05, shown * shown) - deep) / max(fwidth(deep), .04) + .5;
    return shown > .999 ? rim : rim * saturate(front);
}

float Gust(float2 at)
{
    float2 way = _LabWind.xy / max(.1, _LabWind.z);
    float2 q = float2(dot(at, way), dot(at, float2(-way.y, way.x)));
    q.x -= _LabWind.w * _LabWind.z * .8;
    float a = Patch(q * float2(.045, .028)), b = Patch(q * float2(.13, .08) + 17);
    return saturate(a * .75 + b * .4 - .1);
}

// The bole leans with the gust and springs back, limbs swing on their own
// beat and leaves tremble.
float3 Blown(float3 p, float3 n, float3 root, float phase, float limb, float leaf)
{
    float speed = _LabWind.z, t = _LabWind.w;
    float3 way = float3(_LabWind.x, 0, _LabWind.y) / max(.1, speed);
    float gust = Gust(root.xz + p.xz * .5);
    float beat = dot(root.xz, float2(.37, .61));
    float high = p.y * p.y * .0045;
    float push = speed * speed * .0011;
    float3 move = way * (high * push * (gust * 1.5 + .25 + .22 * sin(t * 1.25 + beat)));
    move += float3(-way.z, 0, way.x) * (high * push * .3 * sin(t * .93 + beat * 1.7));
    float swing = limb * min(1.6, speed * .16) * (.3 + gust);
    float turn = phase * 6.2832;
    move += (way * .05 + float3(0, .055, 0)) * (swing * sin(t * 2.1 + turn + beat));
    float shake = leaf * min(1.4, speed * .13) * (.25 + 1.1 * gust);
    move += n * (shake * .030 * sin(t * 7.3 + turn * 3 + p.y * 2)) + float3(shake * .022 * sin(t * 9.1 + turn * 5 + p.x * 3), 0, 0);
    move.y -= dot(move.xz, move.xz) / max(1, p.y) * .5;
    return move;
}

// Snow and ash stay on the top of a crown and lie there in lumps with leaves
// between them. What hangs lower has shaken them off. high is 0 at the foot
// of the crown and 1 at the top. For _Swept, before the light.
half Shaken(half bare, half high, float2 at, float level)
{
    half lump = SAMPLE_TEXTURE2D_LOD(_LabMarks, sampler_LabMarks, at, level).a;
    return saturate(bare - .75 * high + 1.2 * (.5 - lump));
}

// What a leaf mirrors of the sky. The normals of a crown turn slowly, so this
// is worked out at the corners of the leaves, and so is the air before them.
half3 LeafMirror(float3 p, float3 n)
{
    float3 back = reflect(normalize(p - _WorldSpaceCameraPos), n);
    return Dome(back, 5) * saturate(1 + 2.2 * back.y) + _LabDown.rgb * saturate(-2 * back.y);
}
half3 LeafAir(half3 color, half4 air, float3 p)
{
    [branch] if (_LabSwell.w > 0) return Through(color, p);     // the eye is under water
    return color * air.w + air.rgb;
}

// All light on a leaf but that of the lamps: what Shine gives, and more that
// has gone through leaves. Every leaf of a wood runs this, so each angle is
// taken once and nothing branches but the glint of the sun, which ends where a
// leaf is smaller than a dot.
static const float LeafGlint = 26;
half3 LeafLight(Matter m, float3 eye, half shade, float away, half3 mirror)
{
    [branch] if (_LabLand.x + _LabLand.y > 0) m = Settled(m);
    float3 n = m.normal, l = _LabSun.xyz;
    half nl = dot(n, l), nv = max(.02, dot(n, eye)), ahead = saturate(-dot(eye, l)), ahead2 = ahead * ahead;
    half3 key = _LabKey.rgb * shade;
    // The sky as AmbientLight has it, on this side and on the other.
    half up = saturate(n.y), down = saturate(-n.y);
    half3 high = _LabUp.rgb - _LabSide.rgb, low = _LabDown.rgb - _LabSide.rgb;
    half3 open = lerp(half3(.14, .135, .105) + .86 * m.shelter, 1, m.shelter);
    half3 near = (_LabSide.rgb + high * up + low * down) * open, far = (_LabSide.rgb + high * down + low * up) * open;
    // Sun that has gone through a leaf comes out yellow-green, most of it
    // straight on. The rest of the crown passes some of it along, from leaf to
    // leaf and down. Under a high sun the undersides have the most of that.
    half3 passed = key * (half3(1.15, 1.35, .30) * (saturate(.45 - .75 * nl) * (.12 + .9 * ahead2 * ahead)))
                 + _LabKey.rgb * (half3(.058, .064, .020) * (m.shelter * (.8 + 1.1 * down * saturate(_LabSun.y))));
    half3 color = m.albedo * (key * saturate(nl) + near + passed * m.through);
    half3 dye = m.albedo * (.45 + .55 * m.albedo / max(.02, dot(m.albedo, half3(.2126, .7152, .0722))));
    color += dye * (m.through * (key * (saturate(.35 - .9 * nl) * (.75 + 1.9 * ahead2 * ahead2)) + .75 * far));
    // Karis' fit once more, for a surface that gives little back but at its edge.
    half smooth_ = 1 - m.rough;
    half edge = min(smooth_ * smooth_, exp2(-9.28 * nv)) * smooth_;
    color += mirror * ((m.shine * .7 + edge * saturate(m.shine * 40)) * m.shelter * (1 - .65 * m.rough));
    [branch] if (away < LeafGlint)
    {
        float3 h = normalize(l + eye);
        float nh = saturate(dot(n, h)), lh = saturate(dot(l, h)), a = max(.02, m.rough * m.rough), d = nh * nh * (a * a - 1) + 1;
        color += key * (min(24, a * a / (d * d * max(.1, lh * lh) * (4 * a + 2))) * m.shine * saturate(nl) * saturate((LeafGlint - away) * .125));
    }
    return color;
}

// What each kind of tree makes of the painted pages. TreeSpecies.cs has the same.
static const half3 TreeTint[7] = { half3(1.30, 1.55, 1.60), half3(1.60, 1.80, 1.65), half3(1.30, 1.65, 1.65), half3(1.15, 1.80, 1.85), half3(1.50, 1.95, 2.40), half3(1.75, 2.05, 1.45), half3(1.30, 1.25, 1.30) };

// One comparison is enough for leaves. Nobody can follow the edge of a shadow
// from one spray to the next. The sun gets through the outermost of them.
half LeafShade(float3 p, float3 n)
{
    [branch] if (!MainLightShadowsAvailable()) return 1;
    half fade = GetMainLightShadowFade(p), cascade;
    [branch] if (fade >= 1) return 1;
    float3 at = ShadowPlace(p + n * .06 + _LabSun.xyz * .28, cascade);
    [branch] if (at.z <= 0 || at.z >= 1) return 1;
    return lerp(1 - _MainLightShadowParams.x * (1 - ShadowTap(at.xy, at.z)), 1, fade);
}

// Half the metres that the shadow map being drawn is wide. The two near ones
// have the trees around the eye as builds, and plates only beyond.
float TreeMapReach() { return 1 / length(UNITY_MATRIX_VP[0].xyz); }

half3 LeafTone(half draw, half sky)
{
    half3 tone = lerp(half3(.88, .97, 1), half3(1.20, 1.09, .94), draw);
    // Under other leaves the light has gone through some of them, and that
    // takes a little of the blue of the sky out of it.
    return tone * lerp(half3(1.06, .98, .80), 1, sky);
}

// A crown is mostly gaps. What the sky gives falls off slower than the share
// of it that is in plain sight.
half LeafSky(half open) { return open * (2 - open); }

// The eye takes a crown for a body only if its inside is darker than its rim.
half LeafDepth(half open) { return clamp((open - .60) * 1.7 + .59, .18, 1); }

// From some way off a leaf is smaller than a dot, and the light on a bough can
// be worked out at its corners, by the same sum: what the sky gives, and what
// the sun gives where it gets through, both for a leaf of plain white. The leaf
// is the middle one of the painted boughs. Its normal is a little short, since
// leaves point every way about that of the bough.
void LeafAfar(float3 p, float3 n, half3 dye, half open, out half3 sky, out half3 sun)
{
    const half3 page = half3(.0366, .0474, .0174);
    float3 eye = _WorldSpaceCameraPos - p;
    float away = length(eye);
    Matter m;
    m.normal = normalize(n) * .96;
    m.shelter = min(1, LeafSky(open) * .875);
    half wet = _LabWet.y * (.4 + .6 * m.shelter);
    m.albedo = page * dye * (1 - .17 * wet);
    m.rough = lerp(.5, .28, wet * .8);
    m.shine = .011;
    m.through = .56;
    half3 back = LeafMirror(p, n);
    sky = LeafLight(m, eye / max(1e-3, away), 0, away, back) / page;
    sun = LeafLight(m, eye / max(1e-3, away), 1, away, back) / page - sky;
}
#endif
