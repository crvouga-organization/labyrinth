using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Materials
{
    // Grows the cutout pages from scanned leaves, blades and flowers. Each cell
    // is one part a plant can carry: a spray at the end of a branch, a frond, a
    // tuft. The cells and their real size are listed in Contracts/Leaves.cs.
    internal sealed class Foliage
    {
        readonly Dictionary<string, Source> sources;
        readonly string folder;
        readonly Dictionary<string, Sprite[]> cut = new Dictionary<string, Sprite[]>();
        static readonly Vector2 Up = new Vector2(0, 1), Down = new Vector2(0, -1),
                                Left = new Vector2(-1, 0), Right = new Vector2(1, 0);
        static readonly Vector3 Bark = new Vector3(.075f, .055f, .038f), Green = new Vector3(.06f, .085f, .025f);

        Canvas canvas;
        Random draw;
        // The cell being filled. Metres to canvas texels.
        float scale;
        Vector2 root;
        LeafCell cell;
        readonly List<Vector2> ends = new List<Vector2>();

        public Foliage(string table, string folder)
        {
            sources = Source.Read(table).ToDictionary(s => s.Asset);
            this.folder = folder;
        }

        float Roll(float from, float to) => from + (to - from) * (float)draw.NextDouble();
        float Bell(float spread) => spread * (Roll(-1, 1) + Roll(-1, 1) + Roll(-1, 1)) * .6f;
        T Pick<T>(T[] from) => from[draw.Next(from.Length)];

        // Pieces of one sheet, graded to the light and colour of a real leaf.
        // way is the direction from the stem to the tip on the sheet.
        Sprite[] Take(string asset, Vector2 way, float mean, float saturation, Vector3 tint, params int[] which)
        {
            string key = asset + mean + saturation + tint + way + string.Join(",", which);
            lock (cut)
            {
                if (cut.TryGetValue(key, out var done)) return done;
                var all = Sprite.Cut(sources[asset], folder);
                var some = which.Length == 0 ? all : which.Select(i => all[i]).ToArray();
                return cut[key] = Grade(some, way, mean, saturation, tint);
            }
        }

        static Sprite[] Grade(Sprite[] some, Vector2 way, float mean, float saturation, Vector3 tint)
        {
            foreach (var p in some) p.Point(way);
            double light = 0, weight = 0;
            foreach (var p in some)
                for (int i = 0; i < p.Alpha.Length; i++)
                {
                    light += p.Alpha[i] * Vector3.Dot(p.Colour[i], new Vector3(.2126f, .7152f, .0722f));
                    weight += p.Alpha[i];
                }
            float gain = mean / (float)Math.Max(1e-6, light / weight);
            foreach (var p in some)
                for (int i = 0; i < p.Colour.Length; i++)
                {
                    var c = p.Colour[i] * gain;
                    float grey = Vector3.Dot(c, new Vector3(.2126f, .7152f, .0722f));
                    c = (new Vector3(grey) + (c - new Vector3(grey)) * saturation) * tint;
                    p.Colour[i] = Vector3.Clamp(c, Vector3.Zero, new Vector3(.9f));
                }
            return some;
        }

        Sprite[] Part(string asset, Vector2 way, float mean, float saturation, int x, int top, int wide, int high)
        {
            string key = asset + x + "," + top;
            lock (cut)
                return cut.TryGetValue(key, out var done) ? done : cut[key] =
                    Grade(new[] { Sprite.Crop(sources[asset], folder, x, top, wide, high) }, way, mean, saturation, Vector3.One);
        }

        Sprite[] Take(string asset, Vector2 way, float mean, float saturation, params int[] which) =>
            Take(asset, way, mean, saturation, Vector3.One, which);

        // Small differences in age and light between neighbours.
        Vector3 Tint(float amount)
        {
            float light = 1 + Roll(-amount, amount), warm = Roll(-amount, amount) * .5f;
            return new Vector3(light * (1 + warm), light, light * (1 - warm));
        }

        Vector2 At(float x, float y) => root + new Vector2(x, y) * scale;
        static Vector2 Way(float angle) => new Vector2(MathF.Sin(angle), MathF.Cos(angle));

        // Leaves reach room metres past the end of a twig. One that would leave
        // its cell stays shorter.
        Vector2[] Fit(Vector2 from, float angle, float length, float bend, float room)
        {
            Vector2[] run = null;
            for (int k = 0; k < 14; k++, length *= .9f)
            {
                run = Run(from, angle, length, bend);
                var tip = run[10] + Way(Heading(run, 9)) * (room * scale);
                float side = 12 + room * .35f * scale;
                if (tip.X > 2 * cell.X + side && tip.X < 2 * (cell.X + cell.Wide) - side && tip.Y < 2 * (cell.Y + cell.High) - side) break;
            }
            return run;
        }

        // A bent run of points that starts along angle and drifts by bend.
        Vector2[] Run(Vector2 from, float angle, float length, float bend, int parts = 10, float wander = .05f)
        {
            var points = new Vector2[parts + 1];
            points[0] = from;
            for (int k = 1; k <= parts; k++)
            {
                angle += bend / parts + Roll(-wander, wander);
                points[k] = points[k - 1] + Way(angle) * (length * scale / parts);
            }
            return points;
        }

        static float Heading(Vector2[] run, int k)
        {
            var d = run[Math.Min(run.Length - 1, k + 1)] - run[Math.Min(run.Length - 2, k)];
            return MathF.Atan2(d.X, d.Y);
        }

        void Leaf(Sprite[] from, Vector2 at, float angle, float metres, float depth, float flat = .25f)
        {
            // A leaf seen partly from the side is narrower and leans.
            float turn = Roll(-1, 1), slim = cell.Kind == LeafKind.Holm ? .8f : 1;
            canvas.Put(Pick(from), new Lay(at, angle, metres * scale)
            {
                Mirror = draw.Next(2) == 0, Bend = Roll(-.5f, .5f), Narrow = slim * (1 - .45f * turn * turn),
                Tilt = new Vector2(turn * .5f, Roll(-.3f, .3f)) + Way(angle) * flat,
                Tint = Tint(.16f) * (.72f + .28f * depth), Open = .45f + .55f * depth, Through = 1
            });
        }

        // The leafy end of a broadleaf branch: a main twig, side twigs either
        // way, leaves turn about along each and a rosette on every end.
        void Spray(Sprite[] leaves, float leaf, int sides, float spread, float gap, Vector3 bark, int rosette = 4)
        {
            float tall = cell.Height * .8f;
            var twigs = new List<(Vector2[] run, float length, float depth)>();
            var main = Fit(root, Roll(-.06f, .06f), tall, Roll(-.25f, .25f), leaf);
            twigs.Add((main, tall, .8f));
            float hand = draw.Next(2) * 2 - 1;
            for (int k = 0; k < sides; k++)
            {
                float t = .06f + .8f * (k + Roll(.2f, .8f)) / sides;
                int at = (int)(t * 10);
                hand = -hand;
                float length = cell.Width * Roll(.34f, .46f) * (1.05f - .5f * MathF.Abs(t - .4f));
                float angle = Heading(main, at) + hand * Roll(.7f, 1) * spread;
                float depth = Roll(0, 1);
                twigs.Add((Fit(main[at], angle, length, -hand * Roll(.1f, .5f), leaf), length, depth));
            }
            ends.Clear();
            foreach (var twig in twigs) { ends.Add(twig.run[6]); ends.Add(twig.run[9]); }
            foreach (var twig in twigs.OrderBy(t => t.depth))
            {
                float thick = .0035f * scale * MathF.Sqrt(twig.length / tall);
                canvas.Limb(twig.run, thick, thick * .35f, bark, .4f + .5f * twig.depth, draw);
                int count = Math.Max(3, (int)(twig.length / gap));
                float side = draw.Next(2) * 2 - 1;
                for (int k = 0; k < count; k++)
                {
                    float t = (k + .6f) / count;
                    if (twig.length == tall && t < .07f) continue;
                    int at = Math.Min(9, (int)(t * 10));
                    side = -side;
                    var place = Vector2.Lerp(twig.run[at], twig.run[at + 1], t * 10 - at);
                    Leaf(leaves, place, Heading(twig.run, at) + side * Roll(.65f, 1.25f), leaf * Roll(.65f, 1.05f), twig.depth * .8f + .2f * t);
                }
                for (int k = 0; k < rosette; k++)
                    Leaf(leaves, twig.run[10], Heading(twig.run, 9) + (k - (rosette - 1) * .5f) * Roll(.4f, .65f), leaf * Roll(.7f, 1), twig.depth * .7f + .3f);
            }
        }

        // Flat sprays of needles, side twigs opposite each other.
        void Bough(Sprite[] twigs, float reach, int pairs, float spread, Vector3 bark, bool tufts)
        {
            float tall = cell.Height * (tufts ? .7f : .82f);
            var main = Run(root, Roll(-.05f, .05f), tall, Roll(-.2f, .2f));
            void Needles(Vector2 at, float angle, float metres, float depth) =>
                canvas.Put(Pick(twigs), new Lay(at, angle, metres * scale)
                {
                    Mirror = draw.Next(2) == 0, Bend = Roll(-.25f, .25f), Narrow = Roll(.8f, 1), Tint = Tint(.14f) * (.7f + .3f * depth),
                    Tilt = new Vector2(Roll(-.3f, .3f), Roll(-.3f, .3f)), Open = .45f + .55f * depth, Through = .5f, Shade = .3f
                });
            canvas.Limb(main, .004f * scale, .0012f * scale, bark, .7f, draw);
            for (int layer = 0; layer < 2; layer++)
                for (int k = 0; k < pairs; k++)
                    foreach (int hand in new[] { -1, 1 })
                    {
                        float t = .08f + .86f * (k + Roll(.1f, .9f)) / pairs;
                        int at = Math.Min(9, (int)(t * 10));
                        var place = Vector2.Lerp(main[at], main[at + 1], t * 10 - at);
                        float length = reach * MathF.Pow(1.02f - t, .55f) * Roll(.75f, 1.05f), angle = Heading(main, at) + hand * spread * Roll(.75f, 1.1f);
                        if (!tufts) { Needles(place, angle, length, layer * .6f + .2f); continue; }
                        var side = Run(place, angle, length * .6f, -hand * .35f);
                        canvas.Limb(side, .0026f * scale, .0012f * scale, bark, .6f, draw);
                        for (int j = 0; j < 3; j++)
                            Needles(side[4 + 3 * j], Heading(side, 9) + Roll(-.6f, .6f), Roll(.75f, 1) * .13f, .4f + .3f * j);
                    }
            for (int k = 0; k < 3; k++) Needles(main[8 + k], Heading(main, 9) + Roll(-.3f, .3f), tufts ? .14f : reach * .6f, 1);
        }

        // Two rows of leaflets on one stem. shape gives their length along it.
        void Frond(Sprite[] leaflets, float stem, int pairs, Func<float, float> shape, float from, float to, float droop,
                   float narrow, Vector3 bark, float bend, float through = 1)
        {
            float tall = cell.Height * .97f;
            var main = Run(root, -bend * .5f, tall * .93f, bend, 10, .01f);
            for (int k = 0; k < pairs; k++)
                foreach (int hand in new[] { -1, 1 })
                {
                    float t = stem + (1 - stem) * (k + .5f + hand * .15f) / pairs;
                    float place = t * 10; int at = Math.Min(9, (int)place);
                    float length = shape((t - stem) / (1 - stem)) * Roll(.93f, 1.05f);
                    float angle = Heading(main, at) + hand * (from + (to - from) * (t - stem) / (1 - stem)) + Roll(-.05f, .05f);
                    canvas.Put(leaflets[draw.Next(leaflets.Length)], new Lay(Vector2.Lerp(main[at], main[at + 1], place - at), angle, length * scale)
                    {
                        Mirror = hand < 0, Bend = hand * droop * Roll(.6f, 1.3f), Narrow = narrow, Tint = Tint(.1f),
                        Tilt = new Vector2(hand * .25f, .1f), Open = Roll(.8f, 1), Through = through, Shade = .2f
                    });
                }
            canvas.Limb(main, .009f * scale * MathF.Min(1, tall), .0018f * scale, bark, 1, draw);
        }

        // Bracken: long side branches that stand a finger apart and run out to a
        // point. When they overlap, every smaller copy of the page closes into one
        // green sheet; the gaps between them are what is left of a fern from afar.
        void Bracken(Sprite[] pinnae)
        {
            const int pairs = 16;
            const float stem = .17f;
            float tall = cell.Height * .97f;
            var main = Run(root, -.06f, tall * .93f, .12f, 10, .01f);
            for (int k = 0; k < pairs; k++)
                foreach (int hand in new[] { -1, 1 })
                {
                    // Closer and shorter towards the tip. The first scan has holes.
                    float up = 1 - MathF.Pow(1 - (k + .5f + hand * .1f) / pairs, 1.3f), place = (stem + (1 - stem) * up) * 10;
                    int at = Math.Min(9, (int)place);
                    float length = (.33f * MathF.Pow(1 - up, .8f) + .06f) * Roll(.95f, 1.05f);
                    float angle = Heading(main, at) + hand * (1.25f - .65f * up) + Roll(-.04f, .04f);
                    canvas.Put(pinnae[draw.Next(100) < 20 ? 0 : 1], new Lay(Vector2.Lerp(main[at], main[at + 1], place - at) - Way(angle) * (.16f * length * scale), angle, length * scale)
                    {
                        Mirror = hand < 0, Bend = -.2f * hand * Roll(.6f, 1.3f), Narrow = .78f - .10f * up, Taper = .25f, Tint = Tint(.2f),
                        Tilt = new Vector2(hand * .25f, .1f), Open = Roll(.8f, 1), Through = .9f, Shade = .45f
                    });
                }
            canvas.Limb(main, .0045f * scale, .0018f * scale, Green * 1.1f, 1, draw);
        }

        // Blades from one crown. tall and spread in metres and radians.
        void Tuft(Sprite[] blades, int count, float tall, float spread, float foot, float droop, float narrow, float dry = 0, Sprite[] old = null)
        {
            for (int k = 0; k < count; k++)
            {
                float depth = (k + .5f) / count, x = Bell(foot), lean = Bell(spread) + x / foot * spread * .35f;
                float length = tall * Roll(.45f, 1) * (1.08f - .3f * depth) * (1 - .25f * MathF.Abs(lean) / spread);
                bool faded = old != null && draw.NextDouble() < dry;
                canvas.Put(Pick(faded ? old : blades), new Lay(At(x, Roll(-.006f, .004f)), lean, length * scale)
                {
                    Mirror = draw.Next(2) == 0, Bend = lean * droop * Roll(.5f, 1.6f) + Roll(-.15f, .15f), Narrow = narrow * Roll(.6f, 1.1f),
                    Tint = Tint(.18f) * (.62f + .38f * depth), Tilt = new Vector2(lean * .5f + Roll(-.35f, .35f), .1f),
                    Open = .5f + .5f * depth, Through = .85f, Shade = .16f
                });
            }
            // The crown sits in its own shade.
            canvas.Fade(root.Y, tall * .32f * scale, .35f);
        }

        void Stem(Vector2[] run, float thick, Vector3 bark) => canvas.Limb(run, thick * scale, thick * .6f * scale, bark, .8f, draw);

        void Head(Sprite[] from, Vector2 at, float angle, float metres, float narrow, Vector3 tint, float through = .7f) =>
            canvas.Put(Pick(from), new Lay(at, angle, metres * scale)
            {
                Mirror = draw.Next(2) == 0, Narrow = narrow, Tint = Tint(.08f) * tint, Through = through, Shade = .25f,
                Tilt = new Vector2(Roll(-.2f, .2f), Roll(0, .3f))
            });

        // A flower seen from above and a little from the side.
        void Petals(Sprite[] petals, Vector2 at, int count, float metres, float narrow, Vector3 tint)
        {
            float start = Roll(0, 6.28f);
            for (int k = 0; k < count; k++)
            {
                float angle = start + 6.2832f * k / count + Roll(-.08f, .08f);
                var way = Way(angle);
                float flat = MathF.Sqrt(way.X * way.X + way.Y * way.Y * narrow * narrow);
                canvas.Put(Pick(petals), new Lay(at, MathF.Atan2(way.X, way.Y * narrow), metres * flat * scale)
                    { Tint = Tint(.06f) * tint, Through = .8f, Shade = .12f, Tilt = way * .3f, Narrow = .9f });
            }
        }

        // Fallen leaves, thinning out towards the edge of the patch.
        void Litter(Sprite[][] kinds, float[] sizes, int count)
        {
            var middle = root + new Vector2(0, cell.Height * scale * .5f);
            for (int k = 0; k < count; k++)
            {
                int kind = draw.Next(kinds.Length);
                float far = MathF.Pow((float)draw.NextDouble(), .62f) * .43f, way = Roll(0, 6.2832f), depth = (k + .5f) / count;
                var at = middle + new Vector2(MathF.Cos(way) * cell.Width, MathF.Sin(way) * cell.Height) * far * scale;
                float angle = Roll(0, 6.2832f), length = sizes[kind] * Roll(.7f, 1.1f);
                canvas.Put(Pick(kinds[kind]), new Lay(at - Way(angle) * length * .5f * scale, angle, length * scale)
                {
                    Mirror = draw.Next(2) == 0, Bend = Roll(-.4f, .4f), Narrow = Roll(.7f, 1), Tint = Tint(.22f) * (.7f + .3f * depth),
                    Tilt = new Vector2(Roll(-.35f, .35f), Roll(-.35f, .35f)), Open = .55f + .45f * depth, Through = .15f, Shade = .4f
                });
            }
        }

        // Stems that climb and part, a leaf at every joint.
        void Climb(Sprite[] leaves, float leaf, int stems, Vector3 bark)
        {
            var runs = new List<Vector2[]>();
            for (int k = 0; k < stems; k++)
            {
                var from = k < stems / 2 ? At(((k + .5f) / (stems / 2) - .5f) * cell.Width * .7f, 0) : Pick(runs.ToArray())[draw.Next(3, 8)];
                float lean = Bell(.5f), left = cell.Height * .93f - (from.Y - root.Y) / scale;
                runs.Add(Run(from, lean, MathF.Min(left / MathF.Max(.5f, MathF.Cos(lean)), cell.Height * Roll(.5f, .95f)), -lean * 1.1f, 10, .16f));
            }
            foreach (var run in runs) canvas.Limb(run, .003f * scale, .001f * scale, bark, .5f, draw);
            var spots = new List<(Vector2 at, float angle, float depth)>();
            foreach (var run in runs)
            {
                float length = 0;
                for (int k = 0; k < 10; k++) length += (run[k + 1] - run[k]).Length() / scale;
                int count = (int)(length / (leaf * .42f));
                for (int k = 0; k < count; k++)
                {
                    float t = (k + Roll(.2f, .8f)) / count * 10; int at = Math.Min(9, (int)t);
                    spots.Add((Vector2.Lerp(run[at], run[at + 1], t - at), Heading(run, at) + (k % 2 * 2 - 1) * Roll(.5f, 2.1f), Roll(0, 1)));
                }
            }
            foreach (var (at, angle, depth) in spots.OrderBy(s => s.depth)) Leaf(leaves, at, angle, leaf * Roll(.55f, 1.05f), depth, .1f);
        }

        // A dead branch end. Each twig parts into thinner ones, and lichen
        // whitens the older wood.
        void Bare()
        {
            var grey = new Vector3(.135f, .118f, .098f);
            void Part(Vector2 from, float angle, float length, float thick, int order, float depth)
            {
                var run = Fit(from, angle, length, Roll(-.35f, .35f), .02f);
                canvas.Limb(run, thick * scale, MathF.Max(.0011f, thick * .28f) * scale, grey * Vector3.Lerp(Vector3.One, new Vector3(1.1f, 1.25f, .95f), Roll(0, 1)) * (.55f + .45f * depth), .55f + .45f * depth, draw);
                if (order == 3) return;
                float hand = draw.Next(2) * 2 - 1;
                int many = order == 0 ? 11 : order == 1 ? 6 : 3;
                for (int k = 0; k < many; k++)
                {
                    float t = order == 0 ? .1f + .85f * (k + Roll(.1f, .9f)) / many : .2f + .75f * (k + Roll(.1f, .9f)) / many;
                    int at = Math.Min(9, (int)(t * 10)); hand = -hand;
                    Part(Vector2.Lerp(run[at], run[at + 1], t * 10 - at), Heading(run, at) + hand * Roll(.45f, .95f), length * Roll(.3f, .55f) * (1.15f - .5f * t),
                        MathF.Max(.0012f, thick * (.62f - .3f * t)), order + 1, Math.Clamp(depth + Roll(-.3f, .3f), 0, 1));
                }
                // It ends in a fork.
                if (order < 2)
                    foreach (int side in new[] { -1, 1 })
                        Part(run[10], Heading(run, 9) + side * Roll(.25f, .5f), length * Roll(.12f, .2f), MathF.Max(.0012f, thick * .3f), 3, depth);
            }
            Part(root, Roll(-.08f, .08f), cell.Height * .86f, .0055f, 0, .8f);
        }

        // The clipped face of a hedge, which meets itself on all sides. Shears
        // make every shoot part again just below the cut, so the face is tufts of
        // small leaves that look outward, in swells a hand or two wide. Old wood
        // shows in the holes.
        void Clipped(Sprite[] sprigs, float metres, Vector3 bark)
        {
            float size = 2 * cell.Wide;
            // Sprigs scanned from their dark side would be spokes in every tuft.
            float Light(Sprite s)
            {
                double sum = 0, all = 0;
                for (int i = 0; i < s.Alpha.Length; i++) { sum += s.Alpha[i] * s.Colour[i].Y; all += s.Alpha[i]; }
                return (float)(sum / Math.Max(1e-6, all));
            }
            float usual = sprigs.Average(Light);
            sprigs = sprigs.Where(s => Light(s) > .8f * usual).ToArray();
            Vector2 Any() => new Vector2(Roll(0, size), Roll(0, size));
            // Metres between two places, over the seam if that is nearer.
            float Far(Vector2 a, Vector2 b)
            {
                var d = Vector2.Abs(a - b);
                d = Vector2.Min(d, new Vector2(size) - d);
                return d.Length() / scale;
            }
            for (int k = 0; k < 90; k++)
            {
                float thick = Roll(.0014f, .0052f) * scale;
                canvas.Limb(Run(Any(), Bell(.8f), cell.Height * Roll(.2f, .6f), Roll(-.6f, .6f)), thick, thick * .4f, bark * Roll(.8f, 1.7f), .22f, draw);
            }
            // Swells that repeat with the page: waves of whole numbers, and how
            // steep they are there.
            var waves = Enumerable.Range(0, 9).Select(_ => (x: draw.Next(-5, 6), y: draw.Next(-5, 6), at: Roll(0, 6.2832f))).Where(w => w.x * w.x + w.y * w.y > 3).ToArray();
            (float high, Vector2 slope) Swell(Vector2 p)
            {
                float high = 0; var slope = Vector2.Zero;
                foreach (var w in waves)
                {
                    float turn = 6.2832f * (w.x * p.X + w.y * p.Y) / size + w.at;
                    high += MathF.Sin(turn); slope += new Vector2(w.x, w.y) * MathF.Cos(turn);
                }
                return (Math.Clamp(.5f + high / (1.3f * waves.Length), 0, 1), slope / (4f * waves.Length));
            }
            var holes = Enumerable.Range(0, 64).Select(_ => (at: Any(), wide: Roll(.006f, .030f))).ToArray();
            const int count = 470;
            var tufts = Enumerable.Range(0, count).Select(_ => { var at = Any(); return (at, depth: .55f * Swell(at).high + .45f * Roll(0, 1)); }).OrderBy(t => t.depth).ToArray();
            foreach (var (at, deep) in tufts)
            {
                float room = holes.Min(h => Far(h.at, at) - h.wide);
                if (room < metres * .45f) continue;
                var (high, slope) = Swell(at);
                float depth = Math.Clamp(1.25f * deep, 0, 1), light = .20f + .96f * MathF.Pow(depth, 1.2f), start = Roll(0, 6.2832f);
                // Every tuft has its own age.
                var tint = Vector3.Lerp(new Vector3(.86f, .95f, 1), new Vector3(1.24f, 1.12f, .80f), Roll(0, 1) * depth) * Roll(.86f, 1.12f);
                int ring = draw.Next(5, 8);
                for (int k = 0; k < ring + 4; k++)
                {
                    // The outer ones lie down, the last ones point at whoever looks.
                    bool heart = k >= ring;
                    float angle = heart ? Bell(1.4f) : start + 6.2832f * (k + Roll(-.3f, .3f)) / ring, rise = MathF.Cos(angle);
                    float length = metres * (heart ? Roll(.46f, .70f) : Roll(.78f, 1.08f) * (1 + .18f * rise)), turn = Roll(-1, 1);
                    canvas.Put(Pick(sprigs), new Lay(at + Way(angle) * ((heart ? -.16f : .02f) * metres * scale), angle, length * scale)
                    {
                        Mirror = draw.Next(2) == 0, Bend = Roll(-.5f, .5f), Narrow = 1 - .3f * turn * turn,
                        Tint = tint * (light * (heart ? 1.16f : .9f + .1f * rise)),
                        Tilt = new Vector2(turn * .3f, .12f) + Way(angle) * (heart ? .15f : .55f) - slope,
                        Open = .18f + .82f * depth * (heart ? 1 : .8f), Through = .85f, Shade = heart ? .13f : .20f
                    });
                }
            }
        }

        // One page with every cell on it. The same name always grows the same page.
        public Surface Page(int slice)
        {
            canvas = new Canvas(2 * LeafCell.Page, Leaves.Tiles(slice));
            foreach (var next in Leaves.All)
            {
                if (next.Slice != slice) continue;
                cell = next;
                int seed = 17;
                foreach (char c in cell.Name) seed = unchecked(seed * 31 + c);
                draw = new Random(seed);
                scale = 2 * cell.High / cell.Height;
                root = new Vector2(2 * cell.X + cell.Wide, 2 * cell.Y + 8);
                canvas.Cell(2 * cell.X, 2 * cell.Y, 2 * cell.Wide, 2 * cell.High);
                Grow();
            }
            return canvas.Resolve(true, 0);
        }

        void Grow()
        {
            switch (cell.Kind)
            {
                case LeafKind.Oak:
                    Spray(Take("LeafSet016", Up, .082f, .82f, new Vector3(1, 1, .92f), 0, 1, 3, 4, 5), .115f, 11, 1.05f, .04f, Bark, 5);
                    break;
                case LeafKind.Beech:
                    Spray(Take("LeafSet024", Up, .078f, .85f, 0, 1, 2, 3, 4, 5, 6, 8), .085f, 12, .95f, .032f, Bark * 1.2f, 3);
                    break;
                case LeafKind.Alder:
                    Spray(Take("LeafSet009", Up, .072f, .72f, new Vector3(.95f, 1, 1.05f), 0, 1, 3, 4, 5), .085f, 11, 1f, .034f, Bark, 4);
                    break;
                case LeafKind.Fir:
                    Bough(Take("fir_tree_01", Up, .05f, .9f, 1, 2, 6, 7), .3f, 7, 1.05f, Bark, false);
                    break;
                case LeafKind.Pine:
                    Bough(Take("pine_tree_01", Up, .062f, 1.05f, new Vector3(.92f, 1, .9f), 1), .3f, 6, .95f, Bark * 1.3f, true);
                    break;
                case LeafKind.Fern:
                    canvas.Put(Take("fern_02", Up, .072f, .78f, cell.Name == "fern-0" ? 2 : 0)[0],
                        new Lay(root, cell.Name == "fern-0" ? -.1f : .12f, cell.Height * .96f * scale) { Bend = cell.Name == "fern-0" ? .22f : -.26f });
                    break;
                case LeafKind.Bracken:
                    var pinnae = Take("jacaranda_tree", Right, .066f, .85f, 0).Concat(Take("jacaranda_tree", Left, .066f, .85f, 2)).ToArray();
                    Bracken(pinnae);
                    break;
                case LeafKind.Palm:
                    Frond(Take("Foliage001", Up, .08f, .85f, new Vector3(1, 1, .9f), 0, 1, 3, 5, 6, 8), .16f, 42,
                        t => .5f * MathF.Pow(MathF.Sin(MathF.PI * (.12f + .86f * t)), .6f) + .06f, 1.25f, .4f, .45f, 1.15f,
                        new Vector3(.12f, .14f, .05f), cell.Name == "palm-0" ? .18f : -.24f, .8f);
                    break;
                case LeafKind.Ivy:
                    Climb(Take("LeafSet017", Up, .05f, .95f, 0, 1, 2, 3, 4, 5), .078f, 12, Bark);
                    break;
                case LeafKind.Hedge:
                    Bough(Take("LeafSet002", Up, .062f, .85f, 0, 1, 2, 3, 4, 5), .18f, 10, .85f, Bark, false);
                    break;
                case LeafKind.Grass: Grass(); break;
                case LeafKind.Reed: Reeds(); break;
                case LeafKind.Shrub: Shrub(); break;
                case LeafKind.Flower: Flower(); break;
                case LeafKind.Holm:
                    Spray(Take("LeafSet022", Up, .052f, .62f, new Vector3(.96f, 1, 1.02f), 1, 2, 4, 5), .062f, 13, 1.05f, .02f, Bark * 1.1f, 6);
                    break;
                case LeafKind.Twig: Bare(); break;
                case LeafKind.Clipped:
                    Clipped(Take("LeafSet002", Up, .070f, .85f, 0, 1, 2, 3, 4, 5), .088f, Bark);
                    break;
                default: Fallen(); break;
            }
        }

        Sprite[] Blades(float mean) => Take("Foliage001", Up, mean, .85f, new Vector3(1, 1, .95f), 0, 1, 2, 3, 4, 5, 6, 8);
        Sprite[] Straw(float mean) => Take("grass_medium_02", Up, mean, .8f, 1)
            .Concat(Take("grass_medium_02", Up, mean, .45f, new Vector3(1.3f, 1.02f, .6f), 2, 4, 5)).ToArray();

        void Grass()
        {
            switch (cell.Name)
            {
                case "grass-lush":
                    Tuft(Blades(.09f).Concat(Take("Foliage006", Up, .1f, .7f, 0, 1, 2, 3, 7, 8)).ToArray(), 130, .4f, .33f, .06f, 1.5f, .85f, .05f, Straw(.17f));
                    break;
                case "grass-seed":
                    Tuft(Blades(.095f), 95, .48f, .34f, .09f, 1.4f, .8f, .12f, Straw(.17f));
                    for (int k = 0; k < 13; k++)
                        Head(Take("Foliage002", Up, .16f, .75f, 0, 1, 2, 3), At(Bell(.07f), 0), Bell(.26f), Roll(.46f, .67f), .42f, Vector3.One);
                    for (int k = 0; k < 4; k++)
                        Head(Take("Foliage003", Up, .13f, .8f, 1, 2, 3), At(Bell(.06f), 0), Bell(.25f), Roll(.42f, .56f), 1, Vector3.One);
                    break;
                case "grass-dry":
                    Tuft(Straw(.17f), 150, .47f, .36f, .08f, 1.6f, 1f, .25f, Take("grass_medium_02", Up, .13f, .8f, 0, 2, 3, 4, 5));
                    for (int k = 0; k < 10; k++)
                        Head(Take("Foliage002", Up, .19f, .75f, 0, 1, 2, 3), At(Bell(.06f), 0), Bell(.3f), Roll(.34f, .48f), .45f, Vector3.One);
                    break;
                default:
                    // Marram holds itself up and curls against the wind.
                    Tuft(Take("grass_medium_02", Up, .13f, .75f, new Vector3(.97f, 1, 1.02f), 0, 2, 3, 4, 5), 140, .82f, .32f, .1f, 1.1f, .8f, .22f, Straw(.19f));
                    for (int k = 0; k < 4; k++)
                        Head(Take("Foliage002", Up, .2f, .7f, 0, 1), At(Bell(.06f), 0), Bell(.18f), Roll(.66f, .82f), .6f, new Vector3(1.05f, 1, .85f));
                    break;
            }
        }

        void Reeds()
        {
            bool rush = cell.Name == "rush-0";
            int stems = rush ? 46 : cell.Name == "reed-0" ? 13 : 8;
            var stalk = rush ? new Vector3(.07f, .1f, .035f) : new Vector3(.16f, .15f, .07f);
            for (int k = 0; k < stems; k++)
            {
                float depth = (k + .5f) / stems, x = Bell(cell.Width * (rush ? .08f : .13f)), tall = cell.Height * Roll(.66f, rush ? .97f : .86f);
                float lean = Bell(.12f) + x / cell.Width * (rush ? .7f : .2f);
                var run = Run(At(x, 0), lean, tall, lean * Roll(.2f, .9f), 10, .012f);
                Stem(run, rush ? .0034f : .0052f, stalk * (.6f + .4f * depth) * Tint(.15f));
                if (rush)
                {
                    if (k % 3 == 0) Head(Take("Foliage002", Up, .1f, .8f, new Vector3(1.1f, .95f, .7f), 0, 1), run[8], Heading(run, 8) + Roll(.2f, .5f), .14f, 1.4f, Vector3.One);
                    continue;
                }
                float hand = draw.Next(2) * 2 - 1;
                for (int j = 1; j < 9; j++)
                {
                    hand = -hand;
                    canvas.Put(Pick(Blades(.088f)), new Lay(run[j], Heading(run, j) + hand * Roll(.3f, .75f), Roll(.3f, .46f) * scale)
                    {
                        Mirror = hand < 0, Bend = hand * Roll(.3f, 1.3f), Narrow = Roll(.8f, 1.4f), Tint = Tint(.14f) * (.65f + .35f * depth),
                        Tilt = new Vector2(hand * .35f, .1f), Open = .5f + .5f * depth, Through = .8f, Shade = .2f
                    });
                }
                Head(Take("Foliage002", Up, .13f, .8f, new Vector3(1.12f, .95f, .82f), 0, 1, 2, 3), run[9], Heading(run, 9) + Roll(-.25f, .25f), Roll(.3f, .42f), 1.9f, Vector3.One * (.7f + .3f * depth));
            }
            canvas.Fade(root.Y, cell.Height * .2f * scale, .4f);
        }

        void Shrub()
        {
            switch (cell.Name)
            {
                case "shrub-broad":
                    var hands = Take("pachira_aquatica_01", Up, .062f, .9f, 0, 1, 2, 3);
                    var spots = new List<(Vector2[] run, float depth)>();
                    for (int k = 0; k < 9; k++) spots.Add((Fit(At(Bell(.02f), 0), (k - 4) * .2f + Roll(-.08f, .08f), Roll(.3f, .54f), (k - 4) * .05f, .11f), Roll(0, 1)));
                    foreach (var (run, depth) in spots.OrderBy(s => s.depth))
                    {
                        Stem(run, .004f, Green * 1.2f);
                        canvas.Put(Pick(hands), new Lay(run[10], Heading(run, 9), .26f * Roll(.75f, 1.05f) * scale)
                        {
                            Middle = true, Mirror = draw.Next(2) == 0, Narrow = Roll(.7f, 1), Tint = Tint(.14f) * (.7f + .3f * depth),
                            Tilt = new Vector2(Roll(-.3f, .3f), Roll(0, .4f)), Open = .5f + .5f * depth
                        });
                    }
                    break;
                case "shrub-laurel":
                    Spray(Take("LeafSet022", Up, .068f, .8f, 1, 2, 4, 5), .12f, 9, .85f, .04f, Bark * 1.2f, 6);
                    break;
                case "shrub-willow":
                    Spray(Take("shrub_02", Up, .1f, .85f, 4, 5, 7), .1f, 13, .7f, .024f, Bark * 1.6f, 4);
                    break;
                default:
                    Spray(Take("shrub_01", Up, .082f, .8f, 1, 5, 8, 9), .082f, 10, .95f, .036f, Bark * 1.3f, 4);
                    // Berries hang in small bunches under the joints.
                    foreach (var joint in ends)
                        for (int k = draw.Next(6); k > 1; k--)
                        {
                            var berry = joint + new Vector2(Bell(.008f), -Roll(.004f, .022f)) * scale;
                            canvas.Limb(new[] { joint, berry }, .0006f * scale, .0006f * scale, Green, .7f, draw);
                            canvas.Ball(berry, .0042f * scale, new Vector3(.3f, .018f, .012f) * Roll(.7f, 1.2f), .8f);
                        }
                    break;
            }
        }

        void Flower()
        {
            var grass = Take("Foliage006", Up, .09f, .8f, 0, 1, 2, 3, 7, 8);
            Vector3 stalk = Green * 1.5f;
            Sprite[] Toothed(float mean) => Part("dandelion_01", Up, mean, .85f, 40, 452, 305, 910)
                .Concat(Take("dandelion_01", Down, mean, .85f, 4)).Concat(Take("dandelion_01", Right, mean, .85f, 12)).ToArray();
            void Basal(Sprite[] leaves, int count, float metres, float spread, float narrow = 1)
            {
                for (int k = 0; k < count; k++)
                {
                    float depth = (k + .5f) / count, lean = Bell(spread);
                    canvas.Put(Pick(leaves), new Lay(At(Bell(.012f), 0), lean, metres * Roll(.6f, 1) * scale)
                    {
                        Mirror = draw.Next(2) == 0, Bend = lean * Roll(.3f, .9f), Narrow = narrow * Roll(.7f, 1), Tint = Tint(.14f) * (.68f + .32f * depth),
                        Tilt = new Vector2(lean * .4f, .2f), Open = .5f + .5f * depth, Shade = .3f
                    });
                }
            }
            // A stem with something on its end.
            void Bloom(int count, float low, float high, float lean, float thick, Action<Vector2, float> end)
            {
                for (int k = 0; k < count; k++)
                {
                    float way = count == 1 ? Bell(.1f) : (k - (count - 1) * .5f) / count * 2 * lean + Bell(.06f);
                    var run = Fit(At(Bell(.01f), 0), way, Roll(low, high), way * .4f, .02f);
                    Stem(run, thick, stalk);
                    end(run[10], Heading(run, 9));
                }
            }
            void Disc(Sprite[] from, Vector2 at, float angle, float metres, float narrow, Vector3 tint) =>
                canvas.Put(Pick(from), new Lay(at, angle, metres * scale) { Middle = true, Narrow = narrow, Tint = Tint(.06f) * tint, Through = .5f, Tilt = new Vector2(0, .35f) });
            switch (cell.Name)
            {
                case "dandelion":
                    Basal(Toothed(.07f), 11, .16f, .55f);
                    Bloom(4, .2f, .3f, .3f, .0022f, (at, a) => Disc(Take("dandelion_01", Up, .24f, 1f, 2, 3), at, a, .042f, .8f, Vector3.One));
                    break;
                case "celandine":
                    var hearts = Part("celandine_01", Up, .055f, .9f, 1540, 270, 420, 400);
                    for (int k = 0; k < 16; k++)
                    {
                        float way = Bell(.8f), depth = k / 16f;
                        var run = Run(At(Bell(.012f), 0), way, Roll(.06f, .15f), way * .4f, 10, .03f);
                        Stem(run, .0014f, stalk);
                        canvas.Put(hearts[0], new Lay(run[10], way, .042f * Roll(.7f, 1.1f) * scale)
                            { Middle = true, Mirror = draw.Next(2) == 0, Narrow = Roll(.75f, 1), Tint = Tint(.15f) * (.7f + .3f * depth), Open = .55f + .45f * depth });
                    }
                    Bloom(5, .13f, .22f, .4f, .0013f, (at, a) => Disc(Take("celandine_01", Up, .27f, 1f, 4, 5, 6), at, a, .034f, .85f, Vector3.One));
                    break;
                case "daisy":
                    Basal(Toothed(.07f), 7, .11f, .65f, .8f);
                    Basal(grass, 14, .3f, .4f);
                    Bloom(5, .28f, .44f, .26f, .0018f, (at, a) =>
                    {
                        Petals(Take("flower_heliophila", Up, .62f, .4f, 3), at, 15, .026f, .8f, Vector3.One);
                        Disc(Take("dandelion_01", Up, .24f, 1f, 2, 3), at, a, .018f, .8f, new Vector3(1, .9f, .7f));
                    });
                    break;
                case "thrift":
                    Basal(grass, 90, .1f, .95f, .8f);
                    Bloom(9, .15f, .24f, .5f, .0014f, (at, a) =>
                    {
                        var pink = Take("shrub_sorrel_01", new Vector2(-.3f, 1), .2f, .9f, 5);
                        for (int ring = 3; ring >= 1; ring--) Petals(pink, at + new Vector2(0, (3 - ring) * .001f * scale), 4 + 3 * ring, .0052f * ring, .85f, new Vector3(1, 1 - .05f * ring, 1.05f));
                    });
                    break;
                case "periwinkle":
                    var glossy = Take("periwinkle_plant", new Vector2(1, .75f), .055f, .85f, 17, 18);
                    for (int s = 0; s < 6; s++)
                    {
                        float way = (s - 2.5f) * .22f + Bell(.1f);
                        var run = Run(At(Bell(.01f), 0), way, Roll(.22f, .33f), way * .7f, 10, .05f);
                        Stem(run, .0016f, stalk);
                        for (int j = 2; j <= 10; j++)
                            foreach (int hand in new[] { -1, 1 }) Leaf(glossy, run[j], Heading(run, j) + hand * Roll(.8f, 1.2f), Roll(.028f, .042f), Roll(.3f, 1));
                        if (s % 2 == 0) continue;
                        Disc(Take("periwinkle_plant", Up, .17f, 1, new Vector3(.42f, .62f, 1.35f), 10, 15), run[Pick(new[] { 7, 8, 9 })], way, .036f, .9f, Vector3.One);
                    }
                    break;
                case "sorrel":
                    var clover = Take("shrub_sorrel_01", Up, .07f, .85f, 0, 1, 4);
                    for (int k = 0; k < 15; k++)
                    {
                        float way = Bell(.75f), depth = k / 15f;
                        var run = Run(At(Bell(.012f), 0), way, Roll(.06f, .16f), way * .5f, 10, .03f);
                        Stem(run, .0011f, stalk);
                        canvas.Put(Pick(clover), new Lay(run[10], Roll(0, 6.28f), .038f * Roll(.75f, 1.1f) * scale)
                            { Middle = true, Narrow = Roll(.7f, 1), Tint = Tint(.14f) * (.7f + .3f * depth), Open = .55f + .45f * depth, Tilt = new Vector2(Roll(-.2f, .2f), .3f) });
                    }
                    Bloom(3, .15f, .21f, .3f, .001f, (at, a) =>
                        Petals(Take("shrub_sorrel_01", new Vector2(-.3f, 1), .45f, .7f, 5), at, 5, .013f, .85f, Vector3.One));
                    break;
                case "nettle":
                    var stinging = Part("nettle_plant", Left, .06f, .9f, 60, 1535, 245, 290).Concat(Part("nettle_plant", Right, .06f, .9f, 1640, 1570, 345, 345))
                        .Concat(Part("nettle_plant", Up, .06f, .9f, 760, 1285, 440, 430)).ToArray();
                    for (int s = 0; s < 3; s++)
                    {
                        float way = (s - 1) * .2f;
                        var run = Run(At((s - 1) * .02f, 0), way, .62f - .06f * s, way * .3f, 10, .02f);
                        Stem(run, .0028f, stalk * .8f);
                        for (int j = 2; j <= 10; j++)
                            foreach (int hand in new[] { -1, 1 })
                                Leaf(stinging, run[j], Heading(run, j) + hand * Roll(.9f, 1.5f), (.12f - .0075f * j) * Roll(.85f, 1.05f), Roll(.3f, 1));
                    }
                    break;
                default:
                    Basal(Take("weed_plant_02", Left, .062f, .85f, 2, 4, 6, 8), 7, .3f, .6f);
                    Bloom(2, .45f, .55f, .14f, .003f, (at, a) =>
                    {
                        for (int k = 0; k < 7; k++)
                            Head(Take("Foliage002", Up, .1f, 1, new Vector3(1.5f, .8f, .45f), 0, 1), at - new Vector2(0, .035f * k * scale), a + (k % 2 * 2 - 1) * Roll(.1f, .5f), Roll(.1f, .16f), 1.8f, Vector3.One);
                    });
                    break;
            }
            canvas.Fade(root.Y, cell.Height * .16f * scale, .45f);
        }

        void Fallen()
        {
            var oak = Take("LeafSet012", Left, .13f, .85f);
            var scarlet = Take("LeafSet030", Left, .11f, .8f, 0, 1, 2, 3, 4, 5, 6, 8, 9, 13);
            var beech = Take("LeafSet011", Up, .11f, .85f, 0, 1, 2, 4, 5);
            var gold = Take("LeafSet008", Right, .16f, .7f, 0, 2, 5);
            var twigs = Take("searsia_lucida", Up, .1f, .7f, 9, 12, 13).Concat(Take("searsia_lucida", Right, .1f, .7f, 10)).ToArray();
            var needles = Take("PineNeedles001", Right, .12f, .8f);
            switch (cell.Name)
            {
                case "litter-oak": Litter(new[] { oak, oak, oak, scarlet, oak, scarlet, twigs }, new[] { .1f, .085f, .11f, .1f, .09f, .09f, .15f }, 170); break;
                case "litter-beech": Litter(new[] { beech, beech, beech, gold, beech, twigs }, new[] { .08f, .07f, .075f, .08f, .065f, .13f }, 230); break;
                case "litter-mixed": Litter(new[] { oak, beech, gold, scarlet, beech, twigs }, new[] { .1f, .08f, .08f, .1f, .07f, .18f }, 190); break;
                default: Litter(new[] { needles, needles, needles, needles, needles, needles, needles, needles, twigs }, new[] { .1f, .12f, .09f, .11f, .1f, .12f, .09f, .1f, .1f }, 420); break;
            }
        }
    }
}
