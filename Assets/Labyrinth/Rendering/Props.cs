using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Barrels, crates, baskets and gear, set down where somebody works with
    // them. What stands above the knee only goes where the authority already
    // holds something solid: the cask on the quay, the barrel of a run and the
    // pitch of a trader. Anybody can step over the rest. Nothing here is drawn
    // by lot from the seed: the trades, their doors and the ground decide.
    internal static class Props
    {
        const float Knee = Stones.Knee;

        public static List<Strewn> For(IIsland island, RunPlan plan)
        {
            var laid = new List<Strewn>();
            Quay(laid, island, plan);
            if (plan != null)
                foreach (var spot in plan.Spots)
                    if (spot.Kind == SpotKind.Barrel)
                    {
                        Seat(island, spot.At, .3f, out float foot);
                        Put(laid, "barrel-b", new V(spot.At.X, Max(foot, spot.Y - .2f), spot.At.Z), spot.Facing.Yaw, .88f);
                    }
                    else if (spot.Kind == SpotKind.Person && !spot.InShop) Pitch(laid, island, spot, (Person)spot.Arg);
            for (int i = 0; i < island.Plots.Count; i++) Doorstep(laid, island, plan, i);
            return laid;
        }

        // The lamps that light a call are chosen by its box, eight at most. Near
        // the eye every yard is a call of its own, lit by the lamp at its door.
        // Farther off one call takes all that look the same.
        const float Close = 35, Yard = 9;

        // The yard of each thing, counted from one.
        internal static int[] Yards(List<Strewn> laid)
        {
            var yards = new int[laid.Count];
            var firsts = new List<V>();
            for (int i = 0; i < laid.Count; i++)
            {
                int y = 0;
                while (y < firsts.Count && (firsts[y] - laid[i].At).Length() > Yard) y++;
                if (y == firsts.Count) firsts.Add(laid[i].At);
                yards[i] = y + 1;
            }
            return yards;
        }

        // Things with the same number share a call. Its part and level are Call % (3 * Scans.Count).
        internal static int Call(in Strewn t, int yard, float away) =>
            3 * Scans.Count * (away < Close ? yard : 0) + 3 * t.Part + t.Level(away);

        static void Put(List<Strewn> laid, string name, V at, float yaw, float size)
        {
            laid.Add(new Strewn(at, yaw, size, Scans.Find(name)));
        }

        // Sits on the lowest ground under its rim, so that no side hangs in the
        // air. False on a slope that would bury the other side too deep.
        static bool Seat(IIsland island, Point p, float reach, out float low)
        {
            low = island.Sample(p).Y;
            float top = low;
            for (int k = 0; k < 8; k++)
            {
                float y = island.Sample(p + Point.Forward(k * PI / 4) * reach).Y;
                low = Min(low, y); top = Max(top, y);
            }
            return top - low < .2f;
        }

        static void Quay(List<Strewn> laid, IIsland island, RunPlan plan)
        {
            Point landing = island.Port.Landing, toe = landing - new Point(0, island.Port.Harbor.PierLength);
            var cask = QuayFitting.Cask(landing);
            Put(laid, "barrel-a", new V(cask.Center.X, cask.Datum, cask.Center.Z), .4f, QuayFitting.CaskHeight / Tall("barrel-a"));
            var harbor = island.Port.Harbor;
            int catchSide = harbor.Wharf.Count == 0 ? -1 : harbor.Wharf.FishSide;
            if (harbor.Wharf.Count == 0)
            {
                Put(laid, "rope-a", new V(toe.X + 1.12f, Harbor.Deck, toe.Z + 4.6f), 1.1f, 1.15f);
                Put(laid, "oar-a", new V(toe.X + 1.24f, Harbor.Deck, toe.Z + 7.1f), PI / 2 + .02f, 1);
                Put(laid, "oar-a", new V(toe.X + 1.05f, Harbor.Deck, toe.Z + 7.3f), PI / 2 - .05f, 1);
            }
            else
            {
                // The bight lies beside the first shoreward pile. Keep the
                // open mid-bays free for a pair of boots and a wet net.
                Point post = QuayFitting.Station(harbor, -catchSide, 1);
                Put(laid, "rope-a", new V(post.X + catchSide * .40f, Harbor.Deck, post.Z + .39f), 1.1f, 1.15f);
                // The apron has a strip of boards against each cheek of
                // the fish house. Stow one spare sweep to each side of the
                // door, clear of both posts, with the handles by the aisle.
                var house = harbor.Wharf.House(harbor, 0);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Point p = house.At(PierHouse.Front * .56f, sign * Harbor.Bay);
                    Put(laid, "oar-a", new V(p.X, Harbor.Deck, p.Z), sign * PI / 2, 1);
                }
            }
            // The catch goes ashore past the cask. The net dries beside the
            // foot of the pier, on the first dry ground that nobody needs.
            Put(laid, "basket-b", new V(toe.X + catchSide * 1.24f, Harbor.Deck, toe.Z + 10.98f), .3f, 1);
            Put(laid, "basket-b", new V(toe.X + catchSide * 1.20f, Harbor.Deck, toe.Z + 10.46f), 1.2f, .92f);
            for (int k = 0; k < 24; k++)
            {
                Point p = landing + new Point((k % 2 == 0 ? -1 : 1) * (2.7f + .8f * (k / 2 % 3)), .4f + .9f * (k / 6));
                var ground = island.Sample(p);
                if (ground.Depth > 0 || ground.Y < Harbor.Sea + .35f || Abs(ground.Y - island.Sample(p + new Point(0, .6f)).Y) > .25f || !Free(island, plan, -1, p, .7f)) continue;
                if (!Seat(island, p, .4f, out float foot)) continue;
                Put(laid, "net-a", new V(p.X, foot, p.Z), .8f, 1);
                break;
            }
        }
        static float Tall(string name) => Scans.At(Scans.Find(name)).Height;

        // A thing in a trader's own frame: to the right, up, toward the buyer.
        readonly struct Thing
        {
            public readonly string Name;
            public readonly float X, Y, Z, Yaw, Size;
            public Thing(string name, float x, float y, float z, float yaw, float size = 1) { Name = name; X = x; Y = y; Z = z; Yaw = yaw; Size = size; }
        }
        const float Counter = .876f;
        // Beyond the posts, X counts away from the side that carries the mark
        // of the island's trouble, see Fittings.Dressing.
        const float Post = 1.1f;
        static readonly Thing[] Inn =
        {
            new Thing("barrel-b", -.70f, 0, -.05f, .5f, .74f), new Thing("basket-b", .70f, 0, .02f, .3f),
            new Thing("lantern-a", -.72f, Counter, .56f, .5f, .8f), new Thing("crate-b", 1.32f, 0, .24f, 1.5f),
            // On the board that Fittings lays there.
            new Thing("bread-a", .60f, Counter + .019f, .56f, .4f, .82f), new Thing("bread-a", .41f, Counter + .019f, .62f, 2.3f, .44f)
        };
        static readonly Thing[] Smithy =
        {
            new Thing("bucket-b", -.88f, 0, .16f, .2f), new Thing("crate-a", 1.38f, 0, -.16f, .1f, .92f),
            new Thing("grapnel-a", 1.28f, 0, .72f, .8f)
        };
        static readonly Thing[] Healer =
        {
            new Thing("basket-a", .62f, Counter, .60f, .1f), new Thing("bucket-a", .70f, 0, -.12f, .7f, .8f),
            new Thing("basket-b", 1.30f, 0, -.20f, 1.1f), new Thing("pot-a", 1.22f, 0, .56f, 0), new Thing("pot-a", 1.32f, 0, .24f, 2.2f, .82f)
        };
        static readonly Thing[] Builder =
        {
            new Thing("rope-a", -.60f, Counter, .60f, 0, .8f), new Thing("bucket-b", -.80f, 0, -.05f, 1.3f),
            new Thing("crate-a", 1.38f, 0, -.26f, -.08f, .92f), new Thing("bucket-a", 1.30f, 0, .60f, .4f, .8f)
        };
        static readonly Thing[] Peddler = { new Thing("basket-b", -.62f, 0, .22f, .6f), new Thing("pot-c", -.28f, 0, .48f, .2f) };

        static void Pitch(List<Strewn> laid, IIsland island, in Spot spot, Person who)
        {
            var things = who switch
            {
                Person.Keeper => Inn, Person.Smith => Smithy, Person.Healer => Healer, Person.Builder => Builder,
                Person.Peddler or Person.Quint => Peddler, _ => Array.Empty<Thing>()
            };
            int free = (int)who % 2 == 0 ? -1 : 1;
            foreach (var t in things)
            {
                bool outside = t.X > Post;
                Point p = spot.At + spot.Facing.Right * (outside ? free * t.X : t.X) + spot.Facing * t.Z;
                float reach = Scans.At(Scans.Find(t.Name)).Radius * t.Size;
                // On the counter with the counter, on the ground with the ground.
                float foot = spot.Y + t.Y;
                if (t.Y == 0 && !Seat(island, p, reach * .85f, out foot)) continue;
                Put(laid, t.Name, new V(p.X, foot, p.Z), spot.Facing.Yaw + (outside ? free * t.Yaw : t.Yaw), t.Size);
            }
        }

        // What waits by a door says who lives behind it. Whoever works at home
        // keeps more of it about than others do. They take turns at the two
        // corners, so what is two apart in a list ends up side by side.
        static (string Name, float Size)[] Kept(Trade use) => use switch
        {
            Trade.Fish => new[] { ("net-a", .8f), ("basket-b", 1), ("bucket-b", 1f), ("basket-a", 1.15f), ("basket-b", .9f), ("rope-a", 1f) },
            Trade.Mill => new[] { ("crate-b", 1), ("basket-b", 1.1f), ("basket-b", 1), ("bucket-b", 1f), ("crate-a", .92f), ("crate-b", .95f) },
            Trade.Inn => new[] { ("crate-a", .92f), ("pot-b", 1), ("crate-b", 1), ("bucket-a", .8f) },
            Trade.Market => new[] { ("crate-b", 1), ("basket-a", 1.15f), ("basket-b", 1) },
            Trade.Garden => new[] { ("pot-a", 1.25f), ("bucket-b", 1f), ("basket-b", 1), ("pot-a", 1f) },
            Trade.Grain => new[] { ("basket-b", 1.1f), ("bucket-b", 1f), ("crate-b", 1) },
            _ => new[] { ("basket-b", 1), ("bucket-a", .8f) }
        };

        // Along the front wall, from both corners toward the door, for as long
        // as there is wall and the way in stays clear.
        static void Doorstep(List<Strewn> laid, IIsland island, RunPlan plan, int index)
        {
            var plot = island.Plots[index];
            Block wall = plot.Walls;
            Point off = plot.Door - wall.Center;
            bool side = Abs(off.X) - wall.Half.X > Abs(off.Z) - wall.Half.Z;
            Point front = side ? new Point(off.X > 0 ? 1 : -1, 0) : new Point(0, off.Z > 0 ? 1 : -1), along = front.Right;
            float half = side ? wall.Half.Z : wall.Half.X, depth = side ? wall.Half.X : wall.Half.Z, door = off.Dot(along);
            var kept = Kept(plot.Use);
            float right = .22f, left = .22f;    // wall taken from either corner
            for (int i = 0; i < kept.Length; i++)
            {
                int part = Scans.Find(kept[i].Name);
                ref readonly var scan = ref Scans.At(part);
                float size = kept[i].Size;
                if (scan.Height * size > Knee) continue;
                // Its long side lies against the wall.
                bool lengthwise = scan.MaxZ - scan.MinZ > scan.MaxX - scan.MinX;
                float wide = .5f * size * (lengthwise ? scan.MaxZ - scan.MinZ : scan.MaxX - scan.MinX), deep = .5f * size * (lengthwise ? scan.MaxX - scan.MinX : scan.MaxZ - scan.MinZ);
                int hand = (i + index) % 2 == 0 ? 1 : -1;
                float at = hand * (half - wide - (hand > 0 ? right : left));
                if (hand * (at - door) < wide + .86f) continue;
                Point p = wall.Center + front * (depth + deep + .16f) + along * at;
                if (!Free(island, plan, index, p, Max(wide, deep)) || !Seat(island, p, scan.Radius * size * .85f, out float foot)) continue;
                if (hand > 0) right += 2 * wide + .16f; else left += 2 * wide + .16f;
                // The next one shows another side, a long one its other end.
                bool even = Abs(wide - deep) < .15f * wide;
                float yaw = front.Yaw + (lengthwise ? PI / 2 : 0) + (i / 2 + index) * (even ? PI / 2 : PI) + .09f * (hand + (i + index) % 3 - 1);
                laid.Add(new Strewn(new V(p.X, foot, p.Z), yaw, size, part));
            }
        }

        static float Gap(in Block wall, Point p) =>
            new Point(Max(0, Abs(p.X - wall.Center.X) - wall.Half.X), Max(0, Abs(p.Z - wall.Center.Z) - wall.Half.Z)).Length;

        static bool Off(IReadOnlyList<Point> way, Point p, float clear)
        {
            for (int i = 1; i < way.Count; i++)
            {
                Point a = way[i - 1], b = way[i] - a;
                float t = b.Squared > 0 ? Rules.Clamp((p - a).Dot(b) / b.Squared, 0, 1) : 0;
                if ((a + b * t).Distance(p) < clear) return false;
            }
            return true;
        }

        static bool Free(IIsland island, RunPlan plan, int own, Point p, float reach)
        {
            for (int i = 0; i < island.Plots.Count; i++)
            {
                var plot = island.Plots[i];
                if (plot.Door.Distance(p) < reach + .8f) return false;
                if (i != own && Gap(plot.Walls, p) < reach + .3f) return false;
            }
            if (!Off(island.Road, p, reach + 1.1f)) return false;
            if (plan != null)
            {
                foreach (var trail in plan.Trails) if (!Off(trail, p, reach + .5f)) return false;
                foreach (var spot in plan.Spots) if (spot.At.Distance(p) < spot.Solid + reach + .4f) return false;
            }
            return p.Distance(island.Port.Market) > 2 + reach && p.Distance(island.Port.Counter) > 1.4f + reach;
        }
    }
}
