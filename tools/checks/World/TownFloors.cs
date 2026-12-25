using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Geometry;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Use the installed heights, including vacant addresses which
        // keep their footings but no longer have an entry in Homes.
        static void CheckFoundations(SurveyedIsland island)
        {
            CheckFloorCrease(island);
            var town = (ISettlement)island;
            for (int i = 0; i < island.Plots.Count; i++)
            {
                Plot lot = island.Plots[i];
                Block b = lot.Walls;
                Point axis = Cardinal(lot.Door - b.Center);
                Point door = lot.Door - axis, jamb = axis.Right * .5f;
                float sill = i < town.Homes.Count ? town.Homes[i].Sill : .065f + MathF.Max(
                    island.Sample(door).Y, MathF.Max(island.Sample(door - jamb).Y, island.Sample(door + jamb).Y));
                // A second grid at 6 cm spacing runs to the edges of
                // the stone slab and the floorboards immediately above it.
                Point half = b.Half - new Point(.062f, .062f);
                int nx = (int)MathF.Ceiling(half.X * 17), nz = (int)MathF.Ceiling(half.Z * 17);
                float ceiling = float.MinValue, depth = 0, bearing = float.MaxValue;
                for (int x = -nx; x <= nx; x++)
                for (int z = -nz; z <= nz; z++)
                {
                    Point at = b.Center + new Point(x * half.X / nx, z * half.Z / nz);
                    var bed = island.Sample(at);
                    ceiling = MathF.Max(ceiling, bed.Y);
                    depth = MathF.Max(depth, bed.Depth);
                    if (Math.Abs(x) == nx || Math.Abs(z) == nz) bearing = MathF.Min(bearing, bed.Y);
                }
                Require(depth == 0 && ceiling < sill + .024f && bearing >= sill - .188f,
                        $"Unsupported or flooded floor {island.Seed}/{i} at {b.Center}, " +
                        $"clearance {sill + .028f - ceiling:F3}, embedment {bearing - sill + .188f:F3}, water {depth:F3}");
            }
            CheckBearing(island, town);
        }

        // Hold the graded footprint fixed and turn a narrow bank under it.
        // The maximum is where a diagonal of the metre grid crosses a
        // break in the north-up survey. These need not be sample points.
        static void CheckFloorCrease(SurveyedIsland island)
        {
            var center = island.Plots[0].Walls.Center;
            Point half = new Point(2.95f, 3.1f), knot = center + new Point(.317f, .317f);
            foreach (var north in new[] { new Point(0, 1), new Point(.8f, .6f) })
            {
                var frame = new Geography(-new Point(knot.Dot(north.Right), knot.Dot(north)) + new Point(1, 0), north);
                float best = float.NegativeInfinity;
                Settlement.Footprint(frame, center, half, p =>
                {
                    float ridge = -MathF.Abs(frame.ToGeographic(p).Z);
                    float edge = -MathF.Abs((p.X - center.X) - (p.Z - center.Z));
                    best = MathF.Max(best, ridge + edge);
                    return true;
                });
                Require(best > -.0005f, $"Missed footing crease for north {north} on {island.Seed}");
            }
        }

        static void CheckBearing(SurveyedIsland island, ISettlement town)
        {
            var wheel = town.Drive;
            var power = island.Atlas.Town.Sites.Single(s => s.Kind == Feature.Mill);
            Require(MathF.Abs(power.Y - wheel.Axle) < .001f && power.Radius == wheel.Radius,
                    "Later grading changed the mill drive");
            Block b = island.Plots[0].Walls;
            float run = b.Center.X - wheel.Center.X;
            float start = wheel.HalfSpan + .265f, stop = MathF.Abs(run) - b.Half.X;
            int side = Math.Sign(run);
            int n = (int)MathF.Ceiling((stop - start) * 50);
            Require(n > 0 && island.Plots[0].Use == Trade.Mill, "Wheel without a shaft to the mill");
            // Sound the entire swept width, including the last decimetre
            // where the sleeve surrounds the spindle at the wall.
            for (int i = 0; i <= n; i++)
            {
                float distance = start + (stop - start) * i / n;
                float radius = stop - distance <= .102f ? .241f : .143f;
                for (int k = -15; k <= 15; k++)
                {
                    var bed = island.Sample(wheel.Center + new Point(side * distance, radius * k / 15));
                    Require(MathF.Max(bed.Water, bed.Y) < wheel.Axle - radius - .025f,
                            "Bank reaches the mill shaft or its sleeve");
                }
            }
            if (town.Homes.Count == 0) return;
            var home = town.Homes[0];
            var art = new Workshop(island);
            V axis = V.UnitX * side;
            var centre = new V(wheel.Center.X, wheel.Axle, wheel.Center.Z);
            V tip = art.MillBearing(centre + axis * start, centre + V.UnitX * run, axis, home, b);
            Require(art.HasMesh && V.Dot(tip - centre, axis) > stop + .2f &&
                    MathF.Abs(art.Take().Vertices.Min(v => v.Y) - home.Floor) < .001f,
                    "Drive does not enter the mill or its bearing lacks a floor");
        }
    }
}
