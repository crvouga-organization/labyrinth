Shader "Labyrinth/High Water Sky"
{
    // What the camera sees of the dome, with the sun, the moon and the stars
    // drawn sharp behind the clouds.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Pass
        {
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
                // Slide the picture of the clouds at the height of their bellies.
                float lift = max(.05, ray.y);
                float3 slid = normalize(float3(ray.xz * (1.4 / lift) - _LabSlide.xy, 1.4).xzy);
                slid = lerp(ray, slid, step(.05, ray.y));
                // Longitude wraps by a whole turn. On WebGL over AGX a
                // literal zero can blur pairs of pixels across that jump.
                // A negative level clamps to the same finest mip.
                half4 seen = SAMPLE_TEXTURE2D_LOD(_LabDome, sampler_LabDome, DomeUV(slid), -1);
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
                [branch] if (_LabSwell.w > 0) color = Depths(normalize(i.ray));
                return half4(Develop(color), 1);
            }
            ENDHLSL
        }
    }
}
