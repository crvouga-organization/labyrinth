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
                o.shade = half4(lerp(half3(0.012, 0.024, 0.046), half3(0.265, 0.351, 0.46), day),
                                1.44 - 0.44 * _Weather.z);
                o.white = half4(lerp(half3(1.95, 1.87, 1.76), half3(2.22, 0.86, 0.266), _Air.y * _Air.y),
                                day * (1 - 0.94 * _Weather.z));
                o.gold = lerp(half3(1.0, 0.89, 0.665), half3(1.0, 0.386, 0.055), _Air.y) * (1 - 0.83 * _Weather.z);
                return o;
            }

            half4 SkyFragment(SkyVaryings input) : SV_Target
            {
                float3 ray = normalize(input.ray);
                float facing = dot(ray, _SkySun.xyz);
                float sky = smoothstep(-0.02, 0.08, ray.y);
                // Blue and alpha carry the mass gradient across a cloud
                // bank. Project it onto the sun to light the rim, and toward
                // the eye to open the near edge. A 3:4:5 rotation of wisps
                // at ten times the frequency stays periodic even
                // as accumulated wind travel wraps the deck coordinates.
                float2 uv = CloudUV(_WorldSpaceCameraPos, ray);
                half4 field = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, uv);
                half4 wisp = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, FoldField(uv) * 10);
                half detail = dot(half2(0.29, 0.115), wisp.rb - 0.5);
                half slope = dot(field.ba - 0.5, _SkySun.xz);
                half relief = dot(field.ba - 0.5, ray.xz);
                half cover = CloudCover(field.r + detail - 0.39 * relief) * smoothstep(0.015, 0.126, ray.y);
                half3 shade = input.shade.rgb * (input.shade.w - 0.74 * field.g);
                half rim = saturate(1.31 - 1.52 * field.r + 2.3 * slope - 0.67 * relief - detail * 1.92 +
                                     (0.34 + 0.52 * saturate(facing)) * (1 - cover));
                half3 cloud = lerp(shade, input.white.rgb, rim * input.white.w);

                half3 color = SkyGradient(input.high.rgb, input.band.rgb, input.high.w, ray.y, facing);
                float glow = 0.38 / (1 + 20 * (1 - facing)) + 1.49 / (1 + 426 * (1 - facing));
                color += sky * input.gold * (glow * input.band.w);
                // Use the visible disc for the same hemisphere as the key.
                bool day = _SkySun.y >= 0;
                float separation = length(ray - (day ? _SkySun.xyz : -_SkySun.xyz));
                float radius = day ? 0.009 : 0.012;
                float edge = max(0.00025, fwidth(separation));
                float disc = 1 - smoothstep(radius - edge, radius + edge, separation);
                if (day) color += sky * disc * half3(9, 8.7, 7.2) * (1 - 0.97 * _Weather.z);
                else
                {
                    color += sky * half3(0.48, 0.64, 0.94) * (disc + 0.073 * exp2(-123.0 * (1 + facing)));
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
