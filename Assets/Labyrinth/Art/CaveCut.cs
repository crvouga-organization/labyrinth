using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Only the few cells meeting a surveyed void are split. The upper
        // surface remains in the terrain face index for root fitting. The
        // underside and jambs join the stone batch after the bed is packed.
        sealed class CaveCut : ICaveMesh
        {
            readonly Workshop art;
            readonly Dictionary<int,List<Cavern>> patches = new Dictionary<int,List<Cavern>>();
            readonly List<Vertex> lining = new List<Vertex>();
            List<Cavern> active;

            internal CaveCut(Workshop art) => this.art = art;

            internal void Register(Cavern cave, float[] x, float[] z, System.Action<Point,Point> bed)
            {
                float span = (cave.Apron+cave.Depth)*.5f;
                Point center = cave.Rear-cave.Inward*span;
                Point half = new Point(Abs(cave.Inward.X),Abs(cave.Inward.Z));
                half = half*span+new Point(half.Z,half.X)*cave.Radius;
                bed(center,half);
                int west = Cell(x,center.X-half.X), east = Cell(x,center.X+half.X);
                int south = Cell(z,center.Z-half.Z), north = Cell(z,center.Z+half.Z);
                for (int j = south; j <= north; j++)
                for (int i = west; i <= east; i++)
                {
                    if (i < 1 || i+2 >= x.Length || j < 1 || j+2 >= z.Length) continue;
                    int k = j*x.Length+i;
                    if (!patches.TryGetValue(k,out var row)) patches.Add(k,row = new List<Cavern>());
                    row.Add(cave);
                }
            }

            internal bool Select(int cell) => patches.TryGetValue(cell,out active);
            int first, second, third, index;
            static Point Plan(Vertex v) => new Point(v.X,v.Z);

            internal void Split(int a, int b, int c, int start = 0)
            {
                if (start == active.Count) { art.GroundFace(a,b,c); return; }
                first = a; second = b; third = c; index = start;
                Vertex u = art.vertices[a], v = art.vertices[b], w = art.vertices[c];
                active[start].Cut(Plan(u),u.Y,Plan(v),v.Y,Plan(w),w.Y,this);
            }

            int Bank(CavePoint p)
            {
                if (p.U == 0 && p.V == 0) return first;
                if (p.U == 1 && p.V == 0) return second;
                if (p.U == 0 && p.V == 1) return third;
                V pos = At(p.At,p.Y);
                float weight = p.U+p.V;
                Vertex bc = new Vertex(art.vertices[second],art.vertices[third],p.V/weight,pos);
                art.vertices.Add(new Vertex(art.vertices[first],bc,weight,pos));
                return art.vertices.Count-1;
            }

            public void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c)
            {
                if (kind == CaveFace.Bank)
                {
                    var state = (first,second,third,index);
                    Split(Bank(a),Bank(b),Bank(c),index+1);
                    (first,second,third,index) = state;
                    return;
                }
                Cavern cave = active[index];
                V u = At(a.At,a.Y), v = At(b.At,b.Y), w = At(c.At,c.Y);
                if (kind == CaveFace.Approach)
                {
                    int Floor(V here) => art.Add(here,Y,Pigment(cave,here),Earth);
                    art.Face(Floor(u),Floor(v),Floor(w));
                }
                else Lining(cave,u,v,w);
            }

            static int Pigment(Cavern cave, V p)
            {
                Point pos = new Point(p.X,p.Z);
                float sheltered = Rules.Ease((cave.Along(pos)+.26f*cave.Apron)/cave.Depth);
                float wet = Rules.Ease(1-(p.Y-cave.Floor)*1.85f);
                float calcium = .5f+.5f*Cos(9.2f*p.Y+.14f*p.X-.31f*p.Z);
                return Tint(Mix(0x8e806d,0x686b60,wet),(.97f+.077f*calcium)*(1-.72f*sheltered));
            }

            void Lining(Cavern cave, V a, V b, V c)
            {
                V n = V.Cross(b-a,c-a);
                if (n.LengthSquared() < 1e-14f) return;
                n = V.Normalize(n);
                lining.Add(new Vertex(a,n,Pigment(cave,a),Matte));
                lining.Add(new Vertex(b,n,Pigment(cave,b),Matte));
                lining.Add(new Vertex(c,n,Pigment(cave,c),Matte));
            }

            internal void Finish()
            {
                foreach (Vertex v in lining)
                {
                    art.indices.Add(art.vertices.Count);
                    art.vertices.Add(v);
                }
            }
        }

        CaveCut hollows;
        void SurveyHollows(float[] x, float[] z, System.Action<Point,Point> bed)
        {
            hollows = null;
            if (!(island is ILayeredIsland layers) || layers.Atlas?.Land == null) return;
            var sites = layers.Atlas.Land.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if ((site.Kind == Feature.Boulder || site.Kind == Feature.Outcrop) && layers.Atlas.Exposed(i))
                {
                    float r = site.Radius+.13f;
                    bed(layers.Frame.ToWorld(site.At),new Point(r,r));
                }
                if (site.Kind != Feature.Cavern) continue;
                hollows ??= new CaveCut(this);
                hollows.Register(new Cavern(site,layers.Frame),x,z,bed);
            }
        }
    }
}
