Shader "Labyrinth/Plant"
{
    // Ferns, bushes, herbs and reeds from the painted leaf pages. CoverPlants
    // builds them, CoverScatter says where they stand.
    Properties
    {
        [HideInInspector] _PlantTest ("Depth test", Float) = 4
        [HideInInspector] _PlantWrite ("Write depth", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthLand.hlsl"
        #include "LabyrinthWind.hlsl"

        TEXTURE2D_ARRAY(_LabPage);
        SAMPLER(sampler_LabPage);
        TEXTURE2D_ARRAY(_LabVein);
        SAMPLER(sampler_LabVein);
        TEXTURE2D(_LabFacts);       // w: moisture, see CoverMap
        SAMPLER(sampler_LabFacts);
        float4 _CoverGather;        // the circle all of them stand in: middle, reach
        float4 _CoverPress[8];      // who pushes through: place and reach

        struct PlantVertex
        {
            float4 position : POSITION; // quarters of a metre by four, how far wind moves it
            float4 normal : NORMAL;     // facing, open sky
            float4 along : TANGENT;     // which way the picture runs
            float2 uv : TEXCOORD0;
            float4 trait : COLOR;       // page, phase, skin, a draw of the leaf
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct PlantVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            half4 normal : TEXCOORD1;   // facing, open sky
            half3 along : TEXCOORD2;
            float3 uv : TEXCOORD3;      // place on the page and the page
            half4 tint : TEXCOORD4;     // colour, skin
        };

        float3 PlantBent(float3 p, float3 foot, float sway, float phase)
        {
            float gust = GustAt(foot.xz), beat = _LabWind.w * 2.1 + phase * 6.28 + dot(foot.xz, float2(.7, .9));
            float2 push = Downwind() * (gust * (.20 + .06 * sin(beat * .8))) + float2(sin(beat * 2.3), cos(beat * 1.9)) * (.030 * gust);
            [branch] if (distance(foot, _CoverGather.xyz) < _CoverGather.w + 1)
            for (int k = 0; k < 8; k++)
            {
                if (_CoverPress[k].w == 0) break;
                float2 d = p.xz - _CoverPress[k].xz;
                float near = length(d), pressed = saturate(1.2 - near / max(.01, _CoverPress[k].w)) * step(abs(foot.y - _CoverPress[k].y), 1.2);
                push += d / max(.05, near) * pressed * .42;
            }
            p.xz += push * sway;
            p.y -= dot(push, push) * sway * 1.1;
            return p;
        }

        PlantVaryings PlantVertexMain(PlantVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            PlantVaryings o;
            float3 foot = TransformObjectToWorld(float3(0, 0, 0));
            o.world = PlantBent(TransformObjectToWorld(v.position.xyz * 4), foot, v.position.w, v.trait.y);
            o.normal = half4(TransformObjectToWorldNormal(v.normal.xyz), v.normal.w);
            o.along = TransformObjectToWorldNormal(v.along.xyz);
            o.uv = float3(v.uv, round(v.trait.x * 255));
            // Plants of one kind differ a little, and dry ground bleaches them.
            float own = Hash12(foot.xz * 3.7), moist = SAMPLE_TEXTURE2D_LOD(_LabFacts, sampler_LabFacts, foot.xz / COVER_METRES, 0).w;
            moist = lerp(moist, .5, smoothstep(40, 46, distance(foot.xz, _WorldSpaceCameraPos.xz)));
            float dry = saturate(.75 - 1.1 * moist + .5 * (own - .5) + .9 * step(.88, v.trait.w));
            half3 tint = lerp(half3(.86, .98, .80), half3(1.16, 1.02, .70), saturate(dry * .8)) * (.82 + .36 * Hash12(foot.zx * 2.9 + v.trait.w));
            // Weed comes in dark brown and slick. What lies on top dries to olive.
            tint = lerp(tint, lerp(half3(.050, .030, .015), half3(.150, .108, .046), v.trait.w * v.trait.w), v.trait.z);
            // Pairs of fleshy leaves and glasswort joints are modelled
            // surfaces. Their vertices carry the waxy green and red tips.
            if (v.trait.z > .25 && v.trait.z < .75)
                tint = half3(v.uv, v.trait.w) * (.84 + .29 * own);
            o.tint = half4(tint, v.trait.z);
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }

        // Both passes need the same displacement, clipping and coverage.
        // Only the surviving samples need the second atlas and lighting.
        half4 PaintPlant(PlantVaryings i, bool laying)
        {
            // Cards stand at all angles. Read as coarsely as their short side
            // asks for, a bush far off would close to one flat shape. Only
            // bracken keeps its gaps, and read that finely it is all grain.
            bool bracken = abs(i.uv.z - 4) < .5 && i.uv.x > .5;
            half4 leaf = SAMPLE_TEXTURE2D_ARRAY_BIAS(_LabPage, sampler_LabPage, i.uv.xy, i.uv.z, bracken ? -.5 : -1.25);
            half cover = saturate((leaf.a - .5) / max(fwidth(leaf.a), .06) + .5);
            // Herbs share one page, four by two. The leaves round the root
            // of one droop past the lower edge of its card. They are cut
            // along their length towards the root, not straight across.
            float herb = step(abs(i.uv.z - 10), .5);
            float2 plot = frac(i.uv.xy * float2(4, 2));
            float rise = plot.y - .008 - .13 * abs(plot.x - .5);
            cover *= lerp(1, saturate(rise / max(fwidth(i.uv.y) * 2, .002) + .5), herb);
            // Petals are what is not green there.
            float petal = herb * saturate(5 * max(leaf.b * 1.35, leaf.r * .95) / max(leaf.g, .01) - 5) * smoothstep(.10, .28, max(leaf.r, leaf.b));
            // A ribbon of weed winds down its card and has a wavy edge. Of
            // the page it only takes some grain.
            bool weed = i.tint.a > .75, wax = i.tint.a > .25 && !weed;
            float which = floor(i.uv.x * 8), aside = i.uv.x * 8 - which - .5 - .25 * sin(i.uv.y * (4 + which) + 1.7 * which);
            float half_ = (.15 + .045 * sin(i.uv.y * 41 + 2.3 * which)) * saturate(5 - 5 * i.uv.y);
            float thin = fwidth(aside);
            if (weed) { cover = saturate((half_ - abs(aside)) / max(thin, .02) + .5); leaf.rgb = .65 + 2.6 * leaf.g; }
            if (wax) { cover = 1; leaf = 1; petal = 0; }
            float3 p = i.world, eye = _WorldSpaceCameraPos - p;
            float away = length(eye);
            eye /= max(1e-3, away);
            // A card seen along its edge is a jagged line. Its neighbours
            // stand for it. Far off a plant needs all it has.
            float keen = .4 + .6 * saturate(2 - away * .4);
            float3 face = normalize(cross(ddx(p), ddy(p)) + 1e-9);
            float open = dot(face, eye);
            cover *= max((weed || wax) ? 1 : 0, smoothstep(.09 * keen, .24 * keen, abs(open)));
            clip(cover - .02);
            // Preserve the soil sampler in the shared vertex program.
            // The colour pass replaces this tint at identical coverage.
            if (laying) return half4(i.tint.rgb, cover);

            half4 vein = SAMPLE_TEXTURE2D_ARRAY(_LabVein, sampler_LabVein, i.uv.xy, i.uv.z);
            if (wax) vein = half4(.5, .5, .16, 1);
            float3 n = normalize(i.normal.xyz), u = normalize(i.along - n * dot(i.along, n)), v = cross(u, n);
            // The petals of a head tilt outwards all round. Seen flat on
            // its card only the light can tell that it is a bowl.
            float2 tilt = (vein.xy * 2 - 1) * smoothstep(26, 8, away) * (1 + 1.6 * petal);
            Matter m;
            m.normal = normalize(n + u * tilt.x + v * tilt.y);
            // They don't bleach as leaves do, and are paler than their paint
            // and a shade darker along the rim, where they turn away.
            half3 chalk = max(leaf.r, max(leaf.g, leaf.b)) * .86;
            half3 hue = lerp(leaf.rgb, chalk, .22) * lerp(.74, .94, smoothstep(.5, .95, leaf.a));
            m.albedo = lerp(leaf.rgb * i.tint.rgb, hue, petal);
            m.shelter = i.normal.w * lerp(1, vein.a, .7);
            m.rough = .58;
            // The facing is that of the whole plant, so a low sun would find
            // all of a frond at the one angle. Hardly any gloss, and none
            // where one sees the backs of leaves.
            m.shine = .007 * smoothstep(22, 5, away) * saturate(4 * dot(m.normal, eye));
            m.through = weed ? .12 : vein.b * lerp(.85, .40, petal);
            half wet = max(_LabWet.y, weed ? .8 : 0);
            m.albedo *= 1 - .22 * wet;
            m.rough = lerp(m.rough, .32, wet * .8);
            // Snow lies in patches, mostly on the side of a leaf that looks up,
            // and leaves the backs green. Salt weed thaws it.
            [branch] if (_LabLand.x + _LabLand.y > 0)
                _Swept = weed ? .78 : .5 - .5 * saturate(.42 + 1.1 * face.y * (open < 0 ? -1 : 1) + 1.3 * (Patch(p.xz * 11 + p.y * 7) - .5));
            // Leaves in front keep the sun off those behind.
            half shade = KeyShade(p, n) * lerp(.35, 1, i.normal.w * vein.a);
            half3 color = Shine(m, eye, shade) + LampLight(p, i.clip, m.normal, m.albedo);
            return half4(Develop(Through(color, p)), cover);
        }
        ENDHLSL

        Pass
        {
            Name "Plant"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZTest [_PlantTest]
            ZWrite [_PlantWrite]
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            // CoverView turns each stem upright with the same scale on every axis.
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma vertex PlantVertexMain
            #pragma fragment PlantFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 PlantFragment(PlantVaryings i) : SV_Target
            {
                return PaintPlant(i, false);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Solid"
            Tags { "LightMode"="LabyrinthSolid" }
            // Keep the full attachment and let MSAA use the same coverage
            // at each edge. The colour pass replaces every written sample.
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma vertex PlantVertexMain
            #pragma fragment PlantSolid
            half4 PlantSolid(PlantVaryings i) : SV_Target
            {
                return PaintPlant(i, true);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            // Cancel URP's constant depth unit. Keep the light's slope bias.
            Offset 0, -1
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma vertex PlantCast
            #pragma fragment PlantCastFragment
            float3 _LightDirection;
            struct PlantDepth { float4 clip : SV_POSITION; float3 uv : TEXCOORD0; };
            PlantDepth PlantCast(PlantVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                PlantDepth o;
                float3 foot = TransformObjectToWorld(float3(0, 0, 0));
                float3 p = PlantBent(TransformObjectToWorld(v.position.xyz * 4), foot, v.position.w, v.trait.y);
                o.uv = float3(v.uv, round(v.trait.x * 255));
                o.clip = TransformWorldToHClip(ApplyShadowBias(p, TransformObjectToWorldNormal(v.normal.xyz), _LightDirection));
                #if UNITY_REVERSED_Z
                    o.clip.z = min(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    o.clip.z = max(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 PlantCastFragment(PlantDepth i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D_ARRAY(_LabPage, sampler_LabPage, i.uv.xy, i.uv.z).a - .5);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
