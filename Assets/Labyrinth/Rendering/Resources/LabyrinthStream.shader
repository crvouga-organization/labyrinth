Shader "Labyrinth/Stream"
{
    // Brooks and pools. WaterBrook gives every corner its seconds of travel
    // down the brook, so whatever drifts is a pattern in travel less time and
    // never stretches. The sea draws itself.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-90" }
        Pass
        {
            Name "Stream"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StreamVertex
            #pragma fragment StreamFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "LabyrinthFrame.hlsl"
            #include "LabyrinthSurf.hlsl"

            struct StreamVertexIn
            {
                float4 position : POSITION;
                float4 flow : TEXCOORD0;    // seconds of travel, metres across, depth, m/s
                float4 facts : TEXCOORD1;   // way along x and z, white water, how much is left
                float4 more : TEXCOORD2;    // fall per metre / 2, share to the bank, m/s in the middle / 4, fall of the valley / 2
            };

            struct StreamVaryings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 flow : TEXCOORD1;
                float4 facts : TEXCOORD2;
                float4 more : TEXCOORD3;
            };

            StreamVaryings StreamVertex(StreamVertexIn v)
            {
                StreamVaryings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.flow = v.flow;
                o.facts = float4(v.facts.xy * 2.00787 - 1.00787, v.facts.zw);
                o.more = v.more;
                // Broken water heaves.
                float time = _LabWind.w, x = v.flow.x - time;
                float heave = sin(x * 9.1 + 1.7 * sin(v.flow.y * 3.1 + time)) * sin(v.flow.y * 4.3 + 1.3 * sin(x * 5.3));
                o.world.y += heave * .035 * v.facts.z * saturate(v.flow.z * 4);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            // Waves that run up against the current. Those as fast as the
            // current stand still, the short ones are swept away. Slope, how
            // much of it is too small to see, and where the water draws together.
            float4 Riffle(float phase, float across, float2 rate, float metric, float beat, float texel)
            {
                float lod = max(0, log2(texel * 128 * max(rate.x / metric, rate.y)));
                float3 at = float3(-phase * rate.x, across * rate.y, beat);
                float2 t = SAMPLE_TEXTURE3D_LOD(_LabWaves, sampler_LabWaves, at, lod).xy;
                return float4(-t.x, t.y, saturate((lod - .5) * .24), SAMPLE_TEXTURE3D_LOD(_LabHeaves, sampler_LabHeaves, at, lod).y * 6.667);
            }

            // Ice as Waters.At lets a walker stand on it. Clear and dark where it
            // froze quietly, white where it caught the air of a fall.
            half4 Ice(StreamVaryings i, float3 eye, float away, float4 s, float4 t, float2 dx, float2 dy, float bank, float rim, float ice)
            {
                float2 p = i.world.xz, way = normalize(i.facts.xy + 1e-4);
                float white = i.facts.z, pitch = i.more.x * 2, deep = i.flow.z, print = max(length(dx), length(dy));
                float falls = smoothstep(.20, .8, pitch), rough = saturate(falls + white * .9), close = saturate(1.4 - print * 9);
                // It froze over ripples, and over a fall in long folds.
                float2 folds = float2(p.x * way.y - p.y * way.x, (p.x * way.x + p.y * way.y) * lerp(1, .22, falls));
                float2 r = SAMPLE_TEXTURE3D_LOD(_LabWaves, sampler_LabWaves, float3(folds * .42, .31), max(0, log2(print * 54))).xy;
                float2 bump = (r.x * float2(way.y, -way.x) + r.y * way) * (6.667 * lerp(.045, .34, rough));
                // Cracks run where the caustics draw their nets.
                float crack = smoothstep(.52, .86, SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, p * .21 + .3, dx * .21, dy * .21).a) * close * (1 - rough);
                float milk = saturate(.08 + .62 * rough + .40 * s.b * s.b + .45 * rim + .25 * saturate(.12 - deep) * 8);
                Matter m;
                // The bed still shows through a hand of clear ice.
                m.albedo = lerp(lerp(half3(.052, .070, .066), half3(.016, .046, .056), saturate(deep * 1.6)), half3(.46, .58, .66), milk);
                m.albedo = lerp(m.albedo, half3(.58, .68, .74), crack * .6);
                m.normal = normalize(float3(way.x * pitch * .8 - bump.x, 1, way.y * pitch * .8 - bump.y));
                m.rough = lerp(.12, .42, saturate(milk * .8 + crack * .3));
                m.shelter = 1;
                m.shine = .035;
                m.through = 0;
                // The wind keeps the middle bare and drifts snow against the
                // banks. What the rest of the island wears lies here in tongues.
                float drift = 1.5 * smoothstep(.40, 1, bank) + 1.3 * (t.b * .40 + s.b * .60) - .80 - .5 * rim;
                float snow = smoothstep(.12, .30, drift + .16 * (t.r - .5)) * _LabLand.x * smoothstep(.35, .75, m.normal.y);
                m.albedo = lerp(m.albedo, half3(.74, .78, .84), snow);
                m.normal = normalize(m.normal + float3(0, .8 * snow, 0));
                m.rough = lerp(m.rough, .82, snow);
                _Swept = 1;
                half shade = 1;
                [branch] if (away < 120) shade = KeyShade(i.world, float3(0, 1, 0));
                half3 color = Shine(m, eye, shade) + LampLight(i.world, i.clip, m.normal, m.albedo);
                return half4(Develop(Through(color, i.world)), 1) * ice;
            }

            half4 StreamFragment(StreamVaryings i) : SV_Target
            {
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float2 p = i.world.xz, dx = ddx(p), dy = ddy(p);
                float edge = smoothstep(-.012, .030, i.flow.z) * smoothstep(.02, .5, i.facts.w), lead = 0;
                // Where its bed goes under the sea, the sea has taken it in.
                if (i.flow.w > .01) edge *= smoothstep(-.22, .02, i.world.y - i.flow.z - _LabHaze.w);
                [branch] if (_LabLand.w > .5)
                {
                    float4 s = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, p * .23, dx * .23, dy * .23);
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, p * .71 + .4, dx * .71, dy * .71);
                    // Too deep to bear anybody, it stays open too.
                    float reach = 1 - i.more.y, open = max(BrookOpen(i.more.z * 4) * step(.01, i.flow.w), smoothstep(1.24, 1.34, i.flow.z) * 2);
                    float past = reach + (.10 * s.b + .07 * t.b - .085) * step(.02, open) - open;
                    float rim = smoothstep(.09, .0, past) * step(.02, open);
                    [branch] if (past > 0 || open < .02) return Ice(i, eye, away, s, t, dx, dy, reach * step(.01, i.flow.w), rim, saturate(edge * 6));
                    // Dark under the shelf it runs out from.
                    lead = smoothstep(-.16, 0, past);
                }
                float lx = length(dx), ly = length(dy), print = max(lx, ly), texel = max(min(lx, ly), print * .35);
                float deep = i.flow.z, speed = i.flow.w, across = i.flow.y, metric = i.more.z * 4, pitch = i.more.x * 2;
                float white = i.facts.z, share = i.facts.w, running = saturate(speed * 8);
                float2 way = normalize(i.facts.xy + 1e-4), side = float2(way.y, -way.x);
                // Every rate below is a multiple of 1/64, so the clock can wrap.
                float time = fmod(_LabWind.w, 1024), phase = i.flow.x - time * running;

                // Swift and shallow water stands up in waves behind whatever
                // lies on the bed.
                float froude = speed / sqrt(9.81 * max(.08, deep));
                float stand = .035 + .19 * smoothstep(.22, 1.0, froude) + .10 * white;
                float fine = .030 + .085 * saturate(speed * .6) + .12 * white;
                float calm = saturate(.15 + deep * 7);
                float4 a = Riffle(phase, across, float2(.46875, .375), metric, _LabWind.w * .1484375, texel);
                float4 b = Riffle(phase + .37, across + 1.7, float2(1.71875, 1.265625), metric, _LabWind.w * .296875, texel);
                float2 slope = (a.xy * stand + b.xy * fine) * (6.667 * calm);
                // The breath of the wind on a pool.
                slope *= lerp(saturate(_LabWind.z * .10), 1, running);
                slope.x -= pitch;
                float2 lean = way * slope.x + side * slope.y;
                float drops = Drops();
                [branch] if (drops > .02 && away < 22)
                    lean += RainRings(p, _LabWind.w) * (.5 * smoothstep(22, 7, away) * (1 - white));
                float3 n = normalize(float3(-lean.x, 1, -lean.y));
                // No wave turns further from the eye than the sheet that carries it.
                // A pool mirrors as one, also where its rim is taken down.
                float nv = dot(n, eye), least = max(.05, .7 * running * abs(dot(normalize(cross(ddx(i.world), ddy(i.world))), eye)));
                if (nv < least) { n = normalize(n + eye * (least - nv)); nv = max(.04, dot(n, eye)); }
                float spread = .0009 + a.z * stand * stand + b.z * fine * fine + .006 * drops;
                float sigma = sqrt(spread);

                half shade = 1;
                [branch] if (away < 120) shade = KeyShade(i.world, float3(0, 1, 0));
                float fresnel = .02 + .98 * pow(saturate(1 - nv), 5 * exp(-2.69 * sigma)) / (1 + 22.7 * sigma * sqrt(sigma));
                float3 mirror = reflect(-eye, n);
                mirror.y = abs(mirror.y) + .02 + .6 * sigma;
                mirror = normalize(mirror);
                // Banks and crowns stand in most of what a brook reflects.
                half open = lerp(.10, .02, saturate(metric - .5));
                half3 bank = AmbientLight(float3(0, 1, 0), 1) * half3(.050, .066, .032);
                half3 seen = lerp(bank, Dome(mirror, 2 + 9 * sigma), smoothstep(open, .55, mirror.y)) * fresnel;

                float3 h = normalize(_LabSun.xyz + eye);
                float nh = saturate(dot(n, h)), a2 = 2 * spread + .0006, e = nh * nh * (a2 - 1) + 1;
                seen += _LabKey.rgb * shade * min(110, a2 / (e * e) * .25 * (.02 + .98 * pow(1 - saturate(dot(h, eye)), 5)) / max(.14, nv));

                // Clear water over stones, tea in the deep of a pool.
                half3 fall = AmbientLight(float3(0, 1, 0), 1) + _LabKey.rgb * shade * saturate(_LabSun.y);
                float look = max(0, deep) / max(.30, eye.y);
                float veil = 1 - exp(-look * .62);
                half3 body = lerp(half3(.022, .034, .016), half3(.012, .034, .026), saturate(deep - .3));
                seen += body * fall * (veil * (1 - fresnel));
                float cover = 1 - (1 - fresnel) * (1 - veil * .86);

                // The waves gather sunlight into nets on the stones below.
                float net = smoothstep(.5, 2.6, a.w * .8 + b.w * .7) * smoothstep(.02, .14, deep) * saturate(1.2 - texel * 9) * (1 - .8 * white);
                seen += _LabKey.rgb * half3(.20, .185, .13) * (shade * net * (1 - veil) * (1 - fresnel));

                // White water under every step: a cloud of bubbles that the
                // current drags down, and froth where it boils to the top.
                // Lines of it drift on over the pool and gather along the slack.
                float foam = 0, milk = 0;
                half puff = 1;
                float froth = 0, lifts = 0, nigh = 0;
                float slack = smoothstep(.0, .5, 1 - i.more.y) * saturate(1.6 - speed);
                float lines = .15 * running * saturate(i.more.w * 9) * slack;
                float hem = smoothstep(.055, .012, deep) * running * saturate(speed);
                [branch] if (white + lines + hem > .02)
                {
                    float2 u = float2(phase * .265625, across * .234375), v = float2(phase * .90625, across * .71875);
                    float2 ux = float2(dot(dx, way) / metric, dot(dx, side)), uy = float2(dot(dy, way) / metric, dot(dy, side));
                    float4 s = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, u, ux * float2(.2656, .2344), uy * float2(.2656, .2344));
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, v, ux * float2(.9063, .7188), uy * float2(.9063, .7188));
                    float close = saturate(1.3 - print * 3), falls = smoothstep(.22, .95, pitch);
                    float boil = (a.w * .05 + b.w * .07) * close, heap = s.b * .38 + t.b * .62;
                    // A fall draws it out into strands.
                    [branch] if (falls > .02)
                        heap = lerp(heap, SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, float2(phase * .40625, across * 1.96875), ux * float2(.4063, 1.9688), uy * float2(.4063, 1.9688)).b * .7 + t.b * .3, falls * .85);
                    float much = saturate(white * 1.25);
                    froth = heap + boil + .16 * (t.g - .5) * close;
                    foam = smoothstep(1.02 - much, 1.30 - .75 * much, froth) * smoothstep(.02, .20, white);
                    milk = saturate(white * (.45 + .9 * heap));
                    // Rafts that have come to rest thin out into a web.
                    float raft = saturate(s.b * .42 + t.b * .30 + t.g * .34);
                    foam = max(foam, Froth(lines * (.4 + 1.1 * s.b), raft, lerp(.36, .28, close)) * .5);
                    foam = max(foam, hem * .30 * smoothstep(.45, .80, t.b + boil));
                    lifts = .06 + .10 * much;
                    nigh = close;
                    puff = lerp(.92, .62 + .52 * froth, close * much);
                }
                // The slope of the froth is taken outside of the branch.
                float2 dh = float2(ddx(froth), ddy(froth));
                float det = dx.x * dy.y - dx.y * dy.x;
                float2 bulge = float2(dh.x * dy.y - dh.y * dx.y, dh.y * dx.x - dh.x * dy.x) / (abs(det) < 1e-9 ? 1e-9 : det);
                bulge = clamp(bulge * lifts, -.8, .8) * nigh;
                // Light goes far into bubbles and comes back green.
                half3 deepwhite = fall * half3(.150, .215, .190);
                milk *= .62 * (1 - fresnel) * saturate(deep * 9);
                seen = lerp(seen, deepwhite, milk);
                cover = lerp(cover, 1, milk);
                float3 fn = normalize(float3(n.x - bulge.x, max(n.y, 0) + .45, n.z - bulge.y));
                half3 lit = half3(.84, .88, .87) * (_LabKey.rgb * shade * (.24 + .76 * saturate(dot(fn, _LabSun.xyz))) + AmbientLight(fn, .88)) * puff;
                seen = lerp(seen, lit, foam) * (1 - .6 * lead);
                cover = lerp(cover, 1, foam);
                seen += LampLight(i.world, i.clip, n, .06);

                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= edge;
                clip(cover - .003);
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
