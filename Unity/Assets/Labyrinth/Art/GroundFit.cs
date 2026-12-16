using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // In the outer survey a long triangle can miss a standing tree by metres.
        // Revisit coarse cells under surviving stems and the old thresholds.
        // Neighbouring fans share exactly the new edge samples. Nothing is moved.
        void FitGround(float[] x, float[] z, float[] depth)
        {
            int stride = x.Length;
            var fine = new bool[depth.Length];
            static int Cell(float[] coords, float at)
            {
                int k = System.Array.BinarySearch(coords,at);
                return k < 0 ? ~k-1 : k;
            }
            void Fit(Point p)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                if (i < 1 || j < 1 || i+2 >= stride || j+2 >= z.Length) return;
                int a = j*stride+i;
                float w = x[i+1]-x[i], h = z[j+1]-z[j];
                if (Max(w,h) > 2) fine[a] = true;
            }
            foreach (var stem in island.Trees) Fit(stem.At);
            var works = island.Works;
            foreach (Portal gate in new[] { works.Entrance, works.Lock, works.Shortcut, works.Sluice })
            {
                if (gate.HalfWidth <= 0) continue;
                Fit(gate.Center);
                foreach (int side in Sides)
                {
                    Fit(gate.Along(3*side));
                    Fit(gate.Center+gate.Outward.Right*(side*gate.HalfWidth));
                }
            }

            var added = new Dictionary<Point,int>();
            int Extra(float px, float pz)
            {
                Point point = new Point(px,pz);
                if (added.TryGetValue(point,out int id)) return id;
                Point east = new Point(1,0), north = new Point(0,1);
                V up = V.Normalize(new V(island.Sample(point-east).Y-island.Sample(point+east).Y,2,
                                         island.Sample(point-north).Y-island.Sample(point+north).Y));
                var s = island.Sample(point);
                id = Add(At(point,s.Y),up,Soil(s,point,up,0,.5f),Matte);
                added.Add(point,id);
                return id;
            }

            for (int j = 1; j+2 < z.Length; j++)
            for (int i = 1; i+2 < stride; i++)
            {
                int a = j*stride+i, b = a+stride, c = b+1, d = a+1;
                float w = x[i+1]-x[i], h = z[j+1]-z[j];
                int nx = System.Math.Clamp((int)(w*.5f),1,32), nz = System.Math.Clamp((int)(h*.5f),1,32);
                bool left = fine[a-1] && nz > 1, right = fine[d] && nz > 1;
                bool south = fine[a-stride] && nx > 1, north = fine[b] && nx > 1;
                if (!fine[a] && !left && !right && !south && !north)
                {
                    if (depth[a] > 3 && depth[b] > 3 && depth[c] > 3 && depth[d] > 3) continue;
                    GroundFace(a,b,c); GroundFace(a,c,d);
                    continue;
                }
                int AtGrid(int k, int l)
                {
                    if (k == 0 && l == 0) return a;
                    if (k == 0 && l == nz) return b;
                    if (k == nx && l == nz) return c;
                    if (k == nx && l == 0) return d;
                    return Extra(x[i]+k*w/nx,z[j]+l*h/nz);
                }
                if (fine[a])
                {
                    for (int row = 0; row < nz; row++)
                    for (int col = 0; col < nx; col++)
                    {
                        int lo = AtGrid(col,row), hi = AtGrid(col+1,row+1);
                        GroundFace(lo,AtGrid(col,row+1),hi);
                        GroundFace(lo,hi,AtGrid(col+1,row));
                    }
                    continue;
                }
                int center = Extra(x[i]+w*.5f,z[j]+h*.5f);
                int previous = a;
                void Edge(int next)
                {
                    GroundFace(previous,next,center);
                    previous = next;
                }
                if (left) for (int k = 1; k < nz; k++) Edge(AtGrid(0,k));
                Edge(b);
                if (north) for (int k = 1; k < nx; k++) Edge(AtGrid(k,nz));
                Edge(c);
                if (right) for (int k = nz-1; k > 0; k--) Edge(AtGrid(nx,k));
                Edge(d);
                if (south) for (int k = nx-1; k > 0; k--) Edge(AtGrid(k,0));
                Edge(a);
            }
            SeatTimber();
            KeepNormalsAboveRidges();
        }

        // At a steep rim a centred slope can point into one of the adjacent
        // faces. Limit only the horizontal tilt until every face sees daylight.
        void KeepNormalsAboveRidges()
        {
            static V Position(Vertex v) => new V(v.X,v.Y,v.Z);
            void Limit(int index, V face)
            {
                var v = vertices[index];
                float across = v.NX*face.X+v.NZ*face.Z;
                float rise = v.NY*face.Y;
                if (across+rise >= 0) return;
                float ratio = -.97f*rise/across;
                V n = V.Normalize(new V(v.NX*ratio,v.NY,v.NZ*ratio));
                vertices[index] = new Vertex(v,n);
            }
            for (int k = 0; k < indices.Count; k += 3)
            {
                int i = indices[k], j = indices[k+1], l = indices[k+2];
                V a = Position(vertices[i]), b = Position(vertices[j]), c = Position(vertices[l]);
                V face = V.Cross(b-a,c-a);
                Limit(i,face); Limit(j,face); Limit(l,face);
            }
        }
    }
}
