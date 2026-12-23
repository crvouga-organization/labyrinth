Shader "Labyrinth/Mantle"
{
    // What grows on the stones of the maze: hedges, climbers and roots.
    // Solid faces and bark draw first and without a cutout. _CUT is for leaves.
    Properties
    {
        // The scans and leaf pages are global, so a material may not name them.
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _Coverage ("Coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthWind.hlsl"

        TEXTURE2D_ARRAY(_LabPage);
        SAMPLER(sampler_LabPage);
        TEXTURE2D_ARRAY(_LabVein);
        SAMPLER(sampler_LabVein);

        struct MantleVertex
        {
            float4 position : POSITION;
            float4 normal : NORMAL;     // facing, leaf page or 64 and a scan
            float4 facts : COLOR;       // sky, give in the wind, draw, reach / 64 m
            float2 uv : TEXCOORD0;      // 16 tiles, or 16 m of bark
            float4 dye : TEXCOORD1;     // roots of a quarter, young growth lost
        };
        struct MantleVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half4 facts : TEXCOORD2;    // sky, draw, share still shown, lost
            half3 dye : TEXCOORD3;
            float2 uv : TEXCOORD4;
            nointerpolation float wears : TEXCOORD5;
        };

        MantleVaryings Grown(MantleVertex v)
        {
            MantleVaryings o;
            float3 p = TransformObjectToWorld(v.position.xyz), n = TransformObjectToWorldNormal(v.normal.xyz);
            float sway = v.facts.y;
            [branch] if (sway > 0)
            {
                float gust = GustAt(p.xz), t = _LabWind.w, turn = v.facts.z * 6.2832;
                float2 way = Downwind();
                p.xz += way * (sway * gust * (.035 + .045 * sin(t * 2.3 + turn + p.x * .7)));
                p += n * (sway * gust * .018 * sin(t * 7.1 + turn * 3 + p.y * 2));
            }
            o.world = p;
            o.normal = n;
            float reach = v.facts.w * 64;
            // Leaves are gone before the hedges change to their coarse cut.
            // Those and the wood have no reach of their own.
        #ifdef _CUT
            reach = min(reach, 60);
        #else
            reach = 1e6;
        #endif
            half shown = saturate((reach - distance(p, _WorldSpaceCameraPos)) / (reach * .22));
            o.facts = half4(v.facts.x, v.facts.z, shown, v.dye.w);
            o.dye = v.dye.rgb * v.dye.rgb * 4;
            o.uv = v.uv * 16;
            o.wears = round(v.normal.w * 127);
            // What is out of reach is not drawn at all.
            o.clip = shown <= 0 ? float4(0, 0, -2, 1) : TransformWorldToHClip(p);
            return o;
        }

        // Sharp edges at any distance, for coverage by sample.
        half Edge(half cover, float2 du, float2 dv)
        {
            float level = max(0, .5 * log2(1048576 * max(dot(du, du), dot(dv, dv))));
            half sharp = saturate((cover - .5) / max(fwidth(cover), .08) + .5);
            // Leaves smaller than a dot are a veil, not a shape.
            return lerp(sharp, saturate(cover * 1.25 - .12), saturate(level * .30 - .6) * .6);
        }
        ENDHLSL

        Pass
        {
            Name "Mantle"
            Tags { "LightMode"="UniversalForwardOnly" }
            AlphaToMask [_Coverage]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Grown
            #pragma fragment MantleFragment
            #pragma multi_compile_local _ _CUT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE

            #ifndef _CUT
            // What one depth of a hedge shows at a dot, and how much of it.
            struct Leafage { half3 albedo; float2 tilt; half through, shelter, cover; };

            // Leaves standing off whatever lies behind.
            Leafage Tier(float2 uv, float page, float2 du, float2 dv, half light, half lost)
            {
                half4 leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, uv, page, du, dv);
                half4 lie = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, uv, page, du, dv);
                Leafage s;
                // Sick plants lose the growth of this year first.
                s.cover = saturate((leaf.a - .5) * 5 + .5) * saturate((1.08 - lost - lie.a * lie.a * lost) * 8);
                s.albedo = leaf.rgb * light;
                s.tilt = lie.xy * 2 - 1;
                s.through = lie.b * .65 * light;
                s.shelter = lie.a * light;
                return s;
            }

            void Over(inout Matter m, inout float2 tilt, Leafage s, half cover)
            {
                m.albedo = lerp(m.albedo, s.albedo, cover);
                tilt = lerp(tilt, s.tilt, cover);
                m.through = lerp(m.through, s.through, cover);
                m.shelter = lerp(m.shelter, s.shelter, cover);
            }

            // Leaves that stand on edge to the face, as planes a hand apart. They
            // are what somebody sees who looks along a hedge, where a picture on
            // the face would only smear. look: along, up and out of the face.
            Leafage Fins(float2 uv, float page, float2 du, float2 dv, float3 look, half slant, half lost)
            {
                const float gap = 1 / 6., deep = .16;
                bool side = abs(look.x) > abs(look.y);
                float2 q = side ? uv : uv.yx, a = side ? look.xy : look.yx, qx = side ? du : du.yx, qy = side ? dv : dv.yx;
                float main = max(.05, abs(a.x)), slope = look.z / main, way = a.x > 0 ? -1 : 1;
                // No two of them are plumb, or they would line up as a grain.
                float s = q.x / gap + 2.6 * Patch(float2(q.y * 3.3, q.x * 1.4 + 3.7)) + .7 * Patch(float2(q.y * 11, q.x * 3));
                float k = way > 0 ? ceil(s) : floor(s), run = abs(k - s) * gap, depth = run * slope;
                float2 at = float2(depth + k * .377, q.y - run * a.y / main + k * .731), bent = float2(slope, 1);
                half4 leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, at, page, qx * bent, qy * bent);
                half4 lie = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, at, page, qx * bent, qy * bent);
                half light = lerp(1, .3, saturate(depth / deep));
                // Their outer ends are ragged, but no more than the eye can look in.
                half ragged = min(.06, .45 * gap * slope) * (1 - lie.a);
                Leafage fin;
                fin.cover = saturate((leaf.a - .5) * 5 + .5) * saturate((deep - depth) * 25) * saturate((depth - ragged) * 90 + .5);
                fin.cover *= saturate((1.08 - lost - lie.a * lie.a * lost) * 8) * slant;
                float2 lean = float2(-way * .6 + .4 * (lie.x * 2 - 1), .7 * (lie.y * 2 - 1));
                fin.albedo = leaf.rgb * light;
                fin.tilt = side ? lean : lean.yx;
                fin.through = lie.b * .65 * light;
                fin.shelter = lie.a * light;
                return fin;
            }
            #endif

            half4 MantleFragment(MantleVaryings i) : SV_Target
            {
                float3 p = i.world, eye = _WorldSpaceCameraPos - p;
                float away = length(eye);
                eye /= max(1e-3, away);
                float3 n = normalize(i.normal);
                float3 dx = ddx(p), dy = ddy(p);
                float2 du = ddx(i.uv), dv = ddy(i.uv);
                // Which way the picture runs over the surface.
                float turn = du.x * dv.y - du.y * dv.x;
                float3 along = (dx * dv.y - dy * du.y) * sign(turn), up = (dy * du.x - dx * dv.x) * sign(turn);
                along *= rsqrt(max(1e-12, dot(along, along))); up *= rsqrt(max(1e-12, dot(up, up)));
                half cover = 1, lit = 1;
                // Unity refuses a tier that is handed a matter with gaps in it.
                Matter m = (Matter)0;
                m.shine = .004;
            #ifdef _CUT
                // Small sprigs thin with distance, and nothing is looked up for
                // one that is gone, nor how a leaf lies where there is none. Only
                // one that has lost more than a third is eaten into, and has to
                // know that of the dots beside it as well.
                half shown = saturate((i.facts.z * 1.3 - i.facts.y * .3) * 3);
                half4 leaf = 0, lie = 0;
                [branch] if (shown > 0) leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, i.uv, i.wears, du, dv);
                cover = Edge(leaf.a, du, dv) * shown;
                [branch] if (cover >= .02 || i.facts.w > .36) lie = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, i.uv, i.wears, du, dv);
                // What is left of an eaten leaf has an edge, or it would look like a ghost.
                half eaten = 1.08 - i.facts.w - lie.a * i.facts.w;
                cover *= saturate(eaten / max(.02, fwidth(eaten)) + .5);
                // None hangs right before the eye. LabyrinthPlant says the same.
                cover *= saturate((away - .70 + .15 * lie.a) * 300 + .5);
                // What is cut away ends here, before any light is worked out for it.
                [branch] if (cover < .02) { discard; return 0; }
                // Herbs, as in LabyrinthPlant: the leaves round a root are cut towards
                // it, not straight across, and petals are what is neither green nor yellow there.
                half petal = 0;
                [branch] if (abs(i.wears - 10) < .5)
                {
                    float2 plot = frac(i.uv * float2(4, 2));
                    float rise = plot.y - .008 - .13 * abs(plot.x - .5);
                    cover *= saturate(rise / max(2 * (abs(du.y) + abs(dv.y)), .002) + .5);
                    petal = saturate(5 * max(leaf.b * 1.35, leaf.r * .95) / max(leaf.g, .01) - 5) * smoothstep(.10, .28, max(leaf.r, leaf.b)) * saturate(4 * leaf.b / max(leaf.r, .01) - 1);
                    // They are paler than their paint, darker along the rim and where they lie deep.
                    half3 hue = lerp(leaf.rgb, max(leaf.r, max(leaf.g, leaf.b)) * .86, .22) * (lerp(.70, .92, smoothstep(.5, .95, leaf.a)) * lerp(.66, 1, smoothstep(.25, .9, lie.a)));
                    leaf.rgb = lerp(leaf.rgb, hue, petal);
                }
                clip(cover - .02);
                m.albedo = leaf.rgb * i.dye;
                float2 tilt = (lie.xy * 2 - 1) * (1 + 1.6 * petal);
                float3 blade = cross(dy, dx);
                blade *= rsqrt(max(1e-12, dot(blade, blade)));
                blade *= dot(blade, n) < 0 ? -1 : 1;
                m.normal = normalize(n + blade * .3 + (along * tilt.x + up * tilt.y) * lerp(1.1, .45, saturate(away / 40)));
                m.rough = .5;
                m.shelter = i.facts.x * lie.a;
                m.through = lie.b * lerp(.95, .40, petal);
                lit = lerp(.4, 1, smoothstep(.3, .95, lie.a));
                // Snow stays on the outer leaves and falls through between them.
                _Swept = lerp(.95, .30, smoothstep(.55, 1, lie.a));
                half reached = KeyShade(p, n);
            #else
                half reached = KeyShade(p, n);
                [branch] if (i.wears < 63.5)
                {
                    // The eye looks past the outer leaves into the hedge. A tier
                    // further in slides against the first as somebody walks by.
                    float2 sight = float2(dot(eye, along), dot(eye, up)) / max(.3, dot(eye, n));
                    float2 beam = float2(dot(_LabSun.xyz, along), dot(_LabSun.xyz, up)) / max(.35, dot(_LabSun.xyz, n));
                    half lost = i.facts.w, near = 1 - smoothstep(14, 26, away), slant = near * smoothstep(.62, .30, dot(eye, n));
                    // The page repeats after a metre. Every hand or two it is laid
                    // on anew, larger or smaller and turned, as shoots grow. The
                    // cut runs along the leaves, and by the place in the world, so
                    // that no seam shows where two hedges meet.
                    float2x2 set;
                    float2 laid;
                    float large;
                    {
                        float k = Patch(float2(p.x + p.z, p.y + .7 * p.x) * .8 + 5) * 7, one = floor(k);
                        k -= one;
                        // Away from the cut no leaf can move a dot across it.
                        [branch] if (abs(k - .5) <= .175)
                            k += (SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, i.uv, i.wears, du, dv).a - .5) * .35;
                        one += k > .5 ? 1 : 0;
                        float turned = (frac(one * .618) - .5) * 1.3;
                        large = lerp(.8, 1.35, frac(one * .755));
                        set = float2x2(cos(turned), -sin(turned), sin(turned), cos(turned)) * large;
                        laid = mul(set, i.uv) + frac(one * float2(.618, .414));
                    }
                    float2 lu = mul(set, du), lv = mul(set, dv), into = mul(set, sight);
                    // From the outside in. Where the outer leaves close, nobody sees
                    // what is behind them, and it isn't looked up. Along the hedge
                    // they count little, and the leaves on edge take their place.
                    Leafage outer = Tier(laid, i.wears, lu, lv, 1, lost);
                    half front = outer.cover * (1 - .9 * slant);
                    float2 tilt = 0;
                    [branch] if (front < 1)
                    {
                        [branch] if (near > 0)
                        {
                            m.albedo = half3(.0042, .0040, .0026); m.shelter = .06;
                            Leafage fin = (Leafage)0;
                            [branch] if (slant > 0)
                            {
                                fin = Fins(i.uv, i.wears, du, dv, float3(dot(eye, along), dot(eye, up), max(.04, dot(eye, n))), slant, lost);
                                // Leaves on edge are not turned with the page.
                                fin.tilt = mul(set, fin.tilt) / large;
                            }
                            [branch] if (fin.cover < 1)
                            {
                                Leafage second = Tier(laid + float2(.71, .23) - into * .09, i.wears, lu, lv, .62, lost * .7);
                                [branch] if (second.cover < 1)
                                {
                                    Leafage deep = Tier(laid + float2(.37, .61) - into * .20, i.wears, lu, lv, .34, lost * .4);
                                    Over(m, tilt, deep, deep.cover);
                                }
                                Over(m, tilt, second, second.cover);
                                // Sun comes in only where the outer leaves let it. In
                                // the shade there is none to be let in.
                                half roof = 0;
                                [branch] if (reached * second.cover > 0)
                                    roof = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, laid + mul(set, beam - sight) * .09, i.wears, lu, lv).a;
                                lit = lerp(.25, 1 - .75 * roof, second.cover);
                            }
                            Over(m, tilt, fin, fin.cover);
                            lit = lerp(lit, lerp(.4, 1, smoothstep(.2, .8, m.shelter)), fin.cover);
                        }
                        else
                        {
                            // From afar the inner tiers are only their mean.
                            m.albedo = half3(.018, .026, .009); m.shelter = .3; lit = .3;
                        }
                    }
                    lit = lerp(lit, lerp(.5, 1, smoothstep(.2, .8, lerp(m.shelter, outer.shelter, outer.cover))), front);
                    Over(m, tilt, outer, front);
                    tilt = mul(tilt, set) / large;
                    m.albedo *= i.dye;
                    m.normal = normalize(n + (along * tilt.x + up * tilt.y) * lerp(1.15, .5, saturate(away / 40)));
                    m.shelter *= i.facts.x;
                    m.rough = .5;
                }
                else
                {
                    float3 rate = _LabSkinRate[(int)(i.wears - 63.5)].xyz;
                    float2 uv = i.uv * rate.x;
                    half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv, rate.z, du * rate.x, dv * rate.x);
                    half4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, uv, rate.z, du * rate.x, dv * rate.x);
                    float2 lean = (b.xy * 2 - 1) * rate.y;
                    m.albedo = a.rgb * i.dye * (.8 + .4 * i.facts.y);
                    m.normal = normalize(n + along * lean.x + up * lean.y);
                    m.rough = b.z; m.shine = .03; m.through = 0;
                    m.shelter = i.facts.x * b.w;
                }
            #endif
                // Rain sits on the leaves and soaks the wood.
                half wet = _LabWet.y * (.4 + .6 * m.shelter);
                m.albedo *= 1 - .2 * wet;
                m.rough = lerp(m.rough, .28, wet * .8);
                // Leaves in front keep the sun off those behind.
                half3 color = Shine(m, eye, reached * lit) + LampLight(p, i.clip, m.normal, m.albedo);
                // Leaves pass the sun on from one to the next, into the shade too,
                // as LeafLight has it for the woods. In the evening the walls keep
                // it from all of them, and there is nothing to pass on. The small
                // hard leaves of a hedge let less of the yellow through.
            #ifdef _CUT
                const half3 passed = half3(.058, .064, .020);
            #else
                const half3 passed = half3(.044, .064, .036);
            #endif
                color += m.albedo * _LabKey.rgb * (passed * (m.shelter * m.through * lerp(1, reached, _LabGlow.w) * (1 - .34 * _Roofed)));
                // Under a roof the pale walls on both sides throw light on them, or
                // they would stand before the stone like cut black paper. Less of
                // it finds its way in between them.
                [branch] if (_Roofed > 0 && m.through > 0)
                    color += m.albedo * AmbientLight(n, 1) * (.8 * _Roofed * (1.6 - .6 * _Roofed) * saturate(.45 + 1.1 * m.shelter));
                return half4(Develop(Through(color, p)), cover);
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
            #pragma fragment CastFragment
            float3 _LightDirection;
            MantleVaryings GrownCast(MantleVertex v)
            {
                MantleVaryings o = Grown(v);
                float4 at = TransformWorldToHClip(ApplyShadowBias(o.world, o.normal, _LightDirection));
                #if UNITY_REVERSED_Z
                    at.z = min(at.z, at.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    at.z = max(at.z, at.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.clip = at;
                return o;
            }
            half4 CastFragment(MantleVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
