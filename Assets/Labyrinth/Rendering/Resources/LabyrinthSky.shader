Shader "Labyrinth/High Water Sky"
{
    Properties
    {
        [HideInInspector] _SkySun ("Sun", Vector) = (0, 1, 0, 1)
        [HideInInspector] _Weather ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Air ("Air", Vector) = (0.002, 0, 0.45, -6.18)
        [HideInInspector] _CloudDeck ("Cloud deck", Vector) = (0, 0, 0.00051, 164)
        [HideInInspector] [NoScaleOffset] _Clouds ("Cumulus", 2D) = "" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "LabyrinthLight.hlsl"

            struct SkyVaryings
            {
                float4 clip : SV_POSITION;
                float3 ray : TEXCOORD0;
                nointerpolation half4 high : TEXCOORD1;
                nointerpolation half4 band : TEXCOORD2;
                nointerpolation half4 shade : TEXCOORD3;
                nointerpolation half4 white : TEXCOORD4;
                nointerpolation half3 gold : TEXCOORD5;
            };

            SkyVaryings SkyVertex(float4 position : POSITION)
            {
                SkyVaryings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.ray = position.xyz;
                // The deck of clouds is a single draw. The whole sky shares
                // these colours, even at the horizon through rain and dusk.
                half day = _SkySun.w;
                o.high = half4(Zenith(), day * (1 - _Weather.z));
                o.band = half4(Horizon(), smoothstep(-0.14, 0.015, _SkySun.y));
                o.shade = half4(lerp(half3(0.021, 0.035, 0.061), half3(0.394, 0.507, 0.629), day),
                                1.32 - 0.33 * _Weather.z);
                o.white = half4(lerp(half3(1.57, 1.49, 1.32), half3(1.56, 0.94, 0.55), _Air.y),
                                day * (1 - 0.91 * _Weather.z));
                o.gold = lerp(half3(1.0, 0.88, 0.58), half3(1.0, 0.48, 0.13), _Air.y) * (1 - 0.83 * _Weather.z);
                return o;
            }

            half4 SkyFragment(SkyVaryings input) : SV_Target
            {
                float3 ray = normalize(input.ray);
                float facing = dot(ray, _SkySun.xyz);
                float sky = smoothstep(-0.02, 0.08, ray.y);
                // Blue and alpha carry the mass gradient across a cloud
                // bank. Project it onto the live sun direction. The 3:4:5
                // rotation at twenty times the frequency stays periodic even
                // as accumulated wind travel wraps the deck coordinates.
                float2 uv = CloudUV(_WorldSpaceCameraPos, ray);
                half4 field = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, uv);
                half2 wisp = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, FoldField(uv) * 20).rb;
                half detail = 0.123 * (wisp.x - 0.5) + 0.161 * (wisp.y - 0.5);
                half cover = CloudCover(field.r + detail) * smoothstep(0.022, 0.162, ray.y);
                half slope = dot(field.ba - 0.5, _SkySun.xz);
                half sunlight = saturate(0.26 + (slope + detail) * 5.8 + 0.36 * _SkySun.y);
                half3 shade = input.shade.rgb * (input.shade.w - 0.54 * field.g);
                half rim = saturate((0.39 + 0.43 * saturate(facing)) * (1 - cover) +
                                    0.63 * sunlight + 0.41 * field.r + 0.19 * wisp.x - 0.24);
                half3 cloud = lerp(shade, input.white.rgb, rim * input.white.w);

                half3 color = SkyGradient(input.high.rgb, input.band.rgb, input.high.w, ray.y, facing);
                float glow = 0.55 / (1 + 46 * (1 - facing)) + 1.31 / (1 + 1610 * (1 - facing));
                color += sky * input.gold * (glow * input.band.w);
                // Use the visible disc for the same hemisphere as the key.
                bool day = _SkySun.y >= 0;
                float separation = length(ray - (day ? _SkySun.xyz : -_SkySun.xyz));
                float radius = day ? 0.007 : 0.015;
                float edge = max(0.00025, fwidth(separation));
                float disc = 1 - smoothstep(radius - edge, radius + edge, separation);
                if (day) color += sky * disc * (5.2 * input.gold);
                else
                {
                    color += sky * half3(0.48, 0.64, 0.94) * (disc + 0.12 * exp2(-123.0 * (1 + facing)));
                    float2 star = ray.xz * 318.0 / max(0.44, ray.y + 0.34);
                    float size = CellSeed(floor(star));
                    float spark = (1 - smoothstep(0.01, 0.23, length(frac(star) - 0.5))) * smoothstep(0.991, 1, size);
                    color += spark * saturate(-10 * _SkySun.y) * smoothstep(0.15, 0.46, ray.y) * 0.65;
                }
                return half4(Expose(lerp(color, cloud, cover * 0.965)), 1);
            }
            ENDHLSL
        }
    }
}
