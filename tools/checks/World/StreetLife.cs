using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void DutyWalk(ISettlement town)
        {
            var p = town.Port;
            var homes = town.Homes;
            var walk = town.ToCounter;
            Require(town.Grazing.Distinct().Count() == 6 && (homes.Count == 0) == p.Abandoned &&
                    homes.Select(h => h.Plot).Distinct().Count() == homes.Count &&
                    homes.Select(h => h.Door).Distinct().Count() == homes.Count,
                    $"Duplicate or vacant home on {town.Seed}");
            foreach (var h in homes)
            {
                var plot = town.Plots[h.Plot];
                Require(plot.Walls.Contains(h.Bed) && !plot.Walls.Contains(h.Approach, 0.32f) &&
                        plot.Walls.Contains(h.Door - h.Outward * 0.05f) &&
                        !plot.Walls.Contains(h.Door + h.Outward * 0.05f) &&
                        MathF.Abs(town.Sample(h.Approach).Y - h.Sill) <= 0.28f &&
                        h.Work == plot.Use && h.Residents > 0 && h.Trips > 0,
                        $"Lost passage or work on {town.Seed}/{h.Plot}");
            }
            if (p.Abandoned || p.Supplier == Supplier.TradingBoat)
            {
                Require(town.Attendant == -1 && walk.Count == 0 && p.Stock > 0, "Unstaffed trade lost its crew");
                return;
            }
            var shop = homes[town.Attendant];
            Require(shop.Work == Trade.Market && town.Attendant != town.Farm.Farmer &&
                    homes[town.Farm.Farmer].Workplace.Equals(town.Farm.Crop) &&
                    walk.First().Equals(shop.Approach) && walk.Last().Equals(p.Seller) &&
                    !walk.Last().Equals(p.Counter), "Seller and customer confused");
            bool fixedShop = p.Supplier == Supplier.Shop;
            Point axis = (p.Counter - p.Seller).Unit;
            Point table = p.Seller + axis * (fixedShop ? 0.74f : 0.65f);
            float depth = (fixedShop ? 0.228f : 0.332f) + 0.31f;
            foreach (var way in new[] { walk.ToArray(), walk.Reverse().ToArray() })
            {
                for (int i = 1; i < way.Length; i++)
                {
                    Point a = way[i - 1], b = way[i];
                    int steps = (int)MathF.Ceiling(a.Distance(b) / 0.05f);
                    for (int j = 0; j <= steps; j++)
                    {
                        Point q = a + (b - a) * (j / (float)steps);
                        var ground = town.Sample(q);
                        Require((ground.Depth <= 0.012f || p.Bridge.Contains(q)) &&
                                (MathF.Abs((q - table).Dot(axis)) >= depth ||
                                 MathF.Abs((q - table).Dot(axis.Right)) >= 0.797f) &&
                                !town.Plots.Any(h => h.Walls.Contains(q, 0.31f)),
                                $"Seller cannot reach the stand on {town.Seed} at {q}");
                    }
                }
            }
        }

        static void Turning(ISettlement town)
        {
            MillDrive d = town.Drive;
            Require(d.Center.Equals(town.Port.Wheel) && d.Flow.Equals(town.Sample(d.Center).Flow) &&
                    d.RadiansPerSecond * d.Flow.Z > 0 && d.Paddles == 16,
                    $"Drive detached from the current on {town.Seed}");
            double period = d.Pitch / Math.Abs((double)d.RadiansPerSecond);
            double contact = period * (1 - d.Start), lift = contact + (d.Entry + d.Exit) / Math.Abs((double)d.RadiansPerSecond);
            static double NearZero(double phase) => Math.Min(phase, 1 - phase);
            Require(NearZero(d.Phase(contact)) < 1e-5 && NearZero(d.LiftPhase(lift)) < 1e-5 &&
                    Math.Abs(d.Angle(period * 64) - d.Angle(0) - Math.Sign(d.Flow.Z) * d.Pitch * 64) < 1e-5,
                    "Paddle clock lost a revolution or contact");
            foreach (double t in new[] { contact, lift })
            {
                double angle = d.Angle(t) - Math.Sign(d.Flow.Z) * d.Pitch;
                Point q = d.Center + new Point(0, (float)(d.Radius * Math.Sin(angle)));
                Require(Math.Abs(town.Sample(q).Water - (d.Axle - d.Radius * Math.Cos(angle))) <= 0.002,
                        "Wheel sound and water crossing diverged");
            }
            for (int i = -89; i <= 89; i++)
            {
                double angle = i * Math.PI / 180;
                for (int j = -17; j <= 17; j++)
                {
                    var q = d.Center + new Point(d.HalfSpan * j / 17, (float)(d.Radius * Math.Sin(angle)));
                    Require(d.Axle - d.Radius * Math.Cos(angle) - town.Sample(q).Y >= 0.045,
                            $"Paddle fouls the bed on {town.Seed}");
                }
            }
        }

        static void DrivenWheel()
        {
            // Hold the same channel fixed and rotate only the boat's frame.
            // Geographic east is purely lateral at the initial bearing.
            var land = new Terrain(0, 0, new Climate(100, 0, 12, 0.6f, 18), new Point(1, 0));
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
                land.Cells[Terrain.Index(new Point(x * 4, z * 4))] =
                    new Earth { Bed = 100, Stage = (short)(200 - 8 * x), Vx = 40 };
            foreach (var north in new[] { new Point(0, 1), new Point(1, 0), new Point(-1, 0),
                                          new Point(0.8f, 0.6f), new Point(-0.6f, -0.8f) })
            {
                var frame = new Geography(default, north);
                try
                {
                    var d = Millrace.Fit(default, new Point(0, -32), p => land.Sample(frame, p));
                    Require(north.X != 0 && Math.Sign(d.RadiansPerSecond) == -Math.Sign(north.X) &&
                            MathF.Abs(d.Flow.Z + north.X) < 0.0001f && d.Entry > d.Exit,
                            "Current reversed or a cross-flow drove the shaft");
                }
                catch (SiteRejected) when (north.X == 0) { }
            }
        }
    }
}
