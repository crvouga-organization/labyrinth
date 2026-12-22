using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // The survey is immutable. Only the working solids and occupied surface
    // of this one proposal receive the consequences of abandonment.
    internal sealed partial class AfterTime
    {
        internal const int Years = 3200;
        const int Interval = 200, Steps = Years / Interval;
        readonly Plan plan;
        readonly Geography frame;
        readonly Foundations beds;
        readonly LayerMap<LandCell> land;
        readonly LayerMap<PlantCell> plants;
        readonly AnimalMap animals;
        readonly LayerMap<AncientCell> built;
        readonly CancellationToken token;
        readonly RuinCell[] cells = new RuinCell[SurveyGrid.Count];
        readonly List<SiteRecord> sites = new List<SiteRecord>();
        readonly Run[] runs;

        AfterTime(Plan plan, LayerMap<LandCell> land, LayerMap<PlantCell> plants, AnimalMap animals,
                  LayerMap<AncientCell> built, CancellationToken token)
        {
            this.plan = plan;
            frame = plan.Site.Frame;
            beds = new Foundations(plan.Works, plan.Sample(plan.Works.Chest).Y, plan.Sample(plan.Works.Plate).Y);
            this.land = land;
            this.plants = plants;
            this.animals = animals;
            this.built = built;
            this.token = token;
            runs = new Run[plan.Walls.Count];
        }

        internal static LayerMap<RuinCell> Age(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> plants, AnimalMap animals, LayerMap<AncientCell> ancients,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var age = new AfterTime(plan, land, plants, animals, ancients, token);
            age.Weather();
            age.Roofs();
            age.Courts();
            age.Surfaces();
            age.Paving();
            age.Windthrow();
            return new LayerMap<RuinCell>(age.cells, age.sites.ToArray());
        }

        Surface Floor(Point p) => beds.Apply(p, plan.Sample(p));
        int Cell(Point world) => SurveyGrid.Index(frame.ToGeographic(world));
        Point GeographicAxis(Point axis) => new Point(axis.Dot(frame.North.Right), axis.Dot(frame.North));

        // Split a transect at every triangle edge of the north-up
        // survey, rotated edits and half-metre contact mesh. Sampling at
        // a fixed stride alone can miss a steep lip between two faces.
        static void FaceEdges(Geography frame, Point start, Point end, List<float> cuts)
        {
            cuts.Clear();
            cuts.Add(0); cuts.Add(1);
            void Cross(float a, float b)
            {
                if (a == b) return;
                int first = Scalar.Floor(Scalar.Min(a, b)) + 1;
                for (int i = first; i < Scalar.Max(a, b); i++) cuts.Add((i - a) / (b - a));
            }
            void Split(Point a, Point b, bool opposite = false)
            {
                Cross(a.X, b.X);
                Cross(a.Z, b.Z);
                if (opposite) Cross(a.X + a.Z, b.X + b.Z);
                else Cross(a.X - a.Z, b.X - b.Z);
            }
            Point a = frame.ToGeographic(start) * (1f / SurveyGrid.Step);
            Point b = frame.ToGeographic(end) * (1f / SurveyGrid.Step);
            Split(a, b);
            Cross(a.X + a.Z, b.X + b.Z); // alternate bank diagonal
            Split(start, end);
            Split(start * (1 / Foundations.Cell), end * (1 / Foundations.Cell), opposite: true);
            cuts.Sort();
        }

        // A shallow unconfined head, in centimetres above datum. The survey's
        // stage on dry ground can simply be sea level. Recharge and relatively
        // flat collecting ground bring the saturated zone nearer the surface.
        internal static int HeadCm(LandCell soil)
        {
            if (soil.WaterCm >= soil.BedCm) return soil.WaterCm;
            float deficit = 1 - soil.Moisture / 255f;
            float drainage = Saturate(soil.Slope * 2 + 1 / MathF.Sqrt(Scalar.Max(1, (int)soil.Catchment)));
            int unsaturated = Round((12 + 385 * deficit * deficit + 85 * drainage) *
                                    (1 - 0.84f * soil.Flood / 255f));
            return Scalar.Max(soil.WaterCm, soil.BedCm - unsaturated);
        }

        // The first community supplies propagules, not a promise that a
        // particular stem survived construction. Hooves keep busy joints bare.
        float Roots(int i)
        {
            var p = plants[i];
            float woody = p.Tree == 0 ? 0 : 0.32f + 0.68f * Saturate(p.HeightCm / 1300f);
            if (p.Shrub != 0) woody = Scalar.Max(woody, 0.48f);
            if (p.Climber != 0) woody = Scalar.Max(woody, 0.32f);
            return woody * (1 - 0.65f * animals.Map[i].Trail / 255f);
        }

        // An edge of exposed masonry traps fines and rain. On a bare,
        // undisturbed site leave the second succession the same substrate.
        void Surfaces()
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                var a = built[i];
                ref RuinCell r = ref cells[i];
                if (a.Zone == Precinct.Wild && a.Floor == 0 && a.WallCm == 0 &&
                    r.WallCm == 0 && r.Shade == 0 && r.Debris == 0 && r.FloodCm == 0) continue;
                var soil = land[i];
                float damp = soil.Moisture / 255f;
                if (a.Floor > 0 || a.WallCm > 0)
                {
                    var s = Floor(frame.ToWorld(SurveyGrid.At(i)));
                    r.FloodCm = (ushort)Round(s.Depth * 100);
                    damp = Scalar.Max(damp, Saturate(1 - (s.Y * 100 - HeadCm(soil)) / 90));
                }
                float shelter = r.Shade / 255f;
                r.Damp = r.FloodCm > 0 ? (byte)255 :
                    Fraction(damp + damp * (1 - damp) * (shelter + 0.45f * r.Debris / 255f));
                if (a.Floor == 0 && a.WallCm == 0 && a.Zone != Precinct.Road) continue;

                float intact = 1, intrusion = 0;
                float traffic = animals.Map[i].Trail / 255f;
                float source = Roots(i);
                float wash = damp * (0.13f + soil.Slope + soil.Flood / 255f);
                float weak = 1 - a.Bond / 255f;
                for (int j = 0; j < Steps; j++)
                {
                    intrusion += (source - intrusion) * (0.05f + 0.22f * (1 - intact)) * damp;
                    float wear = wash + 0.36f * weak + 0.6f * intrusion + 0.22f * traffic;
                    intact *= 1 - Saturate(wear / Steps);
                }
                r.Roots = Scalar.Max(r.Roots, Fraction(intrusion));
                r.Fracture = Scalar.Max(r.Fracture, Fraction(1 - intact));
            }
        }
    }
}
