using System;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static Village Reload(IIsland map, Village v)
        {
            byte[] bytes = v.Save();
            var restored = Village.Restore(map, bytes);
            Require(bytes.Length < 65536 && restored.Tick == v.Tick && restored.Clock == v.Clock &&
                    bytes.AsSpan().SequenceEqual(restored.Save()) && restored.Events.Length == 0,
                    "life section failed canonical reload or replayed one-shot events");
            return restored;
        }

        static void SameLifeEvents(Village a, Village b)
        {
            Require(a.Events.Length == b.Events.Length, "checkpoint lost a life event");
            for (int i = 0; i < a.Events.Length; i++)
            {
                LifeEvent e = a.Events[i], f = b.Events[i];
                Require(e.Tick == f.Tick && e.Source == f.Source && e.Id == f.Id && e.Cue == f.Cue &&
                        e.Goods == f.Goods && e.Position.Equals(f.Position) && e.Y == f.Y &&
                        e.Strength == f.Strength && e.Surface == f.Surface && e.Wetness == f.Wetness &&
                        e.Amount == f.Amount, "different life event after reload");
            }
        }

        sealed class LifeAudit
        {
            readonly IIsland map;
            readonly Woods woods;
            readonly Resident[] last;
            readonly Sheep[] sheep;
            readonly Bird[] birds;
            readonly bool[] outDoor, inDoor, work, rested;
            int attendance, contacts, landings, hayDelivered, hayEaten, kernels, eaten;
            int farmerBends;
            float closestSheep = float.PositiveInfinity, closestBird = float.PositiveInfinity;

            public LifeAudit(IIsland map, Village v)
            {
                this.map = map;
                woods = Woods.For(map);
                last = v.Residents.ToArray();
                sheep = v.Sheep.ToArray();
                birds = v.Birds.ToArray();
                outDoor = new bool[last.Length];
                inDoor = new bool[last.Length];
                work = new bool[last.Length];
                rested = new bool[sheep.Length];
                foreach (var r in last)
                {
                    Require(r.InBed && r.Identity.People == last[0].Identity.People, "ordinary start or common culture");
                    foreach (var peer in last)
                        if (peer.Id != r.Id)
                            Require(!peer.Home.Bed.Equals(r.Home.Bed) && r.Identity.Face != peer.Identity.Face &&
                                    r.Identity.Voice != peer.Identity.Voice, "shared address or duplicated identity");
                }
            }

            void Footprint(Point from, Point at, float y, float radius, int owner)
            {
                for (int i = 0; i < map.Walls.Count; i++)
                {
                    Block wall = map.Walls[i];
                    if (owner >= 0 && wall.Center.Equals(last[owner].Home.Walls.Center))
                    {
                        Home h = last[owner].Home;
                        if (wall.Contains(at, radius - 0.0001f))
                            Require(MathF.Abs((at - h.Door).Dot(h.Outward.Right)) + radius < Home.HalfOpening,
                                    "resident entered through a wall");
                        continue;
                    }
                    Require(!wall.Contains(at, radius - 0.0001f) && !wall.Contains((from + at) * 0.5f, radius - 0.0001f),
                            "body inside another building or rock");
                }
                // Nobody who lives here walks through a tree.
                if (at.Finite && woods.Meets(from, at, radius - .02f, out int tree))
                    throw new InvalidOperationException($"body at {at} inside a tree {woods[tree].Radius:F2} m wide at {woods[tree].At} on {map.Seed}, surveyed {woods[tree].Surveyed}, owner {owner}");
                Surface s = map.Sample(at);
                Require(at.Finite && Rules.Finite(y) && y >= s.Water - 0.055f, "unsupported contact");
                for (int i = 0; i < map.Trees.Count; i++)
                {
                    var stem = map.Trees[i];
                    Require(stem.At.Distance(at) + 0.0001f >= radius + Rules.Clamp(stem.Height * 0.024f, 0.085f, 0.46f),
                            "body overlapped a measured trunk");
                }
            }

            public void Measure(Village v)
            {
                foreach (var r in v.Residents)
                {
                    Resident prev = last[r.Id];
                    float step = prev.Position.Distance(r.Position);
                    Require(step * Rules.Hz < 1.76f && MathF.Abs(prev.Y - r.Y) <= 0.33f,
                            "discontinuous human step");
                    if ((r.Velocity - (r.Position - prev.Position) * Rules.Hz).Squared >= 0.00001f ||
                        !(r.Wetness >= 0 && r.Wetness <= 1 && r.Pressure >= 1 &&
                          r.Phase >= 0 && r.Phase < 1 && r.Gaze.Finite))
                        throw new System.IO.InvalidDataException($"motion {v.Tick}/{r.Id} {prev.Errand} to {r.Errand}, " +
                            $"distance {step}, velocity {r.Velocity}, pressure {r.Pressure}, phase {r.Phase}");
                    if (r.Job == Job.Sleep) Require(r.InBed, "sleep outside assigned bed");
                    if (r.Job == Job.Tend && v.Clock < Rules.Dusk) work[r.Id] = true;
                    if (r.Id == v.Attendant && r.Job == Job.Tend && r.Position.Distance(map.Port.Seller) < 0.2f) attendance++;
                    if (step > 0)
                    {
                        Footprint(prev.Position, r.Position, r.Y, 0.265f + (prev.LoadKg > 0 ? 0.05f : 0), r.Id);
                        float a = r.Home.Depth(prev.Position), b = r.Home.Depth(r.Position);
                        if (a > 0 && b <= 0) outDoor[r.Id] = true;
                        if (a < 0 && b >= 0) inDoor[r.Id] = true;
                        if (r.Id == v.Farmer && r.Errand == Errand.Pasture && r.Position.Z > -294 &&
                            r.Position.X > 48) farmerBends++;
                    }
                    last[r.Id] = r;
                }
                foreach (var s in v.Sheep)
                {
                    var prev = sheep[s.Id];
                    if (!prev.Position.Equals(s.Position))
                    {
                        Require(prev.Position.Distance(s.Position) * Rules.Hz < 2.62f, "sheep jumped");
                        Footprint(prev.Position, s.Position, s.Y, 0.33f, -1);
                    }
                    if (s.Pose == SheepPose.Rest)
                    {
                        Require(s.Position.Distance(s.Bed) < 0.15f, "rest outside bedding");
                        if (v.Clock >= Rules.Dusk) rested[s.Id] = true;
                    }
                    if (s.Drinks != prev.Drinks)
                        Require(s.Position.Distance(map.Farm.Drink) < 0.15f, "remote drink");
                    if (s.FedGrams != prev.FedGrams)
                        Require(s.Position.Distance(map.Farm.Shelter + map.Farm.Outward.Right * 1.24f) <= 1.07f,
                                "remote bite");
                    foreach (var other in v.Sheep)
                        if (s.Id > other.Id) closestSheep = MathF.Min(closestSheep, s.Position.Distance(other.Position));
                    sheep[s.Id] = s;
                }
                foreach (var b in v.Birds)
                {
                    Bird prev = birds[b.Id];
                    Require(b.Position.Distance(prev.Position) * Rules.Hz < 4 && MathF.Abs(b.Y - prev.Y) < 0.19f &&
                            (!b.Airborne || !b.Feeding), "bird jump or airborne meal");
                    if (prev.Airborne && !b.Airborne) landings++;
                    if (!b.Airborne)
                    {
                        Footprint(prev.Position, b.Position, b.Y, 0.14f, -1);
                        foreach (var other in v.Birds)
                            if (b.Id > other.Id && !other.Airborne)
                                closestBird = MathF.Min(closestBird, b.Position.Distance(other.Position));
                    }
                    birds[b.Id] = b;
                }
                foreach (var e in v.Events)
                {
                    Require(e.Tick == v.Tick && e.Position.Finite && Rules.Finite(e.Strength), "unresolved event");
                    if (e.Cue == LifeCue.Step)
                    {
                        contacts++;
                        if (e.Source == Source.Resident)
                        {
                            var r = v.Residents[e.Id];
                            Require(r.Position.Equals(e.Position) && r.Y == e.Y && r.Wetness == e.Wetness &&
                                    r.Motion.Surface == e.Surface, "footstep used different support");
                        }
                    }
                    if (e.Cue == LifeCue.Rack) hayDelivered += e.Amount;
                    if (e.Cue == LifeCue.Spill) kernels += e.Amount * 25;
                    if (e.Cue == LifeCue.Peck) eaten += e.Amount;
                }
            }

            public void Finish(Village v)
            {
                Require(Array.TrueForAll(outDoor, x => x) && Array.TrueForAll(inDoor, x => x) &&
                        Array.TrueForAll(work, x => x), "incomplete commute or empty workplace");
                Require(Array.TrueForAll(rested, x => x) && closestSheep >= 0.718f, "sheep contact or night shelter");
                Require(v.Attendant >= 0 && attendance >= Rules.Hz && farmerBends > 0 && contacts > 100, "missing work");
                Require(closestBird >= 0.14f && landings > 7 && eaten > 0 && eaten <= kernels, "market flock inactivity");
                foreach (var s in v.Sheep)
                {
                    Require(s.GrazedGrams > 0 && s.Drinks > 0, "no forage or water");
                    hayEaten += s.FedGrams;
                }
                Require(hayDelivered == 1000 && hayEaten > 0 && hayEaten + v.FodderGrams == 1000,
                        "hay lost or duplicated between rack and mouths");
                Console.WriteLine($"  stepped {contacts}, staffed {attendance} ticks, hay eaten {hayEaten} g, " +
                    $"birds {landings} landings and {eaten} kernels, sheep gap {closestSheep:F3} m, bird gap {closestBird:F3} m");
            }
        }
    }
}
