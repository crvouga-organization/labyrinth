using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Scanning
{
    enum Way { Solid, Plant, Crown }

    // How one published model becomes one part of the pack.
    sealed record Recipe(string Name, string Kind, string Asset, Way Way, int[] Triangles, int Width, int Height)
    {
        internal string Node;                // part of a set; null takes everything
        internal float Turn, Tilt, Roll;     // degrees, about Y, then X, then Z
        internal float Scale = 1;
        internal int Wrap;                   // cells of a skin for the far levels of a thing in many pieces
        internal int Skin;                   // the same skin for the near level too
        internal int Turned;                 // sides of a body of revolution, for vessels made of staves
        internal string Loose;               // nodes kept apart from that body, such as a handle
        internal bool Rest;                  // roll to where its middle lies lowest
        internal float Sink = .12f;          // share of the height that lies under the ground
        internal float Trim = 1;             // keep this share of the sunk part; 1 keeps all
        internal float Rim;                  // metres that hoops stand out; what they cover is never painted
        internal float Shade = .35f;         // how far occlusion looks, as a share of the size
        internal float Spread = .6f;         // least cosine between a chart and its faces
        internal Vector3 Gain = Vector3.One; // colour grade, linear
        internal float Saturation = 1;
        internal float Wind;                 // response at the tip
        internal string Foliage;             // a finish that counts as leaves though it has no cutout
    }

    sealed class Part
    {
        internal Recipe Recipe;
        internal readonly List<Level> Levels = new();
        internal readonly List<int> Paint = new();               // which canvas each level reads
        internal readonly List<Canvas> Canvases = new();
        internal Vector3 Min, Max;
        internal float Radius;                                    // footprint where it meets the ground
        internal string Log = "";
    }

    static class Build
    {
        internal static Part Make(string cache, Recipe r)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Shape low = null;
            var model = r.Asset.StartsWith(Made.Mark, StringComparison.Ordinal) ? Made.Of(r.Asset[Made.Mark.Length..], out low) : Model.Load(cache, r.Asset);
            var faces = r.Node == null ? Enumerable.Range(0, model.Triangles)
                : model.Nodes.Where(n => r.Node.Split('+').Any(k => n.Name.EndsWith(k, StringComparison.Ordinal))).SelectMany(n => Enumerable.Range(n.First, n.Count));
            float rad = MathF.PI / 180;
            var turn = Matrix4x4.CreateScale(r.Scale) * Matrix4x4.CreateRotationY(r.Turn * rad) * Matrix4x4.CreateRotationX(r.Tilt * rad) * Matrix4x4.CreateRotationZ(r.Roll * rad);
            var whole = model.Take(faces, turn);
            if (r.Rest)
            {
                var lie = Lie(whole);
                turn *= lie; whole = whole.Take(Enumerable.Range(0, whole.Triangles), lie);
            }
            if (whole.Triangles == 0) throw new InvalidOperationException("No triangles for " + r.Name);
            var (lo, hi) = whole.Box();
            float ground = lo.Y + r.Sink * (hi.Y - lo.Y);
            var shift = Matrix4x4.CreateTranslation(-(lo.X + hi.X) / 2, -ground, -(lo.Z + hi.Z) / 2);
            float floor = lo.Y + (1 - r.Trim) * (ground - lo.Y);
            var kept = Enumerable.Range(0, whole.Triangles).Where(f => r.Trim >= 1 ||
                MathF.Max(whole.P[whole.I[3 * f]].Y, MathF.Max(whole.P[whole.I[3 * f + 1]].Y, whole.P[whole.I[3 * f + 2]].Y)) > floor);
            whole = whole.Take(kept, shift);
            if (low != null) low.P = low.P.Select(p => Vector3.Transform(p, turn * shift)).ToArray();
            var part = new Part { Recipe = r };
            var source = new Source(whole);
            if (r.Turned > 0)
            {
                bool Apart(string node) => r.Loose != null && r.Loose.Split('+').Any(k => node.EndsWith(k, StringComparison.Ordinal));
                Model Some(bool apart) => model.Take(model.Nodes.Where(n => (r.Node == null || n.Name.EndsWith(r.Node, StringComparison.Ordinal)) && Apart(n.Name) == apart).SelectMany(n => Enumerable.Range(n.First, n.Count)), turn * shift);
                var body = Some(false);
                low = Turned.Body(body, new Source(body), r.Turned);
                if (r.Loose != null) low = Turned.Add(low, Simplify.To(Shape.Of(Some(true)), Math.Max(24, r.Triangles[0] - low.Triangles), out _));
            }
            (lo, hi) = whole.Box();
            float size = (hi - lo).Length();
            if (r.Way == Way.Solid) Solid(part, whole, source, size, low);
            else if (r.Way == Way.Crown) Crown.Make(part, whole, source);
            else Plants.Make(part, whole);
            Measure(part);
            Pages.Round(part);
            part.Log = $"{r.Name,-18} {whole.Triangles,8} -> {string.Join('/', part.Levels.Select(l => l.Triangles)),-14} vertices {string.Join('/', part.Levels.Select(l => l.P.Length)),-14} " +
                $"error {string.Join('/', part.Levels.Select(l => (l.Error * 1000).ToString("0.0")))} mm, {clock.ElapsedMilliseconds / 1000f:0.0} s{part.Log}";
            return part;
        }

        // Something dropped comes to rest with its middle as low as it will go.
        static Matrix4x4 Lie(Model m)
        {
            var some = m.P.Where((_, i) => i % Math.Max(1, m.P.Length / 4000) == 0).ToArray();
            Vector3 mid = default; float area = 0;
            for (int f = 0; f < m.I.Length; f += 3)
            {
                Vector3 a = m.P[m.I[f]], b = m.P[m.I[f + 1]], c = m.P[m.I[f + 2]]; float w = Vector3.Cross(b - a, c - a).Length();
                mid += (a + b + c) / 3 * w; area += w;
            }
            mid /= area;
            (float X, float Z) best = default; float least = float.MaxValue;
            foreach (float step in new[] { 8f, 2f, .5f })
            {
                var around = best;
                for (int i = -5; i <= 5; i++)
                    for (int j = -5; j <= 5; j++)
                    {
                        (float X, float Z) at = (around.X + i * step, around.Z + j * step);
                        // Only the second row of the turn decides a height.
                        var q = Matrix4x4.CreateRotationX(at.X * MathF.PI / 180) * Matrix4x4.CreateRotationZ(at.Z * MathF.PI / 180);
                        var up = new Vector3(q.M12, q.M22, q.M32);
                        float height = Vector3.Dot(mid, up) - some.Min(p => Vector3.Dot(p, up));
                        if (height < least) { least = height; best = at; }
                    }
            }
            return Matrix4x4.CreateRotationX(best.X * MathF.PI / 180) * Matrix4x4.CreateRotationZ(best.Z * MathF.PI / 180);
        }

        static void Solid(Part part, Model whole, Source source, float size, Shape low)
        {
            var r = part.Recipe;
            var bare = Shape.Of(whole);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string Lap(string what) { string t = $" {what} {clock.ElapsedMilliseconds}"; clock.Restart(); return t; }
            float error = 0;
            if (r.Skin > 0) low = Simplify.To(Wrap.Of(whole, source, r.Skin), r.Triangles[0], out error);
            var full = low ?? Simplify.To(bare, r.Triangles[0], out error);
            string laps = Lap("simplify");
            var first = Unwrap.Fit(full, r.Width, r.Height, 2, r.Spread, out float density, out int pieces);
            first.Error = error;
            laps += Lap("unwrap");
            part.Log += $", {density:0} texels/m in {pieces} charts";
            void Paints(Level l, int w, int h)
            {
                part.Canvases.Add(Grade(Projected(source, l, w, h, size, r), r));
            }
            Paints(first, r.Width, r.Height);
            laps += Lap("paint");
            part.Levels.Add(first); part.Paint.Add(0);
            Shape skin = null;
            for (int i = 1; i < r.Triangles.Length; i++)
            {
                bool two = r.Triangles.Length == 2;
                if (i == 1 && !two && r.Wrap == 0)
                {
                    part.Levels.Add(Reduce.To(first, r.Triangles[1])); part.Paint.Add(0);
                    continue;
                }
                // The coarsest level gets a small painting of its own, so it
                // is not held back by seams and never reads a neighbour's texel.
                var coarse = Simplify.To(r.Wrap > 0 ? skin ??= Wrap.Of(whole, source, r.Wrap) : full, r.Triangles[i], out float more);
                int share = two || i == 1 ? 2 : 4, w = Math.Max(32, r.Width / share), h = Math.Max(32, r.Height / share);
                var last = Unwrap.Fit(coarse, w, h, 1, MathF.Min(r.Spread, .4f), out _, out _);
                last.Error = error + more;
                Paints(last, w, h);
                part.Levels.Add(last); part.Paint.Add(part.Canvases.Count - 1);
            }
            // The middle level is a pick of the first, the far one a pick of the
            // scan. Report the far one no closer than the one before it.
            for (int i = 1; i < part.Levels.Count; i++) part.Levels[i].Error = MathF.Max(part.Levels[i].Error, part.Levels[i - 1].Error);
            laps += Lap("levels");
            foreach (var l in part.Levels) Occlude(source, l, size);
            // A scan has normals of its own to bear witness. An open sheet such
            // as a cliff may well see more sky from its back. What is made here
            // is whole, and only the sky can tell.
            bool made = r.Asset.StartsWith(Made.Mark, StringComparison.Ordinal);
            float behind = Behind(first, size), published = Published(whole);
            if (made ? behind > .04f : published > .1f) throw new InvalidOperationException($"{r.Name} is inside out: {100 * behind:0}% sees more sky behind, {100 * published:0}% faces away from the published normals");
            part.Log += ", turned " + string.Join('/', part.Levels.Select(l => (100 * Astray(source, l, size)).ToString("0.0"))) + $"%, behind {100 * behind:0.0}%, published {100 * published:0.0}%, normals " + string.Join('/', part.Levels.Select(l => Agree(l).ToString("0.00")));
            part.Log += " (" + laps + Lap("open") + " ms)";
        }

        // Share of a level that has no surface of the scan facing its way
        // nearby. Says whether a face turned over, whatever its normals claim.
        static float Astray(Source source, Level l, float size)
        {
            float lost = 0, all = 0;
            for (int f = 0; f < l.I.Length; f += 3)
            {
                Vector3 a = l.P[l.I[f]], b = l.P[l.I[f + 1]], c = l.P[l.I[f + 2]], n = Vector3.Cross(b - a, c - a);
                float area = n.Length();
                if (area < 1e-14f) continue;
                n /= area; all += area;
                if (!source.Tree.Nearest((a + b + c) / 3, .03f * size, t => Vector3.Dot(source.Facing[t], n) > 0, out _)) lost += area;
            }
            return lost / MathF.Max(all, 1e-20f);
        }

        // Share of a level in pieces that see more sky from behind than from in
        // front. Drawn from one side only, such a piece shows its inside. A
        // piece turns as a whole: a crevice in an open scan is no evidence.
        static float Behind(Level l, float size)
        {
            var tree = new Tree(l.P, l.I);
            var weld = Model.Weld(l.P, out int count);
            var root = Enumerable.Range(0, count).ToArray();
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int c = 0; c < l.I.Length; c++)
            {
                int a = Find(weld[l.I[c]]), b = Find(weld[l.I[c / 3 * 3]]);
                if (a != b) root[Math.Max(a, b)] = Math.Min(a, b);
            }
            var wrong = new float[count]; var all = new float[count];
            for (int f = 0; f < l.Triangles; f++)
            {
                Vector3 a = l.P[l.I[3 * f]], b = l.P[l.I[3 * f + 1]], c = l.P[l.I[3 * f + 2]], n = Vector3.Cross(b - a, c - a), mid = (a + b + c) / 3;
                float area = n.Length();
                if (area < 1e-14f) continue;
                int piece = Find(weld[l.I[3 * f]]), balance = 0;
                n /= area; all[piece] += area;
                for (int i = 0; i < 24; i++)
                {
                    var d = Studio.Dome(n, (i + .5f) / 24, i * .618033989f % 1);
                    if (!tree.Cast(mid + n * size * 1e-4f, d, size, out _, null, true)) balance++;
                    if (!tree.Cast(mid - n * size * 1e-4f, -d, size, out _, null, true)) balance--;
                }
                if (balance < 0) wrong[piece] += area;
            }
            return Enumerable.Range(0, count).Where(i => wrong[i] > .5f * all[i]).Sum(i => all[i]) / MathF.Max(all.Sum(), 1e-20f);
        }

        // Share of the published faces that turn away from their published
        // normals. The one witness here that owes nothing to this tool.
        static float Published(Model m)
        {
            float wrong = 0, all = 0;
            for (int f = 0; f < m.I.Length; f += 3)
            {
                int a = m.I[f], b = m.I[f + 1], c = m.I[f + 2];
                var n = Vector3.Cross(m.P[b] - m.P[a], m.P[c] - m.P[a]);
                all += n.Length();
                if (Vector3.Dot(n, m.N[a] + m.N[b] + m.N[c]) < 0) wrong += n.Length();
            }
            return wrong / MathF.Max(all, 1e-20f);
        }

        // Mean cosine between faces and their first normals, the way the
        // ingredient tool inspects the pack.
        static float Agree(Level l)
        {
            float agree = 0, all = 0;
            for (int f = 0; f < l.I.Length; f += 3)
            {
                var n = Vector3.Cross(l.P[l.I[f + 1]] - l.P[l.I[f]], l.P[l.I[f + 2]] - l.P[l.I[f]]);
                agree += Vector3.Dot(n, l.N[l.I[f]]); all += n.Length();
            }
            return agree / MathF.Max(all, 1e-20f);
        }

        static Canvas Projected(Source source, Level l, int w, int h, float size, Recipe r) =>
            Paint.Project(source, l, w, h, MathF.Max(size * .02f, l.Error * 6), r.Shade * size, r.Rim);

        static Canvas Grade(Canvas c, Recipe r)
        {
            for (int i = 0; i < c.Colour.Length; i++)
            {
                var v = c.Colour[i];
                float grey = Vector3.Dot(v, new Vector3(.2126f, .7152f, .0722f));
                c.Colour[i] = Vector3.Max(Vector3.Zero, Vector3.Lerp(new Vector3(grey), v, r.Saturation)) * r.Gain;
            }
            return c;
        }
        internal static Canvas Graded(Canvas c, Recipe r) => Grade(c, r);

        // Broad occlusion per vertex, for a renderer that skips the map far away.
        static void Occlude(Source source, Level l, float size)
        {
            for (int i = 0; i < l.P.Length; i++)
                l.C[i] = new Vector4(0, Paint.Open(source, l.P[i] + l.N[i] * size * .01f, l.N[i], size * .5f, 48, (uint)i * 7919), 0, 0);
        }

        static void Measure(Part part)
        {
            part.Min = new Vector3(float.MaxValue); part.Max = new Vector3(float.MinValue);
            foreach (var l in part.Levels) foreach (var p in l.P) { part.Min = Vector3.Min(part.Min, p); part.Max = Vector3.Max(part.Max, p); }
            float height = part.Max.Y, reach = 0;
            foreach (var p in part.Levels[0].P) if (p.Y < MathF.Max(.05f, height * .5f)) reach = MathF.Max(reach, new Vector2(p.X, p.Z).Length());
            part.Radius = reach;
        }
    }

    // A finished level with its painting, for pictures and checks.
    sealed class Finished : ISurface
    {
        readonly Level l; readonly Canvas c;
        public Tree Tree { get; }
        public bool Leaves { get; }
        internal Finished(Level level, Canvas canvas) { l = level; c = canvas; Tree = new Tree(l.P, l.I); Leaves = c.Alpha.Any(a => a < .5f); }

        (int X, int Y, float Fx, float Fy) Cell(int t, float u, float v)
        {
            var uv = l.T[l.I[3 * t]] * (1 - u - v) + l.T[l.I[3 * t + 1]] * u + l.T[l.I[3 * t + 2]] * v - new Vector2(.5f);
            int x = (int)MathF.Floor(uv.X), y = (int)MathF.Floor(uv.Y);
            return (x, y, uv.X - x, uv.Y - y);
        }

        T Blend<T>((int X, int Y, float Fx, float Fy) at, Func<int, T> pick, Func<T, T, float, T> mix)
        {
            int I(int x, int y) => Math.Clamp(y, 0, c.H - 1) * c.W + Math.Clamp(x, 0, c.W - 1);
            return mix(mix(pick(I(at.X, at.Y)), pick(I(at.X + 1, at.Y)), at.Fx), mix(pick(I(at.X, at.Y + 1)), pick(I(at.X + 1, at.Y + 1)), at.Fx), at.Fy);
        }
        static float Mix(float a, float b, float t) => a + (b - a) * t;

        public bool Solid(int t, float u, float v) => Blend(Cell(t, u, v), i => c.Alpha[i], Mix) >= .5f;
        public Vector3 Flat(int t)
        {
            var a = l.P[l.I[3 * t]];
            return Vector3.Normalize(Vector3.Cross(l.P[l.I[3 * t + 1]] - a, l.P[l.I[3 * t + 2]] - a));
        }

        public Sample At(int t, float u, float v)
        {
            var at = Cell(t, u, v);
            int a = l.I[3 * t], b = l.I[3 * t + 1], d = l.I[3 * t + 2];
            var n = Vector3.Normalize(l.N[a] * (1 - u - v) + l.N[b] * u + l.N[d] * v);
            var g = l.G[a] * (1 - u - v) + l.G[b] * u + l.G[d] * v;
            g = Vector3.Normalize(g - n * Vector3.Dot(n, g));
            var m = Blend(at, i => c.Normal[i], Vector3.Lerp);
            return new Sample {
                Colour = Blend(at, i => c.Colour[i], Vector3.Lerp),
                Normal = Vector3.Normalize(g * m.X + Vector3.Cross(n, g) * m.Y + n * m.Z),
                Roughness = Blend(at, i => c.Rough[i], Mix), Shade = Blend(at, i => c.Shade[i], Mix), Alpha = 1
            };
        }
    }
}
