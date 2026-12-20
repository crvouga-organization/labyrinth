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
        [HideInInspector] [NoScaleOffset] _GroundCover ("Ground shelter", 2D) = "black" {}
        [HideInInspector] _GroundMap ("Ground projection", Vector) = (0, 0, 0, 0)
        [HideInInspector] [NoScaleOffset] _Coast ("Coastal terrain and height", 2D) = "black" {}
        [HideInInspector] _CoastMap ("Coastal projection", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tideglass ("Tideglass dimensions", Vector) = (1, 1, 1, 1)
        [HideInInspector] [NoScaleOffset] _Contacts ("Local bearing surfaces", 2D) = "black" {}
        [HideInInspector] _ContactMap ("Contact field origin and scale", Vector) = (0, 0, 0, 0)
        [HideInInspector] _HorizonFade ("Horizon fade", Float) = 0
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
        TEXTURE2D(_GroundCover);
        SAMPLER(sampler_GroundCover);
        TEXTURE2D(_Contacts);
        SAMPLER(sampler_Contacts);
        TEXTURE2D(_Coast);
        SAMPLER(sampler_Coast);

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
            return float3(dir, dot(sin(phase), amplitude));
        }

        float3 Displaced(InputVertex v, uint family, out float2 waveDirection)
        {
            float3 p = TransformObjectToWorld(v.position.xyz);
            waveDirection = 0;
            if (family == 6)
            {
                float3 wave = SurfaceWaves(p.xz);
                float fetch = v.surface.x == 0 ? 1 : v.surface.z;
                p.y += wave.z * fetch * fetch;
                waveDirection = wave.xy;
            }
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
            if (kind == 0u || kind == 3u)
            {
                // Compare the projected area with the sum of edge lengths
                // squared. A small ratio means a streak seen edge on.
                float area = abs(dx.x * dy.y - dx.y * dy.x);
                half roundness = 2 * area / max(1e-12, dot(dx, dx) + dot(dy, dy));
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
                half threshold = lerp(kind == 1u ? 0.37 : 0.34, 0.49, smoothstep(.14, .39, span));
                clip(opacity - lerp(threshold, 1.02, card.w));
            }
            return lerp(0.68, 1.23, saturate((opacity - 0.64) * 2.8));
        }
        #endif

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            uint family = MaterialId(v);
            float2 waveDirection;
            o.world = Displaced(v, family, waveDirection);
            o.normal = TransformObjectToWorldNormal(v.normal);
            // Recover the measured bank from the signed red byte. Both
            // shallow palettes have a one-to-one red/green relationship.
            float3 dye = v.tint.rgb;
            float impact = 0;
            if (family == 6u && v.surface.x > 0)
            {
                float g = v.tint.g * 255;
                float r = v.position.y > _Air.w + .025
                        ? 22 + (g - 63) * (80.0 / 72)
                        : 21 + (g - 85) * (78.0 / 103);
                dye.r = r / 255;
                // WaterContact reserves blue 0..63 only at a current
                // breaking on a protruding rock. Restore the original
                // palette from green, as for the red sounding.
                if (v.tint.b < 64.0 / 255)
                {
                    impact = 1 - round(v.tint.b * 255) / 64;
                    float b = v.position.y > _Air.w + .025
                            ? 69 + (g - 63) * (48.0 / 72)
                            : 102 + (g - 85) * (58.0 / 103);
                    dye.b = b / 255;
                }
            }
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
                if (family == 6u)
                {
                    // The undisturbed water normal always points up.
                    // Reuse XZ and spare alpha for agitation, sounding
                    // and wind fetch. Old charts have four zero bytes.
                    bool mapped = v.surface.x > 0;
                    float2 current = (round(v.surface.xy * 255) - 128) * .025;
                    o.local = float4(waveDirection, mapped ? current : 0);
                    o.normal.x = v.surface.w;
                    o.normal.y = 1 - impact;
                    o.normal.z = mapped ? (round(v.tint.r * 255) - 128) / 64 : 2;
                    o.albedo.a = mapped ? v.surface.z : 1;
                    // The integer coating already carries family 6 in its
                    // low bits. Selecting a new 6u here lets HLSLcc pack it
                    // into a float vector as a subnormal that WebGL can lose.
                }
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

        // Broad patches break up the short repeats. Redder worn lanes expose
        // gravel and a steep face sheds its turf. Keep the actual survey tint,
        // wet bank and shade at the foot of a wall intact through the blends.
        float2 Bedding(float3 p)
        {
            // Keep courses at a shallow dip through bends and changes of
            // slope. The vertical component preserves the exposed strata.
            return float2(0.8 * p.x + 0.6 * p.z, p.y + 0.117 * p.x - 0.156 * p.z);
        }

        // Keep a metre of height in a metre of the rock scan. A fixed
        // horizontal projection becomes edge-on at the sides of a ridge.
        // Use the longer contour direction with a gentle measured dip.
        float2 RockAxis(float3 p, bool across)
        {
            float u = across ? p.z : p.x;
            return float2(u + p.y * .083, p.y + p.x * .095 - p.z * .061);
        }

        Finish GroundFinish(float3 p, float3 gx, float3 gy, float3 n, half bank, inout half3 tint)
        {
            float2 uv = p.xz, dx = gx.xz, dy = gy.xz;
            // Ground vertices and the one-byte shelter map share the
            // mounted survey frame. The soft fringe of an established
            // root darkens the soil and helps the adjacent turf take hold.
            half cover = SAMPLE_TEXTURE2D_LOD(_GroundCover, sampler_GroundCover,
                uv * _GroundMap.xy + _GroundMap.zw, 0).r;
            half4 field = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                uv * 0.114, 7, dx * 0.114, dy * 0.114) - 0.5;
            half variation = field.a + 0.17 * field.b;
            uv += variation * float2(0.14, -0.09) + field.xy * 0.04;
            half green = (tint.g - tint.r) / max(0.02, tint.g + tint.r);
            half turf = smoothstep(-0.193, 0.067, green + variation * 0.39 + 0.071 * cover);
            half cliff = 1 - smoothstep(0.72, 0.934, n.y + variation * 0.093);
            half scatter = variation * 0.73 + field.x * 0.23;
            tint *= (0.91 + scatter) * (1 - 0.54 * cover);
            Finish tile = (Finish)0;
            if (cliff < 1)
            {
                if (turf > 0)
                {
                    tile = SampleFinish(uv * 0.553, dx * 0.553, dy * 0.553, 3u);
                    half luma = dot(tile.dye.rgb, half3(.28, .62, .1));
                    tile.dye.rgb = max(.04, .71 * tile.dye.rgb + (luma * .65 - .12));
                    tile.dye.rgb *= half3(.98 + .42 * scatter, .99, 1.02 - .19 * scatter);
                    tile.relief.xy = .5 + (tile.relief.xy - .5) * 1.28 + field.xy * .132;
                }
                if (turf < 1)
                {
                    Finish path = SampleFinish(uv * 0.584, dx * 0.584, dy * 0.584, 4u);
                    path.dye.rgb = max(.04, .79 * path.dye.rgb + path.dye.g * .38 - .057);
                    if (turf > 0) BlendFinish(tile, path, 1 - turf);
                    else tile = path;
                }
            }
            if (cliff > 0)
            {
                bool across = abs(n.x) > abs(n.z);
                float2 scale = float2(.414, .582);
                float2 veins = RockAxis(p, across) * scale + variation * float2(.024, .013);
                Finish rock = SampleFinish(veins, RockAxis(gx, across) * scale, RockAxis(gy, across) * scale, 0u);
                rock.dye.rgb = max(0.043, rock.dye.rgb * 1.47 - .155);
                if (cliff < 1) BlendFinish(tile, rock, cliff);
                else tile = rock;
            }
            // The soil and the sheet share signed depth. Keep the damp
            // edge broken at the grain of the underlying soil.
            if (bank > .38)
            {
                half grit = dot(tile.dye.rgb, half3(.3,.6,.1)) - .333;
                half dry = (128 - bank * 255) * (1.0 / 64) + .13 * variation + .18 * grit;
                half saturation = 1 - smoothstep(.005, .335, dry);
                half seam = (1 - smoothstep(.015, .078, abs(dry - .106))) * saturate(.35 + 2.4 * grit + variation);
                tint = lerp(tint, half3(.048,.045,.031), .53 * saturation);
                tint *= 1 - .35 * saturation + .43 * seam;
                tile.relief.a = lerp(tile.relief.a, .44, saturation);
                tile.relief.xy = lerp(tile.relief.xy, .5, .21 * saturation);
            }
            tile.dye.a *= 1 - 0.91 * cover;
            return tile;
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
            if (family == 7u)
            {
                tile = GroundFinish(local, dx, dy, normal, panel.x, tint);
            }
            else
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

        Light DistrictSun(float3 position)
        {
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadow = ComputeScreenPos(TransformWorldToHClip(position));
            #else
                float4 shadow = TransformWorldToShadowCoord(position);
            #endif
            Light light = GetMainLight(shadow);
            light.color *= 1 - _HorizonFade;
            float shade = lerp(light.shadowAttenuation, 1, GetMainLightShadowFade(position));
            light.shadowAttenuation = lerp(shade, 1, _HorizonFade);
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

        // A broad reflection of the shore replaces the bright horizon where
        // the reflected ray meets the island. Test a low bank and a hillside,
        // with a wider penumbra for the more distant silhouette.
        half3 ShoreReflection(float3 p, float3 ray, float eyeHeight, half3 sky)
        {
            float rise = max(0.012, lerp(eyeHeight, ray.y, 0.82));
            float2 reach = min(float2(20, 94), float2(1.82, 7.3) / (rise + 0.027));
            float2 uv = p.xz * _CoastMap.xy + _CoastMap.zw;
            float2 path = ray.xz * _CoastMap.xy;
            half4 bank = SAMPLE_TEXTURE2D_LOD(_Coast, sampler_Coast, uv + path * reach.x, 0);
            half4 hill = SAMPLE_TEXTURE2D_LOD(_Coast, sampler_Coast, uv + path * reach.y, 0);
            float2 height = float2(bank.a, hill.a) * 63.75 - (p.y - _Air.w) - reach * rise;
            half2 intercept = smoothstep(float2(-0.23, -0.94), float2(1.16, 3.6), height);
            half3 pigment = lerp(hill.rgb, bank.rgb, intercept.x);
            half3 coast = pigment * pigment * (0.084 + 0.67 * _SkySun.w) * (1 - .39 * _Weather.z);
            coast += sky * lerp(.22, .083, intercept.x);
            return lerp(sky, coast, max(intercept.x, intercept.y));
        }

        half3 Water(float3 p, float4 motion, half fetch, half drop, half impact, float depth, float3 eye, half3 pigment, Light sun, float direct,
                    float3 dx, float3 dy)
        {
            // Offshore triangles span many wave crests. Interpolating their
            // slopes draws spokes across the sea. Keep swell in the geometry
            // and derive the optical slope from both filtered wave trains.
            float2 dir = motion.xy;
            float2x2 wind = float2x2(dir.x, dir.y, -dir.y, dir.x);
            float2 uv = mul(wind, p.xz), du = mul(wind, dx.xz), dv = mul(wind, dy.xz);
            // In a channel the same two samples travel downstream. Use
            // overlapping, finite time spans so a shear cannot stretch
            // their coordinates indefinitely. Reset each at zero weight.
            float2 current = motion.zw;
            bool running = dot(current, current) > .0001;
            float2 large, fine;
            float phaseWeight = 0;
            float rate = 1.0 / 10.8;
            float grain = running ? .935 : .472;
            if (running)
            {
                float2 velocity = mul(wind, current);
                float2 age = frac(_Weather.w * .625 + dot(uv, float2(.045, .038)) + float2(0, .5)) - .5;
                rate = .834;
                large = (uv - velocity * (age.x * 1.6)) * rate;
                fine = FoldField(uv - velocity * (age.y * 1.6)) * grain;
                phaseWeight = abs(age.x) * 2;
            }
            else
            {
                large = uv * rate - float2(.142, .006) * _Weather.w;
                fine = FoldField(uv) * grain - float2(.295, -.026) * _Weather.w;
            }
            half4 chop = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                large, 7, du * rate, dv * rate);
            if (!running) fine += (chop.ba - .5) * float2(.19, .16);
            half4 ripple = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes,
                fine, 7, FoldField(du) * grain, FoldField(dv) * grain);
            float2 slope;
            float2 capillary = mul(ripple.rg - .5, float2x2(.8, .6, -.6, .8));
            if (running)
            {
                slope = lerp(chop.rg - .5, capillary, phaseWeight) * (.17 + .62 * drop + .13 * _Weather.z);
                chop = lerp(chop, ripple, phaseWeight);
                ripple = chop;
            }
            else
            {
                float gust = saturate(length(_Weather.xy) / 8);
                slope = (chop.rg - .5) * (.25 + .35 * gust) * fetch;
                slope += capillary * (.27 * fetch + .17 * _Weather.z);
            }
            slope = mul(slope, wind);
            // Grazing rays cover several crests across a single pixel.
            slope *= saturate(0.65 + 1.51 * eye.y);
            float3 n = normalize(float3(-slope.x, 1, -slope.y));
            float3 ray = reflect(-eye, n);
            float facing = dot(ray, _SkySun.xyz);
            half3 reflected = Vault(max(0.018, ray.y), facing);
            half4 field = SAMPLE_TEXTURE2D_LOD(_Clouds, sampler_Clouds, CloudUV(p, ray), 2.7);
            half cover = CloudCover(field.r) * smoothstep(0.026, 0.19, ray.y);
            half3 cloud = lerp(half3(0.023, 0.037, 0.057), half3(0.92, 0.946, 0.97), _SkySun.w);
            cloud *= 1.41 - 0.76 * field.g - 0.64 * _Weather.z;
            reflected = ShoreReflection(p, ray, eye.y, lerp(reflected, cloud, cover * 0.72));
            // The water mesh encodes shoaling from the surveyed bed in its
            // green channel. Deep water absorbs red, foam forms at the dry edge.
            half inland = smoothstep(.1, .95, p.y - _Air.w);
            half shoal = saturate((sqrt(pigment.g) - lerp(.301, .222, inland)) * lerp(2.45, 3.69, inland));
            half3 volume = pigment * lerp(half3(0.27, 0.67, 0.86), half3(0.86, 0.88, 0.73), shoal);
            // Beyond the mouth the shallow, silty race admits little swell.
            half3 fines = lerp(half3(.62, .86, .83), half3(1.3, .69, .46), shoal * shoal);
            volume *= lerp(half3(1, 1, 1), fines, inland);
            volume *= (0.059 + 0.70 * _SkySun.w) * (0.52 + 0.48 * direct) * (1 - 0.43 * _Weather.z);
            half grazing = 1 - saturate(dot(eye, n));
            half fresnel = 0.022 + 0.557 * grazing * grazing * grazing * grazing * grazing;
            // Crests conceal most of the sky from a downward reflected ray.
            fresnel *= (0.46 + 0.54 * saturate(3.88 * ray.y + 0.68)) * (1 - 0.33 * shoal);
            half3 water = lerp(volume, reflected, fresnel);
            float miss = max(0, 1 - dot(ray, sun.direction));
            float sunDisk = 1 / (1 + 1860 * miss);
            float glitter = 0.155 / (1 + 38 * miss) + 6.8 * sunDisk * sunDisk;
            water += glitter * sun.color * direct * (1 - .74 * _Weather.z);
            float wash = shoal + 0.27 * (chop.b - 0.5) + 0.51 * (chop.a - 0.5) - 0.19 * inland;
            half froth = smoothstep(0.804, 1.03, wash) * smoothstep(0.426, 0.65, ripple.a + 0.47 * (ripple.b - 0.5));
            half white = smoothstep(.596, .764, chop.a + .24 * (chop.b - .5));
            froth = max(froth * fetch, white * drop * (.31 + .25 * shoal));
            if (running)
            {
                // Reuse the downstream ripples to break the bow wave.
                water *= 1 - .47 * impact;
                half strike = saturate(5.2 * chop.a + 3.4 * ripple.b - 4.27);
                froth = max(froth, impact * strike * .61);
            }
            half3 foam = half3(0.78, 0.89, 0.91) * (0.064 + 0.45 * _SkySun.w + 0.43 * direct * sun.color);
            // Line the water's edge with the sediment showing through
            // the first few centimetres. The contact stays attached to
            // the signed depth as moving crests expose or cover it.
            float reach = depth + .075 * (chop.b - .5) + .048 * (ripple.a - .5);
            half margin = inland * .79 * (1 - smoothstep(.012, .12, reach));
            half3 silt = half3(.061, .068, .052) * (.084 + .58 * _SkySun.w + .34 * direct * sun.color);
            silt *= .64 + .65 * ripple.b;
            return lerp(lerp(water, foam, froth), silt, margin);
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
            half3 sky = Vault(ray.y, dot(ray, _SkySun.xyz));
            half3 scene = lerp(half3(.058, .042, .028), half3(.18, .33, .37),
                               smoothstep(-.22, .19, through.y));
            half3 glass = Cage(local, through, scene, _SkySun.w) *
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
            half3 reflected = Cage(local, ray, outside, _SkySun.w);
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
            UNITY_SETUP_INSTANCE_ID(i);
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
                if (i.card.z == 2)
                    baseColor = lerp(half3(.071, .147, .036), baseColor, smoothstep(.54, .71, i.card.y));
                half openness = smoothstep(0, i.card.z == 1 ? 0.33 : 0.68, i.card.y);
                baseColor *= blade * (0.46 + 0.54 * openness);
                occlusion = 0.59 + 0.41 * openness;
                roughness = 0.65;
                // A leaf's normal belongs to its spray. Keep both sides open
                // to skylight and transmit some sun through the back.
                n = normalize(n + float3(0, 0.23, 0));
            #else
                uint family = i.coating & 7u;
                uint body = (i.coating >> 10u) & 7u;
                float3 dx = ddx(i.world), dy = ddy(i.world);
                float3 du = ddx(i.local.xyz), dv = ddy(i.local.xyz);
                float footprint = length(abs(dx) + abs(dy));
            #endif
            Light sun = DistrictSun(p);
            half mass = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, CloudUV(p, sun.direction)).r;
            half cloud = CloudCover(mass);
            // Projected cloud also darkens the ambient term. At zero
            // key strength its projection must be direction independent.
            float direct = sun.shadowAttenuation * (1 - cloud * 0.54 * (1 - _HorizonFade));
            #if !defined(_FOLIAGE)
                if (family == 6u)
                {
                    half3 sea = Water(p, i.local, i.albedo.a, i.normal.x, 1 - i.normal.y, i.normal.z, eye, baseColor, sun, direct, dx, dy);
                    return half4(Haze(sea + 0.13 * LanternLight(p, i.clip, float3(0, 1, 0), eye), p, eye), 1);
                }
                if (body != 0u)
                    roughness = Tailoring(i.local.xy, du.xy, dv.xy, dx, dy, body, family, n, baseColor, occlusion);
                else if (((i.coating >> 13u) & 15u) == 9u)
                {
                    // A cool daylight reflection on glazed windows. The
                    // pane remains opaque and casts no artificial light.
                    float3 ray = reflect(-eye, n);
                    half3 glass = Vault(ray.y, dot(ray, _SkySun.xyz));
                    baseColor *= 0.24;
                    baseColor += glass * (0.038 + 0.17 * saturate(ray.y));
                    roughness = 0.18;
                }
                else if (row != 0.0 && (family <= 3u || family == 7u))
                    roughness = RigidFinish(i.local.xyz, du, dv, footprint, family, (i.coating >> 8u) & 3u,
                                            i.coating >> 13u, half2(i.local.w, i.albedo.a), n, baseColor, occlusion);
                else if (family == 4u)
                {
                    // Uncut broad leaves and waxy market fruit share this
                    // close-range gloss. Painted stems keep their wood grain.
                    float2 coord = Bedding(i.local.xyz);
                    half fleck = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Glazes, sampler_Glazes, coord * 11,
                        7, Bedding(du) * 11, Bedding(dv) * 11).a - 0.5;
                    baseColor *= 1 + fleck * 0.17;
                    roughness = 0.38 + 0.14 * fleck;
                }
                else if (family == 5u) roughness = 0.21;
                if (body == 0u && (family == 7u || family <= 2u))
                    ContactShadow(p, i.normal.y, occlusion, direct);
            #endif
            half wet = Wetness(p, n, (i.coating & 128u) != 0u);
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
            #if !defined(_FOLIAGE)
            if (body == 3u)
            {
                // Single Kajiya-Kay lobe along each fibre, after Scheuermann,
                // Practical Real-Time Hair Rendering and Shading (2004).
                // Constant U in the bind coordinates follows a strand.
                float3 strand = dx * dv.x - dy * du.x;
                float along = dot(strand, SafeNormalize(sun.direction + eye));
                float gleam = saturate(1 - along * along / max(1e-20, dot(strand, strand)));
                gleam *= gleam;
                gleam *= gleam;
                gleam *= gleam;
                gleam *= gleam;
                // The same rain catchment and spray that darken the rest
                // of the outfit flatten the fibres and narrow the highlight.
                baseColor *= 1 - 1.62 * wet;
                roughness *= 1 - 1.53 * wet;
                half highlight = gleam * (0.068 + 0.31 * wet * gleam);
                sheen += high * (0.087 * edge) + sun.color * (highlight * noL * direct * occlusion);
                specular *= 0.43;
            }
            #endif
            roughness *= 1 - 0.51 * film;
            half3 glint = SunGlint(n, sun.direction, eye, noL, noV, roughness, specular);
            #if defined(_FOLIAGE)
                // A spray represents many differently pitched leaves. Only
                // those on the lit, visible side share a highlight. The
                // undersides still transmit the colour of the leaf.
                if (i.card.z < .5 || i.card.z > 2.5)
                {
                    glint *= .28 * noV * occlusion;
                    sheen *= .36 * occlusion;
                }
            #endif
            half3 reflected = lerp(low, high, saturate(reflect(-eye, n).y * 0.72 + 0.46));
            sheen += reflected * specular * (1 - roughness) * (0.34 + 0.66 * occlusion);
            half3 lit = baseColor * (ambient + lamps) + sheen;
            lit += (baseColor * diffuse * (1 - 0.64 * metal) + glint) * sun.color * direct;
            float back = saturate(dot(-eye, sun.direction));
            lit += baseColor * leaf * (0.14 * saturate(-facing) + 0.51 * back * back * back) * sun.color * direct;
            #if !defined(_FOLIAGE)
            if (family == 5u)
            {
                // The same dusk and rain as the mounted point lights. The
                // Tideglass is a separate fitting and keeps its own radiance.
                if ((i.coating >> 13u) == 10u)
                {
                    half flame = 1 - day * (1 - 0.28 * _Weather.z);
                    float3 ray = reflect(-eye, n);
                    half3 sky = Vault(ray.y, dot(ray, _SkySun.xyz));
                    lit *= 0.44;
                    lit += i.albedo.rgb * (0.118 + 2.21 * flame) + sky * (0.09 + 0.41 * edge);
                }
                else lit = TideBulb(i.local.xyz, n, eye, i.albedo.rgb, glint * sun.color * direct, lamps, du, dv);
            }
            #endif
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
    }
    FallBack Off
}
