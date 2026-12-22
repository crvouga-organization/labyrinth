using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // One builder per attempt. Everything through the aperture fit is in the
    // natural frame. Only the records and the input maps use geographic XZ.
    internal sealed partial class BeforeTime
    {
        internal readonly Plan Plan;
        readonly LayerMap<LandCell> land;
        readonly LayerMap<PlantCell> plants;
        readonly LayerMap<AnimalCell> animals;
        readonly List<SiteRecord> sites = new List<SiteRecord>(640);
        readonly AncientCell[] cells = new AncientCell[SurveyGrid.Count];
        Geography Frame => Plan.Site.Frame;
        Foundations beds;

        BeforeTime(Plan plan, LayerMap<LandCell> land, LayerMap<PlantCell> plants, AnimalMap animals)
        {
            Plan = plan;
            this.land = land;
            this.plants = plants;
            this.animals = animals.Map;
        }

        internal static LayerMap<AncientCell> Raise(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, AnimalMap animals, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var builders = new BeforeTime(plan, land, plants, animals);
            builders.SurveyStone();
            new Masonry(builders).RaiseDistrict(token);
            builders.Approach(token);
            builders.Excavate();
            builders.Inventory();
            return builders.Seal(token);
        }

        internal void FitBeds()
        {
            var w = Plan.Works;
            beds = new Foundations(w, Plan.Sample(w.Chest).Y, Plan.Sample(w.Plate).Y);
        }

        int Cell(Point p) => SurveyGrid.Index(Frame.ToGeographic(p));
        internal LandCell Ground(Point p) => land[Cell(p)];
        internal float Clearance(Point p)
        {
            var v = plants[Cell(p)];
            return (v.Cover + v.Canopy * 0.5f + v.Litter * 0.25f) / 446.25f;
        }
        internal float Trail(Point p) => animals[Cell(p)].Trail / 255f;
        float Level(Point p) => beds.Apply(p, Plan.Sample(p)).Y;

        // Relative bearing of the intact work. Depth of soil is a cost of
        // exposing firm stone. Flooding penalises even a currently dry bank.
        internal static float Bearing(LandCell c) =>
            (0.35f + 0.65f * c.Resistance / 255f) / (1 + c.SoilCm * 0.004f + c.Flood / 255f);

        internal void Record(Feature kind, Cause why, Point p, Point direction, float radius,
                             float height, byte type = 0, float? y = null, int source = -1, Epoch from = Epoch.Land)
        {
            Point at = Frame.ToGeographic(p);
            Point axis = new Point(direction.Dot(Frame.North.Right), direction.Dot(Frame.North));
            SiteRejected.Unless(SurveyGrid.Owner(at) >= 0 && radius > 0 && height > 0 &&
                                Scalar.Abs(axis.Squared - 1) < 0.001f, "Unfounded ancient work");
            sites.Add(new SiteRecord
            {
                Kind = kind, Why = why, At = at, Direction = axis, Radius = radius, Height = height,
                Y = y ?? Level(p), Subtype = type, From = from, Source = source < 0 ? SurveyGrid.Index(at) : source
            });
        }

        // A cell can cover more than one object. Retain the highest solid and
        // the heaviest traffic. A road across a court cannot erase the court.
        internal void Mark(Point at, Precinct zone, byte traffic = 0, ushort wall = 0)
        {
            ref var c = ref cells[Cell(at)];
            if (zone != Precinct.Wild && (zone != Precinct.Road || c.Zone == Precinct.Wild))
                c.Zone = zone;
            c.WallCm = Math.Max(c.WallCm, wall);
            c.Traffic = Scalar.Max(c.Traffic, traffic);
        }

        const float PavingCourse = 0.12f;

        internal void Pave(Point a, Point b, float halfWidth, byte traffic, Feature kind, Cause why)
        {
            Point d = b - a;
            Point center = (a + b) * 0.5f;
            float rise = Level(b) - Level(a);
            // Ascending direction, absolute grade in half-percent units.
            byte grade = (byte)Scalar.Min(255, Round(200 * Scalar.Abs(rise) / d.Length));
            float depth = kind == Feature.Stair ? 0.18f : PavingCourse;
            int source = Cell(center);
            bool path = why == Cause.Access && animals[source].Trail > 0;
            Record(kind, why, center, rise < 0 ? -d.Unit : d.Unit, d.Length / 2, depth, grade,
                   source: source, from: path ? Epoch.Animals : Epoch.Land);
            Plan.Tread(a, b, halfWidth, traffic / 255f);
            int steps = (int)MathF.Ceiling(d.Length / 2);
            for (int k = 0; k <= steps; k++)
                Mark(a + d * (k / (float)steps), Precinct.Road, traffic);
        }

        void Inventory()
        {
            foreach (var wall in Plan.Walls)
            {
                Point axis = wall.Half.X > wall.Half.Z ? East : North;
                float half = wall.Half.Dot(axis);
                float height = wall.Top - Level(wall.Center);
                Record(Feature.Wall, Cause.Foundation, wall.Center, axis, half, height,
                       (byte)Ground(wall.Center).Rock);
                // Include the exact centre of short jambs as well as ends.
                int steps = (int)MathF.Ceiling(half / 2);
                for (int k = -steps; k <= steps; k++)
                {
                    Point p = wall.Center + axis * (half * k / steps);
                    Mark(p, Precinct.Wild, wall: (ushort)Scalar.Max(0, Round(100 * (wall.Top - Level(p)))));
                }
            }
            var w = Plan.Works;
            void Gate(Portal p, GateSize leaf, byte type)
            {
                Record(Feature.Gate, Cause.Control, p.Center, p.Outward, p.HalfWidth, leaf.Height, type, p.Base);
                Mark(p.Center, Precinct.Gate, 255);
            }
            Gate(w.Entrance, GateSize.Outer, 0);
            Gate(w.Lock, GateSize.Grille, 1);
            Gate(w.Shortcut, GateSize.Grille, 2);
            Gate(w.Sluice, GateSize.Sluice, 3);

            void Control(Point p, Point d, byte type, float half, float height) =>
                Record(Feature.Mechanism, Cause.Control, p, d, half, height, type);
            Control(w.Pan, w.Lock.Outward, 1, Foundations.PanHalf, Foundations.Lip);
            Control(w.Ballast, (w.Pan - w.Ballast).Unit, 2, Foundations.BallastHalf, 2 * Foundations.BallastHalf);
            Control(w.Plate, w.Sluice.Outward, 3, Foundations.PlateHalf, Foundations.Lip);
            Control(w.Barrel, (w.Plate - w.Barrel).Unit, 4, Foundations.CaskRadius, Foundations.CaskHeight);
            Control(w.Latch, w.Sluice.Outward, 5, 0.275f, 0.126f);
            Record(Feature.Treasure, Cause.Storage, w.Chest, w.Sluice.Outward, Chest.Half.X, Chest.Crown);
            Mark(w.Chest, Precinct.Sanctuary);
        }


        // Tie the two faces together after each wall thickness of rise.
        // Discount the residual weakness by the number of through-stone
        // courses and the resistance of the local rock. Untied footings
        // and paths retain the natural foundation rating.
        static byte Bond(LandCell bank, ushort wallCm)
        {
            int ties = wallCm / Round(100 * Stonework.Thickness);
            float joint = ties * bank.Resistance / 255f;
            float natural = Bearing(bank);
            return Fraction(natural + (1 - natural) * (joint / (1 + joint)));
        }

        LayerMap<AncientCell> Seal(CancellationToken token)
        {
            int low = int.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                ref var c = ref cells[i];
                if (c.Zone == Precinct.Wild && c.WallCm == 0) continue;
                if (c.Zone == Precinct.Wild) c.Zone = Precinct.Terrace;
                if (c.Zone != Precinct.Bridge) c.LevelCm = Cm(Level(Frame.ToWorld(SurveyGrid.At(i))));
                low = Scalar.Min(low, c.LevelCm);
                c.Bond = Bond(land[i], c.WallCm);
            }
            // Three-metre bands above the lowest occupied level. LevelCm
            // remains the actual irregular floor, including the bottom of cuts.
            foreach (ref var c in cells.AsSpan())
                if (c.Zone != Precinct.Wild) c.Floor = (byte)(1 + (c.LevelCm - low) / AncientCell.BandHeightCm);
            return new LayerMap<AncientCell>(cells, sites.ToArray());
        }
    }
}
