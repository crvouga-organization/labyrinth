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
        TEXTURE2D(_LabWorks);
        SAMPLER(sampler_LabWorks);
        float Paved(float3 p)
        {
            float deep = 0;
            for (int i = 0; i < 4; i++)
            {
                float2 court = floor((p.xz + float2((i & 1) * 3 - 1.5, (i >> 1) * 3 - 1.5)) / 12 + .5);
                float4 works = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (court + 32.5) / 64, 0);
                uint area = works.a < .4 ? 0u : (uint)(works.r * 255 + .5);
                deep = max(deep, area == 5u || area == 10u ? .12 : area >= 4u && area <= 10u ? .06 : 0);
            }
            return deep;
        }

        struct GroundVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 facts : COLOR;       // wear, bare rock, tilled, material
            float4 more : TEXCOORD0;    // depth under still water, sand, litter, moisture
        };

        struct GroundVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half4 facts : TEXCOORD2;
            half4 more : TEXCOORD3;
        };

        GroundVaryings GroundVertexMain(GroundVertex v)
        {
            GroundVaryings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.facts = v.facts;
            o.more = v.more;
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            // The two surfaces that show most at a point. Only these are read.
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

            struct Laid { half3 albedo; half height; float3 push; half rough, shelter; };
            struct Way { float2 flat, fx, fy, side, sx, sy; float3 u; };
            Laid Lay(float slice, Way w, float away)
            {
                float3 rate = _LabSkinRate[(int)slice].xyz;
                bool stands = slice == SKIN_CLIFF || slice == SKIN_GRANITE || slice == SKIN_STRATA;
                float2 at = stands ? w.side : w.flat, ax = stands ? w.sx : w.fx, ay = stands ? w.sy : w.fy;
                float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, at * rate.x, rate.z, ax * rate.x, ay * rate.x);
                Laid o;
                o.albedo = a.rgb; o.height = a.a;
                o.rough = .85; o.shelter = .9; o.push = 0;
                // The grain is too fine to see from further off.
                float near = smoothstep(90, 50, away);
                [branch] if (near > 0)
                {
                    float4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, at * rate.x, rate.z, ax * rate.x, ay * rate.x);
                    float2 d = (b.xy * 2 - 1) * (rate.y * near);
                    o.push = stands ? w.u * d.x + float3(0, d.y, 0) : float3(d.x, 0, d.y);
                    o.rough = lerp(o.rough, b.z, near); o.shelter = lerp(o.shelter, b.w, near);
                }
                return o;
            }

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
                float lane = 9, stand = 0, sown = 0;
                [branch] if (away < 46)
                {
                    float4 sward = SAMPLE_TEXTURE2D_LOD(_LabSward, sampler_LabSward, flat / COVER_METRES, 0);
                    lane = sward.w > .98 ? 9 : sward.w * 2.55;
                    wear = WornAt(wear, lane, spots);
                    sown = smoothstep(.55, .8, sward.z) * step(.05, sward.x);
                    stand = sward.x * saturate(.35 + 1.6 * sward.y) * smoothstep(46, 30, away);
                }

                // Shares, from the top of the pile down. The grain breaks every
                // edge up, finer the closer one looks.
                float crumb = away < 40 ? Patch(flat * 6.3 + 11) - .5 : 0;
                float grain = ((fine - .5) * 1.1 + crumb * .8) * .9;
                float turf = TurfShare(wear, tilled, litter, edge, slope, spots);
                float knot = 0;
                [branch] if (away < 45 && turf > .03 && turf < .97) knot = KnotAt(flat) * smoothstep(45, 32, away);
                float sod = Torn(turf, 1.5 * knot + .9 * crumb + .4 * (fine - .5));
                // It ends in a low step, and the step shows its roots.
                float close = smoothstep(24, 12, away);
                float2 rise = float2(ddx(sod), ddy(sod));
                float square = dx.x * dy.z - dx.z * dy.x;
                rise = float2(rise.x * dy.z - rise.y * dx.z, rise.y * dx.x - rise.x * dy.x) / (abs(square) < 1e-9 ? 1e-9 : square);
                rise *= .05 * close / max(1, length(rise) * .05);
                float roots = smoothstep(.28, .50, sod) * smoothstep(.92, .58, sod) * smoothstep(60, 20, away) * smoothstep(.10, .30, turf) * saturate(1 - 4 * litter);
                rise *= saturate(1 - 3 * litter);
                float cliff = smoothstep(.24, .42, slope + .20 * (bare - .4) + .12 * (mid - .5));
                float brook = smoothstep(-.18, .10, under + .16 * (mid - .5)) * (marine ? 0 : 1);
                float shore = max(edge, marine ? smoothstep(.2, -.4, above) : 0);
                float damp = smoothstep(.75, .25, above + .5 * (mid - .5));
                float stones = smoothstep(.54, .74, wide * .62 + mid * .38 + 1.6 * (slope - .05)) * smoothstep(-.6, .4, above) * smoothstep(2.4, 1.1, above);
                // Wheels and feet: two worn ruts, a hump between them that
                // keeps its stones, and a loose edge where the sod breaks off.
                float rut = lane < 2 ? exp(-14 * (lane - .56 - .10 * (mid - .5)) * (lane - .56 - .10 * (mid - .5))) : 0;
                float path = Eroded(1.35 * wear, grain);
                // Trodden ground hides the step and the roots of what it buried.
                roots *= 1 - path;
                rise *= 1 - path;
                float verge = saturate(4 * path * (1 - path) + smoothstep(.25, .5, wear) * smoothstep(.80, .55, wear));
                float loose = saturate(.75 * verge + (lane < .4 ? .5 - lane : 0) + 1.5 * (mid - .62)) * (1 - rut);
                // Stones weather out where thin soil lies steep. On gentle
                // ground they only show through the turf here and there.
                float steep = smoothstep(.035, .20, slope);
                float scree = smoothstep(.42, 1.05, bare * (.42 + .58 * steep) + .45 * steep + .62 * (wide - .5) + .55 * (mid - .5) + .30 * (fine - .5)) * (1 - wear);
                Pick k; k.one = SKIN_SOIL; k.two = SKIN_SOIL; k.w1 = k.w2 = 0;
                float left = 1;
                float old = saturate((wide - .42 + .35 * n.y + .4 * (mid - .5)) * 3);
                Rank(k, left, SKIN_GRANITE, Eroded(cliff, grain) * old);
                Rank(k, left, SKIN_CLIFF, Eroded(cliff, grain));
                // Feet and wheels carry sand onto a road. There it thins out over a
                // metre or two, farther in the ruts, and leaves pebbles behind.
                float spill = lerp(saturate(shore * 1.9), smoothstep(.05, .95, shore), path), mixed = 4 * spill * (1 - spill) * path;
                float carried = saturate((spill - .5) * 1.1 + .5 + mixed * (.8 * (mid - .5) + .8 * grain + .22 * rut));
                float bank = shore * stones * (1 - sod), sandy = lerp(Eroded(spill, grain), carried, path) * (1 - sod);
                Rank(k, left, SKIN_SHINGLE, max(bank, .75 * mixed * smoothstep(.12, .36, grain)));
                Rank(k, left, SKIN_RIPPLES, sandy * damp);
                Rank(k, left, SKIN_SAND, sandy);
                Rank(k, left, SKIN_STONES, Eroded(brook, grain));
                Rank(k, left, SKIN_SHINGLE, path * Eroded(loose * .8, grain * 1.6));
                Rank(k, left, SKIN_PATH, path);
                Rank(k, left, SKIN_LEAVES, Eroded(saturate(1.55 * litter - 1.6 * wear - edge + .35 * (mid - .5)), grain) * smoothstep(.7, .45, slope));
                Rank(k, left, SKIN_GRAVEL, lerp(Eroded(scree * .9, grain), scree * .8, smoothstep(30, 120, away)));
                Rank(k, left, SKIN_TURF, sod);
                Rank(k, left, SKIN_SOIL, 1);

                bool across = abs(n.x) > abs(n.z);
                Way way;
                way.flat = flat; way.fx = dx.xz; way.fy = dy.xz;
                way.side = across ? p.zy : p.xy; way.sx = across ? dx.zy : dx.xy; way.sy = across ? dy.zy : dy.xy;
                way.u = across ? float3(0, 0, 1) : float3(1, 0, 0);
                Laid ground = Lay(k.one, way, away);
                half lush = Lushness(moist - .35 * edge, spots);
                half3 meadow = MeadowColor(lush, spots);
                // Each scan keeps its grain and takes the island's own colour.
                half3 dye1 = Dye(k.one, meadow, moist, spots), dye2 = Dye(k.two, meadow, moist, spots), dust = lerp(half3(.86, .72, .56), 1, saturate(bank * 3));
                if (k.one == SKIN_SHINGLE) dye1 = dust;
                if (k.two == SKIN_SHINGLE) dye2 = dust;
                // Crossed with itself larger and turned, so that no eye finds
                // the repeat from a hill.
                float2 rate = _LabSkinRate[(int)k.one].xz;
                float2x2 turned = float2x2(.8, .6, -.6, .8);
                bool upright = k.one == SKIN_CLIFF || k.one == SKIN_GRANITE;
                float2 at = upright ? way.side : flat, ax = upright ? way.sx : dx.xz, ay = upright ? way.sy : dy.xz;
                // It is only a tint, so one level for the whole footprint does.
                float level = .25 * log2(max(1e-12, dot(ax, ax)) * max(1e-12, dot(ay, ay))) + log2(1024 * .213 * rate.x);
                float4 broad = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabSkin, sampler_LabSkin, mul(turned, at) * (rate.x * .213) + .37, rate.y, max(0, level));
                float blend = .28 + .45 * smoothstep(6, 60, away);
                ground.albedo = lerp(ground.albedo, broad.rgb, blend) * dye1;
                ground.height = lerp(ground.height, broad.a, blend * .6);
                float sward = k.one == SKIN_TURF ? 1 : 0;
                [branch] if (k.w2 > .03)
                {
                    Laid over = Lay(k.two, way, away);
                    over.albedo *= dye2;
                    // The higher grain of the two shows first.
                    float w = saturate((k.w2 / (k.w1 + k.w2) - .5) * 1.7 + (over.height - ground.height) * 1.6 * smoothstep(.03, .3, k.w2) + .5) * smoothstep(.03, .12, k.w2);
                    ground.albedo = lerp(ground.albedo, over.albedo, w);
                    ground.height = lerp(ground.height, over.height, w);
                    ground.push = lerp(ground.push, over.push, w);
                    ground.rough = lerp(ground.rough, over.rough, w);
                    ground.shelter = lerp(ground.shelter, over.shelter, w);
                    sward = lerp(sward, k.two == SKIN_TURF ? 1 : 0, w);
                }
                // Past the last tuft a field keeps the colour of its crop, in
                // the same strips and with the same thin places.
                float crop = smoothstep(.6, 1, tilled) * (1 - path) * smoothstep(7, 15, away) * saturate(sown + smoothstep(38, 46, away));
                crop *= .62 + .38 * smoothstep(.25, .7, fine);
                ground.albedo = lerp(ground.albedo, half3(.235, .190, .062) * (.62 + .75 * mid), crop);
                ground.rough = lerp(ground.rough, .9, crop);
                sward = max(sward, crop);
                // The foot of the grass stands in the shade of its own blades.
                float foot = sward * stand;
                ground.albedo *= lerp(1, .62, foot);
                ground.shelter *= lerp(1, .55, foot);
                ground.push *= 1 - .6 * sward;
                ground.albedo *= lerp(1, half3(.50, .43, .36), roots * .8);
                ground.shelter *= 1 - .35 * roots;
                ground.push -= float3(rise.x, 0, rise.y);
                // The line of the last high water: weed ground small and bark,
                // a dark thread between the heaps and a mat round them that
                // comes apart into flecks.
                [branch] if (marine && abs(above - .70) < .35)
                {
                    float line_ = abs(TideMark(flat, above, sqrt(max(0, 1 - n.y * n.y)) / max(.2, n.y)) + .5 * crumb), heap = HeapAt(flat);
                    float fleck = away < 25 ? Patch(flat * 23 + 3) - .5 : 0;
                    float strewn = smoothstep(.14 + .55 * heap, .04, line_) * (.30 + .85 * heap);
                    strewn = saturate((strewn + .7 * crumb + 1.1 * fleck - .36) * 3.4) * smoothstep(0, .08, strewn) * (1 - sod);
                    ground.albedo = lerp(ground.albedo, half3(.050, .036, .019) * (.6 + 1.2 * ground.height), .9 * strewn);
                    ground.rough = lerp(ground.rough, .55, strewn);
                }
                // Trodden ruts are smooth and a little darker.
                float packed = rut * path;
                ground.albedo *= 1 - .30 * packed;
                ground.push *= 1 - .5 * packed;
                float3 bumped = ground.push;

                // Water darkens a surface by filling it, and makes it shine. It
                // runs off leaves: turf darkens as little as the blades on it.
                float soak = saturate(max(wash, max(smoothstep(-.32, .04, under), _LabWet.y * saturate(.4 + n.y))));
                float pool = saturate(film + _LabWet.y * smoothstep(.62, .3, ground.height + .3 * (mid - .5)) * smoothstep(.93, .985, n.y) * .9);
                float gone = saturate(drowned * 6);
                ground.albedo *= lerp(1, lerp(.46 + .16 * ground.albedo, .74, sward), soak);
                ground.rough = lerp(ground.rough, .30 + .25 * ground.rough, soak * (1 - gone));
                pool *= 1 - .8 * sward;
                ground.rough = lerp(ground.rough, .05, pool * (1 - gone));
                bumped *= (1 - .9 * pool) * (1 - .35 * soak);
                float3 facing = normalize(n + bumped - n * dot(bumped, n));

                Matter m;
                m.albedo = ground.albedo;
                m.rough = ground.rough;
                m.normal = facing;
                float shelter = 1 - SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, flat * _LabShelterMap.xy + _LabShelterMap.zw, 0).r * .62;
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
                    // The sea licks the beach bare, and carts keep a road half open.
                    _Swept = saturate(max(1.4 * wash, max(.55 * path + .30 * rut, .35 * smoothstep(1.2, .6, lane))));
                    // Snow drifts against the ice of a brook and rounds its bank.
                    if (_LabLand.w > .5 && !marine) m.normal = normalize(m.normal + float3(0, 2.2 * smoothstep(-.55, -.25, under) * (1 - path), 0));
                    color = Shine(m, eye, shade) + LampLight(p, i.clip, facing, m.albedo);
                }
                return half4(Develop(Through(color, p)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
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
