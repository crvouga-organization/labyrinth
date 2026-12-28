using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public enum StoneSite : byte { Field, Foot, Scree, Brook, Head, Surf }

    // One loose rock too big to step over.
    public readonly struct Stone
    {
        public readonly Point At;
        public readonly float Y, Yaw, Size, Radius, Top;    // metres, Radius is its widest reach
        public readonly short Part;                         // a scan in the pack
        public readonly StoneSite Site;
        internal Stone(Point at, float y, float yaw, float size, in Scan scan, int part, StoneSite site)
        {
            At = at; Y = y; Yaw = yaw; Size = size; Part = (short)part; Site = site;
            Radius = scan.Radius * size; Top = y + scan.Height * size;
        }

        // A place on the part, in its own metres before scaling.
        internal Point Around(float x, float z)
        {
            float s = Sin(Yaw), c = Cos(Yaw);
            return At + new Point(x * c + z * s, z * c - x * s) * Size;
        }
    }

    // The upright cylinder that everybody walks round. A long rock has a few.
    public readonly struct StoneBody
    {
        public readonly Point At;
        public readonly float Radius, Y, Top;
        internal StoneBody(Point at, float radius, float y, float top) { At = at; Radius = radius; Y = y; Top = top; }
    }

    // Rocks that came down from a cliff, that a brook has washed bare or that
    // the sea has broken from a headland. Worked out from the chart on every
    // host, never sent and never saved. Runs of the first edition have none.
    // Roads, doors, landings, finds and lairs keep their room.
    public sealed class Stones
    {
        public const float Knee = .45f;
        const int Tile = 8;
        public static readonly Stones None = new Stones();
        static readonly ConditionalWeakTable<RunPlan, Stones> laid = new ConditionalWeakTable<RunPlan, Stones>();
        readonly List<Stone> stones = new List<Stone>();
        readonly List<StoneBody> bodies = new List<StoneBody>();
        readonly Dictionary<long, List<int>> tiles = new Dictionary<long, List<int>>();
        public IReadOnlyList<Stone> All { get; }
        public IReadOnlyList<StoneBody> Bodies { get; }

        Stones() { All = stones.AsReadOnly(); Bodies = bodies.AsReadOnly(); }

        public static Stones For(IIsland island, RunPlan plan)
        {
            if (plan == null || plan.Edition < 2 || !(island is ILayeredIsland { Atlas: { Land: { } } }) || Scans.Of(ScanKind.Boulder).Count == 0) return None;
            return laid.TryGetValue(plan, out var stones) ? stones : LayOnce(island, plan);
        }

        // Keep the closure over the island out of every walking contact.
        static Stones LayOnce(IIsland island, RunPlan plan) => laid.GetValue(plan, p => new Stones(island, p));

        static long Key(int x, int z) => ((long)x << 32) | unchecked((uint)z * 397u);

        Stones(IIsland island, RunPlan plan) : this()
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            var frame = ((ILayeredIsland)island).Frame;
            var ground = new Pitches(island);
            var woods = Woods.For(island, plan);
            var harbor = island.Port.Harbor;
            foreach (var spot in plan.Spots) ground.Keep(spot.At, spot.Solid + 2.4f);
            if (plan.Hut is WoodlandHut hut)
            {
                ground.Keep(hut.Center, WoodlandHut.Pad + .35f);
                ground.Keep(hut.Foot, WoodlandHut.Reach + .55f);
            }
            foreach (var den in plan.Lairs) ground.Keep(den.At, 2.4f);
            foreach (var p in new[] { plan.Arena, island.Works.Entrance.Center }) ground.Keep(p, 9);
            for (int k = 0; k <= 8; k++) ground.Keep(harbor.Ship * (k / 8f) + harbor.Landing * (1 - k / 8f), 9);
            const int side = SurveyGrid.Side;
            for (int j = 2; j < side - 2; j++)
            for (int i = 2; i < side - 2; i++)
            {
                int cell = j * side + i;
                var land = atlas.Land[cell];
                // Read the whole cell once. Most of the sea and the meadow end here.
                if (land.BedCm < Harbor.Sea * 100 - 180) continue;
                float chance = Kind(atlas.Land, cell, land, out var site);
                if (chance <= 0) continue;
                for (int n = 0; n < 2; n++)
                {
                    ulong key = Rules.Stream(island.Seed ^ 0x53544f4e45UL, (ulong)(2 * cell + n));
                    if (Rules.Unit(key, 1) >= chance) continue;
                    Point geo = SurveyGrid.At(cell) + new Point(Rules.Unit(key, 2) - .5f, Rules.Unit(key, 3) - .5f) * SurveyGrid.Step;
                    Lay(island, plan, ground, woods, frame.ToWorld(geo), key, site);
                }
            }
        }

        // How likely a rock is on this piece of land, and why it lies there.
        static float Kind(LayerMap<LandCell> land, int cell, in LandCell here, out StoneSite site)
        {
            const Landform steep = Landform.Cliff | Landform.Canyon | Landform.Ravine;
            float above = here.Height - Harbor.Sea;
            int cliffs = 0, heads = 0;
            float climb = 0;
            for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
            {
                var other = land[cell + j * SurveyGrid.Side + i];
                if ((other.Form & steep) != 0 && other.Height > here.Height + .8f) cliffs++;
                if ((other.Form & Landform.Headland) != 0) heads++;
                climb = Max(climb, other.Height - here.Height);
            }
            bool brook = (here.Form & Landform.Channel) != 0 && here.WaterCm > Harbor.Sea * 100 + 6;
            site = StoneSite.Field;
            if (brook) { site = StoneSite.Brook; return .10f; }
            if (above < -.15f)
            {
                site = StoneSite.Surf;
                return above > -1.7f && (heads > 4 || cliffs > 1) ? .20f : 0;
            }
            if (above < 2.6f && heads > 6) { site = StoneSite.Head; return .24f; }
            if ((here.Form & Landform.Talus) != 0) { site = StoneSite.Scree; return .26f; }
            if ((here.Form & steep) == 0 && here.Slope < .7f && cliffs > 0 && climb > 2.4f) { site = StoneSite.Foot; return Min(.34f, .08f + .03f * cliffs); }
            if ((here.Form & Landform.Beach) != 0) return 0;
            return here.SoilCm < 30 && above > 2 ? .035f : above > 2 ? .006f : 0;
        }

        // The shore has three rocks and the pack two. The flat one went under in
        // sand and grass so often that one island in four had it. Wherever it
        // lay it still lies, with the same contacts. The long one is drawn there.
        static readonly Scan Flat = new Scan("coast-rocks-b", ScanKind.CoastRock, -2.189f, -0.152f, -4.898f, 1.991f, 0.958f, 5.208f, 5.207f, false, 3000);

        void Lay(IIsland island, RunPlan plan, Pitches ground, Woods woods, Point at, ulong key, StoneSite site)
        {
            var kind = site is StoneSite.Head or StoneSite.Surf && Scans.Of(ScanKind.CoastRock).Count > 0 ? ScanKind.CoastRock : ScanKind.Boulder;
            uint pick = (uint)(Rules.Stream(key, 4) >> 32);
            bool flat = kind == ScanKind.CoastRock && pick % 3 == 1;
            int part = kind == ScanKind.CoastRock ? Scans.Of(kind).First + (pick % 3 == 0 ? 0 : 1) : Scans.Pick(kind, pick);
            ref readonly var scan = ref (flat ? ref Flat : ref Scans.At(part));
            // Many small ones, a few that tower.
            float tall = site switch { StoneSite.Brook => .55f, StoneSite.Field => .7f, StoneSite.Surf => .95f, _ => 1.0f };
            float draw = Rules.Unit(key, 5), high = tall * (.55f + .6f * draw + 1.5f * draw * draw * draw * draw);
            // A slab from the shore is far longer than it is high.
            float size = Rules.Clamp(high / scan.Height, .3f, Min(1.9f, 3.1f / scan.Radius));
            float radius = scan.Radius * size;
            var here = island.Sample(at);
            float depth = here.Water - here.Y;
            if (here.Wear > .12f || site != StoneSite.Surf && site != StoneSite.Brook && depth > .05f || depth > 1.9f) return;
            if (site == StoneSite.Brook && (depth > .55f || depth < -.5f)) return;
            // Seat it in the lowest ground under its rim, a little sunk.
            float low = here.Y, top = here.Y;
            for (int k = 0; k < 6; k++)
            {
                float y = island.Sample(at + Point.Forward(k * PI / 3) * (radius * .6f)).Y;
                low = Min(low, y); top = Max(top, y);
            }
            if (top - low > .9f * radius) return;
            float seat = low * .6f + here.Y * .4f - .08f * size;
            if (seat + scan.Height * size < top + Knee) return;
            if (ground.RoadGap(at) < radius + 1.9f || !ground.Free(at, radius + .7f)) return;
            // A tree, a hedge or a worked stone needs the same room
            // to pass. Account for the reach of moving structures too.
            float aisle = radius + 1.1f;
            if (woods.Meets(at, at, aisle, out _)) return;
            if (plan.Edition >= 3 && plan.Built.Occupied(at, seat, seat + scan.Height * size, aisle)) return;
            foreach (var trail in plan.Trails)
                for (int i = 1; i < trail.Length; i++)
                {
                    Point a = trail[i - 1], ab = trail[i] - a, d = at - a;
                    if ((d - ab * Rules.Clamp(d.Dot(ab) / Max(1e-4f, ab.Squared), 0, 1)).Length < radius + 1.2f) return;
                }
            // A brook must stay wide enough to follow and a slope to cross.
            foreach (int i in Near(at)) if (bodies[i].At.Distance(at) < bodies[i].Radius + radius + (site == StoneSite.Brook ? 1.5f : 1.1f) &&
                                            (site == StoneSite.Brook || Rules.Unit(key, 7) < .7f)) return;
            var stone = new Stone(at, seat, 2 * PI * Rules.Unit(key, 6), size, scan, part, site);
            if (flat)
            {
                // Turned a quarter, so that long lies along long, as long as that
                // was and with its top where the contacts end.
                ref readonly var drawn = ref Scans.At(part);
                float grown = size * Flat.Radius / drawn.Radius;
                stones.Add(new Stone(at, stone.Top - drawn.Height * grown, stone.Yaw + PI / 2, grown, drawn, part, site));
            }
            else stones.Add(stone);
            // Circles along the longer side of its box, as wide as the shorter.
            float wide = scan.MaxX - scan.MinX, deep = scan.MaxZ - scan.MinZ, girth = .5f * Min(wide, deep), length = Max(wide, deep);
            float mx = .5f * (scan.MaxX + scan.MinX), mz = .5f * (scan.MaxZ + scan.MinZ);
            int count = length < 2.6f * girth ? 1 : length < 3.8f * girth ? 2 : 3;
            for (int k = 0; k < count; k++)
            {
                float along = count == 1 ? 0 : (k / (count - 1f) - .5f) * (length - 2 * girth);
                // Its ends are lower than its back.
                float back = stone.Top - (count == 3 && k != 1 ? .2f : 0) * scan.Height * size;
                Add(new StoneBody(stone.Around(mx + (wide > deep ? along : 0), mz + (wide > deep ? 0 : along)), girth * size * .84f, seat, back));
            }
        }

        void Add(StoneBody body)
        {
            int index = bodies.Count;
            bodies.Add(body);
            Point at = body.At;
            float reach = body.Radius;
            for (int x = (int)Floor((at.X - reach) / Tile); x <= (int)Floor((at.X + reach) / Tile); x++)
            for (int z = (int)Floor((at.Z - reach) / Tile); z <= (int)Floor((at.Z + reach) / Tile); z++)
            {
                long key = Key(x, z);
                if (!tiles.TryGetValue(key, out var list) || list == null)
                {
                    tiles[key] = list = new List<int>();
                    // A missing key rules out all nine tiles. A null list
                    // means this tile is empty but a neighbour has a rock.
                    // Another body may later fill the empty tile.
                    for (int j = z - 1; j <= z + 1; j++)
                    for (int i = x - 1; i <= x + 1; i++)
                        tiles.TryAdd(Key(i, j), null);
                }
                list.Add(index);
            }
        }

        // Every body that may stand within a few metres. One can come twice.
        Neighbours Near(Point p) => new Neighbours(this, p);

        struct Neighbours
        {
            readonly Stones all;
            readonly int x, z;
            readonly List<int> centre;
            int tile, at;
            List<int> list;
            public Neighbours(Stones all, Point p)
            {
                this.all = all; x = (int)Floor(p.X / Tile); z = (int)Floor(p.Z / Tile);
                tile = all.tiles.TryGetValue(Key(x, z), out centre) ? -1 : 9;
                at = 0; list = null;
            }
            public Neighbours GetEnumerator() => this;
            public int Current => list[at - 1];
            public bool MoveNext()
            {
                while (list == null || at >= list.Count)
                {
                    if (++tile >= 9) return false;
                    if (tile == 4) list = centre;
                    else all.tiles.TryGetValue(Key(x + tile % 3 - 1, z + tile / 3 - 1), out list);
                    at = 0;
                }
                at++;
                return true;
            }
        }

        // Stands anything here, from the feet up?
        public bool Blocked(Point p, float feet, float pad)
        {
            if (bodies.Count == 0) return false;
            foreach (int i in Near(p))
            {
                var s = bodies[i];
                float reach = s.Radius + pad;
                if (s.Top > feet + Knee * .5f && (p - s.At).Squared < reach * reach) return true;
            }
            return false;
        }

        // The circles a body at p could run into within reach.
        public int Around(Point p, float feet, float reach, StoneBody[] into)
        {
            int n = 0;
            if (bodies.Count == 0) return 0;
            foreach (int i in Near(p))
            {
                var s = bodies[i];
                float room = s.Radius + reach;
                if (n == into.Length || s.Top <= feet + Knee * .5f || feet + 1.7f < s.Y || (p - s.At).Squared > room * room) continue;
                bool seen = false;
                for (int k = 0; k < n && !seen; k++) seen = into[k].At.Equals(s.At);
                if (!seen) into[n++] = s;
            }
            return n;
        }
    }
}
