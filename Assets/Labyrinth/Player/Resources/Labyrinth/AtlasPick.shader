Shader "Hidden/Labyrinth/Survey hit"
{
    Properties
    {
        _Cull ("Cull", Float) = 2
        _Cutouts ("Coverage", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PickVertex
            #pragma fragment PickFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Draw only on an explicit scene click. Preserve the existing
            // district vertex contract, including holes in moving leaf cards.
            TEXTURE2D(_Cutouts);
            SAMPLER(sampler_Cutouts);
            float4x4 _SurveyVP;
            float4 _SurveyCrop, _SurveyEye, _SurveyWeather;
            float _SurveyDraw, _SurveyCards;

            struct Source
            {
                uint vertex : SV_VertexID;
                float4 position : POSITION;
                float4 tint : COLOR;
                float4 detail : TEXCOORD0;
            };
            struct Target
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 card : TEXCOORD1;
                nointerpolation uint key : TEXCOORD2;
            };

            Target PickVertex(Source v)
            {
                Target o;
                float3 p = TransformObjectToWorld(v.position.xyz);
                uint family = (uint)round(v.tint.a * 255);
                uint mark = (uint)round(saturate(v.detail.w) * 255);
                float2 wind = _SurveyWeather.xy;
                float strength = length(wind);
                float2 dir = strength < .03162 ? float2(.6,.8) : wind / strength;
                float t = _SurveyWeather.w;
                // Match LabyrinthDistrict's depth silhouette. The inspect
                // pass uses no lighting, fog, shadows or interaction proxies.
                if (family == 6u)
                {
                    float2 crosswind = float2(.8 * dir.x + .6 * dir.y, .8 * dir.y - .6 * dir.x);
                    float3 phase = float3(dot(p.xz,dir)*1.13, dot(p.xz,crosswind)*2.71,
                        dot(p.xz,float2(-dir.y,dir.x))*4.23) - t * float3(2.73,4.65,5.91);
                    p.y += dot(sin(phase),float3(.042,.019,.009)) * (.46 + .54 * saturate(strength/11));
                }
                if (family == 4u && v.detail.x > 0)
                {
                    float phase = dot(p.xz,float2(.19,.14)) - t * 1.37;
                    float flex = .085 * sin(phase + p.y * .4) + .026 * sin(3.11 * phase + p.y * 1.8);
                    p.xz += dir * flex * v.detail.x * saturate(strength/8);
                }
                if (family == 3u && v.detail.z == 0 && v.detail.x > 0)
                {
                    float reach = v.detail.x, speed = saturate(strength * .1);
                    float phase = reach * 10.7 + p.y * .54 - t * (3.8 + 4.7 * speed);
                    float billow = .126 * sin(phase) + .033 * sin(2.37 * phase);
                    p.z += reach * (.073 * clamp(wind.y * .1, -1, 1) + billow * speed);
                    p.y += reach * (.053 * sin(phase * .83) * speed - .19 * (1 - speed));
                }
                o.world = p;
                o.clip = mul(_SurveyVP, float4(p, 1));
                o.clip.xy = (o.clip.xy - _SurveyCrop.xy * o.clip.w) * _SurveyCrop.zw;
                if (family == 1u && mark == 17u) family = 8u;
                o.card = 0;
                if (_SurveyCards > 0)
                {
                    uint tag = mark - 1u, corner = tag & 3u;
                    bool meadow = (tag & 32u) != 0u;
                    o.card = float4(corner == 1u || corner == 2u ? 1 : 0, corner >= 2u ? 1 : 0,
                        (tag >> 2u) & 3u, meadow ? smoothstep(55,74,length(_SurveyEye.xyz-p)) : 0);
                    if (meadow) family = 9u;
                }
                // One combined wildlife mesh. A vertex from the winning
                // triangle identifies its posed body without per-frame tags.
                o.key = _SurveyDraw < 0 ? (32768u | v.vertex) :
                    ((uint)_SurveyDraw * 16u + (family & 15u));
                return o;
            }

            float4 PickFragment(Target i) : SV_Target
            {
                if (_SurveyCards > 0)
                {
                    uint kind = (uint)round(i.card.z);
                    float coverage = SAMPLE_TEXTURE2D(_Cutouts,sampler_Cutouts,i.card.xy)[kind];
                    float2 footprint = fwidth(i.card.xy);
                    float limit = lerp(kind == 1u ? .37 : .34, .49,
                        smoothstep(.14,.39,max(footprint.x, footprint.y)));
                    clip(coverage - lerp(limit,1.02,i.card.w));
                }
                // RG packs an 11-bit draw and 4-bit surface, or a wildlife
                // flag and 15-bit vertex index. BA stores square
                // root distance for greater precision near the observer.
                uint key = i.key;
                uint d = (uint)round(sqrt(saturate(length(_SurveyEye.xyz - i.world) / _SurveyEye.w)) * 65535);
                return float4(key >> 8u, key & 255u, d >> 8u, d & 255u) / 255.0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
