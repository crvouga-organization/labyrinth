using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // One thing standing on the island. When is null for what never changes.
    // The game, the offline studio and the checks all place this same list.
    internal readonly struct IslandPiece
    {
        public readonly string Key;             // equal keys share one mesh
        public readonly Func<Fittings> Shape;
        public readonly Point At;
        public readonly float Y, Yaw, Wide, Tall;
        public readonly Func<RunState, bool> When;
        public readonly bool Flat;              // throws no shadow worth drawing
        public IslandPiece(string key, Func<Fittings> shape, Point at, float y, float yaw, Func<RunState, bool> when = null,
                           float wide = 1, float tall = 1, bool flat = false)
        {
            Key = key; Shape = shape; At = at; Y = y; Yaw = yaw; When = when; Wide = wide; Tall = tall; Flat = flat;
        }
    }

    internal static class IslandPieces
    {
        public const float TollPivot = 1.2f, TollReach = 2.15f, BeaconTop = 2.95f;

        // Project the current inventory onto the same launch frame that
        // carries the hull. No index in the preceding list identifies an
        // item after a pickup, handoff or drop.
        public static Matrix4x4 LooseGear(in Pile pile, in Harbor harbor, in BoatPose current,
                                         in BoatPose visible, in Ride ride)
        {
            if (!pile.OnLaunch(harbor, current))
                return Matrix4x4.CreateRotationY(pile.At.X * 3) * Matrix4x4.CreateTranslation(pile.At.X, pile.Y, pile.At.Z);
            Point local = current.Local(pile.At);
            var hull = TenderRig.Frame(TenderPart.Cutter, harbor, visible, ride);
            bool slope = visible.Davits && local.Z > visible.Heel && local.Z < Tender.Head;
            var turn = slope ? hull.Turn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, visible.BrowAngle) : hull.Turn;
            var result = Matrix4x4.CreateFromQuaternion(turn);
            float height = visible.Davits ? visible.Rise(local.Z) : 0;
            result.Translation = hull.Position(new Vector3(local.X, height, local.Z));
            return result;
        }

        public static List<IslandPiece> For(RunPlan plan, IIsland island)
        {
            var list = new List<IslandPiece>();
            if (plan.Edition < 2) return list;
            var woods = Woods.For(island, plan);
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                int index = i, arg = spot.Arg;
                float yaw = spot.Facing.Yaw;
                void Put(string key, Func<Fittings> shape, Func<RunState, bool> when = null) => list.Add(new IslandPiece(key, shape, spot.At, spot.Y, yaw, when));
                bool Opened(RunState run) => run.Has(index, RunState.Opened);
                switch (spot.Kind)
                {
                    case SpotKind.Wreck when plan.SalvageTrail >= 0 && (Wreckage)arg != Wreckage.Packs:
                        list.Add(new IslandPiece("Spill " + i, () => Fittings.Spill(island, spot, plan.Trails[plan.SalvageTrail]),
                                                 spot.At, spot.Y, 0, flat: true));
                        break;
                    case SpotKind.Place:
                        if (plan.Edition >= 3 && (PlaceKind)arg == PlaceKind.Trap)
                        {
                            var set = plan.Creel;
                            Put("Place " + index, () => Fittings.NetBench(set != null).Footed(Fall(island, spot)));
                            if (spot.A.Ware == Ware.Snare)
                            {
                                Point hook = Fishery.AtBenchHook(spot);
                                list.Add(new IslandPiece("Bench snare", Fittings.LoopOnHook, hook, spot.Y + Fishery.BenchHook, yaw,
                                    run => set?.Pair == true ? set.Available(run, false) : !run.Has(index, 1)));
                            }
                            if (set == null) break;
                            float toe = island.Sample(set.Peg).Y - set.Foot;
                            list.Add(new IslandPiece("Fishing line " + index, () => Fittings.SetBasket(set, toe),
                                set.Bank, set.Foot, set.Out.Yaw));
                            if (set.Pair)
                                list.Add(new IslandPiece("Bank snare", Fittings.LoopOnHook,
                                    set.Loop, set.Hook, set.Out.Yaw + MathF.PI, run => set.Available(run, true)));
                        }
                        else if (plan.Lookout is TimberLookout tower && tower.Index == index)
                        {
                            Put("Lookout " + index, () => Fittings.Lookout(Fall(island, spot), tower, island.Frame.North));
                            for (int k = 0; k < 3; k++)
                            {
                                Lot lot = spot.Lot(k);
                                if (lot.Empty) continue;
                                int slot = k;
                                Put("Watch " + k + " " + lot.Ware, () => Fittings.WatchSupplies(tower, island, lot.Ware),
                                    run => !run.Has(index, (byte)(1 << slot)));
                            }
                        }
                        else if (plan.Edition >= 3 && Scavenger.Table(spot))
                        {
                            Put("Place " + index, () => Fittings.Landmark((PlaceKind)arg).Provisions(spot).Footed(Fall(island, spot)));
                            Point tray = Scavenger.Counter(spot);
                            for (int k = 0; k < 2; ++k)
                            {
                                int slot = k;
                                var lot = spot.Lot(k);
                                if (lot.Empty || !Scavenger.Food(lot.Ware)) continue;
                                list.Add(new IslandPiece("Provisions " + lot.Ware, () => Fittings.Pile(lot.Ware), tray,
                                    spot.Y + Scavenger.Shelf(slot), yaw, run => !run.Has(index, (byte)(1 << slot))));
                            }
                        }
                        else Put("Place " + index, () => Fittings.Landmark((PlaceKind)arg).Footed(Fall(island, spot)));
                        break;
                    case SpotKind.Errand:
                        var quest = plan.Jobs[arg].Quest;
                        var ready = (Mark)((int)Mark.Ready0 + arg);
                        Put("Errand " + quest, () => Fittings.Token(quest, false), run => !Opened(run) && !run.Knows(ready));
                        Put("Errand done " + quest, () => Fittings.Token(quest, true), run => Opened(run) || run.Knows(ready));
                        break;
                    case SpotKind.Lore: Put("Old stone " + arg, () => Fittings.Writing(arg)); break;
                    case SpotKind.Blind:
                        Put("Blind", () => Fittings.Blind(false), run => !Opened(run));
                        Put("Blind pulled", () => Fittings.Blind(true), Opened);
                        break;
                    case SpotKind.Pool:
                        var pool = plan.Pools[arg];
                        list.Add(new IslandPiece("Pool " + arg, () => Fittings.Puddle(pool, island, plan.Card.Cold), pool.At, pool.Y, 0, flat: true));
                        list.Add(new IslandPiece("Boards", () => Fittings.Boards(pool.Radius), pool.At, pool.Y + .02f, Along(island, pool.At).Yaw,
                            run => (run.Planked & 1 << arg) != 0));
                        break;
                    case SpotKind.Person:
                        var who = (Person)arg;
                        if (who > Person.Keeper || spot.InShop) break;
                        Put("Dressing " + arg, () => Fittings.Dressing(plan.Theme, arg, Fall(island, spot)));
                        // A trader still working the counter needs it open.
                        Put("Shutters", Fittings.Shuttered, run => run.LegacyAlarm || !run.Present(index));
                        break;
                }
                if (!plan.Shut(i)) continue;
                float wide = spot.Solid + .3f;
                list.Add(new IslandPiece("Brambles", () => Fittings.Bramble(false), spot.At, spot.Y, yaw, run => !run.Has(index, RunState.Cut), wide, .5f + .5f * wide));
                list.Add(new IslandPiece("Bramble stubs", () => Fittings.Bramble(true), spot.At, spot.Y, yaw, run => run.Has(index, RunState.Cut), wide));
            }

            // The dead walk from somewhere. On a haunted island every grave is
            // open from the start. Elsewhere the last two open in the night.
            for (int i = 0; i < plan.Walkers.Count; i++)
            {
                bool late = plan.Theme != Theme.Haunted;
                if (late && i < plan.Walkers.Count - 2 || plan.Walkers[i].Kind != FoeKind.Acolyte) continue;
                Point road = plan.Walkers[i].At, ahead = Along(island, road), at = default;
                float level = island.Sample(road).Y, best = 1.2f;
                foreach (int side in new[] { 1, -1 })
                foreach (float along in new[] { 0f, 2.5f, -2.5f, 5 })
                {
                    Point p = road + ahead.Right * (4.6f * side) + ahead * along;
                    var here = island.Sample(p);
                    bool clear = here.Depth <= 0;
                    foreach (var s in plan.Spots) clear &= s.At.Distance(p) > s.Solid + 1.6f;
                    clear &= !woods.Meets(p, p, 1.6f, out _);
                    float step = MathF.Abs(here.Y - level);
                    if (clear && step < best - .1f) { best = step; at = p; }
                }
                if (best == 1.2f) continue;
                list.Add(new IslandPiece("Grave", Fittings.Grave, at, island.Sample(at).Y, ahead.Yaw,
                    late ? run => run.Since(Dawn.Graves) : (Func<RunState, bool>)null));
            }
            if (plan.Tolled) list.Add(new IslandPiece("Toll posts", Fittings.TollPosts, plan.Gate, island.Sample(plan.Gate).Y, plan.GateAhead.Yaw));
            return list;
        }

        // How far the ground lies above or below a thing's own floor, in its
        // own metres to the right and ahead.
        public static Func<float, float, float> Fall(IIsland island, Spot spot) =>
            (x, z) => island.Sample(spot.At + spot.Facing.Right * x + spot.Facing * z).Y - spot.Y;

        // A lit beacon can be seen from the ship.
        public static List<(Point At, float Y, int Spot)> Beacons(RunPlan plan)
        {
            var list = new List<(Point, float, int)>();
            for (int i = 0; i < plan.Spots.Count; i++)
                if (plan.Spots[i].Kind == SpotKind.Errand && plan.Jobs[plan.Spots[i].Arg].Quest is (Quest.Lamp or Quest.Watch))
                    for (int k = 0; k < plan.Spots.Count; k++)
                        if (plan.Place(k) == PlaceKind.Beacon) list.Add((plan.Spots[k].At, plan.Spots[k].Y + BeaconTop, i));
            return list;
        }

        public static Point Along(IIsland island, Point at)
        {
            Point way = new Point(0, 1);
            float near = float.MaxValue;
            for (int i = 1; i < island.Road.Count; i++)
            {
                Point leg = island.Road[i] - island.Road[i - 1];
                if (leg.Squared < .01f) continue;
                float t = Rules.Clamp((at - island.Road[i - 1]).Dot(leg) / leg.Squared, 0, 1), off = at.Distance(island.Road[i - 1] + leg * t);
                if (off < near) { near = off; way = leg.Unit; }
            }
            return way;
        }
    }
}
