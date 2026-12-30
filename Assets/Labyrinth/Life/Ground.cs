using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // A single set of survey queries for path edges, final swept steps, sight,
    // reach, spill support and bird landings. Solids are indexed at mount time.
    internal sealed class Ground
    {
        readonly IIsland map;
        public readonly Wellhead Well;
        readonly IslandRelief relief;
        internal readonly Farmstead Fold;
        readonly IIslandLevels levels;
        readonly Harbor harbor;
        readonly Block bridge;
        readonly List<HistoricalSlab> spans = new List<HistoricalSlab>();
        readonly BridgeRails rails;
        readonly Dictionary<long, List<Solid>> cells = new Dictionary<long, List<Solid>>();
        const int Cell = 8;

        // A wall can occupy several cells. Keep one immutable shape and
        // put a reference to it in each bin the shoulders can reach.
        sealed class Solid
        {
            readonly Point centre, forward, half;
            readonly float top;
            readonly int house;
            readonly JointBlock joints;
            readonly float underside;
            readonly bool addedAtQuay, beyondFeet, aligned;

            public Solid(Point at, Point size, float y, Point axis = default, int plot = -1, JointBlock rock = null,
                         float bottom = float.NegativeInfinity, bool quay = false, bool sightOnly = false)
            {
                centre = at; half = size; top = y; forward = axis; house = plot; joints = rock;
                underside = bottom; addedAtQuay = quay; beyondFeet = sightOnly;
                aligned = rock == null && axis.X == 0 && (axis.Z == 0 || axis.Z == 1);
            }

            const int Room = -2;
            public Solid(Block part, float low = float.NegativeInfinity)
                : this(part.Center, part.Half, part.Top, new Point(0, 1), Room, bottom: low) { }

            // A post or an axis-aligned box has these exact extents.
            // Leave oblique fences and jointed stone to their own tests.
            public bool Near(float west, float east, float south, float north) =>
                !aligned ||
                centre.X + half.X >= west && centre.X - half.X <= east &&
                centre.Z + half.Z >= south && centre.Z - half.Z <= north;

            public bool Hit(Point a, Point b, float pad, float level, int owner, float to = float.NaN, bool walking = false)
            {
                if (addedAtQuay)
                {
                    if (!float.IsNegativeInfinity(level))
                        return QuayFitting.Crosses(centre, half.X, underside, top, a, level, b,
                                                   float.IsNaN(to) ? level : to, pad, 0);
                    // Untagged tests measure the walking lane on the deck.
                    if (beyondFeet) return false;
                }
                if (walking && addedAtQuay)
                {
                    // Old charts allowed deliveries on the timber now occupied
                    // by a fitting. Only a step away for its entire length may
                    // leave that overlap. Do not open the shape to a ray, a
                    // stationary test or a returning step from a clear start.
                    var delta = a - centre;
                    float radius = half.X + pad;
                    if (delta.Squared < radius * radius && delta.Dot(b - a) >= 0 &&
                        (b - centre).Squared > delta.Squared) return false;
                }
                if (house == Room)
                {
                    // Clip sloping sight to the top and underside of
                    // each piece. A walking adult fits below the lintel.
                    if (!float.IsNaN(to))
                        return new MillPart(new Block(centre, half, top), underside).Crosses(a, level, b, to, pad, 0);
                    if (level < underside) return false;
                }
                else if (!addedAtQuay && underside > float.NegativeInfinity)
                {
                    var drive = new MillPart(new Block(centre, half, top), underside);
                    if (!float.IsNaN(to)) return drive.Crosses(a, level, b, to, pad, 0);
                    // A walker already inside an axle on an older save may
                    // step away from the shared axis, including where
                    // adjacent shoulders overlap at a bearing.
                    if (walking && drive.Box.Contains(a, pad) && !a.Equals(b))
                    {
                        Point q = a - centre, delta = b - a;
                        if (delta.Z != 0 && q.Z * delta.Z >= 0 ||
                            MathF.Abs(q.X) - half.X > MathF.Abs(q.Z) - half.Z && q.X * delta.X > 0)
                            return false;
                    }
                }
                if (!float.IsNaN(to)) level = MathF.Min(level, to);
                if (top < level || (owner >= 0 && house == owner)) return false;
                // Town coordinates leave about 30 um of float rounding. The swept
                // test alone could accept a step whose end the point test rejects,
                // trapping a walker inside the pad where no route can start.
                if (!a.Equals(b) && Hit(b, b, pad, level, owner)) return true;
                if (joints != null) return joints.Blocks(a, b, pad, level);
                Point d = b - a;
                if (forward.Squared == 0)
                {
                    float t = Rules.Clamp((centre - a).Dot(d) / MathF.Max(0.000001f, d.Squared), 0, 1);
                    float r = half.X + pad;
                    return (a + d * t - centre).Squared < r * r;
                }
                // Rectangle and swept segment separate on a table axis or on
                // the segment normal. This catches narrow corners between steps.
                Point mid = (a + b) * 0.5f - centre;
                float x = mid.Dot(forward.Right), z = mid.Dot(forward);
                float dx = d.Dot(forward.Right) * 0.5f, dz = d.Dot(forward) * 0.5f;
                float w = half.X + pad, h = half.Z + pad;
                return MathF.Abs(x) < w + MathF.Abs(dx) && MathF.Abs(z) < h + MathF.Abs(dz)
                       && MathF.Abs(x * dz - z * dx) <= w * MathF.Abs(dz) + h * MathF.Abs(dx);
            }
        }

        static int Index(float n) => (int)MathF.Floor(n / Cell);
        // Avoid long chains of diagonal neighbours when the dictionary
        // folds the two halves of the key together.
        static long Key(int x, int z) => ((long)x << 32) | unchecked((uint)z * 397u);

        void Add(Solid item, Point p, Point radius)
        {
            for (int z = Index(p.Z - radius.Z); z <= Index(p.Z + radius.Z); z++)
            for (int x = Index(p.X - radius.X); x <= Index(p.X + radius.X); x++)
            {
                long key = Key(x, z);
                if (!cells.TryGetValue(key, out var list)) cells.Add(key, list = new List<Solid>());
                list.Add(item);
            }
        }

        void Post(Point p, float radius, float height)
        {
            var half = new Point(radius, radius);
            Add(new Solid(p, half, map.Sample(p).Y + height), p, half);
        }

        // The survey's stems have grown into full trees, and more stand between
        // them. A walker keeps clear of the same boles that a sailor bumps into.
        internal void Plant(Woods woods)
        {
            foreach (var tree in woods.Trunks) Post(tree.At, tree.Radius, tree.Height);
        }

        internal readonly TradeStand Stall;

        public Ground(IIsland island, bool workingFarm)
        {
            map = island;
            relief = IslandRelief.For(island);
            // Only intact spans supply a deck. Preserve survey order at
            // overlapping supports, including the precedence of the wharf.
            foreach (var slab in relief.Masonry)
                if (slab.Kind == Feature.Bridge) spans.Add(slab);
            levels = island as IIslandLevels;
            Port port = island.Port;
            Well = new Wellhead(island);
            harbor = port.Harbor;
            bridge = port.Bridge;
            rails = new BridgeRails(bridge);
            void Quay(QuayFitting part)
            {
                // Foot sweeps use the broadest ground section. A high
                // line of sight can clear the foot and meet the shaft.
                int count = Math.Min(part.Count, part.FootSections + 2);
                for (int i = 0; i < count; ++i)
                {
                    var section = part.Section(i);
                    var half = new Point(section.Radius, section.Radius);
                    Point center = part.SectionCenter(i);
                    Add(new Solid(center, half, section.Top, bottom: section.Bottom,
                                  quay: true, sightOnly: !part.WalkingSection(i)), center, half);
                }
            }
            Quay(QuayFitting.Light(island));
            Quay(QuayFitting.Cask(port.Landing));
            for (int i = 0; i < island.Port.Harbor.PierParts; ++i) Quay(QuayFitting.Timber(island, i));
            var north = new Point(0, 1);
            foreach (var (wall, low) in Wharf.Parts(harbor))
                Add(low > Harbor.Deck ? new Solid(wall, low) : new Solid(wall.Center, wall.Half, wall.Top, north),
                    wall.Center, wall.Half);
            foreach (var slab in relief.Masonry)
                if (slab.Pier) Add(new Solid(slab.Center, slab.Half, slab.Top, north), slab.Center, slab.Bounds);
            foreach (var rock in relief.Rocks)
            {
                var extent = new Point(rock.Radius * 1.42f, rock.Radius * 1.42f);
                Add(new Solid(rock.Center, new Point(rock.Width, rock.Radius), rock.Top, rock.Axis, rock: rock.Joints),
                    rock.Center, extent);
            }
            for (int i = 0; i < map.Plots.Count; i++)
            {
                Block plot = map.Plots[i].Walls;
                bool fitted = Interior.Shell(map, map.Plots[i], out var room);
                // Keep the lot reserved for public navigation (level -∞).
                // For sight and private steps use the actual opening, door
                // and furniture instead of an opaque box over the whole lot.
                float barrier = fitted ? float.NegativeInfinity : plot.Top;
                Add(new Solid(plot.Center, plot.Half, barrier, north, i), plot.Center, plot.Half);
                if (!fitted) continue;
                foreach (Block part in room.Solids(plot))
                    Add(new Solid(part), part.Center, part.Half);
                foreach (var (part, low) in room.Headers(plot.Top))
                    Add(new Solid(part, low), part.Center, part.Half);
            }
            foreach (var (wall, bottom) in map.WallContacts())
            {
                bool plot = false;
                for (int i = 0; i < map.Plots.Count; i++)
                {
                    Block shell = map.Plots[i].Walls;
                    if (wall.Center.Equals(shell.Center) && wall.Half.Equals(shell.Half)) { plot = true; break; }
                }
                if (!plot && !(wall.Center.Equals(bridge.Center) && wall.Half.Equals(bridge.Half)))
                    Add(new Solid(wall.Center, wall.Half, wall.Top, north, bottom: bottom ?? float.NegativeInfinity),
                        wall.Center, wall.Half);
            }
            foreach (var part in MillShaft.Contacts(island))
            {
                Block box = part.Box;
                Add(new Solid(box.Center, box.Half, box.Top, north, bottom: part.Bottom), box.Center, box.Half);
            }
            foreach (Stem tree in map.Trees)
                Post(tree.At, Rules.Clamp(tree.Height * 0.024f, 0.085f, 0.46f), tree.Height);
            if (workingFarm)
            {
                Fold = new Farmstead(map);
                for (int i = 0; i < Fold.Count; i++)
                {
                    var foot = Fold[i];
                    var half = new Point(foot.Radius, foot.Radius);
                    Add(new Solid(foot.At, half, foot.Top), foot.At, half);
                }
                if (Fold.Field is { Raised: true } gate)
                    Add(new Solid(gate.Center, FieldMargin.Half, gate.Top, gate.Row), gate.Center, gate.Bounds);
            }
            Stall = TradeStand.Fit(island);
            var stand = Stall;
            if (stand.Present)
            {
                var table = stand.Table;
                var size = new Point(TradeStand.HalfCounter, stand.TableDepth * .5f);
                Add(new Solid(table.Center, size, (stand.Outboard ? Harbor.Deck : Height(table.Center)) + table.Top, stand.Forward),
                    table.Center, table.Half);
                if (stand.Installed(island))
                {
                    var half = new Point(TradeStand.PostHalf, TradeStand.PostHalf);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var post = stand.Post(side);
                        Add(new Solid(post, half, (stand.Exchange ? stand.Level(island) : Height(stand.Center)) + TradeStand.Eave, north), post, half);
                    }
                }
            }
        }

        public static Point Manger(Farm f) => Farmstead.Manger(f);
        public static Point Bedding(Farm f, int id) => Farmstead.Bedding(f, id);

        public bool Blocked(Point a, Point b, float pad, float level = float.NegativeInfinity, int owner = -1,
                            float sightTo = float.NaN) =>
            Solids(a, b, pad, level, owner, sightTo);

        bool Walkable(Point a, Point b, float pad, int owner = -1) =>
            !Solids(a, b, pad, float.NegativeInfinity, owner, float.NaN, walking: true);

        bool Solids(Point a, Point b, float pad, float level, int owner, float sightTo, bool walking = false)
        {
            if (level == float.NegativeInfinity)
            {
                if (rails.Crosses(a, b, pad, walking)) return true;
                if (Well.Crosses(a, b, pad) && !(walking && Well.Egress(a, b, pad))) return true;
            }
            else
            {
                float to = (float.IsNaN(sightTo) ? level : sightTo) - pad;
                if (rails.Blocks(map, a, level - pad, b, to, pad, 2 * pad) ||
                    Well.Blocks(a, level - pad, b, to, pad, 2 * pad)) return true;
            }

            float west = MathF.Min(a.X, b.X) - pad, east = MathF.Max(a.X, b.X) + pad;
            float south = MathF.Min(a.Z, b.Z) - pad, north = MathF.Max(a.Z, b.Z) + pad;
            int minX = Index(west), maxX = Index(east);
            int minZ = Index(south), maxZ = Index(north);
            // Preserve the original bins. Give their quick rejection a
            // centimetre of slack for rounded world positions. Hit still
            // tests every close call with the actual clearance.
            const float slack = 0.01f;
            west -= slack; east += slack; south -= slack; north += slack;
            for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
            {
                if (!cells.TryGetValue(Key(x, z), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    var solid = list[i];
                    if (solid.Near(west, east, south, north) &&
                        solid.Hit(a, b, pad, level, owner, sightTo, walking)) return true;
                }
            }
            return false;
        }

        bool Deck(Point p, out float y)
        {
            if (bridge.Contains(p)) { y = bridge.Top; return true; }
            if (harbor.OnPier(p)) { y = Harbor.Deck; return true; }
            for (int i = 0; i < spans.Count; i++)
            {
                var slab = spans[i];
                if (slab.Contains(p)) { y = slab.Top; return true; }
            }
            y = 0;
            return false;
        }

        // Clearance only needs the two heights and the change of support at
        // a deck lip. Preserve full floor queries inside private doorways.
        float Level(Point p, Home home, out float water, out bool planks)
        {
            if (levels == null || home.Outward.Squared > 0)
            {
                var s = map.Sample(p);
                water = s.Water;
                float floor = Floor(p, s, home, out Footing surface);
                planks = surface == Footing.Planks;
                return floor;
            }
            float y = levels.Elevation(p, out water);
            planks = Deck(p, out float deck) || relief.OnTimber(p, out deck) && deck > y;
            return planks ? deck : y;
        }

        public float Height(Point p) => Level(p, default, out _, out _);

        public float Support(Point p, Surface s, out Footing footing)
        {
            if (Deck(p, out float deck) || relief.OnTimber(p, out deck) && deck > s.Y)
            {
                footing = Footing.Planks;
                return deck;
            }
            footing = s.Depth > 0.02f ? Footing.Mud : s.Wear > 0.4f ? Footing.Lane :
                      s.Cover > 0.20f ? Footing.Grass : Footing.Soil;
            return s.Y;
        }

        public float Floor(Point p, Surface s, Home home, out Footing footing)
        {
            if (home.Fitted)
            {
                const float margin = Interior.SupportTolerance;
                if (home.Boards.Contains(p, margin))
                {
                    footing = Footing.Indoors;
                    return home.Bedding.Contains(p, margin) ? home.Bedding.Top : home.Floor;
                }
                if (home.Threshold.Contains(p, margin)) { footing = Footing.Threshold; return home.Sill; }
            }
            else if (home.Outward.Squared > 0 && home.Passage(p, 0))
            {
                float d = home.Depth(p);
                if (d >= .20f) { footing = Footing.Indoors; return home.Floor; }
                if (d >= -.234f) { footing = Footing.Threshold; return home.Sill; }
            }
            return Support(p, s, out footing);
        }

        public float AirFloor(Point p)
        {
            float y = Level(p, default, out float water, out _);
            return MathF.Max(y, water);
        }

        public bool Dry(Point p, float pad)
        {
            return Level(p, default, out float water, out _) >= water && !Blocked(p, p, pad);
        }

        // Metres over which a walker trusts the way when a single step will not go.
        const float Sliver = .12f;

        // Good ground within a stride. Looking for it at every length keeps it
        // in reach from the middle of the sliver as well, so nobody stops there.
        public bool Stride(Point at, Point next, Point heading, float most, float radius, int owner, Home home)
        {
            // A longer stride may land on top of a log. The actual step
            // must still leave the body clear of the wood on the way up.
            if (relief.TimberBlocks(at, Height(at) + .22f,
                    next, Height(next) + .22f, radius, 1.54f)) return false;
            for (int i = 1; i <= 6 && i * Sliver / 6 <= most; i++)
                if (Clear(at, at + heading * (i * Sliver / 6), radius, owner, home)) return true;
            return false;
        }

        bool Supported(Point p, Home home)
        {
            return Level(p, home, out float water, out _) >= water - 0.055f;
        }

        // A walking slope may span several samples. A plank lip must be
        // stepped in one go. Find the bank immediately beside the boards so
        // a long planning edge and a centimetre of foot travel agree.
        bool DeckLip(Point on, Point off, float deck, float bank)
        {
            for (int i = 0; i < 6 && (on - off).Squared > 0.000025f; i++)
            {
                Point middle = (on + off) * 0.5f;
                float y = Support(middle, map.Sample(middle), out Footing surface);
                if (surface == Footing.Planks) on = middle;
                else { off = middle; bank = y; }
            }
            return MathF.Abs(deck - bank) <= 0.28f;
        }

        // Search nodes already sampled the immutable public ground. Keep
        // the depth over the terrain separate from the walking height on a deck.
        public readonly struct Stance
        {
            public readonly Point At;
            public readonly float Y, Water, Depth;
            public readonly bool Planks;

            public Stance(Ground ground, Point at, Surface sample)
            {
                At = at;
                Y = ground.Support(at, sample, out Footing footing);
                Water = sample.Water;
                Depth = sample.Depth;
                Planks = footing == Footing.Planks;
            }
        }

        public bool Clear(in Stance a, in Stance b, float radius) =>
            Walkable(a.At, b.At, radius) && Sweep(a.At, b.At, default, a.Y, a.Planks, b, radius);

        public bool Clear(Point a, Point b, float radius, int owner = -1, Home home = default)
        {
            if (owner >= 0 && (!home.Passage(a, radius) || !home.Passage(b, radius))) return false;
            if (!Walkable(a, b, radius, owner)) return false;
            float prior = Level(a, home, out _, out bool previousDeck);
            return Sweep(a, b, home, prior, previousDeck, null, radius);
        }

        bool Sweep(Point a, Point b, Home home, float prior, bool previousDeck, Stance? end, float radius)
        {
            float distance = a.Distance(b);
            int count = Math.Max(1, (int)MathF.Ceiling(distance * 4));
            float step = distance / count;
            Point previous = a;
            for (int i = 1; i <= count; i++)
            {
                Point p = i == count ? b : a + (b - a) * ((float)i / count);
                float y, water;
                bool deck;
                if (i == count && end is Stance last)
                {
                    y = last.Y;
                    water = last.Water;
                    deck = last.Planks;
                }
                else y = Level(p, home, out water, out deck);
                if (!Rules.Finite(y) || water - y > 0.055f || MathF.Abs(y - prior) > 0.28f + step * 0.85f)
                    return false;
                if (relief.TimberBlocks(previous, prior + .22f, p, y + .22f, radius, 1.54f)) return false;
                if (previousDeck != deck &&
                    !(deck ? DeckLip(p, previous, y, prior) : DeckLip(previous, p, prior, y)))
                    return false;
                // Require both cardinal connections at a diagonal. Without
                // these a long chord past a river corner can look clear while
                // the first short step along it would land in the water.
                if (previous.X != p.X && previous.Z != p.Z &&
                    (!Supported(new Point(previous.X, p.Z), home) || !Supported(new Point(p.X, previous.Z), home)))
                    return false;
                previous = p;
                previousDeck = deck;
                prior = y;
            }
            return true;
        }

        public bool Visible(Point a, float eye, Point b, float target)
        {
            if (Blocked(a, b, 0, eye, sightTo: target)) return false;
            if (relief.Blocked(a, eye, b, target, 0, 0)) return false;
            if (Fold.Roof(a, eye, b, target, 0, 0)) return false;
            int samples = (int)MathF.Ceiling(a.Distance(b) * 4);
            for (int i = 1; i < samples; i++)
            {
                float t = (float)i / samples;
                Point p = a + (b - a) * t;
                float y = eye + (target - eye) * t;
                // The solid timber was clipped above. A ray beneath it
                // still has the bank and water as its lower limit.
                float floor = AirFloor(p);
                if (floor > y && relief.OnTimber(p, out _))
                {
                    var bank = map.Sample(p);
                    floor = MathF.Max(bank.Y, bank.Water);
                }
                if (floor > y && relief.Obscures(p, y, floor, 0)) return false;
            }
            return true;
        }

        // Work frontages may be solid. Find a dry stance on the same side of
        // the measured site, without ever moving a carrier to the stance.
        public Point Stand(Point goal, Point facing, float radius, float reach)
        {
            if (Dry(goal, radius)) return goal;
            float yaw = facing.Yaw;
            for (float d = 0.2f; d <= reach + 0.001f; d += 0.2f)
            for (int i = 0; i < 16; i++)
            {
                float offset = (i % 2 == 0 ? -i : i + 1) * MathF.PI / 16;
                Point p = goal + Point.Forward(yaw + offset) * d;
                if (Dry(p, radius)) return p;
            }
            return goal;
        }
    }
}
