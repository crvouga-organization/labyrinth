Shader "Labyrinth/People"
{
    // Everybody who walks on two legs. One material for all of them: colour,
    // cloth and skin come with the corners, and the bones come from a sheet
    // with one row for each person in view.
    Properties
    {
        [HideInInspector] _SkySun ("Sun", Vector) = (0, 1, 0, 1)
        [HideInInspector] _Weather ("Wind", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Air ("Air", Vector) = (0.002, 0, 0.45, -6.18)
        [HideInInspector] _CloudDeck ("Cloud deck", Vector) = (0, 0, 0.00051, 164)
        [HideInInspector] [NoScaleOffset] _Clouds ("Cumulus", 2D) = "" {}
        [HideInInspector] [NoScaleOffset] _Bones ("Bones, a row a person", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "LabyrinthLight.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

        // Fetched by whole texel. Thirty-two bit floats need no filtering
        // support, so this is core WebGL 2.
        TEXTURE2D_FLOAT(_Bones);

        // FigureCorner in Dressed.cs.
        struct Corner
        {
            float3 position : POSITION;
            float4 normal : NORMAL;
            float4 colour : COLOR;      // the fourth channel is ambient light
            float2 weave : TEXCOORD0;   // metres of cloth, or the ball of an eye
            float4 bones : TEXCOORD1;
            float4 weights : TEXCOORD2;
            float4 kind : TEXCOORD3;    // row, stuff, blood, free
        };

        #define SKIN 0u
        #define HAIR 1u
        #define CLOTH 2u
        #define LEATHER 3u
        #define METAL 4u
        #define EYE 5u
        #define WOOL 6u
        #define MAIL 7u

        void Posed(Corner v, out float3 p, out float3 n, out float4 state)
        {
            int row = (int)(v.kind.x * 255 + .5);
            float4 x = 0, y = 0, z = 0;
            for (int i = 0; i < 4; i++)
            {
                float w = v.weights[i];
                if (w <= 0) continue;
                int at = (int)(v.bones[i] * 255 + .5) * 3;
                x += w * LOAD_TEXTURE2D(_Bones, int2(at, row));
                y += w * LOAD_TEXTURE2D(_Bones, int2(at + 1, row));
                z += w * LOAD_TEXTURE2D(_Bones, int2(at + 2, row));
            }
            float4 q = float4(v.position, 1);
            p = TransformObjectToWorld(float3(dot(x, q), dot(y, q), dot(z, q)));
            n = float3(dot(x.xyz, v.normal.xyz), dot(y.xyz, v.normal.xyz), dot(z.xyz, v.normal.xyz));
            // After the last bone: height of the water line on the clothes,
            // how wet it left them, and what the horizon hides of the sun.
            state = LOAD_TEXTURE2D(_Bones, int2(180, row));
        }

        struct Seen
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half4 colour : TEXCOORD2;
            float4 weave : TEXCOORD3;       // uv, soaked, horizon
            // A number, not an integer. See the note on coatings in the
            // district shader about small integers lost in translation.
            nointerpolation float kind : TEXCOORD4;
        };

        Seen PeopleVertex(Corner v)
        {
            Seen o;
            float4 state;
            float3 n;
            Posed(v, o.world, n, state);
            o.normal = normalize(n);
            o.colour = half4(SRGBToLinear(v.colour.rgb), v.colour.a);
            float line_ = saturate((state.x - o.world.y) * 9);
            o.weave = float4(v.weave, line_ * state.y, state.z);
            o.kind = floor(v.kind.y * 255 + .5);
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }

        struct Flat { float4 clip : SV_POSITION; };

        Flat PeopleDepth(Corner v)
        {
            Flat o;
            float3 p, n;
            float4 state;
            Posed(v, p, n, state);
            o.clip = TransformWorldToHClip(p);
            return o;
        }

        half4 PeopleSolid(Flat i) : SV_Target { return 0; }

        // Smooth noise over a square of cloth or a head of hair.
        float Mottle(float2 p)
        {
            float2 c = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(CellSeed(c), CellSeed(c + float2(1, 0)), f.x),
                        lerp(CellSeed(c + float2(0, 1)), CellSeed(c + 1), f.x), f.y);
        }

        // Where cloth has been slept in and sat on. Broad creases that wander
        // down a sleeve or across a back, about four centimetres apart.
        float Creased(float2 uv)
        {
            float2 q = uv * float2(17, 7.5);
            q += 1.5 * float2(Mottle(uv * 6.1 + 3), Mottle(uv * 4.7 + 11));
            float a = 1 - abs(2 * Mottle(q) - 1);
            float b = 1 - abs(2 * Mottle(q * float2(1.7, 2.6) + 5) - 1);
            return a * a * .68 + b * b * .32;
        }

        // Threads, stitches, creases and rings. Heights as slopes along the
        // cloth, a tint and a gap. Each fades before it can shimmer.
        void Woven(uint kind, float2 uv, float width, out float2 slope, out half tint, out half gap)
        {
            float2 bend = 0;
            half hollow = 1;
            slope = 0;
            tint = 1;
            gap = 1;
            const float TURN = 6.2831853;
            float soft = kind == CLOTH ? 1 : kind == WOOL ? .55 : kind == LEATHER ? .7 : 0;
            soft *= 1 - smoothstep(.006, .022, width);
            if (soft > .01)
            {
                const float STEP = .005;
                float h = Creased(uv);
                bend = float2(Creased(uv + float2(STEP, 0)) - h, Creased(uv + float2(0, STEP)) - h) * (.0062 / STEP) * soft;
                bend = clamp(bend, -.55, .55);
                hollow = 1 - .30 * soft * (1 - smoothstep(.05, .55, h));
            }
            if (kind == CLOTH)
            {
                float near = 1 - smoothstep(.0009, .0021, width);
                float2 t = uv * TURN / .0042;
                float over = sin(t.x) * sin(t.y);
                slope = float2(cos(t.x) * sin(t.y), sin(t.x) * cos(t.y)) * .16 * near;
                tint = 1 + .10 * over * near;
                float slub = Mottle(uv * float2(38, 420)) + Mottle(uv * float2(420, 38));
                tint *= 1 + .13 * (slub - 1) * (1 - smoothstep(.002, .009, width));
            }
            else if (kind == WOOL)
            {
                // A knitted rib is a column of leaning stitches.
                float near = 1 - smoothstep(.0022, .0052, width);
                float2 s = uv / float2(.0105, .0082);
                float column = frac(s.x) - .5;
                float row = s.y + abs(column) * 1.15;
                float stitch = sin(row * TURN);
                slope = float2(sin(column * TURN * 2) * .5, cos(row * TURN) * .34) * .75 * near;
                tint = 1 + (.17 * stitch - .24 * smoothstep(.34, .5, abs(column))) * near;
                tint *= .93 + .14 * Mottle(uv * 170);
            }
            else if (kind == LEATHER)
            {
                float near = 1 - smoothstep(.0015, .0065, width);
                float a = Mottle(uv * 130), b = Mottle(uv * 41 + 7);
                float crease = smoothstep(.34, .5, a) - smoothstep(.5, .66, a);
                slope = (float2(a, Mottle(uv * 130 + 19)) - .5) * .42 * near;
                tint = lerp(1, .87 + .30 * b - .16 * crease, max(.4, near));
            }
            else if (kind == MAIL)
            {
                float near = 1 - smoothstep(.0025, .0085, width);
                float2 c = uv / float2(.0098, .0074);
                c.x += .5 * fmod(abs(floor(c.y)), 2);
                float2 f = frac(c) - .5;
                float ring = length(f * float2(1, 1.15));
                float wire = 1 - smoothstep(.05, .17, abs(ring - .36));
                slope = f / max(.05, ring) * (.36 - ring) * 3.4 * near * wire;
                gap = lerp(.62, .22 + .78 * wire, near);
                tint = lerp(.80, .55 + .6 * wire, near);
            }
            else if (kind == HAIR)
            {
                float near = 1 - smoothstep(.0012, .010, width);
                float strand = Mottle(float2(uv.x * 1500, uv.y * 14)) * .6 + Mottle(float2(uv.x * 430, uv.y * 9)) * .4;
                tint = 1 + (strand - .5) * (.34 + .50 * near);
                slope = float2(strand - .5, 0) * .85 * near;
            }
            slope += bend;
            tint *= hollow;
        }

        // White, iris and pupil from the direction on the ball. The pupil
        // opens in the dark.
        half3 Eyeball(float2 at, half3 iris, float day, out half gloss)
        {
            float r = length(at);
            half3 white = lerp(half3(.54, .51, .47), half3(.42, .27, .23), smoothstep(.52, .95, abs(at.x)));
            white *= .62 + .38 * smoothstep(.62, .16, at.y);
            float spoke = .5 + .5 * sin(atan2(at.y, at.x) * 23 + 3 * sin(r * 21));
            half3 inner = iris * (.75 + .75 * smoothstep(.40, .16, r) + .35 * spoke);
            inner *= .55 + .45 * smoothstep(.30, -.18, at.y);
            float pupil = lerp(.24, .155, day);
            inner = lerp(half3(.004, .004, .005), inner, smoothstep(pupil - .02, pupil + .025, r));
            inner *= 1 - .72 * smoothstep(.36, .45, r);
            gloss = 1;
            return lerp(inner, white, smoothstep(.425, .475, r));
        }

        Light PeopleSun(float3 position, float horizon)
        {
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadow = ComputeScreenPos(TransformWorldToHClip(position));
            #else
                float4 shadow = TransformWorldToShadowCoord(position);
            #endif
            Light light = GetMainLight(shadow);
            light.color *= 1 - horizon;
            float shade = lerp(light.shadowAttenuation, 1, GetMainLightShadowFade(position));
            light.shadowAttenuation = lerp(shade, 1, horizon);
            return light;
        }

        half3 PeopleLamps(float3 world, float4 screen, half3 normal, float3 eye, half wrap)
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
                    half facing = saturate((dot(normal, lamp.direction) + wrap) / (1 + wrap));
                    spill += min(lamp.color * lamp.distanceAttenuation, 2.6) * facing;
                LIGHT_LOOP_END
            #endif
            return spill;
        }

        half3 Highlight(float3 n, float3 light, float3 eye, float noL, float noV, half rough, half3 f0)
        {
            float3 h = SafeNormalize(eye + light);
            float nh = saturate(dot(n, h));
            float a = max(.045, rough * rough);
            float a2 = a * a;
            float denom = nh * nh * (a2 - 1) + 1;
            float shading = .5 / max(.055, lerp(2 * noL * noV, noL + noV, a));
            float edge = 1 - saturate(dot(eye, h));
            float fresnel = edge * edge * edge * edge * edge;
            return min(2.6, lerp(f0, half3(1, 1, 1), fresnel) * (a2 / (denom * denom) * shading * noL));
        }

        half4 PeopleFragment(Seen i, bool front : SV_IsFrontFace) : SV_Target
        {
            float3 p = i.world;
            float3 eye = SafeNormalize(_WorldSpaceCameraPos - p);
            float3 n = normalize(i.normal);
            // The inside of a hem, a hood or a hat.
            if (!front) n = -n;
            uint kind = (uint)(i.kind + .5);
            half3 base = i.colour.rgb;
            half open = saturate(i.colour.a) * (front ? 1 : .55);
            float2 uv = i.weave.xy;
            float3 dx = ddx(p), dy = ddy(p);
            float2 du = ddx(uv), dv = ddy(uv);
            float width = max(length(abs(du) + abs(dv)), 1e-6);
            float day = _SkySun.w;

            half rough = .82, wrap = .12, gloss = 0;
            half3 f0 = .028;
            float2 slope = 0;
            half gap = 1;
            if (kind == SKIN)
            {
                rough = .47;
                f0 = .030;
            }
            else if (kind == EYE)
            {
                base = Eyeball(uv, base, day, gloss);
                rough = .12;
                f0 = .04;
            }
            else
            {
                half tint;
                Woven(kind, uv, width, slope, tint, gap);
                base *= tint;
                if (kind == HAIR) { rough = .56; f0 = .035; }
                else if (kind == LEATHER) { rough = .52; f0 = .036; }
                else if (kind == METAL || kind == MAIL) { f0 = base; base *= .22; rough = kind == MAIL ? .36 : .30; }
                else wrap = kind == WOOL ? .24 : .17;
                float3 a = cross(dy, n), b = cross(n, dx);
                float3 u = a * du.x + b * dv.x, w = a * du.y + b * dv.y;
                float gain = rsqrt(max(1e-18, max(dot(u, u), dot(w, w))));
                n = normalize(n - (u * slope.x + w * slope.y) * gain);
            }

            // Rain wets what faces it. A ford leaves a line that dries.
            half rain = _Weather.z * saturate(.13 + .87 * (n.y - dot(n.xz, _Weather.xy) * .12));
            half wet = max(max(rain, i.weave.z), 1 - smoothstep(.02, .30, p.y - _Air.w));
            if (kind == EYE) wet = 0;
            half drinks = kind == CLOTH || kind == WOOL ? .52 : kind == HAIR ? .46 : kind == LEATHER ? .30 : kind == SKIN ? .10 : 0;
            base *= 1 - drinks * wet;
            rough *= 1 - (kind == CLOTH || kind == WOOL ? .28 : .50) * wet;

            Light sun = PeopleSun(p, i.weave.w);
            half mass = SAMPLE_TEXTURE2D(_Clouds, sampler_Clouds, CloudUV(p, sun.direction)).r;
            float direct = sun.shadowAttenuation * (1 - CloudCover(mass) * .54 * (1 - i.weave.w));
            half3 low = lerp(half3(.022, .036, .059), half3(.153, .123, .097), day);
            half3 high = lerp(half3(.072, .107, .186), half3(.296, .407, .534), day);
            high *= 1 - .15 * _Weather.z;
            half exposure = saturate(n.y * .5 + .5);
            half3 ambient = lerp(low, high, exposure) * (.75 + .25 * direct) * open * gap;
            half3 lamps = PeopleLamps(p, i.clip, n, eye, kind == SKIN ? .28 : .14) * (.35 + .65 * open);
            float facing = dot(n, sun.direction);
            float noL = saturate(facing), noV = saturate(dot(n, eye));
            float edge = 1 - noV;
            float rim = edge * edge * edge;
            half3 diffuse = saturate((facing + wrap) / (1 + wrap));
            half3 sheen = 0;
            half shade = lerp(1, open, .55);
            if (kind == SKIN)
            {
                // Red light travels farther through skin at the terminator,
                // and thin edges such as ears let the sun through.
                half3 scatter = half3(.42, .20, .12);
                diffuse = saturate((facing + scatter) / (1 + scatter));
                diffuse *= lerp(half3(1, 1, 1), half3(1.0, .90, .86), rim);
                float through = saturate(dot(-eye, sun.direction));
                sheen = base * half3(.55, .16, .08) * (through * through * rim * direct) * sun.color;
                sheen += high * .055 * rim;
            }
            else if (kind == CLOTH || kind == WOOL)
                // Loose fibres catch the light round the outline.
                sheen = (high * (.30 * base + .035) + sun.color * base * (.20 * direct * saturate(facing + .4))) *
                        (rim * (kind == WOOL ? 1.6 : 1));
            half3 glint = Highlight(n, sun.direction, eye, noL, noV, rough, f0) * gap;
            if (kind == HAIR)
            {
                // Two lobes along the strand, Kajiya and Kay as Scheuermann
                // used them. The nearer is the colour of the light, the
                // farther the colour of the hair.
                float3 strand = dx * dv.x - dy * du.x;
                strand = strand * rsqrt(max(1e-20, dot(strand, strand)));
                float3 h = SafeNormalize(sun.direction + eye);
                float first = dot(normalize(strand + n * .12), h), second = dot(normalize(strand - n * .16), h);
                first = saturate(1 - first * first); second = saturate(1 - second * second);
                first = pow(first, 46 + 40 * wet); second = pow(second, 13);
                glint = (.055 + .10 * wet) * first + base * (.42 * second);
                glint *= saturate(facing * .7 + .3) * open;
                sheen = high * .05 * rim;
            }
            float3 mirrored = reflect(-eye, n);
            half3 reflected = lerp(low, high, saturate(mirrored.y * .72 + .46));
            sheen += reflected * (f0 + (1 - f0) * rim * .22) * (1 - rough) * (.34 + .66 * open) * gap;
            if (kind == EYE)
            {
                // The sky in a wet eye is most of what makes it alive.
                sheen += high * smoothstep(.10, .62, mirrored.y) * (.10 + .30 * rim);
                sheen += lamps * smoothstep(.80, .98, dot(mirrored, normalize(float3(0, .5, 0) + eye))) * .25;
            }
            half3 lit = base * (ambient + lamps) + sheen;
            lit += (base * diffuse * shade + glint) * sun.color * direct;
            return half4(Haze(lit, p, eye), 1);
        }
        ENDHLSL

        Pass
        {
            Name "People"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PeopleVertex
            #pragma fragment PeopleFragment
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
            #pragma vertex PeopleCast
            #pragma fragment PeopleSolid
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;

            Flat PeopleCast(Corner v)
            {
                Flat o;
                float3 p, n;
                float4 state;
                Posed(v, p, n, state);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 light = normalize(_LightPosition - p);
                #else
                    float3 light = _LightDirection;
                #endif
                float4 projected = TransformWorldToHClip(ApplyShadowBias(p, normalize(n), light));
                #if UNITY_REVERSED_Z
                    projected.z = min(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    projected.z = max(projected.z, projected.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                o.clip = projected;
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
            #pragma vertex PeopleDepth
            #pragma fragment PeopleSolid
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
            #pragma vertex PeopleDepth
            #pragma fragment PeopleSolid
            ENDHLSL
        }
    }
    FallBack Off
}
