using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    // What no free scan covers: rope, a heap of net, an oar, a grapnel,
    // mushrooms and cockles. Each is built here in full detail from plain
    // curves and then takes the same road as a scan. Nothing is downloaded.
    static class Made
    {
        internal const string Mark = "made:";

        sealed class Bench
        {
            internal readonly List<Vector3> P = new(), N = new(); internal readonly List<Vector2> T = new(); internal readonly List<int> I = new(); internal readonly List<byte> Face = new();
            internal readonly List<Finish> Finishes = new();

            internal int Paint(Func<float, float, Vector3> colour, float rough, float metal = 0, int side = 256)
            {
                var rgb = new byte[side * side * 3];
                for (int y = 0; y < side; y++)
                    for (int x = 0; x < side; x++)
                    {
                        var c = colour((x + .5f) / side, (y + .5f) / side); int o = 3 * (y * side + x);
                        rgb[o] = Image.ToGamma(c.X); rgb[o + 1] = Image.ToGamma(c.Y); rgb[o + 2] = Image.ToGamma(c.Z);
                    }
                Finishes.Add(new Finish { Name = "made", Colour = new Image(side, side, rgb, false), Surface = new Image(1, 1, new[] { (byte)255, (byte)(rough * 255), (byte)(metal * 255) }, true) });
                return Finishes.Count - 1;
            }

            // A patch over the unit square. Its outside is Cross(du, dv).
            internal void Patch(int nu, int nv, Func<float, float, Vector3> at, int finish, Vector2 repeat)
            {
                int first = P.Count, wide = nu + 1;
                for (int v = 0; v <= nv; v++) for (int u = 0; u <= nu; u++) { P.Add(at(u / (float)nu, v / (float)nv)); T.Add(new Vector2(u / (float)nu, v / (float)nv) * repeat); N.Add(default); }
                for (int v = 0; v < nv; v++)
                    for (int u = 0; u < nu; u++)
                    {
                        int a = first + v * wide + u, b = a + 1, c = a + wide, d = c + 1;
                        foreach (var (i, j, k) in new[] { (a, b, c), (b, d, c) })
                        {
                            var n = Vector3.Cross(P[j] - P[i], P[k] - P[i]);
                            if (n.LengthSquared() < 1e-22f) continue;
                            I.Add(i); I.Add(j); I.Add(k); Face.Add((byte)finish); N[i] += n; N[j] += n; N[k] += n;
                        }
                    }
                // Close the seam of a patch that meets itself.
                for (int v = 0; v <= nv; v++)
                {
                    int a = first + v * wide, b = a + nu;
                    if (Vector3.DistanceSquared(P[a], P[b]) < 1e-12f) { P[b] = P[a]; N[a] = N[b] = N[a] + N[b]; }
                }
                for (int i = first; i < P.Count; i++) N[i] = N[i].LengthSquared() > 1e-24f ? Vector3.Normalize(N[i]) : Vector3.UnitY;
            }

            // A tube along a curve. The frame is carried along, so it never flips.
            internal void Tube(int length, int round, Func<float, Vector3> line, Func<float, float> reach, int finish, Vector2 repeat, Func<float, float, Vector2> bend = null)
            {
                var p = Enumerable.Range(0, length + 1).Select(i => line(i / (float)length)).ToArray();
                var side = new Vector3[length + 1]; var up = new Vector3[length + 1];
                for (int i = 0; i <= length; i++)
                {
                    var ahead = Vector3.Normalize(p[Math.Min(length, i + 1)] - p[Math.Max(0, i - 1)]);
                    var s = i > 0 ? side[i - 1] : MathF.Abs(ahead.Y) < .9f ? Vector3.UnitY : Vector3.UnitX;
                    side[i] = Vector3.Normalize(s - ahead * Vector3.Dot(s, ahead)); up[i] = Vector3.Cross(ahead, side[i]);
                }
                Patch(round, length, (u, v) =>
                {
                    int i = (int)MathF.Round(v * length); float a = u * 2 * MathF.PI, r = reach(v);
                    var q = bend?.Invoke(a, v) ?? new Vector2(MathF.Cos(a), MathF.Sin(a));
                    return p[i] + (side[i] * q.X + up[i] * q.Y) * r;
                }, finish, repeat);
            }

            internal Model Done()
            {
                // A pole where every meridian ends must be one point, not many near ones.
                static Vector3 Even(Vector3 v) => new Vector3(MathF.Round(v.X * 1e6f), MathF.Round(v.Y * 1e6f), MathF.Round(v.Z * 1e6f)) / 1e6f;
                var m = new Model { P = P.Select(Even).ToArray(), N = N.ToArray(), T = T.ToArray(), I = I.ToArray(), Face = Face.ToArray() };
                m.Finishes.AddRange(Finishes); m.Nodes.Add(("made", 0, Face.Count));
                return m;
            }
            internal Shape Bare() => Shape.Of(Done());
        }

        static float Noise(float x, float y, int seed)
        {
            int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float u = x - i, v = y - j;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            float H(int a, int b) => Studio.Hash((uint)(a * 73856093 ^ b * 19349663 ^ seed * 83492791) * 2654435761u);
            return (H(i, j) * (1 - u) + H(i + 1, j) * u) * (1 - v) + (H(i, j + 1) * (1 - u) + H(i + 1, j + 1) * u) * v;
        }
        static Vector3 Mix(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, Math.Clamp(t, 0, 1));

        internal static Model Of(string name, out Shape low)
        {
            low = null;
            switch (name)
            {
                case "rope": return Rope(out low);
                case "net": return Net(out low);
                case "oar": return Oar();
                case "grapnel": return Grapnel();
                case "mushrooms-brown": return Mushrooms(5, new Vector3(.23f, .115f, .05f), new Vector3(.46f, .31f, .17f), 3);
                case "mushrooms-pale": return Mushrooms(7, new Vector3(.55f, .47f, .34f), new Vector3(.62f, .58f, .48f), 11);
                case "cockles": return Cockles();
                case "stone-1": return Stone(1, new Vector3(.17f, .165f, .16f), new Vector3(.30f, .295f, .285f), new Vector3(1, .52f, .74f));
                case "stone-2": return Stone(2, new Vector3(.12f, .125f, .13f), new Vector3(.21f, .215f, .22f), new Vector3(1, .40f, .66f));
                case "stone-3": return Stone(3, new Vector3(.24f, .21f, .175f), new Vector3(.38f, .345f, .30f), new Vector3(1, .62f, .86f));
                default: throw new ArgumentException(name);
            }
        }

        static float Noise3(Vector3 p, int seed) =>
            (Noise(p.X + 7.1f, p.Y - 3.3f, seed) + Noise(p.Y + 2.7f, p.Z + 9.2f, seed + 1) + Noise(p.Z - 5.4f, p.X + 1.8f, seed + 2)) / 3;

        // A cobble a river has rounded: a little uneven, speckled, one pale vein.
        static Model Stone(int seed, Vector3 dark, Vector3 light, Vector3 shape)
        {
            var bench = new Bench();
            static Vector3 Ball(float u, float v)
            {
                float a = u * 2 * MathF.PI, b = v * MathF.PI;
                return new Vector3(MathF.Sin(b) * MathF.Cos(a), -MathF.Cos(b), MathF.Sin(b) * MathF.Sin(a));
            }
            var across = Vector3.Normalize(new Vector3(.4f, 1, .55f - .3f * seed));
            int paint = bench.Paint((u, v) =>
            {
                var d = Ball(u, v);
                float broad = Noise3(d * 2.2f, seed), grain = Noise3(d * 34, seed + 10), fine = Noise3(d * 80, seed + 20);
                var c = Mix(dark, light, .1f + .75f * broad + .5f * (grain - .5f) + .6f * (fine - .5f));
                float vein = MathF.Abs(Vector3.Dot(d, across) - .22f + .10f * (Noise3(d * 3.5f, seed + 30) - .5f));
                return Mix(c, light * 1.5f, (1 - vein / .035f) * .7f);
            }, .62f, 0, 512);
            const float half = .17f;
            bench.Patch(220, 120, (u, v) =>
            {
                var d = Ball(u, v);
                float r = 1 + .30f * (Noise3(d * 1.3f, seed + 40) - .5f) + .10f * (Noise3(d * 3.4f, seed + 50) - .5f) + .012f * (Noise3(d * 26, seed + 60) - .5f);
                // Flattened a little more than an ellipsoid, as cobbles are.
                var p = new Vector3(MathF.Sign(d.X) * MathF.Pow(MathF.Abs(d.X), .9f), MathF.Sign(d.Y) * MathF.Pow(MathF.Abs(d.Y), .85f), MathF.Sign(d.Z) * MathF.Pow(MathF.Abs(d.Z), .9f));
                return p * shape * (half * r);
            }, paint, Vector2.One);
            return bench.Done();
        }

        // Three strands laid together, coiled flat with a loose tail.
        static Model Rope(out Shape low)
        {
            const float r = .013f, turns = 6.4f;
            static Vector3 Line(float t)
            {
                // Down one layer and up the next, then away over the floor.
                float along = t * turns, a = along * 2 * MathF.PI, tail = MathF.Max(0, along - 5.6f) / .8f;
                float layer = along < 3 ? 0 : 1, place = layer == 0 ? along : 6 - along;
                float reach = .115f + place * r * 2.05f + .006f * MathF.Sin(a * .37f + 1) + tail * tail * .16f;
                float lift = r + r * 1.8f * Math.Clamp((along - 2.7f) / .5f, 0, 1) * Math.Clamp(1 - tail * 3, 0, 1);
                return new Vector3(MathF.Cos(a) * reach, lift, MathF.Sin(a) * reach);
            }
            var bench = new Bench();
            int fibre = bench.Paint((u, v) => Mix(new Vector3(.20f, .135f, .07f), new Vector3(.47f, .36f, .22f), .25f + .8f * Noise(u * 40, v * 9, 5) * (.5f + .5f * Noise(u * 7, v * 60, 9))), .88f);
            const int steps = 2600;
            for (int s = 0; s < 3; s++)
            {
                float start = s * 2 * MathF.PI / 3;
                bench.Tube(steps, 8, Line, _ => r, fibre, new Vector2(1, 90), (a, t) =>
                {
                    float w = start + t * turns * 26;
                    return new Vector2(MathF.Cos(w), MathF.Sin(w)) * .5f + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (.52f + .03f * Noise(a * 6, t * 900, s));
                });
            }
            var plain = new Bench(); plain.Finishes.Add(null);
            plain.Tube(88, 5, Line, _ => r * 1.04f, 0, Vector2.One);
            low = plain.Bare();
            return bench.Done();
        }

        // Bundled net thrown down in loops, with cork floats. The near level is
        // the skin over the heap, and everything finer is painted.
        static Model Net(out Shape low)
        {
            var bench = new Bench();
            Vector3 dark = new(.018f, .03f, .026f), cord = new(.10f, .165f, .135f), pale = new(.19f, .24f, .19f);
            int twine = bench.Paint((u, v) =>
            {
                // Diamonds of cord over the shade between them.
                float a = u * 10 + v * 10, b = u * 10 - v * 10;
                float near = MathF.Min(MathF.Abs(a - MathF.Round(a)), MathF.Abs(b - MathF.Round(b)));
                float knot = MathF.Abs(a - MathF.Round(a)) + MathF.Abs(b - MathF.Round(b));
                var c = Mix(cord, pale, Noise(u * 30, v * 30, 2) * .9f + (knot < .22f ? .5f : 0));
                return Mix(c, dark, (near - .10f) / .07f);
            }, .82f, 0, 512);
            int cork = bench.Paint((u, v) => Mix(new Vector3(.17f, .085f, .035f), new Vector3(.40f, .235f, .12f), Noise(u * 24, v * 24, 8)), .8f);
            const float wide = .62f, tall = .34f;
            static float Heap(float x, float z) => tall * MathF.Pow(MathF.Max(0, 1 - (x * x / (wide * wide) + z * z / (.48f * .48f))), .7f);
            for (int k = 0; k < 64; k++)
            {
                float H(int i) => Studio.Hash((uint)(k * 977 + i * 131) * 2654435761u);
                float a0 = H(0) * 6.283f, off = MathF.Sqrt(H(1)) * .62f, reach = .10f + .16f * H(2), squash = .45f + .5f * H(3), turn = H(4) * 6.283f, depth = MathF.Pow(H(5), .55f), thick = .017f + .020f * H(6);
                var mid = new Vector2(MathF.Cos(a0) * off * wide, MathF.Sin(a0) * off * .48f);
                bench.Tube(150, 12, t =>
                {
                    float a = t * 2 * MathF.PI * .93f, w = reach * (1 + .25f * MathF.Sin(a * 3 + H(7) * 6) + .12f * MathF.Sin(a * 7 + H(8) * 6));
                    var q = new Vector2(MathF.Cos(a) * w, MathF.Sin(a) * w * squash);
                    q = mid + new Vector2(q.X * MathF.Cos(turn) - q.Y * MathF.Sin(turn), q.X * MathF.Sin(turn) + q.Y * MathF.Cos(turn));
                    return new Vector3(q.X, MathF.Max(thick * .7f, Heap(q.X, q.Y) * depth) + .012f * MathF.Sin(a * 5 + k), q.Y);
                }, t => thick * (.75f + .35f * MathF.Sin(t * 23 + k) * .5f + .2f * Noise(t * 40, k, 1)), twine, new Vector2(1, 9));
            }
            for (int k = 0; k < 9; k++)
            {
                float H(int i) => Studio.Hash((uint)(k * 313 + i * 71 + 5000) * 2654435761u);
                float a0 = k * 2.399f, off = .25f + .5f * H(1); var at = new Vector2(MathF.Cos(a0) * off * wide, MathF.Sin(a0) * off * .48f);
                float y = Heap(at.X, at.Y) + .012f; var lean = Vector3.Normalize(new Vector3(H(2) - .5f, .35f + H(3) * .4f, H(4) - .5f));
                var from = new Vector3(at.X, y, at.Y);
                bench.Tube(24, 20, t => from + lean * (t - .5f) * .055f, t => .043f * MathF.Sqrt(MathF.Max(.02f, 1 - MathF.Pow(MathF.Abs(2 * t - 1), 5))), cork, new Vector2(1, .4f));
            }
            var model = bench.Done();
            // Drape a grid over the heap.
            var tree = new Tree(model.P, model.I);
            const int n = 21; var skin = new Bench(); skin.Finishes.Add(null);
            skin.Patch(n, n, (u, v) =>
            {
                // Rings inside a square keep the rim round.
                float x = u * 2 - 1, z = 1 - v * 2, most = MathF.Max(MathF.Abs(x), MathF.Abs(z)), size = MathF.Sqrt(x * x + z * z);
                if (size > 0) { x *= most / size; z *= most / size; }
                var at = new Vector3(x * (wide + .05f), 1, z * .53f); float top = 0; int hits = 0;
                for (int k = 0; k < 9; k++)
                    if (tree.Cast(at + new Vector3((k % 3 - 1) * .018f, 0, (k / 3 - 1) * .018f), -Vector3.UnitY, 1, out var hit)) { top += 1 - hit.Distance; hits++; }
                return new Vector3(at.X, most > .999f ? -.02f : hits == 0 ? 0 : top / 9, at.Z);
            }, 0, Vector2.One);
            low = skin.Bare();
            return model;
        }

        static Vector3 Wood(float u, float v, Vector3 dark, Vector3 light)
        {
            float grain = Noise(u * 26 + 2 * Noise(u * 3, v * 5, 4), v * 3, 1) * .6f + Noise(u * 90, v * 8, 2) * .4f;
            return Mix(dark, light, grain);
        }

        // Two and a half metres of ash with a worn leather collar.
        static Model Oar()
        {
            var bench = new Bench();
            int wood = bench.Paint((u, v) => Wood(u, v * 3, new Vector3(.17f, .11f, .06f), new Vector3(.43f, .31f, .185f)), .66f);
            int hide = bench.Paint((u, v) => Mix(new Vector3(.035f, .02f, .012f), new Vector3(.11f, .06f, .032f), Noise(u * 20, v * 20, 3)), .6f);
            const float length = 2.55f;
            // Along x. Grip, loom, then a blade that widens and thins.
            bench.Tube(160, 24, t => new Vector3((t - .5f) * length, .026f, 0), t => 1, wood, new Vector2(1, 1), (a, t) =>
            {
                float x = t * length, blade = Smooth(1.72f, 2.0f, x), grip = 1 - Smooth(.12f, .16f, x), end = MathF.Sqrt(MathF.Max(1e-4f, 1 - MathF.Pow(MathF.Max(0, 1 - (length - x) / .05f), 2))) * MathF.Sqrt(MathF.Max(1e-4f, 1 - MathF.Pow(MathF.Max(0, 1 - x / .012f), 2)));
                float round = .0255f - .0075f * grip - .005f * Smooth(1.0f, 1.8f, x);
                float across = round + (.066f + .008f * Smooth(2.0f, 2.5f, x) - round) * blade, thick = round + (.0065f + .006f * MathF.Exp(-MathF.Pow(MathF.Cos(a) * across / .012f, 2)) - round) * blade;
                return new Vector2(MathF.Sin(a) * thick, MathF.Cos(a) * across) * end;
            });
            bench.Tube(40, 32, t => new Vector3(-length / 2 + .72f + t * .26f, .026f, 0), t => .0285f + .0012f * MathF.Sin(t * 60) + .001f * Noise(t * 30, 0, 6), hide, new Vector2(1, 2));
            return bench.Done();
        }
        static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

        // Four claws, a shank and a ring of wrought iron, lying on its side.
        static Model Grapnel()
        {
            var bench = new Bench();
            int iron = bench.Paint((u, v) => Mix(new Vector3(.045f, .04f, .037f), new Vector3(.21f, .085f, .035f), MathF.Pow(Noise(u * 14, v * 14, 1) * .6f + Noise(u * 50, v * 50, 2) * .4f, 1.6f)), .78f, .15f);
            Vector3 Lay(Vector3 v) => Vector3.Transform(v, Matrix4x4.CreateRotationY(.785f) * Matrix4x4.CreateRotationZ(-1.22f)) + new Vector3(-.2f, .105f, 0);
            bench.Tube(60, 16, t => Lay(new Vector3(0, t * .46f, 0)), t => .0135f + .005f * MathF.Exp(-t * 14) + .0008f * Noise(t * 40, 1, 3), iron, new Vector2(1, 4));
            for (int k = 0; k < 4; k++)
            {
                float a = k * MathF.PI / 2; var d = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                bench.Tube(60, 12, t => { float b = t * 2.35f; return Lay(d * (.115f * (1 - MathF.Cos(b)) * .82f) + Vector3.UnitY * (.02f - .06f * MathF.Sin(b) + .15f * MathF.Max(0, t - .45f))); },
                    t => (.0115f + .010f * MathF.Exp(-MathF.Pow((t - .86f) / .09f, 2))) * MathF.Sqrt(MathF.Max(.02f, 1 - MathF.Pow(t, 14))), iron, new Vector2(1, 2));
            }
            bench.Tube(64, 10, t => { float b = t * 2 * MathF.PI; return Lay(new Vector3(.034f * MathF.Cos(b), .47f + .034f * MathF.Sin(b), 0)); }, _ => .006f, iron, new Vector2(1, 2));
            return bench.Done();
        }

        static Model Mushrooms(int count, Vector3 dark, Vector3 light, int seed)
        {
            var bench = new Bench();
            int cap = bench.Paint((u, v) => Mix(dark, light, MathF.Pow(v, 1.4f) * .75f + .4f * (Noise(u * 40, v * 6, seed) - .5f) + .3f * (Noise(u * 12, v * 12, seed + 1) - .4f)), .52f);
            int gill = bench.Paint((u, v) => Mix(light * .55f, light * 1.1f, .5f + .5f * MathF.Cos(u * 2 * MathF.PI * 40)), .8f, 0, 512);
            int stem = bench.Paint((u, v) => Mix(light * .7f, new Vector3(.62f, .56f, .45f), Noise(u * 30, v * 4, seed + 2)), .75f);
            for (int k = 0; k < count; k++)
            {
                float H(int i) => Studio.Hash((uint)(k * 911 + i * 57 + seed * 7001) * 2654435761u);
                float a0 = k * 2.399f, off = k == 0 ? 0 : .028f + .012f * k, size = k == 0 ? .047f : .018f + .022f * H(1), tall = size * (1.5f + .6f * H(2));
                var root = new Vector3(MathF.Cos(a0) * off, 0, MathF.Sin(a0) * off); var lean = root * .35f + new Vector3(H(3) - .5f, 0, H(4) - .5f) * .02f;
                var top = root + lean + Vector3.UnitY * tall; var axis = Vector3.Normalize(new Vector3(lean.X, tall * 1.6f, lean.Z));
                var side = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitX)); var front = Vector3.Cross(side, axis);
                Vector3 Around(float u, float reach, float up) => top + (side * MathF.Cos(u * 2 * MathF.PI) + front * MathF.Sin(u * 2 * MathF.PI)) * reach + axis * up;
                float dome = .42f + .3f * H(5);
                float Edge(float u) => 1 + .07f * (Noise(u * 6, k, seed) + Noise((u - 1) * 6, k, seed) - 1);
                bench.Tube(24, 14, t => root + lean * t * t + Vector3.UnitY * (t * tall * 1.02f - .008f), t => size * (.24f - .07f * t + .10f * MathF.Exp(-t * 6)), stem, new Vector2(1, 1));
                // The cap from its crown to the rim, then the gills back to the stem.
                bench.Patch(48, 24, (u, v) => { float b = (1 - v) * MathF.PI * .53f; float w = 1 - u; return Around(w, size * MathF.Sin(MathF.PI * .53f - b) * Edge(w), size * dome * (MathF.Cos(MathF.PI * .53f - b) + .05f)); }, cap, Vector2.One);
                bench.Patch(240, 6, (u, v) => { float w = 1 - u, cut = 1 - .05f * v * (1 - v) * 4 * (MathF.Cos(w * 2 * MathF.PI * 40) > 0 ? 1 : 0); return Around(w, size * (1 - .8f * v) * .995f * Edge(w) * 1, size * (dome * (-.045f) + .13f * v) * (2 - cut)); }, gill, Vector2.One);
            }
            return bench.Done();
        }

        // A few empty cockles, ribbed halves, one on its back.
        static Model Cockles()
        {
            var bench = new Bench();
            for (int k = 0; k < 5; k++)
            {
                float H(int i) => Studio.Hash((uint)(k * 577 + i * 37 + 91) * 2654435761u);
                var tint = Mix(new Vector3(.60f, .52f, .41f), new Vector3(.50f, .30f, .18f), H(0));
                int paint = bench.Paint((u, v) => Mix(tint, tint * .55f, .45f * (.5f + .5f * MathF.Sin(v * 30 + 3 * Noise(v * 6, u, k))) + .5f * Noise(u * 22, v * 22, k)) * (.7f + .3f * v), .55f);
                float size = .017f + .009f * H(1); bool back = k == 3;
                var turn = Matrix4x4.CreateRotationX((back ? MathF.PI : 0) + (H(3) - .5f) * .5f) * Matrix4x4.CreateRotationY(H(2) * 6.283f) *
                    Matrix4x4.CreateTranslation(MathF.Cos(k * 2.4f) * .034f * MathF.Sqrt(k), back ? size * .55f : .001f, MathF.Sin(k * 2.4f) * .034f * MathF.Sqrt(k));
                Vector3 Skin(float u, float v, float grow)
                {
                    // A fan of ribs from the beak, domed like a cap.
                    float a = (u - .5f) * MathF.PI * 1.25f, rib = 1 + .035f * MathF.Cos(u * 2 * MathF.PI * 22), r = MathF.Sin(v * MathF.PI / 2);
                    float w = size * grow * (1.02f - .13f * MathF.Abs(MathF.Sin(a)));
                    return Vector3.Transform(new Vector3(MathF.Sin(a) * r * w * 1.05f, size * grow * .68f * MathF.Cos(v * MathF.PI / 2) * MathF.Pow(MathF.Max(0, v), .3f) * rib + size * .02f, (MathF.Cos(a) * r - .35f) * w), turn);
                }
                bench.Patch(176, 28, (u, v) => Skin(1 - u, v, 1), paint, Vector2.One);
                bench.Patch(176, 28, (u, v) => Skin(u, v, .93f), paint, Vector2.One);
            }
            return bench.Done();
        }
    }
}
