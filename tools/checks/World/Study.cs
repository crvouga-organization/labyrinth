using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void Export(Terrain grid, Reservation reserve, SurveyedIsland plan, IReadOnlyList<string> failures,
                           IReadOnlyList<Offer> offers = null)
        {
            int[] Values(Func<Earth, int> measure) => Enumerable.Range(0, Terrain.Length)
                .Select(i => measure(grid.Cells[(Terrain.Size - 1 - i / Terrain.Size) * Terrain.Size + i % Terrain.Size]))
                .ToArray();
            float[] At(Point p) => new[] { p.X, p.Z };
            float[] Geo(Point p) => At(plan.Site.Frame.ToGeographic(p));
            float[] Vector(Point p) => At(new Point(p.Dot(plan.Frame.North.Right), p.Dot(plan.Frame.North)));
            float[][] Corners(Block b) => new[] { Geo(b.Center - b.Half), Geo(b.Center + new Point(b.Half.X, -b.Half.Z)),
                Geo(b.Center + b.Half), Geo(b.Center + new Point(-b.Half.X, b.Half.Z)) };
            var study = new
            {
                seed = grid.Seed.ToString(), status = "Offline C# survey, static geometry checks only",
                generator = Rules.Generator, schema = Rules.Schema,
                northUp = true, order = "row major west to east, north to south", width = Terrain.Size,
                originMetres = new[] { -Terrain.Extent, Terrain.Extent }, pitchMetres = Terrain.Step,
                // Map recorded world X,Z into the same geographic grid as the surveyed coast.
                worldOriginMetres = plan == null ? null : Geo(default),
                worldX = plan == null ? null : Vector(new Point(1, 0)),
                worldZ = plan == null ? null : Vector(new Point(0, 1)),
                scale = 1 + grid.Scale * 0.1, seaCm = Terrain.Tide, rainMm = grid.Climate.RainMm,
                rockCm = Values(e => e.Rock), bedCm = Values(e => e.Bed), waterCm = Values(e => e.Stage),
                catchmentM2 = Values(e => e.Catchment * 16), flowXmmPerSec = Values(e => e.Vx * 25),
                flowZmmPerSec = Values(e => e.Vz * 25), fertility255 = Values(e => e.Fertility),
                cover255 = Values(e => e.Cover), moisture255 = Values(e => e.Moisture),
                exposure255 = Values(e => e.Exposure), flood255 = Values(e => e.Flood),
                bays = reserve?.Bays.Select(b => new { center = At(b.Geographic), band = b.Band }),
                bayMetres = Reservation.Pitch, heart = reserve == null ? null : At(reserve.Origin),
                joinMetres = reserve?.Join, depthMetres = reserve?.Depth,
                capacity = reserve?.Bands.Select((b, index) => new
                {
                    band = index + 1, total = b.Count, connected = b.Connected, courts = b.Courts,
                    branches = b.Branches, depthMetres = b.Depth, reliefMetres = b.Relief, crossingMetres = b.Crossing
                }),
                coast = offers?.Select((o, index) => new
                {
                    rank = index + 1, id = o.Id, score = o.Score,
                    landing = At(o.Frame.ToGeographic(o.Landing)), wheel = At(o.Frame.ToGeographic(o.Wheel)),
                    bridge = At(o.Frame.ToGeographic(o.Bridge.Center)), inland = At(new Point(-o.Frame.North.X, o.Frame.North.Z)),
                    fisheries = o.Fisheries, shelter = o.Shelter, powerKw = o.Power, gapMetres = o.Gap
                }),
                rejected = failures,
                settlement = plan is ISettlement town ? new
                {
                    abandoned = town.Port.Abandoned, supplier = town.Port.Supplier.ToString(),
                    seller = Geo(town.Port.Seller), customer = Geo(town.Port.Counter), attendant = town.Attendant,
                    toCounter = town.ToCounter.Select(Geo), trailhead = Geo(town.FarmTrailhead),
                    grazing = town.Grazing.Select(Geo), farmer = town.Farm.Farmer,
                    households = town.Homes.Select((h, id) => new
                    {
                        id, plot = h.Plot, trade = h.Work.ToString(), approach = Geo(h.Approach), door = Geo(h.Door),
                        outward = Vector(h.Outward), bed = Geo(h.Bed), sill = h.Sill, floor = h.Floor,
                        workplace = Geo(h.Workplace), founded = h.Founded, residents = h.Residents,
                        workMetres = h.WorkMetres, income = h.Income, shortfall = h.Shortfall,
                        stores = h.Stores, trips = h.Trips
                    }),
                    drive = new
                    {
                        center = Geo(town.Drive.Center), flowMetresPerSecond = Vector(town.Drive.Flow),
                        axleMetres = town.Drive.Axle, radiusMetres = town.Drive.Radius,
                        halfSpanMetres = town.Drive.HalfSpan, shaft = Vector(new Point(1, 0)),
                        radiansPerSecond = town.Drive.RadiansPerSecond, paddles = town.Drive.Paddles,
                        entryRadians = town.Drive.Entry, exitRadians = town.Drive.Exit,
                        initialPitchFraction = town.Drive.Start
                    }
                } : null,
                port = plan == null ? null : new
                {
                    offers = plan.Offers, site = plan.Site.Id, gapMetres = plan.Site.Gap,
                    landing = Geo(plan.Port.Landing), inland = Vector(new Point(0, 1)), powerKw = plan.MillKilowatts,
                    history = plan.History.Select((c, index) => new
                    {
                        season = index + 1, houses = c.Houses, occupied = c.Occupied, arrivals = c.Arrivals,
                        departures = c.Departures, repairs = c.Repairs, fish = c.Fish, grain = c.Grain,
                        imports = c.Imports, shortage = c.Shortage
                    }),
                    beacon = Geo(plan.Port.Beacon), wheel = Geo(plan.Port.Wheel), market = Geo(plan.Port.Market),
                    ship = Geo(new Harbor(plan.Port.Landing).Ship), bridge = Corners(plan.Port.Bridge),
                    road = plan.Road.Select(Geo),
                    walls = plan.FittedWalls().Select((w, index) => new
                    {
                        corners = Corners(w), top = w.Top, surveyedTop = plan.Walls[index].Top
                    }),
                    trees = plan.Trees.Select(t => new { at = Geo(t.At), height = t.Height }),
                    portals = new[] { plan.Works.Entrance, plan.Works.Lock, plan.Works.Shortcut, plan.Works.Sluice }
                        .Select(p => new { at = Geo(p.Center), entry = Geo(p.Along(-2)), width = 2 * p.HalfWidth }),
                    plots = plan.Plots.Select(p => new { use = p.Use.ToString(), corners = Corners(p.Walls), door = Geo(p.Door) }),
                    field = new[] { Geo(plan.Farm.Gate), Geo(plan.Farm.Near), Geo(plan.Farm.Crop), Geo(plan.Farm.Far) },
                    pasture = Geo(plan.Farm.Pasture), drink = Geo(plan.Farm.Drink), shelter = Geo(plan.Farm.Shelter)
                }
            };
            Directory.CreateDirectory(".local/survey");
            string path = $".local/survey/{grid.Seed}-{(plan == null ? "bare" : "occupied")}.json";
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(study));
            Console.WriteLine(Path.GetFullPath(path));
        }
    }
}
