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
            CheckCollapseOrder();
            CheckReductionLimit();
            CheckJoinedCorners();
            CheckFork();
            CheckUploadPages();
            foreach (byte material in new byte[] { 0, 7 }) CheckLand(material);
            // Same extent and faces. A continuous hillside can afford to
            // keep these cells together. Houses must still cull separately.
            var hill = Hills(49, 1, 7);
            Require(ReferenceEquals(Levels.Cut(hill, new Reducer()).Single(), hill) &&
                    Levels.Cut(Hills(49, 1, 0), new Reducer()).Count() > 1,
                    "lost the separate draw budgets for ground and buildings");
            // Sixteen leaves make four squares, then two equal rows.
            // On the second slope most faces lie south of the halfway
            // line. Only a cut into columns lets both pairs fit.
            CheckPairs(Hills(65, 2, 7), 64, false);
            CheckPairs(Hills(81, .8f, 7, crowded: true), 32, true);
            CheckBoards();
            CheckRigging();
            CheckLevelRule();
            CheckLamps(); CheckSpare(); CheckTreePasses(); CheckBearings(); CheckSkyline(); CheckCoverBounds();
            CheckPaintedCorner();
            CheckGroundPaint();
        }

        static void CheckJoinedCorners()
        {
            // The leftmost triangle is joined to four successive pieces.
            // Its immediate parent need not own the finished bounding box.
            DistrictCorner Tip(float x, float z = 0) =>
                new DistrictCorner(new Fittings.Vertex(new V(32 + x, 0, z), V.UnitY, 0x808080, 1), null);
            var corners = new[] { Tip(-.04f), Tip(-.08f), Tip(-.04f, .02f), Tip(.03f), Tip(.03f, .02f),
                Tip(.06f), Tip(.06f, .02f), Tip(.1f), Tip(.1f, .02f), Tip(.14f), Tip(.14f, .02f) };
            var faces = new[] { 0, 1, 2, 3, 0, 4, 5, 3, 6, 7, 5, 8, 9, 7, 10 };
            var strip = new Shape(corners, faces, Enumerable.Repeat(true, corners.Length).ToArray());
            var reducer = new Reducer();
            var owner = new int[faces.Length / 3];
            var seam = new bool[corners.Length];
            void Fit(float side, int rank)
            {
                foreach (var _ in reducer.Squares(strip, V.Zero, side, rank, owner)) { }
                foreach (var _ in reducer.Seams(faces, owner, seam)) { }
            }
            Fit(32, 1);
            Require(owner.All(square => square == 1) && !seam.Any(shared => shared),
                "a connected strip split at a square boundary");
            Require(reducer.Reduce(strip, .24f).Faces.Length == 0 &&
                reducer.Reduce(strip, .07f).Faces.Length == faces.Length,
                "the ends of a connected strip disagreed on its size");
            // Narrow the squares. The corner shared by the first two
            // faces now belongs to a seam. The two free ends do not.
            Fit(.125f, 9);
            Require(seam[0] && !seam[1] && !seam[2] && !seam[10], "the next cut retained the previous square owners");
        }

        static void CheckPairs(Shape land, float split, bool columns)
        {
            float Across(V p) => columns ? p.X : p.Z;
            var pieces = Levels.Cut(land, new Reducer()).ToArray();
            Require(pieces.Length == 2, "sparse neighbours were split into extra draws");
            for (int side = 0; side < 2; ++side)
            {
                var piece = pieces[side];
                int next = 0;
                for (int i = 0; i < land.Faces.Length; i += 3)
                {
                    float At(int k) => Across(land.Corners[land.Faces[i + k]].Position);
                    if ((At(0) + At(1) + At(2) < 3 * split) != (side == 0)) continue;
                    for (int k = 0; k < 3; ++k)
                    {
                        int index = piece.Faces[next++];
                        var p = piece.Corners[index].Position;
                        Require(p == land.Corners[land.Faces[i + k]].Position, "pairing changed a triangle or its order");
                        Require(piece.Seam[index] == (Across(p) == split), "the retained seam belongs to the wrong pair");
                    }
                }
                Require(next == piece.Faces.Length, "a paired draw repeated a face");
            }
        }

        static void CheckReductionLimit()
        {
            var hill = Hills(23, 1, 7);
            var reducer = new Reducer();
            float error = Levels.Errors[1];
            var reduced = new Reducer().Reduce(hill, error);
            int count = reduced.Faces.Length;
            Require(count > 0 && count < hill.Faces.Length, "missing reduction fixture");
            foreach (var _ in reducer.Steps(hill, error, count)) { }
            Require(ReferenceEquals(reducer.Result, hill), "packed a level at the rejection limit");
            foreach (var _ in reducer.Steps(hill, error, count + 1)) { }
            Require(Alike(reducer.Result, reduced), "rejected mesh affected the next cut");
            // Buildings use no ground paint. Reuse the same pages for a
            // larger unpainted surface and then for the original hill.
            var wall = Hills(33, 1, 0);
            Require(Alike(reducer.Reduce(wall, error), new Reducer().Reduce(wall, error)) &&
                    Alike(reducer.Reduce(hill, error), reduced), "ground paint leaked between surfaces");
        }

        // Equal-cost edges must keep the order in which the surface
        // supplied them. Try a long run of ties and reuse the pages.
        static void CheckCollapseOrder()
        {
            var a = new ulong[16541];
            var b = new ulong[a.Length];
            var bins = new int[256];
            foreach (int count in new[] { a.Length, 129, 513, a.Length - 1 })
            {
                for (int i = 0; i < count; ++i)
                {
                    float cost = i % 3 == 0 ? 0 : i % 5 != 0 ? .0144f : Rules.Unit((ulong)i, 7) * .01f;
                    a[i] = (ulong)(uint)BitConverter.SingleToInt32Bits(cost) << 32 | (uint)i;
                }
                var expected = (ulong[])a.Clone();
                Array.Sort(expected, 0, count);
                for (int shift = 32; shift < 64; shift += 8)
                {
                    Reducer.OrderByte(a, b, bins, count, shift);
                    (a, b) = (b, a);
                }
                Require(a.SequenceEqual(expected), "the cost sort changed a tie or the next page");
            }
        }

        static void CheckPaintedCorner()
        {
            // Two copies of the same painted corner are both moving to
            // the iron corner. The first brings its paint. The next must
            // find that paint on the face that was just rewritten.
            DistrictCorner Board(float x, float z, byte material = 1) =>
                new DistrictCorner(new Fittings.Vertex(new V(x, 0, z), V.UnitY, 0x808080, material), null);
            var corners = new[] { Board(0, 0, 2), Board(0, 1), Board(1, 1), Board(1, 0),
                Board(.02f, .02f), Board(.02f, .02f) };
            var faces = new[] { 0, 1, 4, 1, 2, 4, 2, 3, 5, 3, 0, 5 };
            var fixedRing = new[] { true, true, true, true, false, false };
            var reducer = new Reducer();
            var reduced = reducer.Reduce(new Shape(corners, faces, fixedRing), .24f);
            Require(reduced.Faces.SequenceEqual(new[] { 0, 1, 2, 1, 3, 2 }) && reduced.Corners.Length == 4 &&
                reduced.Corners[2].Position == V.Zero && reduced.Corners[2].Material == 1 && reduced.Seam[2],
                "A collapsed corner split its paint or took the metal underneath");

            // With compatible timber already at the destination, the first
            // corner should find its tilted normal in the incident list.
            var timber = (DistrictCorner[])corners.Clone();
            timber[0] = new DistrictCorner(V.Normalize(new V(.1f, 1, 0)), Board(0, 0));
            var joined = reducer.Reduce(new Shape(timber, faces, fixedRing), .24f);
            Require(joined.Faces.SequenceEqual(reduced.Faces) && joined.Corners.Length == 4 &&
                joined.Corners[2].Normal == timber[0].Normal && joined.Seam.SequenceEqual(reduced.Seam),
                "The first corner ignored the matching normal at a fixed destination");

            // Two pieces name the same four original corners in different
            // orders. Neither may inherit the other's mapping or seam.
            var first = reducer.Pack(corners, new[] { 4, 2, 1, 1, 0, 4 }, fixedRing);
            var next = reducer.Pack(corners, new[] { 0, 4, 2, 2, 1, 0 }, null);
            Require(first.Faces.SequenceEqual(new[] { 0, 1, 2, 2, 3, 0 }) && next.Faces.SequenceEqual(first.Faces) &&
                first.Seam.SequenceEqual(new[] { false, true, true, true }) && next.Seam == null &&
                first.Corners[3].Material == 2 && next.Corners[0].Material == 2 &&
                first.Corners[0].Position == next.Corners[1].Position &&
                faces.SequenceEqual(new[] { 0, 1, 4, 1, 2, 4, 2, 3, 5, 3, 0, 5 }),
                "A packed piece lost its face order, rewrote the source or retained a previous seam");
        }

        static void CheckUploadPages()
        {
            // Compare the streamed versions with the independent shapes.
            // Leave a sentinel past the end of every active page.
            var whole = Hills(49, 1, 0);
            var pages = Enumerable.Range(0, 1 + Levels.Errors.Length)
                .Select(_ => new DistrictCorner[whole.CornerCount + 1]).ToArray();
            var far = new DistrictCorner(new Fittings.Vertex(new V(900, 900, 900), V.UnitX, 0xff0000, 5), null);
            foreach (var page in pages) Array.Fill(page, far);
            var reducer = new Reducer();
            var expected = Levels.Cut(whole, new Reducer()).Select(s => Levels.Of(s, new Reducer())).ToArray();
            int index = 0, changed = 0;
            foreach (var piece in Levels.Cut(whole, reducer, pages))
            {
                var levels = new Shape[pages.Length];
                foreach (int _ in Levels.Steps(piece, reducer, levels, pages)) { }
                for (int k = 0; k < levels.Length; k++)
                {
                    var a = expected[index][k];
                    var b = levels[k];
                    Require(a.CornerCount == b.CornerCount && a.Faces.SequenceEqual(b.Faces) &&
                            a.Corners.SequenceEqual(b.Corners.Take(b.CornerCount)) && a.Seam.SequenceEqual(b.Seam) &&
                            a.Extent.Min == b.Extent.Min && a.Extent.Max == b.Extent.Max &&
                            (k == 0 || (a == expected[index][k - 1]) == (b == levels[k - 1])),
                        $"early upload changed piece {index}, level {k}");
                    if (k > 0 && a == expected[index][k - 1]) continue;
                    Require(b.Corners == pages[k] && b.Corners.Last().Position == far.Position,
                        "the active part of a borrowed page escaped its bounds");
                    if (k > 0) changed++;
                }
                ++index;
            }
            Require(index == expected.Length && index > 1 && changed > 0, "missing reduced pieces in the upload check");
        }

        static void CheckFork()
        {
            DistrictCorner Corner(float x, float z) =>
                new DistrictCorner(new Fittings.Vertex(new V(x, 0, z), V.UnitY, 0x808080, 7), null);
            var corners = new[] { Corner(0, 0), Corner(0, 1), Corner(1, 1), Corner(1, 0), Corner(.1f, .1f) };
            var fan = new[] { 0,1,4, 1,2,4, 2,3,4, 3,0,4 };
            var reducer = new Reducer();
            bool Holds(int[] faces) => Places(reducer.Reduce(new Shape(corners, faces), .24f)).Contains(corners[4].Position);
            Require(!Holds(fan) && Holds(fan.Skip(3).ToArray()) && Holds(fan.Concat(fan.Take(3)).ToArray()) && !Holds(fan),
                "the ground must keep the centre of an open or forked fan and release it when closed");
        }

        static void CheckGroundPaint()
        {
            // Adding any constant paint to a flat grid costs nothing.
            // Change the active channels between uses of the same reducer.
            var grid = Hills(9, 1, 7);
            var reducer = new Reducer();
            Shape Painted(uint color, byte detail, byte lean, bool spot = false)
            {
                var corners = grid.Corners.Select(c =>
                {
                    var p = new V(c.Position.X, 0, c.Position.Z);
                    uint ink = spot && p.X == 4 && p.Z == 4 ? 0xff0000u : color;
                    return new DistrictCorner(new Fittings.Vertex(p, V.UnitY, ink, 7, detail, lean), null);
                }).ToArray();
                return reducer.Reduce(new Shape(corners, grid.Faces), .05f);
            }

            var plain = Painted(0, 0, 0);
            Require(plain.Faces.Length < grid.Faces.Length / 2, "the unpainted grid kept its interior");
            foreach (var flat in new[] { Painted(0xffffff, 255, 255), Painted(0x00ff00, 0, 0),
                                         Painted(0, 255, 0), Painted(0, 0, 0) })
                Require(flat.Faces.SequenceEqual(plain.Faces) && Places(flat).SetEquals(Places(plain)),
                    "constant ground paint changed the edge costs");
            var marked = Painted(0, 0, 0, true);
            Require(marked.Corners.Any(c => c.Position == new V(4, 0, 4) && c.R == 255),
                "a sharp change in one paint channel vanished from flat ground");
        }

        static void CheckCoverBounds()
        {
            // Check all eight corners independently, including boxes
            // straddling the near plane or just touching a sloping side.
            var planes = new[] {
                new Vector4(1, 0, 1, 0), new Vector4(-1, 0, 1, 0),
                new Vector4(0, 1, .5f, 0), new Vector4(0, -1, .5f, 0),
                new Vector4(0, 0, 1, -.25f), new Vector4(0, 0, -1, 48)
            };
            foreach (float z in new[] { -1, 0, .25f, 1, 12, 48, 49 })
            foreach (float x in new[] { -z, -1, 0, z, z + .5f })
            foreach (float y in new[] { -z, -.5f, 0, z * .5f, z })
            foreach (var half in new[] { new V(.5f), new V(2.5f, .875f, 2.5f) })
            {
                V centre = new V(x, y, z), low = centre - half, high = centre + half;
                bool visible = true;
                foreach (var plane in planes)
                {
                    bool inside = false;
                    for (int k = 0; k < 8; ++k)
                    {
                        var corner = new Vector4((k & 1) == 0 ? low.X : high.X,
                            (k & 2) == 0 ? low.Y : high.Y, (k & 4) == 0 ? low.Z : high.Z, 1);
                        inside |= Vector4.Dot(plane, corner) >= 0;
                    }
                    visible &= inside;
                }
                Require(ForestPicker.Meets(planes, low, high) == visible, "Loose cover crossed a frustum plane");
            }
        }

        // Compare the selected rays, including the wrap, with all four
        // signed turns. A whole side can lie on one bearing.
        static void CheckBearings()
        {
            const int rays = 512;
            var random = new Random(77);
            for (int i = 0; i < 8192; i++)
            {
                float angle = (i % rays) * (MathF.PI * 2 / rays);
                float range = 6 + 800 * (float)random.NextDouble();
                float x = MathF.Cos(angle) * range, z = MathF.Sin(angle) * range;
                float w = .6f + 280 * (float)random.NextDouble(), d = .6f + 280 * (float)random.NextDouble();
                float x0 = i / rays % 2 == 0 ? x : x - w, z0 = i / rays % 4 < 2 ? z : z - d;
                if (i >= 4096) { x0 += .74f; z0 -= .38f; }
                Check(x0, x0 + w, z0, z0 + d);
            }
            Check(-1714.6846f, 0, 1454.3135f, 1564.1848f);
            Check(910.8402f, 1102.2507f, 0, 815.5609f);
            Check(-92, -10, -2, 2);

            void Check(float x0, float x1, float z0, float z1)
            {
                if (x0 < 5 && x1 > -5 && z0 < 5 && z1 > -5) return;
                float x = x0 + x1, z = z0 + z1, left = 0, right = 0;
                void Corner(float a, float b)
                {
                    float angle = MathF.Atan2(x * b - z * a, x * a + z * b);
                    left = MathF.Min(left, angle);
                    right = MathF.Max(right, angle);
                }
                Corner(x0, z0); Corner(x0, z1); Corner(x1, z0); Corner(x1, z1);
                float middle = MathF.Atan2(z, x);
                const float each = rays / (2 * MathF.PI);
                int low = (int)MathF.Floor((middle + left) * each), high = (int)MathF.Ceiling((middle + right) * each);
                Skyline.Bearings(x0, x1, z0, z1, out int first, out int last);
                Require((low - first) % rays == 0 && high - low == last - first, "skyline skipped a corner bearing");
            }
        }

        // Hills hide what lies behind them and nothing else, also from somebody
        // who runs, and a shadow that comes over a ridge is not lost with its owner.
        static void CheckSkyline()
        {
            const int size = GroundHeights.Size; const float metres = 1024; // one dot a metre
            Point scale = new Point(1 / metres, 1 / metres), offset = new Point(.5f, .5f);
            Skyline Over(Func<float, float, float> land, out Func<float, float, float> height)
            {
                var map = new float[size * size];
                for (int z = 0; z < size; z++) for (int x = 0; x < size; x++) map[z * size + x] = land(x + .5f - 512, z + .5f - 512);
                height = (x, z) => Harbor.Sea + map[Math.Clamp((int)(z + 512), 0, size - 1) * size + Math.Clamp((int)(x + 512), 0, size - 1)];
                return new Skyline(map, scale, offset);
            }
            V At(float x, float y, float z) => new V(x, Harbor.Sea + y, z);
            // One ridge ten metres high with a gap in it.
            var ridge = Over((x, z) => z > 48 && z < 60 && MathF.Abs(x) > 12 ? 10 : 0, out _);
            Require(ridge.Look(At(0, 1.6f, 0)) && !ridge.Look(At(0, 1.6f, .1f)), "the first look takes in everything");
            bool Hut(float x, float z, float high) => ridge.Hides(At(x - 3, 0, z - 3), At(x + 3, high, z + 3));
            Require(Hut(60, 90, 5) && !Hut(60, 90, 25) && !Hut(60, 30, 5) && !Hut(0, 90, 5), "a hut behind a ridge, a tower, one before it and one in the gap");
            // Hidden though it stands higher than the ridge, for the eye is low. A sun low behind it throws its shadow across.
            Require(Hut(60, 100, 13.5f), "a hut higher than the ridge that hides it");
            Require(ridge.Shades(At(57, 0, 97), At(63, 13.5f, 103), V.Normalize(new V(0, .06f, 1)), 170), "a shadow over the ridge");
            Require(!ridge.Shades(At(57, 0, 97), At(63, 5, 103), V.Normalize(new V(0, 1, .1f)), 170), "a shadow under a high sun stays behind the ridge");
            // A visible roof need not cast. The same roof at sunset can
            // throw a shadow almost back to the eye.
            var grazing = V.Normalize(new V(0, .06f, 1));
            var eaves = At(-5, 12, 213);
            var peak = At(5, 23, 222);
            Require(ridge.Reaches(eaves, peak, grazing, 170) &&
                    !ridge.Reaches(eaves, peak, V.UnitY, 170) &&
                    !ridge.Reaches(eaves, peak, V.Normalize(new V(0, .06f, -1)), 170) &&
                    ridge.Reaches(eaves, peak, V.UnitY, 220), "shadow travel ignored the light direction or quality");
            Require(ridge.Reaches(At(168, 0, 2), At(211, 19, 20), V.UnitY, 170) &&
                    ridge.Reaches(At(172, 0, 0), At(173, 1, 1), V.UnitY, 170),
                    "lost a caster overlapping the last shadow samples or between looks");
            Require(ridge.LightChanged(grazing, 170) && !ridge.LightChanged(grazing, 170) &&
                    ridge.LightChanged(grazing, 120) && ridge.LightChanged(V.UnitY, 120),
                    "did not refresh all casters when the sun or shadow range changed");
            for (int i = 1; i <= 3 * Skyline.Round; ++i)
                Require(!ridge.LightChanged(V.Normalize(new V(.002f * i, 1, 0)), 120),
                        "a steadily moving light asked for every caster at once");

            // Follow a roof just crossing the skyline as the eye rises
            // and falls. One observer reuses the ground underfoot. The
            // other looks anew from the same position for every comparison.
            var fresh = Over((x, z) => z > 48 && z < 60 && MathF.Abs(x) > 12 ? 10 : 0, out _);
            int crossings = 0;
            var prior = new bool[300];
            for (int turn = 0; turn < 20; turn++)
            {
                var here = At(0, 1.6f + .01f * MathF.Sin(turn) + (turn % 4 == 0 ? .4f : 0), 0);
                for (int k = 0; k < Skyline.Round; k++) ridge.Look(here);
                fresh.Look(At(-100, 1, 0));
                Require(fresh.Look(here), "the reference skyline was reused");
                for (int i = 0; i < prior.Length; i++)
                {
                    float y = 11 + .025f * i;
                    bool roofHidden = Hut(60, 100, y);
                    Require(roofHidden == fresh.Hides(At(57, 0, 97), At(63, y, 103)), "stale skyline after a vertical step");
                    if (turn > 0 && prior[i] != roofHidden) crossings++;
                    prior[i] = roofHidden;
                }
            }
            Require(crossings > 0, "the roof never crossed the skyline");

            // All the near samples end before this hill. Keep a gap just
            // one metre across open even when it falls between rays.
            var distant = Over((x, z) => z > 320 && z < 368 && (x < 3 || x > 4) ? 18 : 0, out _);
            for (int frame = 0; frame < Skyline.Round * 3; frame++)
            {
                float x = 3.5f + .3f * MathF.Sin(frame * .4f);
                distant.Look(At(x, 1.6f, frame * .1f));
                bool Bank(float side, float y, float z) =>
                    distant.Hides(At(side - 1, 0, z - 1), At(side + 1, y, z + 1));
                Require(Bank(90, 4, 470) && !Bank(90, 4, 300) && !Bank(90, 30, 470) && !Bank(3.5f, 4, 470),
                    "A distant ridge failed to separate its banks, pass and visible crest");
            }
            distant.Look(At(90, 20, 366));
            Require(!distant.Hides(At(89, 0, 469), At(91, 4, 471)), "The old horizon survived a jump to the crest");
            ridge.Look(At(100, -4, 54));
            Require(!ridge.Hides(At(-60, 0, 150), At(-50, 3, 160)), "from a cellar the land is no guide");
            // Rolling land, crossed at a run, a share of the directions in every frame.
            var hills = Over((x, z) => 9 * MathF.Sin(x * .043f + 1) * MathF.Cos(z * .037f) + 4 * MathF.Sin(x * .11f) * MathF.Sin(z * .13f + 2) + 14, out var ground);
            int hidden = 0, asked = 0;
            for (int frame = 0; frame < 360; frame++)
            {
                float ex = -100 + frame * .1f, ez = 20 + 30 * MathF.Sin(frame * .01f);
                var eye = new V(ex, ground(ex, ez) + 1.6f, ez); hills.Look(eye);
                if (frame < 16) continue;
                for (int k = 0; k < 12; k++, asked++)
                {
                    ulong id = (ulong)(frame * 12 + k); float x = (Rules.Unit(id, 1) - .5f) * 700, z = (Rules.Unit(id, 2) - .5f) * 700, y = ground(x, z), wide = 1 + 8 * Rules.Unit(id, 3), high = 1 + 9 * Rules.Unit(id, 4);
                    V low = new V(x - wide, y - 1, z - wide), top = new V(x + wide, y + high, z + wide);
                    if (!hills.Hides(low, top)) continue;
                    hidden++;
                    for (int c = 0; c < 9; c++)
                    {
                        var to = new V(low.X + (top.X - low.X) * (c % 3) * .5f, top.Y, low.Z + (top.Z - low.Z) * (c / 3) * .5f); float far = V.Distance(eye, to); bool blocked = false;
                        for (float r = 1; r < far && !blocked; r += .5f) { var q = V.Lerp(eye, to, r / far); blocked = q.Y < ground(q.X, q.Z); }
                        Require(blocked, $"the hills hide something in plain sight, frame {frame}, {to}");
                    }
                }
            }
            Require(hidden > asked / 4, $"the hills hide {hidden} of {asked}");
            // Under a high sun land throws a shadow where it falls away faster than the light, and is asked for nothing else.
            var noon = V.Normalize(new V(.3f, 1, .5f)); var late = V.Normalize(new V(.2f, .3f, 1));
            Require(ridge.Drops(At(40, 0, 40), At(72, 10, 72), noon, .1f) && !ridge.Drops(At(40, 0, 100), At(72, 0, 132), noon, .1f), "a wall of land throws a shadow and flat land none");
            Require(ridge.Drops(At(40, 0, 100), At(72, 0, 132), late, .1f), "under a low sun all land throws a shadow");
            Require(ridge.Drops(At(-400, 0, -400), At(400, 10, 400), noon, .1f), "a sheet as wide as the sea is not asked");
            // What is dark with all the land drawn stays dark behind the pieces that are left. Only the sides turned to
            // the sun are drawn, so on the way there each dark place needs one to come out of the hill through.
            Func<float, float, float> cliffs = (x, z) => 14 * MathF.Tanh(6 * MathF.Sin(x * .021f + 1) * MathF.Cos(z * .017f)) + 30; var downs = Over(cliffs, out _);
            int dark = 0, lit = 0, shaded = 0; var casts = new bool[400];
            foreach (var sun in new[] { noon, V.Normalize(new V(-.9f, .55f, .2f)), V.Normalize(new V(.2f, .62f, -.75f)) })
            {
                for (int tile = 0; tile < 400; tile++)
                {
                    float x0 = -320 + tile % 20 * 32, z0 = -320 + tile / 20 * 32;
                    casts[tile] = downs.Drops(At(x0, 0, z0), At(x0 + 32, 60, z0 + 32), sun, .1f);
                    if (casts[tile]) dark++; else lit++;
                }
                float flat = MathF.Sqrt(sun.X * sun.X + sun.Z * sun.Z), ux = sun.X / flat, uz = sun.Z / flat, climb = sun.Y / flat;
                foreach (float high in new[] { 0, .5f, 1.5f, 4 })
                for (float pz = -318; pz < 320; pz += 10) for (float px = -318; px < 320; px += 10)
                {
                    float y = cliffs(px, pz) + high, most = 0, before = -high; bool held = false;
                    for (float r = 1; r <= 240; r++)
                    {
                        float x = px + ux * r, z = pz + uz * r; if (MathF.Abs(x) >= 320 || MathF.Abs(z) >= 320) break;
                        float over = cliffs(x, z) - y - climb * r; most = MathF.Max(most, over);
                        held |= over <= 0 && before > 0 && casts[(int)((z + 320) / 32) * 20 + (int)((x + 320) / 32)];
                        before = over;
                    }
                    if (before > 0 || most < .3f) continue;
                    shaded++;
                    Require(held, $"the sun shines through a hill onto {px}, {pz}, {high} m up, though {most} m of land lie before it");
                }
            }
            Require(dark > 100 && lit > 400 && shaded > 1000, $"{dark} pieces of land with cliffs throw a shadow and {lit} none, {shaded} dark places");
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

            // The flame is measured from the coals, including a raised bed.
            // A side plane can still receive light from a fire just out of view.
            var side = new Vector4[] { Vector4.UnitX };
            foreach (float bed in new[] { 0, 1.25f })
            {
                var source = new Vector3(-HearthLight.Range, bed + HearthLight.Height, 0);
                float bottom = bed + HearthLight.Flame;
                Require(source.Y > bottom && source.Y < bottom + HearthLight.Rise, "fire light outside the flame");
                var step = Vector3.UnitX * .01f;
                Require(LampPick.Touches(source + step, HearthLight.Range, side)
                     && !LampPick.Touches(source - step, HearthLight.Range, side), "lamp lost the edge of its range");
            }
            // Watch the same burning source for a minute, through both beats.
            float low = HearthLight.Power, high = low;
            for (int frame = 0; frame < 3600; ++frame)
            {
                float power = HearthLight.Power * HearthLight.Flicker(frame / 60f);
                low = Math.Min(low, power);
                high = Math.Max(high, power);
            }
            Require(low > 0 && low < .85f * HearthLight.Power && high > 1.15f * HearthLight.Power,
                "a lit fire died or lost one of its two beats");
        }

        static void CheckSpare()
        {
            int waited = 0;
            int Made(int frames, float each) { int n = 0; for (int i = 0; i < frames; i++) if (Levels.Spare(each, ref waited)) n++; return n; }
            Require(Made(60, 1 / 60f) == 60, "a frame in time was not used");
            Require(Made(1, .03f) == 0 && Made(1, 1 / 60f) == 1, "a late frame was used, or the one after it was not");
            Require(Made(80, .025f) == 10, "a slow machine must get there in the end, an eighth as fast");
        }

        // A neighbouring visibility section does not share this piece's
        // index buffer. Compare its exposed edges in metres, with winding.
        static HashSet<(V, V)> GroundEdges(Shape shape)
        {
            var edges = new HashSet<(V, V)>();
            for (int i = 0; i < shape.Faces.Length; i += 3)
            {
                V At(int k) => shape.Corners[shape.Faces[i + k]].Position;
                for (int k = 0; k < 3; k++)
                {
                    V a = At(k), b = At((k + 1) % 3);
                    if (!edges.Remove((b, a))) Require(edges.Add((a, b)), "duplicate ground edge");
                }
            }
            return edges;
        }

        static void CheckLand(byte material)
        {
            var reducer = new Reducer();
            // A small corner cut off by an earlier partition may still
            // complete a hillside. A loose fitting this small may vanish.
            var corner = Hills(2, .125f, material);
            var farCorner = reducer.Reduce(corner, Levels.Errors[^1]);
            Require(material == 7 ? GroundEdges(corner).SetEquals(GroundEdges(farCorner)) : farCorner.Faces.Length == 0,
                "small patch ignored its material");

            var land = Hills(97, 1, material);
            var pieces = Levels.Cut(land, reducer).ToArray();
            Require(pieces.Length > 1 && pieces.Sum(p => p.Faces.Length) == land.Faces.Length, "a cut lost or doubled a face");
            var ends = new Dictionary<V, int>();
            foreach (var piece in pieces) foreach (var at in Places(piece)) ends[at] = ends.TryGetValue(at, out int n) ? n + 1 : 1;
            var totals = new int[Levels.Errors.Length + 1];
            foreach (var piece in pieces)
            {
                var levels = Levels.Of(piece, reducer);
                var again = Levels.Of(piece, new Reducer());
                var boundary = material == 7 ? GroundEdges(piece) : null;
                for (int i = 0; i < levels.Length; i++)
                {
                    totals[i] += levels[i].Faces.Length / 3;
                    Require(Alike(levels[i], again[i]), "the same surface gave another level");
                    if (i == 0) continue;
                    Require(levels[i] == levels[i - 1] || levels[i].Faces.Length < levels[i - 1].Faces.Length * .8f, "a level that saves nothing");
                    var here = Places(levels[i]);
                    foreach (var at in Places(piece))
                        Require(ends[at] == 1 || here.Contains(at), "a seam moved, so neighbours part");
                    if (boundary != null)
                        Require(boundary.SetEquals(GroundEdges(levels[i])), "ground parted at a visibility section");
                    float far = Stray(levels[i]);
                    Require(far <= Levels.Errors[i - 1] * 1.6f, $"level {i} stands {far:F3} m from the land");
                    if (material == 7) CheckGroundMist(levels[i], Levels.Errors[i - 1]);
                }
            }
            Require(totals[Levels.Errors.Length] < totals[0] / 3, "far land saves too little: " + string.Join(" ", totals));
            Console.WriteLine($"Levels of {(material == 7 ? "painted" : "plain")} land: {pieces.Length} pieces, triangles {string.Join(" ", totals)}, seams still");
        }

        // The ground interpolates Air between corners. On the long faces of a
        // reduced hillside compare it with the ray to the centre, in low mist
        // and in rain. Heights here are relative to sea level.
        static void CheckGroundMist(Shape patch, float error)
        {
            float distance = error * Levels.Focus(FrameFacts.VerticalFov, 832) / 1.25f;
            var eye = new V(48, 2, -distance);
            foreach (bool rain in new[] { false, true })
            {
                float fall = rain ? .012f : .032f, density = rain ? .00248f : .00558f;
                float Clear(V p)
                {
                    float range = V.Distance(eye, p), slope = (p.Y - eye.Y) * fall / range;
                    float run = MathF.Abs(slope) > 1e-5f ? (1 - MathF.Exp(-slope * range)) / slope : range;
                    if (!rain) run *= range * range / (range * range + 14400);
                    float depth = density * MathF.Exp(-eye.Y * fall) * run;
                    return depth < .0015f ? 1 : MathF.Exp(-depth);
                }
                V At(int index) => patch.Corners[patch.Faces[index]].Position;
                float worst = 0;
                for (int i = 0; i < patch.Faces.Length; i += 3)
                {
                    V a = At(i), b = At(i + 1), c = At(i + 2);
                    float sampled = (Clear(a) + Clear(b) + Clear(c)) / 3;
                    worst = MathF.Max(worst, MathF.Abs(sampled - Clear((a + b + c) / 3)));
                }
                Require(worst < 1f / 255, $"ground mist changes by {worst:P3} across a reduced face");
            }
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
            Span<int> counts = stackalloc int[(int)Coating.Count];
            Require(wall.GroupFaces(counts) == wall.Faces && counts[(int)Coating.Planks] == wall.Faces.Length,
                    "a timber wall gained a draw");

            // Change just the last vertex of the first triangle to iron.
            // A triangle sharing that corner belongs to the ordinary shader
            // regardless of which corner supplies its flat attributes.
            var metal = new Fittings.Vertex(wall.Corners[2].Position, V.UnitX, 0x7b5740, 2);
            wall.Corners[2] = new DistrictCorner(metal, null);
            var before = (int[])wall.Faces.Clone();
            var grouped = wall.GroupFaces(counts);
            Require(counts[0] == 6 && counts[(int)Coating.Planks] == before.Length - 6 && grouped.Length == before.Length &&
                    wall.Faces.SequenceEqual(before), "mixed material changed the source mesh");
            // Reverse the order of the two batches in the source. Each
            // winding and both halves of every board have to come back.
            var turned = new Shape(wall.Corners, before.Skip(6).Concat(before.Take(6)).ToArray());
            Require(turned.GroupFaces(counts).SequenceEqual(before) && counts[0] == 6,
                    "plank ordering lost a triangle or swapped its corners");
            // A smaller upload inherits both pages. Leave a faraway pane
            // and invalid indices just beyond the ends of the new wall.
            var page = new DistrictCorner[wall.CornerCount + 1];
            wall.Corners.CopyTo(page, 0);
            page[wall.CornerCount] = new DistrictCorner(new Fittings.Vertex(new V(800, -700, 600), V.UnitY, 0, 5), null);
            var borrowed = new Shape(page, wall.CornerCount, turned.Faces, new bool[wall.CornerCount]);
            var original = new Model(turned);
            var active = new Model(borrowed);
            Require(original.Plain && !page[wall.CornerCount].Plain && active.Plain &&
                    active.Low == original.Low && active.High == original.High &&
                    Levels.Cut(borrowed, new Reducer()).Single() == borrowed,
                    "a stale corner changed the surface, its extent or its cut");
            var reduced = new Reducer().Reduce(borrowed, .24f);
            Require(reduced.Faces.SequenceEqual(new Reducer().Reduce(turned, .24f).Faces),
                    "a stale corner changed the far wall");
            var passes = Enumerable.Repeat(byte.MaxValue, before.Length / 3 + 1).ToArray();
            var scratch = new FaceOrder { Indices = Enumerable.Repeat(-1, before.Length + 3).ToArray(), Passes = passes };
            var ordered = borrowed.GroupFaces(counts, ref scratch);
            Require(ordered == scratch.Indices && ordered.Take(before.Length).SequenceEqual(before) &&
                    passes == scratch.Passes && passes[before.Length / 3] == byte.MaxValue &&
                    counts[0] == 6 && counts[1] == before.Length - 6 && ordered[before.Length] == -1,
                    "a reused index page changed the active draw ranges");
            var tiny = new Shape(wall.Corners, before.Take(12).ToArray());
            Require(tiny.GroupFaces(counts, ref scratch) == tiny.Faces && counts[0] == 12 &&
                    scratch.Indices == ordered && scratch.Passes == passes,
                    "tiny plank patch gained a draw or took the shared page");

            // Four panels with the same geometry, each using its own
            // cladding. Reorder them and ensure each range is still exact.
            var shutter = new Fittings.Vertex(V.Zero, V.UnitX, 0x425769, 1);
            var plaster = new Fittings.Vertex(V.Zero, V.UnitX, 0xddccb0, 0, DistrictPanels.Plaster);
            var timber = wall.Corners[0];
            var painted = new DistrictCorner(shutter, null);
            var samples = new[] { painted, timber, new DistrictCorner(metal, null), new DistrictCorner(plaster, null) };
            Require(painted.Coat == Coating.Paint &&
                    samples[1].Coat == Coating.Planks && samples[2].Coat == Coating.Iron &&
                    samples[3].Coat == Coating.Plaster, "scan families and surface passes disagree");
            var corners = Enumerable.Range(0, 12).Select(k => samples[k / 3]).ToArray();
            var indices = Enumerable.Range(0, 12 * 160).Select(k => k % 12).ToArray();
            grouped = new Shape(corners, indices).GroupFaces(counts);
            Require(counts[0] == 0 && counts[1] == 480 && counts[2] == 480 && counts[3] == 480 &&
                    counts[(int)Coating.Paint] == 480 &&
                    grouped.Select((index, i) => index == (3 + i / 480 * 3) % 12 + i % 3).All(x => x),
                    "a grouped panel lost identity or winding");
            corners[1] = timber;
            new Shape(corners, indices).GroupFaces(counts);
            Require(counts[0] == 480 && counts[(int)painted.Coat] == 0 && counts[(int)Coating.Planks] == 480,
                    "a bare corner on a painted shutter changed the adjacent timber pass");
        }

        // Farther never means finer, and a level holds on at its edge.
        static void CheckRigging()
        {
            var sail = new DistrictCorner(new Fittings.Vertex(V.Zero, V.UnitX, 0xeeeedd, 3), null);
            var line = new DistrictCorner(new Fittings.Vertex(V.UnitY, V.UnitX, 0x987654, Finishes.RopeClad, Finishes.Lay), null);
            var eye = new DistrictCorner(new Fittings.Vertex(V.UnitZ, V.UnitX, 0x776655, 2), null);
            Require(sail.Coat == Coating.Cloth && line.Coat == sail.Coat && line.Detail != sail.Detail,
                    "rigging lost the distinction between canvas and rope");
            Span<int> counts = stackalloc int[(int)Coating.Count];
            var rig = new[] { sail, line, new DistrictCorner(sail, V.UnitZ), eye };
            var faces = Enumerable.Range(0, 4096 * 3).Select(i => i % 3).Concat(new[] { 1, 3, 0 }).ToArray();
            var grouped = new Shape(rig, faces).GroupFaces(counts);
            Require(counts[0] == 3 && counts[(int)Coating.Cloth] == faces.Length - 3 &&
                    grouped.SequenceEqual(faces.Skip(faces.Length - 3).Concat(faces.Take(faces.Length - 3))),
                    "the canvas pass took a mixed triangle or changed the winding");
            // One iron corner takes the remaining group below the draw threshold.
            faces[2] = 3;
            Require(new Shape(rig, faces).GroupFaces(counts) == faces && counts[0] == faces.Length,
                    "a small coil added a draw");
            faces[2] = faces[faces.Length - 2] = 2;
            Require(new Shape(rig, faces).GroupFaces(counts) == faces && counts[(int)Coating.Cloth] == faces.Length,
                    "a single canvas surface gained an extra draw");
        }

        static void CheckLevelRule()
        {
            float focus = Levels.Focus(FrameFacts.VerticalFov, 1664);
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

        static Shape Hills(int side, float step, byte material, bool crowded = false)
        {
            var f = new Fittings();
            for (int z = 0; z < side; z++)
            {
                float north = z * step;
                if (crowded) north *= z / (side - 1f);
                for (int x = 0; x < side; x++)
                    f.Vertices.Add(new Fittings.Vertex(new V(x * step, Hill(x * step, north), north), V.UnitY, 0x808080, material));
            }
            for (int z = 0; z + 1 < side; z++)
                for (int x = 0; x + 1 < side; x++)
                {
                    int a = z * side + x;
                    f.Indices.AddRange(new[] { a, a + side, a + 1, a + 1, a + side, a + side + 1 });
                }
            return Whole(f);
        }

        static Shape Whole(Fittings part) => Shape.Fitted(part, null, null);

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
