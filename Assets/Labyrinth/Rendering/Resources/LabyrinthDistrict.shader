Shader "Labyrinth/Tide and Timber"
{
    Properties
    {
        [HideInInspector] _MillWater ("Mill water", Vector) = (0, 0, 0, 0)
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
        #include "LabyrinthBuilt.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MillWater; // water level, immersion, wheel radius and axle height in metres
            float4 _Tideglass; // inverse height, rib pin radius, grip radius, grip thickness
            float4 _ContactMap; // origin in world metres, reciprocal span
        CBUFFER_END

        // The older names for facts of the frame.
        #define _Weather float4(_LabWind.xy, _LabWet.x, _LabWind.w)
        #define DAYLIGHT (1 - _LabWet.w)

        float2 FoldField(float2 p) { return float2(.8 * p.x + .6 * p.y, .8 * p.y - .6 * p.x); }
        half3 Vault(float3 ray) { return Dome(normalize(float3(ray.x, max(.01, ray.y), ray.z)), 2.5); }

        #if defined(_FOLIAGE)
            // The scanned leaves: colour and cover, then the slope of the
            // leaf, the light it lets through and the sky it sees.
            TEXTURE2D_ARRAY(_LabPage);
            SAMPLER(sampler_LabPage);
            TEXTURE2D_ARRAY(_LabVein);
            SAMPLER(sampler_LabVein);
        #endif
        TEXTURE2D(_Contacts);
        SAMPLER(sampler_Contacts);
        struct InputVertex
        {
            float4 position : POSITION;
            float3 normal : NORMAL;
            float4 tint : COLOR;
            // Water: current X, Z, wind fetch and energy at the drop.
            // District: leaf flex or the cut of a piece, the scan and one,
            // wheel, card corner or panel. Finishes.cs chooses the first two.
            // Animals and foes: bind-space metres and negative surface ID.
            float4 surface : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct DistrictVaryings
        {
            float4 clip : SV_POSITION;
            // Metres from the eye, along the axes of the world. Far from the middle of
            // the island a place in the world is good to a thirtieth of a millimetre,
            // and at arm's length the next dot is a third of one away.
            float3 apart : TEXCOORD0;
            #if defined(_FOLIAGE)
                float4 card : TEXCOORD1;
            #else
                float4 local : TEXCOORD1;
            #endif
            half3 normal : TEXCOORD2;
            // Its fourth part runs up a piece from 0 to 1, and two dots next to
            // each other on a post are closer than sixteen bits can tell.
            #if defined(_FOLIAGE)
                half4 albedo : TEXCOORD3;
            #else
                float4 albedo : TEXCOORD3;
            #endif
            nointerpolation uint coating : TEXCOORD4;
            #if !defined(_FOLIAGE)
                // Up the face and metres over the ground. Projected parts
                // keep one frame across a triangle, whatever its corners say.
                nointerpolation float3 rise : TEXCOORD5;
                nointerpolation float3 side : TEXCOORD8;
                float above : TEXCOORD9;
            #endif
        };

        float2 SwellDirection()
        {
            float2 wind = _Weather.xy;
            return dot(wind, wind) < 0.001 ? float2(0.6, 0.8) : normalize(wind);
        }

        // A cord thinner than a dot would break into dashes, and those would
        // crawl. Metres its surface moves out, which is the way its corners
        // face. What it gains in width it loses in strength.
        #define CORD 4u
        float Widened(float3 p) { return max(0, .62 * _LabSlide.w * distance(p, _WorldSpaceCameraPos) - .016); }

        // Slabs of the old ways lie on the ground, and a court that was paved
        // later has its floor a finger above it. LabyrinthGround lowers the soil
        // under that floor. They sink a slab's thickness further and are gone,
        // or their edges would stand out of it. The cut is Finishes.Trodden.
        #define TRODDEN 32u
        bool Worn(InputVertex v, uint family) { return family == 0u && v.surface.z == 0 && (uint)round(255.0 * saturate(v.surface.x)) == TRODDEN; }
        float Buried(float3 p)
        {
            float4 works = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (floor(p.xz / 12 + .5) + 32.5) / 64, 0);
            uint area = works.a < .4 ? 0u : (uint)(works.r * 255 + .5) & 15u;
            float deep = area == WORKS_HALLS || area == WORKS_HEART || area == WORKS_LIBRARY ? .22 : area >= 4u && area <= 10u ? .16 : 0;
            return p.y - GroundAt(p.xz) - _LabHaze.w < .2 ? deep : 0;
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
            if (family == 3 && v.surface.z == 0 && (uint)round(v.surface.w * 255.0) == CORD)
                p += TransformObjectToWorldNormal(v.normal) * Widened(p);
            #if !defined(_FOLIAGE)
                if (Worn(v, family)) p.y -= Buried(p);
            #endif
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

        // The cell a card shows: its lower corner and size on the page. The
        // number is one of LeafCards.cs, eight cells to a page, zero for ivy.
        float4 LeafWindow(uint code, out float page)
        {
            uint at = code == 0u ? 48u : code - 1u, k = at & 7u, sheet = at >> 3u;
            page = float(sheet);
            float4 w = float4(float(k & 1u) * .5, float(k >> 1u) * .5, .5, .5);
            // Fronds and reeds take the whole height, flowers a quarter page.
            if (sheet == 4u || sheet == 5u || sheet == 8u)
            {
                bool thin = sheet == 4u ? k < 2u : sheet == 8u && k > 0u;
                w = float4(float(k) * .25, 0, .5, 1);
                if (thin) w.z = .25;
            }
            if (sheet == 10u) w = float4(float(k & 3u) * .25, float(k >> 2u) * .5, .25, .5);
            return w;
        }

        struct LeafRead
        {
            float2 uv, dx, dy;
            float page;
            half cover;
            half3 colour;
        };

        // How much of a dot the leaves on a card cover, and their own colour.
        LeafRead ReadLeaf(float4 card, uint code)
        {
            LeafRead o;
            float4 w = LeafWindow(code, o.page);
            float2 at = card.xy, dx = ddx(at), dy = ddy(at);
            // A card seen edge on is a bright line. Let it go.
            float broad = 2 * abs(dx.x * dy.y - dx.y * dy.x) / max(1e-12, dot(dx, dx) + dot(dy, dy));
            // Box leaves are small. Four sprigs fill one card of a hedge.
            if (code == 51u || code == 52u)
            {
                float2 quarter = min(floor(at * 2), 1);
                at = at * 2 - quarter;
                w.x = frac(w.x + .5 * (quarter.x + quarter.y)) >= .5 ? .5 : 0;
                dx *= 2; dy *= 2;
            }
            o.uv = w.xy + w.zw * clamp(at, .004, .996);
            o.dx = dx * w.zw; o.dy = dy * w.zw;
            half4 leaf = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabPage, sampler_LabPage, o.uv, o.page, o.dx, o.dy);
            float2 texel = float2(length(o.dx), length(o.dy)) * 1024;
            float level = max(0, log2(max(texel.x, texel.y)));
            // Leaves smaller than a dot are a veil, not a shape.
            half sharp = saturate((leaf.a - .45) / max(fwidth(leaf.a), .10) + .5);
            o.cover = lerp(sharp, saturate(leaf.a * 1.3 - .10), saturate(level * .3 - .6) * .7);
            o.cover *= smoothstep(.05, .30, broad) * saturate(1 - card.w * 1.05);
            o.colour = leaf.rgb;
            return o;
        }
        #endif

        DistrictVaryings DistrictVertex(InputVertex v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            DistrictVaryings o;
            uint family = MaterialId(v);
            float2 waveDirection;
            float3 world = Displaced(v, family, waveDirection);
            o.apart = world - _WorldSpaceCameraPos;
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.albedo = half4(SRGBToLinear(v.tint.rgb), 0);
            #if defined(_FOLIAGE)
                o.card = PlantCard(v.surface.w, world);
                o.coating = (uint)round(255.0 * saturate(v.surface.z));
            #else
                uint body = (uint)round(max(0, -v.surface.z));
                uint detail = (uint)round(v.surface.w * 255.0), corner = detail & 3u, kind = (detail >> 2u) & 15u;
                uint skin = body != 0u ? 0u : (uint)round(255.0 * saturate(v.surface.y)) & 31u;
                uint cut = family < 3u && !Worn(v, family) ? (uint)round(255.0 * saturate(v.surface.x)) : 0u;
                // A separate piece is measured in the plane of its own face.
                // Everything else projects along the dominant axis, so that
                // a bevel does not change as the eye passes.
                float3 size = abs(v.normal), face = v.normal;
                // Shakes and reed run down the slope they lie on.
                bool laid = skin == SKIN_SHAKES + 1u || skin == SKIN_THATCH + 1u;
                // Courses run level and square with the works, whatever has
                // broken away from the face since.
                uint bond = family == 0u && skin != SKIN_MASONRY + 1u && skin != SKIN_PLASTER + 1u && (kind >= 12u || kind < 5u) ? cut >> 6u : 0u;
                if (bond != 0u) face = normalize(float3(face.x, 0, face.z) + float3(0, 0, 1e-4));
                if (family == 5u || kind < 5u && !laid || bond != 0u && max(abs(face.x), abs(face.z)) > .9)
                    face = size.y >= max(size.x, size.z) ? float3(0, face.y < 0 ? -1 : 1, 0) :
                           size.x > size.z ? float3(face.x < 0 ? -1 : 1, 0, 0) : float3(0, 0, face.z < 0 ? -1 : 1);
                // Carving keeps the courses of the wall it was cut from.
                uint carved = bond == 1u ? (cut >> 3u) & 3u : 0u;
                if (carved != 0u) face = carved == 1u ? float3(face.x < 0 ? -1 : 1, 0, 0) : float3(0, 0, face.z < 0 ? -1 : 1);
                float3 up = abs(face.y) > .96 ? float3(0, 0, 1) : normalize(float3(0, 1, 0) - face * face.y);
                float3 across = cross(up, face);
                // The grain of a board follows its long edge.
                uint lean = cut >> 3u;
                float turn = (kind == 6u ? 1.5707963 : 0) + (lean > 15u ? float(lean) - 32.0 : float(lean)) * .098174770;
                if (turn != 0 && family == 1u)
                {
                    float2 way = float2(sin(turn), cos(turn));
                    float3 along = up * way.y + across * way.x;
                    across = across * way.y - up * way.x;
                    up = along;
                }
                // A bed of stone splits level. Its layers show in a wall and
                // never underfoot.
                if (skin == SKIN_STRATA + 1u && abs(face.y) > .8) skin = SKIN_CLIFF + 1u;
                o.rise = up;
                o.side = across;
                uint saw = (cut & 7u) | ((detail >> 6u) << 3u);
                if (kind >= 12u) saw = (saw & 7u) | ((kind & 3u) << 3u);
                saw |= bond << 5u;
                o.coating = family | (v.surface.z > 0 ? 8u : 0u) | (body << 4u) | (kind << 7u) | (skin << 11u) | (saw << 16u) | (carved != 0u ? 1u << 23u : 0u);
                o.local = body != 0u ? float4(v.surface.xy, 0, 0) : float4(v.position.xyz, 0);
                // Reuse the spare fourth components for distances to joints.
                o.local.w = corner == 1u || corner == 2u ? 1 : 0;
                o.albedo.a = corner >= 2u ? 1 : 0;
                o.above = world.y - max(_LabHaze.w - .4, GroundAt(world.xz) + _LabHaze.w);
            #endif
            o.clip = TransformWorldToHClip(world);
            return o;
        }

        struct DepthVaryings
        {
            float4 clip : SV_POSITION;
            #if defined(_FOLIAGE)
                float4 card : TEXCOORD0;
                nointerpolation uint leaf : TEXCOORD1;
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
                o.leaf = (uint)round(255.0 * saturate(v.surface.z));
            #endif
            return o;
        }

        half4 DepthFragment(DepthVaryings i) : SV_Target
        {
            #if defined(_FOLIAGE)
                clip(ReadLeaf(i.card, i.leaf).cover - .4);
            #endif
            return 0;
        }

        // Coats of animals, guardians and foes and what they wear, in the
        // scans at their own size.
        // Bind-space UVs follow the fitted joints. Derive the tangent basis
        // from screen derivatives, avoiding a tangent stream on every mesh.
        half Tailoring(float2 uv, float2 du, float2 dv, float3 dx, float3 dy, uint body,
                       uint family, inout float3 normal, inout half3 tint, out half occlusion)
        {
            occlusion = 1;
            if (body == 2u) return 0.18;
            // Fine fibres run down a lock of hair. A short worn grain stays on
            // hide, a finer and shallower one on bare skin, woven linen
            // follows the clothes, and iron keeps the marks of the hammer.
            bool hair = body == 3u, cloth = family == 3u, bare = body == 1u, metal = family == 2u && !hair && !bare;
            float3 rate = _LabSkinRate[hair ? SKIN_THATCH : cloth ? SKIN_CLOTH : metal ? SKIN_IRON : SKIN_SOIL].xyz;
            float2 scale = hair ? float2(9, 2.4) : cloth || metal ? rate.xx : bare ? float2(11, 11) : float2(6, 6);
            uv *= scale; du *= scale; dv *= scale;
            half3 dye = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv, rate.z, du, dv).rgb;
            half4 grain = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabGrain, sampler_LabGrain, uv, rate.z, du, dv);
            // Only the difference from the mean. The colour is the animal's own.
            half mean = dot(SAMPLE_TEXTURE2D_ARRAY_LOD(_LabSkin, sampler_LabSkin, uv, rate.z, 9).rgb, half3(1, 1, 1));
            tint *= lerp(1, dot(dye, half3(1, 1, 1)) / max(mean, .01), hair ? .7 : cloth ? 1 : bare ? .22 : metal ? .6 : .4);
            occlusion = lerp(1, grain.w, .6);
            float2 relief = (grain.xy * 2 - 1) * rate.y * (hair ? float2(.86, .28) : bare ? float2(.5, .5) : metal ? float2(.4, .4) : float2(1, 1));
            float3 a = cross(dy, normal), b = cross(normal, dx);
            float3 u = a * du.x + b * dv.x, v = a * du.y + b * dv.y;
            float gain = rsqrt(max(1e-18, max(dot(u, u), dot(v, v))));
            normal = normalize(normal + (u * relief.x + v * relief.y) * (gain * .63));
            return cloth ? grain.z : hair ? .65 : metal ? .43 : .53;
        }

        // Only the mill wheel dips into the measured race. Its axle and the
        // upper spokes stay out of the short band of spray.
        half Spray(float3 p)
        {
            float above = p.y - _MillWater.x;
            float rim = saturate((_MillWater.w - p.y) / max(0.01, _MillWater.z));
            half splash = 1 - smoothstep(0.02, 0.22 + _MillWater.y, above);
            return splash * smoothstep(0, 0.05, _MillWater.y) * saturate(2 * rim);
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
            half4 flecks = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv * 1.4, _LabSkinRate[SKIN_SAND].z,
                (dx.xy + dx.z * slant) * 1.4, (dy.xy + dy.z * slant) * 1.4);
            half3 grains = half3(1, .49, .113) * (.16 + .60 * view + .34 * footing);
            grains *= .30 + 2.1 * flecks.g;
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
            float3 p = i.apart + _WorldSpaceCameraPos;
            float3 eye = -i.apart;
            float away = length(eye);
            eye /= max(1e-3, away);
            float3 n = normalize(i.normal);
            uint family = i.coating & 7u;
            half3 baseColor = i.albedo.rgb;
            half3 sheen = 0;
            Matter m;
            m.albedo = baseColor;
            m.rough = .7;
            m.normal = n;
            m.shelter = 1;
            m.shine = .035;
            m.through = 0;
            half soak = _LabWet.y * saturate(.2 + n.y);

            #if defined(_FOLIAGE)
                LeafRead leaf = ReadLeaf(i.card, i.coating);
                clip(leaf.cover - .02);
                half4 vein = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabVein, sampler_LabVein, leaf.uv, leaf.page, leaf.dx, leaf.dy);
                // A maker's colour says how dry, how young and how cursed the
                // growth is. The leaf itself is scanned. Petals keep theirs.
                half weight = max(.01, dot(baseColor, half3(.2126, .7152, .0722)));
                half dye = abs(leaf.page - 10) < .5 ? 0 : .36;
                m.albedo = leaf.colour * lerp(half3(1, 1, 1), baseColor / weight, dye) * lerp(1, .64 + 1.1 * saturate(weight), dye * 2.5) * (1 - .3 * soak);
                half openness = smoothstep(0, .6, i.card.y);
                m.shelter = (.55 + .45 * openness) * vein.a;
                // The leaf tilts out of its card. Open both sides to the sky.
                float3 dx = ddx(i.apart), dy = ddy(i.apart);
                float turn = leaf.dx.x * leaf.dy.y - leaf.dx.y * leaf.dy.x;
                float3 along = (dx * leaf.dy.y - dy * leaf.dx.y) * sign(turn), up = (dy * leaf.dx.x - dx * leaf.dy.x) * sign(turn);
                along *= rsqrt(max(1e-12, dot(along, along))); up *= rsqrt(max(1e-12, dot(up, up)));
                half2 tilt = vein.xy * 2 - 1;
                m.normal = n = normalize(n + float3(0, .23, 0) + (along * tilt.x + up * tilt.y) * lerp(1.0, .4, saturate(away / 40)));
                m.shine = .004 + .02 * soak;
                m.rough = .5 - .15 * soak;
                m.through = vein.b * .7;
                half shade = KeyShade(p, n);
                half3 lit = Shine(m, eye, shade) + LampLight(p, i.clip, n, m.albedo);
                half alpha = leaf.cover;
            #else
                half alpha = 1;
                uint kind = (i.coating >> 7u) & 15u, skin = (i.coating >> 11u) & 31u, saw = (i.coating >> 16u) & 31u;
                uint bond = (i.coating >> 21u) & 3u;
                #if defined(_PLAIN)
                    uint body = 0u;
                #else
                    uint body = (i.coating >> 4u) & 7u;
                #endif
                float3 dx = ddx(i.apart), dy = ddy(i.apart);
                float3 du = ddx(i.local.xyz), dv = ddy(i.local.xyz);
                float2 panel = float2(i.local.w, i.albedo.a);
                float2 px = ddx(panel), py = ddy(panel);
                float direct = 1;
                float4 court = CourtAt(p, n);
                half wheel = 0;
                #if !defined(_PLAIN)
                if (body != 0u)
                {
                    m.rough = Tailoring(i.local.xy, du.xy, dv.xy, dx, dy, body, family, n, baseColor, m.shelter);
                    half cloth = family == 3u ? 1 : 0, metal = family == 2u ? 1 : 0;
                    m.normal = n;
                    m.albedo = baseColor * (1 - .4 * soak) * (1 - .4 * metal);
                    m.shine = lerp(.035, .08 + .5 * max(baseColor.r, max(baseColor.g, baseColor.b)), metal);
                    m.through = .10 * cloth;
                }
                else if (kind == 9u && family == 0u)
                    return half4(Develop(Through(Pane(p, n, eye, panel, saw, 1), p)), 1);
                else
                #endif
                if (kind == 15u && family == 2u)
                {
                    // A hand's breadth of clear rain in a stone bowl. Whoever looks
                    // down into it sees the wet stone, and the sky only at a flat
                    // angle. Its panel runs from the middle to the rim.
                    float2 drift = _LabWind.w * float2(.12, .09);
                    float grain = Patch(p.xz * 6.1), bend = 9 * Patch(p.xz * 1.9 + drift) + 3 * grain;
                    // One long low wave and two faint ones that fit neither it nor
                    // each other. As strong as the first they would break the edge
                    // of a mirrored cloud into a net of dots.
                    half3 wave = cos(float3(dot(p.xz, float2(9, 34)) + bend, dot(p.xz, float2(-21, 47)) + 1.3 * bend, dot(p.xz, float2(38, 70)) - 1.7 * bend) +
                                     _LabWind.w * float3(1.7, -1.3, 2.3)) * half3(1, .40, .25);
                    half2 stir = wave.x * half2(.26, .97) + wave.y * half2(-.41, .91) + wave.z * half2(.48, .88);
                    m.normal = n = normalize(n + float3(stir.x, 0, stir.y) * (.020 * (.15 + 1.1 * Patch(p.xz * 1.3 - drift)) * smoothstep(24, 7, away)));
                    float graze = 1 - saturate(dot(n, eye));
                    half mirror = .02 + .75 * graze * graze * graze * graze * graze;
                    // The bed lies where the look bends down to it, and the wave
                    // moves it a little. Always wet, it is darker and greener than
                    // the stone round about.
                    float3 rate = _LabSkinRate[SKIN_CLIFF].xyz;
                    float2 bed = p.xz - eye.xz * (.075 / max(.25, eye.y)) + stir * .008;
                    half3 stone = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, bed * rate.x, rate.z, dx.xz * rate.x, dy.xz * rate.x).rgb;
                    m.albedo = baseColor * half3(1.2, 1.25, 1.35) * clamp(stone / _LabClad[SKIN_CLIFF].rgb, .4, 1.8);
                    m.albedo *= lerp(.85, 1.12, smoothstep(.45, 1, panel.x)) * (.86 + .28 * grain) * (1 - mirror);
                    // The low sky, where the sun goes down, is behind the walls
                    // of the court. What it mirrors comes from higher up.
                    float3 ray = reflect(-eye, n);
                    sheen += mirror * lerp(_LabDown.rgb * .35, Dome(normalize(float3(ray.x, max(0, ray.y) + .6, ray.z)), 4.5), smoothstep(.02, .36, ray.y));
                    m.shine = 0;
                    m.rough = .9;
                }
                else if (skin != 0u)
                {
                    #if !defined(_PLAIN)
                        if ((i.coating & 8u) != 0u) wheel = Spray(p);
                    #endif
                    Clad c;
                    c.at = i.local.xyz; c.side = i.side; c.rise = i.rise;
                    c.dx = dx; c.dy = dy; c.ax = du; c.ay = dv;
                    c.panel = panel;
                    c.above = i.above;
                    c.away = away;
                    c.skin = skin - 1u; c.kind = kind; c.cut = saw; c.bond = bond; c.carved = (i.coating & (1u << 23u)) != 0u;
                    c.world = p; c.normal = n; c.court = court;
                    c.dye = baseColor;
                    [branch] if (kind == 3u && family == 0u)
                        return half4(Develop(Through(Opening(c, px, py, eye, KeyShade(p, n, 1.1, court), LampLight(p, i.clip, n, 1)), p)), 1);
                    Clothed o = Dress(c, half3(wheel, 0, 0));
                    // A coloured metal keeps its colour, where iron only mirrors the sky.
                    half most = max(o.albedo.r, max(o.albedo.g, o.albedo.b)), hue = saturate(1.6 - 1.6 * min(o.albedo.r, min(o.albedo.g, o.albedo.b)) / max(most, 1e-3) - .3);
                    m.albedo = o.albedo * (1 - .8 * o.metal * (1 - .6 * hue));
                    m.rough = o.rough;
                    m.normal = o.normal;
                    m.shelter = o.shelter;
                    m.shine = lerp(lerp(.035, .025, o.soak), (.10 + 1.6 * most) * (1 - .55 * hue), o.metal);
                    m.through = family == 3u ? .42 : 0;
                    n = o.normal;
                }
                else if (family == 4u && kind >= 12u)
                {
                    // Inside a hedge: last year's leaves in deep shade.
                    float2 uv = float2(dot(i.local.xyz, i.side), dot(i.local.xyz, i.rise));
                    float3 rate = _LabSkinRate[SKIN_TURF].xyz;
                    half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_LabSkin, sampler_LabSkin, uv * rate.x, rate.z,
                        float2(dot(du, i.side), dot(du, i.rise)) * rate.x, float2(dot(dv, i.side), dot(dv, i.rise)) * rate.x);
                    m.albedo = a.rgb * lerp(half3(.55, .55, .55), baseColor * 4, .4);
                    m.rough = .9;
                    m.shelter = .25 + .45 * a.a * a.a;
                    m.through = .2;
                }
                else if (family == 4u)
                {
                    // Uncut broad leaves and waxy market fruit.
                    half fleck = Patch(i.local.xz * 60 + i.local.y * float2(37, 48)) - .5;
                    m.albedo = baseColor * (1 + fleck * .22) * (1 - .25 * soak);
                    m.rough = .42 + .14 * fleck - .2 * soak;
                    m.through = .5;
                }
                if (body == 0u && family <= 2u)
                {
                    ContactShadow(p, i.normal.y, m.shelter, direct);
                    if (i.normal.y > .4) _Beside = Beside(p);
                }
                // Only cloth, leaves and skin still show light from behind them.
                direct *= KeyShade(p, i.normal, family == 3u || family == 4u ? 1.1 : body == 1u ? .35 : 0, court);
                // Light that only just grazes a wall is stopped by its roughness
                // before it reaches the bottom of a joint.
                if (body == 0u && family <= 2u) direct *= smoothstep(0, .16, dot(i.normal, _LabSun.xyz));
                half facing = dot(n, _LabSun.xyz);
                float edge = 1 - saturate(dot(n, eye));
                edge *= edge * edge;
                half3 above = 0;
                [branch] if (family == 3u || family == 5u || body == 1u || kind == 15u && family == 2u) above = AmbientLight(float3(0, 1, 0), m.shelter);
                // A bowl of clear water gathers light from all round, so its bed is
                // lighter and less blue in the shade than dry stone would be.
                if (kind == 15u && family == 2u) sheen += m.albedo * dot(above, half3(.33, .33, .33)) * 2.0;
                #if !defined(_PLAIN)
                if (body == 1u)
                {
                    // Red light travels farther through skin at the terminator.
                    half3 scatter = half3(.34, .17, .10);
                    sheen += baseColor * _LabKey.rgb * direct * (saturate((facing + scatter) / (1 + scatter)) - saturate(facing));
                    sheen += baseColor * half3(.30, .15, .09) * above * edge;
                    m.shine = .028;
                    m.rough = .48;
                }
                if (body == 2u) { m.rough = .08; m.shine = .05; sheen += LampGlint(p, i.clip, n, eye); }
                if (body == 3u)
                {
                    // Single Kajiya-Kay lobe along each fibre, after Scheuermann,
                    // Practical Real-Time Hair Rendering and Shading (2004).
                    float3 strand = dx * dv.x - dy * du.x;
                    float along = dot(strand, SafeNormalize(_LabSun.xyz + eye));
                    float gleam = saturate(1 - along * along / max(1e-20, dot(strand, strand)));
                    gleam *= gleam; gleam *= gleam; gleam *= gleam; gleam *= gleam;
                    sheen += _LabKey.rgb * (gleam * (.05 + .25 * soak * gleam) * saturate(facing) * direct * m.shelter);
                    m.shine = .02;
                }
                #endif
                if (family == 3u) sheen += above * (.10 * edge) * m.albedo;
                half3 lamps = LampLight(p, i.clip, n, 1);
                // Sunlit ground lights the wall that stands on it. An upright
                // face sees as much of the yard as of the sky.
                if (body == 0u) sheen += m.albedo * _LabDown.rgb * (.5 * (1 - abs(n.y)) * m.shelter * (1 - .8 * m.shine));
                // Whoever moves shakes it off.
                if (body != 0u) _Swept = 1;
                half3 lit = Shine(m, eye, direct) + sheen + m.albedo * lamps;
                // A cord as thin as most of them, before the sky it hangs in or
                // the sea that mirrors it. Land behind it could be any colour,
                // and so could a deck: a cabin's roof is 3.2 m above the sea, and
                // a hull may go on for eight metres behind the cord.
                [branch] if (family == 3u && kind == 1u && body == 0u)
                {
                    half open = GroundAt(p.xz) < -.4 ? smoothstep(2.6, 4.2, p.y - _LabHaze.w - 8 * eye.y) : smoothstep(-.02, .04, -eye.y);
                    half3 behind = Dome(float3(-eye.x, abs(eye.y), -eye.z), 2) * lerp(1, .8, saturate(eye.y * 25));
                    lit = lerp(behind, lit, lerp(1, .022 / (.022 + Widened(p)), open));
                }
                #if !defined(_PLAIN)
                if (family == 5u)
                {
                    // An open flame burns by day. A lantern waits for dusk. The
                    // Tideglass is a separate fitting and keeps its own radiance.
                    if (kind == 13u) lit = Flame(panel, p) * (.35 + .65 * _LabWet.w) * max(1, _LabWet.z);
                    else if (kind == 10u)
                    {
                        half burning = saturate(_LabWet.w * 1.4 + .5 * _LabWet.x + saturate(.16 - _LabDown.w) * 4);
                        half core = saturate(dot(n, eye));
                        lit = lit * .30 + Dome(reflect(-eye, n), 2) * (.05 + .5 * edge) +
                              lerp(half3(1, .34, .07), half3(1, .70, .34), core * core) * (burning * (.7 + 5.5 * core * core * core) + .02);
                    }
                    else if (kind == 12u) lit = Embers(above + .25 * lamps, p, i.normal.y, (.35 + .30 * _LabWet.w) / max(.5, _LabDeck.w)); // never brighter than the flame over them
                    else if (kind == 14u) lit = Kindled(baseColor, p, saturate(dot(n, eye))) * (.35 + .65 * _LabWet.w) * max(1, _LabWet.z);
                    else if (kind == 15u) lit = Rill(lit, p, n, eye);
                    else lit = TideBulb(i.local.xyz, n, eye, i.albedo.rgb, 0, lamps, du, dv);
                }
                #endif
            #endif
            return half4(Develop(Through(lit, p)), alpha);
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
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            // The bias shifts each face along its own normal, so two that meet
            // at an angle part, and the sun came through walls in rows of
            // sparks. The far side of the same wall closes them.
            Cull Off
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
                p = ApplyShadowBias(p, n, light);
                float4 projected = TransformWorldToHClip(p);
                #if UNITY_REVERSED_Z
                    projected.z = min(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    projected.z = max(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.clip = projected;
                #if defined(_FOLIAGE)
                    o.card = PlantCard(v.surface.w, p);
                    o.leaf = (uint)round(255.0 * saturate(v.surface.z));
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
