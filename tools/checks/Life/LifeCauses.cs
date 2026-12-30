using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void OccupiedRetreat(FieldIsland site)
        {
            // Collinear grazing patches can leave the preferred 2.8 m
            // escape occupied. Hold another body there for the whole call.
            var calm = new Village(site);
            var called = Reload(site, calm);
            var ewe = calm.Sheep[0];
            var facing = Point.Forward(ewe.Yaw);
            var front = ewe.Position + facing * 3;
            var behind = ewe.Position - facing * 3.35f;
            var ground = new Ground(site, true);
            Require(ground.Dry(front, 0.34f) && ground.Dry(behind, 0.34f) &&
                    ground.Clear(ewe.Position, behind, 0.33f), "lost escape geometry");
            var crew = new[] { LifeWitness(site, front), LifeWitness(site, behind) };
            var call = new[] { new Command(1, default, 0, action: Verb.Call) };
            LifeTick(site, calm, crew);
            LifeTick(site, called, crew, call);
            var replay = Reload(site, called);
            for (int i = 1; i < Rules.Hz; i++)
            {
                LifeTick(site, calm, crew);
                LifeTick(site, called, crew);
                LifeTick(site, replay, crew);
                SameLifeEvents(called, replay);
                Require(called.Sheep[0].Position.Distance(behind) >= 0.72f, "fled through a bystander");
            }
            var after = called.Sheep[0];
            Require(calm.Sheep[0].Position.Equals(ewe.Position) &&
                    after.Position.Distance(front) > ewe.Position.Distance(front) + 0.2f &&
                    called.Save().AsSpan().SequenceEqual(replay.Save()) && called.Crop == calm.Crop,
                    "blocked escape froze the flock or lost its restart");
            Console.WriteLine($"Occupied retreat, {after.Position.Distance(ewe.Position):F2}m away with replay");
        }

        static void ShallowDeparture(JsonElement fixture)
        {
            // Seed 1's return walk stopped at 54.95 mm of water. Reproduce
            // the narrow deeper strip on a synthetic shore. A walking
            // step crosses it, but a worker starting from rest cannot.
            const float radius = 0.315f;
            var plain = new FieldIsland(fixture);
            Point start = new Point(170, -420);
            while (plain.Sample(start).Depth < 0.04f && start.Z > -440) start -= new Point(0, 0.01f);
            Point goal = start + new Point(0, 5);
            var wet = new FieldIsland(fixture, channel: p => p.Z > start.Z && p.Z < start.Z + 0.01f &&
                                                          MathF.Abs(p.X - start.X) < 0.04f);
            var ground = new Ground(wet, false);
            var path = new Footpath();
            const float first = 2.35f / (Rules.Hz * Rules.Hz);
            Require(wet.Sample(start).Equals(plain.Sample(start)) && wet.Sample(goal).Equals(plain.Sample(goal)) &&
                    ground.Clear(start, start + new Point(0, 0.035f), radius) &&
                    !ground.Clear(start, start + new Point(0, first), radius), "lost narrow waterline fixture");
            Require(new PedestrianSearch(ground, wet).Plan(path, start, goal, 0.045f, radius, default, 1) &&
                    path.Count > 1 && ground.Clear(start, start + (path.Points[0] - start).Unit * first, radius),
                    "a wet first step stranded a stationary carrier");
            Require(new PedestrianSearch(new Ground(plain, false), plain)
                    .Plan(path, start, goal, 0.045f, radius, default, 1) && path.Count == 1,
                    "the dry departure still took a detour");
        }

        static void RoadAcrossStream(JsonElement fixture)
        {
            // The only ford lies well upstream of both endpoints. Both shores
            // are open, so an unassisted local grid runs out of frontier.
            var start = new Point(170, -280);
            var goal = new Point(226, -280);
            var road = new[] { start, new Point(190, -170), new Point(206, -170), goal };
            bool Stream(Point p) => MathF.Abs(p.X - 198) < 2;
            bool StreamWithFord(Point p) => Stream(p) && MathF.Abs(p.Z + 170) > 2;
            var site = new FieldIsland(fixture, road: road, channel: StreamWithFord);
            var closed = new FieldIsland(fixture, road: road, channel: Stream);
            const float load = 0.315f, reach = 0.39f;
            var ground = new Ground(site, false);
            var path = new Footpath();
            bool Walk(FieldIsland island) => new PedestrianSearch(new Ground(island, false), island)
                .Plan(path, start, goal, reach, load, default, 1.2f);
            Require(!ground.Clear(start, goal, load) && ground.Clear(road[1], road[2], load),
                    "stream fixture lost its dry crossing");
            Require(Walk(site), "missed a reachable bank beside the surveyed road");
            bool crossed = false;
            Point at = start;
            for (int i = 0; i < path.Count; i++)
            {
                Point next = path.Points[i];
                Require(ground.Clear(at, next, load), "unsafe loaded step along the road");
                if (at.X < 198 && next.X >= 198)
                {
                    float z = at.Z + (next.Z - at.Z) * ((198 - at.X) / (next.X - at.X));
                    Require(MathF.Abs(z + 170) <= 2, "walk crossed the stream outside the ford");
                    crossed = true;
                }
                at = next;
            }
            Require(crossed && at.Distance(goal) <= reach, "walk stopped short of the far bank");
            // Keep both endpoints and the road fixed. Rising water closes only the ford.
            var ford = new Point(198, -170);
            Surface dry = site.Sample(ford), flooded = closed.Sample(ford);
            Require(dry.Y == flooded.Y && dry.Depth == 0 && flooded.Depth > 0.4f, "ford geometry changed");
            Require(site.Sample(start).Equals(closed.Sample(start)) && site.Sample(goal).Equals(closed.Sample(goal)) &&
                    !Walk(closed) && path.Waiting && path.Count == 0, "flooded road retained a partial route");
        }

        static void DoorStandoff(JsonElement fixture)
        {
            // Three people leaving and entering the inn on island 1 stood
            // against one another from noon to dawn. Every eighth turn was
            // closed. A step between two of those headings was open.
            Point from = new Point(170, -280);
            var field = new FieldIsland(fixture, channel: _ => false);
            var ground = new Ground(field, false);
            const float radius = .265f;
            var crowd = new[] { new Neighbour(from + new Point(.08f, .59f), .59f, false),
                                new Neighbour(from + new Point(-.32f, -.55f), .64f, false) };
            var path = new Footpath();
            var search = new PedestrianSearch(ground, field);
            // A goal through the open side needs no search. Ask for one behind.
            Point behind = from + new Point(-4, 1);
            Require(!search.Plan(path, from, behind, .045f, radius, crowd, 1.2f), "the standoff was not closed");
            path.Stalled = 4 * Rules.Hz;
            Require(search.Plan(path, from, behind, .045f, radius, crowd, 1.2f) && path.Count == 1,
                    "nobody stepped out of the standoff");
            Point step = path.Points[0];
            Require(ground.Clear(from, step, radius) && Neighbour.Clear(crowd, from, step, PedestrianSearch.Extra),
                    "the step pushed through a shoulder");
            foreach (var other in crowd)
                Require(step.Distance(other.At) > from.Distance(other.At), "the step closed on a neighbour");
            path.Reset();
            Require(search.Plan(path, step, behind, .045f, radius, crowd, 1.2f), "no walk on from the open side");

            var sealedIn = new[] { crowd[0], crowd[1], new Neighbour(from + new Point(.57f, -.17f), .59f, false) };
            path.Reset();
            path.Stalled = 4 * Rules.Hz;
            Require(!search.Plan(path, from, behind, .045f, radius, sealedIn, 1.2f), "walked out through a closed ring");
        }

        static void PassingPlace(JsonElement fixture)
        {
            // Narrow mill lanes on seeds 24 and 42. Walk past a stopped
            // neighbour both mid-trip and on the final approach to work.
            // Flood just the passing space and a loaded walker must wait.
            Point from = new Point(170, -280);
            FieldIsland Lane(float half) => new FieldIsland(fixture, channel: p => MathF.Abs(p.X - from.X) > half);
            var lane = Lane(0.85f);
            var narrow = Lane(0.68f);
            var ground = new Ground(lane, false);
            var crowd = new[] { new Neighbour(from + new Point(0, 2.5f), 0.64f, false) };
            const float radius = 0.315f;
            void Walk(float distance, float reach)
            {
                var path = new Footpath();
                var search = new PedestrianSearch(ground, lane);
                Point to = from + new Point(0, distance);
                bool Pass() => search.Plan(path, from, to, reach, radius, crowd, 1.2f);
                Require(!Pass(), "the bystander did not interrupt the crossing");
                path.Stalled = Rules.Hz / 2;
                Require(Pass() && path.Count > 1, $"missed the narrow passing place on a {distance} m walk");
                Point at = from;
                for (int i = 0; i < path.Count; i++)
                {
                    Point next = path.Points[i];
                    Require(ground.Clear(at, next, radius) && Neighbour.Clear(crowd, at, next, PedestrianSearch.Extra),
                            "the passing step clipped a basket or cut across the water");
                    at = next;
                }
                Require(at.Distance(to) <= reach, "lost the far end of the walk");
                search = new PedestrianSearch(new Ground(narrow, false), narrow);
                path.Reset();
                path.Stalled = Rules.Hz / 2;
                Require(!Pass() && search.Plan(path, from, to, reach, radius, default, 1.2f) && path.Count == 1,
                        "a flooded margin changed the centre of the lane or allowed a pass");
            }
            Walk(9, 0.045f);
            Walk(4, 0.82f);

            // The same blocked lane on the next attempt can have a
            // longer walking allowance. Search again only if a skipped
            // cell has come within that allowance. Recheck a clear lane
            // even after waiting long enough to walk around the island.
            var waiting = new Footpath { Stalled = 20 * Rules.Hz };
            var detour = new PedestrianSearch(new Ground(narrow, false), narrow);
            Point goal = from + new Point(0, 5);
            bool Try(Neighbour[] people) => detour.Plan(waiting, from, goal, .39f, radius, people, 1.2f);
            Require(!Try(crowd), "walker passed a full basket across the flooded lane");
            int tested = narrow.Samples;
            waiting.Stalled++;
            Require(!Try(crowd) && narrow.Samples == tested, "unchanged search expanded the same cells twice");
            waiting.Stalled += 3 * Rules.Hz;
            Require(!Try(crowd) && narrow.Samples > tested, "ignored a newly affordable detour");
            waiting.Stalled += Rules.Day;
            Require(!Try(crowd), "waiting opened the flooded lane");
            tested = narrow.Samples;
            waiting.Stalled += Rules.Hz;
            Require(!Try(crowd) && narrow.Samples == tested, "the same flooded lane was searched again after exhausting every reachable cell");
            Require(Try(Array.Empty<Neighbour>()) && waiting.Count == 1, "the last basket left but the lane stayed blocked");
        }

        static void ClosedCourt(JsonElement fixture)
        {
            // A basket closes the only entrance from a wide bank. Walkers
            // at different distances have to wait on the same side.
            Point bank = new Point(170, -280);
            var site = new FieldIsland(fixture, channel: p =>
                p.Z - bank.Z > 7.25f || p.Z - bank.Z > .6f && MathF.Abs(p.X - bank.X) > .68f);
            var search = new PedestrianSearch(new Ground(site, false), site);
            var path = new Footpath { Stalled = 50 * Rules.Hz };
            var second = new Footpath { Stalled = path.Stalled };
            var queue = new[] { new Neighbour(bank + new Point(0, 2.5f), .69f, false) };
            Point goal = bank + new Point(0, 5.25f);
            bool Plan(Footpath walk, Point at) => search.Plan(walk, at, goal, .12f, .315f, queue, 1.2f);
            void Wait(Footpath walk, Point at)
            {
                int samples = site.Samples;
                Require(!Plan(walk, at) && walk.Waiting && walk.Count == 0, "entered the occupied court");
                int work = site.Samples - samples;
                Require(work < 5000, $"searched the open bank for a closed court ({work} samples)");
            }
            Wait(path, bank);
            Wait(second, bank - new Point(0, 1));
            int prior = site.Samples;
            Require(!Plan(path, bank) && site.Samples - prior < 20, "one walker displaced another's blocked approach");
            queue[0] = new Neighbour(bank + new Point(.92f, .4f), .69f, true);
            Require(Plan(path, bank) && path.Count == 1, "the entrance cleared but the walker stayed outside");

            // An identical queue on a different site still leaves room
            // to pass beside the basket.
            var wide = new FieldIsland(fixture);
            search = new PedestrianSearch(new Ground(wide, false), wide);
            queue[0] = new Neighbour(bank + new Point(0, 2.5f), .69f, false);
            Require(Plan(second, bank - new Point(0, 1)) && second.Count > 1, "a new bank inherited the failed walk");

            // Near a shoulder the first step may separate, never close
            // the gap. Reversing that test would seal this dry elbow.
            var elbow = new FieldIsland(fixture, channel: p =>
                p.Z < bank.Z || p.Z > bank.Z + 3.15f || p.X < bank.X - .15f || p.X > bank.X + 3.2f ||
                p.X > bank.X + .15f && p.Z < bank.Z + 2.85f);
            search = new PedestrianSearch(new Ground(elbow, false), elbow);
            goal = bank + new Point(3, 3);
            queue[0] = new Neighbour(bank - new Point(0, .3f), .69f, false);
            Require(Plan(path, bank) && path.Count > 1, "a walker could not step away from a shoulder to round the turn");
            Require(path.Count == 2 && path.Points[0].Equals(bank + new Point(0, 3)),
                    "the turn moved when searching from the other end");

            // Estimate and departure must agree. The worker keeps a
            // private copy of the route and still sees a new obstruction.
            Point turn = path.Points[0], end = path.Points[1];
            float length = search.Metres(bank, goal, .12f, .315f);
            Require(length == bank.Distance(turn) + turn.Distance(end), "estimated another walk at the elbow");
            prior = elbow.Samples;
            for (int i = 0; i < 2; i++)
            {
                path.Points[0] = default;
                Require(search.Plan(path, bank, goal, .12f, .315f, default, 1.2f) && path.Count == 2 &&
                        path.Points[0].Equals(turn) && path.Points[1].Equals(end) && elbow.Samples == prior,
                        "lost the measured turns before departure");
            }
            queue[0] = new Neighbour(bank + new Point(0, 1.5f), .69f, false);
            Require(!Plan(path, bank), "the empty street estimate took the walker through a new queue");
        }

        static void CrossingQueue(FieldIsland site)
        {
            // The only dry shortcut across the stream is occupied.
            var ground = new Ground(site, true);
            var search = new PedestrianSearch(ground, site);
            Point middle = site.Port.Bridge.Center, step = new Point(3.5f, 0);
            Point from = middle - step, to = middle + step;
            var queue = new Neighbour[4];
            for (int i = 0; i < queue.Length; i++)
                queue[i] = new Neighbour(middle + new Point(0, (i - 1.5f) * 1.1f), 0.64f, false);
            var path = new Footpath { Stalled = 4 * Rules.Hz };
            bool Plan(Neighbour[] people, float pace = 1.2f) =>
                search.Plan(path, from, to, 0.10f, 0.315f, people, pace);
            Require(!Plan(queue) && path.Waiting, "a short queue sent a porter around the stream");
            Require(Plan(Array.Empty<Neighbour>()) && path.Count == 1, "the cleared crossing stayed blocked");

            // After the same delay, the way around is worth taking only at the faster pace.
            path.Stalled = 60 * Rules.Hz;
            Require(!Plan(queue, 0.85f) && path.Waiting, "the diversion ignored walking pace");
            Require(Plan(queue) && path.Count > 1, "a blocked crossing stranded a porter");
            Point here = from;
            for (int i = 0; i < path.Count; i++)
            {
                Point next = path.Points[i];
                Require(ground.Clear(here, next, 0.315f) && Neighbour.Clear(queue, here, next, 0),
                        "the longer walk crossed water or occupied space");
                here = next;
            }
            Require(here.Distance(to) <= 0.10f, "the longer walk missed its destination");
        }

        static void SweptShoulders(FieldIsland site)
        {
            var ground = new Ground(site, false);
            const float load = 0.32f;
            // Sweep parallel to a trunk and the east face of the spur
            // across several cells. Both endpoints clear the obstacle.
            // A millimetre on either side must decide the actual contact.
            void Pass(Point edge, float length, float above)
            {
                Point along = new Point(0, length);
                Point inside = edge + new Point(load - .001f, 0);
                Point outside = edge + new Point(load + .001f, 0);
                Point a = inside - along, b = inside + along;
                Require(!ground.Blocked(a, a, load) && !ground.Blocked(b, b, load) &&
                        ground.Blocked(a, b, load) && ground.Blocked(b, a, load) &&
                        !ground.Blocked(a, b, load, above) &&
                        !ground.Blocked(outside - along, outside + along, load),
                        "a bin boundary or slack changed the swept clearance");
            }
            var post = site.Trees[1];
            Pass(post.At + new Point(post.Height * .024f, 0), 5, site.Sample(post.At).Y + post.Height + 1);
            var spur = site.Walls[site.Plots.Count];
            Pass(spur.Center + new Point(spur.Half.X, 0), spur.Half.Z + 1, spur.Top + 1);
        }

        static void SampledWalks(FieldIsland site)
        {
            var ground = new Ground(site, true);
            var bridge = site.Port.Bridge;
            var apron = site.Port.Landing + new Point(Harbor.PierHalfWidth, 0);
            int clear = 0, blocked = 0, reused = 0;
            foreach (var origin in new[] { bridge.Center, apron, site.Farm.Drink })
            for (int i = -8; i <= 8; i++)
            foreach (var delta in new[] { new Point(0.5f, 0), new Point(0, 1), new Point(1.5f, 1.5f) })
            {
                Point a = origin + new Point(i * 0.5f, -0.5f), b = a + delta;
                var first = new Ground.Stance(ground, a, site.Sample(a));
                var last = new Ground.Stance(ground, b, site.Sample(b));
                int before = site.Samples;
                bool forward = ground.Clear(first, last, 0.315f);
                bool reverse = ground.Clear(last, first, 0.315f);
                int samples = site.Samples - before;
                before = site.Samples;
                Require(forward == ground.Clear(a, b, 0.315f) && reverse == ground.Clear(b, a, 0.315f),
                        "sampled route changed a directed crossing");
                reused += site.Samples - before - samples;
                if (forward) clear++; else blocked++;
            }
            Require(clear > 0 && blocked > 0 && reused > 0, "no loaded endpoint reuse");
        }

        static void RepeatBlockedWalk(FieldIsland site)
        {
            var search = new PedestrianSearch(new Ground(site, true), site);
            var path = new Footpath();
            // Only 25 cm between the shoulder centre and the wall face.
            // A wide load cannot leave, even if nobody else is present.
            Point start = new Point(73.75f, -365), goal = new Point(70, -365);
            bool Walk(Point a, Point b, float reach, float radius, Neighbour[] crowd = null) =>
                search.Plan(path, a, b, reach, radius, crowd, 1.2f);
            int before = site.Samples;
            Require(!Walk(start, goal, 0.39f, 0.315f) && site.Samples > before, "blocked initial walk");
            int after = site.Samples;
            for (int i = 1; i < 20; i++)
            {
                path.Stalled = i * 15;
                Require(!Walk(start, goal, 0.39f, 0.315f) && path.Waiting && site.Samples == after,
                        "unchanged obstruction searched again");
            }
            Require(Walk(start, goal, 0.39f, 0.20f), "narrower shoulders inherited the obstruction");
            Require(Walk(new Point(73.6f, -365), goal, 0.39f, 0.315f), "a clear start was ignored");
            after = site.Samples;
            Require(!Walk(start, goal, 0.39f, 0.315f, new[] { new Neighbour(goal, 0.22f, false) })
                    && site.Samples > after && path.Waiting, "occupied approach reused an empty street");
            var visitors = new[] { new Neighbour(goal + new Point(0, 2), 0.22f, false),
                                   new Neighbour(start + new Point(0, 2), 0.6f, false) };
            void Witness(bool reused)
            {
                int prior = site.Samples;
                Require(!Walk(start, goal, 0.39f, 0.315f, visitors) && path.Waiting &&
                        (prior == site.Samples) == reused, "a waiting crowd changed the search incorrectly");
            }
            Witness(false);
            Witness(true);
            visitors[1] = new Neighbour(start + new Point(0, 1.9f), 0.6f, false);
            Witness(false);
            visitors[1] = new Neighbour(visitors[1].At, 0.65f, false);
            Witness(false);
            Witness(true);
            visitors[1] = new Neighbour(visitors[1].At, 0.65f, true);
            Witness(false);
        }

        static void PierCrossing(FieldIsland site)
        {
            var ground = new Ground(site, true);
            var search = new PedestrianSearch(ground, site);
            Point apron = site.Port.Landing + new Point(Harbor.PierHalfWidth, 0);
            Point across = new Point(0.12f, 0);
            bool crossed = false, detoured = false, brushed = false;
            for (float d = 0.25f; d < site.Port.Harbor.PierLength; d += 0.25f)
            {
                Point edge = apron - new Point(0, d);
                Point inside = edge - across, outside = edge + across;
                if (!ground.Dry(outside, 0.315f)) continue;
                // The right hand piles are 2 cm outboard. At a glancing
                // crossing both foot positions can clear the timber while
                // the shoulder sweeps through it between the two samples.
                bool timber = false;
                for (int bay = 0; bay <= site.Port.Harbor.Bays; bay++)
                {
                    var post = QuayFitting.Station(site.Port.Harbor, 1, bay);
                    timber |= MathF.Abs(post.Z - edge.Z) < QuayFitting.PileRadius + .315f;
                }
                if (timber)
                {
                    Require(!ground.Clear(inside, outside, .315f) && !ground.Clear(outside, inside, .315f),
                            "pier pile missed between footsteps");
                    brushed |= ground.Dry(inside, .315f);
                    continue;
                }
                float drop = MathF.Abs(Harbor.Deck - site.Sample(edge).Y);
                if (drop < 0.15f)
                {
                    Require(ground.Clear(inside, outside, .315f) && ground.Clear(outside, inside, .315f),
                            "pier blocked the level bank");
                    crossed = true;
                }
                if (drop < 0.31f || drop > 0.39f) continue;
                Require(!ground.Clear(inside, outside, 0.315f) && !ground.Clear(outside, inside, 0.315f),
                        "pier step height changed with planning distance");
                float metres = search.Metres(inside, outside, 0.01f, 0.315f);
                Require(Rules.Finite(metres) && metres > inside.Distance(outside), "no walk around the pier lip");
                detoured = true;
            }
            Require(crossed && detoured && brushed, "missing level, steep or grazing pier crossing");
        }

        static void GardenRipening(FieldIsland site)
        {
            // Give the garden two kg of water and delay the next visit.
            // Ripeness changes when the sun is up, harvest needs a worker.
            const int ageOffset = 81, waterOffset = 85 + 4 * ((int)Errand.Garden * 5 + (int)Goods.Water);
            var water = new Village(site).Save();
            BinaryPrimitives.WriteInt32LittleEndian(water.AsSpan(waterOffset), 2);
            Village AtAge(byte[] snapshot, int age)
            {
                byte[] bytes = (byte[])snapshot.Clone();
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(ageOffset), age);
                SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).CopyTo(bytes, bytes.Length - 32);
                return Village.Restore(site, bytes);
            }
            int Age(Village v) => BinaryPrimitives.ReadInt32LittleEndian(v.Save().AsSpan(ageOffset));
            var crew = Array.Empty<Sailor>();
            var ripe = AtAge(water, 6017);
            Require(Age(ripe) == 6017 && ripe.Inventory(Errand.Garden, Goods.Water) == 2, "garden age and water");
            for (int t = 0; t < 46; t++) LifeTick(site, ripe, crew);
            ripe = Reload(site, ripe);
            Require(Age(ripe) == 6063 && ripe.GardenHarvests == 0, "ripe garden changed before the visit");
            var late = AtAge(water, ushort.MaxValue - 1);
            LifeTick(site, late, crew);
            LifeTick(site, late, crew);
            Require(Age(Reload(site, late)) == ushort.MaxValue, "garden age overflow");
            Reject(() => AtAge(water, ushort.MaxValue + 1), "unbounded garden age");

            var before = Reload(site, ripe);
            while (ripe.GardenHarvests == 0 && ripe.Tick < 180 * Rules.Hz)
                LifeTick(site, ripe, crew);
            Require(ripe.GardenHarvests == 1 && Age(ripe) == 0, "delayed harvest did not reset ripening");
            while (before.Tick + 1 < ripe.Tick) LifeTick(site, before, crew);
            var ready = AtAge(before.Save(), 190 * Rules.Hz - 1);
            var green = AtAge(before.Save(), 190 * Rules.Hz - 2);
            LifeTick(site, ready, crew);
            LifeTick(site, green, crew);
            Require(ready.GardenHarvests == 1 && green.GardenHarvests == 0 &&
                    ready.Inventory(Errand.Garden, Goods.Water) + 2 == green.Inventory(Errand.Garden, Goods.Water),
                    "garden maturity threshold or harvest cost");
            Console.WriteLine($"Garden grew from 6017 to 6063 ticks, harvested on visit {ripe.Tick}, capped at {Age(late)}.");
        }

        static void GardenBank(JsonElement fixture, FieldIsland flat)
        {
            // On seed 3 a laden worker arrived within 82 cm horizontally
            // but stood 81 cm below the garden. Raise just the last metre
            // of a real delivery, preserving the walk and basket so far.
            var crew = Array.Empty<Sailor>();
            var ordinary = new Village(flat);
            int id = -1;
            while (id < 0 && ordinary.Clock < Rules.Dusk)
            {
                LifeTick(flat, ordinary, crew);
                foreach (var r in ordinary.Residents)
                    if (r.Errand == Errand.Garden && r.Load == Goods.Water &&
                        r.Position.Distance(r.Destination) is > 1.5f and < 2) { id = r.Id; break; }
            }
            Require(id >= 0, "missing garden water carrier");
            var first = ordinary.Residents[id];
            Point garden = first.Destination;
            var bank = new FieldIsland(fixture, terrace: garden);
            var raised = Village.Restore(bank, ordinary.Save());
            var ground = new Ground(bank, true);
            float height = ground.Height(garden);
            Require(flat.Sample(first.Position).Equals(bank.Sample(first.Position)) &&
                    first.LoadKg == raised.Residents[id].LoadKg && height > flat.Sample(garden).Y + 1,
                    "garden grade changed the approach or load");
            Village replay = null;
            int easy = 0, steep = 0;
            float edge = 0, stop = 0;
            for (int n = 1; n < 20 * Rules.Hz && steep == 0; n++)
            {
                LifeTick(flat, ordinary, crew);
                LifeTick(bank, raised, crew);
                if (replay != null)
                {
                    LifeTick(bank, replay, crew);
                    SameLifeEvents(raised, replay);
                }
                var r = raised.Residents[id];
                if (easy == 0 && ordinary.Residents[id].Deliveries > first.Deliveries) easy = n;
                if (r.Deliveries > first.Deliveries)
                {
                    Require(MathF.Abs(height - r.Y) < 0.80f && r.LoadKg == 0, "remote garden delivery");
                    steep = n;
                    stop = r.Position.Distance(garden);
                }
                else if (r.Position.Distance(garden) <= 0.82f && height - r.Y >= 0.80f && replay == null)
                {
                    edge = r.Position.Distance(garden);
                    Require(r.LoadKg == first.LoadKg && r.Job != Job.Tend, "water left the basket below the garden");
                    replay = Reload(bank, raised);
                }
            }
            Require(replay != null && easy > 0 && steep > easy && stop < edge &&
                    ordinary.WheelPhase == raised.WheelPhase && replay.Save().AsSpan().SequenceEqual(raised.Save()),
                    $"garden delivery failed on the bank, carrier {id}, flat +{easy}, bank +{steep}, edge {edge:F3}");
            Console.WriteLine($"Garden carrier {id} closed from {edge:F3}m to {stop:F3}m, " +
                              $"{first.LoadKg}kg delivered +{easy}/+{steep} ticks with replay");
        }

        static void LifeCauses(JsonElement fixture, FieldIsland site, byte[] fork)
        {
            OccupiedRetreat(site);
            ShallowDeparture(fixture);
            PierCrossing(site);
            CrossingQueue(site);
            PassingPlace(fixture);
            ClosedCourt(fixture);
            RoadAcrossStream(fixture);
            DoorStandoff(fixture);
            RepeatBlockedWalk(site);
            SweptShoulders(site);
            SampledWalks(site);
            GardenRipening(site);
            GardenBank(fixture, site);
            var wet = new Village(site);
            var still = new Village(new FieldIsland(fixture, flow: 0));
            var drySite = new FieldIsland(fixture, rain: site.Climate.RainMm / 2);
            var dry = new Village(drySite);
            var fishing = new Village(new FieldIsland(fixture, firstTrade: Trade.Fish));
            Require(fishing.Residents[0].Occupation == Trade.Fish && wet.Residents[0].Occupation == Trade.Garden &&
                    fishing.Inventory(Errand.Market, Goods.Fish) == wet.Inventory(Errand.Market, Goods.Fish) + 1 &&
                    fishing.Inventory(Errand.Garden, Goods.Grain) + 1 == wet.Inventory(Errand.Garden, Goods.Grain),
                    "a new trade must change opening stores");
            for (int i = 0; i < wet.Residents.Length; i++)
                Require(fishing.Residents[i].Identity.Equals(wet.Residents[i].Identity) &&
                        fishing.Residents[i].CapacityKg == wet.Residents[i].CapacityKg, "appearance coupled to trade");
            Require(drySite.Farm.Equals(site.Farm) && drySite.Port.Equals(site.Port) &&
                    drySite.Sample(site.Farm.Crop).Equals(site.Sample(site.Farm.Crop)), "changed a second cause");
            var crew = Array.Empty<Sailor>();
            float maxRain = 0, maxDamp = 0;
            for (int i = 0; i < 260 * Rules.Hz; i++)
            {
                LifeTick(site, wet, crew);
                LifeTick(drySite, dry, crew);
                if (i < 6 * Rules.Hz) LifeTick(site, still, crew);
                if (i == 6 * Rules.Hz - 1)
                    Require(wet.GroundKg > 0 && still.GroundKg == 0 && still.WheelRadiansPerSecond == 0 &&
                            still.Inventory(Errand.Mill, Goods.Grain) == wet.Inventory(Errand.Mill, Goods.Grain) + wet.GroundKg &&
                            still.Residents[0].Position.Equals(wet.Residents[0].Position), "stopped race changed unrelated work");
                maxRain = MathF.Max(maxRain, wet.Weather.Rain - dry.Weather.Rain);
                maxDamp = MathF.Max(maxDamp, wet.Residents[wet.Farmer].Wetness - dry.Residents[dry.Farmer].Wetness);
                Require(wet.Weather.WindVelocity.Equals(dry.Weather.WindVelocity) &&
                        wet.Weather.HeatC == dry.Weather.HeatC, "rainfall changed the independent wind stream");
            }
            Console.WriteLine($"half monthly rain, max rain change {maxRain:F3}, boot wetness change {maxDamp:F3}, " +
                              $"grain {wet.ReapedKg}/{dry.ReapedKg} kg");
            Require(maxRain > 0 && maxDamp > 0 && wet.ReapedKg > dry.ReapedKg && dry.Harvests == 1,
                    "rain, grip and crop chain");
            Reject(() => Village.Restore(drySite, fork), "changed survey under same seed");
            Reject(() => Village.Restore(new FieldIsland(fixture, seed: 8), fork), "different island");
            Reject(() => Village.Restore(site, fork.AsSpan(0, fork.Length - 1).ToArray()), "truncated life");
            Reject(() => Village.Restore(site, new byte[Rules.SaveLimit + 1]), "overlarge life");
            byte[] damaged = (byte[])fork.Clone();
            damaged[damaged.Length / 2] ^= 1;
            Reject(() => Village.Restore(site, damaged), "damaged life");
            byte[] wrong = (byte[])fork.Clone();
            wrong[4]++; // Unrecognised section revision, including a valid checksum.
            using var sha = SHA256.Create();
            sha.ComputeHash(wrong, 0, wrong.Length - 32).CopyTo(wrong, wrong.Length - 32);
            Reject(() => Village.Restore(site, wrong), "unknown life version");
            var resumed = Village.Restore(site, fork);
            Reject(() => resumed.Step(resumed.Tick, resumed.Clock, crew), "duplicate tick");
            Reject(() => resumed.Step(resumed.Tick + 1, Rules.Day, crew), "invalid clock");
            Require(resumed.Save().AsSpan().SequenceEqual(fork), "rejected input changed the save");
        }

        static void FlockCause(JsonElement fixture)
        {
            var site = new FieldIsland(fixture, Supplier.TradingBoat, true);
            var empty = new Village(site);
            var fed = Reload(site, empty);
            Point at = fed.Birds[0].Position;
            Require(!fed.Spill(site.Farm.Water, 1) && !fed.Spill(site.Plots[0].Walls.Center, 1) &&
                    fed.Spill(at, 1) && fed.LooseKernels == 25, "spill support or kernel conversion");
            var crew = Array.Empty<Sailor>();
            int first = 0, escaped = 0;
            for (int i = 1; i <= 180 * Rules.Hz; i++)
            {
                LifeTick(site, empty, crew);
                LifeTick(site, fed, crew);
                int count = 0;
                foreach (var b in fed.Birds)
                {
                    count += b.KernelsEaten;
                    Require(empty.Birds[b.Id].KernelsEaten == 0, "empty site fed a bird");
                    if (!b.Feeding || first != 0) continue;
                    first = i;
                    Require(!b.Airborne && b.Position.Distance(at) <= 0.42f, "peck out of reach");
                    var alarm = Reload(site, fed);
                    var calm = Reload(site, fed);
                    var witness = new[] { LifeWitness(site, b.Position + new Point(0, 1.9f)) };
                    var call = new[] { new Command(1, default, 0, action: Verb.Call) };
                    LifeTick(site, alarm, witness, call);
                    LifeTick(site, calm, witness);
                    foreach (var bird in alarm.Birds)
                        if (bird.Airborne && !calm.Birds[bird.Id].Airborne) escaped++;
                    Require(alarm.Birds[b.Id].Airborne && !calm.Birds[b.Id].Airborne &&
                            alarm.Birds[b.Id].Climb > 0 && alarm.LooseKernels == calm.LooseKernels,
                            "a startled bird must launch from the actual feeding site");
                    var saved = Reload(site, alarm);
                    for (int j = 0; j < 5 * Rules.Hz; j++)
                    {
                        LifeTick(site, saved, witness);
                        LifeTick(site, alarm, witness);
                        SameLifeEvents(saved, alarm);
                    }
                    Require(saved.Save().AsSpan().SequenceEqual(alarm.Save()), "flight recovery");
                }
                Require(fed.LooseKernels + count == 25, "grain duplicated or disappeared");
                if (fed.LooseKernels == 0) break;
            }
            Require(first > 0 && escaped > 0 && fed.LooseKernels == 0, "unconsumed visible spill");
            Console.WriteLine($"market birds first peck {first}, 25 kernels exhausted {fed.Tick}, extra launches {escaped}");
        }

        static void OccupiedRack(FieldIsland site, byte[] fork)
        {
            var held = Village.Restore(site, fork);
            var crew = new[] { LifeWitness(site, site.Farm.Shelter) };
            int blocked = 0;
            while (held.Tick < 170 * Rules.Hz)
            {
                LifeTick(site, held, crew);
                foreach (var e in held.Events)
                    if (e.Source == Source.Resident && e.Id == held.Farmer && e.Cue == LifeCue.Blocked) blocked++;
            }
            var r = held.Residents[held.Farmer];
            Require(blocked > 0 && held.FodderGrams == 0 && r.Load == Goods.Hay && r.LoadKg == 1 &&
                    r.Position.Distance(crew[0].Position) >= 0.70f, "delivered through occupied rack");
            var release = Reload(site, held);
            var replay = Reload(site, held);
            var clear = Array.Empty<Sailor>();
            ulong arrival = 0;
            for (int i = 0; i < 15 * Rules.Hz; i++)
            {
                LifeTick(site, held, crew);
                LifeTick(site, release, clear);
                LifeTick(site, replay, clear);
                SameLifeEvents(release, replay);
                if (release.FodderGrams > 0 && arrival == 0) arrival = release.Tick;
            }
            Require(held.FodderGrams == 0 && held.Residents[held.Farmer].Load == Goods.Hay &&
                    arrival > 0 && release.Save().AsSpan().SequenceEqual(replay.Save()), "occupied rack release");
            Console.WriteLine($"occupied rack, {r.DelayedTicks} ticks waiting with hay, fed {arrival} after clearing");
        }
    }
}
