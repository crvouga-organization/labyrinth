Shader "Labyrinth/FarTree"
{
    // A forest seen from afar: one plate a tree, turned to the eye, showing
    // the side the eye would see. The same sheet casts the farthest shadows.
    Properties
    {
        [HideInInspector] [NoScaleOffset] _LabPlate ("Colour and cover", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _LabPlateLie ("Facing, light let through, sky", 2D) = "" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthTrees.hlsl"
        TEXTURE2D(_LabPlate);
        SAMPLER(sampler_LabPlate);
        TEXTURE2D(_LabPlateLie);
        SAMPLER(sampler_LabPlateLie);

        struct PlateVertex
        {
            float4 position : POSITION;  // root and scale
            float4 facts : COLOR;        // corner and leaf colour, build, bearing
            float2 more : TEXCOORD0;     // half width and top of the build, shares of 32 m
        };
        struct PlateVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float4 uv : TEXCOORD1;       // the two nearest views
            float4 extra : TEXCOORD2;    // blend, how far it is open, height above the root, leaf tone
            float3 ray : TEXCOORD3;      // the plate's right
            half2 stand : TEXCOORD4;     // share of the tree's height, how closed the wood is about it
            half4 air : TEXCOORD5;       // light the air adds, share of the tree it leaves
            half3 mirror : TEXCOORD6;    // sky that the leaves show
        };

        PlateVaryings Plated(float4 position, float4 facts, float2 span, float3 to, float share, float tip)
        {
            PlateVaryings o;
            float4 raw = round(facts * 255);
            // The two low bits still locate a corner. The other bits
            // carry the same crown tint as the close tree, independently
            // of the angle that selects its two nearest views.
            float2 dye = floor(raw.xy * .5);
            raw.xy -= 2 * dye;
            float tone = dot(dye, float2(1, 128)) / 255;
            float3 plan = float3(span.x * 32, -.3, span.y * 32);
            float2 way = normalize(to.xz + float2(1e-4, 0));
            float3 right = float3(-way.y, 0, way.x);
            float draw = facts.w, spin = draw * 6.2831853;
            float tall = lerp(plan.y, plan.z, raw.y), mid = lerp(plan.y, plan.z, .6);
            // A high sun looks down on the crown, so the plate leans back to face it.
            float3 lean = normalize(float3(-way.x * tip, 1, -way.y * tip));
            float3 p = right * ((raw.x * 2 - 1) * plan.x) + float3(0, mid, 0) + lean * (tall - mid);
            p *= position.w;
            p += Blown(p, float3(0, 1, 0), position.xyz, draw, 0, 0) * (tip > 0 ? 0 : 1);
            o.world = position.xyz + p;
            // Which of the eight sides, seen from the tree as it is turned.
            float turn = (atan2(way.x, way.y) - spin) * 1.2732395;
            float first = floor(turn), blend = turn - first;
            float a = raw.z * 8 + frac(first / 8) * 8, b = raw.z * 8 + frac((first + 1) / 8) * 8;
            float2 at = float2(raw.x, raw.y) * (127.0 / 128) + .5 / 128;
            o.uv = float4((float2(fmod(a + .01, 16), floor((a + .01) / 16)) + float2(-.01, 0) + at) / 16, (float2(fmod(b + .01, 16), floor((b + .01) / 16)) + float2(-.01, 0) + at) / 16);
            o.extra = float4(blend, share > 1 ? share - 1 : share, tall * position.w, tone);
            o.ray = right;
            o.stand = half2(tall / max(1, plan.z), 0);
            o.air = 0; o.mirror = 0;
            o.clip = share <= 0 ? float4(0, 0, -2, 1) : TransformWorldToHClip(o.world);
            return o;
        }

        PlateVaryings PlateVertexMain(PlateVertex v)
        {
            return Plated(v.position, v.facts, v.more, _WorldSpaceCameraPos - v.position.xyz, Handover(v.position.xyz, 3), 0);
        }

        // One side goes over into the next before the outline is cut. Taking
        // them by turns, dot by dot, frays every rim.
        void Taken(PlateVaryings i, bool whole, out half4 leaf, out half4 lie)
        {
            half next = smoothstep(.3, .7, i.extra.x);
            float2 du = ddx(i.uv.xy), dv = ddy(i.uv.xy);
            leaf = 0; lie = 0;
            [branch] if (next < 1)
            {
                half4 seen = SAMPLE_TEXTURE2D_GRAD(_LabPlate, sampler_LabPlate, i.uv.xy, du, dv);
                half much = (1 - next) * seen.a;
                leaf += half4(seen.rgb * much, much);
                if (whole) lie += SAMPLE_TEXTURE2D_GRAD(_LabPlateLie, sampler_LabPlateLie, i.uv.xy, du, dv) * much;
            }
            [branch] if (next > 0)
            {
                half4 seen = SAMPLE_TEXTURE2D_GRAD(_LabPlate, sampler_LabPlate, i.uv.zw, du, dv);
                half much = next * seen.a;
                leaf += half4(seen.rgb * much, much);
                if (whole) lie += SAMPLE_TEXTURE2D_GRAD(_LabPlateLie, sampler_LabPlateLie, i.uv.zw, du, dv) * much;
            }
        }
        ENDHLSL

        Pass
        {
            Name "Tree"
            Tags { "LightMode"="UniversalForwardOnly" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PlateLit
            #pragma fragment PlateFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            PlateVaryings PlateLit(PlateVertex v)
            {
                PlateVaryings o = PlateVertexMain(v);
                // Only colour needs the shelter at this root. Depth and
                // shadows share Plated without binding that texture.
                o.stand.y = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, v.position.xz * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
                // A crown that faces the eye and the sky.
                [branch] if (o.extra.y > 0) { o.air = Air(o.world); o.mirror = LeafMirror(o.world, normalize(normalize(_WorldSpaceCameraPos - o.world) + float3(0, .5, 0))); }
                return o;
            }

            half4 PlateFragment(PlateVaryings i) : SV_Target
            {
                half4 leaf, lie;
                Taken(i, true, leaf, lie);
                lie /= max(leaf.a, .02);
                half cover = PlateCover(leaf.a, lie, i.extra.y);
                clip(cover - .02);
                leaf.rgb /= leaf.a;
                float3 p = i.world, eye = normalize(_WorldSpaceCameraPos - p), out_ = float3(eye.x, 0, eye.z);
                float2 tilt = lie.xy * 2 - 1;
                Matter m;
                half leafy = saturate(lie.b * 3);
                m.albedo = leaf.rgb * lerp(1, LeafTone(i.extra.w * .7 + .15, lie.a), leafy);
                m.normal = normalize(i.ray * tilt.x + float3(0, tilt.y, 0) + normalize(out_) * sqrt(saturate(1 - dot(tilt, tilt))) + float3(0, 1e-3, 0));
                m.rough = .7;
                // Neighbours take the sky from the lower boughs, as they do near by.
                half open = lie.a * lerp(1 - .72 * i.stand.y, 1, saturate(i.extra.z * .052 - .15));
                m.shelter = LeafSky(open);
                m.shine = .012;
                m.through = lie.b * 1.1;
                half wet = _LabWet.y * .3;
                m.albedo *= 1 - .34 * wet;
                // Past the last shadow map a crown shades itself by its own sky, and
                // its neighbours keep the sun off all but the top. A higher sun gets
                // farther down between them.
                half past = MainLightShadowsAvailable() ? GetMainLightShadowFade(p) : 1, deep = .22 + .45 * saturate(_LabSun.y);
                half sunny = lerp(1, smoothstep(.95 - deep - .30, .95 - deep + .10, i.stand.x), past * smoothstep(.35, .85, i.stand.y));
                half shade = KeyShade(p, m.normal) * sunny * lerp(.35, 1, smoothstep(.12, .62, lie.a));
                // Screen slopes are only defined outside a branch.
                float level = LeafLevel(ddx(i.uv.xy), ddy(i.uv.xy)) + 2.6;
                [branch] if (_LabLand.x + _LabLand.y > 0)
                    _Swept = Shaken(.82, smoothstep(.40, .95, i.stand.x), i.uv.xy * 12 + i.extra.w * 7.1, level);
                // Bark takes its light as it does near by. In the shade that is less
                // blue than what leaves get, and a pale trunk shows it.
                half3 color;
                [branch] if (leafy < .5) color = Shine(m, eye, shade);
                else color = LeafLight(m, eye, shade, 1e3, i.mirror);
                return half4(Develop(Through(color, p, i.air)), cover);
            }
            ENDHLSL
        }
        Pass
        {
            // Ahead of the colour, as the near trees have it. A wood on a hill
            // is a dozen plates deep.
            Name "Solid"
            Tags { "LightMode"="LabyrinthSolid" }
            ColorMask 0
            Offset 1, 1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PlateVertexMain
            #pragma fragment PlateSolid
            half4 PlateSolid(PlateVaryings i) : SV_Target
            {
                half4 leaf, lie;
                Taken(i, i.extra.y <= .999, leaf, lie);
                half cover = PlateCover(leaf.a, lie / max(leaf.a, .02), i.extra.y);
                // A pass without colour gets no coverage, so it can lay down only
                // what the colour fills whole. Its soft edge then draws itself.
                clip(cover - .98);
                return half4(0, 0, 0, 1);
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
            #pragma vertex PlateCast
            #pragma fragment PlateCastFragment
            PlateVaryings PlateCast(PlateVertex v)
            {
                [branch] if (TreeMapReach() < 90 && distance(v.position.xyz, _WorldSpaceCameraPos) < TreeReach.y) { PlateVaryings none = (PlateVaryings)0; none.clip = float4(0, 0, -2, 1); return none; }
                float3 sun = _LabSun.xyz;
                PlateVaryings o = Plated(v.position, v.facts, v.more, float3(sun.x, 0, sun.z), 1, sun.y / max(.2, length(sun.xz)));
                // Behind the crown, seen from the sun, so that the tree it stands
                // for is not cut in two by its own shadow.
                o.world -= sun * (v.more.x * 28 * v.position.w);
                o.clip = TransformWorldToHClip(o.world);
                #if UNITY_REVERSED_Z
                    o.clip.z = min(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    o.clip.z = max(o.clip.z, o.clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 PlateCastFragment(PlateVaryings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_LabPlate, sampler_LabPlate, i.uv.xy).a - .4);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
