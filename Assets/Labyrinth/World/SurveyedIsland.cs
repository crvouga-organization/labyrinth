using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // One representative season per twenty years. Goods are provision sacks.
    // This record describes how the addresses arose, never future behaviour.
    public readonly struct Census
    {
        public readonly int Houses, Occupied, Arrivals, Departures, Repairs, Fish, Grain, Imports, Shortage;
        internal Census(int houses, int occupied, int arrivals, int departures, int repairs,
                        int fish, int grain, int imports, int shortage)
        {
            Houses = houses; Occupied = occupied; Arrivals = arrivals; Departures = departures;
            Repairs = repairs; Fish = fish; Grain = grain; Imports = imports; Shortage = shortage;
        }
    }

    public class SurveyedIsland : IIsland, IIslandLevels, IStonework, IRockSurvey, ILayeredIsland, IIslandRelief
    {
        internal readonly Terrain Land;
        internal readonly Occupation Ground;
        internal readonly Reservation Region;
        internal readonly Offer Site;
        readonly Foundations foundations;
        public IslandAtlas Atlas { get; }
        public IslandRelief Relief { get; }
        public ulong Seed => Land.Seed;
        public Geography Frame => Site.Frame;
        public Climate Climate => Land.Climate;
        public Port Port { get; }
        public Works Works { get; }
        public Farm Farm { get; }
        public IReadOnlyList<Plot> Plots { get; }
        public IReadOnlyList<Block> Walls { get; }
        public IReadOnlyList<Block> FinishedWalls { get; }
        public IReadOnlyList<Stem> Trees { get; }
        public IReadOnlyList<Point> Road { get; }

        public IReadOnlyList<Bay> Bays { get; }
        public IReadOnlyList<Capacity> Bands { get; }
        public IReadOnlyList<Census> History { get; }
        public IReadOnlyList<string> Rejections { get; }
        public int Offers { get; }
        public float Scale => 1 + 0.1f * Land.Scale;
        public float CountryMetres => Site.Gap;
        public float MillKilowatts => Site.Power;
        public float NarrowestMetres => Region.Join;
        public int DepthMetres => Region.Depth;

        internal SurveyedIsland(Plan plan)
        {
            Atlas = plan.Atlas;
            Land = plan.Land;
            Region = plan.Region;
            Site = plan.Site;
            Ground = plan.Ground;
            Port = plan.Port;
            Works = plan.Works;
            foundations = new Foundations(Works, plan.Sample(Works.Chest).Y, plan.Sample(Works.Plate).Y);
            Relief = Atlas == null ? IslandRelief.Empty : new IslandRelief(Atlas, Frame, Sample);
            Farm = plan.Farm;
            Offers = plan.Offers;
            Plots = Array.AsReadOnly(plan.Plots.ToArray());
            Walls = Array.AsReadOnly(plan.Walls.ToArray());
            Trees = Array.AsReadOnly(plan.Trees.ToArray());
            Road = Array.AsReadOnly(plan.Road.ToArray());
            History = Array.AsReadOnly(plan.History.ToArray());
            Rejections = Array.AsReadOnly(plan.Failures.ToArray());
            Bays = Array.AsReadOnly(Region.Bays);
            Bands = Array.AsReadOnly(Region.Bands);
            FinishedWalls = Stonework.Fit(this);
        }

        // Both queries take game metres in the same frame. Sample is allocation
        // free, independent of the active camera, tile order and live population.
        public Surface Natural(Point p) => p.Finite ? Land.Sample(Frame, p) :
            throw new ArgumentException("Invalid surface position", nameof(p));
        public Surface Sample(Point p) => foundations.Apply(p, Ground.Apply(Natural(p), p));

        float IIslandLevels.Elevation(Point p, out float water)
        {
            if (!p.Finite) throw new ArgumentException("Invalid surface position", nameof(p));
            var natural = Land.Sample(Frame.ToGeographic(p), levelsOnly: true);
            var occupied = foundations.Apply(p, Ground.Apply(natural, p, levelsOnly: true));
            water = occupied.Water;
            return occupied.Y;
        }

        Bedrock IRockSurvey.RockAt(Point at) => at.Finite ? Land.RockAt(Frame.ToGeographic(at)) :
            throw new ArgumentException("Invalid bedrock position", nameof(at));

        Point IRockSurvey.PrevailingWind => Frame.North.Right * Land.Wind.X + Frame.North * Land.Wind.Z;

        public Habitat HabitatAt(Point p)
        {
            Surface s = Sample(p);
            if (s.Depth <= 0 && s.Y > Harbor.Sea)
            {
                if (Segment(p, Farm.Near, Farm.Far) < 4) return Habitat.Crops;
                if (p.Distance(Farm.Pasture) < 5) return Habitat.Pasture;
            }
            return Land.Biome(s);
        }
    }

    // Only charts containing the measured household and mill records expose
    // them. A returning crew keeps the facts originally sealed with its voyage.
    internal sealed class SettledIsland : SurveyedIsland, ISettlement
    {
        public MillDrive Drive { get; }
        public IReadOnlyList<Residence> Homes { get; }
        public int Attendant { get; }
        public IReadOnlyList<Point> ToCounter { get; }
        public Point FarmTrailhead { get; }
        public IReadOnlyList<Point> Grazing { get; }

        internal SettledIsland(Plan plan) : base(plan)
        {
            Drive = plan.Drive;
            Homes = Array.AsReadOnly(plan.Homes.ToArray());
            Attendant = plan.Attendant;
            ToCounter = Array.AsReadOnly(plan.ToCounter.ToArray());
            FarmTrailhead = plan.FarmTrailhead;
            Grazing = Array.AsReadOnly(plan.Grazing.ToArray());
        }
    }

    // Only a measured failure of a candidate may advance the search.
    internal sealed class SiteRejected : Exception
    {
        internal SiteRejected(string why) : base(why) { }
        internal static void Unless(bool valid, string why)
        {
            if (!valid) throw new SiteRejected(why);
        }
    }

    // Mutable only within one landing attempt. No shallow copy of this state
    // survives a rejected fit. The bare survey can therefore be reused.
    internal sealed class Plan
    {
        internal readonly Terrain Land;
        internal readonly Reservation Region;
        internal readonly Offer Site;
        internal readonly int Offers;
        internal readonly List<string> Failures;
        internal readonly Occupation Ground;
        internal IslandAtlas Atlas;
        internal Port Port;
        internal Works Works;
        // The graded footprint of the water court, with a metre of
        // interpolation margin. Zero half-width means none was fitted yet.
        internal Block Court;
        internal Farm Farm;
        internal MillDrive Drive;
        internal readonly List<Residence> Homes = new List<Residence>();
        internal int Attendant = -1;
        internal readonly List<Point> ToCounter = new List<Point>();
        internal Point FarmTrailhead;
        internal readonly List<Point> Grazing = new List<Point>();
        internal readonly List<Plot> Plots = new List<Plot>();
        internal readonly List<Point> Road = new List<Point>();
        internal readonly List<Block> Walls = new List<Block>();
        internal readonly List<Stem> Trees = new List<Stem>();
        internal readonly List<Census> History = new List<Census>();

        internal Plan(Terrain land, Reservation reserve, Offer site, int offers, List<string> failures,
                      Occupation ground = null)
        {
            Ground = ground ?? new Occupation();
            Land = land;
            Region = reserve;
            Site = site;
            Offers = offers;
            Failures = failures;
        }

        // Every later community receives a private copy of the cuts,
        // surviving masonry and mechanisms. A failed municipality cannot
        // drain the adjacent inlet or pre-grade the second attempt.
        internal Plan Settle(Offer shore)
        {
            if (!shore.Frame.North.Equals(Site.Frame.North) || !shore.Frame.Origin.Equals(Site.Frame.Origin))
                throw new InvalidOperationException("Changed ancient survey frame");
            var next = new Plan(Land, Region, shore, Offers, Failures) { Works = Works, Court = Court };
            foreach (var tile in Ground.Tiles)
                next.Ground.Tiles.Add(tile.Key, (Change[])tile.Value.Clone());
            next.Walls.AddRange(Walls);
            return next;
        }

        internal Surface Natural(Point p) => Land.Sample(Site.Frame, p);
        internal Surface NaturalLevels(Point p) => Land.Sample(Site.Frame.ToGeographic(p), levelsOnly: true);
        internal Surface Sample(Point p) => Ground.Apply(Natural(p), p);

        internal void Level(Point center, Point half, float y, float verge)
        {
            int dx = (int)MathF.Ceiling(half.X + verge + 1);
            int dz = (int)MathF.Ceiling(half.Z + verge + 1);
            for (int x = Round(center.X) - dx; x <= Round(center.X) + dx; x++)
            for (int z = Round(center.Z) - dz; z <= Round(center.Z) + dz; z++)
            {
                Point p = new Point(x, z);
                float distance = Scalar.Max(Scalar.Abs(x - center.X) - half.X, Scalar.Abs(z - center.Z) - half.Z);
                if (distance >= verge) continue;
                var s = Natural(p);
                if (s.Depth > 0 || s.Y < Harbor.Sea + 0.17f) continue;
                float k = Rules.Ease(1 - distance / verge);
                ref var change = ref Ground.Edit(x, z);
                change.Rise = Cm(change.Rise * 0.01f * (1 - k) + (y - s.Y) * k);
                change.Clear = Scalar.Max(change.Clear, Fraction(k));
            }
        }

        internal void Tread(Point a, Point b, float width, float traffic)
        {
            int x0 = Scalar.Floor(Scalar.Min(a.X, b.X) - width);
            int z0 = Scalar.Floor(Scalar.Min(a.Z, b.Z) - width);
            for (int x = x0; x <= Scalar.Max(a.X, b.X) + width; x++)
            for (int z = z0; z <= Scalar.Max(a.Z, b.Z) + width; z++)
            {
                float distance = Segment(new Point(x, z), a, b);
                if (distance >= width) continue;
                float pressure = traffic * Rules.Ease(1 - distance / width);
                ref var change = ref Ground.Edit(x, z);
                change.Wear = Scalar.Max(change.Wear, Fraction(pressure));
                change.Clear = Scalar.Max(change.Clear, Fraction(pressure * 1.3f));
            }
        }
    }
}
