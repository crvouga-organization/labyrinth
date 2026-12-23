Shader "Labyrinth/Sea"
{
    // Open water and surf. A grid that follows the eye, raised by the same
    // waves the authority floats boats on, laid over the real bed.
    Properties { [HideInInspector] _LabGrid ("Grid", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-100" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSurf.hlsl"
        TEXTURE2D(_LabShelter);         // sky lost under walls, roofs and crowns
        SAMPLER(sampler_LabShelter);

        struct SeaVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            // What changes slowly over a cell is worked out at its corners.
            float4 still : TEXCOORD1;   // where this water rests, seconds later per metre along x and z
            float4 facts : TEXCOORD2;   // cycles of the swell, depth, share of the swell, height of the bed
            float4 wave : TEXCOORD3;    // tall, high, sharp, lean
            float4 surf : TEXCOORD4;    // pitch, broken, patches of old foam, how far the drawn bed is out of reach
            float4 wind : TEXCOORD5;    // the longest wind waves: slope along and across the wind, folding crests. Gusts
            float4 air : TEXCOORD6;     // light the haze adds, share that comes through it
            float4 lamps : TEXCOORD7;   // what lamps throw on a white surface, share of the key light
            float2 bank : TEXCOORD8;    // rise of the land that stands in what this water mirrors, share seen through the haze
        };

        // How steeply the land rises beyond this water, with the houses and
        // trees on it, and what the haze leaves of it. The sea mirrors that
        // land and not the sky behind it. Metres to the shore come first.
        float2 LandRise(float2 p, float2 to, float shore)
        {
            float top = 0, far = 0, run = max(3, .6 * shore);
            for (int k = 0; k < 8; k++)
            {
                float2 q = p + to * run;
                // Crowns and roofs stand about so far over the ground.
                float high = GroundAt(q);
                if (high > .2) high += 11 * SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, q * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
                if (high > top * run) { top = high / run; far = run; }
                run *= 1.65;
            }
            // The same air as before the eye: clear at first, except in rain.
            far *= lerp(far * far / (far * far + 32400), 1, _LabWet.x);
            return float2(top, exp(-_LabHaze.x * far));
        }

        // Where a corner lies in the picture, as LampLight asks for it.
        float4 OnScreen(float4 clip)
        {
            float2 at = clamp(clip.xy / max(.01, clip.w) * .5 + .5, 0, .999);
            #ifndef LABYRINTH_STUDIO
            at *= GetScaledScreenParams().xy;
            #endif
            return float4(at, 0, 1);
        }

        // Height of a crest and how far it is thrown ahead of its foot.
        float2 Crested(Wave w, float part, float depth, float open, float throwing, float land, float thick)
        {
            float crest = SwellCrest(part, w.sharp, w.lean);
            float level = SwellLevel(w, part, depth, open, SwellSize(), land, thick);
            float lip = saturate((crest - .30) * 1.43);
            float fling = w.high * (1 - w.wash) * throwing * (.30 * w.lean * crest + .62 * w.pitch * lip * lip);
            return float2(level, fling);
        }

        // The crest itself, and how much it gains in a cycle.
        float2 CrestClimb(float part, float sharp, float lean)
        {
            float a = sharp * (part < 0 ? 1 + 1.7 * lean : 1 - .40 * lean), up, on;
            sincos(3.14159265 * part, up, on);
            float s = a * up, q = 1 / (1 + s * s), m = 1 / (1 + a * a);
            return float2(q * q - m * m, -12.566371 * a * on * s * q * q * q) / (1 - m * m);
        }

        SeaVaryings SeaVertex(float4 position : POSITION)
        {
            SeaVaryings o;
            // x and z in metres from the eye, y the size of the cell there.
            float cell = max(.01, position.y);
            float2 p = position.xz + round(_WorldSpaceCameraPos.xz / (cell * 2)) * (cell * 2);
            float4 coast = CoastAt(p);
            float seconds = _LabWind.w;
            const float reach = 3;
            float2 late = float2(CoastAt(p + float2(reach, 0)).x, CoastAt(p + float2(0, reach)).x) - coast.x;
            late /= reach;
            float slow = max(length(late), 1e-3);
            float2 way = late / slow;
            Wave w = WaveAt(coast, p, seconds);
            float sharp = w.sharp;
            // The lip of a breaker is as thin as a cell, and crosses the rows of
            // the grid at a slant. Corners move up to half a cell along their row,
            // so that one of them or two stand on the lip and the others whole
            // cells from it. The face would run in teeth if they stood now nearer,
            // now further, or if the lip went from one column straight to the next.
            float bend = SwellWander(p.x + way.x, p.y + way.y, seconds) - SwellWander(p.x, p.y, seconds);
            float gain = max(.02, slow / SWELL_PERIOD - bend);
            bool eastward = abs(way.x) > abs(way.y);
            float lead = eastward ? way.x : way.y, cells = w.part / (gain * cell * abs(lead));
            float past = max(0, abs(cells) - .65), stand = floor(past) + saturate(frac(past) * 2.857);
            float pull = (cells - stand * sign(cells)) * cell * abs(lead) * smoothstep(7, 2.5, abs(cells)) * w.lean * (1 - w.wash);
            p += eastward ? float2(pull / lead, 0) : float2(0, pull / lead);
            coast.x += slow * pull;
            w.part -= pull * gain;
            // A crest narrower than the grid would come and go between corners.
            w.sharp = min(w.sharp, max(1.5, .26 * SWELL_PERIOD / (slow * cell * (1 + 1.7 * w.lean))));
            // A wide cell cannot follow the sand closely enough for a thin sheet.
            float land = -coast.y, bed = coast.y < 9 ? GroundAt(p) : land;
            if (cell < 3 && w.wash > 0) land = bed;
            float2 shape = Crested(w, w.part, coast.y, coast.z, saturate(1.35 - .9 * cell), land, SWELL_SHEET + .4 * max(0, cell - .4));
            float4 wind = 0;
            [branch] if (cell < 24) wind = SeaWind(p, seconds, log2(max(1, cell * 128 / TILE_A)));
            float chop = SeaChop(wind, coast) * saturate(1.5 - cell * .12);
            // Tumbling water is lumpy, and the lumps travel with it.
            float2 with = p - SwellHeading() * (seconds * 1.6);
            float lump = sin(with.x * 2.1 + 1.7 * sin(with.y * 1.3)) * sin(with.y * 2.7 + 1.3 * sin(with.x * 1.7 + seconds * 2.3));
            float tumble = w.broken * smoothstep(-.09, -.01, w.part) * exp(-9 * max(0, w.part)) * (1 - w.wash) * saturate(1.6 - cell);
            float h = shape.x + chop + lump * .24 * w.high * tumble;
            // Corners under the sand would cut the edge of the sheet into teeth.
            // As far as it reaches, and a cell further, they stay just over it.
            [branch] if (cell < 3 && w.wash > 0)
                if (.46 * w.tall * SwellRush(w.part) + .03 + .5 * cell > land) h = max(h, land + min(.02 + .06 * cell, .08) * w.wash);
            float2 moved = p + way * shape.y;
            h = SeaKept(moved, h, cell);
            o.still = float4(p, late);
            o.facts = float4(w.order + .5 + w.part, coast.y, coast.z, bed);
            o.wave = float4(w.tall, w.high, sharp, w.lean);
            o.world = float3(moved.x, _LabHaze.w + h, moved.y);
            o.clip = TransformWorldToHClip(o.world);
            o.air = Air(o.world);
            o.lamps = float4(LampLight(o.world, OnScreen(o.clip), float3(0, 1, 0), 1), WaterShade(o.world));
            // Gusts darken the water in patches.
            o.wind = float4(wind.xyw, .80 + .28 * sin(p.x * .017 + 1.9 * sin(p.y * .011 - seconds * .05)) * sin(p.y * .023 - seconds * .09 + 1.3 * sin(p.x * .013)));
            // Nothing holds foam together: the older it is, the more it lies in
            // patches a few metres wide with clear water between.
            float drift = .5 + .5 * sin(p.x * .61 + 1.7 * sin(p.y * .47 + seconds * .09)) * sin(p.y * .71 + 1.9 * sin(p.x * .39 - seconds * .07));
            // The ground is only laid out to three metres of water, and a low
            // look would pass over its end, or on a steep beach meet it far
            // too deep. Light bends down at the surface and meets the bed
            // close by, so there the bed is worked out here.
            float3 look = _WorldSpaceCameraPos - o.world;
            look /= max(1e-3, length(look));
            float sunk = max(smoothstep(-2.0, -2.9, bed), smoothstep(.50, .26, look.y)), under = h - bed;
            [branch] if (sunk < .99 && under > .02)
            {
                float dip = (bed - GroundAt(p - look.xz * (under / max(.1, look.y)))) / under;
                sunk = max(sunk, max(smoothstep(.2, .5, dip), smoothstep(2.2, 2.9, under / max(.1, 1 - dip))));
            }
            o.surf = float4(w.pitch, w.broken, drift, sunk);
            // The open sea has nothing but sky before it.
            float inshore = smoothstep(110, 70, coast.w) * smoothstep(200, 120, distance(_WorldSpaceCameraPos, o.world));
            o.bank = float2(0, 1);
            [branch] if (inshore > 0)
            {
                o.bank = LandRise(p, -look.xz / max(1e-3, length(look.xz)), abs(coast.w));
                o.bank.x *= inshore;
            }
            // The ground is drawn in triangles of its own, some a few
            // centimetres over the true sand. The sheet lies on them as if it
            // stood that much higher, without moving in the picture.
            [branch] if (w.wash > 0)
            {
                float3 eye = _WorldSpaceCameraPos - o.world;
                // Share of the way to the eye. Along it w shrinks to nothing.
                float share = min(.5, (.04 + .04 * min(cell, 3)) * w.wash / max(.08 * length(eye), abs(eye.y)));
                o.clip.z = TransformWorldToHClip(o.world + eye * share).z / (1 - share);
            }
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "Sea"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SeaVertex
            #pragma fragment SeaFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 SeaFragment(SeaVaryings i) : SV_Target
            {
                float2 p = i.still.xy;
                float4 coast = float4(0, i.facts.yzw);
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float seconds = _LabWind.w, sea = _LabHaze.w;
                float slow = max(length(i.still.zw), 1e-3);
                float2 way = i.still.zw / slow;
                // Grain is laid along the surface. The front of a wave carries it
                // up, and behind the crest it slides back slowly, or it would be
                // drawn out into threads there.
                Wave w;
                w.order = floor(i.facts.x);
                w.part = i.facts.x - w.order - .5;
                w.tall = i.wave.x;
                w.high = i.wave.y;
                w.lean = i.wave.w;
                w.pitch = i.surf.x;
                w.broken = i.surf.y;
                w.wash = 1 - smoothstep(0, .45, coast.y);
                float2 px = ddx(p), py = ddy(p);
                w.sharp = min(i.wave.z, max(1.5, SWELL_PERIOD / slow / (2 * sqrt(max(dot(px, px), dot(py, py))))));
                float2 climb = CrestClimb(w.part, w.sharp, w.lean);
                float crest = climb.x;
                float2 borne = way * (w.high * (w.part < 0 ? crest : 1 - smoothstep(0, .5, w.part)));
                float2 lie = p - borne;
                // Its lifts jump from one block of pixels to the next, so the size
                // of a pixel is taken from the water at rest.
                float2 dx = px, dy = py;
                float lx = length(dx), ly = length(dy), print = max(lx, ly);
                // A ripple swings what it mirrors through half the sky. One that
                // is only a few pixels wide would turn clouds into dots.
                float small = 3 * min(lx, ly), texel = max(small * .6, print * .5), fine = max(small, print * .95);

                float bed = i.facts.w;
                [branch] if (coast.y < .9) bed = GroundAt(p);
                float deep = i.world.y - sea - bed;

                // The swell. Ahead of a crest is where it arrives later.
                float rise = -w.high * climb.y * slow / SWELL_PERIOD;
                float draw = 1 + rise * (.30 * w.lean + 1.773 * w.pitch * saturate((crest - .30) * 1.43));
                [branch] if (w.wash > 0)
                {
                    // The sheet on the sand is thinner than the grid can follow, so
                    // each pixel finds for itself how deep it is and where it ends.
                    float reach = clamp(print, .05, 3), back = reach * slow / SWELL_PERIOD;
                    float2 ahead = Crested(w, w.part - back, coast.y, coast.z, 1, bed, SWELL_SHEET), behind = Crested(w, w.part + back, coast.y, coast.z, 1, bed, SWELL_SHEET);
                    rise = (ahead.x - behind.x) / (2 * reach);
                    draw = 1 + (ahead.y - behind.y) / (2 * reach);
                    deep = lerp(deep, .5 * (ahead.x + behind.x) - bed - SandRelief(p), w.wash);
                }
                float2 tip = -way * rise;
                float shore = smoothstep(-.002, clamp(1.5 * fwidth(deep), .008, .08), deep);
                bool under = _LabSwell.w > 0;

                // The wind sea, four sizes of it. What a pixel cannot show
                // becomes roughness.
                float calm = saturate(.25 + coast.z) * saturate(.10 + max(0, deep) * .8);
                float4 gain = WindSlopes() * float4(coast.z * saturate(coast.y * .45), calm, saturate(.35 + calm), saturate(.35 + calm));
                float gust = i.wind.w;
                gain.yzw *= float3(gust, gust, gust * gust);
                float2 d = Downwind(), q = float2(dot(lie, d), d.x * lie.y - d.y * lie.x);
                // The corners have read the longest waves, as fine as they stand.
                float4 lod = max(0, log2(float4(max(texel, away * (away > 86 ? .048 : .018)), texel, fine, fine) * 128 / float4(TILE_A, TILE_B, TILE_C, TILE_D)));
                float3 a = i.wind.xyz;
                float2 qb = float2(.87 * q.x - .49 * q.y, .87 * q.y + .49 * q.x);
                float2 b = WindTile(qb + 3.1, TILE_B, seconds, lod.y);
                float2 slope = a.xy * gain.x + float2(.87 * b.x + .49 * b.y, .87 * b.y - .49 * b.x) * gain.y;
                // What is only a few pixels long goes before it is lost in them.
                float2 kept = float2(smoothstep(3.2, 2.2, lod.z), smoothstep(2.6, 1.4, lod.w));
                [branch] if (kept.x > 0)
                {
                    float2 qc = float2(.92 * q.x + .39 * q.y, .92 * q.y - .39 * q.x);
                    float2 c = WindTile(qc, TILE_C, seconds, lod.z);
                    slope += float2(.92 * c.x - .39 * c.y, .92 * c.y + .39 * c.x) * (gain.z * kept.x);
                }
                float2 twinkle = 0;
                [branch] if (kept.y > 0)
                {
                    float2 qd = float2(.97 * q.x - .24 * q.y, .97 * q.y + .24 * q.x);
                    float2 e = WindTile(qd + 1.7, TILE_D, seconds, lod.w);
                    float2 last = float2(.97 * e.x + .24 * e.y, .97 * e.y - .24 * e.x) * (gain.w * kept.y);
                    slope += last;
                    // The smallest of all still glitter.
                    twinkle = last * 3.4;
                }
                slope *= 6.667;
                slope = d * slope.x + float2(-d.y, d.x) * slope.y;
                float drops = Drops();
                [branch] if (drops > .02 && away < 14)
                    slope += RainRings(lie, seconds) * (.55 * smoothstep(14, 6, away));
                float4 lost = saturate((lod - .5) * .24);
                lost.zw = 1 - (1 - lost.zw) * kept;
                float spread = dot(lost, gain * gain) + .0022 + .0005 * _LabWind.z + .010 * drops;

                float3 n = normalize(float3(tip.x - slope.x, draw, tip.y - slope.y));
                float nv = dot(n, eye);
                // A ripple's far side hides behind its near one, and what shows
                // there instead is turned to the eye. It gives way little by
                // little: a sudden stop would draw its outline on the water.
                if (!under)
                {
                    float past = nv - .02, shown = .02 + .5 * (past + sqrt(past * past + min(.02, .6 * dot(slope, slope))));
                    n = normalize(n + eye * (shown - nv));
                    nv = max(.02, dot(n, eye));
                }
                // A surface that turns within one pixel mirrors that much more
                // sky. Kaplanyan 2016 for the measure.
                float3 nx = ddx(n), ny = ddy(n);
                float bend = min(.16, .25 * (dot(nx, nx) + dot(ny, ny)));

                // Foam. A roller tumbles down the broken face. Behind it the
                // foam is left lying, opens into a web and thins to threads,
                // carried up with the crest and drawn back down the beach.
                float often = saturate((SwellSize() * coast.z * 1.12 / max(.05, coast.y) - .82) * 2.2);
                float caps = saturate((_LabWind.z - 5) * .13) * saturate(coast.y * .4);
                [branch] if (caps > 0) caps *= smoothstep(.10, .26, a.z + .75 * WindHeave(qb + 3.1, TILE_B, seconds, lod.y).y * gust);
                float white = 0, heap = 0, churn = 0, close = 0;
                float keen = 3.14159 * w.sharp * (1 + 1.7 * w.lean), face = w.part * keen;
                // A wave that leans over crumbles before it breaks, here more and
                // there less. Foam spills in tongues from its thin top. More lies
                // at its foot and washes ahead over the shallows.
                float crumb = saturate((w.high - .16) * 2.6) * smoothstep(.30, .85, w.lean) * (1 - w.broken) * (1 - w.wash) * (.45 + .75 * i.surf.z);
                float spill = crumb * (face < 0 ? smoothstep(-2.0, -.1, face) : smoothstep(.55, .95, crest));
                float froth = crumb * smoothstep(-.5, -1.5, face) * smoothstep(-5.0, -1.7, face);
                half3 foam = 0;
                [branch] if (often + w.broken + w.pitch + w.wash + caps + spill + froth > .012)
                {
                    float age = max(0, w.part), old = exp(-3 * age), older = exp(-11 * age);
                    float roll = w.broken * smoothstep(-2.6 / keen, -.7 / keen, w.part) * older;
                    float lip = w.pitch * saturate((crest - .72) * 4), drift = i.surf.z;
                    float trail = lerp(w.broken, often, smoothstep(.15, .5, w.part)) * old * smoothstep(-1.2 / keen, 0, w.part);
                    trail = max(trail, often * exp(-3.0 * (w.part + 1)));
                    trail *= lerp(1, .15 + 1.25 * drift, saturate(.25 + 2.2 * (w.part < 0 ? 1 : age)));
                    // The last run up the sand carries a white edge, broad while the
                    // water still pushes up and a thread once it hangs and slides.
                    float up = smoothstep(-.17, -.05, w.part) * (1 - smoothstep(.10, .40, w.part));
                    float push = smoothstep(-.172, -.160, w.part) * (1 - smoothstep(-.02, .12, w.part)) * saturate(w.tall * 2 - .3);
                    float edge = w.wash * smoothstep(lerp(.030, .085, push), .004, deep) * max(.22 + .78 * up, .9 * push);
                    edge = max(edge, push * saturate(w.wash * 1.6) * smoothstep(.12, .60, abs(rise)) * (.42 + .62 * drift));
                    float sheet = saturate(w.wash * 1.4) * lerp(.12, .52, up) * (.45 + .9 * drift) * smoothstep(-.6, .1, w.tall - .2);
                    float amount = saturate(max(max(trail * .92, sheet), max(caps * .85, froth * .58)));
                    [branch] if (amount + roll + lip + edge + spill > .012 && shore > 0)
                    {
                        float2 f = lie - .3 * borne - d * (.05 * seconds);
                        // Drawn out along the way it runs. One frame serves the whole
                        // sea: turned from place to place it would shear.
                        float2 run = SwellHeading(), g = float2(dot(f, run) * .115, (run.x * f.y - run.y * f.x) * .155);
                        float2 g2 = float2(.8 * f.x + .6 * f.y, .8 * f.y - .6 * f.x) * .43;
                        // Seen along the surface it would blur the long way.
                        float at = log2(max(1e-4, min(print, 1.6 * min(lx, ly)) * RIPPLE_SIDE));
                        float4 s = SAMPLE_TEXTURE2D_LOD(_LabRipple, sampler_LabRipple, g, at - 2.75);
                        float4 t = SAMPLE_TEXTURE2D_LOD(_LabRipple, sampler_LabRipple, g2, at - 1.22);
                        close = saturate(1.2 - print * 1.1);
                        float thick = saturate(s.r * .66 + t.r * .44 - .05);
                        float soft = lerp(.30, .10, close) + .12 * froth;
                        // Thick in the middle of a patch, a film along its rim.
                        float heaped = amount * (.55 + .75 * s.b);
                        white = Froth(heaped, thick, soft) * lerp(.34, .94, saturate((thick - 1 + heaped) * 1.6 + .5 * amount));
                        // It spills in lobes, some already at the foot of the face
                        // while others still hang under the crest.
                        float lobe = 1.9 * (s.b - .5) + 1.1 * (t.b - .5) + .5 * (t.r - .5);
                        roll = w.broken * smoothstep(-2.5, -1.1, face + lobe) * older;
                        churn = saturate(roll * 1.35 + lip * 1.2);
                        // Tumbling foam: whole lumps where it is thick, torn into
                        // bubbles and holes where it thins.
                        float torn = .62 * (1 - t.r) + .30 * (1 - s.b) + .16 * (1 - t.g);
                        white = max(white, smoothstep(-.08, .20, churn * 1.02 - torn));
                        // What only crumbles is thin, and has no hard rim.
                        spill *= smoothstep(-1.7, -.2, min(face, 0) + .9 * lobe);
                        float loose = max(spill, .72 * froth * smoothstep(-3.0, -1.6, face + .5 * lobe));
                        white = max(white, .86 * smoothstep(-.24, .34, loose - torn) * saturate(loose * 5));
                        churn = max(churn, .7 * spill);
                        white = max(white, smoothstep(.20, .55, edge * 1.3 - .75 * (1 - thick)));
                        heap = s.b * .55 + t.r * .30 + t.g * .15;
                    }
                }
                // Heaped foam shades itself. Its slope is taken outside of the branches.
                {
                    float2 dh = float2(ddx(heap), ddy(heap));
                    [branch] if (white > 0)
                    {
                        float det = dx.x * dy.y - dx.y * dy.x;
                        float2 bulge = float2(dh.x * dy.y - dh.y * dx.y, dh.y * dx.x - dh.x * dy.x) / (abs(det) < 1e-9 ? 1e-9 : det);
                        bulge = clamp(bulge * (.22 + .5 * churn), -.9, .9) * close;
                        // The face hangs over, so less and less sky reaches down it.
                        float puff = lerp(.86, .46 + .68 * heap, saturate(.35 + churn) * lerp(.5, 1, close)) * (1 - max(.38 * w.broken, .48 * saturate(crumb) * smoothstep(-6, -2.4, face)) * smoothstep(0, -2.4, face));
                        // Foam is many small mirrors, near enough white. The key
                        // light's share waits in w until its shadow is known.
                        float3 fn = normalize(float3(n.x - bulge.x, max(n.y, 0) + .45, n.z - bulge.y));
                        foam = half3(puff, .22 + .78 * saturate(dot(fn, _LabSun.xyz)), fn.y);
                    }
                }

                // Far off the corners know the shadows well enough. Nearer by
                // the ripples tear the edge of a shadow, and what the corners
                // know softens it: no water shows a straight one.
                half shade = i.lamps.w;
                [branch] if (away < 24 && shore > 0)
                    shade = lerp(shade, WaterShade(i.world + float3(slope.x, 0, slope.y) * 2.2), .65 * smoothstep(24, 18, away));
                half3 key = _LabKey.rgb * shade;

                // From below. The whole sky lies in a round window overhead,
                // and past its rim the surface mirrors the deep.
                [branch] if (under)
                {
                    float3 ray = refract(-eye, -n, 1.33), down = reflect(-eye, -n);
                    half3 deep3 = Depths(float3(down.x, -abs(down.y), down.z)) * 1.25, out3 = deep3;
                    if (dot(ray, ray) > .5)
                    {
                        float rim = 1 - saturate(ray.y), lost2 = saturate(.02 + .98 * rim * rim * rim * rim * rim);
                        out3 = lerp(Dome(ray, 2) + key * (30 * pow(saturate(dot(ray, _LabSun.xyz)), 900)), deep3, lost2);
                    }
                    out3 = lerp(out3, _LabUp.rgb * half3(.20, .30, .31), white * .85);
                    return half4(Develop(Through(out3, i.world)), 1);
                }

                half3 seen = 0;
                float cover = 1;
                // Under thick foam nothing of the water shows.
                [branch] if (white < .99 && shore > 0)
                {
                    // Surf stirs up sand.
                    float stir = saturate(often * 1.1) * smoothstep(3, .3, coast.y);
                    // Sky in the surface. Bruneton 2010 for a rough sea far away.
                    spread += bend;
                    float sigma = sqrt(spread);
                    float fresnel = .02 + .98 * pow(saturate(1 - nv), 5 * exp(-2.69 * sigma)) / (1 + 22.7 * sigma * sqrt(sigma));
                    float3 mirror = reflect(-eye, n);
                    // What a steep face mirrors is the beach and the water before it.
                    float low = saturate(-mirror.y * 3.5) * saturate(coast.y * 2.2 - .5);
                    mirror.y = abs(mirror.y) + .9 * sigma * (1 - nv);
                    // Ripples too small to draw blur the clouds even where the water
                    // between larger ones lies flat. Low in the sky clouds lie in
                    // thin bands and the dome has more rows to a degree, so the
                    // same ripples blur over more of them.
                    mirror = normalize(mirror);
                    float blur = max(4 + 6 * sigma, 1 + log2(1 + 260 * sqrt(bend))) - .3 - .6 * log2(clamp(mirror.y, .02, .6));
                    half4 dome = SAMPLE_TEXTURE2D_LOD(_LabDome, sampler_LabDome, DomeUV(mirror), blur - _LabSlide.z);
                    // Clear sky is drawn brighter than it is, for an eye that looks
                    // up. The water mirrors the sky that lights the land.
                    half3 sky = dome.rgb / lerp(1, Opened(mirror.y, _LabSun.w > .5 ? _LabSun.y : -_LabSun.y, _LabSide.w), dome.a);
                    sky = lerp(sky, _LabDown.rgb * lerp(half3(.9, 1.0, .95), half3(1.25, 1.12, .84), stir) + _LabSide.rgb * .10, low);
                    // Across a bay the land stands before the sky. A rough sea
                    // smears its outline.
                    float soft = .035 + .9 * sigma, ridge = i.bank.x / sqrt(1 + i.bank.x * i.bank.x);
                    half land = smoothstep(soft, -soft, mirror.y - ridge) * smoothstep(.02, .09, i.bank.x);
                    // Under a low sun the air before that land glows as bright as the sky.
                    half glare = _LabGlow.w * smoothstep(.2, .8, -dot(normalize(eye.xz + 1e-4), normalize(_LabSun.xz + 1e-4)));
                    land *= 1 - glare;
                    sky = lerp(sky, _LabDown.rgb * half3(.42, .49, .44) * i.bank.y + _LabSide.rgb * (.05 + .55 * (1 - i.bank.y)), land);
                    seen = sky * fresnel;

                    // The sun on ripples. Near the eye they turn into it one by one.
                    float3 h = normalize(_LabSun.xyz + eye);
                    twinkle = d * twinkle.x + float2(-d.y, d.x) * twinkle.y;
                    float keep = kept.y;
                    float3 glint = normalize(n - float3(twinkle.x, 0, twinkle.y) * (1.6 * keep));
                    float rough = lerp(spread, .0016 + .35 * (spread - .0016) + .5 * bend, keep);
                    float nh = saturate(dot(glint, h)), a2 = min(.5, 2 * rough + .0004);
                    float e = nh * nh * (a2 - 1) + 1, rim = 1 - saturate(dot(h, eye)), rim2 = rim * rim;
                    float f0 = .02 + .98 * rim2 * rim2 * rim;
                    seen += key * min(140, a2 / (e * e) * .25 * f0 / max(.14, nv));

                    // Light scattered back out of the body of the water.
                    float look = WaterLook(max(0, deep), eye.y);
                    half3 body = lerp(half3(.0042, .0300, .0440), half3(.0165, .0680, .0640), saturate(1.15 - .11 * coast.y));
                    body = lerp(body, half3(.105, .110, .078), stir * .55);
                    // Its top is thin although it lies nearly flat.
                    float stand = max(saturate((abs(rise) - .10) * 1.9), w.lean * (w.part < 0 ? smoothstep(.55, .90, crest) : smoothstep(.90, 1, crest))) * (1 - w.wash) * saturate(coast.y * 2.2 - .5) * saturate((w.high - .16) * 2.6);
                    // Turquoise is sunlight from high up that has been down to pale
                    // sand. A low sun and the moon leave a wave grey green.
                    half noon = _LabSun.w * saturate(_LabSun.y * 2.2);
                    body = lerp(body, dot(body, half3(.2126, .7152, .0722)) * half3(.86, 1.04, .98), .8 * stand * (1 - noon));
                    // Further down more water stands in the way of that light.
                    half dim = stand * smoothstep(.85, .25, crest);
                    body = lerp(body, dot(body, half3(.2126, .7152, .0722)) * half3(.78, 1.06, 1.02), .5 * dim * noon) * (1 - lerp(.25, .60, noon) * dim);
                    float veil = 1 - exp(-look * lerp(.20, .62, stir));
                    seen += body * (_LabUp.rgb + key * saturate(_LabSun.y) * .9) * (veil * (1 - fresnel));

                    // Through the thin top of a wave the light behind it shows. Down
                    // towards the foot there is more and more water in its way.
                    [branch] if (stand > 0)
                    {
                        float inside = (w.high * (1 - crest) * 2.6 + .10) / max(.25, stand);
                        // Over the last of the beach it is full of sand.
                        half3 lit = exp(-inside * (lerp(float3(2.6, .85, 1.0), float3(1.3, 1.5, 2.2), stir) + 1.3)) * 1.14;
                        half3 tint = lerp(half3(.50, .57, .50), half3(.42, .80, .70), noon);
                        // Where it is as thin as a window it keeps the colour of the sun.
                        tint = lerp(tint, half3(.92, .86, .78), (1 - noon) * saturate(1 - 1.5 * inside));
                        tint = lerp(tint, half3(.58, .54, .40), stir);
                        // From above only a high sun gets in, from behind also a low one.
                        float toward = saturate(dot(-eye, normalize(_LabSun.xyz + n * .4)));
                        half3 behind = _LabSide.rgb * (.55 * lerp(.12 + .18 * _LabSun.w, 1, noon)) + key * (.10 * noon + .75 * toward * toward * toward);
                        seen += lit * tint * behind * (stand * lerp(.50, .70, noon) * (1 - fresnel));
                    }
                    cover = 1 - (1 - fresnel) * (1 - veil * .93) * (1 - .75 * stand);

                    float sunk = i.surf.w * smoothstep(.02, .16, deep);
                    [branch] if (sunk > 0)
                    {
                        // Through ten metres of water nobody sees a bed.
                        float reached = smoothstep(14, 8, look);
                        [branch] if (reached > 0)
                        {
                            float murk = saturate(.25 + .02 * bed), dance = 1;
                            // Bent light moves the bed a quarter of its depth for a
                            // whole slope, and a ripple sweeps the look that much on.
                            float bent = .25 * deep;
                            [branch] if (deep < 5 && away < 30)
                                dance += (CausticFast(p + _LabSun.xz * deep - n.xz * bent, seconds, sqrt(length(dx - nx.xz * bent) * length(dy - ny.xz * bent))) * 3.2 - .75) * saturate(deep * 2.2) * exp(-.22 * deep) * smoothstep(30, 20, away);
                            half3 lying = key * saturate(_LabSun.y) * dance * WaterClear(deep / max(.3, abs(_LabSun.y)) + look, murk) + _LabUp.rgb * .985 * WaterClear(deep * 1.2 + look, murk);
                            seen += half3(.23, .185, .125) * lying * ((1 - cover) * sunk * reached);
                        }
                        cover = lerp(cover, 1, sunk);
                    }
                }
                [branch] if (white > 0)
                {
                    float puff = foam.x;
                    foam = lerp(half3(.62, .82, .80), half3(.90, .92, .92), saturate(puff * 2.4 - .9)) * (key * foam.y + lerp(_LabSide.rgb, _LabUp.rgb, foam.z) * .98 + _LabDown.rgb * .118) * puff;
                    seen = lerp(seen, foam, white);
                    cover = lerp(cover, 1, white);
                }
                seen += i.lamps.rgb * lerp(.06, .70, white);

                // On flat sand a slow fade would smear over half a metre.
                half3 color = seen / max(.02, cover) * i.air.w + i.air.rgb;
                cover *= shore;
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
