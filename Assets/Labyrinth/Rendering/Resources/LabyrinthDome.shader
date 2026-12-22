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

            struct DomeVaryings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };

            DomeVaryings DomeVertex(uint id : SV_VertexID)
            {
                DomeVaryings o;
                float2 p = float2(id == 1 ? 3 : -1, id == 2 ? 3 : -1);
                o.clip = float4(p, 0, 1);
                o.uv = p * .5 + .5;
                return o;
            }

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

            // Kilometres above the ground, in a layer from 1.1 to 2.7.
            float Mass(float3 p, float cover, bool fine)
            {
                float h = saturate((p.y - 1.1) / 1.6);
                float2 drift = _LabDeck.xy;
                float4 broad = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(p.x * .10 + drift.x, .31, p.z * .10 + drift.y), 0);
                float4 body = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, float3(p.x * .48 + drift.x * 4, p.y * .55, p.z * .48 + drift.y * 4), 0);
                float base = broad.r * .62 + body.r * .38;
                float edge = 1 - cover;
                float round = saturate(h * 7) * saturate((1 - h) * 1.9);
                float mass = saturate((base * (.42 + .58 * round) - edge * .72) * 3.1) * round;
                if (fine && mass > 0)
                {
                    float4 curl = SAMPLE_TEXTURE3D_LOD(_LabNoise, sampler_LabNoise, p * 1.55 + float3(drift.x * 4, 0, drift.y * 4), 0);
                    mass = saturate(mass - (1 - curl.g) * .42 * (1 - mass));
                }
                return mass;
            }

            half4 DomeFragment(DomeVaryings i) : SV_Target
            {
                float turn = i.uv.x * 6.2831853, v = i.uv.y;
                float up = (v - .125) / .875;
                float rise = v >= .125 ? up * up * 1.5707963 : -(1 - v / .125) * (1 - v / .125) * 1.5707963;
                float3 ray = float3(cos(turn) * cos(rise), sin(rise), sin(turn) * cos(rise));
                float mist = _LabSide.w, rain = _LabWet.x, night = _LabWet.w;
                float3 sun = float3(_LabSun.xyz) * (_LabSun.w > .5 ? 1 : -1);
                float power = _LabUp.w;
                float3 sky = ClearSky(normalize(float3(ray.x, max(.004, ray.y), ray.z)), sun, mist) * power;
                sky += float3(.0011, .0017, .0029) * night * _LabWet.z;
                float3 even = _LabUp.rgb * .92;
                sky = lerp(sky, even * lerp(.82, 1.12, saturate(ray.y * 2)), .96 * rain);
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
                    float away = min(furthest, nearest + 14), span = (away - nearest) / 44;
                    float t = nearest + span * Hash12(i.clip.xy);
                    float facing = dot(ray, _LabSun.xyz);
                    float phase = .55 * (1 - .36) / pow(1.36 - 1.2 * facing, 1.5) + .45 * (1 - .04) / pow(1.04 + .4 * facing, 1.5);
                    phase *= .0795775 * 9;
                    float far = 0, seen = 0;
                    for (int k = 0; k < 44 && cut > .02; k++, t += span)
                    {
                        float3 p = ray * t;
                        p.y = p.y + (p.x * p.x + p.z * p.z) / (2 * GROUND);
                        float mass = Mass(p, cover, true);
                        if (mass <= .001) continue;
                        float deep = 0;
                        for (int s = 1; s <= 5; s++) deep += Mass(p + _LabSun.xyz * (.055 * s * s * .62), cover, false) * .055 * (2 * s - 1) * .62;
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
                if (ray.y < 0) color = lerp(color, _LabDown.rgb, saturate(-ray.y * 4));
                return half4(color, cut);
            }
            ENDHLSL
        }
        Pass
        {
            // The camera's own view of it.
            Name "Sky"
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "LabyrinthFrame.hlsl"

            struct SkyVaryings { float4 clip : SV_POSITION; float3 ray : TEXCOORD0; };

            SkyVaryings SkyVertex(float4 position : POSITION)
            {
                SkyVaryings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.ray = position.xyz;
                return o;
            }

            half4 SkyFragment(SkyVaryings i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                half4 seen = SAMPLE_TEXTURE2D_LOD(_LabDome, sampler_LabDome, DomeUV(ray), 0);
                half3 color = seen.rgb;
                half open = seen.a * seen.a;
                float apart = length(ray - _LabSun.xyz);
                if (_LabSun.w > .5) color += _LabKey.rgb * (open * 60 * (1 - smoothstep(.0085, .0105, apart)));
                else
                {
                    color += half3(.9, .96, 1) * (open * .5 * _LabWet.w * (1 - smoothstep(.0112, .0124, apart)));
                    float3 q = ray * 260;
                    float3 cell = floor(q);
                    float size = Hash12(cell.xy + cell.z * 17.13);
                    float spark = 1 - smoothstep(.02, .2, length(frac(q) - .5));
                    color += spark * smoothstep(.985, 1, size) * _LabWet.w * open * saturate(ray.y * 5) * .55;
                }
                return half4(Develop(color), 1);
            }
            ENDHLSL
        }
    }
}
