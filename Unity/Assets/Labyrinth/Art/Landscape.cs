using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The fine town survey and the progressively coarser outskirts share every
        // edge. Extend the water alone beyond the last soundings to close the horizon.
        static float[] Axis(float origin, float apronExtent = 0)
        {
            var axis = new List<float>();
            float middle = Round(origin*.5f)*2;
            float fine = Rules.Clamp(Ceiling(apronExtent*.5f)*2,32,58);
            axis.Add(middle);
            foreach (int sign in Sides)
            {
                float d = 0;
                while (d < 1290)
                {
                    d += d < fine ? .5f : d < 58 ? 1 : d < 94 ? 2 : d < 158 ? 4 :
                         d < 254 ? 8 : d < 446 ? 16 : d < 670 ? 32 : 64;
                    axis.Add(middle+d*sign);
                }
                axis.Add(middle+4096*sign);
            }
            axis.Sort();
            return axis.ToArray();
        }

        // Transfer the alignment of the survey road to the same ground vertices as wear.
        float[] Traffic(float[] x, float[] z)
        {
            var traffic = new float[x.Length*z.Length];
            var road = island.Road;
            for (int i = 1; i < road.Count; i++)
            {
                Point a = road[i-1], b = road[i], ab = b-a;
                float inv = 1/Max(.00001f,ab.Squared);
                for (int j = 0; j < z.Length; j++)
                {
                    if (z[j] < Min(a.Z,b.Z)-2 || z[j] > Max(a.Z,b.Z)+2) continue;
                    for (int k = 0; k < x.Length; k++)
                    {
                        if (x[k] < Min(a.X,b.X)-2 || x[k] > Max(a.X,b.X)+2) continue;
                        Point rel = new Point(x[k],z[j])-a;
                        float d = (rel-ab*Rules.Clamp(rel.Dot(ab)*inv,0,1)).Length;
                        int id = j*x.Length+k;
                        traffic[id] = Max(traffic[id],.84f*Rules.Ease((1.94f-d)*.79f));
                    }
                }
            }
            return traffic;
        }

        static int Soil(Surface s, Point p, V normal, float traffic, float grain)
        {
            float meadow = .43f*s.Fertility+.36f*s.Moisture+.26f*s.Cover;
            float patch = Sin(.23f*p.X+Cos(.18f*p.Z))*.069f+Sin(.17f*p.Z+.11f*p.X)*.073f;
            int c = Mix(0xbca25b,0x497849,meadow+patch+.14f);
            c = Mix(c,0x66873e,s.Cover*.55f);
            c = Mix(c,0x807b69,(.92f-normal.Y)*3.4f);
            c = Mix(c,0xcaae77,Rules.Ease((Harbor.Sea+1.67f-s.Y)*.8f));
            c = Mix(c,0x887960,s.Flood*.68f);
            c = Mix(c,0xc69a68,Rules.Ease(Max(s.Wear,traffic)*1.18f));
            c = Mix(c,0x40615b,Rules.Ease((Max(Harbor.Sea,s.Water)-s.Y+.19f)*1.24f));
            return Tint(c,.938f+.116f*grain+patch*.29f);
        }

        internal IEnumerable<Chunk> Landscape()
        {
            Point center = island.Port.Center;
            float[] x = Axis(center.X,Abs(harbor.Landing.X-center.X)+Harbor.PierHalfWidth+.5f);
            float[] z = Axis(center.Z);
            int stride = x.Length, size = x.Length*z.Length;
            var samples = new Surface[size];
            var traffic = Traffic(x,z);
            var wet = new bool[size];
            var depth = new float[size];
            for (int j = 0; j < z.Length; j++)
            for (int k = 0; k < stride; k++)
            {
                int id = j*stride+k;
                var p = new Point(x[k],z[j]);
                Surface s = samples[id] = island.Sample(p);
                depth[id] = Max(Harbor.Sea,s.Water)-s.Y;
                wet[id] = depth[id] > .001f;
            }
            for (int j = 0; j < z.Length; j++)
            for (int k = 0; k < stride; k++)
            {
                int id = j*stride+k;
                var p = new Point(x[k],z[j]);
                int l = k > 0 ? k-1 : k, r = k+1 < stride ? k+1 : k;
                int b = j > 0 ? j-1 : j, t = j+1 < z.Length ? j+1 : j;
                V up = V.Normalize(new V((samples[j*stride+l].Y-samples[j*stride+r].Y)/(x[r]-x[l]),1,
                                         (samples[b*stride+k].Y-samples[t*stride+k].Y)/(z[t]-z[b])));
                float grain = Rules.Unit(island.Seed,(ulong)id);
                Surface s = samples[id];
                // Recess only the concealed soil under the pier boards. Leave the
                // survey, contact heights and water unchanged on both sides.
                float y = harbor.OnPier(p) ? Min(s.Y,Harbor.Deck-.052f) : s.Y;
                Add(At(p,y),up,Soil(s,p,up,traffic[id],grain),Matte);
            }
            FitGround(x,z,depth);
            if (HasMesh) yield return Take();

            // One connected water sheet for the sea and the mouth. Never stretch
            // a missing river sample up a dry bank. End the last patch under soil.
            var waterIndex = new int[size];
            int WaterVertex(int id)
            {
                if (waterIndex[id] != 0) return waterIndex[id]-1;
                int j = id/stride, k = id%stride;
                Surface s = samples[id];
                float stage = Max(Harbor.Sea,s.Water);
                if (!wet[id])
                {
                    float highest = Harbor.Sea;
                    for (int row = System.Math.Max(0,j-1); row <= System.Math.Min(z.Length-1,j+1); row++)
                    for (int col = System.Math.Max(0,k-1); col <= System.Math.Min(stride-1,k+1); col++)
                    {
                        int other = row*stride+col;
                        if (wet[other]) highest = Max(highest,samples[other].Water);
                    }
                    stage = Min(s.Y-.018f,highest);
                    stage = Max(stage,Harbor.Sea);
                }
                float shoal = 1/(1+Max(0,depth[id])*.73f);
                int c = Mix(0x155566,0x63bca0,shoal);
                if (stage > Harbor.Sea+.025f) c = Mix(c,0x69a992,.45f);
                int v = Add(new V(x[k],stage,z[j]),Y,c,Water);
                waterIndex[id] = v+1;
                return v;
            }
            for (int j = 1; j < z.Length; j++)
            for (int k = 1; k < stride; k++)
            {
                int i = j*stride+k;
                if (!wet[i] && !wet[i-1] && !wet[i-stride] && !wet[i-stride-1]) continue;
                int a = WaterVertex(i-stride-1), b = WaterVertex(i-1), c = WaterVertex(i), d = WaterVertex(i-stride);
                Face(a,b,c); Face(a,c,d);
            }
            if (HasMesh) yield return Take(2);

            // Colonies, never a sheet of grass. Select from the surveyed port and
            // shore with a separate stream, then root each tuft on its own sample.
            for (int j = 1; j < z.Length-1; j++)
            for (int k = 1; k < stride-1; k++)
            {
                int i = j*stride+k;
                Surface s = samples[i];
                if (Abs(x[k]-center.X) > 72 || Abs(z[j]-center.Z) > 72 ||
                    depth[i] > .085f || Max(s.Wear,traffic[i]) > .26f) continue;
                ulong key = Rules.Stream(island.Seed ^ 0x464c4f5241UL,(ulong)i);
                bool reed = depth[i] > -.32f && s.Moisture > .42f;
                float cover = .12f*s.Fertility+.21f*s.Cover+.075f*s.Moisture;
                if (Rules.Unit(key,1) > (reed ? .49f : cover*.48f)) continue;
                Point p = new Point(x[k]+.4f*Rules.Unit(key,2)-.2f,z[j]+.4f*Rules.Unit(key,3)-.2f);
                if (harbor.OnPier(p) || island.Port.Bridge.Contains(p,.25f) ||
                    p.Distance(island.Port.Beacon) < 2.2f) continue;
                bool occupied = false;
                foreach (var plot in island.Plots)
                    if (plot.Walls.Contains(p,.11f) || plot.Door.Distance(p) < 1.03f) { occupied = true; break; }
                if (occupied) continue;
                Surface root = island.Sample(p);
                if (root.Depth > .11f || root.Wear > .34f || Abs(root.Y-s.Y) > .25f) continue;
                V q = At(p,root.Y-.043f);
                if (!reed && root.Y < Harbor.Sea+.78f && Rules.Unit(key,4) > .47f)
                    Boulder(q,key,.17f+.34f*Rules.Unit(key,5));
                else
                    Tuft(q,key,reed,root.Fertility);
            }
            if (HasMesh) yield return Take();
        }

        void Tuft(V p, ulong key, bool reed, float fertility)
        {
            float scale = (reed ? .75f : .21f+.38f*fertility)*(.6f+.83f*Rules.Unit(key,8));
            int c = Mix(0x598347,0xb3ae4f,Rules.Unit(key,9)*.73f);
            float angle = Tau*Rules.Unit(key,10);
            for (int i = 0; i < 6; i++)
            {
                V ray = Rad(angle+i*2.39996f);
                V across = V.Cross(Y,ray)*(reed ? .023f : .041f)*(.62f+scale);
                float h = scale*(.58f+.5f*Rules.Unit(key,(ulong)(i+12)));
                V a = p+ray*(.057f*i), bend = a+Y*(h*.63f)+ray*(h*.21f);
                V tip = a+Y*h+ray*(h*(reed ? .37f : .83f));
                V n = Y-ray;
                Panel(a-across*.42f,a+across*.42f,bend+across,bend-across,n,0x395d42,Leaf,c);
                Tri(bend-across,bend+across,tip,n,c,Leaf,Mix(c,0xd7cc6a,.57f));
                if (reed && i == 2)
                    Spar(tip-Y*.082f,tip+Y*.086f,.028f,.017f,0x985b39,Leaf,5,false);
            }
            if (reed || Rules.Unit(key,24) > .083f) return;
            V flower = p+Y*(scale*1.16f);
            Spar(p,flower,.012f,.007f,0x58764a,Leaf,4,false);
            int blossom = Rules.Unit(key,25) < .48f ? 0xffcc58 : 0xffebcf;
            for (int k = 0; k < 5; k++)
            {
                V r = Rad(k*Tau/5), t = V.Cross(r,Y);
                Tri(flower+t*.024f,flower-t*.024f,flower+r*.093f+Y*.039f,Y,Gold,Leaf,blossom);
            }
        }

        void Boulder(V p, ulong key, float size)
        {
            V Rim(int j)
            {
                float angle = (j%7)*Tau/7;
                return p+new V(Sin(angle)*1.15f,.22f+.34f*Rules.Unit(key,(ulong)(j%7)),Cos(angle)*.8f)*size;
            }
            V top = p+new V(.19f,.69f,-.06f)*size;
            for (int i = 0; i < 7; i++)
            {
                V a = Rim(i), b = Rim(i+1);
                V d = a-p; d.Y = 0;
                Panel(a-Y*size,b-Y*size,b,a,d,0x425053,Matte,0x978b72);
                Tri(a,b,top,Y,0x938773,Matte,0xb3a282);
            }
        }
    }
}
