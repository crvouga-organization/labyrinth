Shader "Labyrinth/Tide and Timber"
{
    Properties
    {
        [HideInInspector] _MillWater ("Mill water", Vector) = (0, 0, 0, 0)
        [HideInInspector] [NoScaleOffset] _Glazes ("Surface scans", 2DArray) = "" {}
        [HideInInspector] _GlazeRoughness ("Mean roughness by slice", Vector) = (1, 1, 1, 0)
        [HideInInspector] [NoScaleOffset] _Pigments ("Wet pigments", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _Cutouts ("Twigs, grass, flowers and fronds", 2D) = "" {}
        [HideInInspector] _Tideglass ("Tideglass dimensions", Vector) = (1, 1, 1, 1)
        [HideInInspector] [NoScaleOffset] _Contacts ("Local bearing surfaces", 2D) = "black" {}
        [HideInInspector] _ContactMap ("Contact field origin and scale", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _Coverage ("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull [_Cull]
        ZWrite On

        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MillWater; // water level, immersion, wheel radius and axle height in metres
            float4 _GlazeRoughness; // stone, timber, linen, unused
            float4 _Tideglass; // inverse height, rib pin radius, grip radius, grip thickness
            float4 _ContactMap; // origin in world metres, reciprocal span
        CBUFFER_END

        // The older names for facts of the frame.
        #define _Weather float4(_LabWind.xy, _LabWet.x, _LabWind.w)
        #define DAYLIGHT (1 - _LabWet.w)

        float2 FoldField(float2 p) { return float2(.8 * p.x + .6 * p.y, .8 * p.y - .6 * p.x); }
        half3 Vault(float3 ray) { return Dome(normalize(float3(ray.x, max(.01, ray.y), ray.z)), 2.5); }

        TEXTURE2D_ARRAY(_Glazes);
        SAMPLER(sampler_Glazes);
        TEXTURE2D(_Pigments);
        SAMPLER(sampler_Pigments);
        TEXTURE2D(_Cutouts);
        SAMPLER(sampler_Cutouts);
        TEXTURE2D(_Contacts);
        SAMPLER(sampler_Contacts);
        struct InputVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 tint : COLOR;
            // Water: current X, Z, wind fetch and energy at the drop.
            // District: leaf flex, dye row, wheel, card corner or panel.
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
                float4 local : TEXCOORD1;
            #endif
            half3 normal : TEXCOORD2;
            half4 albedo : TEXCOORD3;
            nointerpolation uint coating : TEXCOORD4;
        };

        float2 SwellDirection()
        {
            float2 wind = _Weather.xy;
            return dot(wind, wind) < 0.001 ? float2(0.6, 0.8) : normalize(wind);
        }

        float3 Displaced(InputVertex v, uint family, out float2 waveDirection)
        {
            float3 p = TransformObjectToWorld(v.position.xyz);
            waveDirection = 0;
            if (family == 4 && v.surface.x > 0)
            {
                float phase = dot(p.xz, float2(0.19, 0.14)) - _Weather.w * 1.37;
                float flex = 0.085 * sin(phase + p.y * 0.4) + 0.026 * sin(3.11 * phase + p.y * 1.8);
                p.xz += SwellDirection() * flex * v.surface.x * saturate(length(_Weather.xy) / 8);
            }
            // A travelling ripple grows towards the pennant points. The hoist
            // stays fixed. Body vertices carry bind UVs and a negative tag.
            if (family == 3 && v.surface.z == 0 && v.surface.x > 0)
            {
                float reach = v.surface.x;
                float speed = saturate(length(_Weather.xy) * .1);
                float phase = reach * 10.7 + p.y * .54 - _Weather.w * (3.8 + 4.7 * speed);
                float billow = .126 * sin(phase) + .033 * sin(2.37 * phase);
                p.z += reach * (.073 * clamp(_Weather.y * .1, -1, 1) + billow * speed);
                p.y += reach * (.053 * sin(phase * .83) * speed - .19 * (1 - speed));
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
            float2 dx = ddx(card.xy), dy = ddy(card.xy);
            float2 width = abs(dx) + abs(dy);
            half span = max(width.x, width.y);
            // Compare the projected area with the sum of edge lengths
            // squared. A small ratio means a streak seen edge on.
            float area = abs(dx.x * dy.y - dx.y * dy.x);
            half roundness = 2 * area / max(1e-12, dot(dx, dx) + dot(dy, dy));
            if (kind == 0u || kind == 3u)
            {
                half taper = 1 - smoothstep(.34, .65, roundness);
                half2 mid = card.xy - half2(.5, .51);
                half visible = opacity - .34 - taper * (.58 + .56 * abs(mid.x) + .40 * card.y);
                // The last mip averages the whole mask. Keep its footprint
                // as a rounded sprig while the individual leaves disappear.
                half patch = (kind == 0u ? .16 : .12) - dot(mid, mid);
                clip(lerp(visible, patch, smoothstep(.085, .42, span)) - .68 * card.w);
            }
            else
            {
                // Once a short fan projects to a sliver, no individual
                // blade should survive as a continuous bright line.
                half threshold = lerp(kind == 1u ? .376 : .341, 1.02, smoothstep(.15, .75, span));
                half edge = saturate((.244 - roundness) * 8.2);
                clip(opacity - lerp(threshold, 1.02, max(card.w, edge)));
            }
            return lerp(0.68, 1.23, saturate((opacity - 0.64) * 2.8));
        }
        #endif

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            uint family = MaterialId(v);
            float2 waveDirection;
            o.world = Displaced(v, family, waveDirection);
            o.normal = TransformObjectToWorldNormal(v.normal);
            float3 dye = v.tint.rgb;
            o.albedo = half4(SRGBToLinear(dye), 0);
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
                uint detail = (uint)round(v.surface.w * 255.0);
                if (body != 0u) row = 0u;
                o.coating = family | (row << 3u) | (v.surface.z > 0 ? 128u : 0u) |
                            (plane << 8u) | (body << 10u) | ((detail >> 2u) << 13u);
                o.local = body != 0u ? float4(v.surface.xy, 0, 0) : float4(v.position.xyz, 0);
                // Reuse the spare fourth components for distances to joints.
                uint corner = detail & 3u;
                o.local.w = family == 7u ? v.surface.x : (corner == 1u || corner == 2u ? 1 : 0);
                o.albedo.a = corner >= 2u ? 1 : 0;
            #endif
            o.clip = TransformWorldToHClip(o.world);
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
            float2 waveDirection;
            float3 p = Displaced(v, MaterialId(v), waveDirection);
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
        // 15–17 store both normal slopes, luminance and roughness for
        // chipped limewash, skin folds and worn metal.
        struct Finish
        {
            half4 relief;
            half4 dye;
        };

        // Texture coordinates are numeric. Selecting small uint constants
        // beside float UVs can turn them into subnormal bit patterns in
        // translated WebGL shaders. A driver may flush those to layer zero.
        Finish SampleFinish(float2 uv, float2 dx, float2 dy, float slice)
        {
            Finish tile;
            tile.relief = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv, slice, dx, dy);
            tile.dye = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv, slice + 8.0, dx, dy);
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

        // Projected static parts have no UV seams along a course or plank.
        // Wheels and boats keep their local axes as they turn or move.
        half RigidFinish(float3 local, float3 dx, float3 dy, float footprint, uint family,
                         uint plane, uint finish, half2 panel, inout float3 normal, inout half3 tint,
                         out half occlusion)
        {
            uint kind = finish & 15u;
            bool bark = kind == 4u;
            bool drum = kind == 11u;
            float slice = bark ? 5.0 : (family == 3u ? 2.0 : float(family));
            // A variable vector index becomes a per-fragment lookup into a
            // temporary matrix in WebGL. Select the same three means directly.
            half mean = family == 7u || bark ? 0.82 : family == 2u ? 0.44 :
                         (slice == 0.0 ? _GlazeRoughness.x :
                         (slice == 1.0 ? _GlazeRoughness.y : _GlazeRoughness.z));
            occlusion = 1;
            if (footprint > 0.42 && family != 7u) return mean;
            if (bark)
            {
                // Smooth corner normals can pick opposite projections for
                // the two halves of a horizontal limb. Use its fitted face.
                float3 side = abs(cross(dx, dy));
                plane = side.y >= max(side.x, side.z) ? 0u : (side.x > side.z ? 1u : 2u);
            }
            float2 uv = Plane(local, plane), du = Plane(dx, plane), dv = Plane(dy, plane);
            half fade = family == 7u ? 1 : 1 - smoothstep(0.086, 0.42, footprint);
            half shelter = 1;
            Finish tile;
            {
                float2 scale = float2(0.47, 0.69);
                float beddingTilt = 0;
                if (bark) scale = float2(0.89, 0.65);
                else if (family == 1u) scale = float2(0.65, 1.34);
                else if (family == 3u) scale = 5.1;
                if (kind >= 5u)
                {
                    // Each board and each quarry lift came from a different
                    // cut. Keep the offset and direction with the whole panel.
                    uv += float(finish >> 4u) * float2(0.481, 0.357);
                    half2 rim = min(panel, 1 - panel);
                    half seam = min(rim.x, rim.y);
                    if (kind == 7u) { uv = uv.yx; du = du.yx; dv = dv.yx; }
                    if (kind >= 12u)
                    {
                        // The same broad block can span several metres. Vary
                        // its grain direction, scale and dip as a unit. Keep
                        // mip derivatives in the same basis as the sample.
                        float rate = float(finish >> 4u);
                        scale = float2(.233 + .052 * rate, .291 + .071 * rate);
                        if ((kind & 1u) != 0u) scale.x = -scale.x;
                        beddingTilt = ((kind & 2u) != 0u ? -1 : 1) * (.093 + rate * .062);
                        uv.y += uv.x * beddingTilt;
                        du.y += du.x * beddingTilt;
                        dv.y += dv.x * beddingTilt;
                    }
                    if (drum)
                    {
                        // The continuous skin winds round the tower in strips
                        // of four faces. Never darken this virtual seam.
                        float2 tangent = float2(normal.z, -normal.x);
                        uv = float2(panel.x + float(finish >> 4u), local.y);
                        du = float2(dot(dx.xz, tangent) * 1.6, dx.y);
                        dv = float2(dot(dy.xz, tangent) * 1.6, dy.y);
                        scale = float2(.25, .39);
                    }
                    else if (kind == 8u)
                    {
                        // Lime and sand are much finer than the cut stone
                        // below. Shaded edges meet the eave and sill.
                        scale = .36;
                        shelter = 0.36 + 0.64 * smoothstep(0, 0.12, seam);
                        tint *= 0.78 + 0.22 * smoothstep(0, 0.18, seam);
                    }
                    else
                    {
                        half joint = smoothstep(0, family == 1u ? 0.014 : 0.052, seam);
                        shelter = 0.75 + 0.25 * joint;
                        tint *= 0.91 + 0.09 * joint;
                    }
                }
                if (family == 2u)
                {
                    // Track the casting in object space as gates rise and
                    // equipment turns. A recently rubbed part keeps its lustre.
                    const float repeat = 2.4;
                    half4 alloy = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv * repeat, 17,
                        du * repeat, dv * repeat);
                    half wear = smoothstep(.38, .91, max(tint.r, tint.g));
                    tile.relief = half4(alloy.xy, 1, max(.16, alloy.a - wear * .16));
                    tile.dye = half4(alloy.bbb, 1);
                }
                else if (kind == 8u || drum)
                {
                    half4 lime = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv * scale, 15,
                        du * scale, dv * scale);
                    half splash = 1 - smoothstep(.02, .61, panel.y);
                    if (drum)
                    {
                        half edge = 1 - smoothstep(.002, .034, min(panel.y, 1-panel.y));
                        half wear = edge * saturate((.36-lime.b) * 8);
                        tint = lerp(tint, half3(.51,.415,.29), wear * .38);
                        splash = .36 + .45 * wear;
                    }
                    half chip = (1 - smoothstep(.16, .32, lime.b)) * (.27 + .73 * splash);
                    tile.relief = half4(lerp(half2(.5,.5), lime.xy, .54 + .43 * splash), 1, lime.a);
                    tile.dye = half4(lerp(half3(.333,.333,.333), lime.bbb, .40 + .42 * splash), 1 - .23 * chip);
                    tint = lerp(tint, half3(.38, .29, .20), .36 * chip);
                }
                else tile = SampleFinish(uv * scale, du * scale, dv * scale, slice);
                if (kind == 7u) tile.relief.xy = tile.relief.yx;
                if (kind >= 12u)
                {
                    if (scale.x < 0) tile.relief.x = 1 - tile.relief.x;
                    tile.relief.x += (tile.relief.y - .5) * beddingTilt;
                }
                if (kind == 5u)
                {
                    // Model the rounded channel on upper courses in shading.
                    // Two ceramic pans share a panel and one pigment sample.
                    half pan = frac(panel.x * 2) - .5;
                    half slope = pan * (.79 - 2.25 * pan * pan);
                    normal.xz += float2(normal.z, -normal.x) * slope;
                    tile.relief.xy = lerp(half2(.5, .5), tile.relief.xy, .44);
                    tile.dye.rgb = (.22 + tile.dye.g * .33) * (.79 + .83 * pan * pan);
                    tile.dye.a *= .84 + .16 * smoothstep(.02, .23, panel.y);
                }
                // The district already darkens old joints and damp feet toward
                // blue-green. Fit lichen to that wear, sparing painted plaster.
                if (family == 0u && kind != 8u && !drum)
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
            float3 relief = tile.relief.rgb * 2 - 1;
            float3 axis = plane == 0u ? float3(relief.x, 0, relief.y) :
                          (plane == 1u ? float3(0, relief.y, relief.x) : float3(relief.xy, 0));
            float3 slope = drum ? float3(normal.z * relief.x, relief.y, -normal.x * relief.x)
                                : TransformObjectToWorldDir(axis, false);
            slope -= normal * dot(normal, slope);
            normal = normalize(normal * max(0.28, relief.z) + slope * fade);
            tint *= lerp(half3(1, 1, 1), tile.dye.rgb * 3, fade);
            occlusion = lerp(1, tile.dye.a * shelter, fade);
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
            float2 relief;
            half roughness;
            if (body == 1u)
            {
                // The same 12 cm patch follows the head and fingers. The
                // blue channel modulates the resident's own skin pigment.
                const float rate = 1.0 / .12;
                half4 skin = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                    uv * rate, 16, du * rate, dv * rate);
                tint *= 1 + (skin.b * 3 - 1) * half3(.63, .91, 1);
                relief = (skin.xy * 2 - 1) * .87;
                roughness = skin.a;
            }
            else
            {
                // Long fibres run down a lock of hair. A shorter worn grain
                // stays on the boots and woven linen follows the clothes.
                bool hair = body == 3u;
                float2 scale = hair ? float2(2.4, 25) : (family == 3u ? float2(6.9, 6.9) : float2(6, 6));
                if (hair) { uv = uv.yx; du = du.yx; dv = dv.yx; }
                float slice = hair ? 1.0 : (family == 3u ? 2.0 : 4.0);
                Finish tile = SampleFinish(uv * scale, du * scale, dv * scale, slice);
                tint *= lerp(half3(1, 1, 1), tile.dye.rgb * 3, family == 1u ? 0.36 : 1);
                occlusion = lerp(1, tile.dye.a, 0.60);
                relief = tile.relief.xy * 2 - 1;
                if (hair) relief *= half2(0.28, 0.86);
                roughness = family == 3u ? tile.relief.a : (hair ? 0.65 : 0.53);
            }
            float3 a = cross(dy, normal), b = cross(normal, dx);
            float3 u = a * du.x + b * dv.x, v = a * du.y + b * dv.y;
            float gain = rsqrt(max(1e-18, max(dot(u, u), dot(v, v))));
            normal = normalize(normal + (u * relief.x + v * relief.y) * (gain * 0.63));
            return roughness;
        }

        half Wetness(float3 p, float3 normal, bool wheel)
        {
            // Wind drives rain onto the facing side of sails and walls.
            float catchment = normal.y - dot(normal.xz, _Weather.xy) * 0.12;
            half rain = _Weather.z * saturate(0.13 + 0.87 * catchment);
            [branch] if (wheel)
            {
                // Only this rotor dips into the measured millrace. Its axle
                // and the upper spokes stay out of the short band of spray.
                float above = p.y - _MillWater.x;
                float rim = saturate((_MillWater.w - p.y) / max(0.01, _MillWater.z));
                half splash = 1 - smoothstep(0.02, 0.22 + _MillWater.y, above);
                return max(rain, splash * smoothstep(0, 0.05, _MillWater.y) * saturate(2 * rim));
            }
            float height = p.y - _LabHaze.w - .12 * _LabSwell.z;
            return max(rain, 1 - smoothstep(0.02, 0.46, height));
        }

        half3 DampDye(half3 color, float row, half wet)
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

        // Project a ray from the shell to the six tangent pins. At angle
        // theta from a support, 3x - 4x³ = sin(3 theta) for x = sin(theta).
        // This covers all six positions without a new material or scene pass.
        half3 Cage(float3 local, float3 ray, half3 environment, half daylight)
        {
            float radius = _Tideglass.y;
            float2 direction = TransformWorldToObjectDir(ray, false).xz;
            float planar = max(.0001, dot(direction, direction));
            float start = dot(local.xz, direction);
            float chord = (sqrt(start * start + planar * (radius * radius - dot(local.xz, local.xz))) - start) / planar;
            float x = (local.x + direction.x * chord) / radius;
            float phase = abs(x * (3 - 4 * x * x));
            float y = abs((local.y + ray.y * chord) * _Tideglass.x - .5);
            float rail = chord + (_Tideglass.z - radius) * rsqrt(planar);
            float above = abs((local.y + ray.y * rail) * _Tideglass.x - .5);
            half post = 1 - smoothstep(.14, .23, phase);
            half cap = smoothstep(.31, .38, y);
            half belt = 1 - smoothstep(.78, 1.16, above / (_Tideglass.w * _Tideglass.x));
            half clean = 1 - smoothstep(.012, .065, abs(phase - .09));
            half3 bronze = half3(.41, .18, .048) * (.28 + .72 * daylight);
            bronze *= .25 + .52 * phase + 1.44 * clean;
            return lerp(environment, bronze, max(max(post, belt), cap));
        }

        // The fitting stays upright throughout a carry. Approximate a fixed
        // chord through tinted glass. Sand has settled in the lower bowl.
        half3 TideBulb(float3 local, float3 n, float3 eye, half3 dye, half3 key, half3 lamps,
                       float3 dx, float3 dy)
        {
            float h = local.y * _Tideglass.x;
            float view = saturate(dot(n, eye));
            float rim = 1 - view;
            float fresnel = .04 + .96 * rim * rim * rim * rim * rim;
            float3 ray = reflect(-eye, n);
            float3 through = refract(-eye, n, 1.0 / 1.5);
            half3 sky = Vault(ray);
            half3 scene = lerp(half3(.058, .042, .028), half3(.18, .33, .37),
                               smoothstep(-.22, .19, through.y));
            half3 glass = Cage(local, through, scene, DAYLIGHT) *
                          lerp(half3(.71, .87, .84), dye, .18 + .81 * rim);
            // A downward ray reaches the bed before the far wall.
            float bed = min(h, h + through.y * view * .18);
            half sand = 1 - smoothstep(.268, .274, bed);
            half footing = smoothstep(.194, .268, h);
            // Mip-filtered soil flecks at 0.7 mm per texel. A diagonal
            // projection avoids a polar seam on the near wall.
            const float2 slant = float2(.41, -.29);
            float2 uv = local.xy + local.z * slant;
            half4 flecks = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, uv * 5.6, 12,
                (dx.xy + dx.z * slant) * 5.6, (dy.xy + dy.z * slant) * 5.6);
            half3 grains = half3(1, .49, .113) * (.16 + .60 * view + .34 * footing);
            grains *= .68 + .96 * flecks.g;
            glass = lerp(glass, grains, sand);
            half3 outside = lerp(half3(.016, .011, .007), sky, smoothstep(-.15, .055, ray.y));
            half3 reflected = Cage(local, ray, outside, DAYLIGHT);
            half horizon = 1 - smoothstep(.005, .067, abs(ray.y));
            return lerp(glass, reflected, fresnel) + reflected * (.35 + .67 * horizon) + key + lamps * dye;
        }

        // The height channels are multiplied by coverage before filtering.
        // A moving load can shadow the sill without staining the deck above
        // or the floor below. The camera sets the extent, never the shape.
        void ContactShadow(float3 p, float up, inout half sky, inout float direct)
        {
            float3 uv = (p - _ContactMap.xyz) * _ContactMap.w;
            if (up <= .16 || _ContactMap.w == 0 || any(abs(uv.xz - .5) > .5)) return;
            half4 shade = SAMPLE_TEXTURE2D_LOD(_Contacts, sampler_Contacts, uv.xz, 0);
            float delta = abs(shade.r + shade.g * (1.0 / 256) - shade.a * uv.y);
            half cover = saturate(shade.a - 31 * delta) * smoothstep(.16, .69, up);
            sky *= 1 - .91 * cover;
            direct *= 1 - .63 * shade.b * cover;
        }

        half4 DistrictFragment(DistrictVaryings i) : SV_Target
        {
            float3 p = i.world;
            float3 eye = SafeNormalize(_WorldSpaceCameraPos - p);
            float3 n = normalize(i.normal);
            float row = float((i.coating >> 3u) & 15u);
            half3 baseColor = i.albedo.rgb;
            half roughness = 0.73;
            half occlusion = 1;
            #if defined(_FOLIAGE)
                uint family = 4u, body = 0u;
                half blade = FoliageCoverage(i.card);
                // The flower heads share one batch with their green stems.
                // Their vertical extent survives the mip chain, even where
                // a filtered opacity no longer resolves individual petals.
                if (abs(i.card.z - 2) < .5)
                    baseColor = lerp(half3(.116, .164, .043), baseColor, smoothstep(.57, .72, i.card.y));
                half openness = smoothstep(0, abs(i.card.z - 1) < .5 ? 0.49 : 0.68, i.card.y);
                baseColor *= blade * (0.46 + 0.54 * openness);
                occlusion = 0.59 + 0.41 * openness;
                roughness = 0.65;
                // A leaf's normal belongs to its spray. Keep both sides open
                // to skylight and transmit some sun through the back.
                n = normalize(n + float3(0, 0.23, 0));
            #else
                uint family = i.coating & 7u;
                #if defined(_PLAIN)
                    uint body = 0u;
                #else
                    uint body = (i.coating >> 10u) & 7u;
                #endif
                float3 dx = ddx(i.world), dy = ddy(i.world);
                float3 du = ddx(i.local.xyz), dv = ddy(i.local.xyz);
                float footprint = length(abs(dx) + abs(dy));
            #endif
            float direct = 1;
            #if !defined(_FOLIAGE)
                #if !defined(_PLAIN)
                if (body != 0u)
                    roughness = Tailoring(i.local.xy, du.xy, dv.xy, dx, dy, body, family, n, baseColor, occlusion);
                else if (((i.coating >> 13u) & 15u) == 9u)
                {
                    // A cool daylight reflection on glazed windows. The
                    // pane remains opaque and casts no artificial light.
                    float3 ray = reflect(-eye, n);
                    half3 glass = Vault(ray);
                    baseColor *= 0.24;
                    baseColor += glass * (0.038 + 0.17 * saturate(ray.y));
                    roughness = 0.18;
                }
                else
                #endif
                if (row != 0.0 && (family <= 3u || family == 7u))
                    roughness = RigidFinish(i.local.xyz, du, dv, footprint, family, (i.coating >> 8u) & 3u,
                                            i.coating >> 13u, half2(i.local.w, i.albedo.a), n, baseColor, occlusion);
                else if (family == 4u)
                {
                    // Uncut broad leaves and waxy market fruit share this
                    // close-range gloss. Painted stems keep their wood grain.
                    float2 coord = i.local.xz + i.local.y * float2(.6, .8);
                    half fleck = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, coord * 11,
                        7, (du.xz + du.y * float2(.6, .8)) * 11, (dv.xz + dv.y * float2(.6, .8)) * 11).a - 0.5;
                    baseColor *= 1 + fleck * 0.17;
                    roughness = 0.38 + 0.14 * fleck;
                }
                #if !defined(_PLAIN)
                else if (family == 5u) roughness = 0.21;
                #endif
                if (body == 0u && (family == 7u || family <= 2u))
                    ContactShadow(p, i.normal.y, occlusion, direct);
            #endif
            #if defined(_PLAIN)
                half wet = Wetness(p, n, false);
            #else
                half wet = Wetness(p, n, (i.coating & 128u) != 0u);
            #endif
            half metal = family == 2u ? 1 : 0;
            half cloth = family == 3u ? 1 : 0;
            half leaf = family == 4u ? 1 : 0;
            if (row == 0.0)
            {
                row = family == 3u ? 9.0 : 10.0;
                wet *= family == 0u ? 0.14 : 0.68;
            }
            half uptake = family == 5u ? 0 : (0.77 - 0.56 * metal - 0.39 * leaf + 0.16 * cloth);
            baseColor = DampDye(baseColor, row, wet * uptake);
            direct *= KeyShade(p, n);
            float3 toward = _LabSun.xyz;
            float edge = 1 - saturate(dot(n, eye));
            edge *= edge * edge;
            float facing = dot(n, toward);
            half film = wet * (1 - 0.88 * cloth);
            Matter m;
            m.albedo = baseColor * (1 - .72 * metal);
            m.rough = saturate(roughness * (1 - 0.51 * film) + .06);
            m.normal = n;
            m.shelter = occlusion;
            m.shine = lerp(.035 + .02 * film, .16 + .62 * max(baseColor.r, max(baseColor.g, baseColor.b)), metal);
            m.through = .8 * leaf + .10 * cloth;
            half3 sheen = 0;
            half3 above = AmbientLight(float3(0, 1, 0), occlusion);
            if (body == 1u)
            {
                // Red light travels farther through skin at the terminator.
                half3 scatter = half3(.34, .17, .10);
                sheen += baseColor * _LabKey.rgb * direct * (saturate((facing + scatter) / (1 + scatter)) - saturate(facing));
                sheen += baseColor * half3(.30, .15, .09) * above * edge;
                m.shine = .028;
                m.rough = .48;
            }
            if (body == 2u) { m.rough = .08; m.shine = .05; }
            #if !defined(_FOLIAGE) && !defined(_PLAIN)
            if (body == 3u)
            {
                // Single Kajiya-Kay lobe along each fibre, after Scheuermann,
                // Practical Real-Time Hair Rendering and Shading (2004).
                float3 strand = dx * dv.x - dy * du.x;
                float along = dot(strand, SafeNormalize(toward + eye));
                float gleam = saturate(1 - along * along / max(1e-20, dot(strand, strand)));
                gleam *= gleam; gleam *= gleam; gleam *= gleam; gleam *= gleam;
                m.albedo *= 1 - .5 * wet;
                sheen += _LabKey.rgb * (gleam * (.05 + .25 * wet * gleam) * saturate(facing) * direct * occlusion);
                m.shine = .02;
            }
            #endif
            #if defined(_FOLIAGE)
                m.shine = .02; m.rough = .7; m.through = .9;
            #endif
            sheen += above * (.10 * cloth * edge) * baseColor;
            half3 lit = Shine(m, eye, direct) + sheen;
            half3 lamps = LampLight(p, i.clip, n, 1);
            lit += m.albedo * lamps;
            #if !defined(_FOLIAGE) && !defined(_PLAIN)
            if (family == 5u)
            {
                // An open flame burns by day. A lantern waits for dusk. The
                // Tideglass is a separate fitting and keeps its own radiance.
                uint fitting = i.coating >> 13u;
                if (fitting == 10u || fitting == 13u)
                {
                    half flame = fitting == 13u ? 1 : saturate(_LabWet.w * 1.4 + .5 * _LabWet.x + saturate(.16 - _LabDown.w) * 4);
                    lit = lit * .44 + i.albedo.rgb * (.10 + 3.4 * flame);
                }
                else lit = TideBulb(i.local.xyz, n, eye, i.albedo.rgb, 0, lamps, du, dv);
            }
            #endif
            return half4(Develop(Through(lit, p)), 1);
        }
        ENDHLSL

        Pass
        {
            Name "District"
            Tags { "LightMode"="UniversalForwardOnly" }
            AlphaToMask [_Coverage]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DistrictVertex
            #pragma fragment DistrictFragment
            // _PLAIN is for meshes DistrictCorner.Plain accepts throughout.
            // It draws the same picture without carrying the water, glass and
            // skin code, which costs registers even where no pixel runs it.
            #pragma multi_compile_local _ _FOLIAGE _PLAIN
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
                float2 waveDirection;
                float3 p = Displaced(v, MaterialId(v), waveDirection);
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
        Pass
        {
            // SceneDepth draws this ahead of the colour, a little behind it.
            Name "Solid"
            Tags { "LightMode"="LabyrinthSolid" }
            ColorMask 0
            Offset 1, 1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack Off
}
