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
        [HideInInspector] [NoScaleOffset] _Glazes ("Stone, timber and linen", 2DArray) = "" {}
        [HideInInspector] _GlazeRoughness ("Mean roughness by slice", Vector) = (1, 1, 1, 0)
        [HideInInspector] [NoScaleOffset] _Pigments ("Wet pigments", 2D) = "" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Back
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

        struct InputVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 tint : COLOR;
            float3 surface : TEXCOORD0; // leaf flex, one-based dye row, wheel
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct DistrictVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 local : TEXCOORD1;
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

        float3 Displaced(InputVertex v, uint family)
        {
            float3 p = TransformObjectToWorld(v.position.xyz);
            if (family == 6)
            {
                p.y += SurfaceWaves(p.xz).z;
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

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            uint family = MaterialId(v);
            uint row = (uint)round(255.0 * v.surface.y);
            // Choose the plane from the authored normal. Near a 45-degree
            // bevel the choice must not change as the eye moves past it.
            float3 face = abs(v.normal);
            uint plane = face.y >= max(face.x, face.z) ? 0u : (face.x > face.z ? 1u : 2u);
            o.coating = family | (row << 3u) | (v.surface.z > 0 ? 128u : 0u) | (plane << 8u);
            o.world = Displaced(v, family);
            o.clip = TransformWorldToHClip(o.world);
            o.local = v.position.xyz;
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.albedo = SRGBToLinear(v.tint.rgb);
            return o;
        }

        float4 DepthVertex(InputVertex v) : SV_POSITION
        {
            UNITY_SETUP_INSTANCE_ID(v);
            return TransformWorldToHClip(Displaced(v, MaterialId(v)));
        }

        half4 EmptyFragment() : SV_Target { return 0; }

        // One metre per tile. Pick the dominant plane of the triangle in its
        // own frame, even on a turning wheel. Deck grain runs across the hull.
        half Glaze(float3 local, float3 dx, float3 dy, float footprint, uint family, uint plane,
                   inout float3 normal, inout half3 color)
        {
            uint slice = family == 3u ? 2u : family;
            half mean = _GlazeRoughness[slice];
            if (footprint >= 0.12) return mean;
            float3 u = plane == 0u ? float3(0, 0, 1) : float3(0, 1, 0);
            float3 v = plane == 1u ? float3(0, 0, 1) : float3(1, 0, 0);
            float2 uv = float2(dot(local, u), dot(local, v));
            float2 du = float2(dot(dx, u), dot(dx, v));
            float2 dv = float2(dot(dy, u), dot(dy, v));
            half4 tile = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv, slice, du, dv);
            float3 relief = tile.rgb * 2 - 1;
            float3 slope = TransformObjectToWorldDir(u * relief.x + v * relief.y, false);
            slope -= normal * dot(normal, slope);
            half detail = 1 - smoothstep(0.016, 0.12, footprint);
            normal = normalize(normal * max(0.2, relief.z) + slope * (0.81 * detail));
            color *= 1 + (mean - tile.a) * detail;
            return lerp(mean, tile.a, detail);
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

        half3 Water(float3 p, float3 normal, float3 eye, half3 pigment, Light sun, float direct, float footprint)
        {
            float2 swell = SurfaceWaves(p.xz).xy;
            float2 small = float2(dot(p.xz, float2(9.3, 13.4)), dot(p.xz, float2(-17.2, 7.4)));
            float2 ripple = sin(small - _Weather.w * float2(6.3, 9.7)) * (0.028 + 0.041 * _Weather.z);
            float2 slope = swell + ripple * (1 - smoothstep(0.055, 0.32, footprint));
            float3 n = normalize(normal - float3(slope.x, 0, slope.y));
            float3 ray = reflect(-eye, n);
            half3 reflected = Vault(max(0.02, ray.y));
            half3 field = SAMPLE_TEXTURE2D_LOD(_Clouds, sampler_Clouds, CloudUV(p, ray), 1.6).rgb;
            half cover = CloudCover(field.r) * smoothstep(0.016, 0.22, ray.y);
            reflected = lerp(reflected, CloudLight(field, cover, dot(ray, _SkySun.xyz)), cover * 0.72);
            float fresnel = pow(1 - saturate(dot(eye, n)), 4);
            float sunray = saturate(dot(ray, sun.direction));
            float glitter = 0.27 * pow(sunray, 28) + 1.9 * pow(sunray, 183);
            half3 volume = pigment * (0.14 + 0.72 * _SkySun.w) * (0.68 + 0.32 * direct);
            half3 water = lerp(volume, reflected, 0.19 + 0.7 * fresnel);
            return water + glitter * sun.color * direct;
        }

        half4 DistrictFragment(DistrictVaryings i) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(i);
            float3 p = i.world;
            float3 eye = SafeNormalize(_WorldSpaceCameraPos - p);
            float3 n = normalize(i.normal);
            float3 dx = ddx(i.local), dy = ddy(i.local);
            float footprint = length(abs(dx) + abs(dy));
            uint family = i.coating & 7u;
            uint row = (i.coating >> 3u) & 15u;
            Light sun = DistrictSun(p);
            half mass = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, CloudUV(p, sun.direction)).r;
            half cloud = CloudCover(mass);
            float direct = sun.shadowAttenuation * (1 - cloud * 0.48);
            half3 baseColor = i.albedo;
            half roughness = family == 2u ? 0.31 : (family == 4u ? 0.59 : 0.79);
            half wet = 0;
            if (family != 6u) wet = Wetness(p, n, (i.coating & 128u) != 0u);
            if (row != 0u && (family == 0u || family == 1u || family == 3u))
                roughness = Glaze(i.local, dx, dy, footprint, family, i.coating >> 8u, n, baseColor);
            half3 lamps = LanternLight(p, i.clip, n, eye);
            if (family == 6u)
                return half4(Haze(Water(p, n, eye, i.albedo, sun, direct, footprint) + 0.13 * lamps, p, eye), 1);

            float exposure = saturate(n.y * 0.5 + 0.5);
            half metal = family == 2u ? 1 : 0;
            half cloth = family == 3u ? 1 : 0;
            half leaf = family == 4u ? 1 : 0;
            if (row == 0u)
            {
                // Soft skins carry material IDs only. Dyed garments take up
                // more rain than a face or a fleece.
                row = family == 3u ? 9u : 10u;
                wet *= family == 0u ? 0.14 : 0.68;
            }
            half uptake = family == 5u ? 0 : (0.77 - 0.56 * metal - 0.39 * leaf + 0.16 * cloth);
            baseColor = DampDye(baseColor, row, wet * uptake);
            float daylight = _SkySun.w;
            half3 low = lerp(half3(0.026, 0.042, 0.065), half3(0.203, 0.172, 0.147), daylight);
            half3 high = lerp(half3(0.08, 0.12, 0.208), half3(0.39, 0.536, 0.664), daylight);
            half3 ambient = lerp(low, high, exposure);
            half3 fill = ambient * (0.84 + 0.16 * direct);
            float normalLight = dot(n, sun.direction);
            float wrap = 0.09 + 0.24 * leaf + 0.055 * cloth;
            float diffuse = saturate((normalLight + wrap) / (1 + wrap));
            float edge = pow(1 - saturate(dot(n, eye)), 3);
            float3 halfway = SafeNormalize(eye + sun.direction);
            half film = wet * (1 - 0.88 * cloth);
            half smoothness = saturate(1 - roughness * (1 - 0.58 * film));
            float glint = pow(saturate(dot(n, halfway)), 12 + 164 * smoothness * smoothness);
            float gloss = (0.013 + metal * 0.48 + film * 0.16) * glint * saturate(normalLight * 3);
            half3 rim = (0.035 + cloth * 0.13 + leaf * 0.085) * edge * high;
            rim += high * film * edge * (0.09 + 0.11 * exposure);
            half3 lit = baseColor * (fill + lamps) + rim;
            half3 specular = lerp(half3(1, 1, 1), 0.45 + baseColor, metal);
            lit += (baseColor * diffuse + gloss * specular) * sun.color * direct;
            lit += baseColor * leaf * pow(saturate(dot(-eye, sun.direction)), 3) * sun.color * direct * 0.52;
            if (family == 5u)
                lit += i.albedo * (1.08 + 0.61 * (1 - daylight)) + half3(0.17, 0.077, 0.012);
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
            #pragma fragment EmptyFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;

            float4 Cast(InputVertex v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = Displaced(v, MaterialId(v));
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
                return projected;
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
            #pragma fragment EmptyFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack Off
}
