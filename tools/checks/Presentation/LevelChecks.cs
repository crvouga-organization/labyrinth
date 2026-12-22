using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The far levels of everything that stands still, on made-up land and
        // a made-up wall whose right answers are known.
        static void CheckLevels()
        {
            foreach (byte material in new byte[] { 0, 7 }) CheckLand(material);
            CheckBoards();
            CheckLevelRule();
            CheckLamps(); CheckSpare(); CheckTreePasses();
        }

        // Levels are made in frames that have time for them, and nearly never in a fight.
        // A street of lamps, walked along: near ones burn whole, no more than the
        // pipeline has room for, none that misses the picture, and none in a jump.
        static void CheckLamps()
        {
            var lamps = new List<(Vector3 At, float Range)>();
            for (int i = 0; i < 120; i++) lamps.Add((new Vector3((i % 2) * 8 - 4, 2.5f, i * 3), 4 + i % 3));
            var pick = new LampPick(); float[] before = null;
            Span<Vector4> sides = stackalloc Vector4[4];
            for (float z = 0; z < 60; z += .05f)
            {
                var eye = new Vector3(0, 1.6f, z);
                var view = Matrix4x4.CreateLookAtLeftHanded(eye, eye + Vector3.UnitZ, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.54f, .08f, 6000);
                ForestPicker.Planes(view, sides);
                pick.Choose(lamps, eye, sides, .07f); // half a second from dark to whole, at a walk
                int lit = 0, nearest = -1; float best = 1e9f;
                for (int i = 0; i < lamps.Count; i++)
                {
                    var (at, range) = lamps[i];
                    if (pick.Share[i] > 0) lit++;
                    Require(pick.Share[i] == 0 || at.Z > z - range * 2, "a lamp behind the eye burns");
                    if (at.Z > z + 6 && Vector3.Distance(at, eye) / range < best) { best = Vector3.Distance(at, eye) / range; nearest = i; }
                    // One that leaves the picture takes its light with it.
                    Require(before == null || at.Z < z + 6 || Math.Abs(pick.Share[i] - before[i]) < .071f, "a lamp goes on at a step");
                }
                Require(lit <= LampPick.Most + LampPick.Over && lit > LampPick.Most / 2 && pick.Share[nearest] == 1, "lamps of a street");
                before = (float[])pick.Share.Clone();
            }
            pick.Choose(lamps.GetRange(0, 5), Vector3.Zero, ReadOnlySpan<Vector4>.Empty);
            for (int i = 0; i < 5; i++) Require(pick.Share[i] == 1, "few lamps all burn");
        }

        static void CheckSpare()
        {
            int waited = 0;
            int Made(int frames, float each) { int n = 0; for (int i = 0; i < frames; i++) if (Levels.Spare(each, ref waited)) n++; return n; }
            Require(Made(60, 1 / 60f) == 60, "a frame in time was not used");
            Require(Made(1, .03f) == 0 && Made(1, 1 / 60f) == 1, "a late frame was used, or the one after it was not");
            Require(Made(80, .025f) == 10, "a slow machine must get there in the end, an eighth as fast");
        }

        static void CheckLand(byte material)
        {
            var land = Hills(97, 1, material);
            var reducer = new Reducer();
            var pieces = Levels.Cut(land, reducer).ToArray();
            Require(pieces.Length > 1 && pieces.Sum(p => p.Faces.Length) == land.Faces.Length, "a cut lost or doubled a face");
            var ends = new Dictionary<V, int>();
            foreach (var piece in pieces) foreach (var at in Places(piece)) ends[at] = ends.TryGetValue(at, out int n) ? n + 1 : 1;
            var totals = new int[Levels.Errors.Length + 1];
            foreach (var piece in pieces)
            {
                var levels = Levels.Of(piece, reducer);
                var again = Levels.Of(piece, new Reducer());
                for (int i = 0; i < levels.Length; i++)
                {
                    totals[i] += levels[i].Faces.Length / 3;
                    Require(Alike(levels[i], again[i]), "the same surface gave another level");
                    if (i == 0) continue;
                    Require(levels[i] == levels[i - 1] || levels[i].Faces.Length < levels[i - 1].Faces.Length * .8f, "a level that saves nothing");
                    var here = Places(levels[i]);
                    foreach (var at in Places(piece))
                        Require(ends[at] == 1 || here.Contains(at), "a seam moved, so neighbours part");
                    float far = Stray(levels[i]);
                    Require(far <= Levels.Errors[i - 1] * 1.6f, $"level {i} stands {far:F3} m from the land");
                }
            }
            Require(totals[Levels.Errors.Length] < totals[0] / 3, "far land saves too little: " + string.Join(" ", totals));
            Console.WriteLine($"Levels of {(material == 7 ? "painted" : "plain")} land: {pieces.Length} pieces, triangles {string.Join(" ", totals)}, seams still");
        }

        // Boards are flat, so none may bend, and none here is thin enough to go.
        static void CheckBoards()
        {
            var boards = new Fittings();
            V[] ways = { V.UnitX, -V.UnitX, V.UnitY, -V.UnitY, V.UnitZ, -V.UnitZ };
            var half = new V(.14f, 1, .12f);
            for (int i = 0; i < 40; i++)
                foreach (var n in ways)
                {
                    V u = MathF.Abs(n.Y) > 0 ? V.UnitX : V.UnitY, v = V.Cross(n, u);
                    int at = boards.Vertices.Count;
                    foreach (var (s, t) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                        boards.Vertices.Add(new Fittings.Vertex(new V(i * .3f, 1, 0) + (n + u * s + v * t) * half, n, 0x7b5740, 1));
                    boards.Indices.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                }
            var wall = Whole(boards);
            var levels = Levels.Of(wall, new Reducer());
            Require(Alike(wall, levels[1]), "boards changed");
        }

        // Farther never means finer, and a level holds on at its edge.
        static void CheckLevelRule()
        {
            float focus = Levels.Focus(1.17f, 1664);
            int now = 0;
            for (float m = 0; m < 400; m += .5f) { int next = Levels.At(m, focus, now); Require(next >= now, "a step away came nearer"); now = next; }
            Require(now == Levels.Errors.Length, "the far level never shows");
            float edge = Levels.Errors[1] * focus / 1.25f;
            Require(Levels.At(edge + .1f, focus, 0) == 2 && Levels.At(edge - .1f, focus, 2) == 2 && Levels.At(edge - .1f, focus, 1) == 1 &&
                    Levels.At(edge * .85f, focus, 2) == 1, "the level flickers at its edge");

            // The evening changes a large shadow map once, whatever the hour does next, and never a small one.
            var fine = SceneQuality.At(3);
            int side = fine.ShadowSide(.5f, 0), changes = 0;
            for (float height = .3f; height > 0; height -= .001f)
                foreach (float shake in new[] { 0f, .004f, -.004f })
                {
                    int next = fine.ShadowSide(height + shake, side);
                    if (next != side) changes++;
                    side = next;
                }
            Require(changes == 1 && side < fine.ShadowMap && fine.ShadowSide(.2f, side) == fine.ShadowMap, "the shadow map flickers at dusk");
            for (int i = 0; i <= SceneQuality.Default; i++)
                foreach (float height in new[] { .05f, .16f, .5f })
                    Require(SceneQuality.At(i).ShadowSide(height, 0) == SceneQuality.At(i).ShadowMap, "a small shadow map changed with the hour");

            // Two lamps in one chunk, one after the other, are two lights.
            var glass = new List<Vertex>();
            foreach (float x in new[] { 0f, 9f })
                for (int i = 0; i < 8; i++)
                    glass.Add(new Vertex(new V(x + (i & 1) * .3f, 2 + (i >> 1 & 1) * .3f, (i >> 2) * .3f), V.UnitY, 0xffb050, 5));
            var lamps = Lantern.In(glass.ToArray()).ToArray();
            Require(lamps.Length == 2 && MathF.Abs(lamps[1].Center.X - 9.15f) < 1e-3f, "lamps in a chunk");
        }

        static float Hill(float x, float z) => 1.8f * MathF.Sin(x * .09f) * MathF.Cos(z * .07f) + .25f * MathF.Sin(x * .55f + z * .4f);

        static Shape Hills(int side, float step, byte material)
        {
            var f = new Fittings();
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                    f.Vertices.Add(new Fittings.Vertex(new V(x * step, Hill(x * step, z * step), z * step), V.UnitY, 0x808080, material));
            for (int z = 0; z + 1 < side; z++)
                for (int x = 0; x + 1 < side; x++)
                {
                    int a = z * side + x;
                    f.Indices.AddRange(new[] { a, a + side, a + 1, a + 1, a + side, a + side + 1 });
                }
            return Whole(f);
        }

        static Shape Whole(Fittings part) =>
            new Shape(part.Vertices.Select(v => new DistrictCorner(v, null)).ToArray(), part.Indices.ToArray());

        static HashSet<V> Places(Shape shape) => new HashSet<V>(shape.Faces.Select(i => shape.Corners[i].Position));

        static bool Alike(Shape a, Shape b) => a.Faces.SequenceEqual(b.Faces) && a.Corners.Length == b.Corners.Length &&
            a.Corners.Zip(b.Corners, (p, q) => p.Position == q.Position && p.Normal == q.Normal && p.R == q.R).All(x => x);

        // The most a face stands above or below the hills it stands for.
        static float Stray(Shape shape)
        {
            float most = 0;
            for (int i = 0; i < shape.Faces.Length; i += 3)
            {
                V a = shape.Corners[shape.Faces[i]].Position, b = shape.Corners[shape.Faces[i + 1]].Position, c = shape.Corners[shape.Faces[i + 2]].Position;
                V n = V.Normalize(V.Cross(b - a, c - a));
                for (int u = 0; u <= 6; u++)
                    for (int v = 0; u + v <= 6; v++)
                    {
                        V p = a + (b - a) * (u / 6f) + (c - a) * (v / 6f);
                        // The made land is itself flat between its metres.
                        float x = MathF.Floor(p.X), z = MathF.Floor(p.Z), s = p.X - x, t = p.Z - z;
                        float true_ = s + t <= 1 ? Hill(x, z) + s * (Hill(x + 1, z) - Hill(x, z)) + t * (Hill(x, z + 1) - Hill(x, z))
                            : Hill(x + 1, z + 1) + (1 - s) * (Hill(x, z + 1) - Hill(x + 1, z + 1)) + (1 - t) * (Hill(x + 1, z) - Hill(x + 1, z + 1));
                        most = MathF.Max(most, MathF.Abs(p.Y - true_) * MathF.Abs(n.Y));
                    }
            }
            return most;
        }
    }
}
