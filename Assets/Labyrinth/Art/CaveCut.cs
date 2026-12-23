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
                half += new Point(1.75f,1.75f);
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
                art.vertices.Add(Interpolate(p));
                return art.vertices.Count-1;
            }

            Vertex Interpolate(CavePoint p)
            {
                if (p.U == 0 && p.V == 0) return art.vertices[first];
                V pos = At(p.At,p.Y);
                float weight = p.U+p.V;
                Vertex bc = new Vertex(art.vertices[second],art.vertices[third],p.V/weight,pos);
                return new Vertex(art.vertices[first],bc,weight,pos);
            }

            readonly HashSet<int> stained = new HashSet<int>();
            readonly List<(int vertex, Vertex colour)> weather = new List<(int,Vertex)>();

            internal void Stain()
            {
                // Apply once the bank cuts have finished interpolating the
                // original corners. A diagonal must not stain its neighbour.
                foreach (var item in weather) art.vertices[item.vertex] = item.colour;
            }

            // Lay the rock bare round the opening, on the actual clipped
            // bank. The band follows its distances to the wall and roof.
            // One shared corner is bared at most once.
            int Rim(CavePoint p)
            {
                int id = Bank(p);
                if (!stained.Add(id)) return id;
                Cavern cave = active[index];
                float z = cave.Along(p.At), x = cave.Across(p.At);
                float beyond = Max(0,Max(-cave.Apron-z,z-cave.Depth));
                float side = Max(0,Abs(x)-cave.Reach(z,x>0));
                float cover = Max(0,p.Y-cave.Roof(p.At));
                float joint = cave.Bedded ? Band(cave,p.At,p.Y) : 0;
                float crest = cave.Bedded ? -.15f+.24f*joint : .11f*Sin(4.31f*z-6.8f*x)+.1f*Cos(13.7f*p.Y+2.7f*x);
                float distance = Sqrt(side*side+cover*cover+beyond*beyond);
                float edge = Rules.Ease(.92f-.78f*distance+crest);
                if (cave.Jointed) edge *= Rules.Ease((z+.22f*cave.Apron)/cave.Radius);
                if (edge <= 0) return id;
                float vein = cave.Bedded ? joint : Cos(12.7f*(p.Y+.093f*x-.111f*z)+.37f*crest);
                var v = art.vertices[id];
                V where = new V(v.X,v.Y,v.Z);
                // The bank is bare on an uncut face and follows its bearing.
                // Turning the normal toward the opening can switch the
                // rock projection partway across the same triangle.
                var n = new V(v.NX,v.NY,v.NZ);
                if (!cave.Bedded)
                {
                    float turn = x < 0 ? 1 : -1;
                    Point up = cave.Inward.Right*(turn*(.47f+.12f*vein))-cave.Inward*.18f;
                    n = V.Normalize(n+At(up,Max(-v.NY*.43f,.16f*vein))*edge);
                }
                // The turf ends in thin tufts before the opening.
                weather.Add((id,new Vertex(where,n,Untilled(v,Max(v.R,.3f),1,edge),Earth)));
                return id;
            }

            public void Face(CaveFace kind, CavePoint a, CavePoint b, CavePoint c)
            {
                if (kind == CaveFace.Bank)
                {
                    var state = (first,second,third,index);
                    Split(Rim(a),Rim(b),Rim(c),index+1);
                    (first,second,third,index) = state;
                    return;
                }
                Cavern cave = active[index];
                V u = At(a.At,a.Y), v = At(b.At,b.Y), w = At(c.At,c.Y);
                if (kind == CaveFace.Approach)
                {
                    // Keep the uncut bank's facts at the exposed lip and
                    // shoulders. Follow the actual inclined apron into the
                    // opening, where feet and water have scoured the floor.
                    V up = V.Normalize(V.Cross(v-u,w-u));
                    int Floor(CavePoint p, V here)
                    {
                        // Trodden earth and gravel. It goes on under the roof.
                        const float worn = .72f, bare = .3f;
                        if (!cave.Jointed) return art.Add(here,Y,Facts(worn,bare,0),Earth);
                        float x = cave.Across(p.At), z = cave.Along(p.At);
                        float inset = cave.Reach(z,x>0)-Abs(x);
                        float cut = Rules.Ease((z+cave.Apron)/(cave.Depth*.57f));
                        cut *= Rules.Ease(inset*1.8f+.48f*cut);
                        Vertex bank = Interpolate(p);
                        if (cave.Bedded)
                        {
                            // Keep to the open ground where the cut reaches
                            // the slope, even on a dry sill.
                            float y = art.vertices[first].Y*(1-p.U-p.V)+
                                      art.vertices[second].Y*p.U+art.vertices[third].Y*p.V;
                            float recess = Rules.Ease(2.75f*(y-p.Y)+.06f);
                            cut *= recess;
                        }
                        V slope = new V(bank.NX,bank.NY,bank.NZ);
                        V smooth = V.Normalize(V.Lerp(slope,up,Rules.Ease(1.53f*cut)));
                        if (V.Dot(smooth,up) < .05f) smooth = up;
                        return art.Add(here,smooth,Untilled(bank,worn,bare,cut),Earth);
                    }
                    art.Face(Floor(a,u),Floor(b,v),Floor(c,w));
                }
                else if (kind == CaveFace.Wall && cave.Jointed &&
                         Max(cave.Along(a.At),Max(cave.Along(b.At),cave.Along(c.At))) < .0002f)
                {
                    // Outside the lintel the last few centimetres of cut
                    // run through soil. Continue the bank across that edge.
                    V normal = V.Normalize(V.Cross(v-u,w-u));
                    void Shoulder(CavePoint p, V at)
                    {
                        Vertex bank = Interpolate(p);
                        int loam = Mix(0x99744b,0x453329,art.island.Sample(p.At).Moisture);
                        V bankUp = new V(bank.NX,bank.NY,bank.NZ);
                        V n = V.Normalize(cave.Bedded ? normal+bankUp*.29f : bankUp+normal*.62f);
                        if (V.Dot(n,normal) <= .01f) n = normal;
                        lining.Add(new Vertex(at,n,Tint(loam,.87f),Soil));
                    }
                    Shoulder(a,u); Shoulder(b,v); Shoulder(c,w);
                }
                else if (kind == CaveFace.Wall) Fractures(cave,u,v,w);
                else if (kind == CaveFace.Floor)
                {
                    // The same earth as before the opening, or it would end
                    // under the lintel like a carpet. It lies in the stone's
                    // mesh: the ground has one surface here, over the roof.
                    // Measured in a picture, this grey comes out as that earth.
                    V up = V.Normalize(V.Cross(v-u,w-u));
                    void Earthen(V at)
                    {
                        var here = new Point(at.X,at.Z);
                        float z = cave.Along(here), x = cave.Across(here);
                        float dark = .45f*Rules.Ease(z/cave.Depth)+.25f*Rules.Ease(1-2.3f*Max(0,cave.Reach(z,x>0)-Abs(x)));
                        lining.Add(new Vertex(at,up,Tint(0x9b9794,1-dark),Soil));
                    }
                    Earthen(u); Earthen(v); Earthen(w);
                }
                else Lining(cave,u,v,w);
            }

            // Thin soluble contacts interrupt the massive beds.
            // Locate the same seam around the rim, along the walls
            // and where the dipping bed crosses the worn floor.
            static float Band(Cavern cave, Point p, float y)
            {
                float h = cave.LayerHeight(p,y)/cave.LayerDepth;
                return Rules.Ease(1 - 4.65f * Abs(h - Round(h)));
            }

            static int Limestone(Cavern cave, V p)
            {
                Point at = new Point(p.X,p.Z);
                float x = cave.Across(at), z = cave.Along(at);
                float rise = p.Y - cave.FloorAt(at);
                float gap = Max(0,cave.Reach(z,x>0)-Abs(x));
                float depth = Rules.Ease(z / (.88f*cave.Depth));
                float wet = Rules.Ease(.53f + .83f*cave.Dissolution - 1.88f*rise);
                float joint = Band(cave,at,p.Y);
                float seam = .24f + .39f*cave.Dissolution;
                int stone = Mix(Mineral(Lithology.Limestone),0x95724d,joint*seam);
                stone = Mix(stone,0x484d41,.44f*wet+.17f*joint);
                float dark = Rules.Ease(1-2.3f*(gap + Max(0,rise)));
                return Tint(stone,(1.22f-.59f*depth-.07f*joint)*(1-.43f*dark-.12f*wet));
            }

            static int Pigment(Cavern cave, V p)
            {
                if (cave.Bedded) return Limestone(cave,p);
                Point pos = new Point(p.X,p.Z);
                float x = cave.Across(pos), z = cave.Along(pos), y = p.Y-cave.Floor;
                float shoulder = Cos(3.8f*z+.7f*x) + .48f*Cos(6.5f*x-.54f*z);
                float seam = y+.089f*x-.113f*z+.047f*shoulder;
                float mineral = .5f+.5f*Cos(16.8f*seam);
                float stain = Rules.Ease(1.9f*(.45f-y+.26f*shoulder));
                float exposure = Rules.Ease((z+.22f*cave.Apron+.23f*shoulder)/cave.Depth);
                float fluvial = Rules.Ease(.52f+.21f*Cos(5.75f*z+.23f*y)+.33f*shoulder);
                int stone = Mix(0x988a71,0x726959,mineral);
                stone = Mix(stone,0x43514b,.33f*fluvial+.47f*stain);
                float corner = Max(0,Abs(x)-cave.Reach(z,x>0)+.25f);
                float occlusion = .47f*Rules.Ease(1.65f*(corner*2.2f-y));
                return Tint(stone,(1.24f-.31f*fluvial)*(1-.48f*exposure)*(1-occlusion));
            }

            // Split coplanar faces at bedding contacts. The dark, wet
            // edge and the bright facet above it are cuts in the surface
            // itself so there is no floating shell or depth fighting.
            readonly V[] bankA = new V[6], bankB = new V[6], band = new V[6];
            static readonly float[] layers = { .17f, .59f, .71f, 1.13f, 1.67f, 1.86f, 2.37f };
            static float Course(Cavern cave, V p)
            {
                Point at = new Point(p.X,p.Z);
                if (cave.Bedded) return cave.LayerHeight(at,p.Y);
                return p.Y-cave.Floor+.079f*cave.Across(at)-.126f*cave.Along(at);
            }
            // Clip one band at a time. Both pieces reuse exactly the
            // same corner. Visiting a common edge from opposite directions
            // still starts the interpolation at the lower elevation.
            void Fractures(Cavern cave, V a, V b, V c)
            {
                V[] stock = bankA, next = bankB;
                stock[0] = a; stock[1] = b; stock[2] = c;
                int count = 3;
                float prev = -1024, gauge = .8f+.16f*cave.Radius;
                float first = 0;
                int levels = layers.Length;
                if (cave.Bedded)
                {
                    gauge = cave.LayerDepth;
                    float lo = Min(Course(cave,a),Min(Course(cave,b),Course(cave,c)));
                    float hi = Max(Course(cave,a),Max(Course(cave,b),Course(cave,c)));
                    first = Floor(lo/gauge);
                    levels = 2*(1+(int)(Ceiling(hi/gauge)-first));
                }
                for (int i = 0; i <= levels; i++)
                {
                    float stop = i == levels ? 1024 : cave.Bedded ?
                        (first+i/2+(i%2 == 0 ? -.074f : .074f))*gauge : layers[i]*gauge;
                    int kept = 0, used = 0;
                    V p = stock[count-1];
                    float prior = Course(cave,p)-stop;
                    for (int j = 0; j < count; j++)
                    {
                        V q = stock[j];
                        float h = Course(cave,q)-stop;
                        if ((prior < 0 && h > 0) || (prior > 0 && h < 0))
                        {
                            V cut = prior < 0 ? V.Lerp(p,q,prior/(prior-h)) : V.Lerp(q,p,h/(h-prior));
                            band[used++] = next[kept++] = cut;
                        }
                        if (h <= 0) band[used++] = q;
                        if (h >= 0) next[kept++] = q;
                        p = q;
                        prior = h;
                    }
                    for (int k = 2; k < used; k++) Lining(cave,band[0],band[k-1],band[k],prev,stop);
                    if (kept < 3) break;
                    count = kept;
                    (stock,next) = (next,stock);
                    prev = stop;
                }
            }

            void Lining(Cavern cave, V a, V b, V c, float low = -10, float high = 10)
            {
                V n = V.Cross(b-a,c-a);
                if (n.LengthSquared() < 1e-14f) return;
                n = V.Normalize(n);
                void Corner(V p)
                {
                    var at = new Point(p.X,p.Z);
                    float x = cave.Across(at), z = cave.Along(at), y = p.Y-cave.Floor;
                    if (cave.Bedded)
                    {
                        float h = Course(cave,p);
                        float cut = Rules.Ease(1-20f*(high-h))-Rules.Ease(1-20f*(h-low));
                        var face = V.Normalize(n + (Y-n*n.Y)*(.13f*cut));
                        int rock = Tint(Pigment(cave,p),1+.075f*cut);
                        lining.Add(new Vertex(p,face,rock,Abs(n.Y)<.6f ? Slate : Matte));
                        return;
                    }
                    float phase = 4.83f*z-3.1f*x+.44f*y;
                    float fold = 8.7f*y+.59f*x-1.05f*z;
                    V crease = At(cave.Inward*(.29f*Cos(phase)+.11f*Sin(fold)),
                                  .37f*Cos(fold)+.12f*Cos(phase*2));
                    float layer = Course(cave,p);
                    float bottom = Rules.Ease(1-18f*(layer-low)), top = Rules.Ease(1-25f*(high-layer));
                    float joint = Rules.Ease(.43f+.63f*Cos(phase+fold*.56f)+.23f*Sin(5*x+9*z));
                    V up = V.Normalize(n+crease+Y*(top-bottom)*.23f*joint);
                    int tint = Tint(Pigment(cave,p),1+joint*(.076f*top-.17f*bottom));
                    lining.Add(new Vertex(p,up,tint,Matte));
                }
                Corner(a); Corner(b); Corner(c);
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
                var cut = new Cavern(site,layers.Frame,layers.Atlas.Land,layers.Atlas.JointedRock,layers.Atlas.BeddedRock);
                hollows.Register(cut,x,z,bed);
            }
        }
    }
}
