Shader "Labyrinth/Rock"
{
    // Scanned rocks, logs and plants set down on the land. The scan gives the
    // shape and the broad colour, the tiling library the grain up close.
    Properties
    {
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _Mask ("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthWind.hlsl"
        #include "LabyrinthScan.hlsl"

        #include "LabyrinthLand.hlsl"

        float4 _RockGrain;          // slice of the library for close up or -1, takes moss, see Props.Grain for z and w
        TEXTURE2D(_LabFacts);       // w: moisture, see CoverMap
        SAMPLER(sampler_LabFacts);

        struct RockVertex
        {
            float4 position : POSITION;
            float4 frame : NORMAL;
            float4 sway : COLOR;        // wind, open sky, phase, light let through
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct RockVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float3 tangent : TEXCOORD2;
            float4 uv : TEXCOORD3;      // page, height above its foot, light let through
            float4 tint : TEXCOORD4;    // brightness, dampness, moss, open sky
        };

        float3 Swayed(float3 p, float4 sway, float3 foot)
        {
            float gust = GustAt(foot.xz), beat = _LabWind.w * 2.3 + sway.z * 6.28 + dot(foot.xz, float2(.7, .9));
            float2 push = Downwind() * (gust * (.10 + .05 * sin(beat * .7))) + float2(sin(beat * 1.9), cos(beat * 1.6)) * (.018 * gust);
            p.xz += push * sway.x;
            p.y -= dot(push, push) * sway.x * .8;
            return p;
        }

        RockVaryings RockVertexMain(RockVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            RockVaryings o;
            float3 local = ScanPosition(v.position), foot = TransformObjectToWorld(float3(0, 0, 0));
            o.world = TransformObjectToWorld(local);
            o.normal = TransformObjectToWorldNormal(ScanNormal(v.frame));
            o.tangent = TransformObjectToWorldNormal(ScanTangent(v.frame));
            if (_ScanSpan.w > .5) o.world = Swayed(o.world, v.sway, foot);
            o.clip = TransformWorldToHClip(o.world);
            o.uv = float4(v.uv, local.y, v.sway.w);
            // The survey's moisture feeds the moss. Past its map, a middling day.
            float moist = SAMPLE_TEXTURE2D_LOD(_LabFacts, sampler_LabFacts, foot.xz / COVER_METRES, 0).w;
            moist = lerp(moist, .45, smoothstep(40, 46, distance(foot.xz, _WorldSpaceCameraPos.xz)));
            // Cobbles were scanned washed and dry. Out here dust and earth dull them.
            float dull = abs(_RockGrain.x - SKIN_GRANITE) < .5 && _RockGrain.z < .5 && _ScanSpan.y < .25 ? .58 : 1;
            o.tint = float4(dull * (.84 + .32 * Hash12(foot.xz * 3.1)), smoothstep(.90, .99, moist), smoothstep(.30, .85, moist) * _RockGrain.y, v.sway.y);
            return o;
        }

        struct RockDepth { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
        half4 RockDepthFragment(RockDepth i) : SV_Target
        {
            #if defined(_LEAVES)
                clip(SAMPLE_TEXTURE2D_ARRAY(_ScanColour, sampler_ScanColour, i.uv, _ScanLow.w).a - .5);
            #endif
            return 0;
        }
        ENDHLSL

        Pass
        {
            Name "Rock"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            AlphaToMask [_Mask]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _LEAVES
            #pragma vertex RockVertexMain
            #pragma fragment RockFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 RockFragment(RockVaryings i) : SV_Target
            {
                float3 p = i.world, eye = _WorldSpaceCameraPos - p;
                float away = length(eye);
                eye /= max(1e-3, away);
                float4 colour = SAMPLE_TEXTURE2D_ARRAY(_ScanColour, sampler_ScanColour, i.uv.xy, _ScanLow.w);
                float4 slope = SAMPLE_TEXTURE2D_ARRAY(_ScanSlope, sampler_ScanSlope, i.uv.xy, _ScanLow.w);
                float3 n = normalize(i.normal);
                Matter m;
                half cover = 1;
                #if defined(_LEAVES)
                    cover = saturate((colour.a - .5) / max(fwidth(colour.a), .001) + .5);
                    clip(cover - .02);
                    if (dot(n, eye) < 0) n = -n;
                #endif
                m.normal = ScanShadingNormal(slope, n, i.tangent);
                m.albedo = colour.rgb * i.tint.x;
                m.rough = slope.z;
                m.shelter = slope.w * lerp(i.tint.w, 1, .5);
                m.shine = .035;
                m.through = 0;
                float above = p.y - _LabHaze.w, wet = _LabWet.y * saturate(.35 + n.y);
                #if defined(_LEAVES)
                    m.through = i.uv.w * .8;
                    m.shelter *= lerp(.45, 1, saturate(i.uv.z * 4));
                    m.normal = normalize(lerp(m.normal, float3(0, 1, 0), .25));
                #else
                    // The library's grain where the scan runs out of texels.
                    float close = smoothstep(9, 2.5, away);
                    float3 dx = ddx(p), dy = ddy(p);
                    float3 wall = abs(n);
                    bool flatwise = wall.y > wall.x && wall.y > wall.z, across = wall.x > wall.z;
                    float2 at = flatwise ? p.xz : across ? p.zy : p.xy;
                    [branch] if (_RockGrain.x >= 0 && close > .01)
                    {
                        float2 ax = flatwise ? dx.xz : across ? dx.zy : dx.xy, ay = flatwise ? dy.xz : across ? dy.zy : dy.xy;
                        float4 rate = _LabSkinRate[(int)_RockGrain.x];
                        float2 uv = at * (rate.x * 1.7);
                        float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv, rate.z, ax * rate.x * 1.7, ay * rate.x * 1.7);
                        float4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, uv, rate.z, ax * rate.x * 1.7, ay * rate.x * 1.7);
                        m.albedo *= lerp(1, .62 + .76 * a.a, close * .8);
                        float2 s = (b.xy * 2 - 1) * (close * .8);
                        float3 push = flatwise ? float3(s.x, 0, s.y) : across ? float3(0, s.y, s.x) : float3(s.x, s.y, 0);
                        m.normal = normalize(m.normal + push - n * dot(push, n));
                        m.shelter *= lerp(1, b.w, close * .6);
                        m.rough = lerp(m.rough, b.z, close * .5);
                    }
                    // Moss settles on top where it stays damp, soil at the foot.
                    float grown = Patch(p.xz * 1.7 + p.y) * .5 + Patch(p.xz * 5.1 - p.y * 2) * .5;
                    float moss = i.tint.z * smoothstep(.45, .75, n.y * .75 + grown * .5) * smoothstep(1.2, 3, above);
                    m.albedo = lerp(m.albedo, half3(.045, .062, .016) * (.6 + .8 * grown), moss * .85);
                    m.rough = lerp(m.rough, .95, moss);
                    float buried = smoothstep(.16, -.03, i.uv.z + .10 * (grown - .5));
                    m.albedo = lerp(m.albedo, m.albedo * half3(.62, .55, .46), buried);
                    m.shelter *= lerp(1, .55, smoothstep(.25, 0, i.uv.z));
                    // Dark and bare below the tide's reach, green slime just there.
                    // A net or a cask came later. Neither tide nor brook wets it.
                    float lies = 1 - _RockGrain.z;
                    float tide = lies * smoothstep(1.15, .35, above + .35 * (grown - .5));
                    m.albedo = lerp(m.albedo, m.albedo * half3(.42, .46, .40), tide);
                    m.albedo = lerp(m.albedo, half3(.030, .040, .014), .55 * lies * smoothstep(.55, .1, above + .3 * (grown - .5)) * grown);
                    m.rough = lerp(m.rough, .30, tide * .8);
                    // Brook stones are wet as far as the water splashes.
                    wet = max(wet, lies * i.tint.y * smoothstep(.34, .10, i.uv.z + .12 * (grown - .5)));
                #endif
                m.albedo *= lerp(1, .58, wet);
                m.rough = lerp(m.rough, .28, wet * .8);
                // Cord soaks the rain up and only darkens.
                m.shine *= 1 - _RockGrain.w;
                #if defined(_LEAVES)
                    half shade = KeyShade(p, n);
                #else
                    half shade = KeyShade(p, n, 0);
                #endif
                half3 color = Shine(m, eye, shade) + LampLight(p, i.clip, m.normal, m.albedo);
                return half4(Develop(Through(color, p)), cover);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _LEAVES
            #pragma vertex RockCast
            #pragma fragment RockDepthFragment
            float3 _LightDirection;
            RockDepth RockCast(RockVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                RockDepth o;
                float3 p = TransformObjectToWorld(ScanPosition(v.position)), n = TransformObjectToWorldNormal(ScanNormal(v.frame));
                if (_ScanSpan.w > .5) p = Swayed(p, v.sway, TransformObjectToWorld(float3(0, 0, 0)));
                o.uv = v.uv;
                o.clip = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.clip.z = min(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    o.clip.z = max(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
