Shader "Labyrinth/Dust"
{
    // What hangs in the air for a few seconds when a great stone moves: dust,
    // steam, sparks and a shaft of light. PuzzleAir writes the cards once.
    // One draw says how long ago it began.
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
                float4 _Burst;              // seconds since it began, how strong, how large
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

            DustVaryings DustVertex(DustIn v)
            {
                DustVaryings o;
                float kind = floor(v.facts.x * 255 + .5), die = v.facts.z;
                float age = (_Burst.x - v.flow.w) / max(.02, v.facts.w * 5.1), live = saturate(age);
                float eased = 1 - (1 - live) * (1 - live);
                // Dust slows down in the air, what falls speeds up, a spark wanders.
                float gone = kind == 1 ? live * live : kind == 2 ? live : eased;
                float3 at = v.position.xyz + v.flow.xyz * gone;
                if (kind == 2) at.xz += float2(sin(live * 9 + die * 40), cos(live * 7 + die * 31)) * .09;
                at = TransformObjectToWorld(at);
                float3 to = _WorldSpaceCameraPos - at;
                float gap = length(to);
                to /= max(.01, gap);
                float3 side = normalize(float3(to.z, 0, -to.x) + float3(1e-4, 0, 0));
                if (kind == 4)
                {
                    at += side * (v.more.x * v.more.z * _Burst.z);
                    at.y += (v.more.y * .5 + .5) * v.more.w * _Burst.z;
                }
                else
                {
                    float size = lerp(v.more.z, v.more.w, kind == 2 ? 0 : eased) * _Burst.z;
                    at += (side * v.more.x + cross(to, side) * v.more.y) * size;
                }
                o.world = at;
                o.corner = v.more.xy;
                // Nobody has a card pressed against their eye.
                o.facts = float4(kind, v.facts.y * _Burst.y * smoothstep(.35, 1.4, gap), die, live);
                o.clip = TransformWorldToHClip(at);
                if (age <= 0 || age >= 1) o.clip = float4(2, 2, 2, 1);
                return o;
            }

            half4 DustFragment(DustVaryings i) : SV_Target
            {
                float kind = floor(i.facts.x + .5), strength = i.facts.y, die = i.facts.z, age = i.facts.w;
                float2 c = i.corner;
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
                float body = saturate(1.05 - r - .55 * (1 - cloud) * saturate(r * 2));
                float cover = min(.9, body * body * (3 - 2 * body) * strength * smoothstep(0, .07, age) * (1 - age) * (.9 + cloud));
                clip(cover - .004);
                half3 light = _LabKey.rgb * KeyShade(i.world, float3(0, 1, 0)) * (.26 + .50 * saturate(_LabSun.y)) + AmbientLight(float3(0, 1, 0), .85);
                half3 tint = kind == 3 ? half3(.80, .84, .85) : lerp(half3(.56, .48, .36), half3(.72, .64, .52), cloud);
                return half4(Develop(Through(tint * light, i.world)) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
