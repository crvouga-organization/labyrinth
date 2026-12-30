using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    // One index of the fitted road for the ground, the grass and a boot.
    // The chart already records how much traffic passed through this soil.
    // Resolve where that weight bore without cutting another route into it.
    public sealed class RoadBed
    {
        const int Tile = 8;
        const float Band = .47f, Fringe = .37f;
        // The full-pressure strip is narrower than the disturbed
        // soil beside it. A boot can land in that recovering fringe.
        public const float WheelEdge = RunPlan.AxleHalf + (Band - Fringe);
        public const float Shoulder = 4, Span = 3 * RunPlan.AxleHalf;
        readonly ulong seed;
        readonly GateLanding landing;

        public float Passage(Point p) => landing.Tread(p);
        readonly Dictionary<long,List<Leg>> tiles = new Dictionary<long,List<Leg>>();
        static readonly ConditionalWeakTable<IIsland,RoadBed> beds = new ConditionalWeakTable<IIsland,RoadBed>();
        public static RoadBed For(IIsland island) => beds.TryGetValue(island,out var bed) ? bed : beds.GetValue(island,Build);
        static RoadBed Build(IIsland island) => new RoadBed(island);

        readonly struct Line
        {
            readonly Point a, along;
            readonly float length2;
            public Line(Point start, Point end)
            {
                a = start;
                along = end-start;
                length2 = Max(.00001f,along.Squared);
            }

            public float Distance2(Point p)
            {
                Point rel = p-a;
                return (rel-along*Rules.Clamp(rel.Dot(along)/length2,0,1)).Squared;
            }
        }

        // The fit also asks about long reaches of road, well beyond
        // either wheel track. Bound eight consecutive legs together.
        const int Run = 8;
        readonly (Point Low,Point High)[] bounds;
        readonly (Line Road,Point Low,Point High)[] alignment;

        internal float Distance(Point p, float limit)
        {
            float nearest = limit*limit;
            bool Outside(Point low, Point high) =>
                p.X < low.X-limit || p.X > high.X+limit || p.Z < low.Z-limit || p.Z > high.Z+limit;
            for (int r = 0; r < bounds.Length; r++)
            {
                if (Outside(bounds[r].Low,bounds[r].High)) continue;
                int end = System.Math.Min((r+1)*Run,alignment.Length);
                for (int i = r*Run; i < end; i++)
                {
                    ref readonly var part = ref alignment[i];
                    if (!Outside(part.Low,part.High)) nearest = Min(nearest,part.Road.Distance2(p));
                }
            }
            return Sqrt(nearest);
        }

        sealed class Leg
        {
            public readonly Line Road;
            public readonly Line Foot;
            public readonly float Shorter;

            public Leg(IIsland island, Point a, Point b, Point next)
            {
                Road = new Line(a,b);
                // On foot a party can turn across the inside of the bend.
                // Keep both ends on the adjoining legs, within one loaded
                // turning diameter. Parallel legs offer no saving.
                Point approach = b-a, leave = next-b;
                float reach = Min(2*Rules.FreightRadius,.5f*Min(approach.Length,leave.Length));
                if (reach <= .25f) return;
                Point entry = b-approach.Unit*reach, exit = b+leave.Unit*reach;
                float across = entry.Distance(exit), saving = 2*reach-across;
                if (saving <= .04f || across < .25f) return;

                // Only count the shortcut where the surveyed tread supports
                // it. A stream or steep inner bank can cancel even a large
                // saving. Sample at the same quarter metres as the walk.
                int count = (int)Ceiling(across*4);
                float prior = 0, rise = 0;
                for (int i = 0; i <= count; i++)
                {
                    var soil = island.Sample(entry+(exit-entry)*(i/(float)count));
                    if (soil.Depth > .01f || soil.Wear <= 0) return;
                    if (i > 0) rise = Max(rise,Abs(soil.Y-prior));
                    prior = soil.Y;
                }
                Shorter = Rules.Ease(saving/.52f)*Rules.Ease((.68f-rise*count/across)/.35f);
                Foot = new Line(entry,exit);
            }
        }

        static long Key(int x, int z) => ((long)z << 32) | unchecked((uint)x * 397u);
        static int Cell(float x) => (int)Floor(x/Tile);

        RoadBed(IIsland island)
        {
            seed = island.Seed;
            landing = island.EntranceLanding();
            var road = island.Road;
            alignment = new (Line,Point,Point)[System.Math.Max(0,road.Count-1)];
            bounds = new (Point,Point)[(alignment.Length+Run-1)/Run];
            bool country = false;
            for (int i = 1; i < road.Count; i++)
            {
                Point a = road[i-1], b = road[i];
                country |= a.Equals(island.Port.Exit);
                var leg = new Leg(island,a,b,country && i+1 < road.Count ? road[i+1] : b);
                var low = new Point(Min(a.X,b.X),Min(a.Z,b.Z));
                var high = new Point(Max(a.X,b.X),Max(a.Z,b.Z));
                alignment[i-1] = (leg.Road,low,high);
                int r = (i-1)/Run;
                if ((i-1)%Run == 0) bounds[r] = (low,high);
                else
                {
                    var (lo,hi) = bounds[r];
                    bounds[r] = (new Point(Min(lo.X,low.X),Min(lo.Z,low.Z)),
                                 new Point(Max(hi.X,high.X),Max(hi.Z,high.Z)));
                }
                for (int z = Cell(low.Z-Shoulder); z <= Cell(high.Z+Shoulder); z++)
                for (int x = Cell(low.X-Shoulder); x <= Cell(high.X+Shoulder); x++)
                {
                    // A long diagonal crosses few of the tiles in its bounds.
                    const float reach = Shoulder + .708f*Tile;
                    if (leg.Road.Distance2(new Point((x+.5f)*Tile,(z+.5f)*Tile)) > reach*reach) continue;
                    long key = Key(x,z);
                    if (!tiles.TryGetValue(key,out var bucket)) tiles[key] = bucket = new List<Leg>();
                    bucket.Add(leg);
                }
            }
        }

        // Unsigned metres from the alignment. A foot crossing the turn
        // never moves the alignment used for trees or rocks.
        public float Lane(Point p, out float corner)
        {
            corner = 0;
            if (!tiles.TryGetValue(Key(Cell(p.X),Cell(p.Z)),out var bucket)) return Shoulder;
            float lane = Shoulder*Shoulder;
            foreach (var leg in bucket)
            {
                lane = Min(lane,leg.Road.Distance2(p));
                if (leg.Shorter <= 0) continue;
                float step = leg.Foot.Distance2(p);
                if (step < .55f*.55f) corner = Max(corner,leg.Shorter*Rules.Ease((.55f-Sqrt(step))/.42f));
            }
            return Sqrt(lane);
        }

        // Resolve the broad chart footprint into the paired wheel contacts
        // and the less travelled crown. The iron bands stray a few hands
        // either way. Damp soil takes a deeper print. Exposed margins and
        // stretches between the wheels heal in irregular, continuous patches.
        public float Pressure(Point p, in Surface ground, float lane, float corner)
        {
            float load = ground.Wear;
            float prior = Rules.Ease(load*1.07f), foot = Passage(p);
            if (load <= 0 || lane >= Span) return Max(prior, foot);
            float clump = .64f*GroundFacts.Colony(seed,p,.32f)+.36f*GroundFacts.Colony(seed,p,1.07f);
            float open = Rules.Clamp(.20f+.30f*ground.Moisture+1.06f*(clump-.5f),.07f,.81f);
            float wheel = Rules.Ease((Band-Abs(lane-RunPlan.AxleHalf))/Fringe);
            float press = Max(open,Max(corner, wheel*(1.17f+.24f*ground.Moisture)));
            float tread = Min(1,load*press);
            return Max(foot, prior+(tread-prior)*Rules.Ease((Span-lane)/.57f));
        }
    }
}
