using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // The first six values keep the issued trade table. Additional jobs
    // share an existing provisioning guild until Life adds their errands.
    internal enum Livelihood : byte
    {
        Miller, Innkeeper, Fisher, Shopkeeper, Gardener, Farmer, Sailor, Hunter, Forester, Merchant
    }

    internal readonly struct Calling
    {
        internal readonly Livelihood Job;
        internal readonly Point Station;
        internal readonly int Resource;
        internal readonly ushort Year;
        internal Trade Guild => Job switch
        {
            Livelihood.Sailor => Trade.Fish,
            Livelihood.Hunter or Livelihood.Forester => Trade.Grain,
            Livelihood.Merchant => Trade.Market,
            _ => (Trade)Job
        };

        internal Cause Need => Job switch
        {
            Livelihood.Miller => Cause.Power,
            Livelihood.Innkeeper => Cause.Traffic,
            Livelihood.Fisher => Cause.Fishing,
            Livelihood.Gardener or Livelihood.Farmer => Cause.Soil,
            Livelihood.Sailor => Cause.Navigation,
            Livelihood.Hunter => Cause.Hunting,
            Livelihood.Forester => Cause.Timber,
            _ => Cause.Trade
        };

        internal Epoch From => Job == Livelihood.Forester ? Epoch.Plants :
                               Job == Livelihood.Hunter ? Epoch.Animals :
                               Job == Livelihood.Innkeeper ? Epoch.Town : Epoch.Land;

        internal Calling(Livelihood job, Point station, int resource, int year)
        {
            Job = job;
            Station = station;
            Resource = resource;
            Year = checked((ushort)year);
        }
    }

    internal sealed partial class TownSurvey
    {
        internal const int Period = 20, Present = Settlement.Generations * Period;
        internal readonly List<Calling> Jobs = new List<Calling>();
        internal readonly List<SiteRecord> Sites = new List<SiteRecord>();
        readonly TownCell[] cells = new TownCell[SurveyGrid.Count];

        internal Block Bridge;
        internal bool Crossing => Bridge.Half.X > 0;
        internal ushort FirstCrossing;
        internal Point? Light, SeedTree;
        internal Point Well, Garden;
        internal Plot MillSeat;
        internal Travel.Field Bank;
        internal int Spring, Shoal, Catch;
        internal float Fishery, Harvest;

        internal void Record(Feature kind, Point p, int year, Cause why, int source, float radius,
                             float height, Point forward, byte subtype = 0, Epoch from = Epoch.Land,
                             float? support = null, int parent = 0)
        {
            var frame = Plan.Site.Frame;
            Point root = frame.ToGeographic(p);
            SiteRejected.Unless((uint)source < SurveyGrid.Count && SurveyGrid.Owner(root) >= 0,
                                "Town activity beyond the surveyed coast");
            Sites.Add(new SiteRecord
            {
                Kind = kind, At = root, Y = support ?? Plan.Sample(p).Y, Year = checked((ushort)year),
                Direction = new Point(forward.Dot(frame.North.Right), forward.Dot(frame.North)).Unit,
                Radius = radius, Height = height, Why = why, Source = source, From = from, Subtype = subtype,
                Parent = parent
            });
        }

        // Rasterise measured strokes at the actual geographic roots. Include
        // partial coverage of a 4 m cell so a narrow trail between nodes
        // cannot disappear. Multiple journeys reinforce, with diminishing gain.
        internal void Stamp(Point a, Point b, int year, float radius, float clearing,
                            float traffic = 0, float cultivation = 0)
        {
            if (cultivation > 0) Clear(a, b, radius, clearing);
            a = Plan.Site.Frame.ToGeographic(a);
            b = Plan.Site.Frame.ToGeographic(b);
            const int step = SurveyGrid.Step, half = SurveyGrid.Half;
            int left = Math.Max(-half, (int)MathF.Floor((MathF.Min(a.X, b.X) - radius) / step));
            int right = Math.Min(half, (int)MathF.Ceiling((MathF.Max(a.X, b.X) + radius) / step));
            int low = Math.Max(-half, (int)MathF.Floor((MathF.Min(a.Z, b.Z) - radius) / step));
            int high = Math.Min(half, (int)MathF.Ceiling((MathF.Max(a.Z, b.Z) + radius) / step));
            for (int z = low; z <= high; z++)
            for (int x = left; x <= right; x++)
            {
                int i = (z + half) * SurveyGrid.Side + x + half;
                float share = Saturate((radius + step * 0.5f - Segment(SurveyGrid.At(i), a, b)) / 2.5f);
                if (share <= 0) continue;
                ref TownCell cell = ref cells[i];
                if (cell.Year == 0 || year < cell.Year) cell.Year = (ushort)year;
                cell.Clearing = Math.Max(cell.Clearing, Fraction(clearing * share));
                cell.Cultivation = Math.Max(cell.Cultivation, Fraction(cultivation * share));
                cell.Traffic += (byte)Round((255 - cell.Traffic) * traffic * share);
            }
        }

        // Tillage removes the actual understorey without levelling the bank
        // or manufacturing foot traffic. Woodland resolves the same roots.
        internal void Clear(Point a, Point b, float radius, float strength)
        {
            for (int z = (int)MathF.Floor(MathF.Min(a.Z, b.Z) - radius); z <= MathF.Max(a.Z, b.Z) + radius; z++)
            for (int x = (int)MathF.Floor(MathF.Min(a.X, b.X) - radius); x <= MathF.Max(a.X, b.X) + radius; x++)
            {
                float distance = Segment(new Point(x, z), a, b);
                if (distance > radius) continue;
                ref var ground = ref Plan.Ground.Edit(x, z);
                ground.Clear = Math.Max(ground.Clear, Fraction(strength));
            }
        }

        internal float Traffic(Point p)
        {
            int i = Cell(p);
            return i < 0 ? 0 : cells[i].Traffic / 255f;
        }

        internal void Walk(IReadOnlyList<Point> path, int year, float width, float traffic)
        {
            for (int j = 1; j < path.Count; j++)
            {
                Point a = path[j - 1], b = path[j];
                if (Crossing && FirstCrossing == 0 && a.X != b.X)
                {
                    Block deck = Bridge;
                    // Even a straight route can cross both abutments with
                    // no intermediate vertex on the span.
                    float t = (deck.Center.X - a.X) / (b.X - a.X);
                    if (t >= 0 && t <= 1 && deck.Contains(a + (b - a) * t))
                    {
                        FirstCrossing = checked((ushort)year);
                        Record(Feature.Bridge, deck.Center, year, Cause.Crossing, Cell(deck.Center),
                               deck.Half.X, 0.28f, East, (byte)Round(20 * deck.Half.Z), support: deck.Top);
                        Stamp(deck.Center - East * deck.Half.X, deck.Center + East * deck.Half.X, year, deck.Half.Z, 1);
                    }
                }
                Plan.Tread(a, b, width, traffic);
                Stamp(a, b, year, width, MathF.Min(1, traffic * 1.3f), traffic);
            }
        }

        internal void Address(Plot plot, Calling work)
        {
            Block b = plot.Walls;
            Point facing = Cardinal(plot.Door - b.Center);
            int i = Cell(b.Center);
            float y = Plan.Sample(b.Center).Y;
            int witness = Witness(work);
            if (work.Job == Livelihood.Forester)
                SeedTree = Plan.Site.Frame.ToWorld(Plants.Sites[witness - 1].At);
            Record(Feature.House, b.Center, work.Year, work.Need, work.Resource, b.Half.Length,
                   b.Top - y, facing, (byte)work.Job, work.From, y, witness);
            Record(Feature.Door, plot.Door - facing, work.Year, Cause.Access, i, 0.5f, 2.1f,
                   facing, from: Epoch.Town, parent: Sites.Count);
            Stamp(b.Center, b.Center, work.Year, MathF.Max(b.Half.X, b.Half.Z) + 0.8f, 1);
            if (work.Job == Livelihood.Innkeeper)
                Record(Feature.Inn, b.Center, work.Year, work.Need, work.Resource,
                       b.Half.Length, b.Top - y, facing, from: work.From, parent: witness);
            if (work.Job == Livelihood.Forester || work.Job == Livelihood.Hunter)
            {
                Point camp = work.Station;
                Record(Feature.Camp, camp, work.Year, work.Need, work.Resource, 1.5f, 1.8f,
                       World(work.Resource) - camp, (byte)work.Job, work.From, parent: witness);
                Clear(camp, camp, 1.5f, 0.55f);
                Stamp(camp, camp, work.Year, 1.5f, 0.55f);
            }
        }

        internal void Resident(Residence h, IReadOnlyList<Point> walk)
        {
            Calling duty = Jobs[h.Plot];
            var role = duty.Job == Livelihood.Shopkeeper && Plan.Port.Supplier == Supplier.Merchant ?
                       Livelihood.Merchant : duty.Job;
            // Follow a walk to one resident, the resident to a workstation,
            // and the workstation to the measured resource that pays it.
            Record(Feature.Workshop, h.Workplace, duty.Year, duty.Need, duty.Resource, 0.4f, 0,
                   h.Approach - h.Workplace, (byte)role, duty.From, parent: Witness(duty));
            Record(Feature.Resident, h.Bed, duty.Year, Cause.Household, Cell(h.Workplace), 0.31f, 1.6f,
                   h.Outward, (byte)role, Epoch.Town, h.Floor, Sites.Count);
            int resident = Sites.Count;
            // Route vertices are ordered within one one-based plot. Include
            // both endpoints for contact checks and independent remeasurement.
            for (int i = 0; i < walk.Count; i++)
            {
                var at = walk[i];
                Point axis = i + 1 < walk.Count ? walk[i + 1] - at : at - walk[i - 1];
                Record(Feature.Trail, at, Present, Cause.Occupation, Cell(h.Bed), 0.54f, 0, axis,
                       (byte)(h.Plot + 1), Epoch.Town,
                       Plan.Port.Bridge.Contains(at) ? Plan.Port.Bridge.Top : null, resident);
            }
        }

        internal void Vacate(int plot, int year)
        {
            var home = Plan.Plots[plot];
            Record(Feature.Workshop, home.Door, year, Cause.Shortage, Cell(home.Walls.Center), 0.5f,
                   0, home.Door - home.Walls.Center, (byte)Jobs[plot].Job, Epoch.Town);
        }

        internal LayerMap<TownCell> Finish(CancellationToken token)
        {
            // Earthworks at the mill can change clearance under the outer
            // paddles. Keep the original commission and references, but
            // issue the dimensions of the wheel actually fitted there.
            int commission = Sites.FindIndex(s => s.Kind == Feature.Mill);
            var wheel = Sites[commission];
            wheel.Y = Plan.Drive.Axle;
            wheel.Radius = Plan.Drive.Radius;
            wheel.Height = 2 * wheel.Radius;
            Sites[commission] = wheel;
            Port p = Plan.Port;
            var harbor = new Harbor(p.Landing);
            int sea = Cell(harbor.Ship);
            Record(Feature.Ship, harbor.Ship, Present, Cause.Navigation, sea, Harbor.ShipHalfLength,
                   Harbor.Deck - Harbor.Sea, North, support: Harbor.Sea);
            int ship = Sites.Count;
            Record(Feature.Shop, p.Counter, Present, p.Abandoned ? Cause.Navigation : Cause.Traffic,
                   p.Abandoned ? sea : Cell(p.Market), 0.5f, p.Supplier == Supplier.Shop ? 0.84f : 0.70f,
                   p.Seller - p.Counter, (byte)p.Supplier, Epoch.Town, parent: p.Abandoned ? ship : 0);
            Record(Feature.Stock, p.Seller, Present, Cause.Trade, sea, 0.3f, 0.45f,
                   p.Counter - p.Seller, p.Stock, Epoch.Town, parent: ship);
            int gate = Cell(Plan.Works.Entrance.Center);
            var ruin = Ruins[gate];
            bool salvage = ruin.Debris > 0 || ruin.Fracture > 0;
            int parent = 0;
            if (!salvage)
                for (int j = 0; j < Ancients.Sites.Count; j++)
                    if (Ancients.Sites[j].Kind == Feature.Gate && Ancients.Sites[j].Cell == gate)
                    {
                        parent = j + 1;
                        break;
                    }
            Record(Feature.Quest, p.Counter, Present, salvage ? Cause.Salvage : Cause.Access, gate, 0.15f,
                   0.1f, p.Seller - p.Counter, from: salvage ? Epoch.Ruins : Epoch.Ancients, parent: parent);
            Record(Feature.Gate, p.Exit, Present, Cause.Access, gate, Travel.Load, 0, Plan.Works.Entrance.Center - p.Exit,
                   from: Epoch.Ancients);
            for (int i = 1; i < Plan.Road.Count; i++)
            {
                Point a = Plan.Road[i - 1], b = Plan.Road[i];
                Point at = (a + b) * 0.5f;
                int cell = Cell(at);
                bool reused = Ruins[cell].Road > 0;
                Record(Feature.Road, at, Present, reused ? Cause.Salvage : Cause.Access, cell, a.Distance(b) * 0.5f, 0,
                       b - a, 49, reused ? Epoch.Ruins : Epoch.Land, p.Bridge.Contains(at) ? p.Bridge.Top : null);
            }
            // Only retained stems can pay for another shipment. The
            // inventory includes exact root exclusions at buildings and sea.
            foreach (var stem in Plan.Trees)
            {
                int i = (int)(stem.Identity >> 8);
                cells[i].Timber = Fraction(Timber(Plants[i]));
            }
            for (int i = 0; i < cells.Length; i++)
            {
                if ((i & 2047) == 0) token.ThrowIfCancellationRequested();
                ref TownCell c = ref cells[i];
                var s = Land[i];
                var a = Wildlife.Map[i];
                float pressure = (0.63f * c.Traffic + 0.37f * c.Clearing) / 255f;
                if (p.Abandoned) pressure *= 0.12f;
                c.Game = Fraction(Game(Wildlife, i) * (1 - pressure));
                float fish = Fish(s, a);
                if (fish > 0)
                {
                    float use = Saturate(1 - SurveyGrid.At(i).Distance(SurveyGrid.At(Catch)) / 24);
                    c.Fish = Fraction(fish * (1 - use * (1 - ShoalStock)));
                }
                c.Safety = Fraction(1 - Danger(s, a, Ruins[i], pressure));
            }
            return new LayerMap<TownCell>(cells, Sites.ToArray());
        }
    }
}
