using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Two paths to one bank. A hunter can also arrive where the boar
        // feeds at its door. Move the second home far away to isolate it.
        sealed class SharedBank : TrailIsland, ILayeredIsland
        {
            readonly IslandAtlas history;
            IslandAtlas ILayeredIsland.Atlas => history;

            internal SharedBank(bool hunt, bool apart = false) :
                base(GuideForm(Creature.Boar), local: true, population: 8)
            {
                var sites = new List<SiteRecord>(Atlas.Wildlife.Map.Sites);
                var species = GuideForm(hunt ? Creature.Wolf : Creature.Goat);
                Point Place(float x, float z) => Frame.ToGeographic(new Point(x, z));
                Point home = Place(-8, 0);
                Point food = Place(hunt ? 0 : -12, 0);
                Point water = Place(apart ? -8 : 0, 6.4f);
                var guest = new Colony
                {
                    Species = species.Id, Home = species.Home, Population = 4,
                    Root = home, Cell = SurveyGrid.Index(home), Food = SurveyGrid.Index(food),
                    Water = SurveyGrid.Index(Place(apart ? -8 : 0, 8)), RangeMetres = 20,
                    Prey = hunt ? 1 : 0
                };
                int parent = sites.Count + 1;
                sites.Add(new SiteRecord { Kind = Feature.Colony, Subtype = species.Id, At = home,
                    Direction = Frame.North, Y = Sample(Frame.ToWorld(home)).Y, Radius = .25f, Height = .18f });
                void At(byte leg, Point p) => sites.Add(new SiteRecord { Kind = Feature.Trail,
                    Subtype = leg, Parent = parent, At = p, Source = leg == 1 ? guest.Food : guest.Water });
                At(1, home); At(1, food);
                At(2, home); At(2, water);
                var wildlife = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count],
                    sites.ToArray()), new[] { Atlas.Wildlife.Homes[0], guest });
                history = new IslandAtlas(Atlas.Land, null, null, Atlas.Ancients, Atlas.Ruins, Atlas.Regrowth,
                                          wildlife, Atlas.Town);
            }
        }

        static void CheckBankTraffic()
        {
            var groups = new WildlifeRoutes(new SharedBank(false)).Ranges;
            var lone = new WildlifeRoutes(new SharedBank(false, true)).Ranges;
            var first = groups[0];
            var second = groups[1];
            int visitors = 0, waits = 0;
            for (int t = 0; t < Rules.Day; t += 3)
            {
                int drinking = 0;
                for (int h = 0; h < groups.Count; h++)
                {
                    var range = groups[h];
                    for (int slot = 0; slot < range.Slots; slot++)
                        if (range.ObserveSlot(t, slot, out _, out var pose) && pose.Action == WildAction.Drink)
                        {
                            ++drinking;
                            visitors |= 1 << h;
                        }
                }
                Require(drinking < 2, "a second herd drank through the first");
                if (first.ObserveSlot(t, 0, out _, out var body) &&
                    (!lone[0].ObserveSlot(t, 0, out _, out var control) || body.Action != control.Action)) ++waits;
            }
            Require(first.Water[first.Water.Count - 1].At.Equals(second.Water[second.Water.Count - 1].At) &&
                    visitors == 3 && waits > 0, "neighbouring trips ignored access to a shared bank");
            // Moving the second herd's water changes the wait. It must
            // leave every station of the first herd's trip in place.
            CheckLeg(first.Water, lone[0].Water);
            CheckLeg(first.Water.Inbound, lone[0].Water.Inbound);

            static void CheckLeg(WildTrail shared, WildTrail separate)
            {
                Require(shared.Count == separate.Count && shared.End == separate.End,
                        "a neighbour changed the route to the bank");
                for (int i = 0; i < shared.Count; ++i)
                {
                    var a = shared[i]; var b = separate[i];
                    Require(a.At.Equals(b.At) && a.Y == b.Y && a.Along == b.Along && a.Support == b.Support,
                            "a neighbour moved a contact along the bank route");
                }
            }
        }

        static void CheckDepartures()
        {
            CheckBankTraffic();
            CheckLairs();
            static Point End(WildTrail t) => t[t.Count - 1].At;
            var lone = new WildlifeRoutes(new TrailIsland(GuideForm(Creature.Boar), local: true, population: 8)).Ranges[0];
            var map = new SharedBank(true);
            var nearby = new WildlifeRoutes(map).Ranges;
            var replay = new WildlifeRoutes(new SharedBank(true)).Ranges;
            var remote = new WildlifeRoutes(new SharedBank(false, true)).Ranges[0];
            var prey = nearby[0];
            var hunter = nearby[1];
            var wolf = End(hunter.Food);
            Require(prey.Food.Length == 0 && hunter.Food.End == TrailEnd.Resource && hunter.Food.Length > 0 &&
                    hunter.Colony.Prey == prey.Index + 1 && SurveyGrid.Index(map.Frame.ToGeographic(wolf)) == prey.Colony.Cell &&
                    wolf.Distance(prey.Food[0].At) > .5f * (prey.Species.Length + hunter.Species.Length) &&
                    hunter.Water.End == TrailEnd.Resource && End(hunter.Water).Equals(End(prey.Water)),
                    "lost a real bank or investigated the inside of an occupied refuge");

            var positions = new WildPose[prey.Slots + hunter.Slots];
            var old = new WildPose[positions.Length];
            var members = new int[positions.Length];
            var seen = new bool[prey.Colony.Population + hunter.Colony.Population];
            int sharing = 0, meals = 0, hunting = 0, drinks = 0, overlap = 0;
            for (int t = 0; t < Rules.Day; t++)
            {
                int count = 0;
                for (int j = 0; j < positions.Length; ++j)
                {
                    bool chase = j >= prey.Slots;
                    int slot = chase ? j - prey.Slots : j;
                    var r = chase ? hunter : prey;
                    bool visible = r.ObserveSlot(t, slot, out int id, out var p);
                    if (t % 251 == 0)
                    {
                        Require(visible == replay[r.Index].ObserveSlot(t, slot, out int k, out var copy) &&
                                k == id && p.Equals(copy), "skipped observations changed a scheduled visit");
                        if (!chase)
                            Require(lone.ObserveSlot(t, slot, out int a, out var first) ==
                                    remote.ObserveSlot(t, slot, out int b, out var second) &&
                                    a == b && first.Equals(second), "a distant bank changed local traffic");
                    }
                    if (!visible) { members[j] = 0; continue; }
                    seen[(chase ? prey.Colony.Population : 0) + id] = true;
                    if (p.Action == WildAction.Feed) ++meals;
                    if (p.Action == WildAction.Drink) drinks |= chase ? 2 : 1;
                    if (p.Action == WildAction.Search)
                    {
                        ++hunting;
                        Require(p.At.Distance(wolf) < .0001f, "hunter stopped outside the fitted track");
                    }
                    if (members[j] == id + 1)
                    {
                        Require(p.Forward.Dot(old[j].Forward) > 0 &&
                                p.At.Distance(old[j].At) < r.Pace * Rules.Seconds + .001f,
                                "a turn snapped or an animal skipped a step");
                    }
                    old[j] = p;
                    members[j] = id + 1;
                    for (int i = 0; i < count; ++i)
                    {
                        if (positions[i].Action == WildAction.Drink && p.Action == WildAction.Drink) ++overlap;
                        Require(p.At.Distance(positions[i].At) > .46f * Min(prey.Species.Length, hunter.Species.Length),
                                "two visitors merged on a measured approach");
                    }
                    positions[count++] = p;
                }
                if (count >= 2) ++sharing;
            }
            Require(meals > 0 && hunting > 0 && drinks == 3 && sharing > 0 && overlap == 0 &&
                    System.Array.TrueForAll(seen, present => present), "a bank visitor or its journey disappeared");
        }
    }
}
