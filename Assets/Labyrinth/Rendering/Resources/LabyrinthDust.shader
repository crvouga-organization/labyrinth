Shader "Labyrinth/Dust"
{
    // What hangs in the air for a few seconds when a great stone moves: dust,
    // steam, sparks and a shaft of light. PuzzleAir writes the cards once.
    // One draw says how long ago it began. From the fifth kind on the cards
    // start again when they are done: tongues of fire, a stem of water, drops.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Name "Dust"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DustVertex
            #pragma fragment DustFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "LabyrinthFrame.hlsl"
            #include "LabyrinthSurf.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Burst;              // seconds since it began, how strong, how large, 1 for pollen and smoke, -1 for earth
            CBUFFER_END

            struct DustIn
            {
                float4 position : POSITION;
                float4 flow : TEXCOORD0;    // metres it drifts, seconds before it starts
                float4 more : TEXCOORD1;    // corner, half size at first and at last
                float4 facts : TEXCOORD2;   // kind, strength, die, life in 5.1 seconds
            };
            struct DustVaryings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 facts : TEXCOORD1;   // kind, strength, die, age 0 to 1
                float2 corner : TEXCOORD2;
            };

            // Up and down again, where a drop is at some moment of its life.
            float3 Arc(DustIn v, float live)
            {
                return TransformObjectToWorld(v.position.xyz + v.flow.xyz * float3(live, 4 * live * (1 - live), live));
            }

            DustVaryings DustVertex(DustIn v)
            {
                DustVaryings o;
                float kind = floor(v.facts.x * 255 + .5), die = v.facts.z;
                float age = (_Burst.x - v.flow.w) / max(.02, v.facts.w * 5.1), live = saturate(age);
                bool stays = kind > 4.5;
                if (stays) live = frac(age);
                float up = v.more.y * .5 + .5;
                float eased = 1 - (1 - live) * (1 - live);
                // Dust slows down in the air, what falls speeds up, a spark wanders.
                float gone = kind == 1 ? live * live : kind == 2 ? live : eased;
                float3 at = v.position.xyz + v.flow.xyz * gone;
                // Crumbs of earth hop off a blow and fall back.
                if (kind == 1 && _Burst.w < 0) at = v.position.xyz + v.flow.xyz * float3(live, 4 * live * (1 - live), live);
                // A tongue stretches as it leaves the coals.
                if (kind == 5) at = v.position.xyz + v.flow.xyz * lerp(.5 * live * live, .62 + .75 * live, up);
                else if (kind == 6) at = v.position.xyz + v.flow.xyz * up;
                if (kind == 2) at.xz += float2(sin(live * 9 + die * 40), cos(live * 7 + die * 31)) * .09;
                at = TransformObjectToWorld(at);
                // It burns on this side of the coals too. A drop is drawn out along its way.
                float3 along = 0;
                if (kind == 5)
                {
                    float2 near = _WorldSpaceCameraPos.xz - at.xz;
                    at.xz += near * (.2 * _Burst.z / max(.5, length(near)));
                }
                else if (kind == 7)
                {
                    float3 tail = Arc(v, live - .017), tip = Arc(v, live + .017);
                    along = normalize(tip - tail + float3(0, 1e-4, 0));
                    at = lerp(tail, tip, up);
                }
                float3 to = _WorldSpaceCameraPos - at;
                float gap = length(to);
                to /= max(.01, gap);
                float3 side = normalize(float3(to.z, 0, -to.x) + float3(1e-4, 0, 0));
                if (kind == 4)
                {
                    at += side * (v.more.x * v.more.z * _Burst.z);
                    at.y += (v.more.y * .5 + .5) * v.more.w * _Burst.z;
                }
                else if (stays)
                {
                    float size = lerp(v.more.z, v.more.w, kind == 6 ? up : live) * _Burst.z;
                    if (kind == 7) side = normalize(cross(along, to) + float3(1e-4, 0, 0));
                    at += (side * v.more.x + along * v.more.y) * size;
                }
                else
                {
                    float size = lerp(v.more.z, v.more.w, kind == 2 ? 0 : eased) * _Burst.z;
                    at += (side * v.more.x + cross(to, side) * v.more.y) * size;
                }
                o.world = at;
                o.corner = v.more.xy;
                // Nobody has a card pressed against their eye. A fire can be walked up to.
                o.facts = float4(kind, v.facts.y * _Burst.y * (stays ? smoothstep(.12, .4, gap) : smoothstep(.35, 1.4, gap)), die, live);
                o.clip = TransformWorldToHClip(at);
                if (!stays && (age <= 0 || age >= 1)) o.clip = float4(2, 2, 2, 1);
                return o;
            }

            half3 DayLight(float3 p)
            {
                return _LabKey.rgb * KeyShade(p, float3(0, 1, 0)) * (.26 + .50 * saturate(_LabSun.y)) + AmbientLight(float3(0, 1, 0), .85);
            }

            half Cloud(float2 u) { return SAMPLE_TEXTURE2D_LOD(_LabRipple, sampler_LabRipple, u, 0).b; }

            half4 Burning(float2 c, float die, float age, float strength, float3 p)
            {
                float up = c.y * .5 + .5;
                float sway = Cloud(float2(c.x * .07 + die * 7.1, up * .16 - age * .30 + die * 3.7));
                float torn = Cloud(float2(c.x * .17 + die * 3.3, up * .30 - age * .55 + die * 5.9));
                float wide = 1.3 * sqrt(up + .002) * pow(max(1e-3, 1 - up), .8) + .001;
                float body = saturate(1 - abs(c.x + (sway - .5) * 1.3 * up) / wide - .8 * (1 - torn) * (.25 + .75 * up));
                float whole = smoothstep(0, .2, age) * (1 - smoothstep(.5, 1, age));
                // Where it leaves the coals it is thin and red, not pale.
                float heat = saturate(body * 1.25 * (1.1 - .65 * up) * (.25 + .75 * whole) * lerp(.45, 1, smoothstep(.04, .42, up)));
                float cover = smoothstep(.02, .6, body) * smoothstep(0, .28, up) * whole * strength;
                clip(cover - .004);
                half3 glow = lerp(half3(.55, .05, .004), half3(1, .30, .035), smoothstep(.03, .36, heat));
                glow = lerp(glow, half3(1, .60, .13), smoothstep(.38, .95, heat)) * (.7 + 5 * heat * heat);
                // Whatever the eye has opened to, a fire stays yellow and never burns out to white.
                glow *= (.35 + .10 * _LabWet.w) / max(.5, _LabDeck.w);
                return half4(Develop(Through(glow, p)) * (cover * .85), cover * .5);
            }

            half4 Leaping(float2 c, float die, float age, float strength, float3 p, bool stem)
            {
                float cover, pale = 1;
                if (stem)
                {
                    float up = c.y * .5 + .5, across = saturate(1 - c.x * c.x);
                    float coarse = Cloud(float2(c.x * .10 + die * 7, up * .42 - age)), fine = Cloud(float2(c.x * .21 + die * 3, up * .7 - age));
                    cover = across * sqrt(across) * (.25 + .75 * smoothstep(.25 + .4 * up, .85, coarse * .5 + fine * .5 + .2 * (1 - up)));
                    cover *= smoothstep(0, .04, up) * (1 - smoothstep(.5, 1, up));
                    pale = .72 + .4 * fine;
                }
                else
                {
                    float body = saturate(1 - dot(c, c));
                    cover = body * body * smoothstep(0, .05, age) * (1 - smoothstep(.9, 1, age));
                }
                cover *= strength;
                clip(cover - .004);
                return half4(Develop(Through(half3(.82, .88, .89) * DayLight(p) * pale, p)) * cover, cover);
            }

            half4 DustFragment(DustVaryings i) : SV_Target
            {
                float kind = floor(i.facts.x + .5), strength = i.facts.y, die = i.facts.z, age = i.facts.w;
                float2 c = i.corner;
                if (kind == 5) return Burning(c, die, age, strength, i.world);
                if (kind > 5) return Leaping(c, die, age, strength, i.world, kind == 6);
                float r = length(c);
                if (kind == 2 || kind == 4)
                {
                    half3 glow;
                    if (kind == 2)
                    {
                        float core = exp(-9 * r * r) - .02, blink = .7 + .3 * sin(age * 38 + die * 50);
                        glow = lerp(half3(1, .42, .10), half3(1, .80, .46), saturate(core)) * (max(0, core) * blink * smoothstep(0, .08, age) * (1 - age * age) * 5);
                    }
                    else
                    {
                        float x = saturate(1 - abs(c.x)), up = c.y * .5 + .5;
                        glow = half3(1, .66, .30) * (x * x * (1 - up) * (1 - up) * smoothstep(0, .05, up) * smoothstep(0, .16, age) * (1 - age) * 2.4);
                    }
                    glow *= strength * (.35 + .65 * _LabWet.w) * max(1, _LabWet.z);
                    clip(max(glow.r, glow.g) - .0015);
                    return half4(Develop(glow), 0);
                }
                float2 u = float2(c.x * cos(die * 6.3) - c.y * sin(die * 6.3), c.x * sin(die * 6.3) + c.y * cos(die * 6.3)) * .13 + float2(die * 7.1, die * 3.7);
                float cloud = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, u).b;
                // Torn to its middle, and thinner the longer it hangs: a round edge looks like cotton wool.
                cloud = cloud * .62 + .38 * SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, u * 2.85 + float2(die * 2.9, die * 8.3 - age * .12)).b;
                half earth = saturate(-_Burst.w), crumb = earth * step(abs(kind - 1), .5);
                float body = saturate(1.02 - r - lerp(1.25, 1.75, earth) * (1 - cloud) * saturate(.25 + 1.3 * r)), left = 1 - age;
                float cover = min(.65, 1.35 * body * (2 - body) * strength * smoothstep(0, .07, age) * left * sqrt(left));
                // A crumb has five uneven sides and tumbles as it goes.
                float roll = die * 6.3 + age * (die - .5) * 14;
                float2 q = float2(c.x * cos(roll) - c.y * sin(roll), c.x * sin(roll) + c.y * cos(roll));
                float side = max(max(max(dot(q, float2(1.15, .25)), dot(q, float2(.2, 1.7))), max(dot(q, float2(-1.1, .75)), dot(q, float2(-.9, -1.0)))), dot(q, float2(.45, -1.5)));
                cover = lerp(cover, saturate(5 - 5 * side) * strength * smoothstep(1, .8, age), crumb);
                clip(cover - .004);
                // The sun shines into thrown-up earth from the side as well, however low it stands.
                half3 light = lerp(DayLight(i.world), _LabKey.rgb * (.55 * KeyShade(i.world, float3(0, 1, 0))) + AmbientLight(float3(0, 1, 0), .8), earth);
                half3 pale = lerp(half3(.80, .84, .85), lerp(half3(.30, .30, .30), half3(.50, .51, .51), cloud), saturate(_Burst.w));
                half3 dun = lerp(lerp(half3(.56, .48, .36), half3(.72, .64, .52), cloud), lerp(half3(.50, .50, .13), half3(.78, .72, .26), cloud), saturate(_Burst.w));
                // What a blow throws up is the ground, paler as it is dry and fine, and as brown: the blue of the shade would make smoke of anything greyer.
                dun = lerp(dun, lerp(half3(.34, .21, .088), half3(.52, .33, .142), cloud) * lerp(1, .5, crumb), earth);
                half3 tint = kind == 3 ? pale : dun;
                return half4(Develop(Through(tint * light, i.world)) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
