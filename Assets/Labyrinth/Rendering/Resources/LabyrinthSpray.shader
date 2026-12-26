Shader "Labyrinth/Spray"
{
    // What moves through water leaves on it, and foam round what stands in
    // it. One card is written once by WaterMarks and lives by the clock.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-80" }
        Pass
        {
            Name "Spray"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -2
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SprayVertex
            #pragma fragment SprayFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "LabyrinthFrame.hlsl"
            #include "LabyrinthSurf.hlsl"

            struct SprayIn
            {
                float4 position : POSITION;
                float4 flow : TEXCOORD0;    // m/s along x and z, second it was made, seconds it lasts
                float4 more : TEXCOORD1;    // corner, half size at first and at last
                float4 facts : TEXCOORD2;   // kind, strength, die, rides the sea
            };
            struct SprayVaryings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 facts : TEXCOORD1;   // kind, strength, die, age 0 to 1
                float4 more : TEXCOORD2;    // corner, metres across the card, crest passing
            };

            SprayVaryings SprayVertex(SprayIn v)
            {
                SprayVaryings o;
                float kind = floor(v.facts.x * 255 + .5), now = _LabWind.w;
                float3 at = TransformObjectToWorld(v.position.xyz);
                float age = (now - v.flow.z) / max(.01, v.flow.w), size = 0, passing = 0;
                bool collar = kind == 4, mist = kind == 5, rain = kind == 6;
                [branch] if (rain)
                {
                    // Another place in the box round the eye at every beat.
                    const float box = 18;
                    float beat = now * v.flow.w + v.flow.z, n = floor(beat);
                    float2 cell = v.position.xz + float2(Hash12(float2(n, v.facts.z * 91)), Hash12(float2(v.facts.z * 57, n)));
                    at.xz = _WorldSpaceCameraPos.xz + (frac(cell - _WorldSpaceCameraPos.xz / box) - .5) * box;
                    age = (beat - n) * (v.facts.y < Drops() ? 2.2 : 99);
                }
                if (mist) age = frac(age);
                if (collar) age = 0;
                float lived = age * v.flow.w;
                float2 p = at.xz + (collar || rain ? 0 : v.flow.xy * lived);
                float grown = 1 - (1 - saturate(age)) * (1 - saturate(age));
                size = lerp(v.more.z, v.more.w, grown);
                bool upright = kind == 2 || mist || rain;
                if (!upright && !collar) p += v.more.xy * size;
                float y = at.y;
                bool dry = false;
                if (v.facts.w > .5)
                {
                    float4 coast = CoastAt(p);
                    Wave w = WaveAt(coast, p, now);
                    y = _LabHaze.w + SwellLevel(w, w.part, coast.y, coast.z, SwellSize(), GroundAt(p), SWELL_SHEET) + SeaChop(SeaWind(p, now, 0), coast);
                    passing = exp(-6 * abs(w.part)) * w.high;
                    dry = y - _LabHaze.w + coast.y < .02;
                }
                o.world = float3(p.x, y + .012, p.y);
                if (upright)
                {
                    float3 to = _WorldSpaceCameraPos - o.world;
                    float2 side = normalize(float2(to.z, -to.x) + 1e-4);
                    // A crown goes up and comes down again. Spray hangs.
                    float high = mist ? 1.1 : 1.7 * sin(3.1416 * saturate(age * .92 + .08));
                    o.world.xz += side * (v.more.x * size);
                    o.world.y += (v.more.y * .5 + .5) * size * 2 * high - (mist ? .25 * size : .02);
                }
                o.facts = float4(kind, v.facts.yz, age);
                o.more = float4(v.more.xy, collar ? v.more.z : size, passing);
                // The sheet it lies on is coarser than the wave, so it is held a
                // hand nearer to the eye than it is.
                float3 near = _WorldSpaceCameraPos - o.world;
                float gap = length(near);
                float4 held = TransformWorldToHClip(o.world + near / max(.01, gap) * min(.5 * gap, collar ? .09 + .008 * gap : .16 + .015 * gap));
                o.clip = TransformWorldToHClip(o.world);
                o.clip.z = held.z / held.w * o.clip.w;
                // Not made yet, or gone.
                if (!collar && !mist && (age < 0 || age > 1 || v.flow.w <= 0)) o.clip = float4(2, 2, 2, 1);
                if (rain) { o.facts.xy = float2(2, .75); if (dry) o.clip = float4(2, 2, 2, 1); }
                return o;
            }

            half4 SprayFragment(SprayVaryings i) : SV_Target
            {
                float kind = i.facts.x, strength = i.facts.y, die = i.facts.z, age = saturate(i.facts.w);
                float2 c = i.more.xy, p = i.world.xz;
                // A wake can travel under the ship even when its source
                // was outside. The dry lower deck displaces those cards.
                if (DryBilge(i.world)) discard;
                float r = length(c), white = 0, now = _LabWind.w;
                float3 eye = normalize(_WorldSpaceCameraPos - i.world);
                half3 light = _LabKey.rgb * KeyShade(i.world, float3(0, 1, 0)) * (.24 + .60 * saturate(_LabSun.y)) + AmbientLight(float3(0, 1, 0), .92);
                half3 shine = 0;
                float cover = 0;
                if (kind < 1.5)
                {
                    // Two or three ripples run outwards and fade.
                    float front = .12 + .80 * age, d = (r - front) * i.more.z;
                    float wave = exp(-pow(max(0, (r - front) * 5), 2)) * smoothstep(front - .55, front, r) * smoothstep(1, .86, r);
                    float slope = sin((r - front) * lerp(9, 26, saturate(i.more.z))) * wave * strength * (1 - age) * .55;
                    float2 out2 = c / max(.05, r);
                    float3 n = normalize(float3(out2.x * slope, 1, out2.y * slope));
                    float nv = saturate(dot(n, eye)), flat2 = saturate(eye.y);
                    float bent = .02 + .98 * pow(1 - nv, 5) - (.02 + .98 * pow(1 - flat2, 5));
                    float3 mirror = reflect(-eye, n);
                    mirror.y = abs(mirror.y) + .02;
                    cover = saturate(abs(slope) * 1.5);
                    shine = Dome(normalize(mirror), 3) * (.05 + max(0, bent) * 1.4) * cover * 2;
                    cover *= .30;
                }
                else if (kind > 3.5 && kind < 4.5)
                {
                    // Foam round a solid: thick against it, more as a crest goes by.
                    float2 u = p * .55 + float2(sin(now * .7 + die * 20), cos(now * .6 + die * 31)) * .04;
                    float4 s = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, u);
                    float pulse = .52 + .20 * sin(now * .83 + die * 40) + 1.5 * saturate(i.more.w);
                    float amount = saturate((1.05 - c.x) * (1.05 - c.x) * strength * pulse * 1.5);
                    white = Froth(amount, saturate(s.r * .7 + s.g * .3), .22) * smoothstep(1, .75, c.x);
                }
                else if (kind < 2.5)
                {
                    // Drops thrown up in a crown, wider at the top.
                    float2 u = float2(c.x * .11 + die * 7.3, c.y * .09 - age * .05 + die * 3.1);
                    float4 s = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, u);
                    float up = c.y * .5 + .5, wide = .35 + .65 * up;
                    float body = smoothstep(wide, wide * .45, abs(c.x)) * smoothstep(1.02, .55, up + .25 * s.b);
                    white = smoothstep(.62, .92, s.g * .55 + s.r * .35 + body * .40 - .35 * up - .30 * age) * body * strength * smoothstep(1, .7, age);
                }
                else if (kind < 3.5)
                {
                    float4 s = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, p * .42 + die * 5);
                    float4 t = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, float2(.8 * p.x + .6 * p.y, .8 * p.y - .6 * p.x) * 1.1 + die * 3);
                    float left = strength * (1 - age) * (1 - age) * smoothstep(0, .06, age);
                    white = Froth(saturate(left * 1.25 * smoothstep(1, .25, r)), saturate(s.r * .6 + t.r * .45 - .05), .16) * .85;
                }
                else
                {
                    float4 s = SAMPLE_TEXTURE2D(_LabRipple, sampler_LabRipple, c * .10 + float2(die * 9, die * 4 - now * .02));
                    white = smoothstep(1, .15, r) * (.35 + .65 * s.b) * strength * sin(3.1416 * age) * .30;
                }
                half3 seen = half3(.86, .90, .91) * light * white + shine;
                cover = max(cover, white);
                clip(cover - .004);
                half3 color = Through(seen / max(.02, cover), i.world);
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
