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

        struct SeaVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float4 still : TEXCOORD1;   // where this water rests, seconds later per metre along x and z
            float4 facts : TEXCOORD2;   // seconds late, depth, share of the swell, metres to the shore
        };

        // Height of a crest and how far it is thrown ahead of its foot.
        float2 Crested(Wave w, float part, float depth, float open, float throwing, float land, float thick)
        {
            float crest = SwellCrest(part, w.sharp, w.lean);
            float level = SwellLevel(w, part, depth, open, SwellSize(), land, thick);
            float lip = saturate((crest - .30) * 1.43);
            float fling = w.high * (1 - w.wash) * throwing * (.30 * w.lean * crest + .62 * w.pitch * lip * lip);
            return float2(level, fling);
        }

        // The four sizes of wind sea and the slope each of them has.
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
            // The lip of a breaker is as thin as a cell. The corners nearest to
            // it in each row stand on it, or it would run in teeth where it
            // crosses the rows at a slant.
            float bend = SwellWander(p.x + way.x, p.y + way.y, seconds) - SwellWander(p.x, p.y, seconds);
            float ahead = w.part / max(.02, slow / SWELL_PERIOD - bend);
            float pull = smoothstep(1.25, .75, abs(ahead) / (cell * max(abs(way.x), abs(way.y)))) * w.lean * (1 - w.wash);
            p += way * (ahead * pull);
            coast.x += slow * ahead * pull;
            w.part *= 1 - pull;
            // A crest narrower than the grid would come and go between corners.
            w.sharp = min(w.sharp, max(1.5, .26 * SWELL_PERIOD / (slow * cell * (1 + 1.7 * w.lean))));
            // A wide cell cannot follow the sand closely enough for a thin sheet.
            float land = -coast.y;
            [branch] if (cell < 3 && w.wash > 0) land = GroundAt(p);
            float2 shape = Crested(w, w.part, coast.y, coast.z, saturate(1.35 - .9 * cell), land, SWELL_SHEET + .4 * max(0, cell - .4));
            float chop = 0;
            [branch] if (cell < 12)
                chop = SeaChop(p, coast, seconds, log2(max(1, cell * 128 / TILE_A))) * saturate(1.5 - cell * .12);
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
            o.still = float4(p, late);
            o.facts = coast;
            o.world = float3(moved.x, _LabHaze.w + h, moved.y);
            o.clip = TransformWorldToHClip(o.world);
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 SeaFragment(SeaVaryings i) : SV_Target
            {
                float2 p = i.still.xy;
                float4 coast = i.facts;
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float seconds = _LabWind.w, sea = _LabHaze.w;
                float slow = max(length(i.still.zw), 1e-3);
                float2 way = i.still.zw / slow;
                // Grain is laid along the surface. The front of a wave carries it
                // up, and behind the crest it slides back slowly, or it would be
                // drawn out into threads there.
                Wave w = WaveAt(coast, p, seconds);
                float2 px = ddx(p), py = ddy(p);
                w.sharp = min(w.sharp, max(1.5, SWELL_PERIOD / slow / (2 * sqrt(max(dot(px, px), dot(py, py))))));
                float crest = SwellCrest(w.part, w.sharp, w.lean);
                float2 borne = way * (w.high * (w.part < 0 ? crest : 1 - smoothstep(0, .5, w.part)));
                float2 lie = p - borne;
                // Its lifts jump from one block of pixels to the next, so the size
                // of a pixel is taken from the water at rest.
                float2 dx = px, dy = py;
                float lx = length(dx), ly = length(dy), print = max(lx, ly);
                // A ripple swings what it mirrors through half the sky. One that
                // is only a few pixels wide would turn clouds into dots.
                float small = 3 * min(lx, ly), texel = max(small * .6, print * .5), fine = max(small, print * .95);
                // Seen along the surface a pixel is a long strip. Two looks at
                // the small ripples cover it without a blur.
                float2 stretch = (lx > ly ? dx : dy) * .25 * saturate(print / max(1e-5, texel) - 1);
                bool twice = dot(stretch, stretch) > 0;

                float bed = -coast.y;
                [branch] if (coast.y < 9) bed = GroundAt(p);
                float deep = i.world.y - sea - bed;

                // The swell. Ahead of a crest is where it arrives later.
                float reach = clamp(print, .05, 3), back = reach * slow / SWELL_PERIOD;
                float2 ahead = Crested(w, w.part - back, coast.y, coast.z, 1, bed, SWELL_SHEET), behind = Crested(w, w.part + back, coast.y, coast.z, 1, bed, SWELL_SHEET);
                float rise = (ahead.x - behind.x) / (2 * reach), draw = 1 + (ahead.y - behind.y) / (2 * reach);
                float2 tip = -way * rise;
                // The sheet on the sand is thinner than the grid can follow, so
                // each pixel finds for itself how deep it is and where it ends.
                [branch] if (w.wash > 0) deep = lerp(deep, .5 * (ahead.x + behind.x) - bed - SandRelief(p), w.wash);

                // The wind sea, four sizes of it. What a pixel cannot show
                // becomes roughness.
                float calm = saturate(.25 + coast.z) * saturate(.10 + max(0, deep) * .8);
                float4 gain = WindSlopes() * float4(coast.z * saturate(coast.y * .45), calm, saturate(.35 + calm), saturate(.35 + calm));
                // Gusts darken the water in patches.
                float gust = .80 + .28 * sin(p.x * .017 + 1.9 * sin(p.y * .011 - seconds * .05)) * sin(p.y * .023 - seconds * .09 + 1.3 * sin(p.x * .013));
                gain.yzw *= float3(gust, gust, gust * gust);
                float2 d = Downwind(), q = float2(dot(lie, d), d.x * lie.y - d.y * lie.x);
                float4 lod = max(0, log2(float4(texel, texel, fine, fine) * 128 / float4(TILE_A, TILE_B, TILE_C, TILE_D)));
                float2 strip = float2(dot(stretch, d), d.x * stretch.y - d.y * stretch.x);
                float4 a = WindTile(q, TILE_A, seconds, lod.x);
                float2 qb = float2(.87 * q.x - .49 * q.y, .87 * q.y + .49 * q.x);
                float4 b = WindTile(qb + 3.1, TILE_B, seconds, lod.y);
                float2 slope = a.xy * gain.x + float2(.87 * b.x + .49 * b.y, .87 * b.y - .49 * b.x) * gain.y;
                [branch] if (lod.z < 5)
                {
                    float2 qc = float2(.92 * q.x + .39 * q.y, .92 * q.y - .39 * q.x);
                    float2 sc = float2(.92 * strip.x + .39 * strip.y, .92 * strip.y - .39 * strip.x);
                    float4 c = WindTile(qc + sc, TILE_C, seconds, lod.z);
                    [branch] if (twice) c = .5 * (c + WindTile(qc - sc, TILE_C, seconds, lod.z));
                    slope += float2(.92 * c.x - .39 * c.y, .92 * c.y + .39 * c.x) * gain.z;
                }
                float2 twinkle = 0;
                [branch] if (lod.w < 4)
                {
                    float2 qd = float2(.97 * q.x - .24 * q.y, .97 * q.y + .24 * q.x);
                    float2 sd = float2(.97 * strip.x - .24 * strip.y, .97 * strip.y + .24 * strip.x);
                    float4 e = WindTile(qd + sd + 1.7, TILE_D, seconds, lod.w), e2 = e;
                    [branch] if (twice) e2 = WindTile(qd - sd + 1.7, TILE_D, seconds, lod.w);
                    // What the two looks disagree about still glitters.
                    twinkle = float2(.97 * (e.x - e2.x) + .24 * (e.y - e2.y), .97 * (e.y - e2.y) - .24 * (e.x - e2.x)) * (.5 * 6.667 * gain.w);
                    e = .5 * (e + e2);
                    slope += float2(.97 * e.x + .24 * e.y, .97 * e.y - .24 * e.x) * gain.w;
                }
                slope *= 6.667;
                slope = d * slope.x + float2(-d.y, d.x) * slope.y;
                float drops = Drops();
                [branch] if (drops > .02 && away < 26)
                    slope += RainRings(lie, seconds) * (.55 * smoothstep(26, 8, away));
                float4 lost = saturate((lod - .5) * .24);
                float spread = dot(lost, gain * gain) + .0022 + .0005 * _LabWind.z + .010 * drops;

                float3 n = float3(tip.x - slope.x, draw, tip.y - slope.y);
                n = normalize(n);
                float nv = dot(n, eye);
                bool under = _LabSwell.w > 0;
                // A ripple's far side hides behind its near one, and what shows
                // there instead is turned to the eye. It gives way little by
                // little: a sudden stop would draw its outline on the water.
                if (!under)
                {
                    float past = nv - .02, shown = .02 + .5 * (past + sqrt(past * past + min(.02, .6 * dot(slope, slope))));
                    n = normalize(n + eye * (shown - nv));
                    nv = max(.02, dot(n, eye));
                }

                // Foam. A roller tumbles down the broken face. Behind it the
                // foam is left lying, opens into a web and thins to threads,
                // carried up with the crest and drawn back down the beach.
                float keen = 3.14159 * w.sharp * (1 + 1.7 * w.lean);
                float age = max(0, w.part);
                float often = saturate((SwellSize() * coast.z * 1.12 / max(.05, coast.y) - .82) * 2.2);
                float roll = w.broken * smoothstep(-2.6 / keen, -.7 / keen, w.part) * exp(-11 * age);
                float lip = w.pitch * saturate((crest - .72) * 4);
                // Nothing holds it together there: the older it is, the more it
                // lies in patches a few metres wide with clear water between.
                float drift = .5 + .5 * sin(p.x * .61 + 1.7 * sin(p.y * .47 + seconds * .09)) * sin(p.y * .71 + 1.9 * sin(p.x * .39 - seconds * .07));
                float trail = lerp(w.broken, often, smoothstep(.15, .5, w.part)) * exp(-3.0 * age) * smoothstep(-1.2 / keen, 0, w.part);
                trail = max(trail, often * exp(-3.0 * (w.part + 1)));
                trail *= lerp(1, .15 + 1.25 * drift, saturate(.25 + 2.2 * (w.part < 0 ? 1 : age)));
                // The last run up the sand carries a white edge, broad while the
                // water still pushes up and a thread once it hangs and slides.
                float up = smoothstep(-.17, -.05, w.part) * (1 - smoothstep(.10, .40, w.part));
                float push = smoothstep(-.172, -.160, w.part) * (1 - smoothstep(-.02, .12, w.part)) * saturate(w.tall * 2 - .3);
                float edge = w.wash * smoothstep(lerp(.030, .085, push), .004, deep) * max(.22 + .78 * up, .9 * push);
                edge = max(edge, push * saturate(w.wash * 1.6) * smoothstep(.12, .60, abs(rise)) * (.42 + .62 * drift));
                float sheet = saturate(w.wash * 1.4) * lerp(.12, .52, up) * (.45 + .9 * drift) * smoothstep(-.6, .1, w.tall - .2);
                float caps = saturate((_LabWind.z - 5) * .13) * smoothstep(.10, .26, a.w + .75 * b.w * gust) * saturate(coast.y * .4);
                float amount = saturate(max(max(trail * .92, sheet), caps * .85));
                float white = 0, thick = .5, bubbles = .5, puff = .8;
                float2 bulge = 0;
                float close = saturate(1.2 - print * 1.1);
                [branch] if (amount + roll + lip + edge > .012)
                {
                    float2 f = lie - .3 * borne - d * (.05 * seconds);
                    // Drawn out along the way it runs. One frame serves the whole
                    // sea: turned from place to place it would shear.
                    float2 run = SwellHeading(), g = float2(dot(f, run) * .115, (run.x * f.y - run.y * f.x) * .155);
                    // Seen along the surface it would blur the long way.
                    float2 fx = dx * min(1, 2.2 * ly / max(lx, 1e-5)), fy = dy * min(1, 2.2 * lx / max(ly, 1e-5));
                    float4 s = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, g, fx * .16, fy * .16);
                    float2 g2 = float2(.8 * f.x + .6 * f.y, .8 * f.y - .6 * f.x) * .43;
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, g2, fx * .43, fy * .43);
                    thick = saturate(s.r * .66 + t.r * .44 - .05);
                    bubbles = t.g;
                    float soft = lerp(.30, .10, close);
                    // Thick in the middle of a patch, a film along its rim.
                    float heaped = amount * (.55 + .75 * s.b);
                    white = Froth(heaped, thick, soft) * lerp(.34, .94, saturate((thick - 1 + heaped) * 1.6 + .5 * amount));
                    // It spills in lobes, some already at the foot of the face
                    // while others still hang under the crest.
                    float lobe = 1.9 * (s.b - .5) + 1.1 * (t.b - .5) + .5 * (t.r - .5);
                    roll = w.broken * smoothstep(-2.5, -1.1, w.part * keen + lobe) * exp(-11 * age);
                    float churn = saturate(roll * 1.35 + lip * 1.2);
                    // Tumbling foam: whole lumps where it is thick, torn into
                    // bubbles and holes where it thins.
                    float torn = .62 * (1 - t.r) + .30 * (1 - s.b) + .16 * (1 - t.g);
                    white = max(white, smoothstep(-.08, .20, churn * 1.02 - torn));
                    white = max(white, smoothstep(.20, .55, edge * 1.3 - .75 * (1 - thick)));
                    // Heaped foam shades itself.
                    float heap = s.b * .55 + t.r * .30 + t.g * .15;
                    float2 dh = float2(ddx(heap), ddy(heap));
                    float det = dx.x * dy.y - dx.y * dy.x;
                    bulge = float2(dh.x * dy.y - dh.y * dx.y, dh.y * dx.x - dh.x * dy.x) / (abs(det) < 1e-9 ? 1e-9 : det);
                    bulge = clamp(bulge * (.22 + .5 * churn), -.9, .9) * close;
                    // The face hangs over, so less and less sky reaches down it.
                    puff = lerp(.86, .46 + .68 * heap, saturate(.35 + churn) * lerp(.5, 1, close)) * (1 - .38 * w.broken * smoothstep(0, -2.4, w.part * keen));
                }

                half shade = 1;
                [branch] if (away < 170) shade = KeyShade(i.world, float3(0, 1, 0));

                // From below. The whole sky lies in a round window overhead,
                // and past its rim the surface mirrors the deep.
                [branch] if (under)
                {
                    float3 ray = refract(-eye, -n, 1.33), back = reflect(-eye, -n);
                    half3 deep3 = Depths(float3(back.x, -abs(back.y), back.z)) * 1.25, out3 = deep3;
                    if (dot(ray, ray) > .5)
                    {
                        float rim = 1 - saturate(ray.y), lost2 = saturate(.02 + .98 * rim * rim * rim * rim * rim);
                        out3 = lerp(Dome(ray, 2) + _LabKey.rgb * shade * (30 * pow(saturate(dot(ray, _LabSun.xyz)), 900)), deep3, lost2);
                    }
                    out3 = lerp(out3, _LabUp.rgb * half3(.20, .30, .31), white * .85);
                    return half4(Develop(Through(out3, i.world)), 1);
                }

                // Surf stirs up sand.
                float stir = saturate(often * 1.1) * smoothstep(3, .3, coast.y);
                // Sky in the surface. Bruneton 2010 for a rough sea far away.
                // A surface that turns within one pixel mirrors that much more
                // sky. Kaplanyan 2016 for the measure.
                float3 nx = ddx(n), ny = ddy(n);
                float bend = min(.16, .25 * (dot(nx, nx) + dot(ny, ny)));
                spread += bend;
                float sigma = sqrt(spread);
                float fresnel = .02 + .98 * pow(1 - nv, 5 * exp(-2.69 * sigma)) / (1 + 22.7 * sigma * sqrt(sigma));
                float3 mirror = reflect(-eye, n);
                // What a steep face mirrors is the beach and the water before it.
                float low = saturate(-mirror.y * 3.5) * saturate(coast.y * 2.2 - .5);
                mirror.y = abs(mirror.y) + .9 * sigma * (1 - nv);
                // Ripples too small to draw blur the clouds even where the water
                // between larger ones lies flat. Low in the sky clouds lie in
                // thin bands and the dome has more rows to a degree, so the
                // same ripples blur over more of them.
                mirror = normalize(mirror);
                half3 sky = Dome(mirror, max(4 + 6 * sigma, 1 + log2(1 + 260 * sqrt(bend))) - .3 - .6 * log2(clamp(mirror.y, .02, .6)));
                sky = lerp(sky, _LabDown.rgb * lerp(half3(.9, 1.0, .95), half3(1.25, 1.12, .84), stir) + _LabSide.rgb * .10, low);
                half3 seen = sky * fresnel;

                // The sun on ripples. Near the eye they turn into it one by one.
                float3 h = normalize(_LabSun.xyz + eye), glint = n;
                twinkle = d * twinkle.x + float2(-d.y, d.x) * twinkle.y;
                float keep = smoothstep(4, 2, lod.w);
                glint = normalize(n - float3(twinkle.x, 0, twinkle.y) * (1.6 * keep));
                float rough = lerp(spread, .0016 + .35 * (spread - .0016) + .5 * bend, keep);
                float nh = saturate(dot(glint, h)), a2 = min(.5, 2 * rough + .0004);
                float e = nh * nh * (a2 - 1) + 1;
                float f0 = .02 + .98 * pow(1 - saturate(dot(h, eye)), 5);
                seen += _LabKey.rgb * shade * min(140, a2 / (e * e) * .25 * f0 / max(.14, nv));

                // Light scattered back out of the body of the water.
                float look = WaterLook(max(0, deep), eye.y);
                half3 fall = AmbientLight(float3(0, 1, 0), 1) + _LabKey.rgb * shade * saturate(_LabSun.y) * .9;
                half3 body = lerp(half3(.0042, .0300, .0440), half3(.0165, .0680, .0640), saturate(1.15 - .11 * coast.y));
                body = lerp(body, half3(.105, .110, .078), stir * .55);
                float veil = 1 - exp(-look * lerp(.20, .62, stir));
                seen += body * fall * (veil * (1 - fresnel));

                // Through a wave that stands up the light behind it shows,
                // green where it is thin.
                // Too thin, and it is as clear as a window.
                float stand = saturate((abs(rise) - .10) * 1.9) * (1 - w.wash) * saturate(coast.y * 2.2 - .5) * saturate((w.high - .16) * 2.6);
                float inside = (w.high * (1 - crest) * 1.7 + .10) / max(.25, stand);
                // Over the last of the beach it is full of sand.
                half3 lit = exp(-inside * lerp(float3(2.6, .85, 1.0), float3(1.3, 1.5, 2.2), stir));
                float toward = pow(saturate(dot(-eye, normalize(_LabSun.xyz + n * .4))), 3);
                half3 behind3 = _LabSide.rgb * .55 + _LabKey.rgb * shade * (.10 + .75 * toward);
                seen += lit * lerp(half3(.42, .80, .70), half3(.58, .54, .40), stir) * behind3 * (stand * .50 * (1 - fresnel));
                float cover = 1 - (1 - fresnel) * (1 - veil * .93) * (1 - .75 * stand);

                // The ground is only laid out to three metres of water, and a low
                // look would pass over its end, or on a steep beach meet it far
                // too deep. Light bends down at the surface and meets the bed
                // close by, so there the bed is worked out here.
                float sunk = max(smoothstep(-2.0, -2.9, bed), smoothstep(.50, .26, eye.y));
                [branch] if (sunk < .99 && deep > .02)
                {
                    float dip = (bed - GroundAt(p - eye.xz * (deep / max(.1, eye.y)))) / deep;
                    sunk = max(sunk, max(smoothstep(.2, .5, dip), smoothstep(2.2, 2.9, deep / max(.1, 1 - dip))));
                }
                sunk *= smoothstep(.02, .16, deep);
                [branch] if (sunk > 0)
                {
                    float murk = saturate(.25 + .02 * bed), dance = 1;
                    // Bent light moves the bed a quarter of its depth for a
                    // whole slope, and a ripple sweeps the look that much on.
                    float bent = .25 * deep;
                    [branch] if (deep < 5 && away < 40 && white < .8)
                        dance += (Caustic(p + _LabSun.xz * deep - n.xz * bent, seconds, dx - nx.xz * bent, dy - ny.xz * bent) * 3.2 - .75) * saturate(deep * 2.2) * exp(-.22 * deep);
                    half3 lying = _LabKey.rgb * shade * saturate(_LabSun.y) * dance * WaterClear(deep / max(.3, abs(_LabSun.y)), murk) + AmbientLight(float3(0, 1, 0), .9) * WaterClear(deep * 1.2, murk);
                    seen = lerp(seen, seen + half3(.23, .185, .125) * lying * WaterClear(look, murk) * (1 - cover), sunk);
                    cover = lerp(cover, 1, sunk);
                }

                // Foam is many small mirrors, near enough white.
                float3 fn = normalize(float3(n.x - bulge.x, max(n.y, 0) + .45, n.z - bulge.y));
                half3 foam = lerp(half3(.62, .82, .80), half3(.90, .92, .92), saturate(puff * 2.4 - .9)) * (_LabKey.rgb * shade * (.22 + .78 * saturate(dot(fn, _LabSun.xyz))) + AmbientLight(fn, .92)) * puff;
                seen = lerp(seen, foam, white);
                cover = lerp(cover, 1, white);
                seen += LampLight(i.world, i.clip, n, .06);

                // On flat sand a slow fade would smear over half a metre.
                float shore = smoothstep(-.002, clamp(1.5 * fwidth(deep), .008, .08), deep);
                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= shore;
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
