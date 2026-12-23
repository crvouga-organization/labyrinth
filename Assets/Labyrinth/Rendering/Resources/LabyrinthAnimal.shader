Shader "Labyrinth/Animal"
{
    // Every small animal. The corners rest in metres, the joints come from a
    // sheet with a row for each animal in view, and a copy brings the number
    // of its row and the colour of its own coat.
    Properties
    {
        [HideInInspector] [NoScaleOffset] _Beasts ("Joints, a row an animal", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"

        // Whole texels of 32 bit floats, which core WebGL 2 can read.
        #ifdef LABYRINTH_STUDIO
            // A clip keeps a sheet for each picture, one under the other:
            // rows a sheet, first second, pictures a second, the last of them.
            cbuffer Beasts { float4 beastReel; };
            Texture2D<float4> _Beasts;
            #define BEAST_TEXEL(at, row) _Beasts.Load(int3(at, row, 0))
            #define BEAST_COPY studioPlace.xyz
            #define BEAST_ROW(row) ((row) + (int)(clamp((_LabWind.w - beastReel.y) * beastReel.z + .5, 0, beastReel.w)) * (int)beastReel.x)
        #else
            TEXTURE2D_FLOAT(_Beasts);
            #define BEAST_TEXEL(at, row) LOAD_TEXTURE2D(_Beasts, int2(at, row))
            // Only the place of the copy's matrix is used.
            #define BEAST_COPY float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23)
            #define BEAST_ROW(row) (row)
        #endif

        // AnimalCorner in AnimalsBody.cs.
        struct BeastCorner
        {
            float3 position : POSITION;
            float4 normal : NORMAL;     // the last is the share of the second joint
            float4 colour : COLOR;
            float4 joints : TEXCOORD0;  // two joints, the coat, its grain
            float2 cloth : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        #define FLEECE 0
        #define FUR 1
        #define FEATHER 2
        #define HORN 3
        #define EYE 4
        #define SHELL 5
        #define MEMBRANE 6
        #define SCALE 7

        void Posed(BeastCorner v, int row, out float3 p, out float3 n)
        {
            int one = (int)(v.joints.x * 255 + .5) * 3, two = (int)(v.joints.y * 255 + .5) * 3;
            float4 x = BEAST_TEXEL(one, row), y = BEAST_TEXEL(one + 1, row), z = BEAST_TEXEL(one + 2, row);
            if (v.normal.w > 0)
            {
                x = lerp(x, BEAST_TEXEL(two, row), v.normal.w);
                y = lerp(y, BEAST_TEXEL(two + 1, row), v.normal.w);
                z = lerp(z, BEAST_TEXEL(two + 2, row), v.normal.w);
            }
            float4 q = float4(v.position, 1);
            p = float3(dot(x, q), dot(y, q), dot(z, q));
            // A skin that is pressed flat one way faces that way more, not less.
            float3 facing = v.normal.xyz / max(1e-6, x.xyz * x.xyz + y.xyz * y.xyz + z.xyz * z.xyz);
            n = float3(dot(x.xyz, facing), dot(y.xyz, facing), dot(z.xyz, facing));
            n *= rsqrt(max(1e-12, dot(n, n)));
        }

        struct BeastSeen
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            half4 colour : TEXCOORD2;
            float4 cloth : TEXCOORD3;   // two metres of coat, sort, grain in metres
            float3 rest : TEXCOORD4;    // where it lies on the resting body
        };

        BeastSeen BeastVertex(BeastCorner v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            BeastSeen o;
            float3 copy = BEAST_COPY;
            Posed(v, BEAST_ROW((int)(copy.x + .5)), o.world, o.normal);
            float sort = floor(v.joints.z * 255 + .5);
            // 128 leaves a coat as it is.
            half3 own = half3(fmod(copy.y, 256), fmod(floor(copy.y / 256), 256), floor(copy.y / 65536)) / 128;
            half3 dye = v.colour.rgb;
            if (sort < 2.5) dye = saturate(dye * own);
            o.colour = half4(dye * (dye * (dye * .305306 + .682171) + .012523), v.colour.a);
            o.cloth = float4(v.cloth, sort, v.joints.w * 255 * .008);
            o.rest = v.position + copy.z;
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }

        float Hash13(float3 p)
        {
            p = frac(p * .1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        // Locks: the nearest of a jittered lattice, eight at a time. Gives the
        // way to it, and a number of its own.
        float4 Lock(float3 p)
        {
            float3 c = floor(p - .5);
            float4 best = float4(9, 0, 0, 0);
            float least = 9;
            for (int i = 0; i < 8; i++)
            {
                float3 g = c + float3(i & 1, (i >> 1) & 1, i >> 2);
                float a = Hash13(g), b = frac(a * 57.31), d = frac(a * 913.7);
                float3 to = g + .5 + (float3(a, b, d) - .5) * .8 - p;
                float far = dot(to, to);
                if (far < least) { least = far; best = float4(to, frac(a * 31.7)); }
            }
            return best;
        }

        float Speck(float2 p)
        {
            float2 c = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), f.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), f.x), f.y);
        }

        // Overlapping plumes, laid like shingles: the round end of one row lies
        // on the roots of the next. Gives how far along the topmost it is, how
        // near its edge, a number of its own, and the light under that end.
        float4 Plumes(float2 at, float grain)
        {
            float2 q = at / float2(grain * .62, grain * .5);
            float row = floor(q.y) - 1, shift = .5 * fmod(abs(row), 2), t = q.y - row;
            float2 c = float2(floor(q.x + shift), row);
            float edge = 1 - length(float2((q.x + shift - c.x - .5) * 1.9, t - 1));
            if (edge > 0) return float4(t * .5, edge, Hash12(c), 1);
            float lit = smoothstep(0, .35, -edge);
            row += 1; shift = .5 * fmod(abs(row), 2);
            c = float2(floor(q.x + shift), row);
            return float4((q.y - row) * .5, 1 - 1.9 * abs(q.x + shift - c.x - .5), Hash12(c), lit);
        }

        half4 BeastFragment(BeastSeen i, bool front : SV_IsFrontFace) : SV_Target
        {
            float3 p = i.world, eye = _WorldSpaceCameraPos - p;
            float away = length(eye);
            eye /= max(1e-3, away);
            float3 n = normalize(i.normal);
            if (dot(n, eye) < -.25) n = -n;
            int sort = (int)(i.cloth.z + .5);
            float2 uv = i.cloth.xy;
            float grain = max(.004, i.cloth.w);
            float3 dx = ddx(p), dy = ddy(p);
            float2 du = ddx(uv), dv = ddy(uv);
            float width = max(1e-6, length(abs(du) + abs(dv)));
            Matter m;
            half3 base = i.colour.rgb;
            m.rough = .8; m.shine = .03; m.through = 0;
            half open = i.colour.a, gap = 1, fringe = 0, gloss = 0;
            _Swept = 1;
            half sun = KeyShade(sort == FLEECE ? p + n * .05 : p, n, sort == MEMBRANE ? 1.1 : .12);
            float2 slope = 0;           // rise along the coat's own two ways
            if (sort == FLEECE)
            {
                // Staples as thick as a finger, crimped, and darker between.
                float near = 1 - smoothstep(.006, .024, width);
                // Wool is thick, and the sun leaves it softly.
                sun *= smoothstep(-.12, .22, dot(n, _LabSun.xyz));
                // In the shade the gaps are darker and not of another colour: they take
                // no more of the ground's warm light than the staples, nor less of the
                // blue sky. Else the wool would be spotted.
                half dark = 1 - sun;
                half3 between = lerp(half3(.86, .78, .66), 1, dark);
                _Hidden = .5 * dark;
                // Never two of a size, nor one with an even edge.
                float3 curl = sin(i.rest.zxy * 97 + 1.7 * sin(i.rest.yzx * 53));
                float4 lock = Lock(i.rest * 44 + .55 * sin(i.rest.yzx * 31) + .22 * curl);
                float gone = max(.04, length(lock.xyz));
                float crimp = sin(uv.y * 950 + lock.w * 40) * (1 - smoothstep(.0012, .003, width));
                float rise = saturate(1 - gone * 1.15);
                // Up towards the middle of the lock, along the skin as it now lies.
                float3 up = lock.xyz / gone * step(.001, rise);
                float det = dot(cross(dx, dy), n);
                float3 climb = (cross(dy, n) * dot(up, ddx(i.rest)) + cross(n, dx) * dot(up, ddy(i.rest))) / (abs(det) < 1e-9 ? 1e-9 : det);
                // Up close each staple is a tangle of curls, softer than the staple is.
                float curly = 1 - smoothstep(.0008, .0035, width), tangle = 0;
                [branch] if (curly > 0)
                {
                    float2 q = uv * 420 + 1.6 * curl.xy + 3 * lock.w;
                    tangle = Speck(q + 1.3 * Speck(q * .5 + 11)) * .6 + Speck(q * 2.3 + 5) * .4 - .5;
                    slope = (float2(Speck(q + float2(.7, 0)), Speck(q + float2(0, .7))) - Speck(q)) * (.55 * curly);
                }
                // Under the belly it is matted and lies flatter, or half of every staple would show the sky.
                n = normalize(n - climb * (lerp(1, .35, dark) * lerp(.56, .30, curly) * near * smoothstep(.0, .3, gone) * lerp(.35, 1, saturate(.75 + 1.5 * n.y))));
                gap = lerp(.90, lerp(.52, .70, curly) + lerp(.62, .40, curly) * smoothstep(.0, .62, rise) + .5 * tangle * curly, near);
                base *= lerp(1, 1.05 * gap, dark);
                gap = lerp(gap, .9, dark);
                base *= (1 + .16 * (lock.w - .5) + .07 * crimp * near + .30 * tangle * curly) * lerp(between, 1, smoothstep(.05, lerp(.6, .45, curly), rise));
                m.rough = .95; m.shine = .015; m.through = .10; fringe = 1;
            }
            else if (sort == FUR)
            {
                float close = 1 - smoothstep(.0008, .006, width), far = 1 - smoothstep(5, 24, away);
                float wave = Speck(uv * float2(26, 9)) * 2 - 1;
                float2 s = float2(uv.x + wave * grain * .16, uv.y);
                float strand = Speck(s * float2(900, 26 / (grain * 20 + .4))) * .55 + Speck(s * float2(310, 15) + 7) * .45 - .5;
                // Tufts are as wide as a hand, on a face or a leg as a thumb. They follow the
                // body and not the strands, whose way changes from one triangle to the next
                // where two parts meet.
                float small = 1 - smoothstep(.050, .080, grain);
                float3 r = i.rest * float3(62, 62, 38), lie = sin(r.zxy + 1.8 * sin(r.yzx * .6));
                float3 q = i.rest * float3(230, 230, 170);
                lie = lerp(lie, 1.4 * sin(q.zxy + 1.8 * sin(q.yzx * .6)), small);
                float tuft = .25 * (lie.x + lie.y);
                n = normalize(n + lie * (.09 * far));
                slope.x = strand * lerp(.45, .8, small) * close;
                base *= 1 + strand * (.24 + .4 * close) + tuft * .34 * far;
                gap = saturate(.95 + strand * .3 * close + tuft * .25 * far);
                m.rough = .62; m.shine = .028; fringe = .5; gloss = .5;
            }
            else if (sort == FEATHER)
            {
                float near = 1 - smoothstep(grain * .10, grain * .45, width);
                // They never lie quite straight.
                float2 ruffled = uv + (float2(Speck(uv / grain * 1.3), Speck(uv / grain * 1.3 + 17)) - .5) * grain * .42;
                float4 plume = Plumes(ruffled, grain);
                float barbs = Speck(float2(uv.x * 700 + uv.y * 500, uv.y * 60)) - .5;
                // No two are quite the same colour, nor any two patches of them.
                float patch = Speck(uv / (grain * float2(2.3, 3.4)) + 5) - .5;
                slope = float2(barbs * .2 * (1 - smoothstep(.0005, .0025, width)), -.30 * near);
                // An edge is a little light and shade, more of it on a coloured coat than on a white one.
                float rim = smoothstep(-.1, .55, plume.y) * (.35 + .65 * plume.w);
                float lace = lerp(.30, .10, smoothstep(.05, .45, dot(base, half3(.3, .6, .1))));
                base *= lerp(1, (1 - lace + 1.3 * lace * rim) * (1 + 1.1 * lace * (plume.z - .5)) + .14 * barbs, near) * (1 + .9 * lace * patch);
                gap = lerp(1, 1 - .8 * lace * (1 - rim), near);
                half pale = dot(base, half3(.3, .6, .1));
                m.rough = lerp(.42, .80, smoothstep(.015, .07, pale)); m.shine = .045; m.through = .12; fringe = .25;
                gloss = 1 - smoothstep(.012, .045, pale);
            }
            else if (sort == HORN)
            {
                float ring = sin(uv.y / grain * 9 + Speck(uv * 60) * 2);
                float near = 1 - smoothstep(grain * .05, grain * .3, width);
                slope = float2(0, ring * .35 * near * step(.012, grain));
                base *= 1 + .16 * ring * near * step(.012, grain) + .2 * (Speck(uv * float2(400, 40)) - .5);
                m.rough = .42; m.shine = .045;
            }
            else if (sort == EYE)
            {
                // The pupil of a grazing animal lies level.
                float2 d = i.cloth.w > .004 ? uv * float2(.62, 1.9) : uv;
                float r = length(d);
                base *= .75 + .6 * smoothstep(.75, .4, length(uv));
                base = lerp(half3(.004, .004, .005), base, smoothstep(.36, .44, r));
                base *= smoothstep(.98, .80, length(uv));
                m.rough = .08; m.shine = .05;
            }
            else if (sort == SHELL)
            {
                float a = Speck(uv * 260), b = Speck(uv * 90 + 9);
                slope = (float2(a, Speck(uv * 260 + 31)) - .5) * .5 * (1 - smoothstep(.001, .005, width));
                base *= .72 + .36 * b + .24 * a;
                m.rough = .34; m.shine = .05;
            }
            else if (sort == MEMBRANE)
            {
                base *= .9 + .2 * Speck(uv * 300);
                m.rough = .6; m.through = .55; m.shine = .03;
            }
            else
            {
                float2 q = uv / .0045;
                q.x += .5 * fmod(abs(floor(q.y)), 2);
                float2 f = frac(q) - .5;
                float near = 1 - smoothstep(.0012, .004, width);
                base *= 1 + (.3 * smoothstep(.5, .2, length(f)) - .12) * near;
                slope = f * .4 * near;
                m.rough = .28; m.shine = .14;
            }
            if (dot(slope, slope) > 0)
            {
                float3 a = cross(dy, n), b = cross(n, dx);
                float3 u = a * du.x + b * dv.x, w = a * du.y + b * dv.y;
                n = normalize(n - (u * slope.x + w * slope.y) * rsqrt(max(1e-18, max(dot(u, u), dot(w, w)))));
            }
            // Rain runs off feathers and lies in wool. The sea wets what stands in it.
            half wet = sort == EYE ? 0 : max(_LabWet.x * saturate(.25 + .75 * n.y), 1 - smoothstep(.01, .08, p.y - _LabHaze.w));
            base *= 1 - (sort == FEATHER ? .12 : sort <= FUR ? .38 : .2) * wet;
            m.rough *= 1 - .35 * wet;
            m.albedo = base;
            m.normal = n;
            m.shelter = open * gap;

            half shade = sun * lerp(1, gap, .6);
            half3 lit = Shine(m, eye, shade);
            // Loose hair takes the light round the outline, and lies sleek along it.
            float facing = dot(n, _LabSun.xyz);
            half edge = 1 - saturate(dot(n, eye));
            edge *= edge;
            half3 above = AmbientLight(float3(0, 1, 0), open);
            lit += (above * (.32 * base + .012) + _LabKey.rgb * base * (.85 * shade * saturate(facing * .7 + .4))) * (edge * edge * fringe);
            [branch] if (gloss > 0)
            {
                float3 strand = dx * dv.x - dy * du.x;
                strand *= rsqrt(max(1e-20, dot(strand, strand)));
                float along = dot(normalize(strand + n * .1), normalize(_LabSun.xyz + eye));
                half sheen = pow(saturate(1 - along * along), sort == FUR ? 14 : 26) * saturate(facing + .25) * shade;
                // Dark plumage is glossed with the blue of thin horn over black.
                half3 dye = sort == FUR ? base * .55 : base * 1.3 + half3(.012, .018, .034);
                lit += _LabKey.rgb * dye * (sheen * gloss) + (sort == FEATHER ? above * half3(.010, .016, .032) * (gloss * (.3 + edge)) : 0);
            }
            lit += LampLight(p, i.clip, n, m.albedo) * (.35 + .65 * m.shelter);
            // A wing between the eye and a lamp glows.
            [branch] if (m.through > .3) lit += LampLight(p, i.clip, -n, m.albedo) * m.through;
            return half4(Develop(Through(lit, p)), 1);
        }

        struct BeastFlat { float4 clip : SV_POSITION; };
        half4 BeastFlatFragment(BeastFlat i) : SV_Target { return 0; }
        ENDHLSL

        Pass
        {
            Name "Animal"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma vertex BeastVertex
            #pragma fragment BeastFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            ENDHLSL
        }
        Pass
        {
            Name "Shadows"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma vertex BeastCast
            #pragma fragment BeastFlatFragment
            float3 _LightDirection;
            BeastFlat BeastCast(BeastCorner v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                BeastFlat o;
                float3 p, n;
                Posed(v, BEAST_ROW((int)(BEAST_COPY.x + .5)), p, n);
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
