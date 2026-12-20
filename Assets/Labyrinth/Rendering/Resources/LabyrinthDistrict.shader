Shader "Labyrinth/Tide and Timber"
{
    Properties
    {
        [HideInInspector] _SkySun ("Sun", Vector) = (0, 1, 0, 1)
        [HideInInspector] _Weather ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Air ("Air", Vector) = (0.002, 0, 0.45, -6.18)
        [HideInInspector] _CloudDeck ("Cloud deck", Vector) = (0, 0, 0.00051, 164)
        [HideInInspector] _MillWater ("Mill water", Vector) = (0, 0, 0, 0)
        [HideInInspector] [NoScaleOffset] _Clouds ("Cumulus", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _Glazes ("Surface scans and wave slopes", 2DArray) = "" {}
        [HideInInspector] _GlazeRoughness ("Mean roughness by slice", Vector) = (1, 1, 1, 0)
        [HideInInspector] [NoScaleOffset] _Pigments ("Wet pigments", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _Cutouts ("Twigs, grass, flowers and fronds", 2D) = "" {}
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull [_Cull]
        ZWrite On

        HLSLINCLUDE
        #define LABYRINTH_DISTRICT
        #include "LabyrinthLight.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        TEXTURE2D_ARRAY(_Glazes);
        SAMPLER(sampler_Glazes);
        TEXTURE2D(_Pigments);
        SAMPLER(sampler_Pigments);
        TEXTURE2D(_Cutouts);
        SAMPLER(sampler_Cutouts);

        struct InputVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 tint : COLOR;
            // District: leaf flex, dye row, wheel, card corner or bark.
            // Tailored actors: bind-space metres and negative surface ID.
            float4 surface : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct DistrictVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            #if defined(_FOLIAGE)
                float4 card : TEXCOORD1;
            #else
                float3 local : TEXCOORD1;
            #endif
            half3 normal : TEXCOORD2;
            half3 albedo : TEXCOORD3;
            nointerpolation uint coating : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float2 SwellDirection()
        {
            float2 wind = _Weather.xy;
            return dot(wind, wind) < 0.001 ? float2(0.6, 0.8) : normalize(wind);
        }

        float3 SurfaceWaves(float2 p)
        {
            float2 dir = SwellDirection();
            float2 crosswind = FoldField(dir);
            float2 third = float2(-dir.y, dir.x);
            float3 phase = float3(dot(p, dir) * 1.13, dot(p, crosswind) * 2.71, dot(p, third) * 4.23)
                         - _Weather.w * float3(2.73, 4.65, 5.91);
            float3 amplitude = float3(0.042, 0.019, 0.009) * (0.46 + 0.54 * saturate(length(_Weather.xy) / 11));
            float3 slope = cos(phase) * amplitude * float3(1.13, 2.71, 4.23);
            return float3(dir * slope.x + crosswind * slope.y + third * slope.z, dot(sin(phase), amplitude));
        }

        float3 Displaced(InputVertex v, uint family, out float2 slope)
        {
            float3 p = TransformObjectToWorld(v.position.xyz);
            slope = 0;
            if (family == 6)
            {
                float3 wave = SurfaceWaves(p.xz);
                p.y += wave.z;
                slope = wave.xy;
            }
            if (family == 4 && v.surface.x > 0)
            {
                float phase = dot(p.xz, float2(0.19, 0.14)) - _Weather.w * 1.37;
                float flex = 0.085 * sin(phase + p.y * 0.4) + 0.026 * sin(3.11 * phase + p.y * 1.8);
                p.xz += SwellDirection() * flex * v.surface.x * saturate(length(_Weather.xy) / 8);
            }
            return p;
        }

        uint MaterialId(InputVertex v) { return (uint)round(255.0 * v.tint.a); }

        #if defined(_FOLIAGE)
        float4 PlantCard(float marker, float3 world)
        {
            uint tag = (uint)round(marker * 255.0) - 1u;
            uint corner = tag & 3u;
            float2 uv = float2(corner == 1u || corner == 2u ? 1 : 0, corner >= 2u ? 1 : 0);
            uint layer = (tag >> 2u) & 3u;
            float fade = (tag & 32u) != 0u ? smoothstep(55, 74, length(_WorldSpaceCameraPos - world)) : 0;
            return float4(uv, layer, fade);
        }

        half FoliageCoverage(float4 card)
        {
            half4 layers = SAMPLE_TEXTURE2D(_Cutouts, sampler_Cutouts, card.xy);
            uint kind = (uint)round(card.z);
            half opacity = layers[kind];
            // A coarse mip converges on mean coverage. Raise the threshold
            // before a distant spray becomes a solid sheet.
            float2 width = fwidth(card.xy);
            half shrink = smoothstep(0.14, 0.39, max(width.x, width.y));
            half threshold = lerp(kind == 1u ? 0.30 : 0.34, 0.49, shrink);
            clip(opacity - lerp(threshold, 1.02, card.w));
            return lerp(0.76, 1.16, saturate((opacity - 0.64) * 2.8));
        }
        #endif

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            uint family = MaterialId(v);
            float2 slope;
            o.world = Displaced(v, family, slope);
            uint row = (uint)round(255.0 * saturate(v.surface.y));
            #if defined(_FOLIAGE)
                o.card = PlantCard(v.surface.w, o.world);
                o.coating = 4u | (row << 3u);
            #else
                // Project along the triangle's dominant axis in its own frame.
                // A bevel must not change orientation as the eye passes.
                float3 face = abs(v.normal);
                uint plane = face.y >= max(face.x, face.z) ? 0u : (face.x > face.z ? 1u : 2u);
                uint body = (uint)round(max(0, -v.surface.z));
                uint bark = round(v.surface.w * 255.0) == 17 ? 8192u : 0u;
                if (body != 0u) row = 0u;
                o.coating = family | (row << 3u) | (v.surface.z > 0 ? 128u : 0u) |
                            (plane << 8u) | (body << 10u) | bark;
                o.local = body != 0u ? float3(v.surface.xy, 0) : v.position.xyz;
                if (family == 6u) o.local = float3(slope, 0);
            #endif
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.albedo = SRGBToLinear(v.tint.rgb);
            return o;
        }

        struct DepthVaryings
        {
            float4 clip : SV_POSITION;
            #if defined(_FOLIAGE)
                float4 card : TEXCOORD0;
            #endif
        };

        DepthVaryings DepthVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DepthVaryings o;
            float2 slope;
            float3 p = Displaced(v, MaterialId(v), slope);
            o.clip = TransformWorldToHClip(p);
            #if defined(_FOLIAGE)
                o.card = PlantCard(v.surface.w, p);
            #endif
            return o;
        }

        half4 DepthFragment(DepthVaryings i) : SV_Target
        {
            #if defined(_FOLIAGE)
                FoliageCoverage(i.card);
            #endif
            return 0;
        }

        // Slice 0–6 carries normal/roughness, 7 the breaking waves, and
        // 8–14 linear colour ratios with sky visibility in the last channel.
        struct Finish
        {
            half4 relief;
            half4 dye;
        };

        Finish SampleFinish(float2 uv, float2 dx, float2 dy, uint slice)
        {
            Finish tile;
            tile.relief = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv, slice, dx, dy);
            tile.dye = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv, slice + 8u, dx, dy);
            return tile;
        }

        void BlendFinish(inout Finish a, Finish b, half weight)
        {
            a.relief = lerp(a.relief, b.relief, weight);
            a.dye = lerp(a.dye, b.dye, weight);
        }

        float2 Plane(float3 p, uint plane)
        {
            return plane == 0u ? p.xz : (plane == 1u ? p.zy : p.xy);
        }

        // Broad patches break up the short repeats. Redder worn lanes expose
        // gravel and a steep face sheds its turf. Keep the actual survey tint,
        // wet bank and shade at the foot of a wall intact through the blends.
        Finish GroundFinish(float2 uv, float2 dx, float2 dy, float up, inout half3 tint)
        {
            half variation = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                uv * 0.022, 7, dx * 0.022, dy * 0.022).a - 0.5;
            uv += variation * float2(0.35, -0.27);
            half green = (tint.g - tint.r) / max(0.02, tint.g + tint.r);
            half turf = smoothstep(-0.24, 0.03, green + variation * 0.25);
            half cliff = 1 - smoothstep(0.67, 0.91, up + variation * 0.13);
            tint *= 0.96 + 0.62 * variation;
            // The primary 1.4/1.8 m swatches are captured at different scales.
            // Only transition areas need both sets of samples.
            Finish tile = (Finish)0;
            if (cliff < 1)
            {
                if (turf > 0)
                    tile = SampleFinish(uv * 0.714, dx * 0.714, dy * 0.714, 3u);
                if (turf < 1)
                {
                    Finish path = SampleFinish(uv * 0.556, dx * 0.556, dy * 0.556, 4u);
                    if (turf > 0) BlendFinish(tile, path, 1 - turf);
                    else tile = path;
                }
            }
            if (cliff > 0)
            {
                float2 scale = float2(0.235, 0.31);
                Finish rock = SampleFinish(uv * scale, dx * scale, dy * scale, 0u);
                if (cliff < 1) BlendFinish(tile, rock, cliff);
                else tile = rock;
            }
            return tile;
        }

        // Projected static parts have no UV seams along a course or plank.
        // Wheels and boats keep their local axes as they turn or move.
        half RigidFinish(float3 local, float3 dx, float3 dy, float footprint, uint family,
                         uint plane, bool bark, inout float3 normal, inout half3 tint, out half occlusion)
        {
            uint slice = bark ? 5u : (family == 3u ? 2u : family);
            half mean = family == 7u || bark ? 0.82 : _GlazeRoughness[min(2u, slice)];
            occlusion = 1;
            if (footprint > 0.42 && family != 7u) return mean;
            float2 uv = Plane(local, plane), du = Plane(dx, plane), dv = Plane(dy, plane);
            Finish tile;
            if (family == 7u)
            {
                tile = GroundFinish(uv, du, dv, normal.y, tint);
            }
            else
            {
                float2 scale = float2(0.47, 0.69);
                if (bark) scale = float2(0.89, 0.65);
                else if (family == 1u) scale = float2(0.65, 1.34);
                else if (family == 3u) scale = 5.1;
                tile = SampleFinish(uv * scale, du * scale, dv * scale, slice);
                // The district already darkens old joints and damp feet toward
                // blue-green. Fit lichen to that wear, sparing painted plaster.
                if (family == 0u)
                {
                    half aged = smoothstep(0.02, 0.19, (tint.g - tint.r) / max(0.02, tint.r + tint.g));
                    if (aged > 0)
                    {
                        float2 span = float2(0.55, 1.1);
                        BlendFinish(tile, SampleFinish(uv * span, du * span, dv * span, 6u), aged);
                        tint *= lerp(half3(1, 1, 1), half3(0.95, 1.08, 0.76), aged);
                    }
                }
            }
            half fade = family == 7u ? 1 : 1 - smoothstep(0.086, 0.42, footprint);
            float3 relief = tile.relief.rgb * 2 - 1;
            float3 axis = plane == 0u ? float3(relief.x, 0, relief.y) :
                          (plane == 1u ? float3(0, relief.y, relief.x) : float3(relief.xy, 0));
            float3 slope = TransformObjectToWorldDir(axis, false);
            slope -= normal * dot(normal, slope);
            normal = normalize(normal * max(0.28, relief.z) + slope * fade);
            tint *= lerp(half3(1, 1, 1), tile.dye.rgb * 3, fade);
            occlusion = lerp(1, tile.dye.a, fade);
            return lerp(mean, tile.relief.a, fade);
        }

        // Bind-space UVs follow the fitted joints. Derive the tangent basis
        // from screen derivatives, avoiding a tangent stream on every mesh.
        half Tailoring(float2 uv, float2 du, float2 dv, float3 dx, float3 dy, uint body,
                       uint family, inout float3 normal, inout half3 tint, out half occlusion)
        {
            occlusion = 1;
            if (body == 2u) return 0.18;
            if (family == 2u) return 0.31;
            if (body == 1u)
            {
                half pore = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                    uv * 13, 7, du * 13, dv * 13).a - 0.5;
                tint *= 1 + pore * half3(0.12, 0.18, 0.21);
                return 0.51 + 0.18 * pore;
            }
            // The textile follows the body. A long fibre runs down a lock of
            // hair, and the short worn grain of hide stays on the boots.
            bool hair = body == 3u;
            float2 scale = hair ? float2(3.2, 17) : (family == 3u ? float2(9, 9) : float2(6, 6));
            if (hair) { uv = uv.yx; du = du.yx; dv = dv.yx; }
            uint slice = hair ? 1u : (family == 3u ? 2u : 4u);
            Finish tile = SampleFinish(uv * scale, du * scale, dv * scale, slice);
            tint *= lerp(half3(1, 1, 1), tile.dye.rgb * 3, family == 1u ? 0.36 : 1);
            occlusion = lerp(1, tile.dye.a, 0.60);
            float3 a = cross(dy, normal), b = cross(normal, dx);
            float3 u = a * du.x + b * dv.x, v = a * du.y + b * dv.y;
            float gain = rsqrt(max(1e-18, max(dot(u, u), dot(v, v))));
            float2 relief = tile.relief.xy * 2 - 1;
            normal = normalize(normal + (u * relief.x + v * relief.y) * (gain * 0.63));
            return family == 3u ? tile.relief.a : (hair ? 0.42 : 0.53);
        }

        half Wetness(float3 p, float3 normal, bool wheel)
        {
            // Wind drives rain onto the facing side of sails and walls.
            float catchment = normal.y - dot(normal.xz, _Weather.xy) * 0.12;
            half rain = _Weather.z * saturate(0.13 + 0.87 * catchment);
            if (wheel)
            {
                // Only this rotor dips into the measured millrace. Its axle
                // and the upper spokes stay out of the short band of spray.
                float above = p.y - _MillWater.x;
                float rim = saturate((_MillWater.w - p.y) / max(0.01, _MillWater.z));
                half splash = 1 - smoothstep(0.02, 0.22 + _MillWater.y, above);
                return max(rain, splash * smoothstep(0, 0.05, _MillWater.y) * saturate(2 * rim));
            }
            float height = p.y - _Air.w;
            if (height < 0.55 && height > -0.1) height -= SurfaceWaves(p.xz).z;
            return max(rain, 1 - smoothstep(0.02, 0.46, height));
        }

        half3 DampDye(half3 color, uint row, half wet)
        {
            // Resolve the relative change in linear light, preserving every
            // dry tint and the history of a worn plank or a stained joint.
            if (wet <= 0) return color;
            float y = (row - 0.5) / 15.0;
            float2 dryUV = float2(0.5 / 32.0, y);
            float2 wetUV = float2((0.5 + 31 * wet) / 32.0, y);
            half3 dry = SAMPLE_TEXTURE2D_LOD(_Pigments, sampler_Pigments, dryUV, 0).rgb;
            half3 damp = SAMPLE_TEXTURE2D_LOD(_Pigments, sampler_Pigments, wetUV, 0).rgb;
            return color * (damp / max(dry, 0.004));
        }

        Light DistrictSun(float3 position)
        {
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadow = ComputeScreenPos(TransformWorldToHClip(position));
            #else
                float4 shadow = TransformWorldToShadowCoord(position);
            #endif
            Light light = GetMainLight(shadow);
            light.shadowAttenuation = lerp(light.shadowAttenuation, 1, GetMainLightShadowFade(position));
            return light;
        }

        half3 LanternLight(float3 world, float4 screen, half3 normal, float3 eye)
        {
            half3 spill = 0;
            #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX) || USE_CLUSTER_LIGHT_LOOP
                InputData inputData = (InputData)0;
                inputData.positionWS = world;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = eye;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(screen);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp = GetAdditionalLight(lightIndex, world);
                    half facing = saturate(0.12 + 0.88 * dot(normal, lamp.direction));
                    spill += min(lamp.color * lamp.distanceAttenuation, 2.6) * facing;
                LIGHT_LOOP_END
            #endif
            return spill;
        }

        half3 Water(float3 p, float2 swell, float3 eye, half3 pigment, Light sun, float direct,
                    float3 dx, float3 dy, float footprint)
        {
            // Geometry carries long wave slopes. Advect two shorter wave trains
            // at different speeds across them, using the same incident wind.
            float2 dir = SwellDirection();
            float2x2 wind = float2x2(dir.x, dir.y, -dir.y, dir.x);
            float2 uv = mul(wind, p.xz), du = mul(wind, dx.xz), dv = mul(wind, dy.xz);
            half4 chop = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                uv / 6 - float2(0.157, 0.006) * _Weather.w, 7, du / 6, dv / 6);
            half4 ripple = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                FoldField(uv) * 0.431 - float2(0.264, -0.018) * _Weather.w, 7,
                FoldField(du) * 0.431, FoldField(dv) * 0.431);
            float gust = saturate(length(_Weather.xy) / 8);
            float2 slope = (chop.rg - 0.5) * (0.218 + 0.20 * gust);
            slope += (ripple.rg - 0.5) * (0.125 + 0.083 * _Weather.z);
            slope = swell * (1 - smoothstep(0.21, 1.2, footprint)) + mul(slope, wind);
            float3 n = normalize(float3(-slope.x, 1, -slope.y));
            float3 ray = reflect(-eye, n);
            float facing = dot(ray, _SkySun.xyz);
            half3 reflected = Vault(max(0.018, ray.y), facing);
            half4 field = SAMPLE_TEXTURE2D_LOD(_Clouds, sampler_Clouds, CloudUV(p, ray), 1.4);
            half cover = CloudCover(field.r) * smoothstep(0.026, 0.19, ray.y);
            reflected = lerp(reflected, CloudLight(field, cover, facing, 0.43), cover * 0.78);
            // The water mesh encodes shoaling from the surveyed bed in its
            // green channel. Deep water absorbs red, foam forms at the dry edge.
            half shoal = saturate((sqrt(pigment.g) - 0.301) * 2.45);
            half3 volume = pigment * lerp(half3(0.48, 0.65, 0.91), half3(0.85, 1.03, 0.96), shoal);
            volume *= (0.12 + 0.84 * _SkySun.w) * (0.52 + 0.48 * direct);
            half grazing = 1 - saturate(dot(eye, n));
            half fresnel = 0.029 + 0.90 * grazing * grazing * grazing * grazing * grazing;
            // A ray reflected back into the next crest sees water, not sky.
            fresnel *= smoothstep(-0.10, 0.035, ray.y) * (1 - 0.33 * shoal);
            half3 water = lerp(volume, reflected, fresnel);
            float miss = max(0, 1 - dot(ray, sun.direction));
            float sunDisk = 1 / (1 + 2750 * miss);
            float glitter = 0.145 / (1 + 55 * miss) + 5.7 * sunDisk * sunDisk;
            water += glitter * sun.color * direct;
            float wash = shoal + 0.18 * (chop.b - 0.5) + 0.14 * (chop.a - 0.5);
            half froth = smoothstep(0.83, 1.02, wash) * smoothstep(0.34, 0.71, ripple.a + 0.23 * (ripple.b - 0.5));
            half3 foam = half3(0.78, 0.89, 0.91) * (0.11 + 0.56 * _SkySun.w + 0.41 * direct * sun.color);
            return lerp(water, foam, froth);
        }

        // Roughness controls both the width and the energy of the highlight.
        // Use a GGX distribution, correlated Smith visibility approximation
        // and Schlick Fresnel. The key is normalized for diffuse albedo.
        half3 SunGlint(float3 n, float3 light, float3 eye, float noL, float noV, half rough, half3 f0)
        {
            float3 h = SafeNormalize(eye + light);
            float nh = saturate(dot(n, h));
            float a = max(0.045, rough * rough);
            float a2 = a * a;
            float denom = nh * nh * (a2 - 1) + 1;
            float distribution = a2 / (denom * denom);
            float shading = 0.5 / max(0.055, lerp(2 * noL * noV, noL + noV, a));
            float edge = 1 - saturate(dot(eye, h));
            float fresnel = edge * edge * edge * edge * edge;
            return min(2.6, lerp(f0, half3(1, 1, 1), fresnel) * (distribution * shading * noL));
        }

        half4 DistrictFragment(DistrictVaryings i) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(i);
            float3 p = i.world;
            float3 eye = SafeNormalize(_WorldSpaceCameraPos - p);
            float3 n = normalize(i.normal);
            uint row = (i.coating >> 3u) & 15u;
            half3 baseColor = i.albedo;
            half roughness = 0.73;
            half occlusion = 1;
            #if defined(_FOLIAGE)
                uint family = 4u, body = 0u;
                baseColor *= FoliageCoverage(i.card);
                roughness = 0.65;
                // A leaf's normal belongs to its spray. Keep both sides open
                // to skylight and transmit some sun through the back.
                n = normalize(n + float3(0, 0.23, 0));
            #else
                uint family = i.coating & 7u;
                uint body = (i.coating >> 10u) & 7u;
                float3 dx = ddx(i.world), dy = ddy(i.world);
                float3 du = ddx(i.local), dv = ddy(i.local);
                float footprint = length(abs(dx) + abs(dy));
            #endif
            Light sun = DistrictSun(p);
            half mass = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, CloudUV(p, sun.direction)).r;
            half cloud = CloudCover(mass);
            float direct = sun.shadowAttenuation * (1 - cloud * 0.54);
            #if !defined(_FOLIAGE)
                if (family == 6u)
                {
                    half3 sea = Water(p, i.local.xy, eye, baseColor, sun, direct, dx, dy, footprint);
                    return half4(Haze(sea + 0.13 * LanternLight(p, i.clip, n, eye), p, eye), 1);
                }
                if (body != 0u)
                    roughness = Tailoring(i.local.xy, du.xy, dv.xy, dx, dy, body, family, n, baseColor, occlusion);
                else if (row != 0u && (family <= 1u || family == 3u || family == 7u))
                    roughness = RigidFinish(i.local, du, dv, footprint, family, (i.coating >> 8u) & 3u,
                                            (i.coating & 8192u) != 0u, n, baseColor, occlusion);
                else if (family == 2u) roughness = 0.31;
            #endif
            half wet = Wetness(p, n, (i.coating & 128u) != 0u);
            half metal = family == 2u ? 1 : 0;
            half cloth = family == 3u ? 1 : 0;
            half leaf = family == 4u ? 1 : 0;
            if (row == 0u)
            {
                row = family == 3u ? 9u : 10u;
                wet *= family == 0u ? 0.14 : 0.68;
            }
            half uptake = family == 5u ? 0 : (0.77 - 0.56 * metal - 0.39 * leaf + 0.16 * cloth);
            baseColor = DampDye(baseColor, row, wet * uptake);
            float day = _SkySun.w;
            half3 low = lerp(half3(0.022, 0.036, 0.059), half3(0.153, 0.123, 0.097), day);
            half3 high = lerp(half3(0.072, 0.107, 0.186), half3(0.296, 0.407, 0.534), day);
            high *= 1 - 0.15 * _Weather.z;
            half exposure = saturate(n.y * 0.5 + 0.5);
            half3 ambient = lerp(low, high, exposure) * (0.75 + 0.25 * direct) * occlusion;
            half3 lamps = LanternLight(p, i.clip, n, eye);
            float facing = dot(n, sun.direction);
            float noL = saturate(facing), noV = saturate(dot(n, eye));
            float edge = (1 - noV) * (1 - noV) * (1 - noV);
            half wrap = 0.043 + 0.28 * leaf + 0.09 * cloth;
            half3 diffuse = saturate((facing + wrap) / (1 + wrap));
            half film = wet * (1 - 0.88 * cloth);
            half3 specular = lerp(half3(0.025, 0.025, 0.025), 0.14 + 0.70 * baseColor, metal);
            half3 sheen = high * (0.13 * cloth + 0.068 * leaf + 0.138 * film) * edge;
            if (body == 1u)
            {
                // Red light travels farther through skin at the terminator.
                half3 scatter = half3(0.38, 0.22, 0.14);
                diffuse = saturate((facing + scatter) / (1 + scatter));
                sheen += baseColor * half3(0.082, 0.037, 0.018) * day * edge;
            }
            if (body == 2u)
            {
                // A small reflection of the actual sky on the cornea.
                float rise = reflect(-eye, n).y;
                sheen += high * smoothstep(0.14, 0.67, rise) * (0.077 + 0.22 * edge);
            }
            if (body == 3u) sheen += high * edge * 0.132;
            roughness *= 1 - 0.51 * film;
            half3 glint = SunGlint(n, sun.direction, eye, noL, noV, roughness, specular);
            half3 reflected = lerp(low, high, saturate(reflect(-eye, n).y * 0.72 + 0.46));
            sheen += reflected * specular * (1 - roughness) * (0.34 + 0.66 * occlusion);
            half3 lit = baseColor * (ambient + lamps) + sheen;
            lit += (baseColor * diffuse * (1 - 0.64 * metal) + glint) * sun.color * direct;
            float back = saturate(dot(-eye, sun.direction));
            lit += baseColor * leaf * (0.14 * saturate(-facing) + 0.51 * back * back * back) * sun.color * direct;
            if (family == 5u)
                lit += i.albedo * (1.08 + 0.61 * (1 - day)) + half3(0.17, 0.077, 0.012);
            return half4(Haze(lit, p, eye), 1);
        }
        ENDHLSL

        Pass
        {
            Name "District"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DistrictVertex
            #pragma fragment DistrictFragment
            #pragma multi_compile_local _ _FOLIAGE
            #pragma multi_compile_instancing
            #pragma multi_compile _ _ADDITIONAL_LIGHTS _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Cast
            #pragma fragment DepthFragment
            #pragma multi_compile_local _ _FOLIAGE
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;

            DepthVaryings Cast(InputVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                DepthVaryings o;
                float2 slope;
                float3 p = Displaced(v, MaterialId(v), slope);
                float3 n = TransformObjectToWorldNormal(v.normal);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 light = normalize(_LightPosition - p);
                #else
                    float3 light = _LightDirection;
                #endif
                float4 projected = TransformWorldToHClip(ApplyShadowBias(p, n, light));
                #if UNITY_REVERSED_Z
                    projected.z = min(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    projected.z = max(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.clip = projected;
                #if defined(_FOLIAGE)
                    o.card = PlantCard(v.surface.w, p);
                #endif
                return o;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Depth"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_local _ _FOLIAGE
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack Off
}
