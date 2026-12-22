#ifndef LABYRINTH_TREES_INCLUDED
#define LABYRINTH_TREES_INCLUDED
// What near and far trees share: where one stands, how the wind moves it and
// where one level of care hands over to the next.
TEXTURE2D_ARRAY(_LabLeaf);
SAMPLER(sampler_LabLeaf);
TEXTURE2D_ARRAY(_LabVein);
SAMPLER(sampler_LabVein);
TEXTURE2D(_LabBough);           // whole boughs made of the same leaves
SAMPLER(sampler_LabBough);
TEXTURE2D(_LabBoughLie);
SAMPLER(sampler_LabBoughLie);
#define TREE_BOUGH 64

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
static const float3 TreeReach = float3(18, 46, 104);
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

// Leaves go one spray after another, so that no pattern shows. A spray on
// its way out thins over a short while. Bark changes over at half way.
half Shed(half cover, float share, float draw)
{
    float shown = share > 1 ? share - 1 : share;
    return cover * saturate((shown * 1.25 - draw) * 4);
}
half Barked(float share)
{
    return (share > 1 ? share - 1 : share) >= .5;
}

// Jimenez, "Next Generation Post Processing in Call of Duty", interleaved noise.
half Dithered(half cover, float share, float2 pixel)
{
    float noise = frac(52.9829189 * frac(dot(floor(pixel), float2(.06711056, .00583715))));
    if (share > 1) return noise >= 2 - share ? cover : 0;
    return share >= 1 || noise < share ? cover : 0;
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

// Sun that has gone through a leaf comes out yellow-green, most of it
// straight on. The rest of the crown passes some of it along.
half3 Glow(Matter m, float3 eye, half shade)
{
    half ahead = saturate(-dot(eye, _LabSun.xyz));
    half behind = saturate(.45 - .75 * dot(m.normal, _LabSun.xyz));
    return m.albedo * half3(1.15, 1.35, .30) * _LabKey.rgb * (m.through * shade * behind * (.12 + .9 * ahead * ahead * ahead));
}

// What each kind of tree makes of the painted pages. TreeSpecies.cs has the same.
static const half3 TreeTint[7] = { half3(1.40, 1.67, 1.20), half3(1.50, 1.85, 1.20), half3(1.25, 1.75, 1.25), half3(1.05, 1.62, 1.40), half3(1.20, 1.65, 1.70), half3(1.45, 1.42, 1.25), half3(1.37, 1.38, 1.25) };

// One comparison is enough for leaves. Nobody can follow the edge of a shadow
// from one spray to the next.
half LeafShade(float3 p, float3 n)
{
    [branch] if (!MainLightShadowsAvailable()) return 1;
    half fade = GetMainLightShadowFade(p), cascade;
    [branch] if (fade >= 1) return 1;
    float3 at = ShadowPlace(p + n * .04 + _LabSun.xyz * .05, cascade);
    [branch] if (at.z <= 0 || at.z >= 1) return 1;
    return lerp(1 - _MainLightShadowParams.x * (1 - ShadowTap(at.xy, at.z)), 1, fade);
}

// Half the metres that the shadow map being drawn is wide. The two near ones
// have the trees around the eye as builds, and plates only beyond.
float TreeMapReach() { return 1 / length(UNITY_MATRIX_VP[0].xyz); }

half3 LeafTone(half draw, half sky)
{
    half3 tone = lerp(half3(.86, .97, .92), half3(1.22, 1.10, .88), draw);
    // Under other leaves the light has gone through some of them, and that
    // takes the blue of the sky out of it.
    return tone * lerp(half3(1.1, .92, .42), 1, sky);
}
#endif
