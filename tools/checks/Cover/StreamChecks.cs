using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;
using V4 = System.Numerics.Vector4;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Move less than the map span, turn back before all the new rows
        // arrive, then cross the wrap. No blade should depend on which
        // camera asked for the previous half-metre of land.
        static void CheckCoverWindow(IIsland island, RunPlan plan, Point landing, Point road)
        {
            var survey = new CoverSurvey(island, plan);
            var streamed = new CoverMap(survey);
            // A fresh map and the moving map share the same reader. Also
            // check the wrapped corners and centre against uncached heights.
            void CheckHeights(Point eye)
            {
                const int side = CoverMap.Side;
                const float step = CoverMap.Texel;
                int Wrap(int i) => (i % side + side) % side;
                float Height(int i, int j) => island.Sample(new Point((i+.5f)*step,(j+.5f)*step)).Y;
                int x = (int)MathF.Floor(eye.X / step), z = (int)MathF.Floor(eye.Z / step);
                int[] offsets = { -side/2, 0, side/2-1 };
                foreach (int dx in offsets)
                foreach (int dz in offsets)
                {
                    int i = x + dx, j = z + dz, k = 4 * (Wrap(j) * side + Wrap(i));
                    float y = Height(i,j), whole = MathF.Round(y * 4) * .25f;
                    float east = (Height(i+1,j) - Height(i-1,j)) / (2 * step);
                    float north = (Height(i,j+1) - Height(i,j-1)) / (2 * step);
                    Require(streamed.Lay[k] == CoverMap.Half(whole) && streamed.Lay[k+1] == CoverMap.Half(y-whole) &&
                            streamed.Lay[k+2] == CoverMap.Half(east) && streamed.Lay[k+3] == CoverMap.Half(north),
                            "Grass inherited a height or slope from another survey position");
                }
            }
            void CheckTiles(Point eye)
            {
                const float tile = CoverBlades.Tile;
                int radius = (int)Math.Ceiling(CoverBlades.Reach[^1] / tile);
                int x = (int)Math.Floor(eye.X / tile), z = (int)Math.Floor(eye.Z / tile);
                for (int j = z - radius; j <= z + radius; ++j)
                for (int i = x - radius; i <= x + radius; ++i)
                {
                    var low = new Point(i * tile, j * tile);
                    bool grows = streamed.Grass(i, j, out float least, out float most);
                    Require(grows == streamed.Grows(low, tile), "Grass coverage did not follow the map");
                    if (!grows) continue;
                    float a = streamed.HeightAt(low), b = streamed.HeightAt(low + new Point(tile, 0));
                    float c = streamed.HeightAt(low + new Point(0, tile)), d = streamed.HeightAt(low + new Point(tile, tile));
                    Require(least == Math.Min(Math.Min(a, b), Math.Min(c, d)) &&
                        most == Math.Max(Math.Max(a, b), Math.Max(c, d)), "Grass bounds retained an old slope");
                }
            }
            // Put one unmistakable old height at the wrap in both axes.
            // All four adjoining tiles must lose it on the very first
            // sample, even before the next row or column is complete.
            var corner = new Point(CoverMap.Metres / 2, CoverMap.Metres / 2);
            streamed.Sward[0] = 255;
            streamed.Lay[0] = CoverMap.Half(4096);
            CheckTiles(corner);
            Require(!streamed.Follow(corner, 1, out bool changed) && changed,
                "Expected one fresh sample at the wrapped corner");
            CheckTiles(corner);
            streamed.Fill(landing);
            CheckTiles(landing);
            var moved = landing + new Point(3, -3);
            Require(!streamed.Follow(moved, 1500, out changed) && changed,
                "Expected an incomplete row of the moving grass map");
            CheckTiles(moved);
            Require(streamed.Follow(landing, 1500, out changed) && changed,
                "A turn back accepted an incomplete grass map");
            Require(streamed.Restored == 1500, "Turning back surveyed the same ground again");
            // Straddle both even and odd texels, reversing before the
            // second spot arrives. The restored sample has the same users.
            for (int i = 0; i < 2; ++i)
            {
                var across = landing + new Point(i * CoverMap.Texel, 0);
                streamed.Fill(across);
                CheckTiles(across);
                var step = across + new Point(CoverMap.Texel, 0);
                Require(!streamed.Follow(step, 1, out changed) && changed,
                    "Expected an interrupted step across the grass");
                CheckTiles(step);
                Require(streamed.Follow(across, 1, out changed) && changed && streamed.Restored == 1,
                    "The grass did not restore the displaced sample");
                CheckTiles(across);
            }
            // Visit different sites with the very same wrapping texture
            // addresses. Only the last displaced strip still belongs here.
            Point east = new Point(CoverMap.Metres, 0);
            foreach (Point at in new[] { landing, moved, road, road + new Point(-.5f, 0),
                                        landing, landing + east, landing + east * 2, landing })
            {
                var fresh = new CoverMap(survey);
                fresh.Fill(at);
                int passes = 0;
                while (!streamed.Follow(at, 1500, out changed))
                {
                    Require(changed && ++passes < 25, "The grass map stopped making progress");
                    CheckTiles(at);
                }
                CheckTiles(at);
                CheckHeights(at);
                Require(streamed.Lay.SequenceEqual(fresh.Lay) && streamed.Facts.SequenceEqual(fresh.Facts) &&
                    streamed.Sward.SequenceEqual(fresh.Sward), "A previous view left stale heights, soil or grass");
                Require(streamed.Follow(at, 1500, out changed) && !changed && streamed.Restored == 0,
                    "Resting rewrote the grass map");
            }
        }

        // Compare every instance, its part and the level chosen from the
        // same eye. Tile insertion order can change after a return trip.
        static void CheckCoverStream(IIsland island, RunPlan plan, Stones stones)
        {
            static List<Strewn>[] Bins() =>
                Enumerable.Range(0, 3 * Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            CoverScatter New() => new CoverScatter(island, new CoverSurvey(island,plan),stones);
            V Eye(Point p) => new V(p.X,island.Sample(p).Y + 1.6f,p.Z);
            Func<V,float,bool> around = (_,_) => true;
            static (int Bin, Strewn Item)[] Snapshot(List<Strewn>[] bins) =>
                bins.SelectMany((b,k) => b.Select(t => (Bin:k, Item:t))).OrderBy(p => p.Bin)
                    .ThenBy(p => p.Item.At.X).ThenBy(p => p.Item.At.Z).ThenBy(p => p.Item.At.Y)
                    .ThenBy(p => p.Item.Size).ThenBy(p => p.Item.Yaw).ToArray();

            Point landing = island.Port.Landing, road = island.Road[island.Road.Count / 2];
            CheckCoverWindow(island, plan, landing, road);
            var full = New();
            var sorted = Bins();
            Require(full.Follow(landing,int.MaxValue),"The landing did not settle in one unlimited pass");
            var laid = full.All.ToArray();
            full.Choose(Eye(landing),around,sorted);
            var home = Snapshot(sorted);

            void CheckView(V eye)
            {
                var reference = Bins();
                foreach (int count in new[] { 4, 6 })
                {
                    var planes = new V4[count];
                    bool Seen(V p, float r) => ForestPicker.Meets(planes, p - new V(r), p + new V(r));
                    for (int i = 0; i < 12; ++i)
                    {
                        float angle = 2.7f * i;
                        V ahead = V.Normalize(new V(MathF.Cos(angle), .65f * MathF.Sin(2*angle), MathF.Sin(angle)));
                        var view = M.CreateLookAt(eye, eye + ahead, V.UnitY);
                        var lens = M.CreatePerspectiveFieldOfView(1.14f, 1.54f, .1f, 2400);
                        ForestPicker.Planes(view * lens, planes.AsSpan(0,4));
                        if (count == 6)
                        {
                            planes[4] = new V4(ahead, -V.Dot(eye,ahead) - .1f);
                            planes[5] = new V4(-ahead, V.Dot(eye,ahead) + (i % 3 == 0 ? 23 : 2400));
                        }
                        full.Choose(eye, Seen, reference);
                        full.Choose(eye, planes, sorted);
                        for (int part = 0; part < reference.Length; part++)
                            Require(reference[part].SequenceEqual(sorted[part]), "A bed hid or reordered visible plants");
                    }
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 16; i++) full.Choose(eye, planes, sorted);
                    Require(start == GC.GetAllocatedBytesForCurrentThread(), "The resting camera allocated plant lists");
                }
            }
            CheckView(Eye(landing));
            // Older charts do not carry a plant atlas. The grass window
            // and the blank scatter must still stream correctly there.
            if (full.Retained != 0)
            {
                // Stop midway through a real survey, before the loose material
                // of that bed. No partly planted patch should show through.
                var interrupted = New();
                int steps = 0;
                while (interrupted.Pending <= 2)
                    Require(++steps < 800 && !interrupted.Follow(landing,48),
                        "No survey work was spread over frames around the landing");
                int pending = interrupted.Pending;
                interrupted.Choose(Eye(landing),around,sorted);
                var prior = Snapshot(sorted);
                Require(!interrupted.Follow(landing,1) && interrupted.Pending == pending - 2,
                    "A one-cell planting slice did not set just two survey entries");
                interrupted.Choose(Eye(landing),around,sorted);
                Require(prior.SequenceEqual(Snapshot(sorted)), "Part of an unfinished patch was visible");
                Require(interrupted.Follow(landing,int.MaxValue) && interrupted.Pending == 0 &&
                        laid.SequenceEqual(interrupted.All), "Resuming changed the order or number of plants");
            }
            else Require(laid.Length == 0 && home.Length == 0, "The empty scatter produced a plant");
            full = New();
            Require(full.Follow(road,int.MaxValue),"The road did not settle in one unlimited pass");
            full.Choose(Eye(road),around,sorted);
            var away = Snapshot(sorted);
            CheckView(Eye(road));

            int peak = 0;
            foreach (int budget in new[] { 95, 96, 97, 192, 1024, 4096 })
            {
                var scatter = New();
                bool Step(Point p)
                {
                    bool done = scatter.Follow(p,budget);
                    peak = Math.Max(peak,scatter.Retained);
                    Require(peak <= 49,"A moving eye left unfinished ground cover behind");
                    return done;
                }
                void Settle(Point p, (int Bin, Strewn Item)[] expected)
                {
                    int n = 0;
                    while (!Step(p)) Require(++n < 350,$"Cover stalled on {island.Seed} at {p} with {budget} cells");
                    V eye = Eye(p);
                    scatter.Choose(eye,around,sorted);
                    Require(expected.SequenceEqual(Snapshot(sorted)),
                            $"The stream changed visible ground cover on {island.Seed} at {p} with {budget} cells");
                    int capacity = sorted.Sum(list => list.Capacity);
                    void Rest()
                    {
                        for (int frame = 0; frame < 32; frame++)
                        {
                            Require(scatter.Follow(p,budget),"Resting disturbed a settled bed");
                            scatter.Choose(eye,around,sorted);
                        }
                    }
                    Rest();
                    long bytes = MeasuredBytes(Rest);
                    Require(bytes == 0 && sorted.Sum(list => list.Capacity) == capacity &&
                            expected.SequenceEqual(Snapshot(sorted)),
                            $"Resting changed the cover or allocated {bytes} bytes on {island.Seed} with {budget} cells");
                }

                Settle(landing,home);
                Require(laid.SequenceEqual(scatter.All),
                        $"Some growth repeated underfoot on {island.Seed} with {budget} cells");
                for (int i = 1; i < 150; i++) Step(landing + (road - landing) * (i / 150f));
                Settle(road,away);
                // Repeated interruptions with no chance to finish a ring.
                // Cross enough distinct tiles to exceed the cache budget.
                for (int i = 0; i < 55; i++)
                {
                    int x = (13 * i) % SurveyGrid.Chunks, z = (7 * i + i / SurveyGrid.Chunks) % SurveyGrid.Chunks;
                    Step(island.Frame.ToWorld(SurveyGrid.Corner(x + z * SurveyGrid.Chunks)));
                }
                Settle(landing,home);
            }
            Console.WriteLine($"island {island.Seed}: 95/96/97/192/1024/4096 cells matched unlimited planting " +
                              $"at landing ({home.Length}), road ({away.Length}) and return, peak {peak} tiles, no idle allocations");
        }
    }
}
