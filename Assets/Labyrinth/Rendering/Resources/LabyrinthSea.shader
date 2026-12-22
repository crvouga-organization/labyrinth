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
        float2 Crested(Wave w, float part, float depth, float open, float throwing)
        {
            float crest = SwellCrest(part, w.sharp, w.lean);
            float level = SwellLevel(w, part, depth, open, SwellSize());
            float lip = saturate((crest - .30) * 1.43);
            float fling = w.high * (1 - w.wash) * throwing * (.30 * w.lean * crest + .62 * w.pitch * lip * lip);
            return float2(level, fling);
        }

        // The four sizes of wind sea and the slope each of them has.
        #define TILE_A 47.0
        #define TILE_B 10.3
        #define TILE_C 2.45
        #define TILE_D .59
        #define RISE .0393
        float4 WindSlopes()
        {
            float u = _LabWind.z;
            return float4(.018 + .0072 * u, .030 + .0078 * u, .045 + .0075 * u, .028 + .0105 * u);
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
            // A crest narrower than the grid would come and go between corners.
            w.sharp = min(w.sharp, max(1.5, .26 * SWELL_PERIOD / (slow * cell * (1 + 1.7 * w.lean))));
            float2 shape = Crested(w, w.part, coast.y, coast.z, saturate(1.35 - .9 * cell));
            float calm = coast.z * saturate(coast.y * .45);
            float2 d = Downwind(), q = float2(dot(p, d), d.x * p.y - d.y * p.x);
            float chop = 0;
            [branch] if (cell < 12)
                chop = WindTile(q, TILE_A, seconds, log2(max(1, cell * 128 / TILE_A))).z * (6.667 * RISE * TILE_A) * WindSlopes().x * saturate(1.5 - cell * .12);
            // Tumbling water is lumpy, and the lumps travel with it.
            float2 with = p - way * (seconds * 1.6);
            float lump = sin(with.x * 2.1 + 1.7 * sin(with.y * 1.3)) * sin(with.y * 2.7 + 1.3 * sin(with.x * 1.7 + seconds * 2.3));
            float tumble = w.broken * smoothstep(-.09, -.01, w.part) * exp(-9 * max(0, w.part)) * (1 - w.wash) * saturate(1.6 - cell);
            float h = shape.x + chop * calm + lump * .16 * w.high * tumble;
            float2 moved = p + way * shape.y;
            o.still = float4(p, late);
            o.facts = coast;
            o.world = float3(moved.x, _LabHaze.w + h, moved.y);
            o.clip = TransformWorldToHClip(o.world);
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

            // Rings where drops fall. Slope only.
            float2 RainRings(float2 p, float seconds)
            {
                float2 sum = 0;
                for (int k = 0; k < 2; k++)
                {
                    float2 q = p * (3.1 + 1.3 * k) + k * 7.7, c = floor(q);
                    float a = Hash12(c + k * 31), beat = seconds * 1.6 + a * 9, n = floor(beat), age = beat - n;
                    float2 at = c + .25 + .5 * float2(Hash12(c + n * .37), Hash12(c.yx + n * .73 + 5)), d = q - at;
                    float r = length(d), front = age * .62;
                    float wave = sin((r - front) * 34) * exp(-140 * (r - front) * (r - front)) * (1 - age);
                    sum += d / max(.02, r) * wave;
                }
                return sum;
            }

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
                // Grain is laid along the surface, down the face of a wave too.
                float2 lie = i.world.xz - way * (i.world.y - sea);
                float2 dx = ddx(lie), dy = ddy(lie);
                float lx = length(dx), ly = length(dy), print = max(lx, ly);
                float texel = max(min(lx, ly), print * .62);

                float bed = -coast.y;
                [branch] if (coast.y < 9) bed = GroundAt(p);
                float deep = i.world.y - sea - bed;

                // The swell. Ahead of a crest is where it arrives later.
                Wave w = WaveAt(coast, p, seconds);
                float reach = clamp(print, .05, 3), back = reach * slow / SWELL_PERIOD;
                w.sharp = min(w.sharp, max(1.5, SWELL_PERIOD / slow / (2 * print)));
                float2 ahead = Crested(w, w.part - back, coast.y, coast.z, 1), behind = Crested(w, w.part + back, coast.y, coast.z, 1);
                float rise = (ahead.x - behind.x) / (2 * reach), draw = 1 + (ahead.y - behind.y) / (2 * reach);
                float crest = SwellCrest(w.part, w.sharp, w.lean);
                float2 tip = -way * rise;

                // The wind sea, four sizes of it. What a pixel cannot show
                // becomes roughness.
                float calm = saturate(.25 + coast.z) * saturate(.10 + max(0, deep) * .8);
                float4 gain = WindSlopes() * float4(coast.z * saturate(coast.y * .45), calm, saturate(.35 + calm), saturate(.35 + calm));
                // Gusts darken the water in patches.
                float gust = .80 + .28 * sin(p.x * .017 + 1.9 * sin(p.y * .011 - seconds * .05)) * sin(p.y * .023 - seconds * .09 + 1.3 * sin(p.x * .013));
                gain.yzw *= float3(gust, gust, gust * gust);
                float2 d = Downwind(), q = float2(dot(lie, d), d.x * lie.y - d.y * lie.x);
                float4 lod = max(0, log2(texel * 128 / float4(TILE_A, TILE_B, TILE_C, TILE_D)));
                float4 a = WindTile(q, TILE_A, seconds, lod.x);
                float2 qb = float2(.87 * q.x - .49 * q.y, .87 * q.y + .49 * q.x);
                float4 b = WindTile(qb + 3.1, TILE_B, seconds, lod.y);
                float2 slope = a.xy * gain.x + float2(.87 * b.x + .49 * b.y, .87 * b.y - .49 * b.x) * gain.y;
                [branch] if (lod.z < 5)
                {
                    float2 qc = float2(.92 * q.x + .39 * q.y, .92 * q.y - .39 * q.x);
                    float4 c = WindTile(qc, TILE_C, seconds, lod.z);
                    slope += float2(.92 * c.x - .39 * c.y, .92 * c.y + .39 * c.x) * gain.z;
                }
                [branch] if (lod.w < 4)
                {
                    float2 qd = float2(.97 * q.x - .24 * q.y, .97 * q.y + .24 * q.x);
                    float4 e = WindTile(qd + 1.7, TILE_D, seconds, lod.w);
                    slope += float2(.97 * e.x + .24 * e.y, .97 * e.y - .24 * e.x) * gain.w;
                }
                slope *= 6.667;
                slope = d * slope.x + float2(-d.y, d.x) * slope.y;
                [branch] if (_LabWet.x > .02 && away < 26)
                    slope += RainRings(lie, seconds) * (.55 * _LabWet.x * smoothstep(26, 8, away));
                float4 lost = saturate((lod - .5) * .24);
                float spread = dot(lost, gain * gain) + .0022 + .0005 * _LabWind.z + .010 * _LabWet.x;

                float3 n = float3(tip.x - slope.x, draw, tip.y - slope.y);
                n = normalize(n);
                float nv = dot(n, eye);
                bool under = _LabSwell.w > 0;
                if (nv < .02 && !under) { n = normalize(n + eye * (.04 - nv)); nv = max(.02, dot(n, eye)); }

                // Foam. A roller tumbles down the broken face. Behind it the
                // foam is left lying, opens into a web and thins to threads,
                // carried up with the crest and drawn back down the beach.
                float keen = 3.14159 * w.sharp * (1 + 1.7 * w.lean);
                float age = max(0, w.part);
                float often = saturate((SwellSize() * coast.z * 1.12 / max(.05, coast.y) - .82) * 2.2);
                float roll = w.broken * smoothstep(-2.6 / keen, -.7 / keen, w.part) * exp(-11 * age);
                float lip = w.pitch * saturate((crest - .72) * 4);
                float trail = lerp(w.broken, often, smoothstep(.15, .5, w.part)) * exp(-2.3 * age) * smoothstep(-1.2 / keen, 0, w.part);
                trail = max(trail, often * exp(-2.3 * (w.part + 1)));
                // The last run up the sand carries a white edge.
                float up = smoothstep(-.17, -.05, w.part) * (1 - smoothstep(.10, .40, w.part));
                float edge = w.wash * smoothstep(.038, .004, deep) * (.22 + .78 * up);
                float sheet = saturate(w.wash * 1.4) * lerp(.16, .74, up) * smoothstep(-.6, .1, w.tall - .2);
                float caps = saturate((_LabWind.z - 5) * .13) * smoothstep(.10, .26, a.w + .75 * b.w * gust) * saturate(coast.y * .4);
                float amount = saturate(max(max(trail * .92, sheet), caps * .85));
                float white = 0, thick = .5, bubbles = .5, puff = .8;
                float2 bulge = 0;
                float close = saturate(1.2 - print * 1.1);
                [branch] if (amount + roll + lip + edge > .012)
                {
                    float surge = smoothstep(-.05, .05, w.part) * (1 - smoothstep(.08, .5, w.part));
                    float2 f = lie - way * (2.6 * w.high * surge) - d * (.05 * seconds);
                    // Drawn out along the way it runs.
                    float2 g = float2(dot(f, way) * .115, (way.x * f.y - way.y * f.x) * .155);
                    // Seen along the surface it would blur the long way.
                    float2 fx = dx * min(1, 2.2 * ly / max(lx, 1e-5)), fy = dy * min(1, 2.2 * lx / max(ly, 1e-5));
                    float4 s = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, g, fx * .16, fy * .16);
                    float2 g2 = float2(.8 * f.x + .6 * f.y, .8 * f.y - .6 * f.x) * .43;
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, g2, fx * .43, fy * .43);
                    thick = saturate(s.r * .66 + t.r * .44 - .05);
                    bubbles = t.g;
                    float soft = lerp(.30, .10, close);
                    white = Froth(amount * (.62 + .55 * s.b), thick, soft) * lerp(.55, .92, saturate(amount * 1.6));
                    float churn = saturate(roll * 1.5 + lip * 1.2);
                    // Tumbling foam: whole lumps where it is thick, torn into
                    // bubbles and holes where it thins.
                    float torn = .62 * (1 - t.r) + .30 * (1 - s.b) + .16 * (1 - t.g);
                    white = max(white, smoothstep(-.10, .16, churn * 1.12 - torn));
                    white = max(white, smoothstep(.15, .7, edge * 1.25 - .5 * (1 - thick)));
                    // Heaped foam shades itself.
                    float heap = s.b * .55 + t.r * .30 + t.g * .15;
                    float2 dh = float2(ddx(heap), ddy(heap));
                    float det = dx.x * dy.y - dx.y * dy.x;
                    bulge = float2(dh.x * dy.y - dh.y * dx.y, dh.y * dx.x - dh.x * dy.x) / (abs(det) < 1e-9 ? 1e-9 : det);
                    bulge = clamp(bulge * (.22 + .5 * churn), -.9, .9) * close;
                    puff = lerp(.86, .60 + .52 * heap, saturate(.35 + churn) * lerp(.5, 1, close));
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

                // Sky in the surface. Bruneton 2010 for a rough sea far away.
                float sigma = sqrt(spread);
                float fresnel = .02 + .98 * pow(1 - nv, 5 * exp(-2.69 * sigma)) / (1 + 22.7 * sigma * sqrt(sigma));
                float3 mirror = reflect(-eye, n);
                // What a steep face mirrors is the beach and the water before it.
                float low = saturate(-mirror.y * 3.5) * saturate(coast.y * 2.2 - .5);
                mirror.y = abs(mirror.y) + .9 * sigma * (1 - nv);
                half3 sky = Dome(normalize(mirror), 2 + 9 * sigma);
                sky = lerp(sky, _LabDown.rgb * half3(.9, 1.0, .95) + _LabSide.rgb * .10, low);
                half3 seen = sky * fresnel;

                // The sun on ripples. Ripples a pixel cannot show still turn one
                // by one into the light, so near the eye they twinkle.
                float3 h = normalize(_LabSun.xyz + eye), glint = n;
                float rough = spread;
                [branch] if (lod.w < 6.5 && dot(n, h) > .90 && _LabSun.y > 0)
                {
                    float2 qg = float2(.80 * q.x + .60 * q.y, .80 * q.y - .60 * q.x);
                    float keep = smoothstep(6.5, 3.5, lod.w), finer = max(0, lod.w - 2.2);
                    float2 g3 = WindTile(qg + 4.3, TILE_D, seconds * 1.13, finer).xy;
                    g3 = float2(.80 * g3.x - .60 * g3.y, .80 * g3.y + .60 * g3.x) * (6.667 * keep * sqrt(saturate(lod.w * .5)) * length(gain.zw));
                    g3 = d * g3.x + float2(-d.y, d.x) * g3.y;
                    glint = normalize(n - float3(g3.x, 0, g3.y));
                    rough = lerp(spread, .0016 + .3 * dot(saturate((lod - 2) * .24), gain * gain), keep);
                }
                float nh = saturate(dot(glint, h)), a2 = min(.5, 2 * rough + .0004);
                float e = nh * nh * (a2 - 1) + 1;
                float f0 = .02 + .98 * pow(1 - saturate(dot(h, eye)), 5);
                seen += _LabKey.rgb * shade * min(140, a2 / (e * e) * .25 * f0 / max(.14, nv));

                // Light scattered back out of the body of the water. Surf
                // stirs up sand.
                float stir = saturate(often * 1.1) * smoothstep(3, .3, coast.y);
                float look = max(0, deep) / max(.22, eye.y);
                half3 fall = AmbientLight(float3(0, 1, 0), 1) + _LabKey.rgb * shade * saturate(_LabSun.y) * .9;
                half3 body = lerp(half3(.0042, .0300, .0440), half3(.0165, .0680, .0640), saturate(1.15 - .11 * coast.y));
                body = lerp(body, half3(.105, .110, .078), stir * .55);
                float veil = 1 - exp(-look * lerp(.20, .62, stir));
                seen += body * fall * (veil * (1 - fresnel));

                // Through a wave that stands up the light behind it shows,
                // green where it is thin.
                float stand = saturate((abs(rise) - .10) * 1.9) * (1 - w.wash) * saturate(coast.y * 2.2 - .5);
                float inside = (w.high * (1 - crest) * 1.7 + .10) / max(.25, stand);
                half3 lit = exp(-inside * float3(2.6, .85, 1.0));
                float toward = pow(saturate(dot(-eye, normalize(_LabSun.xyz + n * .4))), 3);
                half3 behind3 = _LabSide.rgb * .55 + _LabKey.rgb * shade * (.10 + .75 * toward);
                seen += lit * half3(.42, .80, .70) * behind3 * (stand * .50 * (1 - fresnel));
                float cover = 1 - (1 - fresnel) * (1 - veil * .93) * (1 - .75 * stand);

                // Foam is many small mirrors, near enough white.
                float3 fn = normalize(float3(n.x - bulge.x, max(n.y, 0) + .45, n.z - bulge.y));
                half3 foam = half3(.88, .91, .92) * (_LabKey.rgb * shade * (.22 + .78 * saturate(dot(fn, _LabSun.xyz))) + AmbientLight(fn, .92)) * puff;
                seen = lerp(seen, foam, white);
                cover = lerp(cover, 1, white);
                seen += LampLight(i.world, i.clip, n, .06);

                float shore = smoothstep(-.004, .028, deep);
                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= shore;
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
