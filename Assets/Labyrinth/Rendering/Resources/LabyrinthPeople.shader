Shader "Labyrinth/People"
{
    // Everybody who walks on two legs. One material for all of them: colour,
    // cloth and skin come with the corners, and the bones come from a sheet
    // with one row for each person in view.
    Properties
    {
        [HideInInspector] [NoScaleOffset] _Bones ("Bones, a row a person", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"

        // Fetched by whole texel. Thirty-two bit floats need no filtering
        // support, so this is core WebGL 2.
        #ifdef LABYRINTH_STUDIO
        PEOPLE_SHEET
        #else
        #define PEOPLE_ROW(row) (row)
        TEXTURE2D_FLOAT(_Bones);
        #endif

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
        #define FELT 8u
        #define STRAW 9u

        void Posed(Corner v, out float3 p, out float3 n, out float4 state)
        {
            int row = PEOPLE_ROW((int)(v.kind.x * 255 + .5));
            float4 x = 0, y = 0, z = 0;
            for (int i = 0; i < 4; i++)
            {
                // Not weights[i]: for that Unity fills a table for every corner drawn.
                float4 one = float4(i == 0, i == 1, i == 2, i == 3);
                float w = dot(v.weights, one);
                if (w <= 0) continue;
                int at = (int)(dot(v.bones, one) * 255 + .5) * 3;
                x += w * LOAD_TEXTURE2D(_Bones, int2(at, row));
                y += w * LOAD_TEXTURE2D(_Bones, int2(at + 1, row));
                z += w * LOAD_TEXTURE2D(_Bones, int2(at + 2, row));
            }
            float4 q = float4(v.position, 1);
            p = TransformObjectToWorld(float3(dot(x, q), dot(y, q), dot(z, q)));
            n = float3(dot(x.xyz, v.normal.xyz), dot(y.xyz, v.normal.xyz), dot(z.xyz, v.normal.xyz));
            // After the last bone: height of the water line on the clothes
            // and how wet it left them.
            state = LOAD_TEXTURE2D(_Bones, int2(192, row));
        }

        struct Seen
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half4 colour : TEXCOORD2;
            float4 weave : TEXCOORD3;       // uv, soaked, shares of stature in a metre
            // A number, not an integer. See the note on coatings in the
            // district shader about small integers lost in translation.
            nointerpolation float kind : TEXCOORD4;
            half4 scalp : TEXCOORD5;        // the owner's skin, and how near a hair is to where it ends
        };

        Seen PeopleVertex(Corner v)
        {
            Seen o;
            float4 state;
            float3 n;
            Posed(v, o.world, n, state);
            o.normal = normalize(n);
            o.colour = half4(v.colour.rgb * (v.colour.rgb * (v.colour.rgb * .305306 + .682171) + .012523), v.colour.a);
            float line_ = saturate((state.x - o.world.y) * 9);
            o.weave = float4(v.weave, line_ * state.y, 1 / max(.5, state.w));
            o.kind = floor(v.kind.y * 255 + .5);
            // Skin has no cloth to measure. Where it is on the body will do.
            if (o.kind < .5) o.weave.xy = v.position.xy + v.position.z * float2(.71, .43);
            half3 hide = half3(fmod(state.z, 256), fmod(floor(state.z / 256), 256), floor(state.z / 65536)) / 255;
            o.scalp = half4(hide * (hide * (hide * .305306 + .682171) + .012523), v.kind.z);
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
            return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), f.x),
                        lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), f.x), f.y);
        }

        // How loose cloth hangs: soft folds a hand apart that run down it and
        // drift sideways, with smaller ones across them.
        // A belt draws it into pleats, and it breaks across a limb where the
        // limb bends. `tall` says how far up a body a place is, in the same
        // shares tools/people cuts by: 0 to .5 down a limb, .54 to .85 up the
        // trunk, and 1 more for what hangs from a waist or a neck.
        float Creased(float2 uv, float tall)
        {
            float2 q = uv * float2(19, 4.2);
            q.x += 2.2 * Mottle(uv * float2(3.1, 5.3) + 3);
            float a = Mottle(q), b = Mottle(uv * float2(27, 21) + 5);
            float h = a * a * (3 - 2 * a) * .8 + b * .2, at = uv.y * tall;
            float waist = (at > 1 ? at - 1 : at) - .612, bend = at - .24;
            float pleat = exp(-waist * waist * (waist > 0 ? 420 : 900)) * step(.5, at) * step(at, 1.7);
            float crook = exp(-bend * bend * 700) * step(at, .5);
            if (pleat > .02) h = lerp(h, .5 + .42 * sin(uv.x * 190 + 4 * Mottle(uv * float2(11, 3))) * (.55 + .45 * b), pleat * .85);
            if (crook > .02) h = lerp(h, .5 + .42 * sin(uv.y * 150 + 5 * Mottle(uv * float2(17, 5) + 9)) * (.4 + .6 * b), crook * .7);
            return h;
        }

        // Four rings hang in every ring. Rows lean to one side and to the
        // other by turns. Slopes, and how much of it is wire.
        float3 Rings(float2 uv, float size)
        {
            float2 c = uv / (size * float2(.0098, .0074));
            float row = fmod(abs(floor(c.y)), 2);
            c.x += .5 * row;
            float2 f = frac(c) - .5;
            float ring = length(f * float2(1, 1.15));
            float wire = 1 - smoothstep(.05, .17, abs(ring - .36));
            return float3(f / max(.05, ring) * ((.36 - ring) * 3.4 * wire) + float2((row - .5) * .85, 0), wire);
        }

        // Threads, stitches, creases and rings. Heights as slopes along the
        // cloth, a tint and a gap. Each fades before it can shimmer.
        void Woven(uint kind, float2 uv, float tall, float width, out float2 slope, out half tint, out half gap)
        {
            float2 bend = 0;
            half hollow = 1;
            slope = 0;
            tint = 1;
            gap = 1;
            const float TURN = 6.2831853;
            float soft = kind == CLOTH ? 1 : kind == WOOL ? .55 : kind == LEATHER || kind == MAIL ? .7 : 0;
            soft *= 1 - smoothstep(.006, .022, width);
            if (soft > .01)
            {
                const float STEP = .005;
                float h = Creased(uv, tall);
                bend = float2(Creased(uv + float2(STEP, 0), tall) - h, Creased(uv + float2(0, STEP), tall) - h) * (.0105 / STEP) * soft;
                bend = clamp(bend, -.55, .55);
                hollow = 1 - .22 * soft * (1 - smoothstep(.05, .55, h));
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
                slope = (float2(a, Mottle(uv * 130 + 19)) - .5) * .28 * near;
                tint = lerp(1, .87 + .30 * b - .16 * crease, max(.4, near));
            }
            else if (kind == MAIL)
            {
                // The eye still counts rows where it has lost the rings, so a
                // row is never drawn finer than a few pixels: it doubles, and
                // doubles again, until the shirt is only grey and rough.
                float want = clamp(log2(max(1, width * 1.9 / .0074)), 0, 3), whole = floor(want), over = smoothstep(.3, .7, want - whole);
                float3 a = Rings(uv, exp2(whole)), b = Rings(uv, exp2(whole + 1));
                float3 r = lerp(a, b, over) * (1 - .85 * smoothstep(2.2, 3, want));
                float sag = Mottle(uv * float2(9, 27) + 5);
                slope = r.xy + float2(0, sag - .5) * .5;
                gap = lerp(.80, .34 + .66 * r.z, 1 - .6 * smoothstep(1.5, 3, want));
                tint = (.62 + .55 * r.z) * (.88 + .24 * sag);
            }
            else if (kind == HAIR)
            {
                // Locks a finger wide, strands within them and then single
                // hairs. It is dark between two locks.
                float3 near = 1 - smoothstep(float3(.0050, .0022, .0006), float3(.0170, .0065, .0020), width);
                float lock_ = Mottle(float2(uv.x * 130 + 2.2 * Mottle(uv * 23), uv.y * 9));
                float strand = Mottle(float2(uv.x * 310 + 5, uv.y * 13)), single = Mottle(float2(uv.x * 760, uv.y * 19));
                float3 apart = (float3(lock_, strand, single) - .5) * near;
                tint = 1 + dot(apart, float3(.92, 1.0, .80));
                gap = 1 - .40 * near.x * smoothstep(.42, .10, lock_);
                slope = float2(dot(apart, float3(.7, .8, .5)), 0);
            }
            else if (kind == FELT)
                // Matted wool has no thread: a nap that is never quite even.
                tint = 1 + .15 * (Mottle(uv * 230) - .5) * (1 - smoothstep(.0015, .0070, width)) + .14 * (Mottle(uv * 38 + 11) - .5);
            else if (kind == STRAW)
            {
                // One long plait, sewn to itself round and round. The straws of a round lean
                // against those of the next, and no two rounds were cut from the same field.
                float2 near = 1 - smoothstep(float2(.0016, .0040), float2(.0040, .0120), width);
                float at = uv.y / .0095, turn = floor(at), over = at - turn - .5;
                float lean = frac(turn * .5) > .25 ? 1 : -1;
                float straw = sin(TURN * (uv.x / .0078 + lean * over * 1.1));
                slope = float2(.22 * cos(TURN * (uv.x / .0078 + lean * over * 1.1)) * near.x, over * .9 * near.y);
                tint = (1 + .13 * straw * near.x - .34 * smoothstep(.30, .5, abs(over)) * near.y) * (.90 + .20 * Mottle(float2(uv.x * 31, turn * 3.7 + .5)));
            }
            slope += bend;
            tint *= hollow;
        }

        // White, iris and pupil from the direction on the ball. The pupil
        // opens in the dark.
        half3 Eyeball(float2 at, half3 iris, float day, out half gloss)
        {
            float r = length(at);
            half3 white = lerp(half3(.34, .315, .285), half3(.24, .15, .125), smoothstep(.52, .95, abs(at.x)));
            float spoke = .5 + .5 * sin(atan2(at.y, at.x) * 23 + 3 * sin(r * 21));
            half3 inner = iris * (.62 + .50 * smoothstep(.40, .16, r) + .28 * spoke);
            inner *= .55 + .45 * smoothstep(.30, -.18, at.y);
            float pupil = lerp(.24, .155, day);
            inner = lerp(half3(.004, .004, .005), inner, smoothstep(pupil - .02, pupil + .025, r));
            inner *= 1 - .72 * smoothstep(.36, .45, r);
            gloss = 1;
            return lerp(inner, white, smoothstep(.425, .475, r));
        }

        // As much light, in another colour.
        half3 Toned(half3 light, half3 tone, half much)
        {
            return lerp(light, dot(light, half3(.2126, .7152, .0722)) * tone, much);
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
            half day = 1 - _LabWet.w;
            Matter m;
            m.rough = .82;
            m.shine = .030;
            m.through = 0;
            half gloss = 0, bare = 0, streak = 0;
            float2 slope = 0;
            half gap = 1;
            if (kind == SKIN)
            {
                // Never one colour. Blotches as wide as a finger, and pores.
                float2 fade = 1 - smoothstep(float2(.0025, .0004), float2(.0080, .0012), width);
                float blotch = Mottle(uv * 115) * .6 + Mottle(uv * 260 + 7) * .4, pore = Mottle(uv * 950), wide = Mottle(uv * 34 + 3);
                base *= 1 + half3(.10, .20, .22) * ((blotch - .5) * fade.x) + half3(.03, .10, .12) * (wide - .5);
                streak = .55 + .9 * blotch;
                base *= 1 - .22 * fade.y * smoothstep(.34, .10, pore);
                m.rough = .58 + .16 * (blotch - .5) * fade.x + .10 * (pore - .5) * fade.y;
                m.shine = .028 * smoothstep(.24, .50, i.colour.a);   // nothing glances off the inside of a mouth
            }
            else if (kind == EYE)
            {
                base = Eyeball(uv, base, day, gloss);
                m.rough = .16;
                m.shine = .030;
                // The ball lies back between two lids, and the upper one hangs over it.
                open *= .22 + .46 * smoothstep(.80, -.30, uv.y);
            }
            else
            {
                half tint;
                Woven(kind, uv, i.weave.w, width, slope, tint, gap);
                base *= tint;
                if (kind == STRAW) base *= half3(.90, .77, .50);
                if (kind == HAIR)
                {
                    // At its edge hair grows thinner and lets the skin through,
                    // strand by strand. It is darkest where it leaves the skin.
                    float2 fine = 1 - smoothstep(float2(.0010, .0030), float2(.0034, .0100), width);
                    float ragged = dot(float2(Mottle(float2(uv.x * 560, uv.y * 26)), Mottle(float2(uv.x * 150, uv.y * 12))) - .5, float2(.34, .22) * fine);
                    half ends = i.scalp.w;
                    bare = smoothstep(.34, 1, ends + ragged);
                    // The skin between the last hairs lies in their shade, and has the blood of a face.
                    base = lerp(base * (1 - .20 * smoothstep(.05, .45, ends)), i.scalp.rgb * half3(1, .93, .90) * lerp(.62, .97, bare), bare);
                    streak = (tint - 1) * (1 - bare);
                    slope *= 1 - bare;
                    gap = lerp(gap, 1, bare);
                    m.rough = lerp(.70, .62, bare);
                    m.shine = lerp(.012, .016, bare);   // or a cheek seen from the side is streaked with sky
                }
                else if (kind == LEATHER) { m.rough = .63; m.shine = .032; }
                else if (kind == METAL || kind == MAIL)
                {
                    m.shine = (.16 + .62 * max(base.r, max(base.g, base.b))) * (kind == MAIL ? .42 : 1);
                    base *= kind == MAIL ? .50 : .28;
                    m.rough = kind == MAIL ? .60 : .34;
                }
                float3 a = cross(dy, n), b = cross(n, dx);
                float3 u = a * du.x + b * dv.x, w = a * du.y + b * dv.y;
                float gain = rsqrt(max(1e-18, max(dot(u, u), dot(w, w))));
                n = normalize(n - (u * slope.x + w * slope.y) * gain);
            }

            // Rain wets what faces it. A ford leaves a line that dries.
            half rain = _LabWet.x * saturate(.13 + .87 * (n.y - dot(n.xz, _LabWind.xy) * .09));
            half wet = max(max(rain, i.weave.z), 1 - smoothstep(.02, .30, p.y - _LabHaze.w));
            if (kind == EYE) wet = 0;
            half cloth = kind == CLOTH || kind == WOOL || kind == FELT || kind == STRAW ? 1 : 0;
            half drinks = cloth > 0 ? .52 : kind == HAIR ? .46 : kind == LEATHER ? .30 : kind == SKIN ? .10 : 0;
            base *= 1 - drinks * wet;
            m.rough *= 1 - lerp(.50, .28, cloth) * wet;
            m.shine += .012 * wet;
            m.albedo = base;
            m.normal = n;
            m.shelter = open * gap;

            half shade = KeyShade(p, n, kind == SKIN ? .14 : 0) * lerp(1, open, .45) * lerp(1, gap, .5);
            // Somebody out of the sun stands on ground that is out of it too. The warm light off
            // sunlit ground would stain every fold and lid that faces down. As much light, but grey.
            _Below = lerp(half3(.66, .82, 1.13), 1, .6 * shade);
            float3 toward = _LabSun.xyz;
            float facing = dot(n, toward);
            float edge = 1 - saturate(dot(n, eye));
            half rim = edge * edge * edge;
            half3 above = AmbientLight(float3(0, 1, 0), open);
            _Swept = 1; // whoever is warm and moving keeps no snow
            half3 lit = Shine(m, eye, shade), sheen = 0;
            half film = 0, own = kind == SKIN ? 1 : bare, away = 0;
            [branch] if (own > 0)
            {
                // The shade is blue, but skin in it is not. Light goes in, wanders and comes out
                // with the red of blood, whatever its colour was, and ground, walls and clothes
                // near by are warm. All skin alike, so that every complexion stays what it is.
                away = (1 - shade * saturate(facing * 1.6)) * day * (1 - _LabGlow.w);
                half3 fallen = AmbientLight(n, m.shelter);
                sheen += base * (own * (Toned(fallen, half3(1.08, 1, .80), .55 * away) - fallen));
            }
            if (kind == SKIN)
            {
                // Red light travels a little farther through skin where the sun leaves it, and
                // an ear lets some through. A lip or a lid has a whole head behind it.
                half3 scatter = half3(.14, .07, .045) * open;
                sheen += base * _LabKey.rgb * shade * (saturate((facing + scatter) / (1 + scatter)) - saturate(facing));
                half through = saturate(dot(-eye, toward));
                half ear = smoothstep(.50, .60, i.scalp.w) * (1 - smoothstep(.64, .74, i.scalp.w));
                sheen += base * half3(.45, .16, .08) * _LabKey.rgb * (through * through * rim * shade * ear);
                // Under open sky the same red comes back out of the shade.
                sheen += base * above * (half3(.12, .035, 0) + half3(.24, .13, .09) * rim);
                // Skin is never quite dry. This film has no colour of its own, so the darker the
                // skin, the more of its form it shows: brow, nose, cheekbones and knuckles.
                film = (.017 + .030 * edge * edge) * open * smoothstep(.45, .95, open) * streak;
                sheen += Toned(AmbientLight(reflect(-eye, n), open), half3(1.05, .99, .95), .6 * away) * film;
                // Ground, clothes and the other cheek light it from below.
                sheen += base * _LabDown.rgb * lerp(_Below, half3(.84, .81, .72), away) * (.55 * open * saturate(.45 - .75 * n.y));
            }
            else if (cloth > 0)
                // Loose fibres catch the light round the outline.
                sheen += (above * (.30 * base + .02) + _LabKey.rgb * base * (.16 * shade * saturate(facing + .4))) *
                         (rim * (kind == WOOL ? 1.6 : 1) * (1 - .7 * wet));
            else if (kind == HAIR)
            {
                // Two lobes along the strand, Kajiya and Kay as Scheuermann
                // used them. The nearer is the colour of the light, the
                // farther the colour of the hair.
                float3 strand = dx * dv.x - dy * du.x;
                strand = strand * rsqrt(max(1e-20, dot(strand, strand)));
                float3 h = SafeNormalize(toward + eye);
                // Every strand catches it a little higher or lower.
                float first = dot(normalize(strand + n * (.12 + .55 * streak)), h), second = dot(normalize(strand - n * (.16 - .55 * streak)), h);
                first = saturate(1 - first * first); second = saturate(1 - second * second);
                first = pow(first, 40 + 40 * wet); second = pow(second, 11);
                half3 along = _LabKey.rgb * ((.034 + .08 * wet) * first + (base * .55 + .010) * second) * (saturate(facing * .7 + .3) * shade * open);
                // The sky lies on it as a band as well.
                float sky = dot(strand, normalize(float3(0, 1, 0) + eye));
                along += above * (base * .42 + .015 + .02 * wet) * pow(saturate(1 - sky * sky), 7);
                sheen += along * ((1 - bare) * gap * (1 + 1.2 * streak));
            }
            lit += sheen;
            // The ground under a lamp sends some of its light back up, into eye sockets and
            // under a chin. The film on the skin shines in it as it does under the sky.
            half3 lamps = LampLight(p, i.clip, n * .9 + float3(0, .80 * saturate(.5 - .5 * n.y), 0), 1);
            lit += lamps * (m.albedo * (.5 + .5 * open) + 3 * film);
            if (kind == EYE)
            {
                // The sky in a wet eye is most of what makes it alive.
                float3 mirrored = reflect(-eye, n);
                lit += above * (smoothstep(.10, .62, mirrored.y) * (.030 + .12 * rim) * open);
                lit += lamps * (smoothstep(.90, .99, dot(mirrored, normalize(float3(0, .5, 0) + eye))) * .10 * open);
            }
            return half4(Develop(Through(lit, p)), 1);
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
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
