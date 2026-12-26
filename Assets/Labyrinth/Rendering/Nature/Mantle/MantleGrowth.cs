using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Decides what grows on which wall of the maze: hedges in the outer ring,
    // climbers where it is damp, roots where nobody has weeded for longest.
    // One court at a time, so that a browser can breathe in between.
    internal static class MantleGrowth
    {
        const float Half = Maze.Pitch / 2 - WallRadius, WallRadius = Stonework.Thickness / 2;

        public static IEnumerable<int> Grow(RunPlan plan, IIsland island, List<Fittings.Bed> beds, IReadOnlyList<FaceOpening> openings)
        {
            var maze = plan.Maze;
            var byKey = new Dictionary<(int, int), Fittings.Bed>();
            foreach (var bed in beds) byKey[Key(bed.At)] = bed;
            var built = new Dictionary<int, List<Built>>();
            if (plan.Built != null)
                foreach (var b in plan.Built.All)
                {
                    if (!built.TryGetValue(b.Bay, out var list)) built.Add(b.Bay, list = new List<Built>());
                    list.Add(b);
                }
            var held = new Dictionary<int, List<FaceOpening>>();
            foreach (var o in openings)
            {
                if (!held.TryGetValue(o.Face, out var list)) held.Add(o.Face, list = new List<FaceOpening>());
                list.Add(o);
            }
            var hedge = HedgeLook.Of(plan.Theme);
            Point north = island.Frame.North;
            for (int i = 0; i < maze.Bays.Count; i++)
            {
                var bay = maze.Bays[i];
                var kind = plan.AreaOf(i);
                if (!byKey.TryGetValue(Key(bay.At), out var bed))
                {
                    byKey.Add(Key(bay.At), bed = new Fittings.Bed { At = bay.At, Y = bay.Y });
                    beds.Add(bed);
                }
                hedge.From = new Vector3(bed.At.X, bed.Y, bed.At.Z);
                built.TryGetValue(i, out var masses);
                bool planted = Planted(bay, kind);
                for (int way = 0; way < 4; way++)
                {
                    bool open = ((bay.Links | bay.Gaps | bay.Gates) & 1 << way) != 0;
                    if (!open)
                    {
                        var face = Seen(plan, island, bed, bay, way, false, (ulong)(i * 8 + way));
                        if (face == null) continue;
                        int links = bay.Links | bay.Gaps | bay.Gates;
                        face.PassLeft = (links & 1 << (way + 1 & 3)) != 0; face.PassRight = (links & 1 << (way + 3 & 3)) != 0;
                        Hold(plan, face, bay, bed, masses);
                        if (held.TryGetValue(i * 4 + way, out var list))
                            foreach (var o in list) face.Keep.Add((o.X0, o.Y0 - bed.Y, o.X1, o.Y1 - bed.Y));
                        float shade = Shade(island, face, north);
                        float hedged = float.MinValue;
                        if (planted) hedged = Hedge(plan, bed, face, kind, hedge, Edge(maze, i, way), Twin(plan, i, way, face.Top + bed.Y));
                        Overgrow(bed, face, plan.Theme, kind, shade, hedged);
                    }
                    // The outer side of the outermost walls looks on the country.
                    if (maze.Beside(i, way) >= 0) continue;
                    var outer = Seen(plan, island, bed, bay, way, true, (ulong)(i * 8 + way + 4));
                    if (outer != null && !open) Overgrow(bed, outer, plan.Theme, AreaKind.None, Shade(island, outer, north), float.MinValue);
                }
                yield return i;
            }
        }

        static bool Planted(in MazeBay bay, AreaKind kind) => bay.Ring == Ring.Hedge && kind is not (AreaKind.Alleys or AreaKind.Ruins);

        // Whether the court behind this wall has a hedge that closes over it too.
        static bool Twin(RunPlan plan, int bay, int way, float top)
        {
            int other = plan.Maze.Beside(bay, way);
            if (other < 0) return false;
            var there = plan.Maze.Bays[other];
            return plan.AreaOf(other) != AreaKind.Garden && Planted(there, plan.AreaOf(other)) && top - there.Y < Swallowed - .4f;
        }

        // Metres of wall that a hedge can grow over.
        const float Swallowed = 6.4f;

        static (int, int) Key(Point at) => Fittings.Bed.Key(at);

        // The same draw for a wall from either of its courts.
        static ulong Edge(Maze maze, int bay, int way)
        {
            int other = maze.Beside(bay, way);
            return other < 0 || bay < other ? (ulong)(bay * 4 + way) : (ulong)(other * 4 + (way + 2 & 3));
        }

        static WallFace Seen(RunPlan plan, IIsland island, Fittings.Bed bed, in MazeBay bay, int way, bool outside, ulong tag)
        {
            Point outward = Maze.Ways[way], edge = bay.At + outward * (Maze.Pitch / 2);
            float top = plan.Crest(edge, outward.Right);
            if (top < bay.Y + 1) return null;
            Point look = outside ? outward : outward * -1, foot = edge + look * WallRadius, along = look.Right * -1;
            var face = new WallFace
            {
                Foot = new Vector3(foot.X - bed.At.X, 0, foot.Z - bed.At.Z), Along = new Vector3(along.X, 0, along.Z), Out = new Vector3(look.X, 0, look.Z),
                Half = Half, Top = top - bed.Y, Seed = Rules.Stream(plan.Seed, 0x4d616e74 + tag)
            };
            if (outside) face.Beyond = bed.Distant;
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count; ++i)
            {
                if (!walls[i].Center.Equals(edge)) continue;
                face.Bearing(walls.Profile(i), along, bed.Y);
                break;
            }
            for (int k = 0; k < face.Ground.Length; k++)
            {
                Point p = foot + along * (Half * (2f * k / (face.Ground.Length - 1) - 1)) + look * .3f;
                var land = island.Sample(p);
                face.Ground[k] = land.Y - bed.Y;
                // Climbers do not root under water.
                if (outside && land.Depth > .3f) return null;
            }
            return face;
        }

        // Keep clear of whatever somebody has to reach or read, and of what is
        // built against the wall.
        static void Hold(RunPlan plan, WallFace face, in MazeBay bay, Fittings.Bed bed, List<Built> masses)
        {
            (float X, float Z) On(Point p)
            {
                var d = new Vector3(p.X - bed.At.X, 0, p.Z - bed.At.Z) - face.Foot;
                return (Vector3.Dot(d, face.Along), Vector3.Dot(d, face.Out));
            }
            foreach (var spot in plan.Spots)
            {
                if (spot.At.Distance(bay.At) > 9.5f) continue;
                var (x, z) = On(spot.At);
                float room = spot.Solid + (spot.Kind == SpotKind.Hold ? 1.9f : .7f);
                if (z < -.4f || z > room + .5f) continue;
                float high = spot.Kind is SpotKind.Ladder or SpotKind.Mural ? 40 : 2.7f;
                face.Keep.Add((x - room, -40, x + room, spot.Y - bed.Y + high));
            }
            if (masses == null) return;
            foreach (var b in masses)
            {
                if (b.Kind is BuiltKind.Hedge or BuiltKind.Trap or BuiltKind.Raft) continue;
                var (x, z) = On(b.At);
                float deep = Abs(face.Out.X) > .5f ? b.Half.X : b.Half.Z, wide = Abs(face.Out.X) > .5f ? b.Half.Z : b.Half.X;
                if (z - deep > .5f || z + deep < 0 || wide < .2f) continue;
                face.Keep.Add((x - wide, -40, x + wide, b.Top - bed.Y - .1f));
            }
        }

        // 0 in full sun, 1 where the stones never dry.
        static float Shade(IIsland island, WallFace face, Point north)
        {
            float turned = new Point(face.Out.X, face.Out.Z).Dot(north);
            return Rules.Clamp(.45f + .4f * turned + .25f * (island.Climate.Humidity - .5f), 0, 1);
        }

        // Plants along one wall, broken wherever something stands against it.
        // Returns how high they reach.
        static float Hedge(RunPlan plan, Fittings.Bed bed, WallFace face, AreaKind kind, in HedgeLook look, ulong edge, bool twin)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (float g in face.Ground) { low = Min(low, g); high = Max(high, g); }
            float wall = face.Top - (low + high) * .5f, draw = Rules.Unit(plan.Seed, 0x48656467 + edge), own = Rules.Unit(face.Seed, 11);
            bool neat = kind == AreaKind.Garden || plan.Theme == Theme.Masked;
            // Some have swallowed their wall and close over the top of it.
            bool over = !neat && wall < Swallowed && draw < (plan.Theme == Theme.Overgrown ? .85f : .5f);
            float tall = over ? wall + .28f : Min(wall - .5f, neat ? 2.15f : 2.9f + 1.3f * own);
            if (tall < 1.1f) return float.MinValue;
            // By the place in the world, so that the top runs on past a joint.
            Vector3 begin = new Vector3(face.Foot.X, 0, face.Foot.Z) + new Vector3(look.From.X, 0, look.From.Z), way = face.Along;
            float Uneven(float x, float scale, uint seed) => Mantle.Field((begin + way * x) * scale, seed);
            const int n = 40;
            float reach = float.MinValue, step = 2 * face.Half / n;
            for (int i = 0; i < n;)
            {
                bool Room(int k)
                {
                    float x = -face.Half + (k + .5f) * step;
                    foreach (var keep in face.Keep) if (x > keep.X0 - .15f && x < keep.X1 + .15f && keep.Y0 < face.GroundAt(x) + 1.5f && keep.Y1 > face.GroundAt(x) + .6f) return false;
                    return true;
                }
                if (!Room(i)) { i++; continue; }
                int from = i;
                while (i < n && Room(i)) i++;
                float x0 = -face.Half + from * step, x1 = -face.Half + i * step;
                if (x1 - x0 < 1.1f) continue;
                var box = new Mantle.HedgeBox
                {
                    Foot = face.Foot, Along = face.Along, Out = face.Out, From = look.From, Wild = neat ? .3f : 1,
                    Low = new Vector3(x0, -.35f, over ? -WallRadius - .08f : -.25f), High = new Vector3(x1, tall, .17f),
                    Left = from > 0 || face.PassLeft, Right = i < n || face.PassRight, JoinLeft = true, JoinRight = true, Top = true, Front = true, Back = over, Twin = twin,
                    Ground = over ? (Func<float, float>)(_ => 0) : x => face.GroundAt(x), Lift = _ => 0
                };
                // The rim of the coping has broken away up to half a metre down.
                if (over) box.Buried = face.Top - .55f;
                if (over)
                {
                    // Its top follows the coping and its foot the ground.
                    box.Low.Y = low - .35f; box.High.Y = face.Top + .28f;
                    box.Lift = x => face.Head(x) - face.Top + .4f * Uneven(x, .5f, 5) + .24f * Uneven(x, 1.3f, 6) - .1f;
                }
                else if (!neat) box.Lift = x => .55f * (Uneven(x, .6f, 5) - .5f) + .28f * (Uneven(x, 1.3f, 6) - .5f);
                bed.Solid.Hedge(box, look);
                bed.Distant.Hedge(box, look, true);
                face.Hedges.Add(box);
                var luck = new Luck(Rules.Stream(face.Seed, (ulong)(200 + from)));
                Mantle.Shoots(bed.Cards, bed.Close, box, look, ref luck);
                // An overgrown one stands on the mean of its ground.
                var foot = box; foot.Ground = x => face.GroundAt(x);
                Mantle.Shed(bed.Close, foot, look, ref luck);
                reach = Max(reach, tall);
            }
            return reach;
        }

        // A hedge that stands by itself in the lane.
        internal static void Yew(Fittings.Bed bed, RunPlan plan, Vector3 foot, float halfX, float halfZ, float tall, ulong seed)
        {
            var box = new Mantle.HedgeBox
            {
                Foot = foot, Along = Vector3.UnitX, Out = Vector3.UnitZ, From = new Vector3(bed.At.X, bed.Y, bed.At.Z), Wild = plan.Theme == Theme.Masked ? .3f : .8f,
                Low = new Vector3(-halfX, -.3f, -halfZ), High = new Vector3(halfX, tall, halfZ),
                Left = true, Right = true, Top = true, Front = true, Back = true, Ground = _ => 0, Lift = _ => 0
            };
            var look = HedgeLook.Of(plan.Theme);
            look.From = box.From;
            bed.Solid.Hedge(box, look);
            bed.Distant.Hedge(box, look, true);
            var luck = new Luck(seed);
            Mantle.Shoots(bed.Cards, bed.Close, box, look, ref luck);
        }

        // A low wall that stands in the open, already on the origin of its bed.
        // It is thicker at the foot by its batter, and what climbs it follows.
        internal static void Over(Fittings.Bed bed, Theme theme, Vector3 foot, Vector3 along, Vector3 outward, float half, float tall, bool window, ulong seed, float batter = 0)
        {
            var face = new WallFace { Foot = new Vector3(foot.X, 0, foot.Z), Along = along, Out = outward, Half = half, Top = foot.Y + tall, Lean = batter, Seed = seed };
            for (int k = 0; k < face.Ground.Length; k++) face.Ground[k] = foot.Y;
            if (window) face.Keep.Add((-.5f, foot.Y + .8f, .5f, foot.Y + 2));
            var look = Fate(new IvyLook { Plants = Rules.Unit(seed, 1) < .7f ? 2 : 0, Vigour = 1.6f * tall, Curtains = .34f }, theme, .5f, .9f);
            // These are cut to the very face of their box.
            face.Foot += outward * .045f;
            Mantle.Climb(bed.Solid, bed.Cards, bed.Close, face, look);
        }

        // Growth that has climbed on to laths over the way and hangs through.
        internal static void Arbour(Fittings.Bed bed, Theme theme, Vector3 mid, Vector3 along, float half, float deep, ulong seed)
        {
            var luck = new Luck(seed);
            var look = Fate(new IvyLook(), theme, .5f, 1);
            var cross = Vector3.Cross(Mantle.Up, along);
            for (float x = -half; x < half; x += .34f)
                for (int k = 0; k < 3; k++)
                {
                    bool hangs = k == 2;
                    if (hangs && luck.Roll() < .45f) continue;
                    var root = mid + along * (x + luck.Bell() * .3f) + cross * (deep * luck.Bell()) + Mantle.Up * (hangs ? -.02f : .1f);
                    float turn = luck.Roll() * 2 * PI;
                    var flat = along * Cos(turn) + cross * Sin(turn);
                    var way = Vector3.Normalize(hangs ? flat * .35f - Mantle.Up : flat + Mantle.Up * luck.Between(-.05f, .35f));
                    var across = Vector3.Normalize(Vector3.Cross(way, hangs ? flat : Mantle.Up));
                    var leaf = Mantle.Leafy(look, root, 5, ref luck, true);
                    leaf.Sway = hangs ? .7f : .25f;
                    bool dead = luck.Roll() < look.Bare;
                    bed.Cards.Card(Leaves.Pick(dead ? LeafKind.Twig : LeafKind.Ivy, (uint)(luck.Roll() * 4096)), root - way * .2f, way, across,
                        Vector3.Normalize(hangs ? flat + Mantle.Up * .3f : Mantle.Up + flat * .2f), hangs ? luck.Between(.6f, 1.2f) : luck.Between(.8f, 1.15f), .05f, leaf);
                }
        }

        static readonly Vector3 RootDye = new Vector3(1.05f, .92f, .78f);

        // What has become of the island tells on everything green.
        static IvyLook Fate(IvyLook look, Theme theme, float shade, float draw)
        {
            look.Old = new Vector3(.95f, 1.02f, .95f); look.Young = new Vector3(1.28f, 1.38f, .92f);
            // Sun keeps a wall bare, shade and rain feed it.
            float feed = .55f + .8f * shade;
            switch (theme)
            {
                case Theme.Overgrown: feed *= 1.45f; look.Ferns += look.Ferns / 2; look.Plants += 1; look.Curtains += .16f; look.Roots += draw < .5f ? 1 : 0; break;
                case Theme.Flooded: feed *= 1.1f; look.Old = new Vector3(.85f, 1f, .95f); break;
                case Theme.Pirates: feed *= .9f; break;
                case Theme.Masked: feed *= .7f; look.Curtains *= .7f; break;
                case Theme.Plague: look.Old = new Vector3(1.15f, 1.05f, .85f); look.Young = new Vector3(2.4f, 1.75f, .9f); look.Bare = .12f; look.Lost = .15f; break;
                case Theme.Haunted: look.Old = new Vector3(.9f, .95f, 1.25f); look.Young = new Vector3(1.4f, 1.35f, 1.6f); look.Bare = .25f; look.Lost = .2f; break;
                case Theme.Frozen: feed *= .8f; look.Ferns /= 3; look.Old = new Vector3(1.15f, .82f, .85f); look.Young = new Vector3(1.7f, 1.05f, .85f); look.Bare = .30f; look.Lost = .3f; break;
                case Theme.Ashen: feed *= .85f; look.Ferns = 0; look.Old = new Vector3(1.8f, .95f, .8f); look.Young = new Vector3(2.7f, 1.35f, .9f); look.Bare = .62f; look.Lost = .55f; break;
            }
            look.Vigour *= feed; look.Curtains *= .7f + .6f * shade;
            return look;
        }

        static void Overgrow(Fittings.Bed bed, WallFace face, Theme theme, AreaKind kind, float shade, float hedged)
        {
            float draw = Rules.Unit(face.Seed, 21), tall = face.Top - face.GroundAt(0);
            if (tall < 2) return;
            var look = kind switch
            {
                AreaKind.Hedges => new IvyLook { Plants = 2, Vigour = 9, Curtains = .30f },
                AreaKind.Garden => new IvyLook { Ferns = 3, Plants = 4, Vigour = 8, Curtains = .25f },
                AreaKind.Ruins => new IvyLook { Ferns = 7, Plants = 4, Vigour = 15, Curtains = .52f, Roots = draw < .4f ? 2 : 0 },
                AreaKind.Alleys => new IvyLook { Ferns = 5, Plants = draw < .45f ? 1 : 0, Vigour = 12, Curtains = .22f },
                AreaKind.Halls => new IvyLook { Ferns = 5, Plants = draw < .35f ? 1 : 0, Vigour = 13, Curtains = .30f, Roots = draw > .55f ? 2 : 0 },
                AreaKind.Flood => new IvyLook { Ferns = 14, Plants = draw < .4f ? 1 : 0, Vigour = 9, Curtains = .42f, Roots = 2 },
                AreaKind.Library => new IvyLook { Plants = 0, Vigour = 8, Curtains = .25f },
                AreaKind.Crypt => new IvyLook { Ferns = 5, Plants = 0, Vigour = 6, Curtains = .12f, Roots = 4 },
                AreaKind.Clock => new IvyLook { Plants = draw < .3f ? 1 : 0, Vigour = 10, Curtains = .2f },
                AreaKind.Heart => new IvyLook { Ferns = 6, Plants = 1, Vigour = 9, Curtains = .3f, Roots = 3 },
                _ => new IvyLook { Ferns = 8, Plants = draw < .8f ? 3 : 1, Vigour = 13, Curtains = .34f, Roots = draw < .25f ? 1 : 0 }
            };
            look = Fate(look, theme, shade, draw);
            look.Ferns = (int)(look.Ferns * shade * shade * 1.6f + draw);
            // Nothing climbs through a hedge that has reached the top.
            if (hedged > tall - .4f) { look.Plants = 0; look.Curtains = 0; look.Roots = 0; look.Ferns = 0; }
            Mantle.Climb(bed.Solid, bed.Cards, bed.Close, face, look);
            Mantle.Crannies(bed.Cards, face, look);
            if (look.Roots > 0) Mantle.Rooted(bed.Solid, bed.Cards, face, look.Roots, theme == Theme.Ashen ? RootDye * .7f : RootDye, look);
        }
    }

    // Something in the face of a wall that nothing may cover, in the metres of
    // Fittings.Side with the height above the sea.
    internal readonly struct FaceOpening
    {
        public readonly int Face;          // court times four plus the way
        public readonly float X0, Y0, X1, Y1;
        public FaceOpening(int face, float x0, float y0, float x1, float y1) { Face = face; X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
    }
}
