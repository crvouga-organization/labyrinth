Shader "Labyrinth/Ground"
{
    // The surveyed land, from the sea bed to the ridge. Each vertex carries
    // what the survey knows. The scans supply the grain.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthSurf.hlsl"
        #include "LabyrinthLand.hlsl"
        TEXTURE2D(_LabSward);       // room, tall, strand, lane: see CoverMap
        SAMPLER(sampler_LabSward);

        // The land is drawn true to a hand's breadth, and the stones of a court
        // lie on the survey itself, as feet do. See HuntMazeFloors.cs. So that
        // the land never comes up through them, it gives way to whatever lies
        // this many metres deeper in the old works, or just beside them.
        float Paved(float3 p)
        {
            float deep = 0;
            for (int i = 0; i < 4; i++)
            {
                float2 court = floor((p.xz + float2((i & 1) * 3 - 1.5, (i >> 1) * 3 - 1.5)) / 12 + .5);
                float4 works = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (court + 32.5) / 64, 0);
                uint area = works.a < .4 ? 0u : (uint)(works.r * 255 + .5) & 15u;
                deep = max(deep, area == 5u || area == 7u || area == 10u ? .12 : area >= 4u && area <= 10u ? .06 : 0);
            }
            return deep;
        }

        struct GroundVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 facts : COLOR;       // wear, bare rock, tilled or bed, family + herb cover
            float4 more : TEXCOORD0;    // depth under still water, sand, litter, moisture
        };

        struct GroundVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half4 facts : TEXCOORD2;
            half4 more : TEXCOORD3;
            half4 bed : TEXCOORD4;      // local stone, intact fraction of the dipping seam
            half4 air : TEXCOORD5;
        };

        GroundVaryings GroundVertexMain(GroundVertex v)
        {
            GroundVaryings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.facts = v.facts;
            o.facts.w = HerbCover(v.facts.w);
            // Decode before interpolation. Only land without grazing or crop
            // can carry a mineral. See DistrictCorner and Reducer.Paint.
            o.bed = 0;
            uint mark = (uint)(v.facts.z * 255 + .5);
            if (v.facts.w * 255 > 7.5 && mark >= 96u && mark < 224u)
            {
                o.facts.z = 0;
                mark -= 96u;
                o.bed = half4(FreshStone(mark >> 4), (mark & 15u) / 15.0);
            }
            o.more = v.more;
            o.air = Air(o.world);
            o.clip = TransformWorldToHClip(o.world);
            float deep = Paved(o.world);
            if (deep > 0)
            {
                // It stays where it is in the picture. Only its depth is that
                // of the same land so much lower, along the same line of sight.
                float3 eye = _WorldSpaceCameraPos - o.world;
                float further = 1 + (deep + .003 * length(eye)) * o.normal.y / max(.6, dot(o.normal, eye));
                o.clip.z += TransformWorldToHClip(_WorldSpaceCameraPos).z * (1 / further - 1);
            }
            return o;
        }

        struct GroundDepth { float4 clip : SV_POSITION; };
        half4 GroundDepthFragment(GroundDepth i) : SV_Target { return 0; }
        ENDHLSL

        Pass
        {
            Name "Ground"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVertexMain
            #pragma fragment GroundFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ LABYRINTH_KEY_ONLY
            #pragma multi_compile_fragment _ LABYRINTH_NO_DEPOSITS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            // The two surfaces that show most at a point. Only these are read.
            // UPRIGHT marks one that stands, and is laid on from the side.
            #define UPRIGHT 32
            struct Pick { float one, two, w1, w2; };
            void Rank(inout Pick k, inout float left, float slice, float share)
            {
                float w = left * share;
                left -= w;
                if (w > k.w1) { k.two = k.one; k.w2 = k.w1; k.one = slice; k.w1 = w; }
                else if (w > k.w2) { k.two = slice; k.w2 = w; }
            }
            // An edge of so much width, eaten into by the grain of the soil.
            float Eroded(float amount, float grain) { return saturate((amount - .5) * 3.2 + .5 + grain * saturate(amount * 5) * saturate((1 - amount) * 5)); }

            // Where a surface lies on its scan, how far that moves from dot to
            // dot, and which way the scan runs over the land.
            struct Way { float2 at, ax, ay; float3 u, v; };
            Way WayOf(float slice, float3 p, float3 dx, float3 dy, float3 n)
            {
                Way w;
                w.at = p.xz; w.ax = dx.xz; w.ay = dy.xz; w.u = float3(1, 0, 0); w.v = float3(0, 0, 1);
                if (slice == SKIN_STRATA)
                {
                    float2x2 r = float2x2(.6, .8, -.8, .6);
                    w.at = mul(r, w.at); w.ax = mul(r, w.ax); w.ay = mul(r, w.ay);
                    w.u = float3(.6, 0, .8); w.v = float3(-.8, 0, .6);
                }
                if (slice >= UPRIGHT)
                {
                    bool across = abs(n.x) > abs(n.z);
                    w.at = across ? p.zy : p.xy; w.ax = across ? dx.zy : dx.xy; w.ay = across ? dy.zy : dy.xy;
                    w.u = across ? float3(0, 0, 1) : float3(1, 0, 0); w.v = float3(0, 1, 0);
                }
                return w;
            }

            // A sampler looks once for each time a dot is longer than wide, up
            // to its limit. "most" lowers that and keeps the area of the dot.
            float4 Seen(Way w, float2 rate, float most)
            {
                float a = dot(w.ax, w.ax), b = dot(w.ay, w.ay);
                float over = sqrt(sqrt(max(a, b) / max(1e-12, min(a, b))) / most);
                float2 grow = over > 1 ? (a > b ? float2(1 / over, over) : float2(over, 1 / over)) : 1;
                return SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, w.at * rate.x, rate.y, w.ax * (rate.x * grow.x), w.ay * (rate.x * grow.y));
            }

            struct Laid { half3 albedo; half height; float3 push; half rough, shelter; };
            // Slope, roughness and hollows. Rock keeps its relief far off, and
            // that of flat land is lost to the grazing eye long before.
            void Grain(inout Laid o, float slice, Way w, float3 rate, float away)
            {
                o.rough = .85; o.shelter = .9; o.push = 0;
                float near = slice >= UPRIGHT ? smoothstep(90, 50, away) : smoothstep(44, 26, away);
                [branch] if (near > 0)
                {
                    float4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, w.at * rate.x, rate.z, w.ax * rate.x, w.ay * rate.x);
                    float2 d = (b.xy * 2 - 1) * (rate.y * near);
                    o.push = w.u * d.x + w.v * d.y;
                    o.rough = lerp(o.rough, b.z, near); o.shelter = lerp(o.shelter, b.w, near);
                }
            }
            // A full unit shades as a 5 cm step. The fringe grows to
            // 22 mm in damp earth, thinner on rock. Only a cut in deep
            // soil exposes the full bank beneath it.
            float RootMat(float bare, float moist, float cut)
            {
                return lerp((.18 + .26 * moist) * (1 - .75 * bare), 1, cut);
            }
            float Relief(float mat, float sod, float rut, float wear, float moist)
            {
                return mat * sod - rut * wear * (.34 + .66 * moist);
            }
            // Rubble fans out from the same exposed slope. Loose grain
            // disturbs its fringe, leaving intact soil and bare scree alone.
            float Gravel(float scree, float grain)
            {
                float fringe = 4 * scree * (1 - scree);
                return smoothstep(.125, .985, scree + .45 * fringe * grain);
            }
            // How much of the exposed face survives as one plate. Where the
            // dipping bed is weak, weathering leaves loose stone instead.
            float Plate(float bare, float slope, float strength, float mottling)
            {
                float sheet = strength + .8 * (bare - .45) + .58 * mottling;
                return smoothstep(.25, .80, sheet) * smoothstep(.005, .030, slope) *
                       smoothstep(.17, .60, bare) * saturate(strength * 5);
            }
            // A blade screens some soil when seen edge on. A grazed plot,
            // beaten lane or place too thin to carry it cannot hide the soil.
            float ScreenedSoil(float turf, float stems, float glance)
            {
                return smoothstep(.32, .045, glance) * smoothstep(.24, .77, turf) * saturate(1.12 * stems);
            }
            // Boot contact changes between .49 and .65 bare stone (GroundFacts).
            // Repeated wheels clear fines off a hard seam and cannot sink
            // into it as they do into soft dirt. No seam on older charts.
            float RoadStone(float bare, float intact, float wear)
            {
                return smoothstep(.49, .65, bare) * smoothstep(.04, .58, intact) * smoothstep(.14, .87, wear);
            }
            // A shallow road cut wears back to its bed first where
            // water can run downhill and wheels have broken the crust.
            float RoadCut(float bare, float steep, float wear, float rut, float patch)
            {
                float ledge = saturate((bare - .19) * 1.48);
                return ledge * (.13 + .50 * saturate(.33 * wear + .58 * steep + .25 * rut + 1.22 * (patch - .63)));
            }
            // Loose fines scatter the sun along a dry lane. Wheels bind
            // some of them into the rut, and soaking binds the rest.
            float RoadRoughness(float rough, float tread, float rut, float soak)
            {
                float powder = tread * (1 - soak) * (.84 - .26 * rut);
                return rough + powder * max(0, .85 - rough);
            }
            half3 Tint(float slice, half3 meadow, half3 dust, float moist, Mottle spots, half3 mineral)
            {
                if (slice >= UPRIGHT) slice -= UPRIGHT;
                if (slice == SKIN_SHINGLE) return dust;
                if (slice == SKIN_STRATA) return mineral;
                return Dye(slice, meadow, moist, spots);
            }
            bool Turfed(float slice) { return slice == SKIN_TURF || slice == UPRIGHT + SKIN_TURF; }

            half4 GroundFragment(GroundVaryings i) : SV_Target
            {
                float3 p = i.world, eye = _WorldSpaceCameraPos - p;
                float away = length(eye);
                eye /= max(1e-3, away);
                float3 n = normalize(i.normal);
                float3 dx = ddx(p), dy = ddy(p);
                float sea = _LabHaze.w, above = p.y - sea;
                float2 flat = p.xz;
                Mottle spots = MottleAt(flat);
                float wide = spots.wide, mid = spots.mid, fine = spots.fine, mottle = spots.all;    // 0..1
                float wear = i.facts.x, bare = i.facts.y, tilled = i.facts.z;
                float sand = i.more.y, litter = i.more.z, moist = i.more.w;
                float under = (i.more.x * 255 - 128) / 64;            // of any still water
                bool marine = above < 6 && sand > .02 || under > 0 && above < .04;
                float drowned = marine || under < 1.9 && above < .05 ? max(under, -above) : under;
                if (above < -.3) drowned = max(drowned, -above);
                // The ice of a brook closes against its bank, and snow lies on both.
                if (_LabLand.w > .5 && !marine) drowned -= .10;
                float slope = 1 - n.y;

                // The sea's reach, moved by the last few waves.
                float4 coast = 0;
                float film = 0, wash = 0;
                float edge = ShoreEdge(sand, above, spots);
                [branch] if (above < 1.7 && above > -1.2)
                {
                    coast = CoastAt(flat);
                    float seconds = _LabWind.w;
                    // The sea now, and the wave the sand still holds.
                    float relief = SandRelief(flat);
                    float2 now = Washed(coast, flat, above, seconds) - relief;
                    if (marine) drowned = max(0, now.x - above);
                    wash = smoothstep(.055, -.02, above - now.y);
                    film = smoothstep(.03, -.01, above - now.x - .012) * (1 - smoothstep(.0, .3, drowned));
                    // Sand just left by a wave still mirrors the sky.
                    film = max(film, .85 * smoothstep(.03, -.05, above - now.y) * (1 - smoothstep(0, .2, drowned)));
                    // A damp band stays above the highest wave.
                    wash = max(wash, .72 * smoothstep(.62, .12, above + .3 * (mid - .5)));
                }

                // The map round the eye knows what stands here and how far off
                // the middle of the path is.
                float margin = 0, rut = 0, stand = 0, sown = 0;
                [branch] if (away < 46)
                {
                    float4 sward = SAMPLE_TEXTURE2D_LOD(_LabSward, sampler_LabSward, flat / COVER_METRES, 0);
                    float lane = RoadLane(sward.w), near = smoothstep(46, 30, away);
                    margin = saturate(3 - lane) * near;
                    rut = Wheel(lane, mid, fine) * near * saturate(wear * 6);
                    wear = max(wear, max(FootWear(sward.w), Boot(sward.y, lane)) * near);
                    // A fitted drill reserves the soil from walking
                    // grass. Keep its distant colour on tilled ground.
                    sown = smoothstep(.55, .8, sward.z) * step(.6, tilled);
                    stand = sward.x * saturate(.35 + 1.6 * Shoots(sward.y)) * near;
                    // Nothing grows under the boards of a library. Trodden earth
                    // lies there, as far as its own court goes and no farther.
                    float4 works = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (floor(flat / 12 + .5) + 32.5) / 64, 0);
                    if (works.a >= .4 && ((uint)(works.r * 255 + .5) & 15u) == 7u) { wear = 1; tilled = litter = moist = sown = stand = 0; }
                }

                // Shares, from the top of the pile down. The grain breaks every
                // edge up, finer the closer one looks.
                // The footprint of one pixel in square metres along its longer
                // side. Looking along a hill it can cross several clumps even
                // close by. Suppress fine grit before the wider knots of sod.
                float span = max(dot(dx.xz, dx.xz), dot(dy.xz, dy.xz));
                float grit = smoothstep(.13*.13, .035*.035, span);
                float knots = smoothstep(.19*.19, .041*.041, span);
                float crumb = away < 40 && grit > 0 ? (SurfacePatch(flat * 6.3 + 11) - .5) * grit * smoothstep(40, 26, away) : 0;
                float grain = ((fine - .5) * 1.1 + crumb * .8) * .9;
                float turf = TurfShare(wear, tilled, litter, edge, slope, TurfLoss(bare, moist), spots);
                float knot = 0;
                [branch] if (away < 45 && knots > 0 && turf > .03 && turf < .97) knot = KnotAt(flat) * knots * smoothstep(45, 32, away);
                // Where the soil is deep, a steep place is a cut of earth and no
                // rock. The turf hangs over its edge in tussocks.
                float deep = smoothstep(.62, .25, bare + .25 * (wide - .5));
                float cut = smoothstep(.22, .36, slope + .10 * (mid - .5) + .10 * (fine - .5)) * deep * (marine ? 0 : 1);
                float sod = Torn(turf, (1.5 + 2.2 * cut) * knot + .62 * crumb + .4 * (fine - .5));
                // It ends in a low step, and the step shows its roots.
                float close = smoothstep(24, 12, away);
                // Measure the lip of a wheel print with the same gradient
                // as the edge of the sod. Damp earth yields up to 5 cm.
                float mat = RootMat(bare, moist, cut);
                half3 mineral = 1;
                float ledge = 0, screeBed = 0, crack = 0, stone = 0;
                [branch] if (i.bed.r > 0 && bare > .16 && slope < .25 && tilled < .2)
                {
                    // Stepped sheets of weathering rock. Long breaks run
                    // across the hill. Shorter joints end at a shelf.
                    float stratum = .76 * p.y + 1.13 * wide + .81 * mid + .097 * fine;
                    float joint = .32 * p.z + .16 * p.x + .79 * wide + 1.1 * mid + .093 * fine;
                    float2 part = frac(float2(joint + .38 * floor(stratum), stratum));
                    float2 side = .5 - abs(part - .5);
                    float gap = min(side.x, side.y) + .073 * (fine - .5) + .035 * crumb;
                    // Cross joints foreshorten with the ground. The main seam
                    // remains visible while one pixel resolves its height.
                    float rim = smoothstep(.26, .05, max(abs(dx.y), abs(dy.y))) * (.55 + .45 * smoothstep(.39, .035, span));
                    float split = smoothstep(.083, .004, gap) * smoothstep(.17, .009, span);
                    split = max(split, .69 * rim * smoothstep(.19, .01, side.y));
                    float grade = smoothstep(.25, .17, slope);
                    float clear = saturate(1 - 5 * tilled - wear - 1.7 * edge) * grade;
                    float mottling = .9 * (mid - .5) + .61 * (wide - .5) + .22 * (fine - .5);
                    ledge = Plate(bare, slope, i.bed.w, mottling) * clear;
                    ledge *= saturate(1.05 + .78 * (mid - .5) + .58 * (wide - .5) - .38 * split);
                    float talus = smoothstep(.16, .57, bare) * smoothstep(.005, .030, slope);
                    screeBed = saturate(talus * clear * (1 - .43 * i.bed.w) * (.91 + .72 * (wide - .5)));
                    float tone = .78 + .81 * (part.y - .5) * rim
                               + .56 * (mid - .5) + .30 * (wide - .5) - .26 * moist;
                    mineral = i.bed.rgb * half3(2.91, 3.31, 3.76) * max(.28, tone);
                    stone = RoadStone(bare, i.bed.w, wear) * saturate(1 - 5 * tilled - 1.7 * edge) * grade;
                    crack = split * max(ledge, .57 * stone);
                }
                float profile = Relief(mat, sod, rut * (1 - stone), wear, moist);
                float2 rise = float2(ddx(profile), ddy(profile));
                float square = dx.x * dy.z - dx.z * dy.x;
                rise = float2(rise.x * dy.z - rise.y * dx.z, rise.y * dx.x - rise.x * dy.x) / (abs(square) < 1e-9 ? 1e-9 : square);
                rise *= .05 * close / max(1, length(rise) * .05);
                float roots = mat * smoothstep(.28, .50, sod) * smoothstep(.92, .58, sod) * smoothstep(60, 20, away) * smoothstep(.10, .30, turf) * saturate(1 - 4 * litter);
                rise *= saturate(1 - 3 * litter);
                float cliff = smoothstep(.24, .42, slope + .20 * (bare - .4) + .12 * (mid - .5)) * (1 - deep * smoothstep(.74, .56, slope));
                float brook = smoothstep(-.18, .10, under + .16 * (mid - .5)) * (marine ? 0 : 1);
                float shore = max(edge, marine ? smoothstep(.2, -.4, above) : 0);
                float damp = smoothstep(.75, .25, above + .5 * (mid - .5));
                float stones = smoothstep(.54, .74, wide * .62 + mid * .38 + 1.6 * (slope - .05)) * smoothstep(-.6, .4, above) * smoothstep(2.4, 1.1, above);
                // Stones weather out where thin soil lies steep. On gentle
                // ground they only show through the turf here and there.
                float steep = smoothstep(.035, .20, slope);
                float scree = smoothstep(.42, 1.05, bare * (.76 + .24 * steep) + .45 * steep + .62 * (wide - .5) + .55 * (mid - .5) + .30 * (fine - .5)) * (1 - wear) * (1 - .62 * cut);
                // Eroded() is 0 up to .1, so what is rarer than that is passed over.
                Pick k; k.one = SKIN_SOIL; k.two = SKIN_SOIL; k.w1 = k.w2 = 0;
                float left = 1, bank = 0, path = 0, loose = 0;
                [branch] if (cliff > .1)
                {
                    float rock = Eroded(cliff, grain);
                    Rank(k, left, UPRIGHT + SKIN_GRANITE, rock * saturate((wide - .42 + .35 * n.y + .4 * (mid - .5)) * 3));
                    Rank(k, left, UPRIGHT + SKIN_CLIFF, rock);
                }
                // Wheels and feet: two worn ruts, a hump between them that
                // keeps its stones, and a loose edge where the sod breaks off.
                [branch] if (wear > .07 || rut > 0)
                {
                    // Wheel contact compresses the soil. Repeated journeys
                    // close the bands first, leaving the crown of a little
                    // used road open to the same sod as its shoulders.
                    path = Eroded(wear * (1.35 + rut * .54), grain);
                    float verge = saturate(4 * path * (1 - path) + smoothstep(.25, .5, wear) * smoothstep(.80, .55, wear));
                    float runoff = steep * moist * margin;
                    loose = saturate(.58 * verge + .4 * runoff + 1.5 * (mid - .62)) * (1 - rut);
                    // Trodden ground hides the step and the roots of what it buried.
                    roots *= 1 - path;
                    rise *= 1 - path * (1 - saturate(4 * rut));
                }
                [branch] if (shore > .02)
                {
                    // Feet and wheels carry sand onto a road. There it thins out over a
                    // metre or two, farther in the ruts, and leaves pebbles behind.
                    float spill = lerp(saturate(shore * 1.9), smoothstep(.05, .95, shore), path), mixed = 4 * spill * (1 - spill) * path;
                    float carried = saturate((spill - .5) * 1.1 + .5 + mixed * (.8 * (mid - .5) + .8 * grain + .22 * rut));
                    float sandy = lerp(Eroded(spill, grain), carried, path) * (1 - sod);
                    bank = shore * stones * (1 - sod);
                    Rank(k, left, SKIN_SHINGLE, max(bank, .75 * mixed * smoothstep(.12, .36, grain)));
                    Rank(k, left, SKIN_RIPPLES, sandy * damp);
                    Rank(k, left, SKIN_SAND, sandy);
                }
                if (brook > .1) Rank(k, left, SKIN_STONES, Eroded(brook, grain));
                float tread = 0;
                [branch] if (path > 0)
                {
                    if (stone > .04) Rank(k, left, SKIN_STRATA, path * stone);
                    Rank(k, left, SKIN_CLIFF, path * RoadCut(bare, steep, wear, rut, mid));
                    tread = left;
                    Rank(k, left, SKIN_SHINGLE, path * Eroded(loose * .8, grain * 1.6));
                    Rank(k, left, SKIN_PATH, path);
                    tread -= left;   // excludes the rock and washed sand already laid down
                }
                if (litter > .05) Rank(k, left, SKIN_LEAVES, Eroded(saturate(1.55 * litter - 1.6 * wear - edge + .35 * (mid - .5)), grain) * smoothstep(.7, .45, slope));
                [branch] if (ledge > .04) Rank(k, left, SKIN_STRATA, ledge);
                scree = max(scree, screeBed);
                Rank(k, left, SKIN_GRAVEL, lerp(Gravel(scree, grain), scree * .8, smoothstep(30, 120, away)));
                float stems = StandingGrass(i.facts.w, tilled, wear, spots);
                float fringe = ScreenedSoil(turf, stems, dot(n, eye));
                Rank(k, left, SKIN_TURF, lerp(sod, 1, fringe));
                Rank(k, left, SKIN_SOIL, 1);
                // On a steep place a scan seen from above would run down in
                // streaks. Whatever lies there is laid on from the side.
                [flatten] if (slope + .08 * (fine - .5) + .10 * crumb > .27)
                {
                    if (k.one < UPRIGHT) k.one += UPRIGHT;
                    if (k.two < UPRIGHT) k.two += UPRIGHT;
                }

                half lush = Lushness(moist - .35 * edge, spots);
                // Each scan keeps its grain and takes the island's own colour.
                // Past the last individual leaves, the same tall clumps
                // break the light. Short pasture and wheel bands stay open.
                float tips = smoothstep(.16, .85, stems * (.30 + 1.4 * fine));
                half3 meadow = MeadowColor(lush, spots);
                // Low stems darken the roots. Only the exposed ends
                // catch full sun and turn straw on a dry bank.
                meadow *= (1 + .65 * (fine - .5) * stems) *
                          lerp(half3(1,1,1), half3(1.92,1.56,1.05), tips * (1 - lush));
                half3 dust = lerp(half3(.86, .72, .56), 1, saturate(bank * 3));
                Way way = WayOf(k.one, p, dx, dy, n);
                float3 rate = _LabSkinRate[(int)k.one % UPRIGHT].xyz;
                // The further off, the more of the wide copy below shows.
                float most = lerp(4, 1, smoothstep(14, 40, away));
                float4 scan = Seen(way, rate.xz, most);
                // Crossed with itself larger and turned, so that no eye finds
                // the repeat from a hill. It is only a tint, so one level for
                // the whole footprint does.
                float2x2 turned = float2x2(.8, .6, -.6, .8);
                float level = .25 * log2(max(1e-12, dot(way.ax, way.ax)) * max(1e-12, dot(way.ay, way.ay))) + log2(1024 * .213 * rate.x);
                float4 broad = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabSkin, sampler_LabSkin, mul(turned, way.at) * (rate.x * .213) + .37, rate.z, max(0, level));
                float blend = .28 + .45 * smoothstep(6, 60, away);
                Laid ground = (Laid)0;
                ground.albedo = lerp(scan.rgb, broad.rgb, blend) * Tint(k.one, meadow, dust, moist, spots, mineral);
                ground.height = lerp(scan.a, broad.a, blend * .6);
                Grain(ground, k.one, way, rate, away);
                float sward = Turfed(k.one) ? 1 : 0;
                // The higher grain of the two shows first. Where not even the
                // highest would, the second surface is not looked at.
                float share = (k.w2 / (k.w1 + k.w2) - .5) * 1.7 + .5, lift = 1.6 * smoothstep(.03, .3, k.w2);
                [branch] if (k.w2 > .04 && share + lift * (.9 - ground.height) > .04)
                {
                    way = WayOf(k.two, p, dx, dy, n);
                    rate = _LabSkinRate[(int)k.two % UPRIGHT].xyz;
                    scan = Seen(way, rate.xz, min(2, most));
                    float w = saturate(share + lift * (scan.a - ground.height)) * smoothstep(.04, .12, k.w2);
                    [branch] if (w > .02)
                    {
                        Laid over = (Laid)0;
                        Grain(over, k.two, way, rate, away);
                        ground.albedo = lerp(ground.albedo, scan.rgb * Tint(k.two, meadow, dust, moist, spots, mineral), w);
                        ground.height = lerp(ground.height, scan.a, w);
                        ground.push = lerp(ground.push, over.push, w);
                        ground.rough = lerp(ground.rough, over.rough, w);
                        ground.shelter = lerp(ground.shelter, over.shelter, w);
                        sward = lerp(sward, Turfed(k.two) ? 1 : 0, w);
                    }
                }
                // A cut shows the layers the soil was laid down in, faintly.
                [branch] if (cut > 0) ground.albedo *= lerp(1, half3(1.08, .98, .84) * (1 + .16 * sin(p.y * 8.5 + 5 * mid) + .09 * sin(p.y * 23 + 9 * fine)), cut * (1 - sward));
                // Past the last tuft a field keeps the colour of its crop, in
                // the same strips and with the same thin places.
                [branch] if (tilled > .6 && away > 7)
                {
                    float crop = smoothstep(.6, 1, tilled) * (1 - path) * smoothstep(7, 15, away) * saturate(sown + smoothstep(38, 46, away));
                    crop *= .62 + .38 * smoothstep(.25, .7, fine);
                    ground.albedo = lerp(ground.albedo, half3(.235, .190, .062) * (.62 + .75 * mid), crop);
                    ground.rough = lerp(ground.rough, .9, crop);
                    sward = max(sward, crop);
                }
                // The foot of the grass stands in the shade of its own blades.
                float foot = sward * max(stand, .84 * stems);
                ground.albedo *= lerp(1, .62, foot);
                ground.shelter *= lerp(1, .55, foot);
                ground.push *= 1 - .6 * sward;
                ground.albedo *= lerp(1, half3(.50, .43, .36), roots * .8);
                ground.shelter *= 1 - .35 * roots;
                ground.push -= float3(rise.x, 0, rise.y);
                float seam = crack * (1 - sward);
                ground.shelter *= 1 - .80 * seam;
                ground.albedo *= 1 - .83 * seam;
                // The line of the last high water: weed ground small and bark,
                // a dark thread between the heaps and a mat round them that
                // comes apart into flecks.
                [branch] if (marine && abs(above - .70) < .35)
                {
                    float line_ = abs(TideMark(flat, above, sqrt(max(0, 1 - n.y * n.y)) / max(.2, n.y)) + .5 * crumb), heap = HeapAt(flat);
                    float fleck = away < 25 ? SurfacePatch(flat * 23 + 3) - .5 : 0;
                    float strewn = smoothstep(.14 + .55 * heap, .04, line_) * (.30 + .85 * heap);
                    strewn = saturate((strewn + .7 * crumb + 1.1 * fleck - .36) * 3.4) * smoothstep(0, .08, strewn) * (1 - sod);
                    ground.albedo = lerp(ground.albedo, half3(.050, .036, .019) * (.6 + 1.2 * ground.height), .9 * strewn);
                    ground.rough = lerp(ground.rough, .55, strewn);
                }
                // Moisture darkens the packed wheel bands first.
                float packed = rut * tread;
                ground.albedo *= 1 - (.23 + .19 * moist) * packed;
                ground.push *= 1 - .5 * packed;
                float3 bumped = ground.push;

                // Water darkens a surface by filling it, and makes it shine. It
                // runs off leaves: turf darkens as little as the blades on it.
                float soak = saturate(max(wash, max(smoothstep(-.32, .04, under), _LabWet.y * saturate(.4 + n.y))));
                float pool = saturate(film + _LabWet.y * smoothstep(.62, .3, ground.height + .3 * (mid - .5)) * smoothstep(.93, .985, n.y) * .9);
                float mud = tread * smoothstep(.46, .82, moist) * (1 - steep) * margin;
                soak = max(soak, .6 * mud);
                pool = max(pool, _LabWet.y * mud * rut);
                float gone = saturate(drowned * 6);
                ground.albedo *= lerp(1, lerp(.46 + .16 * ground.albedo, .74, sward), soak);
                ground.rough = RoadRoughness(ground.rough, tread, rut, soak);
                ground.rough *= 1 - .35 * stone * rut;
                ground.rough = lerp(ground.rough, .30 + .25 * ground.rough, soak * (1 - gone));
                pool *= 1 - .8 * sward;
                ground.rough = lerp(ground.rough, .05, pool * (1 - gone));
                bumped *= (1 - .9 * pool) * (1 - .35 * soak);
                float3 facing = normalize(n + bumped - n * dot(bumped, n));

                Matter m;
                m.albedo = ground.albedo;
                m.rough = ground.rough;
                m.normal = facing;
                half cover = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, flat * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
                float shelter = 1 - cover * .62;
                _Hidden = .5 * smoothstep(.10, .60, cover);
                m.shelter = ground.shelter * shelter;
                _Beside = Beside(p);
                // Between blades there is mostly shade to reflect.
                m.shine = lerp(.035 * (1 - .92 * sward), .022, soak * (1 - .6 * sward));
                m.through = 0;
                half shade = KeyShade(p, n, 0);
                half3 color;
                [branch] if (drowned > .02)
                {
                    // Seen and lit through water: both paths cost light.
                    float murk = marine ? saturate(.25 - .02 * drowned) : .55;
                    float path = drowned * (1 / max(.3, abs(_LabSun.y))) ;
                    float look = marine ? WaterLook(drowned, eye.y) : drowned / max(.28, eye.y);
                    m.shine = 0;
                    half focus = Caustic(flat + _LabSun.xz * drowned, _LabWind.w, dx.xz, dy.xz);
                    half3 dance = 1 + (focus * 3.2 - .75) * saturate(drowned * 2.2) * exp(-.22 * drowned);
                    half3 key = _LabKey.rgb * shade * saturate(dot(facing, _LabSun.xyz)) * dance * WaterClear(path, murk) * .92;
                    half3 all = AmbientLight(facing, m.shelter) * WaterClear(drowned * 1.2, murk);
                    color = m.albedo * (key + all) * WaterClear(look, murk);
                    color += LampLight(p, i.clip, facing, m.albedo) * WaterClear(look, murk);
                }
                else
                {
                    // A buried track retains its shape. Only sustained pressure
                    // keeps windblown snow off the lane. The sea sweeps the beach.
                    _Swept = saturate(max(1.4 * wash, wear * max(.55 * path + .30 * rut, .35 * margin)));
                    // Ash is lighter than snow, and wheels and wind carry it off.
                    _Swept = max(_Swept, .80 * path * saturate(2 * _LabLand.y));
                    // Snow drifts against the ice of a brook and rounds its bank.
                    if (_LabLand.w > .5 && !marine) m.normal = normalize(m.normal + float3(0, 2.2 * smoothstep(-.55, -.25, under) * (1 - path), 0));
                    color = Shine(m, eye, shade) + LampLight(p, i.clip, facing, m.albedo);
                }
                return half4(Develop(Through(color, p, i.air)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            // Cancel URP's constant depth unit. Keep the light's slope bias.
            Offset 0, -1
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundCast
            #pragma fragment GroundDepthFragment
            float3 _LightDirection;
            GroundDepth GroundCast(GroundVertex v)
            {
                GroundDepth o;
                float3 p = TransformObjectToWorld(v.position.xyz), n = TransformObjectToWorldNormal(v.normal);
                p.y -= Paved(p);
                o.clip = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.clip.z = min(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    o.clip.z = max(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
