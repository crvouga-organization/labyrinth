using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // Keep the whole opening and the approaches the town has already
    // paid for. A light hurdle can stay tied open along a quiet flank.
    // Where both flanks carry traffic, lift it out and lay it down flat.
    public sealed class FieldMargin
    {
        public static readonly Point Half = new Point(.063f,1.042f);
        public const float Socket = .98f, DoorRoom = 1.33f;
        public readonly Point Row, Center;
        public readonly float Top, Bottom, Inset;
        public readonly bool Raised, LaidDown;
        public readonly Point Rest, RestAxis;
        public Point Bounds => new Point(Abs(Row.X)*Half.Z+Abs(Row.Z)*Half.X,
                                         Abs(Row.Z)*Half.Z+Abs(Row.X)*Half.X);
        readonly List<(Point From, Point To, float Half)> cuts = new List<(Point,Point,float)>();

        internal FieldMargin(IIsland map)
        {
            Farm f = map.Farm;
            Row = (f.Far-f.Near).Unit;
            Point centre = (f.Gate+f.Far)*.5f;
            float limit = f.Gate.Distance(centre)+5;
            void Cut(Point a, Point b, float half)
            {
                if (Distance(centre,a,b) < limit+half) cuts.Add((a,b,half));
            }
            for (int i = 1; i < map.Road.Count; i++) Cut(map.Road[i-1],map.Road[i],1.28f);
            foreach (var stem in map.Trees) Cut(stem.At,stem.At,.045f*stem.Height+.16f);
            foreach (var rock in IslandRelief.For(map).Rocks)
                Cut(rock.Center,rock.Center,rock.Radius*1.42f);
            foreach (var plot in map.Plots)
            {
                Block wall = plot.Walls;
                Cut(wall.Center,wall.Center,wall.Half.Length+.27f);
                Cut(plot.Door,plot.Door,DoorRoom);
            }
            Cut(f.Shelter,f.Drink,1.12f);
            Cut(f.Shelter,f.Shelter,3.10f);
            Cut(f.Gate,f.Pasture,.54f);
            Cut(f.Gate,f.Shelter,.54f);
            Cut(f.Gate,f.Drink,.54f);
            Cut(f.Gate,f.Near,.54f);
            if (map is ISettlement town)
            {
                foreach (var graze in town.Grazing) Cut(graze,graze,.67f);
                Cut(town.FarmTrailhead,f.Gate,.54f);
            }
            // No new standing gate on old charts without measured walks.
            var sites = (map as ILayeredIsland)?.Atlas?.Town?.Sites;
            if (Row.Squared < .99f) return;
            Point previous = default;
            int plotId = -1;
            if (sites != null)
                foreach (var site in sites)
                {
                    if (site.Kind != Feature.Trail || site.Why != Cause.Occupation) continue;
                    Point at = map.Frame.ToWorld(site.At);
                    if (plotId == site.Subtype) Cut(previous,at,site.Radius);
                    previous = at;
                    plotId = site.Subtype;
                }
            float best = float.PositiveInfinity;
            float lead = f.Gate.Distance(f.Near);
            for (int side = -1; plotId >= 0 && side <= 1; side += 2)
            for (int step = 0; step <= 4; step++)
            {
                float inset = step*.25f*Max(0,Min(lead-2*Socket,1.12f));
                Point p = f.Gate+Row.Right*(Socket*side)+Row*(Socket+inset);
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                float score = inset;
                // Test along both posts and the whole frame, retaining a
                // spare half sample at each end of a moving shoulder.
                for (int j = -6; j <= 6; j++)
                {
                    Point at = p+Row*(j*(Half.Z/6));
                    Surface soil = map.Sample(at);
                    if (soil.Depth > 0 || soil.Wear > .72f || !Free(at,.29f))
                    {
                        score = float.PositiveInfinity;
                        break;
                    }
                    low = Min(low,soil.Y); high = Max(high,soil.Y);
                    score += soil.Wear+soil.Flood*.08f;
                }
                if (low > high || high-low > .21f) continue;
                score += (high-low)*2;
                if (score >= best) continue;
                best = score;
                Raised = true;
                Inset = inset;
                Center = p;
                Bottom = low-.10f;
                Top = high+.91f;
            }
            if (Raised)
            {
                Cut(Center-Row*Half.Z,Center+Row*Half.Z,Half.X);
                return;
            }

            // Try the headland first. If both shoulders carry traffic,
            // reserve one dry stretch of the grassed border instead.
            for (int pass = 0; pass < 2 && !LaidDown; pass++)
            for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k < (pass == 0 ? 8 : 18); k++)
            {
                bool across = pass == 0 && k >= 4;
                Point rail = across ? Row.Right : Row;
                float back = across ? .55f+(lead-1.1f)*(k-4)/3 : lead*.5f;
                float x = across ? 2.17f : 1.39f+.5f*k;
                if (pass == 1)
                {
                    x = Farmstead.Verge-.55f;
                    back = lead+1.04f+k*(f.Near.Distance(f.Far)-2.08f)/17;
                }
                Point p = f.Gate+Row*back+Row.Right*(x*side);
                float score = .08f*back, y = map.Sample(p).Y;
                for (int j = -4; j <= 4 && score < best; j++)
                for (int i = -2; i <= 2 && score < best; i++)
                {
                    Point at = p+rail*(.245f*j)+rail.Right*(.22f*i);
                    Surface soil = map.Sample(at);
                    if (soil.Depth > 0 || !Free(at,.19f) || soil.Wear > .5f)
                        score = float.PositiveInfinity;
                    else score += soil.Wear+soil.Flood+Abs(soil.Y-y);
                }
                if (score >= best) continue;
                best = score;
                Rest = p;
                RestAxis = rail;
                LaidDown = true;
            }
            if (LaidDown) Cut(Rest-RestAxis*1.02f,Rest+RestAxis*1.02f,.48f);
        }

        static float Distance(Point p, Point a, Point b)
        {
            Point d = b-a;
            float t = Rules.Clamp((p-a).Dot(d)/Max(.0001f,d.Squared),0,1);
            return ((p-a)-d*t).Length;
        }

        public bool Free(Point p, float radius)
        {
            foreach (var path in cuts)
                if (Distance(p,path.From,path.To) < radius+path.Half) return false;
            return true;
        }

        public bool Blocks(Point a, float ay, Point b, float by, float pad, float height)
        {
            if (!Raised || Min(ay,by) >= Top || Max(ay,by)+height < Bottom) return false;
            float reach = Half.Z+Half.X+1.42f*pad;
            if (Min(a.X,b.X) > Center.X+reach || Max(a.X,b.X) < Center.X-reach ||
                Min(a.Z,b.Z) > Center.Z+reach || Max(a.Z,b.Z) < Center.Z-reach) return false;
            Point p = a-Center, q = b-Center;
            float low = 0, high = 1;
            return Farmstead.Clip(p.Dot(Row),q.Dot(Row),-Half.Z-pad,Half.Z+pad,ref low,ref high) &&
                   Farmstead.Clip(p.Dot(Row.Right),q.Dot(Row.Right),-Half.X-pad,Half.X+pad,ref low,ref high) &&
                   Farmstead.Clip(ay,by,Bottom-height,Top,ref low,ref high);
        }
    }
}
