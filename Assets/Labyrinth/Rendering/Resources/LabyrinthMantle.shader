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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #ifndef _CUT
            // One depth of a hedge: leaves standing off whatever lies behind.
            half Tier(inout Matter m, inout float2 tilt, float2 uv, float page, float2 du, float2 dv, half light, half lost)
            {
                half4 leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, uv, page, du, dv);
                half4 lie = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, uv, page, du, dv);
                half cover = saturate((leaf.a - .5) * 5 + .5);
                // Sick plants lose the growth of this year first.
                cover *= saturate((1.08 - lost - lie.a * lie.a * lost) * 8);
                m.albedo = lerp(m.albedo, leaf.rgb * light, cover);
                tilt = lerp(tilt, lie.xy * 2 - 1, cover);
                m.through = lerp(m.through, lie.b * .8 * light, cover);
                m.shelter = lerp(m.shelter, lie.a * light, cover);
                return cover;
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
                Matter m;
                m.shine = .004;
            #ifdef _CUT
                half4 leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, i.uv, i.wears, du, dv);
                half4 lie = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, i.uv, i.wears, du, dv);
                cover = Edge(leaf.a, du, dv);
                // Leaves that are gone, and small sprigs that thin with distance.
                cover *= saturate((1.08 - i.facts.w - lie.a * i.facts.w) * 8) * saturate((i.facts.z * 1.3 - i.facts.y * .3) * 3);
                clip(cover - .02);
                m.albedo = leaf.rgb * i.dye;
                float2 tilt = lie.xy * 2 - 1;
                float3 blade = cross(dy, dx);
                blade *= rsqrt(max(1e-12, dot(blade, blade)));
                blade *= dot(blade, n) < 0 ? -1 : 1;
                m.normal = normalize(n + blade * .3 + (along * tilt.x + up * tilt.y) * lerp(1.1, .45, saturate(away / 40)));
                m.rough = .5;
                m.shelter = i.facts.x * lie.a;
                m.through = lie.b * .95;
                lit = lerp(.4, 1, smoothstep(.3, .95, lie.a));
            #else
                [branch] if (i.wears < 63.5)
                {
                    // The eye looks past the outer leaves into the hedge. A tier
                    // further in slides against the first as somebody walks by.
                    float2 sight = float2(dot(eye, along), dot(eye, up)) / max(.3, dot(eye, n));
                    float2 beam = float2(dot(_LabSun.xyz, along), dot(_LabSun.xyz, up)) / max(.35, dot(_LabSun.xyz, n));
                    half lost = i.facts.w, near = 1 - smoothstep(14, 26, away);
                    float2 tilt = 0;
                    m.albedo = half3(.0042, .0040, .0026); m.through = 0; m.shelter = .06;
                    [branch] if (near > 0)
                    {
                        Tier(m, tilt, i.uv + float2(.37, .61) - sight * .20, i.wears, du, dv, .34, lost * .4);
                        // Sun comes in only where the outer leaves let it.
                        half roof = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, i.uv + (beam - sight) * .09, i.wears, du, dv).a;
                        half second = Tier(m, tilt, i.uv + float2(.71, .23) - sight * .09, i.wears, du, dv, .62, lost * .7);
                        lit = lerp(.25, 1 - .75 * roof, second);
                    }
                    else
                    {
                        // From afar the inner tiers are only their mean.
                        m.albedo = half3(.018, .026, .009); m.shelter = .3; lit = .3;
                    }
                    half first = Tier(m, tilt, i.uv, i.wears, du, dv, 1, lost);
                    lit = lerp(lit, lerp(.5, 1, smoothstep(.2, .8, m.shelter)), first);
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
                half shade = KeyShade(p, n) * lit;
                half3 color = Shine(m, eye, shade) + LampLight(p, i.clip, m.normal, m.albedo);
                // Leaves pass the sun on from one to the next, into the shade too,
                // as LeafLight has it for the woods.
                color += m.albedo * _LabKey.rgb * (half3(.058, .064, .020) * (m.shelter * m.through));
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
