Shader "Labyrinth/High Water Sky"
{
    Properties
    {
        [HideInInspector] _SkySun ("Sun", Vector) = (0, 1, 0, 1)
        [HideInInspector] _Weather ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Air ("Air", Vector) = (0.002, 0, 0.45, -6.18)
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
                float cover = CloudCover(_WorldSpaceCameraPos, ray) * smoothstep(0.016, 0.22, ray.y);
                float discDistance = length(ray - _SkySun.xyz);
                float edge = max(0.00025, fwidth(discDistance));
                float sun = 1 - smoothstep(0.013 - edge, 0.013 + edge, discDistance);
                float moon = 1 - smoothstep(0.015 - edge, 0.015 + edge, length(ray + _SkySun.xyz));
                half3 color = Vault(ray.y);
                half3 gold = lerp(half3(1.0, 0.88, 0.58), half3(1.0, 0.48, 0.13), _Air.y);
                float glow = pow(saturate(facing), 22.0) * 0.19 + pow(saturate(facing), 370.0) * 0.67;
                color += sky * gold * (glow + 3.1 * sun) * (1 - 0.71 * _Weather.z);
                color += sky * half3(0.48, 0.64, 0.94) * (moon + 0.12 * pow(saturate(-facing), 85.0));
                float2 star = ray.xz * 318.0 / max(0.44, ray.y + 0.34);
                float size = CellSeed(floor(star));
                float spark = (1 - smoothstep(0.01, 0.23, length(frac(star) - 0.5))) * smoothstep(0.991, 1, size);
                color += spark * (1 - day) * smoothstep(0.15, 0.46, ray.y) * 0.65;
                half3 shade = lerp(half3(0.026, 0.043, 0.073), half3(0.54, 0.639, 0.71), day);
                half3 lit = lerp(shade, half3(1.0, 0.95, 0.82), day * (1 - _Weather.z));
                half3 cloud = lerp(shade, lit, saturate(1.17 - cover + 0.59 * facing));
                color = lerp(color, cloud, cover * 0.92);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
