using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Rendering;
using System.Numerics;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckHutWalk(IIsland island, RunPlan plan)
        {
            var walks = plan.Walks;
            Require(walks.Count == plan.Trails.Count, "a new approach changed the number of trails");
            static int Follow(RunPlan prepared, int ways)
            {
                int count = 0;
                for (int i = 0; i < 4096; i++)
                    count += prepared.Walks[0].Length + prepared.Walks[i % ways].Length;
                return count;
            }
            // Warm the concrete list indexers before measuring repeated
            // reads. Check identity independently of the allocation budget.
            int expected = Follow(plan, walks.Count);
            long before = GC.GetAllocatedBytesForCurrentThread();
            int count = Follow(plan, walks.Count);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(expected > 0 && count == expected && walks == plan.Walks, "following a path remounted the survey");
            Require(used == 0, $"Following the hut path on {island.Seed} allocated {used} bytes");
            for (int i = 0; i < walks.Count; i++)
            {
                var old = plan.Trails[i];
                var way = walks[i];
                if (old == way) continue;
                Require(plan.Edition >= 3 && way[^1].Equals(plan.Hut.Foot) && way.Where(old.Contains).SequenceEqual(old) &&
                        way[0].Equals(old[0]) && way.Length > old.Length,
                        "a detour moved the road, an old turn or the hut steps");
                var woods = plan.Woods;
                var stones = Stones.For(island, plan);
                var land = new Pitches(island);
                var ranges = WildlifeRoutes.For(island).Ranges;
                // Remove only the demand for sleeping room. The road,
                // grades, fitted stands and stone bodies stay installed.
                var empty = HutApproach.Fit(island, plan, ranges.Where(g => g.BedCount == 0).ToArray());
                Require(empty == plan.Trails && woods == plan.Woods && stones == Stones.For(island, plan),
                        "a hut path bent without a resting place or shifted the woodland");
                for (int j = 1; j < way.Length; j++)
                {
                    Point a = way[j-1], b = way[j];
                    if (old.Contains(a) && old.Contains(b)) continue;
                    Require(land.Walk(a,b) && !woods.Meets(a,b,.5f,out _), "new hut walk met a tree or a bank");
                    float y = island.Sample(a).Y;
                    int steps = (int)MathF.Ceiling(a.Distance(b) / .25f);
                    for (int k = 1; k <= steps; k++)
                    {
                        var p = a + (b-a) * (k/(float)steps);
                        var s = island.Sample(p);
                        Require(s.Depth <= .02f && MathF.Abs(s.Y-y) <= .42f * a.Distance(b) / steps + .02f &&
                                !stones.Blocked(p,s.Y,.5f), "new hut walk faced a wet or blocked step");
                        y = s.Y;
                    }
                    foreach (var range in ranges)
                    for (int m = 0; m < range.BedCount; m++)
                    {
                        var bed = range.Bed(m);
                        Point p = bed[bed.Count-1].At, d = (b-a).Unit;
                        Point close = a + d * Rules.Clamp(d.Dot(p-a), 0, a.Distance(b));
                        Require(p.Distance(close) >= .5f + .5f * range.Species.Length,
                                "a sleeping animal was left in the middle of a new tread");
                    }
                }
                Console.WriteLine($"seed {island.Seed} skirted occupied beds, added turns {way.Length - old.Length}");
            }
        }

        static void CheckHut(IIsland island, RunPlan plan)
        {
            string name = $"seed {island.Seed} woodland hut";
            var hut = plan.Hut;
            Require(hut != null, name + " has no clearing");
            var host = plan.Spots.Single(s => s.Kind == SpotKind.Person && s.Arg == (byte)Person.Sedge);
            var door = plan.Spots[host.Link];
            Require(host.AtCounter && door.Kind == SpotKind.Hut && door.Solid == 0 &&
                    host.Y == hut.Deck && host.At.Equals(hut.Host) && door.Y == host.Y, name + " lost its counter");
            Require(plan.Trails.Any(t => t[^1].Distance(hut.Foot) < .01f), name + " lost its approach");
            CheckPitchSurvey(island, plan);
            CheckHutWalk(island, plan);
            var run = new RunState(plan);
            var built = plan.Built;
            float eye = hut.Deck + 1.56f;
            bool Blocked(Point a, Point b, float pad = 0) => built.Crosses(a, eye, b, eye, run, 0, pad);
            Require(!Blocked(hut.Foot, hut.At(0, .79f), Mechanics.SailorRadius) &&
                    !Blocked(hut.Caller, hut.Host) && Blocked(hut.At(WoodlandHut.Trade, -3), hut.Host) &&
                    !Blocked(hut.At(3.8f, 0), hut.At(2, 0)), name + " door, shutter or rear wall is wrong");
            Require(built.Inside(hut.At(WoodlandHut.Trade, WoodlandHut.Counter), hut.Deck, eye, .3f, run, 0) &&
                    !built.Inside(hut.Caller, hut.Deck, eye, Mechanics.SailorRadius, run, 0), name + " bad reach");
            CheckHutAisle(island, plan);
            var mesh = Fittings.Prop(SpotKind.Hut, 0, plan);
            var lamp = mesh.WorkLight();
            Require(lamp.Lit && lamp.Radius > .04f && lamp.Radius < .18f &&
                    MathF.Abs(lamp.Center.X - WoodlandHut.Trade) < WoodlandHut.Board &&
                    MathF.Abs(lamp.Center.Z - WoodlandHut.Counter) < WoodlandHut.Lip &&
                    lamp.Center.Y > 1.5f && lamp.Center.Y < WoodlandHut.Lintel, name + " missing work light above the counter");
            // Check the one real flame against both duties. The whole
            // bolster should be within its falloff with a clear path to it.
            Point light = hut.At(lamp.Center.X, lamp.Center.Z);
            float lightY = hut.Deck + lamp.Center.Y;
            foreach (float edge in new[] { -.41f, .41f })
            {
                Point end = hut.Roll + hut.Front.Right * edge;
                float rise = lightY - (hut.Deck + WoodlandHut.HeadY);
                Require(lamp.Center.Y - lamp.Radius > 2 && (light - end).Squared + rise * rise < lamp.Range * lamp.Range &&
                        !built.Crosses(light, lightY, end, hut.Deck + WoodlandHut.HeadY + .08f, run, 0),
                        name + " the bed is out of the lantern's reach or the aisle lacks headroom");
            }
            Require(mesh.Vertices.Count < 65536, name + " exceeds a single 16-bit mesh");
            // Test the actual opening independently of the contact solver.
            // The projected triangle must contain (x,y), and its intersection
            // with the ray must lie in the front half of the room.
            bool Through(float x, float y)
            {
                for (int n = 0; n < mesh.Indices.Count; n += 3)
                {
                    var a = mesh.Vertices[mesh.Indices[n]].Position;
                    var b = mesh.Vertices[mesh.Indices[n + 1]].Position - a;
                    var c = mesh.Vertices[mesh.Indices[n + 2]].Position - a;
                    float k = Vector3.Cross(b, c).Z;
                    if (MathF.Abs(k) < 1e-8f) continue;
                    float u = ((x - a.X) * c.Y - (y - a.Y) * c.X) / k;
                    float v = (b.X * (y - a.Y) - b.Y * (x - a.X)) / k;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    if (a.Z + u * b.Z + v * c.Z > .6f) return false;
                }
                return true;
            }
            foreach (float height in new[] { .12f, 1.52f, WoodlandHut.Lintel - .06f })
                Require(Through(0, height) && Through(-.74f, height) && Through(.74f, height) &&
                        !Through(1.19f, height), name + " has a false opening or blocked door");
            for (int i = -14; i <= 14; i++)
            for (int j = -12; j <= 12; j++)
            {
                var sample = island.Sample(hut.At(i * .2f, j * .2f));
                Require(sample.Y < hut.Deck && sample.Depth == 0, name + " has a buried or flooded board");
            }
            // Check the outside of the physical stone sill, including
            // the parts hidden by the wall. Keep these probes independent
            // of the orientation of the natural survey.
            const float x = WoodlandHut.Half + WoodlandHut.Skin / 2;
            const float z = WoodlandHut.Depth + WoodlandHut.Skin / 2;
            for (int side = -1; side <= 1; side += 2)
            for (int i = -60; i <= 60; i++)
            {
                var a = island.Sample(hut.At(x * side, z * i / 60));
                var b = island.Sample(hut.At(x * i / 60, z * side));
                Require(a.Y < hut.Deck && b.Y < hut.Deck && a.Depth == 0 && b.Depth == 0,
                        name + " has a flooded sill or a ridge through the floor");
            }

            // An isolated wet vertex between timber samples is sufficient.
            // Move just the water surface. Leave the deck and bank in place.
            var frame = island.Frame;
            int cell = SurveyGrid.Index(frame.ToGeographic(hut.Center));
            Point basin = frame.ToWorld(SurveyGrid.At(cell));
            if (!hut.Inside(basin)) basin = hut.At(x, z);
            Surface Soak(Point p)
            {
                var s = island.Sample(p);
                return !p.Equals(basin) ? s : new Surface(s.Y, s.Y + .01f, s.Moisture, s.Fertility,
                                                         s.Flood, s.Cover, s.Wear, s.Flow);
            }
            Require(hut.DryPlate(frame, island.Sample) && !hut.DryPlate(frame, Soak) &&
                    hut.DryPlate(frame, island.Sample), name + " did not respond to a wet bank");

            for (int i = 0; i <= hut.Steps; i++)
            {
                Point at = i > 0 ? hut.At(0, hut.Along(i)) : hut.Caller;
                float y = hut.Level(i);
                Require(built.Footing(at, y, run, 0, out _) == y &&
                        Expedition.GearSupport(island, plan, 0, at, y, out _) == y, name + " lost a tread or a bundle");
            }
        }
    }
}
