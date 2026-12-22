Shader "Labyrinth/Ground"
{
    // The surveyed land, from the sea bed to the ridge. Each vertex carries
    // what the survey knows. The scans supply the grain.
    Properties
    {
        [HideInInspector] [NoScaleOffset] _LabSkin ("Colour and height", 2DArray) = "" {}
        [HideInInspector] [NoScaleOffset] _LabGrain ("Slope, roughness and shelter", 2DArray) = "" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSkins.hlsl"
        #include "LabyrinthSurf.hlsl"

        struct GroundVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 facts : COLOR;       // wear, bare rock, tilled, material
            float4 more : TEXCOORD0;    // depth under still water, sand, litter, moisture
        };

        struct GroundVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half4 facts : TEXCOORD2;
            half4 more : TEXCOORD3;
        };

        GroundVaryings GroundVertexMain(GroundVertex v)
        {
            GroundVaryings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.facts = v.facts;
            o.more = v.more;
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }

        struct GroundDepth { float4 clip : SV_POSITION; };
        half4 GroundDepthFragment(GroundDepth i) : SV_Target { return 0; }
        ENDHLSL

        Pass
        {
            Name "Ground"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVertexMain
            #pragma fragment GroundFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 GroundFragment(GroundVaryings i) : SV_Target
            {
                float3 p = i.world, eye = _WorldSpaceCameraPos - p;
                float away = length(eye);
                eye /= max(1e-3, away);
                float3 n = normalize(i.normal);
                float3 dx = ddx(p), dy = ddy(p);
                float sea = _LabHaze.w, above = p.y - sea;
                float2 flat = p.xz;
                float wide = Patch(flat * .043), mid = Patch(flat * .21 + 7.3), fine = Patch(flat * .9 + 3.1);
                float mottle = wide * .5 + mid * .33 + fine * .17;    // 0..1
                float wear = i.facts.x, bare = i.facts.y, tilled = i.facts.z;
                float sand = i.more.y, litter = i.more.z, moist = i.more.w;
                float under = (i.more.x * 255 - 128) / 64;            // of any still water
                bool marine = above < 6 && sand > .02 || under > 0 && above < .04;
                float drowned = marine || under < 1.9 && above < .05 ? max(under, -above) : under;
                if (above < -.3) drowned = max(drowned, -above);
                float slope = 1 - n.y;

                // The sea's reach, moved by the last few waves.
                float4 coast = 0;
                float film = 0, wash = 0;
                float edge = sand * smoothstep(3.4, 1.2, above + .8 * (mottle - .5));
                [branch] if (above < 1.7 && above > -1.2)
                {
                    coast = CoastAt(flat);
                    float seconds = _LabWind.w;
                    // The sea now, and the wave the sand still holds.
                    float2 now = Washed(coast, flat, seconds);
                    if (marine) drowned = max(0, now.x - above);
                    wash = smoothstep(.055, -.02, above - now.y);
                    film = smoothstep(.03, -.01, above - now.x - .012) * (1 - smoothstep(.0, .3, drowned));
                    // Sand just left by a wave still mirrors the sky.
                    film = max(film, .85 * smoothstep(.03, -.05, above - now.y) * (1 - smoothstep(0, .2, drowned)));
                    // A damp band stays above the highest wave.
                    wash = max(wash, .72 * smoothstep(.62, .12, above + .3 * (mid - .5)));
                }

                // What lies on the ground, from the bottom up.
                Skin ground = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_SOIL);
                float turf = saturate(1.25 - 1.15 * litter - 1.9 * wear - 1.4 * tilled - 1.25 * edge + .5 * (mottle - .5));
                turf *= smoothstep(.62, .4, slope + .2 * (mid - .5));
                float sward = 0;
                [branch] if (turf > .01)
                {
                    Skin grass = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_TURF);
                    // Sun-bleached on dry banks, deep green in the damp.
                    half3 dry = half3(1.65, 1.32, .92), lush = half3(.86, 1.02, .74);
                    grass.albedo *= lerp(dry, lush, saturate(moist * 1.15 + .55 * (wide - .5))) * (.82 + .36 * mid);
                    sward = LaySkin(ground, grass, turf);
                }
                [branch] if (litter > .01)
                {
                    Skin leaves = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_LEAVES);
                    leaves.albedo *= lerp(half3(1.12, .95, .78), half3(.72, .78, .62), saturate(moist + .4 * (mid - .5)));
                    LaySkin(ground, leaves, saturate(1.5 * litter - 1.6 * wear - edge + .35 * (mid - .5)) * smoothstep(.7, .45, slope));
                }
                [branch] if (wear > .02)
                {
                    Skin path = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_PATH);
                    LaySkin(ground, path, saturate(1.35 * wear + .5 * (fine - .5)));
                }
                float brook = smoothstep(-.18, .10, under + .16 * (mid - .5)) * (marine ? 0 : 1);
                [branch] if (brook > .01)
                {
                    Skin bed = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_STONES);
                    LaySkin(ground, bed, brook);
                }
                [branch] if (edge > .01 || marine && above < .2)
                {
                    float shore = max(edge, above < .2 ? smoothstep(.2, -.4, above) : 0);
                    Skin beach = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_SAND);
                    Skin wetter = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_RIPPLES);
                    // Packed by the sea, but the same sand.
                    wetter.albedo = lerp(wetter.albedo, beach.albedo * (.42 + .8 * wetter.height), .7);
                    LaySkin(beach, wetter, smoothstep(.75, .25, above + .5 * (mid - .5)));
                                        // Shingle gathers in banks near the top of the beach and on steep ones.
                    float stones = smoothstep(.54, .74, wide * .62 + mid * .38 + 1.6 * (slope - .05)) * smoothstep(-.6, .4, above) * smoothstep(2.4, 1.1, above);
                    [branch] if (stones > .01)
                    {
                        Skin shingle = TakeSkin(flat, dx.xz, dy.xz, away, SKIN_SHINGLE);
                        LaySkin(beach, shingle, stones);
                    }
                    LaySkin(ground, beach, saturate(shore * 1.3));
                }
                float cliff = smoothstep(.24, .42, slope + .20 * (bare - .4) + .12 * (mid - .5));
                float3 up = n;
                float3 bumped;
                [branch] if (cliff > .01)
                {
                    bool across = abs(n.x) > abs(n.z);
                    float2 side = across ? float2(p.z, p.y) : float2(p.x, p.y);
                    float2 sx = across ? float2(dx.z, dx.y) : float2(dx.x, dx.y), sy = across ? float2(dy.z, dy.y) : float2(dy.x, dy.y);
                    Skin rock = TakeSkin(side, sx, sy, away, SKIN_CLIFF);
                    Skin old = TakeSkin(side, sx, sy, away, SKIN_GRANITE);
                    LaySkin(rock, old, saturate(.35 + 1.1 * (wide - .5) + .6 * n.y));
                    float w = LaySkin(ground, rock, cliff);
                    float3 u = across ? float3(0, 0, 1) : float3(1, 0, 0);
                    float3 flatWay = float3(ground.slope.x, 0, ground.slope.y), sideWay = u * ground.slope.x + float3(0, ground.slope.y, 0);
                    bumped = lerp(flatWay, sideWay, w);
                }
                else bumped = float3(ground.slope.x, 0, ground.slope.y);

                // Water darkens a surface by filling it, and makes it shine.
                float soak = saturate(max(wash, max(smoothstep(-.32, .04, under), _LabWet.y * saturate(.4 + n.y))));
                float pool = saturate(film + _LabWet.y * smoothstep(.62, .3, ground.height + .3 * (mid - .5)) * smoothstep(.93, .985, n.y) * .9);
                float gone = saturate(drowned * 6);
                ground.albedo *= lerp(1, .46 + .16 * ground.albedo, soak);
                ground.rough = lerp(ground.rough, .30 + .25 * ground.rough, soak * (1 - gone));
                pool *= 1 - .8 * sward;
                ground.rough = lerp(ground.rough, .05, pool * (1 - gone));
                bumped *= (1 - .9 * pool) * (1 - .35 * soak);
                float3 facing = normalize(n + bumped - n * dot(bumped, n));

                Matter m;
                m.albedo = ground.albedo;
                m.rough = ground.rough;
                m.normal = facing;
                float shelter = 1 - SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, flat * _LabShelterMap.xy + _LabShelterMap.zw, 0).r * .8;
                m.shelter = ground.shelter * shelter;
                // Between blades there is mostly shade to reflect.
                m.shine = lerp(lerp(.035, .010, sward * smoothstep(2, 14, away)), .022, soak);
                m.through = 0;
                half shade = KeyShade(p, n);
                half3 color;
                [branch] if (drowned > .02)
                {
                    // Seen and lit through water: both paths cost light.
                    float murk = marine ? saturate(.25 - .02 * drowned) : .55;
                    float path = drowned * (1 / max(.3, abs(_LabSun.y))) ;
                    float look = drowned / max(.28, eye.y);
                    m.shine = 0;
                    half focus = Caustic(flat + _LabSun.xz * drowned, _LabWind.w, dx.xz, dy.xz);
                    half3 dance = 1 + (focus * 3.2 - .75) * saturate(drowned * 2.2) * exp(-.22 * drowned);
                    half3 key = _LabKey.rgb * shade * saturate(dot(facing, _LabSun.xyz)) * dance * WaterClear(path, murk) * .92;
                    half3 all = AmbientLight(facing, m.shelter) * WaterClear(drowned * 1.2, murk);
                    color = m.albedo * (key + all) * WaterClear(look, murk);
                    color += LampLight(p, i.clip, facing, m.albedo) * WaterClear(look, murk);
                }
                else
                {
                    color = Shine(m, eye, shade) + LampLight(p, i.clip, facing, m.albedo);
                }
                return half4(Develop(Through(color, p)), 1);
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
            #pragma vertex GroundCast
            #pragma fragment GroundDepthFragment
            float3 _LightDirection;
            GroundDepth GroundCast(GroundVertex v)
            {
                GroundDepth o;
                float3 p = TransformObjectToWorld(v.position.xyz), n = TransformObjectToWorldNormal(v.normal);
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
