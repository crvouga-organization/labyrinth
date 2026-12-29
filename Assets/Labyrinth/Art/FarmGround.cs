using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // The pasture also leaves a mark on fallow ground. Include a metre
    // around each station for the .66 m bite and rounding at the edge.
    // The chart supplies the same stations for soil and standing grass.
    public readonly struct GrazingArea
    {
        readonly IIsland island;
        readonly float west, east, south, north;

        public GrazingArea(IIsland island)
        {
            this.island = island;
            west = south = float.PositiveInfinity;
            east = north = float.NegativeInfinity;
            if (!(island is ISettlement town)) return;
            foreach (var p in town.Grazing)
            {
                west = Min(west, p.X - 1);
                east = Max(east, p.X + 1);
                south = Min(south, p.Z - 1);
                north = Max(north, p.Z + 1);
            }
        }

        public bool Browsed(Point p) =>
            p.X >= west && p.X <= east && p.Z >= south && p.Z <= north &&
            Farmstead.Browsed(island, p, 0);
    }

    internal sealed partial class Workshop
    {
        GrazingArea grazing;

        void FitFarmBeds(System.Action<Point,Point> bed)
        {
            Farm f = island.Farm;
            if (f.Outward.Squared == 0) return;
            Point d = (f.Far-f.Gate)*.5f;
            // Half-metre ground triangles follow the lifted hurdle, the
            // furrows and the four individual feet, also on older charts.
            Point width = d.Unit.Right*Farmstead.Verge;
            bed(f.Gate+d,new Point(Abs(d.X)+Abs(width.X)+.6f,Abs(d.Z)+Abs(width.Z)+.6f));
            bed(f.Shelter,new Point(2.55f,2.55f));
            if (island is ISettlement town)
                foreach (var site in town.Grazing) bed(site,new Point(.66f,.66f));
        }

        // Colour the actual terrain, so the worked area meets the paths
        // and wet banks on their own triangles. Wheel and boot wear still
        // have the last word in GroundCorner.
        void FarmSoil(Point p, Surface s, ref int colour)
        {
            Farm f = island.Farm;
            if (f.Outward.Squared == 0) return;
            if (!Farmstead.Cultivated(f,p,.48f))
            {
                if (Farmstead.Browsed(island,p,0))
                    colour = Mix(colour,Mix(0x9e9650,0x59743b,s.Moisture),.47f*(1-s.Wear));
                return;
            }
            Point d = p-f.Shelter;
            float cover = Min(Farmstead.Gable-Abs(d.Dot(f.Outward)),Farmstead.Eave-Abs(d.Dot(f.Outward.Right)));
            float wet = .62f*s.Moisture+.38f*s.Flood;
            if (cover > -.36f)
            {
                int floor = Mix(0xb6905f,0x60412c,wet);
                colour = Mix(colour,floor,Rules.Ease((cover+.36f)*1.56f));
                return;
            }
            Point row = f.Far-f.Near;
            float length = row.Length;
            if (length < .01f) return;
            Point n = row*(1/length);
            float along = (p-f.Near).Dot(n), offset = Abs((p-f.Near).Dot(n.Right));
            float border = Rules.Ease((Farmstead.Verge-offset)*2);
            float strip = Rules.Ease(Min(along+.42f,length+.38f-along)*1.83f);
            float lane = Rules.Ease((Farmstead.Lane+.45f-offset)*1.7f);
            float gateway = Rules.Ease(2.25f-p.Distance(f.Gate));
            int soil = Mix(0x95653e,0x422920,wet*.69f+s.Fertility*.4f);
            int crust = Mix(0xc39865,0x775638,wet);
            // The last tillage and the surveyed traffic are still in the
            // ground after vacancy. The next shoots belong to regrowth.
            colour = Mix(colour,soil,strip*border*.87f);
            colour = Mix(colour,crust,Max(lane,gateway)*Rules.Ease(length+.49f-along)*.86f);
        }
    }
}
