using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The outer ring is planted. Hedges grow up the inside of its courts, so
    // that a glance tells which ring this is. They follow the measured
    // ground and wall tops, stay inside the reach of the stone behind them
    // and never grow over anything the plan has put against a wall.
    internal sealed partial class Fittings
    {
        const byte Leafage = 4;
        const int Stems = 14, Tiers = 4, Rows = 7;
        const float HedgeTop = 3.3f, Growth = .2f;

        // Solid dark growth, and the sprays of leaves that stand out of it.
        internal sealed class Bed
        {
            public Point At;
            public float Y;
            // Fine work lies on something bigger that already throws the shadow.
            public readonly Fittings Core = new Fittings(), Leaves = new Fittings(), Fine = new Fittings();
        }

        // One bed for each block of courts, on its own origin.
        public static List<Bed> Hedges(RunPlan plan, IIsland island)
        {
            var maze = plan.Maze;
            var walls = island.FittedWalls();
            var beds = new Dictionary<(int, int), Bed>();
            for (int i = 0; i < maze.Bays.Count; i++)
            {
                var bay = maze.Bays[i];
                if (bay.Ring != Ring.Hedge || plan.AreaOf(i) is AreaKind.Alleys or AreaKind.Ruins) continue;
                var key = ((int)Floor(bay.At.X / (Maze.Pitch * 3)), (int)Floor(bay.At.Z / (Maze.Pitch * 3)));
                if (!beds.TryGetValue(key, out var bed)) beds.Add(key, bed = new Bed { At = bay.At, Y = bay.Y });
                for (int way = 0; way < 4; way++)
                {
                    if (((bay.Gaps | bay.Gates) & 1 << way) != 0) continue;
                    Point outward = Maze.Ways[way], edge = bay.At + outward * (Maze.Pitch / 2);
                    float top = float.NegativeInfinity;
                    foreach (var wall in walls) if (wall.Contains(edge, .05f)) top = Max(top, wall.Top);
                    if (top > bay.Y) Hedge(bed, plan, island, bay.At, outward, top, Rules.Stream(plan.Seed, (ulong)(i * 4 + way)));
                }
            }
            var planted = new List<Bed>();
            foreach (var bed in beds.Values) if (bed.Core.Indices.Count > 0) planted.Add(bed);
            return planted;
        }

        static uint Dye(uint a, uint b, float t)
        {
            t = Rules.Clamp(t, 0, 1);
            uint Mix(int shift) => (uint)((a >> shift & 255) + ((b >> shift & 255) - (float)(a >> shift & 255)) * t) << shift;
            return Mix(16) | Mix(8) | Mix(0);
        }

        // The planting of one face, seen from inside the court.
        static void Hedge(Bed bed, RunPlan plan, IIsland island, Point court, Point outward, float top, ulong seed)
        {
            (uint shade, uint leaf, uint tip) = plan.Theme switch
            {
                Theme.Plague => (0x2a2f1au, 0x5f6a36u, 0x878a4eu),
                Theme.Haunted => (0x1b2b28u, 0x4a6f60u, 0x88a48fu),
                _ => (0x1e2f1au, 0x47692fu, 0x7f9648u)
            };
            const float half = Maze.Pitch / 2 - Stonework.Thickness / 2;
            Point along = outward.Right;
            Vector3 face = new Vector3(-outward.X, 0, -outward.Z), wide = new Vector3(along.X, 0, along.Z);
            Point foot = court + outward * half;
            var root = new Vector3(foot.X - bed.At.X, -bed.Y, foot.Z - bed.At.Z);

            // How high each stem gets, and whether anything needs the wall.
            Span<float> ground = stackalloc float[Stems + 1], tall = stackalloc float[Stems + 1];
            for (int s = 0; s <= Stems; s++)
            {
                Point at = foot + along * (half * (2f * s / Stems - 1)) - outward * .3f;
                ground[s] = island.Sample(at).Y;
                float grown = HedgeTop + .35f * (Rules.Unit(seed, (ulong)s) - .5f);
                tall[s] = Min(grown, top - .2f - ground[s]);
                foreach (var spot in plan.Spots)
                    if (spot.At.Distance(at) < spot.Solid + .8f || spot.Kind == SpotKind.Hold && spot.At.Distance(at) < 1.9f) tall[s] = 0;
            }

            for (int s = 0; s < Stems; s++)
            {
                if (tall[s] < 1.1f || tall[s + 1] < 1.1f) continue;
                Vector3 On(int stem, float rise, float depth) =>
                    root + wide * (half * (2f * stem / Stems - 1)) + Y * (Foot(stem) - .3f + (High(stem) + .3f) * rise) + face * depth;
                float g0 = ground[s], g1 = ground[s + 1], h0 = tall[s], h1 = tall[s + 1];
                float Foot(int stem) => stem == s ? g0 : g1;
                float High(int stem) => stem == s ? h0 : h1;
                float Depth(int stem, int t) => Growth * (t == Tiers ? .55f : .72f + .4f * Rules.Unit(seed, (ulong)(100 + t * 40 + stem)));
                for (int t = 0; t < Tiers; t++)
                {
                    float low = (float)t / Tiers, high = (float)(t + 1) / Tiers;
                    bed.Core.Leafed(On(s, low, Depth(s, t)), On(s + 1, low, Depth(s + 1, t)), On(s + 1, high, Depth(s + 1, t + 1)),
                        On(s, high, Depth(s, t + 1)), face, Dye(shade, leaf, .1f + .22f * low + .12f * Rules.Unit(seed, (ulong)(700 + t * 40 + s))));
                }
                bed.Core.Leafed(On(s, 1, Growth * .55f), On(s + 1, 1, Growth * .55f), On(s + 1, 1, -.02f), On(s, 1, -.02f), Y, Dye(shade, leaf, .4f));
                foreach (int end in Sides)
                {
                    int next = end < 0 ? s - 1 : s + 2, here = end < 0 ? s : s + 1;
                    if (next >= 0 && next <= Stems && tall[next] >= 1.1f) continue;
                    bed.Core.Leafed(On(here, 0, -.02f), On(here, 0, Growth), On(here, 1, Growth * .55f), On(here, 1, -.02f), wide * end, Dye(shade, leaf, .2f));
                }

                // Every spray leaves the growth where it is rooted. The top
                // row carries on past it and breaks the line of the hedge.
                for (int t = 0; t < Rows; t++)
                {
                    ulong id = Rules.Stream(seed, (ulong)(2000 + t * 40 + s));
                    float u = Rules.Unit(id, 1), rise = (t + .2f + .5f * Rules.Unit(id, 2)) / Rows;
                    var at = Vector3.Lerp(On(s, rise, 0), On(s + 1, rise, 0), u) + face * (Growth * 1.12f);
                    float lean = 1.3f * (Rules.Unit(id, 3) - .5f), size = .95f + .45f * Rules.Unit(id, 4);
                    var up = Vector3.Normalize(Y + wide * lean + face * (.16f + .34f * Rules.Unit(id, 5)));
                    var side = Vector3.Normalize(Vector3.Cross(up, face + wide * (.3f * (Rules.Unit(id, 6) - .5f))));
                    uint ink = Dye(leaf, tip, .1f + .55f * rise + .35f * (Rules.Unit(id, 7) - .5f));
                    bed.Leaves.Spray(at, side * (size * 1.12f), up * size, Vector3.Normalize(face + Y * .35f + wide * lean * .3f), ink);
                }
            }
        }

        // A card from the scanned leaf pages, box unless told otherwise.
        // Corners run round from the foot.
        void Spray(Vector3 foot, Vector3 side, Vector3 up, Vector3 normal, uint color, byte[] of = null)
        {
            int first = Vertices.Count;
            byte leaf = LeafCards.Pick(of ?? LeafCards.Hedge, first >> 2);
            Vector3 left = foot - side / 2, right = foot + side / 2;
            Vertices.Add(new Vertex(left, normal, color, Leafage, 1, leaf));
            Vertices.Add(new Vertex(right, normal, color, Leafage, 2, leaf));
            Vertices.Add(new Vertex(right + up, normal, color, Leafage, 3, leaf));
            Vertices.Add(new Vertex(left + up, normal, color, Leafage, 4, leaf));
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) Indices.Add(first + i);
        }

        // One patch of growth, turned to face the way it is seen from.
        void Leafed(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward, uint color)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), toward) >= 0) Face(a, b, c, color, Leafage, d, DistrictPanels.Stone);
            else Face(d, c, b, color, Leafage, a, DistrictPanels.Stone);
        }
    }
}
