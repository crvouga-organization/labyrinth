Shader "Labyrinth/Cover"
{
    // Blades, rushes and meadow flowers around the eye. One small mesh is laid
    // out on tiles. Each blade finds its root, its kind and its height in the
    // maps that CoverMap keeps, by the same sums the ground paints with.
    // With _TUFTS the mesh holds cards that wear the painted tufts of grass.
    Properties
    {
        [HideInInspector] _Mask ("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthLand.hlsl"
        #include "LabyrinthWind.hlsl"

        float4 _CoverView;          // metres per pixel at one metre, paving present and origin
        float4 _CoverGather;        // the circle all of them stand in: middle, reach
        float4 _CoverPress[8];      // who stands in the grass: place and reach
        TEXTURE2D(_LabLay);         // height in two parts, slope along x and z
        SAMPLER(sampler_LabLay);
        TEXTURE2D(_LabFacts);       // turf, dry to lush, light patches, moisture
        SAMPLER(sampler_LabFacts);
        TEXTURE2D(_LabSward);       // room, tall, strand, lane
        SAMPLER(sampler_LabSward);
        TEXTURE2D(_LabPaving);
        #define COVER_TILE 4.0

        // CourtPaving keeps the cut edges of the actual flags. Test the
        // displaced root, on blades and on the painted sheaves alike.
        bool OnStone(float2 root)
        {
            float2 p = root - _CoverView.zw;
            [branch] if (_CoverView.y == 0 || any(p < 0)) return false;
            uint2 grid = (uint2)(floor(16 * root) - 16 * _CoverView.zw), at = grid >> uint2(3, 2);
            uint width, height;
            _LabPaving.GetDimensions(width, height);
            [branch] if (any(at >= uint2(width, height))) return false;
            float4 rows = LOAD_TEXTURE2D(_LabPaving, int2(at));
            uint row = (uint)round(255 * rows[grid.y & 3u]);
            return (row & (1u << (grid.x & 7u))) != 0u;
        }

        struct BladeVertex
        {
            float4 position : POSITION; // root on the tile, share of the blade, side
            float4 trait : COLOR;       // rank, two draws, part
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct BladeVaryings
        {
            float4 clip : SV_POSITION;
            half3 color : TEXCOORD0;    // lit, seen through the air and developed
        };

        // Shares of the blades still standing at a distance. The meshes end
        // where these say that nothing of theirs is left.
        float StandingAt(float away)
        {
            float k = lerp(1, .585, smoothstep(2, 5.1, away));
            k = lerp(k, .155, smoothstep(5.5, 12.1, away));
            k = lerp(k, .062, smoothstep(13, 24.1, away));
            return k * (1 - smoothstep(33, 46, away));
        }
        // The fewer there are, the more each of them covers. None is thinner
        // than two dots of the screen for long, as a thinner one costs as much.
        float SpreadAt(float away)
        {
            return lerp(lerp(lerp(1, 1.12, smoothstep(2, 5.1, away)), 2.9, smoothstep(5.5, 12.1, away)), 5.5, smoothstep(13, 24.1, away));
        }

        // Metres of marram. Both the solid blades and the fine sheaves
        // read the same trapped sand and broad patches of dune. New
        // runners on the edge of a tussock stop well below its old tips.
        float MarramHeight(float trapped, float own, float patch)
        {
            float stem = lerp(.12, .53, trapped);
            return stem * (.62 + .89 * own * own) + (.035 + .16 * trapped) * patch;
        }

        // The same for the painted tufts.
        float RanksAt(float away)
        {
            return lerp(1, .63, smoothstep(2, 5.1, away)) * (1 - smoothstep(6.5, 12.1, away));
        }

        // Snow lies in lumps over the upper half of a tuft, and the more of it
        // the farther that leans. About half of the tips stay bare, or tall
        // grass would be a bundle of white spikes. The foot stands dark in the shelter of the
        // rest. Ash is dust and clings to all of it. "lump" is 0 to 1, and "bow"
        // sinks to -1 where a roof keeps both off.
        half3 Laid(half3 albedo, float t, float bow, half lump)
        {
            half snow = smoothstep(.52, .76, smoothstep(.22, .80, t) * saturate(.30 + .45 * bow) + 1.4 * (lump - .5)) * saturate(1 + bow) * _LabLand.x;
            half ash = saturate(.42 + .50 * t) * lerp(.55, 1, lump) * saturate(1 + bow) * .85 * _LabLand.y;
            return lerp(lerp(albedo, half3(.17, .163, .155), ash), half3(.70, .72, .75), snow);
        }
        float Under(float bow, float3 foot)
        {
            [branch] if (_LabLand.x + _LabLand.y > 0) bow = lerp(bow, -1, Dry(RoofOver(foot, float3(0, 1, 0)), foot.xz));
            return bow;
        }
        // A blade is a few dots wide. Its corners are too near to each other for
        // anybody to miss light worked out in between.
        half3 LeafLight(Matter m, float3 p, float4 clip, half shade)
        {
            _Swept = 1; // Laid has done it
            _Roofed = RoofOver(p, float3(0, 1, 0));
            half3 color = Shine(m, normalize(_WorldSpaceCameraPos - p), shade);
            #if _CLUSTER_LIGHT_LOOP
                clip = float4((clip.xy * float2(1, _ProjectionParams.x) / max(1e-4, clip.w) * .5 + .5) * GetScaledScreenParams().xy, 0, 1);
            #endif
            return color + LampLight(p, clip, m.normal, m.albedo);
        }
        // It weighs a blade down.
        float Laden() { return 1 + .75 * _LabLand.x + .15 * _LabLand.y; }

        // One look at the shadow map. Blades are small enough to blur it.
        half ShadeAt(float3 p)
        {
            [branch] if (!MainLightShadowsAvailable()) return 1;
            half fade = GetMainLightShadowFade(p), cascade;
            float3 at = ShadowPlace(p + _LabSun.xyz * .05, cascade);
            half open_ = at.z <= 0 || at.z >= 1 ? 1 : ShadowTap(at.xy, at.z);
            return lerp(1 - _MainLightShadowParams.x * (1 - open_), 1, fade);
        }

        half3 FlowerColor(float2 p, float own)
        {
            float2 q = p + 2.2 * float2(Patch(p * .31), Patch(p * .31 + 40));
            float kind = Hash12(floor(q * .13)) + .18 * (own - .5);
            return kind < .26 ? half3(.70, .69, .60) : kind < .52 ? half3(.72, .50, .035) : kind < .70 ? half3(.26, .19, .55) :
                   kind < .86 ? half3(.60, .27, .42) : half3(.62, .055, .025);
        }

        BladeVaryings BladeVertexMain(BladeVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            BladeVaryings o;
            float3 tile = TransformObjectToWorld(float3(0, 0, 0));
            float rank = v.trait.x, t = v.position.z, sided = v.position.w * 2 - 1;
            float2 root = tile.xz + v.position.xy * COVER_TILE;
            // Too far off for its rank, wherever its tuft draws it: gone before
            // the maps are read. No tuft shows more than 1.26 of its share.
            bool flower = v.trait.w > .1;
            float flat_ = max(0, distance(root, _WorldSpaceCameraPos.xz) - .7);
            [branch] if (flower ? flat_ > 42 : rank >= 1.26 * StandingAt(flat_))
            {
                o = (BladeVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }
            // The tile repeats. The place it lies on does not.
            float4 own = float4(Hash12(root * 7.13 + v.trait.y * 31), Hash12(root.yx * 5.37 + v.trait.z * 17),
                                Hash12(root * 3.71 + v.trait.z * 53), Hash12(root.yx * 9.17 + v.trait.y * 11));
            root += (own.xy - .5) * .34;
            // Grass grows in tufts. A blade is drawn to the heart of its own
            // and leans away from it.
            const float bunch = .31;
            float2 cell = floor(root / bunch);
            float3 kin = float3(Hash12(cell + .5), Hash12(cell.yx * 1.7 + 9.1), Hash12(cell * 2.3 + 4.7));
            float2 heart = (cell + .5 + (kin.xy - .5) * .7) * bunch, out_ = root - heart;
            // One reading decides for the whole tuft what it is and if it stands.
            float2 at = heart / COVER_METRES;
            float4 soil = SAMPLE_TEXTURE2D_LOD(_LabFacts, sampler_LabFacts, at, 0);
            float4 sward = SAMPLE_TEXTURE2D_LOD(_LabSward, sampler_LabSward, at, 0);
            sward.y = Shoots(sward.y);
            root = heart + out_ * lerp(.34, .85, kin.z) * lerp(.72, 1, saturate(sward.y * 3));
            [branch] if (OnStone(root))
            {
                o = (BladeVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }
            float4 lay = SAMPLE_TEXTURE2D_LOD(_LabLay, sampler_LabLay, root / COVER_METRES, 0);
            float3 foot = float3(root.x, lay.x + lay.y, root.y), up = normalize(float3(-lay.z, 1, -lay.w));
            float3 look = _WorldSpaceCameraPos - foot;
            float away = length(look);
            look /= away;
            float turf = soil.x, lush = soil.y, tuft = kin.z, tall = sward.y;
            // Bilinear filtering must not replant the polished wheel bands.
            turf *= 1 - Wheel(RoadLane(sward.w), soil.z, .5) * (1 - turf);
            Mottle m = (Mottle)0;
            m.mid = soil.z;

            // What grows here. At the edge of the sod and out on the sand whole
            // tufts stand or fail, never one blade.
            // Beyond the last tussock a few blades stand alone.
            float knot = 0;
            [branch] if (turf > .03 && turf < .97) knot = KnotAt(heart);
            float sod = smoothstep(0, .05, Torn(turf, 1.5 * knot) - .36 - .30 * tuft * (1 - turf)), stray = .045 * smoothstep(.08, .28, turf);
            float meadow = max(stray, lerp(.55, 1, turf) * sod * (.66 + .60 * tuft)) * sward.x;
            float marram = saturate(sward.z * 2 - 1.02), rush = saturate(.98 - sward.z * 2);
            float dune = smoothstep(0, .06, marram - .12 - .50 * (1 - tuft)) * (.62 + .38 * marram) * sward.x;
            float reed = smoothstep(0, .06, rush - .08 - .35 * (1 - tuft)) * (.62 + .38 * rush) * sward.x;
            float all = max(1e-4, meadow + dune + reed), pick = frac(kin.x * 7.31 + kin.y * 3.17 + kin.z * 5.71) * all;
            float isReed = step(pick, reed), isDune = (1 - isReed) * step(pick, reed + dune);
            float standing = StandingAt(away), share = isReed > 0 ? reed : isDune > 0 ? dune : meadow;

            float high = lerp(.055, .56, saturate(tall)) * (.50 + .70 * own.x) * lerp(.50, 1.65, tuft * tuft);
            high = lerp(high, MarramHeight(marram, own.x, soil.z), isDune);
            high = lerp(high, (.62 + .55 * own.x) * (.75 + .4 * kin.x), isReed);
            float broad = lerp(lerp(.0042, .0068, own.w), lerp(.0030, .0070, isReed), max(isReed, isDune));
            // Short grass spreads its blades and closes over the soil, but not
            // where it stands alone on sand. Fewer stand farther off, so each
            // of those covers more.
            broad *= lerp(1.7, 1, saturate(max(max(tall * 3, 1.6 * (1 - turf)), max(isReed, isDune)))) * SpreadAt(away);
            float pixel = _CoverView.x * away;

            // Blades that lose their place sink instead of blinking out.
            float kept = saturate((standing * share - rank) * lerp(14, 45, smoothstep(9, 24, away)));
            half3 bloom = 0;
            if (flower)
            {
                float patchy = Patch(root * .13 + 31) * .62 + Patch(root * .7 + 7) * .38;
                float bed = smoothstep(.50, .72, patchy) * turf * sod * sward.x * smoothstep(.02, .2, sward.y);
                kept = saturate((bed * lerp(1, .33, smoothstep(14, 21, away)) * (1 - smoothstep(26, 42, away)) - rank) * 14);
                high = high * .85 + .07 + .05 * own.x;
                isReed = isDune = 0;
                bloom = FlowerColor(root, own.w);
            }
            high = (high - .035 * _LabLand.x) * kept;
            // Nothing left of it: leave the screen, before the dear part.
            [branch] if (kept <= 0 || high <= 0 || away < .25)
            {
                o = (BladeVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }

            float turn = 6.2831853 * own.y;
            float2 facing = normalize(float2(sin(turn), cos(turn)) * .75 + out_ / (.3 * bunch) + .01);
            float gust = GustAt(root), limp = saturate(high * 2.4) * lerp(1, .55, max(isReed, isDune));
            float2 lean = facing * (.22 + .74 * own.z) * lerp(1, .40, isReed);
            if (flower) lean *= .3;
            float flutter = sin(_LabWind.w * (6.1 + 3.7 * own.x) + 6.28 * own.w);
            lean += Downwind() * (gust * (.16 + .92 * limp)) + facing.yx * (flutter * .10 * gust * (.3 + limp));
            // Whoever wades through pushes it aside and treads it down.
            float trodden = 0;
            [branch] if (distance(foot, _CoverGather.xyz) < _CoverGather.w)
                for (int k = 0; k < 8; k++)
                {
                    if (_CoverPress[k].w == 0) break;
                    float2 d = root - _CoverPress[k].xz;
                    float near = length(d), push = saturate(1.25 - near / max(.01, _CoverPress[k].w)) * step(abs(foot.y - _CoverPress[k].y), 1.2);
                    lean += d / max(.05, near) * push * 1.5;
                    trodden = max(trodden, push);
                }
            high *= 1 - .45 * trodden;
            lean *= Laden();
            float bow = length(lean);
            lean *= min(1, 1.35 / max(.01, bow));
            bow = min(bow, 1.35);

            float3 along = float3(lean.x, 0, lean.y);
            float s = flower && v.trait.w > .5 ? 1 : t;
            float3 p = foot + up * (high * (s - .36 * bow * s * s)) + along * (high * s * s);
            float3 tangent = normalize(up * (1 - .72 * bow * s) + along * (2 * s) + 1e-4);
            // Turn thin edges a little towards the eye.
            float3 side = float3(facing.y, 0, -facing.x), across = normalize(cross(look, tangent) + 1e-4);
            side = normalize(lerp(side, across * (dot(side, across) < 0 ? -1 : 1), .45));
            // Hay carries a seed head in its last third.
            float hay = saturate(sward.y * 1.4 - .25) * step(own.w, .10 + .22 * (1 - lush)) * (1 - isDune) * (1 - isReed) * (flower ? 0 : 1);
            float taper = lerp((1 - t * t) * (1 - .25 * t), .28 + 1.6 * smoothstep(.45, .8, t) * smoothstep(1.02, .85, t), hay);
            // It leaves the ground on a thin foot, but not marram. The coarse blades of
            // the far meadow are one triangle each, and their foot is all their width.
            taper *= lerp(lerp(.38, 1, smoothstep(0, .36, t)), 1, max(isDune, smoothstep(8, 12, away)));
            float half_ = max(broad, pixel * .62) * saturate(kept * 3);
            float3 normal = normalize(cross(side, tangent));
            normal *= dot(normal, look) < 0 ? -1 : 1;

            // Pale at the foot, full in the blade, sunlit at the tip. The mean
            // over a tuft is the colour the turf is painted with.
            half3 ground = MeadowColor(saturate(lush + .34 * (kin.x - .5)), m);
            half3 base = ground * lerp(half3(.92, .95, .80), lerp(half3(1.28, 1.26, 1.10), half3(1.48, 1.44, 1.16), saturate(tall * 3)), t) * (.80 + .40 * own.x) * (.84 + .32 * kin.y);
            half3 dead = half3(.24, .185, .088) * (.65 + .6 * t) * lerp(.62, 1, saturate(tall * 4));
            base = lerp(base, dead, step(1 - (.04 + .28 * (1 - lush)) * lerp(.4, 1, saturate(tall * 3)), own.y) * .85);
            base = lerp(base, half3(.25, .19, .092), hay * smoothstep(.4, .7, t));
            base = lerp(base, lerp(half3(.10, .115, .05), half3(.27, .27, .135), t) * (.75 + .5 * own.w), isDune);
            base = lerp(base, lerp(half3(.035, .060, .018), half3(.115, .135, .045), t) * (.75 + .5 * own.x), isReed);
            // Seen small, pale heads and dead blades lose themselves in the mean
            // colour of the meadow. Otherwise a far bank looks frosted.
            float merged = smoothstep(7, 30, away) * (.85 - .30 * saturate(tall * 1.7) * (1 - lush));
            base = lerp(base, ground * lerp(.86, 1.22, t) * (.86 + .28 * kin.y), merged * (1 - max(isDune, isReed) * .6));
            half through = (.35 + .55 * t) * (1 - .45 * merged);
            if (flower)
            {
                float eyelet = step(v.trait.w, .8) * step(.5, v.trait.w), petal = step(.8, v.trait.w);
                float wide = max(.013 + .012 * own.x, pixel * 1.0) * saturate(kept * 3);
                float round = sided * 3.14159265 + 6.28 * own.y;
                float3 cup = normalize(up + .9 * float3(lean.x, 0, lean.y) + .35 * look);
                float3 u = normalize(cross(cup, float3(.31, .2, .93))), w = cross(cup, u);
                p += petal * wide * (u * cos(round) + w * sin(round) + cup * .35);
                p += (1 - petal) * (1 - eyelet) * side * (sided * max(.0014, pixel * .3) * (t < .5 ? 1 : 0));
                normal = lerp(normal, cup, max(petal, eyelet));
                base = lerp(base, lerp(half3(.50, .30, .03), bloom, petal), max(petal, eyelet));
                through = lerp(through, .45, max(petal, eyelet));
            }
            else
            {
                p += side * (sided * half_ * taper);
                normal = normalize(normal + side * (sided * .55));
            }
            // From afar the meadow answers to the lie of the land.
            normal = normalize(lerp(normal, up, .64 + .20 * smoothstep(4, 24, away)));

            float cover = saturate(share * 1.3) * saturate(high * 5);
            float deep = lerp(1, lerp(.38, 1, saturate(t * 1.3)), cover);
            o.clip = TransformWorldToHClip(p);
            Matter leaf;
            // Snow slides off a single blade. Only a few bent ones bear any.
            leaf.albedo = Laid(base * lerp(1, .74, _LabWet.y), t, Under(bow, foot), .12 + .5 * own.w * own.w);
            leaf.normal = normal;
            leaf.shelter = deep;
            leaf.rough = lerp(.52, .28, _LabWet.y);
            // One leaf is waxy. A bank of them has no edge for the sky to
            // glance off, and seen low it must not turn to frost.
            leaf.shine = .024 * smoothstep(13, 2, away);
            leaf.through = through;
            half4 veil = Air(p);
            o.color = Develop(LeafLight(leaf, p, o.clip, ShadeAt(p) * lerp(1, deep, .75)) * veil.w + veil.rgb);
            return o;
        }

        // Cards of a whole tuft each, close to the eye. The blades stand among
        // them. A tuft roots, bends and fades by the same facts.
        TEXTURE2D_ARRAY(_LabPage);
        SAMPLER(sampler_LabPage);
        #define GRASS_PAGE 7.0

        struct TuftVaryings
        {
            float4 clip : SV_POSITION;
            half4 tint : TEXCOORD0;     // and how far the sheaf has spread here
            half3 light : TEXCOORD1;    // for a leaf of the mean colour
            float2 uv : TEXCOORD2;
            half4 veil : TEXCOORD3;     // Air in front
            float4 sheaf : TEXCOORD4;   // across times spread, rise, blades and draw (negative on marram), lean
        };

        TuftVaryings TuftVertexMain(BladeVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            TuftVaryings o;
            float3 tile = TransformObjectToWorld(float3(0, 0, 0));
            float t = v.position.z, sided = v.position.w * 2 - 1;
            float2 root = tile.xz + v.position.xy * COVER_TILE;
            [branch] if (v.trait.x >= RanksAt(max(0, distance(root, _WorldSpaceCameraPos.xz) - .4)))
            {
                o = (TuftVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }
            float4 own = float4(Hash12(root * 7.13 + v.trait.y * 31), Hash12(root.yx * 5.37 + v.trait.z * 17),
                                Hash12(root * 3.71 + v.trait.z * 53), Hash12(root.yx * 9.17 + v.trait.y * 11));
            root += (own.xy - .5) * .5;
            [branch] if (OnStone(root))
            {
                o = (TuftVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }
            float2 uv = root / COVER_METRES;
            float4 lay = SAMPLE_TEXTURE2D_LOD(_LabLay, sampler_LabLay, uv, 0);
            float4 soil = SAMPLE_TEXTURE2D_LOD(_LabFacts, sampler_LabFacts, uv, 0);
            float4 sward = SAMPLE_TEXTURE2D_LOD(_LabSward, sampler_LabSward, uv, 0);
            sward.y = Shoots(sward.y);
            float3 foot = float3(root.x, lay.x + lay.y, root.y), up = normalize(float3(-lay.z, 1, -lay.w));
            float3 look = _WorldSpaceCameraPos - foot;
            float away = length(look), turf = soil.x, lush = soil.y, tall = sward.y;
            turf *= 1 - Wheel(RoadLane(sward.w), soil.z, .5) * (1 - turf);
            float marram = saturate(sward.z * 2 - 1.02);
            bool isDune = marram > .16 + .5 * own.z;
            // A tuft stands or it does not, but it leaves and comes slowly.
            float knot = 0;
            [branch] if (turf > .03 && turf < .97) knot = KnotAt(root);
            float stands = isDune ? 1 : smoothstep(0, .05, Torn(turf, 1.5 * knot) - .46 - .34 * own.z * (1 - turf));
            float kept = saturate((RanksAt(away) - v.trait.x) * 9) * stands * saturate(sward.x * 2 - .5 * own.w);
            [branch] if (kept <= .02 || away < .3)
            {
                o = (TuftVaryings)0;
                o.clip = float4(0, 0, -9, 1);
                return o;
            }
            // A tuft is a few sheaves out of one heart, each a slice of the
            // picture with a lean, a length and a tone of its own.
            float part = round(v.trait.w * 255);
            float4 sheaf = float4(Hash12(root * 11.3 + part * 7.7), Hash12(root.yx * 6.9 + part * 3.1),
                                  Hash12(root * 4.3 + part * 12.9), Hash12(root.yx * 8.1 + part * 5.3));
            // The outer ones go first, and the last two take their place.
            float apart = smoothstep(5.5, 12.1, away);
            kept *= part > 3.5 ? 1 - smoothstep(2, 5.1, away) : part > 1.5 ? 1 - apart : 1;

            // Seen along its edge a sheaf is a smear. Those across it hide the gap.
            float turn = 6.2831853 * own.y + part * 2.4 + 1.1 * (sheaf.z - .5);
            float2 ahead = float2(sin(turn), cos(turn));
            kept *= smoothstep(.06, .26, abs(dot(ahead, normalize(look.xz + 1e-3))));

            // Green, in seed, bleached or marram: quarters of one page, and the
            // mean colour of each. Dry stalks stand among the green ones, most
            // of all where the sod wears thin.
            float straw = saturate(1 - 2.2 * lush + .5 * (1 - turf)), pick = sheaf.w;
            float2 cell = isDune ? float2(1, 1) : pick < .06 + straw * .5 ? float2(0, 1) : pick > 1 - .5 * saturate(tall * 2 - .5) ? float2(1, 0) : float2(0, 0);
            half3 mean = cell.y > 0 ? (cell.x > 0 ? half3(.148, .136, .078) : half3(.179, .143, .077)) : (cell.x > 0 ? half3(.116, .123, .065) : half3(.058, .094, .032));
            float slice = lerp(.27, .60, apart), across = .14 + sheaf.y * (.72 - slice) + slice * (sheaf.z > .5 ? v.position.w : 1 - v.position.w);
            o.uv = (cell + float2(across, .003 + (isDune ? .985 : .62) * t)) * .5;

            // Most are low, a few shoot up, and they do so in company.
            float company = Hash12(floor(root / 1.7) + 3.3), shoot = own.x * own.x * own.x;
            float runner = MarramHeight(marram, own.w, soil.z);
            float high = (isDune ? runner : lerp(.10, .70, saturate(tall)) * (.55 + .45 * company + .95 * shoot * (.4 + company))) * lerp(.55, 1.22, sheaf.x) * kept;
            // Narrow where it leaves the ground, spread at the tips. Short grass
            // grows in low combs, wide for their height, that close over the soil.
            // A mat of marram has several growing points along a runner.
            float wide = isDune ? high * slice : max(high * slice * 1.25, lerp(.085, .15, apart) * kept);
            float spread = isDune ? lerp(.46 + .38 * sheaf.y + .23 * marram, 1.13 + .47 * sheaf.z, t)
                                  : lerp(lerp(.17, .45, smoothstep(.55, .95, turf)), 1.55, t);
            float broad = wide * spread;
            // A blade is as wide as a blade, however tall the tuft.
            float blades = round(clamp(wide / lerp(.0095, .024, apart), 4, 26));
            o.sheaf = float4(sided * spread, t, (blades + .05 + .9 * sheaf.z) * (isDune ? -1 : 1), 0);
            float3 side = float3(ahead.y, 0, -ahead.x);
            // Seat the offset sheaves on the slope sampled at the root.
            float2 offset = ahead * (high * (isDune ? .12 + .23 * sheaf.w : .10 * sheaf.y));
            foot.xz += offset;
            foot.y += dot(offset, lay.zw);
            float gust = GustAt(root), limp = saturate(high * 2.2);
            float2 lean = ahead * (.10 + .80 * sheaf.x * sheaf.w + .25 * own.z) + Downwind() * (gust * (.10 + .62 * limp))
                        + ahead.yx * (sin(_LabWind.w * (5.1 + 2.7 * own.x) + 6.28 * own.w) * .06 * gust);
            float trodden = 0;
            [branch] if (distance(foot, _CoverGather.xyz) < _CoverGather.w)
                for (int k = 0; k < 8; k++)
                {
                    if (_CoverPress[k].w == 0) break;
                    float2 d = root - _CoverPress[k].xz;
                    float near = length(d), push = saturate(1.25 - near / max(.01, _CoverPress[k].w)) * step(abs(foot.y - _CoverPress[k].y), 1.2);
                    lean += d / max(.05, near) * push * 1.2;
                    trodden = max(trodden, push);
                }
            high *= 1 - .5 * trodden;
            lean *= Laden();
            float bow = min(1.2, length(lean));
            float3 along = float3(lean.x, 0, lean.y), p = foot + up * (high * (t - .30 * bow * t * t) - .012) + along * (high * t * t);
            o.sheaf.w = Under(bow, foot);
            side = normalize(side - up * dot(side, up));
            p += side * (sided * .5 * broad);
            float3 normal = normalize(cross(side, normalize(up + 2 * t * along)));
            normal *= dot(normal, up) < 0 ? -1 : 1;

            Mottle m = (Mottle)0;
            m.mid = soil.z;
            half3 meadow = MeadowColor(saturate(lush + .30 * (own.x - .5)), m);
            // The meadow's own colour, and some of what the picture brings.
            half3 dye = isDune ? lerp(half3(1.02, .90, .68), half3(.62, .86, .72), soil.w)
                               : lerp(1, meadow / mean, cell.x + cell.y > 0 ? .55 : .85);
            half3 tone = lerp(half3(1.20, 1.03, .70), half3(.74, .93, .98), sheaf.y) * (.70 + .34 * own.z + .34 * sheaf.z);
            o.tint = half4(dye * tone * lerp(.52, 1.22, t) * lerp(1, .74, _LabWet.y), spread);
            o.clip = TransformWorldToHClip(p);
            Matter leaf;
            leaf.albedo = max(.012, mean * o.tint.rgb);
            leaf.normal = normalize(lerp(normal, up, .60 + .25 * smoothstep(4, 20, away)));
            leaf.shelter = lerp(.55, 1, saturate(t * 1.4));
            leaf.rough = lerp(.6, .32, _LabWet.y);
            leaf.shine = 0;
            leaf.through = .38 * (1 - .6 * _LabLand.x);
            o.light = LeafLight(leaf, p, o.clip, ShadeAt(foot + up * (high * .7)) * lerp(.60, 1, saturate(t * 1.6))) / leaf.albedo;
            o.veil = Air(p);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Blade"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            AlphaToMask [_Mask]
            HLSLPROGRAM
            #pragma target 3.5
            // CoverView translates each blade tile without changing its axes.
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma multi_compile_local _ _TUFTS
            #pragma vertex CoverVertex
            #pragma fragment CoverFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 BladeFragment(BladeVaryings i) { return half4(i.color, 1); }

            // One row of so many blades, "at" from 0 to 1 across. Each has a point,
            // a length, a width and a tone of its own, and leans as far as it has
            // room. The outer ones are shorter. From afar they are finer than a
            // texel and hide what they do on average.
            half Row(float at, float count, float seed, float high, float grain, float thick, out half tone, out half up)
            {
                float x = at * count, wide = max(grain * count, .02), blade = clamp(floor(x), 0, count - 1), outer = (2 * blade + 1) / count - 1;
                float own = Hash12(float2(blade + .5, seed)), other = Hash12(float2(seed, blade + 9.5));
                up = max(0, high) / (lerp(.45, 1, own) * (1 - .42 * outer * outer));
                float thin = thick * (.8 + .4 * frac(own * 7.3)) * (1 - up * up * sqrt(up));
                float off = x - blade - .5 - (other - .5) * (1 - 2 * max(0, thin)) * .9;
                tone = lerp(.70, 1.26, other);
                return lerp(saturate((thin - abs(off)) / wide + .5), saturate(3.2 * thin - .15), saturate(wide * 1.6 - .5)) * step(up, 1);
            }
            // A sheaf is two such rows, one behind the other and never as many
            // in both, or it would look like a comb. They run straight out of
            // the foot, as across and spread are divided here and not at the
            // corners. The picture gives them their grain.
            half Pointed(float4 sheaf, float spread, out float across, out half tone, out half up)
            {
                float count = max(1, floor(sheaf.z)), at = .5 + .5 * sheaf.x / max(.05, spread), grain = fwidth(at), seed = sheaf.z * 7;
                half dim, far_;
                half front = Row(at, ceil(count * .62), seed, sheaf.y, grain, .36, tone, up);
                half back = Row(at, ceil(count * .50), seed + 3.7, sheaf.y, grain, .34, dim, far_);
                bool behind = back > front;
                tone = behind ? dim * .8 : tone;
                up = behind ? far_ : up;
                across = at * count;
                return max(front, back);
            }

            half4 TuftFragment(TuftVaryings i)
            {
                half4 leaf = SAMPLE_TEXTURE2D_ARRAY(_LabPage, sampler_LabPage, i.uv, GRASS_PAGE);
                float across;
                // The scanned marram already has gaps between leaves.
                // Cut its cropped outside edges back to individual tips.
                float4 row = i.sheaf;
                row.z = abs(row.z);
                half tone, up, cover = Pointed(row, i.tint.w, across, tone, up);
                half plain = saturate((leaf.a - .5) / max(fwidth(leaf.a), .06) + .5);
                if (i.sheaf.z < 0) { cover = min(plain, cover); tone = lerp(1, tone, .35); }
                clip(cover - .02);
                half3 albedo = leaf.rgb * i.tint.rgb * tone;
                [branch] if (_LabLand.x + _LabLand.y > 0)
                {
                    float lump = Patch(float2(across * .42 + 7.3 * i.sheaf.z, i.sheaf.y * 3.1 + i.uv.x * 9));
                    albedo = Laid(albedo, up, i.sheaf.w, lerp(lump, saturate(5 * leaf.g), .5 * _LabLand.y));
                }
                return half4(Develop(albedo * i.light * i.veil.w + i.veil.rgb), cover);
            }

            #if defined(_TUFTS)
                TuftVaryings CoverVertex(BladeVertex v) { return TuftVertexMain(v); }
                half4 CoverFragment(TuftVaryings i) : SV_Target { return TuftFragment(i); }
            #else
                BladeVaryings CoverVertex(BladeVertex v) { return BladeVertexMain(v); }
                half4 CoverFragment(BladeVaryings i) : SV_Target { return BladeFragment(i); }
            #endif
            ENDHLSL
        }
    }
    FallBack Off
}
