Shader "Labyrinth/Resolve"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Canvas"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Resolve
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _LabResolve;

            half4 ReadScene(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
            }

            half4 Resolve(Varyings input) : SV_Target
            {
                uint width, height;
                _BlitTexture.GetDimensions(width, height);
                float2 size = float2(width, height), stepUV = rcp(size);
                // Stay a little closer to each texel centre. Keep the
                // transition continuous as a rope crosses a pixel.
                float2 uv = input.texcoord;
                float2 f = frac(uv * size - .5);
                uv += f * (1 - f) * (2 * f - 1) * stepUV * (.65 * _LabResolve);
                half4 c = ReadScene(uv);
                half3 l = ReadScene(uv - float2(stepUV.x, 0)).rgb;
                half3 r = ReadScene(uv + float2(stepUV.x, 0)).rgb;
                half3 a = ReadScene(uv - float2(0, stepUV.y)).rgb;
                half3 b = ReadScene(uv + float2(0, stepUV.y)).rgb;
                // Limit halos in linear light. A dark edge against a
                // bright sky can lose at most 8% of its darkest sample.
                half3 low = min(c.rgb, min(min(l, r), min(a, b)));
                half3 high = max(c.rgb, max(max(l, r), max(a, b)));
                half3 span = high - low;
                c.rgb += (.45h * (half)_LabResolve) * (c.rgb - .25h * (l + r + a + b));
                c.rgb = clamp(c.rgb, max(low - .035h * span, .92h * low), high + .055h * span);
                return c;
            }
            ENDHLSL
        }
    }
}
