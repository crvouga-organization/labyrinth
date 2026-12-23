Shader "Labyrinth/Tree"
{
    // Every tree of the island. One mesh a build holds bark and leaves, so a
    // stand of a hundred is one draw. The far ones are plates of the same.
    Properties
    {
        [HideInInspector] [NoScaleOffset] _LabBough ("Boughs, colour and cover", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _LabBoughLie ("Boughs, facing, light let through, sky", 2D) = "" {}
        // Set by ForestView.cs together with _LAID, where SceneDepth goes ahead.
        [HideInInspector] _TreeTest ("Depth test", Float) = 4
        [HideInInspector] _TreeWrite ("Depth writing", Float) = 1
        [HideInInspector] _TreeMask ("Cut by coverage", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthSurf.hlsl"
        #include "LabyrinthTrees.hlsl"

        struct TreeVertex
        {
            float4 position : POSITION;   // share of 32 m, phase of the limb, for a bough see InFront
            float4 normal : NORMAL;       // facing, slice of the leaf plus one
            float4 facts : COLOR;         // sky, bend, flutter, scan of the bark
            float2 uv : TEXCOORD0;
            TREE_INSTANCE
        };
        struct TreeVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float4 normal : TEXCOORD1;    // facing, share of this level drawn
            half4 facts : TEXCOORD2;      // sky, height above the root, a draw of the tree, a draw of the limb
            float2 uv : TEXCOORD3;
            nointerpolation float leaf : TEXCOORD4;
            half3 tint : TEXCOORD5;       // of the kind of tree, for a leaf from afar what the sun gives it
            half3 lamps : TEXCOORD6;
            half4 air : TEXCOORD7;        // light the air adds, share of the leaf it leaves
            half3 mirror : TEXCOORD8;     // sky that the leaf shows, from afar all that the sky gives it
        };

        TreeVaryings Grown(TreeVertex v)
        {
            TREE_PLACE(v);
            TreeVaryings o;
            float slice = round(v.normal.w * 127) - 1;
            float3 p = TreeTurned(v.position.xyz * 32) * treePlace.w;
            float3 n = TreeTurned(v.normal.xyz);
            float tall = p.y, limb = v.position.w, share = Handover(treePlace.xyz, treeTurn.z);
            [branch] if (slice >= TREE_BOUGH) share = InFront(share, limb);
            p += Blown(p, n, treePlace.xyz, limb, v.facts.y, v.facts.z);
            o.world = p + treePlace.xyz;
            // Roots follow the lie of the land.
            [branch] if (slice < 0 && tall < 1.6)
                o.world.y += (GroundAt(o.world.xz) - GroundAt(treePlace.xz)) * saturate(1.45 - max(0, tall)) * step(-.4, tall);
            // Under a closed roof of leaves the low boughs stand in dusk.
            half roof = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, o.world.xz * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
            o.normal = float4(n, share);
            o.facts = half4((slice < 0 ? v.facts.x : LeafDepth(v.facts.x)) * lerp(1 - .72 * roof, 1, saturate(tall * .052 - .15)), saturate(tall / 16), treeTurn.w, limb);
            o.uv = slice < 0 ? v.uv * 16 : v.uv;
            o.leaf = slice < 0 ? -1 - round(v.facts.w * 255) : slice;
            o.tint = TreeTint[slice < 0 ? 0 : (int)(v.facts.w * 255 + .5)];
            o.lamps = 0; o.air = 0; o.mirror = 0;
            o.clip = o.normal.w <= 0 ? float4(0, 0, -2, 1) : TransformWorldToHClip(o.world);
            return o;
        }

        // The same sum for the depth and for the colour, where that cuts too.
        half LeafLeft(TreeVaryings i, half cover, float level)
        {
            // No two sprays are alike: each has lost other leaves. The boughs
            // are painted so, see TreeNursery.cs. The pages serve small plants
            // too and stay whole. The small patches of the walls tear them.
            bool bough = i.leaf >= TREE_BOUGH;
            [branch] if (!bough && i.leaf != 5)
            {
                float2 at = i.uv * .58 + i.facts.w * float2(5.7, 3.1) + i.facts.z * float2(2.3, 4.9);
                cover -= .75 * saturate((SAMPLE_TEXTURE2D_LOD(_LabMarks, sampler_LabMarks, at, level - 2.3).a - .57) * 5);
            }
            return cover;
        }
        // It takes a slope, so it stays outside of every branch.
        half LeafCover(TreeVaryings i, half cover, float level)
        {
            // Sharp edges at any distance, for coverage by sample. Leaves
            // smaller than a dot close up: there are always more behind.
            half small = saturate(level * .3 - .3);
            cover = saturate((cover - lerp(.5, .3, small)) / max(fwidth(cover) * lerp(1, .7, small), .08) + .5);
            return Shed(cover, i.normal.w, i.facts.w);
        }
        // Lamps, air and sky reach a leaf by its corners, which are too near to
        // each other for anybody to miss them inside of a spray.
        TreeVaryings Lit(TreeVertex v)
        {
            TreeVaryings o = Grown(v);
            // What is clipped away needs no light.
            [branch] if (o.leaf < 0 || o.normal.w <= 0) return o;
            o.air = Air(o.world);
            #if !_CLUSTER_LIGHT_LOOP
                o.lamps = LampLight(o.world, float4(0, 0, 0, 1), o.normal.xyz, 1);
            #endif
            [branch] if (o.leaf >= TREE_BOUGH && treeTurn.z > 1.5 && _LabLand.x + _LabLand.y <= 0)
            {
                half3 dye = o.tint * LeafTone(o.facts.z * .7 + o.facts.w * .3, o.facts.x);
                LeafAfar(o.world, o.normal.xyz, dye, o.facts.x, o.mirror, o.tint);
                o.lamps *= dye;
                o.leaf += TREE_AFAR;
            }
            else o.mirror = LeafMirror(o.world, o.normal.xyz);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Tree"
            Tags { "LightMode"="UniversalForwardOnly" }
            // Where the depth has gone ahead it has cut the leaves out, and only
            // what it left is lit: with the depth equal, nothing written and
            // nothing thrown away. A tile GPU has to wait for every dot that
            // may be thrown away, and that cost more than the light.
            ZTest [_TreeTest]
            ZWrite [_TreeWrite]
            AlphaToMask [_TreeMask]
            HLSLPROGRAM
            #pragma target 3.5
            // The depth has to be equal to the last bit, and Unity doesn't ask
            // the browser for that. So both passes have one and the same vertex
            // program: these lines are the same in "Solid".
            #pragma vertex Lit
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma fragment TreeFragment
            #pragma multi_compile_local_fragment _ _LAID

            half4 TreeFragment(TreeVaryings i) : SV_Target
            {
                float3 p = i.world;
                float3 dx = ddx(p), dy = ddy(p);
                float2 du = ddx(i.uv), dv = ddy(i.uv);
                half cover = 1, lit = 1;
                half4 leaf = 0, lie = 0;
                bool bough = i.leaf >= TREE_BOUGH;
                float level = LeafLevel(du, dv);
                [branch] if (i.leaf >= 0)
                {
                    [branch] if (bough)
                    {
                        leaf = SAMPLE_TEXTURE2D_LOD(_LabBough, sampler_LabBough, i.uv, level);
                        lie = SAMPLE_TEXTURE2D_LOD(_LabBoughLie, sampler_LabBoughLie, i.uv, level);
                    }
                    else
                    {
                        leaf = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabPage, sampler_LabPage, i.uv, i.leaf, level);
                        lie = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabVein, sampler_LabVein, i.uv, i.leaf, level);
                    }
                    #ifndef _LAID
                        cover = LeafLeft(i, leaf.a, level);
                    #endif
                }
                #ifndef _LAID
                    cover = LeafCover(i, cover, level);
                    if (i.leaf < 0) cover = Barked(i.normal.w);
                    clip(cover - .02);
                #endif
                float3 n = normalize(i.normal.xyz);
                [branch] if (i.leaf >= TREE_AFAR)
                {
                    // Lit at its corners. What a dot still shows is how deep in
                    // the bough it lies. The four numbers are a fit to what
                    // LeafLight gives for the painted boughs, dot by dot.
                    half deep = saturate(lie.a * 1.5 - .22);
                    half3 from = i.mirror * (.72 + .50 * deep) + i.tint * ((.41 + .75 * deep) * LeafShade(p, n));
                    #if _CLUSTER_LIGHT_LOOP
                        from += LampLight(p, i.clip, n, 1);
                    #else
                        from += i.lamps;
                    #endif
                    return half4(Develop(LeafAir(leaf.rgb * (.66 + .60 * deep) * from, i.air, p)), cover);
                }
                float3 eye = _WorldSpaceCameraPos - p;
                float away = length(eye);
                eye /= max(1e-3, away);
                Matter m;
                // Which way the picture runs over the surface.
                float turn = du.x * dv.y - du.y * dv.x;
                float3 along = (dx * dv.y - dy * du.y) * sign(turn), up = (dy * du.x - dx * dv.x) * sign(turn);
                along *= rsqrt(max(1e-12, dot(along, along))); up *= rsqrt(max(1e-12, dot(up, up)));
                [branch] if (i.leaf >= 0)
                {
                    // Trees differ, and so do the boughs of one tree.
                    half warm = i.facts.z * .7 + i.facts.w * .3;
                    m.albedo = leaf.rgb * i.tint * LeafTone(warm, i.facts.x);
                    // Leaves shade one another. The pages keep that in the upper
                    // half of their range, the painted boughs in the middle.
                    half deep = saturate(bough ? lie.a * 1.5 - .22 : lie.a * 2 - 1);
                    m.albedo *= .66 + .60 * deep;
                    float2 tilt = lie.xy * 2 - 1;
                    float3 blade = cross(dy, dx);
                    blade *= rsqrt(max(1e-12, dot(blade, blade)));
                    blade *= dot(blade, n) < 0 ? -1 : 1;
                    m.normal = normalize(n + blade * .22 + (along * tilt.x + up * tilt.y) * (bough ? 1.3 : lerp(1.9, 1, saturate(away / 20))));
                    m.rough = .5;
                    m.shelter = min(1, LeafSky(i.facts.x) * (.20 + 1.35 * deep));
                    // Wax on the upper side gives some of the sky back.
                    m.shine = .011;
                    m.through = lie.b * .95;
                    lit = min(1, .05 + 1.5 * deep);
                }
                else
                {
                    float3 rate = _LabSkinRate[(int)(-1 - i.leaf + .5)].xyz;
                    // The scans are grey as in open shade. Wood is warmer than the sky.
                    half4 a = half4(1.10, 1, .84, 1) * SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, i.uv, rate.z, du, dv);
                    // Ridges in the bark are finer than a dot from here on.
                    half4 b = half4(.5, .5, .85, 1);
                    [branch] if (away < 40) b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, i.uv, rate.z, du, dv);
                    float2 lean = (b.xy * 2 - 1) * rate.y;
                    float high = i.facts.y * 16;
                    // Moss climbs the shaded side of an old bole, lichen the bright one.
                    float grown = Patch(i.uv * 1.7 + i.facts.z * 31), damp = saturate(.65 - .42 * n.z * _LabField.w - .42 * n.x * _LabField.z);
                    float moss = smoothstep(.55, 1.05, grown * .75 + damp * .45 + .5 * saturate(n.y) + .22 * exp(-high * 1.1) - .16 * saturate(high * .2) - .25 * a.a);
                    m.albedo = a.rgb * (.78 + .44 * i.facts.z) * lerp(half3(1, .97, .92), half3(.84, .86, .84), saturate(high * .12));
                    m.albedo = lerp(m.albedo, half3(.085, .098, .030) * (.55 + 1.2 * a.a), moss * .75);
                    m.normal = normalize(n + (along * lean.x + up * lean.y) * lerp(1, .55, moss));
                    m.rough = lerp(b.z, .95, moss);
                    m.shelter = i.facts.x * b.w;
                    m.shine = .03;
                    m.through = 0;
                }
                // Rain sits on the leaves and soaks the bark.
                half wet = _LabWet.y * (.4 + .6 * m.shelter);
                m.albedo *= 1 - .34 * wet * (i.leaf >= 0 ? .5 : 1);
                m.rough = lerp(m.rough, .28, wet * .8);
                half3 color;
                [branch] if (i.leaf >= 0)
                {
                    // Leaves in front keep the sun off those behind.
                    half shade = LeafShade(p, n) * lit;
                    [branch] if (_LabLand.x + _LabLand.y > 0)
                        _Swept = Shaken(.65, i.facts.x, i.uv * (i.leaf >= TREE_BOUGH ? .7 : .3) + i.facts.w * 5.7 + i.facts.z * 2.3, LeafLevel(du, dv) - (i.leaf >= TREE_BOUGH ? 1.5 : 2.7));
                    color = LeafLight(m, eye, shade, away, i.mirror);
                    #if _CLUSTER_LIGHT_LOOP
                        color += LampLight(p, i.clip, m.normal, m.albedo);
                    #else
                        color += m.albedo * i.lamps;
                    #endif
                    color = LeafAir(color, i.air, p);
                }
                else color = Through(Shine(m, eye, KeyShade(p, n)) + LampLight(p, i.clip, m.normal, m.albedo), p);
                return half4(Develop(color), cover);
            }
            ENDHLSL
        }
        Pass
        {
            // SceneDepth draws this ahead of the colour. A crown is many
            // sprays deep, and only the front of it is worth lighting. Here the
            // leaves are cut out, for both passes.
            Name "Solid"
            Tags { "LightMode"="LabyrinthSolid" }
            // Unity leaves coverage off in a pass that writes no colour at all, and
            // leaves end in steps then. The alpha is written over by the colour.
            ColorMask A
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Lit
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma fragment SolidFragment
            half4 SolidFragment(TreeVaryings i) : SV_Target
            {
                float2 du = ddx(i.uv), dv = ddy(i.uv);
                half cover = 1;
                float level = LeafLevel(du, dv);
                [branch] if (i.leaf >= 0)
                {
                    [branch] if (i.leaf >= TREE_BOUGH) cover = SAMPLE_TEXTURE2D_LOD(_LabBough, sampler_LabBough, i.uv, level).a;
                    else cover = SAMPLE_TEXTURE2D_ARRAY_LOD(_LabPage, sampler_LabPage, i.uv, i.leaf, level).a;
                    cover = LeafLeft(i, cover, level);
                }
                cover = LeafCover(i, cover, level);
                if (i.leaf < 0) cover = Barked(i.normal.w);
                // A dot that a leaf fills in part keeps part of its samples. The colour
                // fills whatever is laid down here, so no sky shows through.
                clip(cover - .35);
                return half4(0, 0, 0, cover);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrownCast
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #pragma fragment CastFragment
            // From some way off a bough throws its shadow as one piece. Without
            // a look at the leaves the card is far cheaper to draw, and with
            // some boughs left out the light still falls through the crown.
            #pragma multi_compile_local _ _SOLID
            float3 _LightDirection;
            TreeVaryings GrownCast(TreeVertex v)
            {
                bool gone = TreeElsewhere();
                #ifdef _SOLID
                    gone = gone || v.normal.w > .5 / 127 && frac(v.position.w * 7.31) > .72;
                #endif
                [branch] if (gone) { TreeVaryings none = (TreeVaryings)0; none.clip = float4(0, 0, -2, 1); return none; }
                TreeVaryings o = Grown(v);
                float4 at = TransformWorldToHClip(ApplyShadowBias(o.world, o.normal.xyz, _LightDirection));
                #if UNITY_REVERSED_Z
                    at.z = min(at.z, at.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    at.z = max(at.z, at.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.clip = at;
                return o;
            }
            half4 CastFragment(TreeVaryings i) : SV_Target
            {
                #ifndef _SOLID
                float2 du = ddx(i.uv), dv = ddy(i.uv);
                [branch] if (i.leaf >= 0)
                {
                    half cover = i.leaf >= TREE_BOUGH ? SAMPLE_TEXTURE2D_GRAD(_LabBough, sampler_LabBough, i.uv, du, dv).a
                                                      : SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, i.uv, i.leaf, du, dv).a;
                    clip(cover - .36);
                }
                #endif
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
