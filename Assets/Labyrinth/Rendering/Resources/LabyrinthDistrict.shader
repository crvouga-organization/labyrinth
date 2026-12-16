Shader "Labyrinth/Tide and Timber"
{
    Properties
    {
        [HideInInspector] _SkySun ("Sun", Vector) = (0, 1, 0, 1)
        [HideInInspector] _Weather ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Air ("Air", Vector) = (0.002, 0, 0.45, -6.18)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #include "LabyrinthLight.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        struct InputVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 tint : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct DistrictVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 local : TEXCOORD1;
            half3 normal : TEXCOORD2;
            half3 albedo : TEXCOORD3;
            nointerpolation uint family : TEXCOORD4;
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
            if (family == 4)
            {
                float phase = dot(p.xz, float2(0.19, 0.14)) - _Weather.w * 1.37;
                float flex = 0.085 * sin(phase + p.y * 0.4) + 0.026 * sin(3.11 * phase + p.y * 1.8);
                p.xz += SwellDirection() * flex * saturate(length(_Weather.xy) / 8);
            }
            return p;
        }

        uint MaterialId(InputVertex v) { return (uint)round(255.0 * v.tint.a); }

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            o.family = MaterialId(v);
            o.world = Displaced(v, o.family);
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

        half3 Patina(float3 p, half3 color, uint family, float footprint)
        {
            // Evaluate grain in the object's own frame. Suppress strokes as
            // they approach one pixel, including on a turning shutter or deck.
            float2 section = p.xz + p.y * float2(0.39, 0.72);
            float wash = SoftField(section * 0.72);
            float small = SoftField(FoldField(section) * 6.4);
            float mask = 1 - smoothstep(0.035, 0.19, footprint);
            float strokes = 0;
            if (family == 1)
            {
                float axis = p.y + p.x * 0.21 + 0.081 * wash + 0.018 * small;
                strokes = 0.059 * sin(axis * 76.0) * (1 - smoothstep(0.012, 0.052, footprint));
                strokes += 0.073 * (small - 0.5);
            }
            else if (family == 3)
            {
                strokes = 0.039 * sin(section.x * 302) * sin(section.y * 225)
                        * (1 - smoothstep(0.002, 0.012, footprint));
            }
            else if (family == 0) strokes = 0.135 * (small - 0.5);
            return color * (1 + (wash - 0.5) * 0.14 + mask * strokes);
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
            float fresnel = pow(1 - saturate(dot(eye, n)), 4);
            float sunray = saturate(dot(ray, sun.direction));
            float glitter = 0.27 * pow(sunray, 28) + 1.9 * pow(sunray, 183);
            half3 volume = pigment * (0.14 + 0.72 * _SkySun.w) * (0.68 + 0.32 * direct);
            half3 water = lerp(volume, reflected, 0.19 + 0.7 * fresnel);
            return water + glitter * sun.color * direct;
        }

        half4 DistrictFragment(DistrictVaryings i) : SV_Target
        {
            float3 p = i.world;
            float3 eye = SafeNormalize(_WorldSpaceCameraPos - p);
            float3 n = normalize(i.normal);
            float footprint = length(fwidth(i.local));
            Light sun = DistrictSun(p);
            half3 lamps = LanternLight(p, i.clip, n, eye);
            float cloud = CloudCover(p, sun.direction);
            float direct = sun.shadowAttenuation * (1 - cloud * 0.48);
            if (i.family == 6)
                return half4(Haze(Water(p, n, eye, i.albedo, sun, direct, footprint) + 0.13 * lamps, p, eye), 1);

            half3 baseColor = Patina(i.local, i.albedo, i.family, footprint);
            float exposure = saturate(n.y * 0.5 + 0.5);
            float wet = _Weather.z * (0.32 + 0.68 * exposure);
            float salt = (1 - smoothstep(0.1, 1.05, p.y - _Air.w)) * (1 - max(0, n.y));
            wet = saturate(wet + salt * 0.54);
            float metal = i.family == 2 ? 1 : 0;
            float cloth = i.family == 3 ? 1 : 0;
            float leaf = i.family == 4 ? 1 : 0;
            baseColor *= 1 - wet * (0.23 - 0.13 * metal);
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
            float smoothness = saturate(0.09 + metal * 0.61 + wet * 0.4 - cloth * 0.1);
            float glint = pow(saturate(dot(n, halfway)), 12 + 109 * smoothness);
            float gloss = (0.018 + metal * 0.52 + wet * 0.15) * glint * saturate(normalLight * 3);
            half3 rim = (0.035 + cloth * 0.13 + leaf * 0.085) * edge * high;
            half3 lit = baseColor * (fill + lamps) + rim;
            lit += (baseColor * diffuse + gloss) * sun.color * direct;
            lit += baseColor * leaf * pow(saturate(dot(-eye, sun.direction)), 3) * sun.color * direct * 0.52;
            if (i.family == 5)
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
