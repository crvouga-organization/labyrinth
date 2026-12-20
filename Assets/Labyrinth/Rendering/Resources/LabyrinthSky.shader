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
            };

            SkyVaryings SkyVertex(float4 position : POSITION)
            {
                SkyVaryings o;
                o.clip = TransformObjectToHClip(position.xyz);
                o.ray = position.xyz;
                return o;
            }

            half4 SkyFragment(SkyVaryings input) : SV_Target
            {
                float3 ray = normalize(input.ray);
                float facing = dot(ray, _SkySun.xyz);
                float day = _SkySun.w;
                float sky = smoothstep(-0.02, 0.08, ray.y);
                // Keep the sun's shadow anchored to the broad mass. Break the
                // silhouette at a finer scale and look a short distance toward
                // the light to tell open rims from the undersides of banks.
                float2 uv = CloudUV(_WorldSpaceCameraPos, ray);
                half4 field = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, uv);
                // The 3:4:5 rotation times five closes both integer repeats
                // when the accumulated wind wraps the deck coordinates.
                half4 edgeField = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, FoldField(uv) * 5.0);
                half shade = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, uv + _SkySun.xz * 0.011).r;
                field.r += 0.146 * (edgeField.r - 0.5) + 0.047 * (edgeField.a - 0.5);
                field.a = edgeField.b;
                half cover = CloudCover(field.r) * smoothstep(0.022, 0.162, ray.y);
                half sunlight = saturate(0.26 + (field.r - shade) * 5.8 + 0.36 * _SkySun.y);
                float discDistance = length(ray - _SkySun.xyz);
                float edge = max(0.00025, fwidth(discDistance));
                float sun = 1 - smoothstep(0.007 - edge, 0.007 + edge, discDistance);
                float moon = 1 - smoothstep(0.015 - edge, 0.015 + edge, length(ray + _SkySun.xyz));
                half3 color = Vault(ray.y, facing);
                half3 gold = lerp(half3(1.0, 0.88, 0.58), half3(1.0, 0.48, 0.13), _Air.y);
                float glow = 0.55 / (1 + 46 * (1 - facing)) + 1.31 / (1 + 1610 * (1 - facing));
                color += sky * gold * (glow * smoothstep(-0.14, 0.015, _SkySun.y) + 5.2 * sun) * (1 - 0.83 * _Weather.z);
                color += sky * half3(0.48, 0.64, 0.94) * (moon + 0.12 * pow(saturate(-facing), 85.0));
                float2 star = ray.xz * 318.0 / max(0.44, ray.y + 0.34);
                float size = CellSeed(floor(star));
                float spark = (1 - smoothstep(0.01, 0.23, length(frac(star) - 0.5))) * smoothstep(0.991, 1, size);
                color += spark * (1 - day) * smoothstep(0.15, 0.46, ray.y) * 0.65;
                color = lerp(color, CloudLight(field, cover, facing, sunlight), cover * 0.965);
                return half4(Expose(color), 1);
            }
            ENDHLSL
        }
    }
}
