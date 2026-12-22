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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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
            // current stand still, the short ones are swept away.
            float3 Riffle(float phase, float across, float2 rate, float metric, float beat, float texel)
            {
                float lod = max(0, log2(texel * 128 * max(rate.x / metric, rate.y)));
                float4 t = SAMPLE_TEXTURE3D_LOD(_LabWaves, sampler_LabWaves, float3(-phase * rate.x, across * rate.y, beat), lod);
                return float3(-t.x, t.y, saturate((lod - .5) * .24));
            }

            half4 StreamFragment(StreamVaryings i) : SV_Target
            {
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float2 p = i.world.xz, dx = ddx(p), dy = ddy(p);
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
                float3 a = Riffle(phase, across, float2(.46875, .375), metric, _LabWind.w * .1484375, texel);
                float3 b = Riffle(phase + .37, across + 1.7, float2(1.71875, 1.265625), metric, _LabWind.w * .296875, texel);
                float2 slope = (a.xy * stand + b.xy * fine) * (6.667 * calm);
                // The breath of the wind on a pool.
                slope *= lerp(saturate(_LabWind.z * .10), 1, running);
                slope.x -= pitch;
                float2 lean = way * slope.x + side * slope.y;
                [branch] if (_LabWet.x > .02 && away < 22)
                {
                    float2 rings = 0;
                    for (int k = 0; k < 2; k++)
                    {
                        float2 q = p * (3.3 + 1.3 * k) + k * 7.7, c = floor(q);
                        float s = Hash12(c + k * 31), beat = _LabWind.w * 1.6 + s * 9, n0 = floor(beat), age = beat - n0;
                        float2 d = q - (c + .25 + .5 * float2(Hash12(c + n0 * .37), Hash12(c.yx + n0 * .73 + 5)));
                        float r = length(d), front = age * .62;
                        rings += d / max(.02, r) * (sin((r - front) * 34) * exp(-140 * (r - front) * (r - front)) * (1 - age));
                    }
                    lean += rings * (.5 * _LabWet.x * smoothstep(22, 7, away) * (1 - white));
                }
                float3 n = normalize(float3(-lean.x, 1, -lean.y));
                float nv = dot(n, eye);
                if (nv < .03) { n = normalize(n + eye * (.05 - nv)); nv = max(.03, dot(n, eye)); }
                float spread = .0009 + a.z * stand * stand + b.z * fine * fine + .006 * _LabWet.x;
                float sigma = sqrt(spread);

                half shade = 1;
                [branch] if (away < 120) shade = KeyShade(i.world, float3(0, 1, 0));
                float fresnel = .02 + .98 * pow(1 - nv, 5 * exp(-2.69 * sigma)) / (1 + 22.7 * sigma * sqrt(sigma));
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

                // White water under every step, drawn out into lines that
                // drift down the pool below it and gather along the slack.
                float foam = 0;
                half puff = 1;
                float2 bulge = 0;
                float slack = smoothstep(.0, .5, 1 - i.more.y) * saturate(1.6 - speed);
                float lines = .15 * running * saturate(i.more.w * 9) * slack;
                float hem = smoothstep(.055, .012, deep) * running * saturate(speed);
                [branch] if (white + lines + hem > .02)
                {
                    float2 u = float2(phase * .265625, across * .234375), v = float2(phase * .90625, across * .71875);
                    float2 ux = float2(dot(dx, way) / metric, dot(dx, side)), uy = float2(dot(dy, way) / metric, dot(dy, side));
                    float4 s = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, u, ux * float2(.2656, .2344), uy * float2(.2656, .2344));
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, v, ux * float2(.9063, .7188), uy * float2(.9063, .7188));
                    float close = saturate(1.3 - print * 3);
                    // Threads where it falls, a raft of bubbles where it rests.
                    float falls = smoothstep(.22, .95, pitch);
                    float thick = lerp(saturate(s.b * .42 + t.b * .30 + t.g * .34), saturate(s.r * .55 + t.r * .55 - .05), .18 + .82 * falls);
                    float soft = lerp(.36, lerp(.30, .13, falls), close);
                    float churn = saturate(white * 1.35 - .50);
                    foam = Froth(saturate(white * (.35 + .75 * s.b)), thick, soft) * lerp(.35, .93, saturate(white * 1.2));
                    foam = max(foam, smoothstep(.10, .85, churn * 1.35 - .6 * (1 - t.r)));
                    foam = max(foam, Froth(lines * (.4 + 1.1 * s.b), thick, soft) * .5);
                    foam = max(foam, hem * .30 * smoothstep(.45, .80, t.r));
                    float heap = s.b * .35 + t.r * .45 + t.g * .20;
                    float2 dh = float2(ddx(heap), ddy(heap));
                    float det = dx.x * dy.y - dx.y * dy.x;
                    bulge = float2(dh.x * dy.y - dh.y * dx.y, dh.y * dx.x - dh.x * dy.x) / (abs(det) < 1e-9 ? 1e-9 : det);
                    bulge = clamp(bulge * (.05 + .09 * churn), -.7, .7) * close;
                    puff = lerp(.9, .56 + .56 * heap, saturate(.3 + churn) * lerp(.5, 1, close));
                }
                float3 fn = normalize(float3(n.x - bulge.x, max(n.y, 0) + .45, n.z - bulge.y));
                half3 lit = half3(.84, .88, .87) * (_LabKey.rgb * shade * (.24 + .76 * saturate(dot(fn, _LabSun.xyz))) + AmbientLight(fn, .88)) * puff;
                seen = lerp(seen, lit, foam);
                cover = lerp(cover, 1, foam);
                seen += LampLight(i.world, i.clip, n, .06);

                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= smoothstep(-.012, .030, deep) * smoothstep(.02, .5, share);
                clip(cover - .003);
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
