Shader "Labyrinth/Dome"
{
    // The whole sky with its clouds, drawn once in a while into a map. The
    // map is what the camera sees overhead, what the sea reflects and the
    // colour distant hills fade into.
    Properties { [HideInInspector] [NoScaleOffset] _LabNoise ("Cloud noise", 3D) = "" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Dome"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DomeVertex
            #pragma fragment DomeFragment
            #include "LabyrinthFrame.hlsl"
            TEXTURE3D(_LabNoise);
            SAMPLER(sampler_LabNoise);

            float4 _LabAirGrid; // first column, rows, reciprocal grid dimensions

            #define GROUND 6360.0
            #define TOP 6440.0
            #define RAYLEIGH float3(5.802e-3, 13.558e-3, 33.1e-3)

            float3 Loss(float h, float mist, out float air, out float dust)
            {
                air = exp(-h / 8);
                dust = exp(-h / 1.2) * mist;
                return RAYLEIGH * air + 8.4e-3 * dust + float3(.650e-3, 1.881e-3, .085e-3) * max(0, 1 - abs(h - 25) / 15);
            }

            float3 Sunlight(float h, float rise, float mist)
            {
                float height = GROUND + h, b = height * rise;
                float dip = saturate((rise + .02) / .045);
                float reach = -b + sqrt(max(0, b * b - height * height + TOP * TOP)), span = reach / 10;
                float3 thick = 0;
                float air, dust;
                for (int i = 0; i < 10; i++)
                {
                    float t = (i + .5) * span;
                    thick += Loss(max(0, sqrt(height * height + t * t + 2 * height * t * rise) - GROUND), mist, air, dust) * span;
                }
                return exp(-thick) * (dip * dip * (3 - 2 * dip));
            }

            float3 ClearSky(float3 ray, float3 sun, float mist)
            {
                float rise = max(.004, ray.y), height = GROUND + .02, b = height * rise;
                float reach = min(260, -b + sqrt(max(0, b * b - height * height + TOP * TOP)));
                float facing = dot(ray, sun);
                float around = .0596831 * (1 + facing * facing);
                const float g = .78;
                float beam = .0795775 * (1 - g * g) / pow(1 + g * g - 2 * g * facing, 1.5);
                float3 light = 0, thick = 0;
                float last = 0;
                float again = .075 * smoothstep(-.12, .28, sun.y);
                for (int i = 1; i <= 14; i++)
                {
                    float t = reach * (i / 14.0) * (i / 14.0), span = t - last, mid = (t + last) * .5;
                    last = t;
                    float h = sqrt(height * height + mid * mid + 2 * height * mid * rise) - GROUND;
                    float air, dust;
                    float3 loss = Loss(h, mist, air, dust);
                    float3 through = exp(-thick - loss * span * .5);
                    thick += loss * span;
                    float3 down = Sunlight(h, (sun.y * (GROUND + h) + mid * facing) / (GROUND + h), mist);
                    light += through * ((RAYLEIGH * air * around + 3.996e-3 * dust * beam) * down + (RAYLEIGH * air + 3.996e-3 * dust) * again) * span;
                }
                return light;
            }

            // Kilometres above the ground, in a layer from 1.1 to 2.7. The same
            // ten kilometres of cloud come round again and again, and from far
            // off they line up into rays that run to one point. So a distant
            // cloud gives up its shape for what all of them come to: "far" goes
            // from 0 to 1, and the sky near the skyline stays as full as it was.
            float Mass(float3 p, float cover, float far, float bodyMip, float curlFade, bool fine)
            {
                float h = saturate((p.y - 1.1) / 1.6);
                float round = saturate(h * 7) * saturate((1 - h) * 1.9);
                if (round == 0) return 0;
                float even = .16 * cover * cover * round;
                if (far >= 1) return even;
                // All three grains repeat within the ten kilometres of the drift.
                p.xz -= _LabDeck.xy * 10;
                // Sample the base level even inside the sunward march. Asking
                // for magnification clamps to the same texels but avoids bright
                // stripes on WebGL when adjacent rays skip different shells.
                float4 broad = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(p.x * .1, .31, p.z * .1), -1);
                float4 body = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(p.x * .5, p.y * .55, p.z * .5), bodyMip);
                float base = broad.r * .62 + body.r * .38;
                float edge = 1 - cover;
                float mass = saturate((base * (.42 + .58 * round) - edge * .72) * 3.1) * round;
                if (fine && mass > 0)
                {
                    // At distance the step spans many curls. Fade to their
                    // measured mean. Average the clipped edge too, otherwise
                    // thin wisps disappear as the grain goes away.
                    float curl = .477;
                    if (curlFade < 1)
                        curl = lerp(SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, p * 1.5, 1).g, curl, curlFade);
                    float d = mass - (1 - curl) * .42 * (1 - mass);
                    float width = .075 * curlFade, edgeWidth = max(0, width - abs(d));
                    mass = max(0, d) + edgeWidth * edgeWidth * (.25 / max(.0001, width));
                }
                return lerp(mass, even, far);
            }

            float3 DomeRay(float2 uv)
            {
                float turn = uv.x * 6.2831853, v = uv.y;
                float up = (v - .125) / .875;
                float rise = v >= .125 ? up * up * 1.5707963 : -(1 - v / .125) * (1 - v / .125) * 1.5707963;
                return float3(cos(turn) * cos(rise), sin(rise), sin(turn) * cos(rise));
            }

            // Air scattering changes smoothly over angles much wider
            // than a cloud edge or a sun glint. Integrate only that term
            // on a fixed grid, regardless of how many strips we draw.
            struct DomeVaryings
            {
                float4 clip : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 air : TEXCOORD1;
            };

            DomeVaryings DomeVertex(uint id : SV_VertexID)
            {
                uint cell = id / 6u, corner = id % 6u;
                uint rows = (uint)_LabAirGrid.y;
                float2 p = float2(_LabAirGrid.x + cell / rows, cell % rows);
                if (corner == 1u || corner >= 4u) p.x += 1;
                if (corner == 2u || corner == 3u || corner == 5u) p.y += 1;
                DomeVaryings o;
                o.uv = p * _LabAirGrid.zw;
                o.clip = float4(o.uv * 2 - 1, 0, 1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.uv.y = 1 - o.uv.y;
                #endif
                float3 ray = DomeRay(o.uv);
                float3 sun = float3(_LabSun.xyz) * (_LabSun.w > .5 ? 1 : -1);
                o.air = ClearSky(normalize(float3(ray.x, max(.004, ray.y), ray.z)), sun, _LabSide.w);
                return o;
            }

            half4 DomeFragment(DomeVaryings i) : SV_Target
            {
                float3 ray = DomeRay(i.uv);
                float mist = _LabSide.w, rain = _LabWet.x, night = _LabWet.w;
                float3 sun = float3(_LabSun.xyz) * (_LabSun.w > .5 ? 1 : -1);
                float power = _LabUp.w;
                float3 sky = i.air * power * Opened(ray.y, sun.y, mist);
                sky += float3(.0011, .0017, .0029) * night * _LabWet.z;
                float3 even = _LabUp.rgb * .92;
                // Under rain the light comes from overhead and the horizon is dim.
                sky = lerp(sky, even * lerp(.62, 1.0, saturate(ray.y * 2)), .96 * rain);
                if (_LabSun.w > .5)
                    sky += _LabKey.rgb * (.012 * pow(saturate(dot(ray, _LabSun.xyz)), 90) + .05 * pow(saturate(dot(ray, _LabSun.xyz)), 900));
                float cut = 1;
                float3 light = 0;
                if (ray.y > .004)
                {
                    // March the cloud layer over a curved earth.
                    float b = GROUND * ray.y;
                    float nearest = -b + sqrt(b * b + 2 * GROUND * 1.1), furthest = -b + sqrt(b * b + 2 * GROUND * 2.7);
                    float cover = lerp(_LabDeck.z, .97, rain);
                    // All rays share the same shells. Neighbouring pixels
                    // see the same ridges in the noise. Boundaries at
                    // exp(j / 56) - 1.4 km give a 45 m step at cloud base
                    // overhead. Spacing grows with distance across the dome.
                    float away = min(furthest, nearest + 14);
                    const float rate = exp(1.0 / 56);
                    const float widthFactor = exp(.5 / 56) - exp(-.5 / 56);
                    float first = ceil(log(nearest + 1.4) * 56 - .5) + .5;
                    float radius = exp(first / 56);
                    float facing = dot(ray, _LabSun.xyz);
                    float phase = .55 * (1 - .36) / pow(1.36 - 1.2 * facing, 1.5) + .45 * (1 - .04) / pow(1.04 + .4 * facing, 1.5);
                    phase *= .0795775 * 9;
                    float far = 0, seen = 0;
                    // The curved layer and the 14 km cap meet at 46 shells.
                    for (int k = 0; k < 48 && cut > .02; k++, radius *= rate)
                    {
                        float t = radius - 1.4;
                        if (t >= away) break;
                        float span = radius * widthFactor;
                        float3 p = ray * t;
                        p.y = p.y + (p.x * p.x + p.z * p.z) / (2 * GROUND);
                        float dull = smoothstep(10, 30, t);
                        float bodyMip = saturate((t - 6) * .2);
                        float curlFade = saturate((t - 4) * .25);
                        float mass = Mass(p, cover, dull, bodyMip, curlFade, true);
                        if (mass <= .001) continue;
                        float deep = 0;
                        // Keep the 852.5 m light path and its quadratic spacing.
                        // Sample the centre of each interval. Sampling its far
                        // end misses much of the density around a lit edge.
                        const float unit = .8525 / 16;
                        for (int s = 1; s <= 4; s++)
                        {
                            float width = (2 * s - 1) * unit;
                            float mid = s * s * unit - .5 * width;
                            deep += Mass(p + _LabSun.xyz * mid, cover, dull, bodyMip, curlFade, false) * width;
                        }
                        float h = saturate((p.y - 1.1) / 1.6);
                        float thick = mass * 17 * span;
                        float past = exp(-thick);
                        // Light scattered many times goes further than light scattered once.
                        float reach = max(exp(-deep * 21), .38 * exp(-deep * 5.2));
                        float powder = 1 - .62 * exp(-mass * 9);
                        float3 glow = _LabKey.rgb * (reach * phase * powder * 5.2) + lerp(_LabSide.rgb * 1.05 + _LabKey.rgb * .10, _LabUp.rgb * 1.5 + _LabKey.rgb * .16, h);
                        light += cut * (1 - past) * glow;
                        far += t * cut * (1 - past); seen += cut * (1 - past);
                        cut *= past;
                    }
                    // Distant banks sink into the air in front of them.
                    float veil = 1 - exp(-(far / max(1e-3, seen)) * .021 * mist * .5);
                    light = lerp(light, sky * (1 - cut), saturate(veil));
                }
                float3 color = sky * cut + light;
                if (ray.y > .004 && rain > 0)
                {
                    // Torn bellies under a closed deck, seen by their thickness.
                    float2 low = ray.xz * (1.2 / (ray.y + .06)) - _LabDeck.xy * 10;
                    float torn = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(low.x * .2, .63, low.y * .2), 0).r * .62
                               + SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(low.x * .7, .27, low.y * .7), 0).r * .38;
                    color *= lerp(1, .42 + 1.16 * torn, rain * smoothstep(.0, .22, ray.y));
                }
                if (ray.y < 0) color = lerp(color, _LabDown.rgb, saturate(-ray.y * 4));
                return half4(color, cut);
            }
            ENDHLSL
        }
    }
}
