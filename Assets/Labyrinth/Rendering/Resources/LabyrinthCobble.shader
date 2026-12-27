Shader "Labyrinth/Cobble"
{
    // Stones that lie in the brooks, from WaterBrook. Too small for a scan of
    // their own, they take the library's rock.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        struct CobbleIn
        {
            float4 position : POSITION;
            float4 facts : COLOR;       // normal, tone
            float4 more : TEXCOORD0;    // metres over the water + .5, moss, metres over the bed
        };
        ENDHLSL
        Pass
        {
            Name "Cobble"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CobbleVertex
            #pragma fragment CobbleFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            struct CobbleVaryings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 facts : TEXCOORD1;
                float4 more : TEXCOORD2;
            };

            CobbleVaryings CobbleVertex(CobbleIn v)
            {
                CobbleVaryings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.facts = float4(v.facts.xyz * 2 - 1, v.facts.w);
                o.more = v.more;
                return o;
            }

            half4 CobbleFragment(CobbleVaryings i) : SV_Target
            {
                float3 p = i.world, eye = _WorldSpaceCameraPos - p, n = normalize(i.facts.xyz), wall = abs(n);
                float away = length(eye);
                eye /= max(1e-3, away);
                bool flatwise = wall.y > wall.x && wall.y > wall.z, across = wall.x > wall.z;
                float3 dx = ddx(p), dy = ddy(p);
                float2 at = flatwise ? p.xz : across ? p.zy : p.xy;
                float2 ax = flatwise ? dx.xz : across ? dx.zy : dx.xy, ay = flatwise ? dy.xz : across ? dy.zy : dy.xy;
                Skin s = TakeSkin(at * 1.6 + i.facts.w * 17, ax * 1.6, ay * 1.6, away, i.facts.w > .55 ? SKIN_GRANITE : SKIN_CLIFF);
                float grown = Patch(p.xz * 5.3 + p.y * 3) * .6 + Patch(p.xz * 13 - p.y * 7) * .4;
                Matter m;
                m.albedo = s.albedo * lerp(.75, 1.45, frac(i.facts.w * 7.3));
                float2 push = s.slope * .55;
                float3 bend = flatwise ? float3(push.x, 0, push.y) : across ? float3(0, push.y, push.x) : float3(push.x, push.y, 0);
                m.normal = normalize(n + bend - n * dot(bend, n));
                m.rough = s.rough;
                float above = i.more.x - .5, moss = i.more.y * smoothstep(.45, .8, n.y * .7 + grown * .6) * smoothstep(.02, .10, above);
                m.albedo = lerp(m.albedo, half3(.042, .060, .015) * (.6 + .8 * grown), moss * .9);
                m.rough = lerp(m.rough, .95, moss);
                // Spray keeps them dark a hand above the water. Slime below.
                float wet = max(_LabWet.y * saturate(.35 + n.y), smoothstep(.13, .02, above + .09 * (grown - .5)));
                m.albedo = lerp(m.albedo, m.albedo * half3(.60, .66, .46), smoothstep(.02, -.10, above) * .8);
                m.albedo *= lerp(1, .64, wet);
                m.rough = lerp(m.rough, .40, wet * .85);
                m.normal = normalize(lerp(m.normal, n, wet * .5));
                m.shelter = s.shelter * lerp(.45, 1, saturate(i.more.z * 3.5)) * (.75 + .25 * n.y);
                m.shine = .035;
                m.through = 0;
                if (i.more.w > .5)
                {
                    m.albedo = lerp(half3(.019, .041, .008), half3(.098, .145, .022), i.facts.w) * (.5 + .65 * saturate(i.more.z * 5));
                    m.through = .32;
                    m.rough = .68;
                }
                // Water keeps them clear of snow as far as it leaps.
                _Swept = _LabLand.w > .5 ? .25 : smoothstep(.20, .05, above);
                half3 color = Shine(m, eye, KeyShade(p, n)) + LampLight(p, i.clip, m.normal, m.albedo);
                return half4(Develop(Through(color, p)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            // On the bed, on the bank and on one another.
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            // Cancel URP's constant depth unit. Keep the light's slope bias.
            Offset 0, -1
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CobbleCast
            #pragma fragment CobbleDepth
            float3 _LightDirection;
            struct CobbleShade { float4 clip : SV_POSITION; };
            CobbleShade CobbleCast(CobbleIn v)
            {
                CobbleShade o;
                float3 p = TransformObjectToWorld(v.position.xyz);
                o.clip = TransformWorldToHClip(ApplyShadowBias(p, v.facts.xyz * 2 - 1, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.clip.z = min(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    o.clip.z = max(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 CobbleDepth(CobbleShade i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
