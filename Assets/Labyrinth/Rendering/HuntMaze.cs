using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // What the run has built between the old walls. Every piece is drawn from
    // the box that stops a sailor, and stays within a hand's breadth of it.
    internal sealed partial class Fittings
    {
        // One side of a box: X runs along it, Y up from its foot, Z out of it.
        readonly struct Side
        {
            readonly Vector3 foot, along, away;
            public readonly float Width, Height;
            public readonly int Way;
            public readonly bool Seen;      // looks out on the lane
            public Side(Vector3 foot, int way, float width, float height, bool seen)
            {
                Point w = Maze.Ways[way], r = w.Right;
                this.foot = foot; away = new Vector3(w.X, 0, w.Z); along = new Vector3(-r.X, 0, -r.Z);
                Way = way; Width = width; Height = height; Seen = seen;
            }
            public Vector3 At(float x, float y, float z = 0) => foot + along * x + Fittings.Y * y + away * z;
            public Vector3 Out => away;
            public Vector3 Along => along;
            // To the right of somebody who stands in front of it.
            public Vector3 Reading => Vector3.Cross(away, Fittings.Y) * -1;
        }

        void Panel(in Side s, float x0, float y0, float x1, float y1, float z, uint color, byte kind, byte panel = 0)
        {
            Vector3 a = s.At(x0, y0, z), b = s.At(x1, y0, z), c = s.At(x1, y1, z), d = s.At(x0, y1, z);
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), s.Out) >= 0) Face(a, b, c, color, kind, d, panel);
            else Face(b, a, d, color, kind, c, panel);
        }

        void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color, byte kind, byte panel = 0, byte saw = 0)
        {
            if (Vector3.Cross(b - a, c - a).Y >= 0) Face(a, b, c, color, kind, d, panel, saw);
            else Face(b, a, d, color, kind, c, panel, saw);
        }

        // A plain beam or board lying against one side, so nobody ever sees
        // its back. An eye below it never sees its top.
        void Board(in Side s, float x, float y, float z, float w, float h, float d, uint color, byte kind = Wood, float batter = 0)
        {
            float x0 = x - w / 2, x1 = x + w / 2, y0 = y - h / 2, y1 = y + h / 2, near = z + d / 2, far = z - d / 2, cut = batter > 0 ? Min(batter, Min(w, h) * .3f) : 0;
            uint log = kind == Wood ? Log(s.At(x, y)) : 0;
            byte saw = (byte)(log >> 2 & 7), panel = kind == Wood ? (byte)((log & 3) << 6 | (uint)(h > w ? DistrictPanels.CrossGrain : DistrictPanels.Timber)) :
                kind == Matte && Max(w, h) > .5f && Min(w, h) > .12f ? Courses((int)Abs(x * 7 + y * 5)) : (byte)0;
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 toward)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), toward) >= 0) Face(a, b, c, color, kind, e, panel, saw); else Face(b, a, e, color, kind, c, panel, saw);
            }
            Vector3 A(in Side t, float u, float v, float o) => t.At(u, v, o);
            Quad(A(s, x0 + cut, y0 + cut, near), A(s, x1 - cut, y0 + cut, near), A(s, x1 - cut, y1 - cut, near), A(s, x0 + cut, y1 - cut, near), s.Out);
            Quad(A(s, x0, y0, far), A(s, x0 + cut, y0 + cut, near), A(s, x0 + cut, y1 - cut, near), A(s, x0, y1, far), -s.Along);
            Quad(A(s, x1, y0, far), A(s, x1 - cut, y0 + cut, near), A(s, x1 - cut, y1 - cut, near), A(s, x1, y1, far), s.Along);
            if (y1 < 5.5f) Quad(A(s, x0, y1, far), A(s, x1, y1, far), A(s, x1 - cut, y1 - cut, near), A(s, x0 + cut, y1 - cut, near), Y);
            if (y0 > .15f) Quad(A(s, x0, y0, far), A(s, x1, y0, far), A(s, x1 - cut, y0 + cut, near), A(s, x0 + cut, y0 + cut, near), -Y);
        }

        static byte Courses(int cut) => (byte)(DistrictPanels.Stone | (cut & 3) << 2);

        // The masses of one court, on the origin of the bed they belong to.
        sealed class Mason
        {
            public Fittings F, Fine;
            public Bed Bed;
            public int Index;
            public List<FaceOpening> Openings;
            public RunPlan Plan;
            public IIsland Island;
            public Vector3 Origin;
            public MazeBay Bay;
            public AreaKind Area;
            public Lithology Rock;      // what its walls were built of
            public ulong Seed;
            ulong n;
            public List<MazeGlow> Glows;
            public float Roll() => Rules.Unit(Seed, ++n);
            // Nothing may grow over this part of the wall.
            public void Keep(in Side s, int way, float x, float y, float wide, float high)
            {
                float mid = s.At(x, y).Y + Origin.Y;
                Openings?.Add(new FaceOpening(Index * 4 + way, x - wide / 2, mid - high / 2, x + wide / 2, mid + high / 2));
            }
            // Wax or iron stays with the court. No candle is thick enough for a
            // shadow of its own. The light goes out with the maze.
            public void Glow(Vector3 at, GlowKind kind, bool kept = false) => Glows.Add(new MazeGlow(at + Origin, kind, Area, kept));
            public void Candle(Vector3 at, float height)
            {
                Fine.Taper(at, height);
                Glow(at + Y * height, GlowKind.Candle);
            }
            public Vector3 Put(Point p, float y) => new Vector3(p.X, y, p.Z) - Origin;
            public float Ground(Point p) => Island.Sample(p).Y;
        }

        static readonly uint[] Plasters = { 0xb9a888, 0xa78f72, 0x9aa08c, 0xb0927a, 0xc0b498, 0x8f8a7c };
        static readonly uint[] Slates = { 0x4a5358, 0x5b4a40, 0x3f4a4c, 0x64483a };
        static readonly uint[] Paints = { 0x5a7068, 0x7a4238, 0x3f5566, 0x7c6a3a, 0x55603c };
        static readonly uint[] Spines = { 0x5c2f28, 0x33403a, 0x6e5230, 0x3a3f4a, 0x83745a, 0x4a3632, 0x2a332c, 0x93866a, 0x54382a };

        // Everything still, for each block of courts that the hedges use too.
        // One step for each court, so that a browser can breathe in between.
        // The last in the order is finished then, and may be taken away.
        internal static IEnumerable<int> Courts(RunPlan plan, IIsland island, List<Bed> order, List<MazeGlow> glows, List<FaceOpening> openings)
        {
            var rocks = MazeStone.Beds(plan, island);
            var beds = new Dictionary<(int, int), Bed>();
            var byBay = new Dictionary<int, List<Built>>();
            foreach (var b in plan.Built.All)
            {
                if (!byBay.TryGetValue(b.Bay, out var list)) byBay.Add(b.Bay, list = new List<Built>());
                list.Add(b);
            }
            for (int i = 0; i < plan.Maze.Bays.Count; i++)
            {
                var kind = plan.AreaOf(i);
                if (kind == AreaKind.None) continue;
                var bay = plan.Maze.Bays[i];
                var key = Bed.Key(bay.At);
                if (!beds.TryGetValue(key, out var bed)) { beds.Add(key, bed = new Bed { At = bay.At, Y = bay.Y }); order.Add(bed); }
                if (bed.Done) throw new InvalidOperationException("A court was built on after it was finished.");
                var m = new Mason
                {
                    F = bed.Core, Fine = bed.Fine, Bed = bed, Index = i, Openings = openings, Plan = plan, Island = island, Glows = glows, Origin = bed.Origin,
                    Bay = bay, Area = kind, Rock = rocks[(int)kind], Seed = Seeded(plan, i)
                };
                Lightly(m, () => Pave(m));
                Dress(m, i);
                if (i == plan.Maze.Find(island.Works.Latch)) Haul(m);
                if (byBay.TryGetValue(i, out var built))
                {
                    foreach (var b in built) if (!Moves(b.Kind)) Raise(m, b);
                    if (kind == AreaKind.Ruins) Roofs(m, built);
                }
                Last(plan, island, beds, glows, i);
                bed.Bare = bed.Core.Indices.Count + bed.Fine.Indices.Count == 0;
                bed.Done = true;
                yield return i;
            }
            order.RemoveAll(b => b.Bare);
        }

        // What a court gets when all else in it is built.
        static void Last(RunPlan plan, IIsland island, Dictionary<(int, int), Bed> beds, List<MazeGlow> glows, int court)
        {
            foreach (var h in plan.Hazards)
            {
                if (h.Bay != court) continue;
                var bay = plan.Maze.Bays[h.Bay];
                var bed = beds[Bed.Key(bay.At)];
                Warn(new Mason { F = bed.Fine, Fine = bed.Fine, Bed = bed, Plan = plan, Island = island, Glows = glows, Origin = bed.Origin,
                    Bay = bay, Area = h.Area, Seed = Rules.Stream(plan.Seed, 0x486178 + (ulong)(h.Bay * 7 + (int)h.Kind)) }, h);
            }
            foreach (var (at, half, y) in plan.Stakes)
            {
                if (plan.Maze.Find(at) != court) continue;
                var bed = beds[Bed.Key(plan.Maze.Bays[plan.Maze.Find(at)].At)];
                var origin = new Vector3(bed.At.X, bed.Y, bed.At.Z);
                for (float x = -half.X + .2f; x < half.X; x += .42f)
                for (float z = -half.Z + .2f; z < half.Z; z += .42f)
                {
                    float r = Rules.Unit(plan.Seed, (ulong)((x + 9) * 91 + (z + 9) * 977));
                    var foot = new Vector3(at.X + x + .1f * r, island.Sample(at + new Point(x, z)).Y - .1f, at.Z + z) - origin;
                    bed.Core.Rod(foot, foot + new Vector3(.12f * (r - .5f), 1.05f + .35f * r, .1f * (.5f - r)), .035f, .004f, r > .7f ? 0x6f4a3au : 0x707a7cu, Metal, 5, false, false);
                    if (r > .93f) bed.Core.Skull(foot + Fittings.Y * .7f, 6.3f * r, .135f, Bone);
                }
            }
            // The jib and the rail that a rope or a raft hangs from.
            foreach (var loft in plan.Lofts)
            {
                var bay = plan.Maze.Bays[loft.Bay];
                if (loft.Bay != court) continue;
                var bed = beds[Bed.Key(bay.At)];
                Pegs(bed, plan, loft);
                if (loft.Gap is GapKind.Rope or GapKind.Raft) Gallows(bed, loft, bay.At);
            }
        }

        // In the edge of a floor, for its ladder while that is drawn up.
        static void Pegs(Bed bed, RunPlan plan, Loft loft)
        {
            var foot = plan.Spots[plan.Spots[loft.Ladder].Link];
            Point end = Stowed(plan, foot, out Point along);
            Vector3 On(float x, float z, float y) { Point p = end + along * x + foot.Facing * z; return new Vector3(p.X - bed.At.X, loft.Deck + y - bed.Y, p.Z - bed.At.Z); }
            for (int i = 0; i < 2; i++)
            {
                float x = .45f + 1.85f * i;
                bed.Fine.Rod(On(x, .1f, -.085f), On(x, -.07f, -.085f), .018f, .018f, Iron, Metal, 5);
                bed.Fine.Rod(On(x, -.07f, -.09f), On(x, -.07f, -.02f), .018f, .013f, Iron, Metal, 5);
            }
        }

        static void Gallows(Bed bed, Loft loft, Point court)
        {
            Point mid = (loft.Near + loft.Far) * .5f, along = (loft.Far - loft.Near).Unit, back = (mid - court).Unit;
            Vector3 On(float x, float z, float y) { Point p = mid + along * x + back * z; return new Vector3(p.X - bed.At.X, loft.Deck + y - bed.Y, p.Z - bed.At.Z); }
            void Beam(Vector3 a, Vector3 b, float r) => bed.Core.Rod(a, b, r, r, 0x54402d, Wood, 6);
            if (loft.Gap == GapKind.Rope)
            {
                foreach (int s in Sides) { Beam(On(s * 2.5f, 1.26f, -.1f), On(s * 2.5f, 1.26f, JibHeight + .2f), .1f); Beam(On(s * 2.5f, 1.26f, JibHeight - .7f), On(s * 1.6f, 1.26f, JibHeight), .06f); }
                Beam(On(-2.7f, 1.26f, JibHeight), On(2.7f, 1.26f, JibHeight), .11f);
                Beam(On(0, 1.5f, JibHeight + .13f), On(0, -.35f, JibHeight + .13f), .1f);
                bed.Core.Rod(On(0, 0, JibHeight + .15f), On(0, 0, JibHeight - .08f), .07f, .07f, Iron, Metal, 7);
                return;
            }
            foreach (int s in Sides)
            {
                foreach (int z in Sides) Beam(On(s * 2.6f, z * 1.2f, -.1f), On(s * 2.6f, z * .2f, RaftHang + .55f), .08f);
                bed.Core.Rod(On(-2.9f, s * .2f, RaftHang + .16f), On(2.9f, s * .2f, RaftHang + .16f), .045f, .045f, 0x5f5a54, Metal, 6);
            }
        }

        // Drawn, but not into the shadows.
        static void Lightly(Mason m, Action draw)
        {
            var solid = m.F;
            m.F = m.Fine;
            draw();
            m.F = solid;
        }

        static bool Moves(BuiltKind kind) => kind is BuiltKind.Trap or BuiltKind.Raft or BuiltKind.Riser or BuiltKind.Door;

        // ------------------------------------------------------------ floors

        internal static ulong Seeded(RunPlan plan, int bay) => Rules.Stream(plan.Seed, 0x4d6153 + (ulong)bay);

        // Which slabs of a court still lie, and from where to where, in metres
        // from its middle. Feet keep the paving whole along the way from one
        // gap to the next. Off that way slabs have gone in patches.
        readonly struct Slabs
        {
            internal readonly uint Stone, Other;
            internal readonly byte Kind;
            internal readonly int N;
            readonly float kept, size, phase, turn;
            readonly ulong seed;
            readonly int links;

            internal Slabs(AreaKind area, ulong seed, int links)
            {
                (Stone, Other, kept, size, Kind) = area switch
                {
                    AreaKind.Hedges => (0x7f7c66u, 0x6c7058u, .22f, .61f, Matte), AreaKind.Garden => (0xa2937au, 0x8e8468u, .5f, .61f, Matte),
                    AreaKind.Ruins => (0x847a6au, 0x6e675cu, .42f, .61f, Matte), AreaKind.Alleys => (0x6d6a66u, 0x57565au, .97f, .5f, Matte),
                    AreaKind.Halls => (0xa39b88u, 0x8a8478u, 1.4f, .69f, Matte), AreaKind.Flood => (0x4d5a58u, 0x3f4c4cu, .95f, .5f, Matte),
                    AreaKind.Library => (0x7a583bu, 0x5a3f2bu, 1.4f, 1f, Wood), AreaKind.Crypt => (0x6c6a6eu, 0x57565cu, .92f, .69f, Matte),
                    AreaKind.Clock => (0x6c6256u, 0x4f4b46u, .95f, .69f, Matte), AreaKind.Heart => (0x5b625cu, 0x4a514eu, 1.4f, .61f, Matte), _ => (0x77786cu, 0x66695fu, .5f, .61f, Matte)
                };
                N = (int)Round(5.5f / size); size = 5.5f / N;
                this.seed = seed; this.links = links;
                phase = 6.28f * Rules.Unit(seed, 0x776179); turn = 6.28f * Rules.Unit(seed, 0x776180);
            }

            // A floor of stone that was meant to be whole.
            internal bool Paved => Kind == Matte && kept > .9f;

            // Rows run across the lane. No two slabs in a row are as wide,
            // and no joint carries on into the next row. The rim stays put,
            // where the next court begins.
            float Row(int j) => Abs(j) == N ? j * size : (j + .30f * (Rules.Unit(seed, (ulong)(j + 900)) - .5f)) * size;
            float Joint(int i, int j) => Abs(i) == N ? i * size : (i + .62f * (Rules.Unit(seed, (ulong)((i + 40) * 128 + j + 9000)) - .5f)) * size;
            internal ulong Id(int i, int j) => Rules.Stream(seed, (ulong)((i + 40) * 128 + j + 40));
            internal Point Near(int i, int j) => new Point(Joint(i, j), Row(j));
            internal Point Far(int i, int j) => new Point(Joint(i + 1, j), Row(j + 1));

            // 0 to 1, how much of the traffic passes over a place.
            internal float Trodden(Point off)
            {
                float near = off.Length;
                for (int d = 0; d < 4; d++)
                {
                    if ((links & 1 << d) == 0) continue;
                    float along = Rules.Clamp(off.Dot(Maze.Ways[d]), 0, 6);
                    near = Min(near, (off - Maze.Ways[d] * along).Length);
                }
                float t = Rules.Clamp((2.5f + .5f * Sin(off.X * 1.3f + phase) - near) / 1.7f, 0, 1);
                return t * t * (3 - 2 * t);
            }

            internal bool Lies(int i, int j)
            {
                Point off = (Near(i, j) + Far(i, j)) * .5f;
                float patch = .5f + .5f * Sin(off.X * 1.5f + phase) * Sin(off.Z * 1.3f + turn);
                float keep = kept - .16f + (1.1f - kept) * Trodden(off) + (kept > .9f ? .16f : 0);
                return .55f * patch + .45f * Rules.Unit(Id(i, j), 1) <= keep;
            }

            internal bool Under(Point off) => Find(off, out int i, out int j) && Lies(i, j);
            internal bool Find(Point off, out int i, out int j)
            {
                i = (int)Floor(off.X / size); j = (int)Floor(off.Z / size);
                for (int v = Math.Max(-N, j - 1); v <= Math.Min(N - 1, j + 1); v++)
                for (int u = Math.Max(-N, i - 1); u <= Math.Min(N - 1, i + 1); u++)
                {
                    Point near = Near(u, v), far = Far(u, v);
                    if (off.X >= near.X && off.X < far.X && off.Z >= near.Z && off.Z < far.Z) { i = u; j = v; return true; }
                }
                return false;
            }
        }

        // Whether a slab lies at a place in a court, for whatever would grow there.
        internal static bool Laid(RunPlan plan, int bay, Point p) =>
            new Slabs(plan.AreaOf(bay), Seeded(plan, bay), plan.Maze.Bays[bay].Links).Under(p - plan.Maze.Bays[bay].At);

        // How high the paving lies at a place in a court. Not a number where
        // there is none. Corners that have sunk count as if they had not.
        internal static float PavedAt(RunPlan plan, IIsland island, int bay, Point p)
        {
            var slabs = new Slabs(plan.AreaOf(bay), Seeded(plan, bay), plan.Maze.Bays[bay].Links);
            Point c = plan.Maze.Bays[bay].At, off = p - c;
            if (!slabs.Find(off, out int i, out int j) || !slabs.Lies(i, j)) return float.NaN;
            Point near = c + slabs.Near(i, j), far = c + slabs.Far(i, j);
            float swell;
            for (int broken = 0; ; broken++)
            {
                swell = Swell(island, near, far);
                if (swell <= Stiff || broken == 2) break;
                Point mid = (near + far) * .5f;
                (near, far) = (new Point(p.X < mid.X ? near.X : mid.X, p.Z < mid.Z ? near.Z : mid.Z), new Point(p.X < mid.X ? mid.X : far.X, p.Z < mid.Z ? mid.Z : far.Z));
            }
            float u = (p.X - near.X) / (far.X - near.X), v = (p.Z - near.Z) / (far.Z - near.Z);
            float a = island.Sample(near).Y, b = island.Sample(new Point(far.X, near.Z)).Y, e = island.Sample(far).Y, f = island.Sample(new Point(near.X, far.Z)).Y;
            return .026f + swell + (u > v ? a + u * (b - a) + v * (e - b) : a + v * (f - a) + u * (e - f));
        }

        // A slab is flat and the ground is not. How far that rises above the
        // corners of a slab, so that whoever laid it had to raise it. One that
        // rides higher than Stiff has broken in four over the ridge.
        const float Stiff = .05f;
        static float Swell(IIsland island, Point near, Point far)
        {
            float Y(float u, float v) => island.Sample(new Point(near.X + u * (far.X - near.X), near.Z + v * (far.Z - near.Z))).Y;
            float a = Y(0, 0), b = Y(1, 0), e = Y(1, 1), f = Y(0, 1), most = Y(.5f, .5f) - .5f * (a + e);
            // Most lie within one facet of the survey.
            if (Abs(a + e - b - f) < .004f && Abs(most) < .002f) return Max(0, most);
            for (int i = 0; i <= 4; i++)
            for (int j = i & 1; j <= 4; j += 2)
            {
                float u = i * .25f, v = j * .25f;
                most = Max(most, Y(u, v) - (u > v ? a + u * (b - a) + v * (e - b) : a + v * (f - a) + u * (e - f)));
            }
            return Rules.Clamp(most, 0, .10f);
        }

        // The metre between two paved courts, where one opens into the other.
        // It is nobody's floor, so whoever built the wall laid a row of sills
        // from rim to rim. The court to the south or west of it lays them.
        static void Sills(Mason m, in Slabs slabs)
        {
            const float rim = 5.5f, deep = Maze.Pitch - 2 * rim;
            if (!slabs.Paved) return;
            for (int d = 0; d < 4; d++)
            {
                Point way = Maze.Ways[d], side = new Point(Abs(way.Z), Abs(way.X));
                if ((m.Bay.Links & 1 << d) == 0 || way.X + way.Z < 0) continue;
                int next = m.Plan.Maze.Find(m.Bay.At + way * Maze.Pitch);
                if (next < 0 || !new Slabs(m.Plan.AreaOf(next), 0, 0).Paved) continue;
                ulong seed = Rules.Stream(m.Seed, (ulong)(0x53696c + d));
                float at = -rim;
                for (int k = 0; at < rim - .01f; k++)
                {
                    float wide = 1.05f + .75f * Rules.Unit(seed, (ulong)k), end = at + wide > rim - .7f ? rim : at + wide, a0 = at;
                    at = end;
                    Point near = m.Bay.At + way * rim + side * a0, far = m.Bay.At + way * (rim + deep) + side * end;
                    if (m.Island.Sample((near + far) * .5f).Depth > .02f) continue;
                    float swell = Swell(m.Island, near, far), low = float.MaxValue, high = float.MinValue;
                    ulong id = Rules.Stream(seed, (ulong)(k + 60));
                    Vector3 On(Point along, float across, int n)
                    {
                        Point q = m.Bay.At + way * (along.X + (n < 2 ? .004f : -.004f)) + side * (along.Z + across);
                        float y = m.Ground(q); low = Min(low, y); high = Max(high, y);
                        return m.Put(q, y + .024f + .006f * Rules.Unit(id, (ulong)n) + swell);
                    }
                    Vector3 a = On(new Point(rim, a0), .006f, 0), b = On(new Point(rim, end), -.006f, 1), e = On(new Point(rim + deep, end), -.006f, 2), f = On(new Point(rim + deep, a0), .006f, 3);
                    // Where it is steeper there are steps.
                    if (high - low > 1) continue;
                    uint tone = Dye(Dye(slabs.Stone, slabs.Other, Rules.Unit(id, 7)), 0xa89f8c, .25f);
                    if (way.X > 0) m.F.Flat(a, f, e, b, tone, Matte, Courses((int)(id & 3))); else m.F.Flat(a, b, e, f, tone, Matte, Courses((int)(id & 3)));
                }
            }
        }

        // Paving laid on the measured ground. Whatever lies beside a hole has
        // sunk into the soil at that corner.
        static void Pave(Mason m)
        {
            var slabs = new Slabs(m.Area, m.Seed, m.Bay.Links);
            Sills(m, slabs);
            if (Terraced(m)) return;
            byte kind = slabs.Kind;
            Point c = m.Bay.At;
            int n = slabs.N, wide = 2 * n;
            var there = new bool[wide, wide];
            for (int i = 0; i < wide; i++)
            for (int j = 0; j < wide; j++)
                there[i, j] = slabs.Lies(i - n, j - n) && m.Island.Sample(c + (slabs.Near(i - n, j - n) + slabs.Far(i - n, j - n)) * .5f).Depth <= .02f;
            bool Whole(int i, int j) => i < 0 || j < 0 || i >= wide || j >= wide || there[i, j];
            for (int i = 0; i < wide; i++)
            for (int j = 0; j < wide; j++)
            {
                if (!there[i, j]) continue;
                int u = i - n, v = j - n;
                ulong id = slabs.Id(u, v);
                Lay(c + slabs.Near(u, v), c + slabs.Far(u, v), 0);

                void Lay(Point near, Point far, int broken)
                {
                    Point p = (near + far) * .5f;
                    float gap = kind == Wood ? .004f : .006f, trodden = slabs.Trodden(p - c), swell = Swell(m.Island, near, far);
                    if (swell > Stiff && broken < 2)
                    {
                        Lay(near, p, broken + 1); Lay(new Point(p.X, near.Z), new Point(far.X, p.Z), broken + 1);
                        Lay(new Point(near.X, p.Z), new Point(p.X, far.Z), broken + 1); Lay(p, far, broken + 1);
                        return;
                    }
                    Point half = (far - near) * .5f - new Point(gap, gap);
                    int sunk = 0;
                    Vector3 On(int x, int z)
                    {
                        Point q = p + new Point(x * half.X, z * half.Z);
                        float lift = .026f + (kind == Wood ? 0 : .008f * Rules.Unit(id, (ulong)(5 + x + 3 * z)));
                        if (kind != Wood && broken == 0 && !(Whole(i + x, j) && Whole(i, j + z) && Whole(i + x, j + z))) { sunk++; lift = -.012f - .034f * Rules.Unit(id, (ulong)(15 + x + 3 * z)); }
                        return m.Put(q, m.Ground(q) + lift + swell);
                    }
                    Vector3 a = On(-1, -1), b = On(1, -1), e = On(1, 1), f = On(-1, 1);
                    uint tone = Dye(slabs.Stone, slabs.Other, Rules.Unit(id, 3));
                    // Boots keep a slab pale. Moss takes the ones they miss.
                    if (kind != Wood) tone = Dye(Dye(tone, 0xa89f8c, .30f * trodden), 0x5d6446, .11f * sunk * (1 - .7f * trodden));
                    m.F.Flat(a, b, e, f, tone, kind, kind == Wood ? (byte)(((u + v) & 3) << 6 | DistrictPanels.Timber) : Courses((int)(id & 3)));
                }
            }
        }

        // ------------------------------------------------------------ masses

        static void Raise(Mason m, Built b)
        {
            float low = float.MaxValue;
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) low = Min(low, m.Ground(b.At + new Point(x * b.Half.X, z * b.Half.Z)));
            low = Max(b.Bottom, low - .12f);
            Side Of(int d, float top)
            {
                Point w = Maze.Ways[d];
                float deep = d % 2 == 0 ? b.Half.X : b.Half.Z, wide = d % 2 == 0 ? b.Half.Z : b.Half.X;
                bool seen = (m.Bay.At - b.At).Dot(w) - deep > 1.1f;
                return new Side(m.Put(b.At + w * deep, low), d, wide * 2, top - low, seen);
            }
            switch (b.Kind)
            {
                case BuiltKind.House: if (b.Area == AreaKind.Crypt) Vault(m, b, Of); else House(m, b, Of); break;
                case BuiltKind.Hedge: MantleGrowth.Yew(m.Bed, m.Plan, m.Put(b.At, low), b.Half.X, b.Half.Z, b.Top - low, Rules.Stream(m.Seed, (ulong)(long)Round(b.At.X * 8 + b.At.Z * 4096))); break;
                case BuiltKind.Shelf: Stack(m, b, Of); break;
                case BuiltKind.Tomb: Tomb(m, b, low); break;
                case BuiltKind.Column: Column(m, b, low); break;
                case BuiltKind.Statue: Statue(m, b, low); break;
                case BuiltKind.Plinth: Plinth(m, b, Of); break;
                case BuiltKind.Stairs: Steps(m, b); break;
                case BuiltKind.Bed: Planter(m, b, Of); break;
                case BuiltKind.Basin: Basin(m, b, low); break;
                case BuiltKind.Ruin: Ruin(m, b, Of); break;
                case BuiltKind.Rail: Parapet(m, b, Of); break;
                case BuiltKind.Engine: Engine(m, b, Of); break;
                case BuiltKind.Deck: Deck(m, b); break;
                case BuiltKind.Core: Pillar(m, b, Of); break;
                case BuiltKind.Crate:
                    m.F.Block(m.Put(b.At, (low + b.Top) / 2), b.Half.X * 2, b.Top - low, b.Half.Z * 2, 0x76603f, Wood, .02f);
                    for (int s = -1; s <= 1; s += 2) m.F.Block(m.Put(b.At, b.Top - .08f) + new Vector3(0, 0, s * (b.Half.Z - .03f)), b.Half.X * 2 + .03f, .1f, .08f, Oak, Wood);
                    m.F.Sack(m.Put(b.At + new Point(.1f, 0), b.Top), .2f, Canvas);
                    break;
                case BuiltKind.Table: Table(m, b, low); break;
                case BuiltKind.Dial: Dial(m, b, low); break;
            }
        }

        delegate Side Sides4(int way, float top);

        // The mass itself: four faces of one stone and a lid.
        static void Shell(Mason m, in Built b, Sides4 of, float top, uint color, byte kind, byte panel, float unit = 1.7f)
        {
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, top);
                // Stone finds its own courses, however wide the panel.
                // Limewash covers a whole side in one tone.
                bool laid = (panel & 60) == DistrictPanels.Stone, whole = laid || panel == DistrictPanels.Plaster;
                int nx = whole ? 1 : Max1((int)Round(s.Width / unit)), ny = whole ? 1 : Max1((int)Round(s.Height / unit));
                for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                    m.F.Panel(s, s.Width * ((float)i / nx - .5f), s.Height * j / ny, s.Width * ((i + 1f) / nx - .5f), s.Height * (j + 1) / ny, 0,
                        Dye(color, 0x2c2c2a, .16f * m.Roll()), kind, laid ? (byte)(panel | (d & 3) << 2) :
                        panel != 0 && (kind == Wood || whole) ? (byte)(panel | ((i + j + d) & 3) << 6) : panel);
            }
            var h = b.Half;
            m.F.Flat(m.Put(b.At + new Point(-h.X, -h.Z), top), m.Put(b.At + new Point(h.X, -h.Z), top), m.Put(b.At + h, top), m.Put(b.At + new Point(-h.X, h.Z), top), Dye(color, 0x20201e, .2f), kind);
        }
        static int Max1(int n) => n < 1 ? 1 : n;

        static void House(Mason m, in Built b, Sides4 of)
        {
            uint plaster = Plasters[(int)(m.Roll() * 5.99f)], paint = Paints[(int)(m.Roll() * 4.99f)], slate = Slates[b.Face];
            // Under a roof the survey left, the front runs up into it.
            bool under = b.Top - m.Ground(b.At) < 3.35f;
            float eave = under ? b.Top : b.Top - 1.1f;
            Shell(m, b, of, eave, plaster, Matte, DistrictPanels.Plaster);
            var solid = m.F;
            m.F = m.Fine;
            int back = -1;
            bool door = false;
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, eave);
                // Every side stands on a stone foot, seen from here or from the next lane.
                m.F.Board(s, 0, .28f, .035f, s.Width, .56f, .07f, 0x6f6c64, Matte, .03f);
                if (!s.Seen) { if (back < 0 || m.Bay.At.Distance(b.At + Maze.Ways[d]) > m.Bay.At.Distance(b.At + Maze.Ways[back])) back = d; continue; }
                float w = s.Width, h = s.Height, floor = Max(2.1f, h * .52f);
                // Corner posts, and beams at each floor.
                foreach (float x in new[] { -.5f, .5f }) m.F.Board(s, x * (w - .18f), h / 2 + .2f, .03f, .17f, h - .4f, .09f, Oak);
                m.F.Board(s, 0, floor, .05f, w, .2f, .13f, Oak);
                m.F.Board(s, 0, h - .09f, .05f, w, .18f, .13f, Oak);
                // A brace from either corner post, where it clears the windows.
                int row = under ? 0 : w > 3.4f ? 2 : 1;
                float post = w / 2 - .22f, clear = Max(post - 1.1f, row == 0 ? w * .12f : row == 1 ? .64f : w * .25f + .64f);
                if (b.Face % 2 == 0 && post - clear > .4f)
                    foreach (int e in Sides) m.F.Rod(s.At(e * post, floor + .15f, .04f), s.At(e * clear, h - .2f, .04f), .06f, .06f, Oak, Wood, 4, false, false);
                float shift = (b.Face - 1.5f) * .16f * w;
                if (!door && w > 2)
                {
                    door = true;
                    m.F.Panel(s, shift - .47f, .1f, shift + .47f, 2, .045f, 0x17130f, Matte);
                    for (int i = 0; i < 4; i++) m.F.Board(s, shift - .33f + i * .22f, 1.02f, .055f, .2f, 1.86f, .03f, Dye(paint, 0x2a2018, .25f * m.Roll()));
                    foreach (int e in Sides) m.F.Board(s, shift + e * .53f, 1.06f, .06f, .12f, 2.1f, .12f, Heart);
                    m.F.Board(s, shift, 2.1f, .07f, 1.24f, .15f, .15f, Heart);
                    m.F.Rod(s.At(shift + .3f, 1f, .07f), s.At(shift + .3f, 1.1f, .1f), .025f, .025f, Iron, Metal, 5);
                    if (m.Roll() < .45f)
                    {
                        // A lamp somebody still fills.
                        m.F.Board(s, shift + .82f, 2.25f, .16f, .04f, .04f, .34f, Iron, Metal);
                        m.F.Rod(s.At(shift + .82f, 2.18f, .3f), s.At(shift + .82f, 2.26f, .3f), .1f, .03f, Iron, Metal, 6);
                        m.Glow(s.At(shift + .82f, 2.02f, .3f), GlowKind.Lamp);
                    }
                    Window(m, s, -shift * 1.1f + (shift > 0 ? -1 : 1) * w * .27f, 1.35f, .62f, .74f, paint, m.Roll() < .2f);
                }
                else Window(m, s, shift * .4f, 1.35f, .66f, .74f, paint, m.Roll() < .2f);
                for (int i = 0; i < row; i++) Window(m, s, row == 1 ? 0 : (i - .5f) * w * .5f, floor + (h - floor) * .5f, .6f, Min(.8f, (h - floor) * .5f), paint, m.Roll() < .3f);
            }
            m.F = solid;
            if (under) return;
            if (back < 0) back = 0;
            // One slope of old slates, rising to the wall behind.
            var front = of((back + 2) & 3, eave);
            float run = back % 2 == 0 ? b.Half.X * 2 : b.Half.Z * 2, rise = 1.1f;
            const int courses = 6;
            for (int j = 0; j < courses; j++)
            for (int i = 0; i < 4; i++)
            {
                float x0 = (front.Width + .24f) * (i / 4f - .5f), x1 = (front.Width + .24f) * ((i + 1) / 4f - .5f);
                float z0 = .34f - (run + .34f) * j / courses, z1 = .34f - (run + .34f) * (j + 1) / courses;
                float y0 = front.Height - .1f + (rise + .05f) * j / courses + .05f, y1 = front.Height - .1f + (rise + .05f) * (j + 1) / courses;
                Vector3 a = front.At(x0, y0, z0), c = front.At(x1, y1, z1);
                uint tile = Dye(slate, j % 2 == 0 ? Moss : 0x2e3234, .35f * m.Roll());
                m.F.Flat(a, front.At(x1, y0, z0), c, front.At(x0, y1, z1), tile, Matte, Courses(i + j));
                // The butt of each slate. Without it there is daylight between
                // the courses for whoever looks up along the slope.
                if (j == 0) m.F.Panel(front, x0, y0 - .1f, x1, y0, z0, 0x33302c, Wood);
                else m.F.Panel(front, x0, y0 - .07f, x1, y0, z0, Dye(tile, 0x15171a, .55f), Matte);
            }
            // The gable ends, and the soffit seen from below.
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 p = front.At(e * front.Width / 2, front.Height, 0), q = front.At(e * front.Width / 2, front.Height, -run), r = front.At(e * front.Width / 2, front.Height + rise - .1f, -run);
                if (Vector3.Dot(Vector3.Cross(q - p, r - p), front.Along * e) >= 0) m.F.Face(p, q, r, plaster, Matte, null, DistrictPanels.Plaster); else m.F.Face(q, p, r, plaster, Matte, null, DistrictPanels.Plaster);
            }
            Vector3 u = front.At(-front.Width / 2 - .1f, front.Height - .08f, 0), v = front.At(front.Width / 2 + .1f, front.Height - .08f, 0), o = front.Out * .34f;
            if (Vector3.Cross(v - u, o).Y < 0) m.F.Face(u, v, v + o, 0x2b2722, Wood, u + o); else m.F.Face(v, u, u + o, 0x2b2722, Wood, v + o);
            if (b.Face == 1)
            {
                var stack = front.At(front.Width * .28f, front.Height + .9f, -run * .6f);
                m.F.Masonry(stack, .5f, 1.7f, .44f, 0x7a5a4a);
                m.F.Rod(stack + Y * .85f, stack + Y * 1.2f, .11f, .09f, 0x8a5a42, Matte, 7);
            }
        }

        static void Window(Mason m, in Side s, float x, float y, float w, float h, uint paint, bool lit)
        {
            if (Abs(x) + w > s.Width / 2) return;
            m.F.Panel(s, x - w / 2, y - h / 2, x + w / 2, y + h / 2, .03f, 0x1d2730u, Matte, lit ? DistrictPanels.Pane : DistrictPanels.DarkPane);
            m.F.Board(s, x, y, .045f, .04f, h, .04f, Heart);
            m.F.Board(s, x, y, .045f, w, .04f, .04f, Heart);
            m.F.Board(s, x, y - h / 2 - .05f, .08f, w + .16f, .07f, .16f, Heart);
            m.F.Board(s, x, y + h / 2 + .05f, .06f, w + .14f, .08f, .12f, Heart);
            foreach (int e in Sides)
                if (m.Roll() < .85f) m.F.Board(s, x + e * (w * .5f + .16f), y, .05f, .27f, h, .035f, Dye(paint, 0x1c1a16, .3f * m.Roll()));
        }

        static void Vault(Mason m, in Built b, Sides4 of)
        {
            Shell(m, b, of, b.Top, 0x77757c, Matte, DistrictPanels.Stone);
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, b.Top);
                if (!s.Seen) continue;
                m.F.Board(s, 0, s.Height - .12f, .06f, s.Width, .24f, .14f, 0x85838a, Matte, .04f);
                m.F.Board(s, 0, .16f, .05f, s.Width, .32f, .1f, 0x605f66, Matte, .03f);
                int n = Max1((int)(s.Width / 1.05f));
                for (int i = 0; i < n; i++)
                for (int j = 0; j < 3; j++)
                {
                    // Shelves for the dead, one above another.
                    float x = s.Width * ((i + .5f) / n - .5f), y = .75f + j * .82f, w = Min(.86f, s.Width / n - .14f);
                    if (y + .5f > s.Height - .2f) break;
                    m.F.Panel(s, x - w / 2, y - .25f, x + w / 2, y + .25f, .012f, 0x7a766e, Matte, DistrictPanels.Niche);
                    m.F.Board(s, x, y - .29f, .05f, w + .1f, .07f, .12f, 0x8a888e, Matte);
                    m.F.Board(s, x, y + .29f, .03f, w + .1f, .06f, .07f, 0x8a888e, Matte);
                    float r = m.Roll();
                    // The dead look out into the room.
                    if (r < .45f) m.Fine.Skull(s.At(x - w * .22f, y - .155f, .06f), Atan2(s.Out.X, s.Out.Z) + 1.6f * (r - .22f), .105f, Bone);
                    if (r < .3f) m.Fine.Shank(s.At(x, y - .22f, .06f), s.At(x + w * .4f, y - .215f, .05f), .019f, Bone);
                    if (r > .86f) m.Candle(s.At(x + w * .3f, y - .255f, .07f), .11f);
                }
            }
        }

        static void Stack(Mason m, in Built b, Sides4 of)
        {
            float top = b.Top;
            Shell(m, b, of, top, 0x4a3323, Wood, DistrictPanels.CrossGrain, 2.2f);
            var solid = m.F;
            m.F = m.Fine;
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, top);
                bool broad = s.Width > 1.2f;
                Point out_ = b.At + Maze.Ways[d] * ((d % 2 == 0 ? b.Half.X : b.Half.Z) + .8f) - m.Bay.At;
                bool inside = Max(Abs(out_.X), Abs(out_.Z)) < 5.6f;
                if (!broad || !inside)
                {
                    // What stands in this row, on a little board where a reader looks.
                    float wide = Min(.30f, s.Width * .55f), at = Min(1.62f, s.Height - .35f);
                    if (!inside) continue;
                    m.F.Board(s, 0, at, .014f, wide, .17f, .028f, 0x6a4a30, Wood, .006f);
                    m.F.Panel(s, -wide * .43f, at - .060f, wide * .43f, at + .060f, .030f, 0xb08a58, Wood);
                    m.F.Panel(s, -wide * .33f, at + .012f, wide * .30f, at + .028f, .032f, 0x2c1d12, Wood);
                    m.F.Panel(s, -wide * .33f, at - .030f, wide * .12f, at - .016f, .032f, 0x2c1d12, Wood);
                    continue;
                }
                const float shelf = .43f;
                int rows = (int)((s.Height - .3f) / shelf), cases = Max1((int)Round(s.Width / 1.5f));
                for (int i = 0; i <= cases; i++) m.F.Board(s, s.Width * ((float)i / cases - .5f) * .97f, s.Height / 2, .07f, .07f, s.Height, .16f, 0x5f422c);
                m.F.Board(s, 0, s.Height - .04f, .08f, s.Width, .1f, .22f, 0x6a4a30);
                for (int j = 0; j < rows; j++)
                {
                    float y = .14f + j * shelf;
                    m.F.Board(s, 0, y, .07f, s.Width, .035f, .15f, 0x6a4a30);
                    // Books of one binding stand together. The shader draws the
                    // single backs, about five centimetres each.
                    float end = s.Width / 2 - .08f;
                    for (float x = -end; x < end - .1f;)
                    {
                        float w = Min(.17f + .33f * m.Roll(), end - x), tall = .22f + .13f * m.Roll(), r = m.Roll();
                        if (r > .12f)
                        {
                            uint spine = Dye(Spines[(int)(m.Roll() * 8.99f)], 0x1c1814, .25f + .4f * m.Roll());
                            float z = .1f + .03f * m.Roll();
                            m.F.Panel(s, x, y + .02f, x + w - .012f, y + .02f + tall, z, spine, Weave, DistrictPanels.Books);
                            if (y + tall < 1.7f) m.F.Flat(s.At(x, y + .02f + tall, z), s.At(x + w - .012f, y + .02f + tall, z), s.At(x + w - .012f, y + .02f + tall, 0), s.At(x, y + .02f + tall, 0), 0xb9ab8a, Weave);
                        }
                        x += w;
                    }
                }
            }
        }

        static void Tomb(Mason m, in Built b, float low)
        {
            var f = m.F;
            float h = b.Top - low, w = b.Half.X * 2, d = b.Half.Z * 2;
            bool longX = b.Half.X > b.Half.Z;
            // A foot is laid on level ground only. On a slope one end of it would
            // sink into the paving and the other stand out like a sheet.
            float least = float.MaxValue, most = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float y = m.Ground(b.At + new Point((i % 2 * 2 - 1) * b.Half.X, (i / 2 * 2 - 1) * b.Half.Z));
                least = Min(least, y); most = Max(most, y);
            }
            if (most - least < .07f) f.Masonry(m.Put(b.At, low + .1f), w, .24f, d, 0x74727a, .03f);
            f.Masonry(m.Put(b.At, low + (h - .1f) * .5f), w - .16f, h - .1f, d - .16f, 0x74727a, .02f);
            int grave = GraveAt(m.Plan, b);
            if (grave >= 0) { Opened(m, b, m.Plan.Graves[grave], low); return; }
            var lid = new Fittings();
            // Rain has darkened the ground that a cross stands on.
            lid.Masonry(default, w, .16f, d, b.Face is 1 or 3 ? 0x5a585eu : 0x86848cu, .03f, .012f);
            // Some have been moved.
            float slide = b.Face == 2 ? .13f : 0;
            f.Add(lid, m.Put(b.At, b.Top - .09f) + (longX ? new Vector3(0, 0, slide) : new Vector3(slide, 0, 0)), slide * .6f);
            if (b.Face == 1 || b.Face == 3)
            {
                var cross = new Fittings();
                cross.Cross(0xd8d4cc, b.Face == 3);
                f.Add(cross, m.Put(b.At, b.Top - .04f), longX ? PI / 2 : 0);
            }
            else if (m.Roll() < .7f)
                for (int i = 0; i < 4; i++)
                    m.Candle(m.Put(b.At + new Point((m.Roll() - .5f) * w * .8f, (m.Roll() - .5f) * d * .7f), b.Top - .02f), .08f + .14f * m.Roll());
        }

        static void Column(Mason m, in Built b, float low)
        {
            var f = m.F;
            float r = b.Half.X, h = b.Top - low;
            if (r < .2f) { f.Block(m.Put(b.At, (low + b.Top) / 2), r * 2, h, r * 2, Oak, Wood, .02f); return; }
            bool iron = b.Area == AreaKind.Clock;
            // In the halls they are turned and rubbed smooth, paler than the wall.
            bool rubbed = b.Area == AreaKind.Halls;
            uint stone = iron ? 0x4a4f52u : rubbed ? Marble(m) : 0x8d897du;
            byte kind = iron ? Metal : rubbed ? Fired : Matte;
            int first = f.Vertices.Count, fine = m.Fine.Vertices.Count;
            f.Masonry(m.Put(b.At, low + .22f), r * 2, .5f, r * 2, iron ? 0x5b574fu : 0x7b786du, .05f);
            f.Rod(m.Put(b.At, low + .46f), m.Put(b.At, low + .62f), r * .96f, r * .82f, stone, kind, 14, false);
            int drums = Max1((int)(h / 1.5f));
            // The drums are set on lime, a little in from the face. Without it
            // the sky would shine through every joint. It also throws the
            // shadow for all of them, two fingers thinner than the column.
            f.Rod(m.Put(b.At, low + .6f), m.Put(b.At, b.Top - .5f), r * .72f, r * .66f, Dye(stone, 0x2e2c27, .7f), Matte, 10, false, false);
            for (int i = 0; i < drums; i++)
            {
                float y0 = low + .62f + (h - 1.2f) * i / drums, y1 = low + .62f + (h - 1.2f) * (i + 1) / drums - .015f;
                float t0 = .8f - .1f * i / drums, t1 = .8f - .1f * (i + 1) / drums;
                m.Fine.Rod(m.Put(b.At, y0), m.Put(b.At, y1), r * t0, r * t1, Dye(stone, 0x55564e, .3f * m.Roll()), kind, 14, false, false);
                if (iron) m.Fine.Rod(m.Put(b.At, y1 - .08f), m.Put(b.At, y1), r * t1 + .05f, r * t1 + .05f, Bronze, Metal, 14);
            }
            f.Rod(m.Put(b.At, b.Top - .58f), m.Put(b.At, b.Top - .3f), r * .7f, r * .98f, stone, kind, 14, false, false);
            f.Masonry(m.Put(b.At, b.Top - .16f), r * 2, .3f, r * 2, stone, .04f);
            if (!rubbed) return;
            float luck = 5 * Rules.Unit(m.Seed, (ulong)(8370 + (int)Round(b.At.X + 64 * b.At.Z))), foot = m.Put(b.At, low + .50f).Y;
            Aged(f, first, null, foot, .7f, luck);
            Aged(m.Fine, fine, null, foot, .7f, luck);
        }

        // What they had for figures and columns, out of the same ground. Nobody
        // has rubbed them for a long time, and they are only a little paler than the walls.
        static uint Marble(Mason m) => Dye(MazeStone.Fresh(m.Rock), 0xaaa394, .7f);

        // What the years leave on marble in the halls: dirt in every fold and
        // below every edge, and a little moss at the foot. Heights as below.
        static void Aged(Fittings of, int first, float[] folds, float foot, float climbs, float luck)
        {
            const uint moss = 0x46561a, dirt = 0x35322a;
            for (int i = first; i < of.Vertices.Count; i++)
            {
                var v = of.Vertices[i];
                if (v.Material != Fired) continue;
                Vector3 p = v.Position;
                float patch = .5f + .25f * Sin(17 * p.X + 7 * p.Y + 3 * luck) + .25f * Sin(15 * p.Z - 13 * p.Y + 5 * luck);
                float low = Rules.Clamp(1 - (p.Y - foot) / climbs, 0, 1), flat = Rules.Clamp((v.Normal.Y - .25f) / .6f, 0, 1), under = Rules.Clamp(-v.Normal.Y * 1.3f - .15f, 0, 1);
                float dark = Rules.Clamp((folds == null ? 0 : .60f * folds[i - first]) + .55f * under + .20f * patch * (1 - flat) + .15f * low, 0, .8f);
                float green = Rules.Clamp((.75f * low + .25f * flat) * (.10f + 1.35f * patch) - .16f, 0, .7f);
                of.Vertices[i] = new Vertex(p, v.Normal, Dye(Dye(v.Color, dirt, dark), moss, green), Fired, Finishes.Veined);
            }
        }

        // How deep each corner lies between those beside it, 0 to 1, and in a
        // figure how dark it is right below the sleeves and the hood.
        static float[] Folds(Fittings of)
        {
            var deep = new float[of.Vertices.Count];
            var beside = new int[deep.Length];
            for (int i = 0; i < of.Indices.Count; i++)
            {
                int a = of.Indices[i], b = of.Indices[i % 3 == 2 ? i - 2 : i + 1];
                Vector3 way = of.Vertices[b].Position - of.Vertices[a].Position;
                float far = way.Length();
                if (far < 1e-5f) continue;
                deep[a] += Vector3.Dot(of.Vertices[a].Normal, way) / far; beside[a]++;
                deep[b] -= Vector3.Dot(of.Vertices[b].Normal, way) / far; beside[b]++;
            }
            for (int i = 0; i < deep.Length; i++)
            {
                Vector3 p = of.Vertices[i].Position;
                float front = Rules.Clamp(p.Z / .12f, 0, 1), sleeves = (p.Y - 1.00f) / .09f, hood = (p.Y - 1.42f) / .05f;
                deep[i] = Rules.Clamp(2.4f * deep[i] / Max1(beside[i]) - .04f + front * (.55f * Exp(-sleeves * sleeves) + .45f * Exp(-hood * hood)), 0, 1);
            }
            return deep;
        }

        // What stood outside all the while: the stone of the walls, gone grey.
        static uint Garden(Mason m) => Dye(MazeStone.Fresh(m.Rock), 0x5f5e56, .55f);

        // What the years leave on a figure or a bowl in the open. Moss takes
        // whatever lies flat and climbs from the foot, and dirt stays below
        // every edge the rain runs off. Heights are from its own foot.
        static void Weathered(Fittings of, float foot, float climbs, float luck)
        {
            const uint moss = 0x46561a, dirt = 0x35322a;
            for (int i = 0; i < of.Vertices.Count; i++)
            {
                var v = of.Vertices[i];
                if (v.Material != Fired) continue;
                Vector3 p = v.Position;
                float patch = .5f + .25f * Sin(17 * p.X + 7 * p.Y + 3 * luck) + .25f * Sin(15 * p.Z - 13 * p.Y + 5 * luck);
                float low = Rules.Clamp(1 - (p.Y - foot) / climbs, 0, 1), flat = Rules.Clamp((v.Normal.Y - .25f) / .6f, 0, 1), under = Rules.Clamp(-v.Normal.Y * 1.3f - .15f, 0, 1);
                float green = Rules.Clamp((1.05f * low + .70f * flat) * (.10f + 1.35f * patch) - .10f, 0, .9f);
                of.Vertices[i] = new Vertex(p, v.Normal, Dye(Dye(v.Color, dirt, .45f * under + .20f * patch * (1 - flat)), moss, green), Fired);
            }
        }

        static void Statue(Mason m, in Built b, float low)
        {
            var f = m.F;
            float r = b.Half.X, h = b.Top - low, foot = Min(.9f, h * .3f);
            f.Masonry(m.Put(b.At, low + foot * .5f), r * 2, foot, r * 2, 0x7d7b70, .04f);
            f.Masonry(m.Put(b.At, low + foot + .04f), r * 1.8f, .12f, r * 1.8f, 0x8f8c7f, .03f);
            float s = (h - foot) / 2.05f, base_ = foot + .1f;
            var one = new Fittings(); var small = new Fittings();
            bool kept = b.Area == AreaKind.Halls;
            uint stone = kept ? Marble(m) : Garden(m);
            // A long robe with folds in it, bent shoulders and a hood.
            one.Robe(stone);
            one.Cowl(stone, b.Face == 2);
            if (b.Face != 2) small.Hooded(stone);
            // Wide sleeves out of the hood's hem. The hands lie in each other's,
            // or one of them holds up a bowl.
            bool holds = b.Face == 0;
            if (holds)
            {
                one.Bent(stone, Matte, 9, .090f, .058f, new Vector3(.09f, 1.46f, 0), new Vector3(.195f, 1.495f, .015f), new Vector3(.275f, 1.59f, .055f), new Vector3(.318f, 1.73f, .115f), new Vector3(.338f, 1.89f, .19f));
                small.Hands(stone);
            }
            foreach (int e in Sides)
            {
                if (holds && e > 0) continue;
                Vector3 On(float x, float y, float z) => new Vector3(e * x, y, z);
                one.Bent(stone, Matte, 9, e > 0 ? .088f : .086f, e > 0 ? .088f : holds ? .079f : .060f, On(.12f, 1.47f, 0), On(.235f, 1.42f, .03f), On(.275f, 1.28f, .07f), On(.265f, 1.16f, .13f), On(.15f, e > 0 ? 1.125f : 1.115f, .235f),
                    e > 0 ? On(-.045f, 1.14f, .275f) : holds ? On(.07f, 1.125f, .27f) : On(-.02f, 1.12f, .262f));
            }
            // One sleeve goes into the mouth of the other.
            if (!holds) one.Rod(new Vector3(.02f, 1.137f, .270f), new Vector3(-.0475f, 1.140f, .2755f), .074f, .074f, Dye(stone, 0x2c2b27, .6f), Matte, 9, false);
            if (b.Face == 0) one.Turned(new Vector3(.34f, 1.97f, .22f), 12, Bronze, Metal, (0, 0), (.05f, 0), (.09f, .03f), (.128f, .085f), (.118f, .088f), (.07f, .045f), (0, .035f));
            // Whoever carved a figure rubbed it smooth, so that it stands out from
            // a sawn wall and from its own block.
            foreach (var part in new[] { one, small })
                for (int i = 0; i < part.Vertices.Count; i++) if (part.Vertices[i] is { Material: Matte } v) part.Vertices[i] = new Vertex(v.Position, v.Normal, v.Color, Fired);
            float luck = 5 * Rules.Unit(m.Seed, (ulong)(8350 + (int)Round(b.At.X + 64 * b.At.Z)));
            foreach (var part in new[] { one, small })
                if (kept) Aged(part, 0, Folds(part), .02f, .30f, luck); else Weathered(part, .02f, .34f, luck);
            // It looks at whoever stands in the middle of its court. One in four
            // looks to the nearest way in instead, and none at the wall behind.
            Point see = m.Bay.At - b.At;
            float turn = 0, near = 1e9f;
            if (b.Face == 3)
                for (int d = 0; d < 4; d++)
                {
                    if (!m.Plan.Maze.Open(b.Bay, d)) continue;
                    Point way = m.Bay.At + Maze.Ways[d] * (Maze.Pitch / 2) - b.At;
                    if (way.Length > near) continue;
                    near = way.Length; turn = Rules.Clamp(Atan2(see.Z * way.X - see.X * way.Z, see.X * way.X + see.Z * way.Z), -.9f, .9f);
                }
            var stands = Matrix4x4.CreateScale(Min(s, r * 2.4f), s, Min(s, r * 2.4f)) * Matrix4x4.CreateRotationY(see.Yaw + turn) * Matrix4x4.CreateTranslation(m.Put(b.At, low + base_));
            f.Add(one, stands);
            m.Fine.Add(small, stands);
        }

        static void Plinth(Mason m, in Built b, Sides4 of)
        {
            uint stone = b.Area == AreaKind.Flood ? 0x566462u : 0x8a867bu;
            Shell(m, b, of, b.Top, stone, Matte, DistrictPanels.Stone, 1.2f);
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, b.Top);
                if (!s.Seen) continue;
                m.F.Board(s, 0, s.Height - .07f, .02f, s.Width, .15f, .12f, Dye(stone, 0xb0b0a4, .22f), Matte, .03f);
                if (b.Area != AreaKind.Flood) continue;
                // The mark the water leaves, and what it leaves behind.
                m.F.Panel(s, -s.Width / 2, 0, s.Width / 2, s.Height * .62f, .008f, 0x35463c, Matte, Courses(d));
                for (int i = 0; i < 5; i++) m.F.Lump(s.At(s.Width * (m.Roll() - .5f) * .9f, s.Height * (.2f + .4f * m.Roll()), .02f), new Vector3(.12f, .05f, .05f), 0x4a5c3c, Weave, 6, 4, .3f);
                if (m.Roll() < .5f) m.F.Rod(s.At(s.Width * .3f, s.Height - .28f, .06f), s.At(s.Width * .3f, s.Height - .28f, .1f), .09f, .09f, Iron, Metal, 8);
            }
        }

        static void Steps(Mason m, in Built b)
        {
            Point up = b.Rise.Unit, side = up.Right;
            float run = (b.Rise.X != 0 ? b.Half.X : b.Half.Z) * 2, wide = (b.Rise.X != 0 ? b.Half.Z : b.Half.X) * 2, rise = b.Rise.Length * 2;
            bool timber = b.Area is AreaKind.Alleys or AreaKind.Library or AreaKind.Ruins or AreaKind.Hedges or AreaKind.Garden;
            int n = Max1((int)Ceiling(rise / .24f));
            for (int i = 0; i < n; i++)
            {
                float t = (i + .5f) / n, y = b.Top + rise * (t - .5f) + rise * .5f / n;
                Point at = b.At + up * (run * (t - .5f));
                float low = Max(b.Bottom, m.Ground(at) - .2f), tread = run / n;
                if (y < low + .05f) continue;
                if (timber)
                {
                    m.F.Block(m.Put(at, y - .03f), b.Rise.X != 0 ? tread + .04f : wide, .06f, b.Rise.X != 0 ? wide : tread + .04f, i % 2 == 0 ? 0x7a6040u : 0x6c5438u, Wood);
                    if (i % 3 == 0) foreach (int e in Sides) m.F.Block(m.Put(at + side * (e * (wide / 2 - .06f)), (low + y) / 2 - .03f), .1f, y - low, .1f, Oak, Wood);
                }
                else m.F.Masonry(m.Put(at, (low + y) / 2), b.Rise.X != 0 ? tread : wide, y - low, b.Rise.X != 0 ? wide : tread, i % 2 == 0 ? 0x7c7a70u : 0x716f67u, .02f);
            }
            if (!timber) return;
            foreach (int e in Sides)
            {
                Vector3 a = m.Put(b.At - up * (run / 2) + side * (e * (wide / 2 - .05f)), b.Top - rise / 2 - .12f), c = m.Put(b.At + up * (run / 2) + side * (e * (wide / 2 - .05f)), b.Top + rise / 2 - .12f);
                m.F.Rod(a, c, .08f, .08f, Oak, Wood, 4);
            }
        }

        static void Planter(Mason m, in Built b, Sides4 of)
        {
            Shell(m, b, of, b.Top - .1f, 0x938468, Matte, DistrictPanels.Stone, 1.1f);
            var h = b.Half;
            for (int d = 0; d < 4; d++) { var s = of(d, b.Top); m.F.Board(s, 0, s.Height - .06f, -.08f, s.Width, .13f, .2f, 0xa89a7c, Matte, .03f); }
            // Filled to the coping, which has no back to be seen. The coping
            // falls outwards, so the earth stops under the inner half of it.
            float soil = b.Top - .01f, wide = h.X - .12f, deep = h.Z - .12f;
            m.F.Flat(m.Put(b.At + new Point(-wide, -deep), soil), m.Put(b.At + new Point(wide, -deep), soil), m.Put(b.At + new Point(wide, deep), soil),
                m.Put(b.At + new Point(-wide, deep), soil), 0x5c4a36, Finishes.SoilClad);
            // Nobody has weeded here. One sort has the upper hand in each bed.
            var luck = new Luck(Rules.Stream(m.Seed, (ulong)(long)Round(b.At.X * 8 + b.At.Z * 4096) ^ 0x426564));
            var sound = HedgeLook.Of(m.Plan.Theme);
            int plants = (int)(h.X * h.Z * 9) + 3;
            for (int k = 0; k < plants; k++)
            {
                // The coping is .18 m wide on the inside, and a clump needs room for its feet.
                var p = b.At + new Point((luck.Roll() * 2 - 1) * Max(.1f, h.X - .36f), (luck.Roll() * 2 - 1) * Max(.1f, h.Z - .36f));
                var sprig = new Sprig(Vector3.Lerp(sound.Sound, sound.Sick, luck.Roll() * sound.Share) * 1.15f, luck.Between(.6f, .95f), 0) { Sway = .5f };
                float tall = luck.Between(.8f, 1.35f);
                var kind = luck.Roll() < sound.Bare ? LeafKind.Twig : luck.Roll() < .62f ? LeafKind.Flower : luck.Roll() < .5f ? LeafKind.Shrub : LeafKind.Fern;
                if (sound.Winter && kind == LeafKind.Fern) sprig.Dye = sound.Sick;
                if (sound.Winter && kind == LeafKind.Flower) { kind = luck.Roll() < .5f ? LeafKind.Twig : LeafKind.Grass; sprig.Dye = HedgeLook.Straw; }
                // A tuft of grass is cut off straight at its foot, two fifths as wide as it is tall.
                float size = tall * (kind == LeafKind.Flower ? 1.35f : kind == LeafKind.Grass ? .45f : .8f);
                Mantle.Clump(m.Bed.Cards, kind, m.Put(p, soil - (kind == LeafKind.Flower ? .005f : .05f)), size, kind == LeafKind.Flower ? 4 : 3, .5f, sprig, ref luck);
            }
        }

        // A fountain: a pool with eight sides, a foot to it and a coping round
        // the top, and a turned bowl on a stem that ran over into it.
        static void Basin(Mason m, in Built b, float low)
        {
            float r = b.Half.X, h = b.Top - low;
            const uint stone = 0x938a76, worn = 0xa99f88, still = 0x45442c;
            Vector3 c = m.Put(b.At, low);
            const int n = 8;
            var side = new (float K, float Y)[]
            {
                (1.02f, 0), (1.02f, .11f), (.97f, .15f), (.97f, h - .13f), (1.02f, h - .10f), (1.02f, h - .025f), (.995f, h), (.80f, h), (.785f, h - .02f), (.785f, h - .25f)
            };
            for (int i = 0; i < n; i++)
            {
                float a = 2 * PI * (i + .5f) / n, e = 2 * PI * (i + 1.5f) / n;
                Vector3 P(float t, float k, float y) => c + new Vector3(Sin(t) * r * k, y, Cos(t) * r * k);
                uint cope = Dye(worn, stone, .7f * Rules.Unit(m.Seed, (ulong)(8300 + i)));
                for (int k = 0; k + 1 < side.Length; k++)
                {
                    var (from, to) = (side[k], side[k + 1]);
                    m.F.Face(P(a, from.K, from.Y), P(e, from.K, from.Y), P(e, to.K, to.Y), k > 7 ? 0x6f6a5au : k > 2 ? cope : stone, Matte, P(a, to.K, to.Y), k == 2 ? Courses(i) : (byte)0);
                }
                m.F.Face(c + Y * (h - .16f), P(a, .79f, h - .16f), P(e, .79f, h - .16f), still, Metal, null, DistrictPanels.Rill);
            }
            Vector3 up = c + Y * h;
            // Stem and bowl were turned from one stone, no higher than a table,
            // so that whoever stands here sees what comes round the other side.
            var bowl = new (float R, float Y)[]
            {
                (.170f, -.22f), (.165f, -.13f), (.120f, -.085f), (.088f, -.03f), (.082f, .03f), (.104f, .075f), (.122f, .09f), (.116f, .108f), (.190f, .130f), (.285f, .168f), (.352f, .216f), (.378f, .250f), (.376f, .268f), (.360f, .275f), (.342f, .268f), (.325f, .238f)
            };
            var tazza = new Fittings();
            tazza.Skin(28, bowl.Length - 1, (u, v) =>
            {
                float t = Rules.Clamp(v, 0, 1) * (bowl.Length - 1); int k = (int)Min(t, bowl.Length - 2); t -= k;
                float wide = bowl[k].R + (bowl[k + 1].R - bowl[k].R) * t, high = bowl[k].Y + (bowl[k + 1].Y - bowl[k].Y) * t;
                return new Vector3(Sin(2 * PI * u) * wide, high, Cos(2 * PI * u) * wide);
            }, (u, v) => Garden(m), Fired, false);
            Weathered(tazza, -.16f, .20f, 5 * Rules.Unit(m.Seed, (ulong)(8310 + (int)Round(b.At.X + 64 * b.At.Z))));
            m.F.Add(tazza, up);
            for (int i = 0; i < 14; i++)
            {
                float a = 2 * PI * i / 14, e = 2 * PI * (i + 1) / 14;
                m.F.Face(up + Y * .255f, up + new Vector3(Sin(a) * .345f, .255f, Cos(a) * .345f), up + new Vector3(Sin(e) * .345f, .255f, Cos(e) * .345f), still, Metal, null, DistrictPanels.Rill);
            }
            if (b.Face < 2)
                m.F.Turned(up, 10, Dye(Drowned, Verdigris, .45f), Metal, (.060f, .24f), (.056f, .272f), (.028f, .29f), (.021f, .325f), (.040f, .356f), (.045f, .38f), (.032f, .405f), (.016f, .415f), (.014f, .438f), (0, .44f));
        }

        // What is left of a house front. It was built thicker at the foot, and
        // some of its facing has dropped out and shows the rubble inside. It
        // never stands lower than the box that stops a sword, and the foot
        // spreads less than a hand's breadth beyond it.
        // What is left of the roofs. Every house leant on the wall of the maze,
        // so its rafters ran from the front up to that. Only a front that still
        // stands above a man's head carries any.
        static void Roofs(Mason m, List<Built> built)
        {
            const float pitch = .52f, wall = 5.55f, stands = 1.85f;
            var roofed = new int[4];
            for (int i = 0; i < built.Count; i++)
            {
                var b = built[i];
                if (b.Kind != BuiltKind.Ruin || b.Top - m.Ground(b.At) < stands) continue;
                int along = b.Half.X > b.Half.Z ? 1 : 2;
                Point off = b.At - m.Bay.At;
                float away = along == 1 ? off.Z : off.X, run = wall - Abs(away), length = Max(b.Half.X, b.Half.Z) * 2;
                int corner = (off.X > 0 ? 1 : 0) | (off.Z > 0 ? 2 : 0);
                if (run < 1.3f || run > 4.6f || roofed[corner] != 0 && roofed[corner] != along) continue;
                Point back = along == 1 ? new Point(0, Sign(away)) : new Point(Sign(away), 0), mid = b.At + back * (run / 2);
                // Whoever laid a floor up there took the roof down first.
                bool floored = false;
                foreach (var c in built)
                    floored |= c.Kind == BuiltKind.Deck && c.Top > b.Top - .2f && Abs(c.At.X - mid.X) < c.Half.X + (along == 1 ? length : run) / 2 && Abs(c.At.Z - mid.Z) < c.Half.Z + (along == 1 ? run : length) / 2;
                if (floored) continue;
                // Every rafter lies on two walls. Where the maze has a gap behind
                // this one, or its wall ends lower, there never was a roof.
                Point side = new Point(Cos(back.Yaw), -Sin(back.Yaw));
                float slope = run / Cos(pitch), head = b.Top + run * Tan(pitch) + .25f;
                bool Held(float x)
                {
                    Point at = b.At + back * (run + .35f) + side * x;
                    return Min(m.Plan.Crest(at + side * .3f, back), m.Plan.Crest(at - side * .3f, back)) > head;
                }
                int n = Math.Max(2, (int)Round(length / .62f));
                var stand = new bool[n];
                float first = 0, last = 0;
                int whole = 0;
                for (int k = 0; k < n; k++)
                {
                    float x = (k / (n - 1f) - .5f) * (length - .2f);
                    if (!Held(x) || m.Roll() > .62f) continue;
                    stand[k] = true;
                    if (whole++ == 0) first = x;
                    last = x;
                }
                if (whole > 1)
                {
                    roofed[corner] = along;
                    // Drawn level, with Z up the slope, and tilted as one.
                    var roof = new Fittings();
                    for (int k = 0; k < n; k++)
                    {
                        float x = (k / (n - 1f) - .5f) * (length - .2f);
                        // One that broke still hangs on the purlins.
                        bool broke = !stand[k];
                        if (broke && (x < first || x > last || m.Roll() < .4f)) continue;
                        float from = -.34f - .12f * m.Roll(), to = slope * (broke ? .42f + .25f * m.Roll() : 1);
                        roof.Block(new Vector3(x, .08f, (from + to) / 2), .10f, .15f, to - from, Dye(0x4e4238, 0x6b6052, m.Roll()), Wood, .012f);
                    }
                    for (int k = 0; k < 2; k++)
                        roof.Block(new Vector3((first + last) / 2, .185f, slope * (.36f + .36f * k)), last - first + .3f, .06f, .09f, 0x57493c, Wood, .008f);
                    // Boards next to the wall, where the rain got at them last.
                    for (float x = first - .12f; x < last + .1f;)
                    {
                        float w = .18f + .10f * m.Roll(), reach = slope * (.31f + .24f * m.Roll());
                        if (m.Roll() < .72f) roof.Block(new Vector3(x + w / 2, .232f + .012f * m.Roll(), slope - reach / 2), w - .012f, .026f, reach, Dye(0x4a4036, 0x7a6f60, m.Roll()), Wood, .006f);
                        x += w;
                    }
                    m.F.Add(roof, Matrix4x4.CreateRotationX(-pitch) * Matrix4x4.CreateRotationY(back.Yaw) * Matrix4x4.CreateTranslation(m.Put(b.At, b.Top + .02f)));
                }

                // The other half of the same front carries one end of the lintel.
                for (int k = i + 1; k < built.Count; k++)
                {
                    var c = built[k];
                    Point gap = c.At - b.At;
                    float over = along == 1 ? Abs(gap.X) : Abs(gap.Z), aside = along == 1 ? Abs(gap.Z) : Abs(gap.X), other = Max(c.Half.X, c.Half.Z) * 2, open = over - (length + other) / 2;
                    if (c.Kind != BuiltKind.Ruin || c.Half.X > c.Half.Z != b.Half.X > b.Half.Z || aside > .05f || open < .5f || open > 1.8f || c.Top - m.Ground(c.At) < stands) continue;
                    float reach = open + .5f, high = Min(b.Top, c.Top) - .02f;
                    Point door = b.At + gap * ((length / 2 + open / 2) / over);
                    m.F.Block(m.Put(door, high), along == 1 ? reach : .26f, .20f, along == 1 ? .26f : reach, 0x4b3f34, Wood, .015f);
                }
            }
        }

        static void Ruin(Mason m, in Built b, Sides4 of)
        {
            const float batter = .09f, lean = .018f, sill = 1, lintel = 1.75f, half = .3f, core = .17f;
            bool alongX = b.Half.X > b.Half.Z;
            float length = Max(b.Half.X, b.Half.Z) * 2, thick = Min(b.Half.X, b.Half.Z) * 2, tall = b.Top - .02f;
            uint stone = b.Area == AreaKind.Ruins ? 0x8a7d6cu : 0x85827au;
            stone = Dye(stone, b.Face % 2 == 0 ? 0x6a5a48u : 0x9a9a86u, .4f * m.Roll());
            bool window = b.Area == AreaKind.Ruins && length >= 1.4f && b.Top - m.Ground(b.At) >= 1.9f;
            uint rubble = Dye(stone, 0x4a443a, .5f);
            var set = MazeStone.Set(b.Area);
            float worst = 0, hurt = 0;
            int torn = -1;
            // The batter counts from the floors of the courts round about, so
            // that two lengths of wall lie in one plane where they meet. At
            // the border of a court the next length carries on from there.
            Point box = b.Half, near = b.At - box, middle = m.Bay.At;
            float f00 = CourtFloor(m.Plan.Maze, near), f10 = CourtFloor(m.Plan.Maze, near + new Point(2 * box.X, 0)), f01 = CourtFloor(m.Plan.Maze, near + new Point(0, 2 * box.Z)), f11 = CourtFloor(m.Plan.Maze, b.At + box);
            float Out(Vector3 at, Vector3 way)
            {
                Point q = new Point(at.X + m.Origin.X, at.Z + m.Origin.Z);
                if ((q.X - middle.X) * way.X + (q.Z - middle.Z) * way.Z > Maze.Pitch * .5f - .05f) return 0;
                float u = (q.X - near.X) / (2 * box.X), v = (q.Z - near.Z) / (2 * box.Z);
                float floor = (f00 + (f10 - f00) * u) * (1 - v) + (f01 + (f11 - f01) * u) * v;
                return batter - lean * (at.Y + m.Origin.Y - floor);
            }
            Vector3 On(in Side t, float x, float y, float z = 0)
            {
                float most = t.Width / 2, way = x < 0 ? -1 : 1;
                return t.At(x + x / most * Out(t.At(way * most, y), t.Along * way), y, Out(t.At(x, y), t.Out) + z);
            }
            for (int d = 0; d < 4; d++)
            {
                Side s = of(d, tall), other = of((d + 2) & 3, tall);
                float w = s.Width, h = s.Height;
                var holes = new List<(float X0, float X1, float Y0, float Y1, bool Through)>(3);
                if (window && w > 1.2f) holes.Add((-half, half, sill, lintel, true));
                // Whole stones come away, never half of one.
                var run = Vector3.Cross(Y, s.Out);
                float way = Vector3.Dot(run, s.Along), from = Vector3.Dot(run, s.At(0, 0));
                for (int i = 0; i < (int)(w / 1.3f); i++)
                {
                    float x = (m.Roll() - .5f) * (w - .6f), y = .35f + m.Roll() * (h - .6f), chance = m.Roll();
                    if (w < 1.2f || chance > .62f) continue;
                    var (left, right, low, high) = StoneAt(from + way * x, s.At(0, y).Y, set);
                    float y0 = low - s.At(0, 0).Y, y1 = high - s.At(0, 0).Y, x0 = (left - from) * way, x1 = (right - from) * way;
                    if (x0 > x1) (x0, x1) = (x1, x0);
                    if (x0 < -w / 2 + .12f || x1 > w / 2 - .12f || y0 < .05f || y1 > h - .08f || x1 - x0 < .2f) continue;
                    bool clear = true;
                    foreach (var o in holes) clear &= x1 < o.X0 - .14f || x0 > o.X1 + .14f;
                    if (!clear) continue;
                    holes.Add((x0, x1, y0, y1, false));
                    if (s.Seen && y0 > hurt) { hurt = y0; worst = (x0 + x1) / 2; torn = d; }
                }
                holes.Sort((p, q) => p.X0.CompareTo(q.X0));
                void Wall(in Side t, float x0, float x1, float y0, float y1) => m.F.Laid(On(t, x0, y0), On(t, x1, y0), On(t, x1, y1), On(t, x0, y1), t.Out, stone);
                float at = -w / 2;
                foreach (var o in holes)
                {
                    Wall(s, at, o.X0, 0, h); Wall(s, o.X0, o.X1, 0, o.Y0); Wall(s, o.X0, o.X1, o.Y1, h);
                    at = o.X1;
                    if (o.Through && d >= 2) continue;
                    // The sides of the hole: right through the wall, or in to the rubble.
                    Vector3 In(float x, float y) => o.Through ? On(other, -x, y) : On(s, x, y, -core - batter);
                    Vector3 mid = (On(s, o.X0, o.Y0) + On(s, o.X1, o.Y1)) / 2;
                    for (int k = 0; k < 4; k++)
                    {
                        (float x, float y) p = k is 0 or 3 ? (o.X0, k == 0 ? o.Y0 : o.Y1) : (o.X1, k == 1 ? o.Y0 : o.Y1);
                        int e = (k + 1) & 3;
                        (float x, float y) q = e is 0 or 3 ? (o.X0, e == 0 ? o.Y0 : o.Y1) : (o.X1, e == 1 ? o.Y0 : o.Y1);
                        Vector3 g = On(s, p.x, p.y), r = On(s, q.x, q.y);
                        m.F.Laid(g, r, In(q.x, q.y), In(p.x, p.y), mid - (g + r) / 2, Dye(stone, 0x5a5348, .4f), o.Through ? Matte : RubbleClad);
                    }
                    if (!o.Through) m.F.Laid(In(o.X0, o.Y0), In(o.X1, o.Y0), In(o.X1, o.Y1), In(o.X0, o.Y1), s.Out, rubble, RubbleClad);
                }
                Wall(s, at, w / 2, 0, h);
                if (!window || w <= 1.2f) continue;
                // The lintel is still up, and the sill. Somebody nailed a few of them shut.
                m.F.Board(s, 0, lintel + .07f, .02f, .92f, .14f, .1f, Heart);
                m.F.Board(s, 0, sill - .05f, .05f, .84f, .1f, .14f, 0x9c927e, Matte);
                if (d < 2 && m.Roll() < .3f) Boarded(m, s, 0, (sill + lintel) / 2, half * 2, lintel - sill, .10f);
            }
            var h0 = b.Half;
            // Facing on both sides of a core of field stone and old lime.
            m.F.Flat(m.Put(b.At + new Point(-h0.X, -h0.Z), tall), m.Put(b.At + new Point(h0.X, -h0.Z), tall), m.Put(b.At + h0, tall), m.Put(b.At + new Point(-h0.X, h0.Z), tall), rubble, RubbleClad);
            var end = new Point(alongX ? length / 2 : 0, alongX ? 0 : length / 2);
            ulong key = Rules.Stream(m.Seed, (ulong)(long)Round(b.At.X * 8 + b.At.Z * 4096));
            m.F.BrokenTop(m.Put(b.At - end, tall), m.Put(b.At + end, tall), thick, b.Face == 3 ? .4f : .62f, stone, key);
            var luck = new Luck(key ^ 0x546f70);
            var sound = HedgeLook.Of(m.Plan.Theme);
            for (float t = .3f; t < length; t += .5f)
                if (luck.Roll() < .42f)
                    Mantle.Clump(m.Bed.Cards, sound.InBed(luck.Roll() < sound.Bare ? LeafKind.Twig : luck.Roll() < .4f ? LeafKind.Fern : luck.Roll() < .5f ? LeafKind.Grass : LeafKind.Flower),
                        m.Put(b.At + end * (2 * t / length - 1), tall - .22f), luck.Between(.6f, 1), 3, .6f,
                        new Sprig(Vector3.Lerp(sound.Sound, sound.Sick, luck.Roll() * sound.Share), .9f, 0) { Sway = .6f }, ref luck);
            // Ivy has the wall from both sides, and leaves the window alone.
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, tall);
                if (s.Width < 1.6f || tall - m.Ground(b.At) < 1.2f) continue;
                float high = Out(s.At(0, s.Height), s.Out);
                MantleGrowth.Over(m.Bed, m.Plan.Theme, s.At(0, 0, high), s.Along, s.Out, s.Width / 2, s.Height, window, key + (ulong)d, lean * s.Height);
            }
            // What fell lies under the gap it left, close in against the wall.
            if (torn >= 0 && hurt > .6f) Heap(m, of(torn, tall), worst, 4 + (int)(m.Roll() * 4), stone, Rules.Stream(key, 77));
        }

        // The height of the courts' floors at any place, even from one to the next.
        static float CourtFloor(Maze maze, Point p)
        {
            float x = p.X / Maze.Pitch, z = p.Z / Maze.Pitch, sum = 0, weight = 0;
            int x0 = (int)MathF.Floor(x), z0 = (int)MathF.Floor(z);
            for (int i = 0; i < 4; i++)
            {
                int cx = x0 + (i & 1), cz = z0 + (i >> 1), bay = maze.Find(new Point(cx, cz) * Maze.Pitch);
                float share = (1 - Abs(x - cx)) * (1 - Abs(z - cz));
                if (bay < 0 || share <= 0) continue;
                sum += share * maze.Bays[bay].Y; weight += share;
            }
            return weight > 0 ? sum / weight : 0;
        }

        // Fallen stones, the big ones nearest the wall. Low enough to step over.
        static void Heap(Mason m, in Side s, float x, int count, uint stone, ulong key)
        {
            for (int i = 0; i < count; i++)
            {
                ulong id = Rules.Stream(key, (ulong)i);
                float away = .16f + .42f * Rules.Unit(id, 1), size = (.34f - .3f * (away - .16f)) * (.65f + .5f * Rules.Unit(id, 2));
                var at = s.At(x + 1.5f * (Rules.Unit(id, 3) - .5f), 0, away);
                at.Y = m.Ground(new Point(at.X + m.Origin.X, at.Z + m.Origin.Z)) - m.Origin.Y - size * .18f;
                var block = new Fittings();
                block.OldBlock(default, size * 1.25f, size * .75f, size, stone, id);
                m.F.Add(block, at, 2 * PI * Rules.Unit(id, 4), .4f * (Rules.Unit(id, 5) - .5f), .5f * (Rules.Unit(id, 6) - .5f));
            }
        }

        // Boards across an opening, nailed up in a hurry.
        static void Boarded(Mason m, in Side s, float x, float y, float w, float h, float z)
        {
            int n = Max1((int)Round(h / .26f));
            for (int i = 0; i < n; i++)
            {
                if (n > 2 && m.Roll() < .22f) continue;
                float at = y + h * ((i + .5f) / n - .5f), lean = .16f * (m.Roll() - .5f), over = w / 2 + .08f + .10f * m.Roll();
                Plank(m, s, x - over, at - lean, x + over, at + lean, z + .012f * (i & 1), .17f + .05f * m.Roll(), .028f, Dye(0x7a6a54, 0x4a3f33, m.Roll()));
            }
        }

        // One board flat against a side, at any angle. Nobody sees its back.
        static void Plank(Mason m, in Side s, float x0, float y0, float x1, float y1, float z, float wide, float thick, uint color)
        {
            Vector3 a = s.At(x0, y0, z), b = s.At(x1, y1, z), way = Vector3.Normalize(b - a), up = Vector3.Cross(s.Out, way) * (wide / 2), o = s.Out * thick;
            uint log = Log(a);
            byte saw = (byte)(log >> 2 & 7), panel = (byte)(DistrictPanels.Timber | (log & 3) << 6);
            void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 t, Vector3 toward)
            {
                if (Vector3.Dot(Vector3.Cross(q - p, r - p), toward) >= 0) m.F.Face(p, q, r, color, Wood, t, panel, saw); else m.F.Face(q, p, t, color, Wood, r, panel, saw);
            }
            Quad(a - up + o, b - up + o, b + up + o, a + up + o, s.Out);
            Quad(a + up, b + up, b + up + o, a + up + o, up);
            Quad(a - up, b - up, b - up + o, a - up + o, -up);
            Quad(a - up, a + up, a + up + o, a - up + o, -way);
            Quad(b - up, b + up, b + up + o, b - up + o, way);
        }

        static void Parapet(Mason m, in Built b, Sides4 of)
        {
            Shell(m, b, of, b.Top, 0x77746b, Matte, DistrictPanels.Stone, .9f);
            for (int d = 0; d < 4; d++) { var s = of(d, b.Top); if (s.Width > .5f) m.F.Board(s, 0, s.Height - .06f, -.02f, s.Width, .14f, .12f, 0x8d897d, Matte, .03f); }
        }

        static void Deck(Mason m, in Built b)
        {
            var f = m.F;
            float w = b.Half.X * 2, d = b.Half.Z * 2;
            bool acrossX = w > d;
            int n = Max1((int)Round((acrossX ? w : d) / .24f));
            // Dirt has filled the joints from below. It throws the shadow for
            // all the boards. Through open joints the sun came as rows of sparks.
            f.Block(m.Put(b.At, b.Top - .045f), w - .04f, .02f, d - .04f, 0x2b241c, Wood);
            for (int i = 0; i < n; i++)
            {
                float t = (acrossX ? w : d) * ((i + .5f) / n - .5f), off = .02f * m.Roll();
                m.Fine.Block(m.Put(b.At, b.Top - .035f - off * .5f) + (acrossX ? new Vector3(t, 0, 0) : new Vector3(0, 0, t)), acrossX ? w / n - .015f : w, .06f, acrossX ? d : d / n - .015f,
                    Dye(0x7a6244, 0x4f4334, .8f * m.Roll()), Wood);
            }
            for (int e = -1; e <= 1; e++)
                f.Block(m.Put(b.At, b.Top - .18f) + (acrossX ? new Vector3(0, 0, e * (d / 2 - .1f)) : new Vector3(e * (w / 2 - .1f), 0, 0)), acrossX ? w : .14f, .2f, acrossX ? .14f : d, Oak, Wood);
        }

        static void Table(Mason m, in Built b, float low)
        {
            var f = m.F;
            float w = b.Half.X * 2, d = b.Half.Z * 2, top = b.Top;
            f.Block(m.Put(b.At, top - .04f), w, .08f, d, 0x5f432c, Wood, .02f);
            foreach (int x in Sides) foreach (int z in Sides) f.Block(m.Put(b.At + new Point(x * (b.Half.X - .1f), z * (b.Half.Z - .1f)), (low + top) / 2 - .04f), .1f, top - low, .1f, 0x4a3323, Wood);
            for (int i = 0; i < 6; i++)
            {
                var at = m.Put(b.At + new Point((m.Roll() - .5f) * w * .75f, (m.Roll() - .5f) * d * .7f), top);
                var pile = new Fittings();
                int high = 1 + (int)(m.Roll() * 3.5f);
                for (int k = 0; k < high; k++) pile.Block(new Vector3(.02f * k, .03f + k * .055f, 0), .2f + .06f * m.Roll(), .05f, .28f, Spines[(int)(m.Roll() * 8.99f)], Weave, .008f);
                f.Add(pile, at, m.Roll() * 3);
            }
            m.Candle(m.Put(b.At, top), .2f);
        }

        // Teeth stand proud of the rim. The hub and the spokes are one piece,
        // drawn with the small things, for the rim's shadow covers theirs.
        void Gear(Side s, float x, float y, float z, float r, int teeth, uint color, float turn, Fittings small)
        {
            Vector3 P(float a, float k, float o) => s.At(x + Sin(a) * k, y + Cos(a) * k, z + o);
            for (int i = 0; i < teeth; i++)
            {
                float a = turn + 2 * PI * i / teeth, step = 2 * PI / teeth;
                float[] at = { a, a + step * .5f, a + step };
                for (int k = 0; k < 2; k++)
                {
                    float o = k == 0 ? r : r * .86f;
                    Vector3 p = P(at[k], o, .07f), q = P(at[k + 1], o, .07f), u = P(at[k + 1], r * .62f, .07f), v = P(at[k], r * .62f, .07f);
                    if (Vector3.Dot(Vector3.Cross(q - p, u - p), s.Out) >= 0) Face(p, q, u, color, Metal, v); else Face(q, p, v, color, Metal, u);
                    Vector3 pb = P(at[k], o, 0), qb = P(at[k + 1], o, 0);
                    if (Vector3.Dot(Vector3.Cross(q - p, qb - p), p - P(0, 0, .07f)) >= 0) Face(p, q, qb, Dye(color, 0x1c1a18, .4f), Metal, pb); else Face(q, p, pb, Dye(color, 0x1c1a18, .4f), Metal, qb);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float a = turn + PI * i / 4;
                small.Rod(P(a, r * .7f, .03f), P(a + PI, r * .7f, .03f), r * .055f, r * .055f, color, Metal, 4, false, false);
            }
            small.Rod(P(0, 0, 0), P(0, 0, .13f), r * .16f, r * .13f, Bronze, Metal, 8);
        }

        static void Engine(Mason m, in Built b, Sides4 of)
        {
            Shell(m, b, of, b.Top, 0x4b453e, Metal, 0, 9);
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, b.Top);
                if (!s.Seen) continue;
                float w = s.Width, h = s.Height;
                foreach (float y in new[] { .12f, h - .1f }) m.F.Board(s, 0, y, .04f, w, .2f, .1f, 0x5f5346, Metal, .02f);
                for (int i = 0; i <= 3; i++) m.F.Board(s, (i / 3f - .5f) * (w - .14f), h / 2, .03f, .12f, h - .3f, .08f, 0x57504a, Metal, .02f);
                float r = Min(h * .42f, w * .24f);
                m.F.Gear(s, -w * .22f, h * .52f, .06f, r, 14, 0x9a7038, m.Roll(), m.Fine);
                m.F.Gear(s, -w * .22f + r * 1.45f, h * .52f + r * .55f, .07f, r * .55f, 9, 0x767c7e, m.Roll(), m.Fine);
                m.F.Gear(s, w * .3f, h * .34f, .05f, r * .5f, 9, 0xa87e42, m.Roll(), m.Fine);
                m.F.Rod(s.At(w * .42f, 0, .1f), s.At(w * .42f, h, .1f), .05f, .05f, 0x8a6a3a, Metal, 7, false, false);
            }
        }

        // The pillar people walk round. The painting on its hidden side is
        // drawn by whatever shows the live run.
        static void Pillar(Mason m, in Built b, Sides4 of)
        {
            Shell(m, b, of, b.Top, 0x7f7a72, Matte, DistrictPanels.Stone, 1.5f);
            for (int d = 0; d < 4; d++)
            {
                var s = of(d, b.Top);
                if (s.Width < 1.05f) continue;
                m.F.Board(s, 0, s.Height - .2f, .04f, s.Width, .3f, .12f, 0x8f8a80, Matte, .04f);
                // Footprints worn into the foot of it, all going one way.
                if (b.Face == 0) for (int i = 0; i < 4; i++) m.F.Symbol((i + d) % 4, s.At((i / 3f - .5f) * s.Width * .7f, 1.5f + .12f * (i % 2)), s.Reading, .16f, 0x9a4a34);
            }
        }

        // ------------------------------------------------------------ warnings

        // Whatever is about to hurt says so in the ground before it does.
        static void Warn(Mason m, in Hazard h)
        {
            var f = m.F;
            var at = m.Put(h.At, h.Y);
            switch (h.Kind)
            {
                case HazardKind.Roots:
                    for (int i = 0; i < 13; i++)
                    {
                        // Out of the ground, over, and back into it.
                        float a = 2 * PI * i / 13 + .3f * m.Roll(), r0 = h.Reach * (.1f + .3f * m.Roll()), r1 = h.Reach * (.75f + .3f * m.Roll()), high = .09f + .16f * m.Roll();
                        Vector3 last = default;
                        for (int k = 0; k <= 5; k++)
                        {
                            float t = k / 5f, r = r0 + (r1 - r0) * t, b = a + .5f * Sin(t * 4 + i);
                            Point p = h.At + new Point(Sin(b), Cos(b)) * r;
                            var q = m.Put(p, m.Ground(p) + high * Sin(PI * t) - .03f);
                            if (k > 0) f.Rod(last, q, .055f * (1.15f - t), .055f * (.95f - t * .8f), i % 3 == 0 ? 0x4a3526u : 0x5b4330u, Wood, 5, false, false);
                            last = q;
                        }
                    }
                    for (int i = 0; i < 9; i++)
                    {
                        float a = m.Roll() * 6.28f, r = h.Reach * m.Roll();
                        Point p = h.At + new Point(Sin(a), Cos(a)) * r;
                        f.Rod(m.Put(p, m.Ground(p)), m.Put(p, m.Ground(p)) + new Vector3(.05f, .16f, .04f), .014f, .001f, 0x9a3a34, Wood, 4, false, false);
                    }
                    break;
                case HazardKind.Bells:
                {
                    var luck = new Luck(Rules.Stream(m.Seed, 0x42656c6c));
                    var sound = HedgeLook.Of(m.Plan.Theme);
                    for (int i = 0; i < 3; i++)
                        Mantle.Clump(m.Bed.Cards, sound.InBed(i == 0 ? LeafKind.Shrub : LeafKind.Flower), at - Y * .08f, i == 0 ? 1.1f : sound.Winter ? .5f : 1.5f, 5, .9f, new Sprig(sound.Sound * 1.1f, .9f, 0) { Sway = .5f }, ref luck);
                    break;
                }
                case HazardKind.Chimney:
                {
                    // Cracked, leaning over the path, with its bricks already below.
                    Point p = h.At + h.Along * -1.9f;
                    var stack = new Fittings();
                    for (int i = 0; i < 9; i++)
                        stack.Masonry(new Vector3(.012f * i * i * .55f, .3f + i * .56f, .03f * Sin(i * 2)), .92f - .03f * i, .55f, .7f - .02f * i, i % 3 == 1 ? 0x7a5646u : 0x8a6450u, .03f);
                    f.Add(stack, m.Put(p, m.Ground(p) - .1f), h.Along.Yaw - PI / 2);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = m.Roll() * 6.28f, r = h.Reach * Sqrt(m.Roll());
                        Point q = h.At + new Point(Sin(a), Cos(a)) * r;
                        var brick = new Fittings();
                        brick.Block(default, .24f, .09f, .12f, i % 2 == 0 ? 0x8a6450u : 0x744e40u, Matte, .012f);
                        f.Add(brick, m.Put(q, m.Ground(q) + .05f), m.Roll() * 3, .3f * (m.Roll() - .5f), .3f * (m.Roll() - .5f));
                    }
                    break;
                }
                case HazardKind.Window:
                    // Yesterday's pots, on the stones under the window.
                    for (int i = 0; i < 9; i++)
                    {
                        float a = m.Roll() * 6.28f, r = h.Reach * Sqrt(m.Roll());
                        Point q = h.At + new Point(Sin(a), Cos(a)) * r;
                        f.Lump(m.Put(q, m.Ground(q) + .05f), new Vector3(.09f, .03f, .07f), i % 2 == 0 ? 0xa0603eu : 0x8a4e34u, Matte, 5, 4, .4f, (ulong)i);
                    }
                    break;
                case HazardKind.Axe:
                {
                    // The groove it has worn, and the frame it hangs from. Under
                    // an old roof that is a beam close below it, on short posts.
                    float legs = h.Throw + .65f, beam = 2 * legs + .4f, brace = Min(1.05f, legs * .4f);
                    var side = new Vector3(h.Along.X, 0, h.Along.Z);
                    foreach (int e in Sides)
                    {
                        Point q = h.At + h.Along * (e * legs);
                        var foot = m.Put(q, m.Ground(q) - .2f);
                        f.Block(foot + Y * (h.Hang + .2f) * .5f, .34f, h.Hang + .2f, .34f, 0x4d3a29, Wood, .03f);
                        f.Rod(foot + Y * (h.Hang + .05f - brace), foot + Y * h.Hang - side * (e * brace), .09f, .09f, 0x4d3a29, Wood, 5);
                    }
                    f.Block(at + Y * h.Hang, Abs(h.Along.X) > .5f ? beam : .4f, .4f, Abs(h.Along.X) > .5f ? .4f : beam, 0x4d3a29, Wood, .03f);
                    var floor = Levelled(m);
                    for (int i = -5; i <= 5 && floor == null; i++)
                    {
                        Point q = h.At + h.Along * (i * .5f);
                        f.Lump(m.Put(q, m.Ground(q) + .045f), new Vector3(.27f, .012f, .27f), 0x3a3630, Matte, 7, 3);
                    }
                    // On flags it is one long scar, widest where it swings lowest.
                    Point low = h.At, sweep = h.Along;
                    for (int i = -9; i < 9 && floor != null; i++)
                    {
                        Vector3 On(int k, int e)
                        {
                            float t = k / 9f;
                            Point q = low + sweep * (t * 2.7f) + sweep.Right * (e * (.012f + .10f * Sqrt(1 - t * t)));
                            return m.Put(q, floor.Over(q) + .006f);
                        }
                        f.Flat(On(i, -1), On(i + 1, -1), On(i + 1, 1), On(i, 1), 0x35312b, Matte);
                    }
                    break;
                }
            }
        }
    }
}
