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

        int Soil(Surface s, Point p, V normal, float traffic, float grain)
        {
            float meadow = .43f*s.Fertility+.36f*s.Moisture+.26f*s.Cover;
            float patch = Sin(.23f*p.X+Cos(.18f*p.Z))*.069f+Sin(.17f*p.Z+.11f*p.X)*.073f;
            int c = Mix(0xb89953,0x376744,meadow+patch+.18f);
            c = Mix(c,0x608138,s.Cover*.64f);
            c = Mix(c,0x807b69,(.92f-normal.Y)*3.4f);
            float beach = Rules.Ease((Harbor.Sea+.89f-s.Y)*1.61f);
            c = Mix(c,0xc7a778,beach*(1-s.Flood*.48f));
            c = Mix(c,0x615f48,s.Flood*.81f);
            // A dry lane picks up crushed brick and shell. Flood-prone tracks
            // compact to darker silt, even where the same number of feet pass.
            float compacted = Rules.Ease(Max(s.Wear,traffic)*1.07f);
            int clay = Mix(0xb27848,0x755843,s.Flood*.74f+s.Moisture*.42f);
            c = Mix(c,clay,compacted);
            c = Mix(c,0x40615b,Rules.Ease((Max(Harbor.Sea,s.Water)-s.Y+.19f)*1.24f));
            c = WeatheredGround(p,s,normal,c);
            return Tint(c,.901f+.182f*grain+patch*.49f);
        }

        internal IEnumerable<Chunk> Landscape()
        {
            SurveyWalls();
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
                Add(At(p,s.Y),up,Soil(s,p,up,traffic[id],grain),Matte);
            }
            var cells = parts == null ? null : new int[size];
            FitGround(x,z,depth,cells);
            var ground = HasMesh ? TakeGround() : null;
            if (ground != null && parts != null) SeatTrees(ground,x,z,cells);
            if (ground != null) yield return ground;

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
            // shore with a separate stream. The trunk bases take priority.
            for (int j = 1; j < z.Length-1; j++)
            for (int k = 1; k < stride-1; k++)
            {
                int i = j*stride+k;
                Surface s = samples[i];
                if (Abs(x[k]-center.X) > 72 || Abs(z[j]-center.Z) > 72 || depth[i] > .136f) continue;
                ulong key = Rules.Stream(island.Seed ^ 0x464c4f5241UL,(ulong)i);
                Point p = new Point(x[k]+.4f*Rules.Unit(key,2)-.2f,z[j]+.4f*Rules.Unit(key,3)-.2f);
                if (OnTimber(p,.12f) || island.Port.Bridge.Contains(p,.25f) ||
                    p.Distance(island.Port.Beacon) < 2.2f || p.Distance(island.Port.Market) < 1.58f ||
                    p.Distance(island.Port.Well) < 1 || p.Distance(island.Port.Wheel) < 2.26f) continue;
                float wear = Max(s.Wear,traffic[i]);
                bool margin = wet[i-1] || wet[i+1] || wet[i-stride] || wet[i+stride];
                bool shore = s.Y < Harbor.Sea+1.03f || margin;
                float cover = .073f*s.Fertility+.102f*s.Cover+.043f*s.Moisture;
                float chance = wear > .32f ? .274f+wear*.25f : margin ? .94f : shore ? .537f : cover;
                if (Rules.Unit(key,1) > chance) continue;
                Surface root = island.Sample(p);
                if (root.Depth > .14f || Abs(root.Y-s.Y) > .26f) continue;
                bool path = Max(wear,root.Wear) > .32f;
                // The larger fitted footprints test the doors in ClearVerge.
                if ((parts == null || path) && AtDoor(p,.11f)) continue;
                if (path)
                {
                    if (s.Wear > .68f && !island.Port.Abandoned && Rules.Unit(key,19) < .77f)
                        Paving(new Point(x[k],z[j]),key,s.Flood);
                    else Gravel(p,key,wear);
                    continue;
                }
                V foot = At(p,root.Y), up = Y;
                if (parts != null)
                {
                    // Jitter is under half the minimum lattice spacing.
                    int cell = i-(p.X < x[k] ? 1 : 0)-(p.Z < z[j] ? stride : 0);
                    if (ground == null || !GroundPlane(ground,cells,cell,p,out foot,out up) ||
                        Max(Harbor.Sea,root.Water)-foot.Y > .14f) continue;
                }
                bool reed = (depth[i] > -.347f || margin) && s.Moisture > .36f;
                if (shore && Rules.Unit(key,4) > (margin ? .51f : .69f))
                {
                    float r = .117f+.29f*Rules.Unit(key,5);
                    if (parts != null)
                    {
                        Skerry(foot,up,key,r,root);
                        continue;
                    }
                    Boulder(foot-Y*.047f,key,r);
                    Point companion = p+Point.Forward(Tau*Rules.Unit(key,6))*r;
                    Boulder(Ground(companion)-Y*.024f,Rules.Stream(key,7),r*.577f);
                }
                else Tuft(foot,up,key,reed,root);
            }
            if (HasMesh) yield return Take();
        }

        // Worn setts on the busiest ground, with open seams between clusters.
        // Each perimeter is fitted to the terrain, including the bank gradient.
        void Paving(Point at, ulong key, float flood)
        {
            float w = .172f+.062f*Rules.Unit(key,42), d = .132f+.067f*Rules.Unit(key,43);
            if (OnTimber(at,1.03f*Max(w,d))) return;
            float angle = (Rules.Unit(key,39)-.5f)*.24f;
            Point along = Point.Forward(angle), across = along.Right;
            int color = Mix(0x7c7465,0xb0977b,Rules.Unit(key,41));
            color = Mix(color,0x646960,.568f*flood);
            V center = Ground(at)+Y*.026f;
            V Corner(int i)
            {
                float a = ((i%8)+.5f)*Tau/8;
                float r = .923f+.105f*Rules.Unit(key,(ulong)(50+i%8));
                return Ground(at+across*(Cos(a)*w*r)+along*(Sin(a)*d*r))+Y*.006f;
            }
            V left = Corner(0);
            for (int i = 1; i <= 8; i++)
            {
                V right = Corner(i);
                Tri(left,right,center,Y,Tint(color,.79f),Matte,color);
                left = right;
            }
        }

        // Crushed shell and rounded stones settle into traffic. Keep the walk
        // continuous by draping each small chip over its own ground samples.
        void Gravel(Point at, ulong key, float wear)
        {
            for (int i = 0; i < 3; i++)
            {
                ulong id = Rules.Stream(key,(ulong)i);
                Point center = at+Point.Forward(6.28f*Rules.Unit(id,1))*(i*.119f);
                float r = (.033f+.103f*Rules.Unit(id,2))*(1-.174f*i);
                if (OnTimber(center,r)) continue;
                int c = Mix(0x846348,0xdbb78a,Rules.Unit(id,4));
                V high = Ground(center)+Y*(.012f+wear*.009f);
                V Edge(int j)
                {
                    float a = (j%5)*Tau/5;
                    Point p = center+new Point(Cos(a)*r,Sin(a)*r*.542f);
                    return Ground(p)-Y*.005f;
                }
                V previous = Edge(0);
                for (int j = 1; j <= 5; j++)
                {
                    V next = Edge(j);
                    Tri(previous,next,high,Y,Tint(c,.86f),Matte,c);
                    previous = next;
                }
            }
        }

        // Presentation only. These plants are not stems, so they add no
        // collider and they stay out of the chart.
        internal IEnumerable<Chunk> WildGround()
        {
            shadeMeshes = false;
            try
            {
                Point center = island.Port.Center;
                const float step = 14f, reach = 420f, town = 84f;
                int n = (int)(reach / step), placed = 0;
                for (int j = -n; j <= n && placed < 900; j++)
                for (int k = -n; k <= n && placed < 900; k++)
                {
                    float x = center.X + k * step, z = center.Z + j * step;
                    float dx = x - center.X, dz = z - center.Z;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (Abs(dx) <= town && Abs(dz) <= town) continue;
                    ulong key = Rules.Stream(island.Seed ^ 0x57494c44UL, (ulong)((j + 64) * 256 + (k + 64)));
                    Point p = new Point(x + (Rules.Unit(key, 2) - .5f) * step * .55f,
                                        z + (Rules.Unit(key, 3) - .5f) * step * .55f);
                    Surface soil = island.Sample(p);
                    if (soil.Depth > .2f || soil.Y < Harbor.Sea + .4f || soil.Water > soil.Y + .02f) continue;
                    float roll = Rules.Unit(key, 1);
                    bool wet = soil.Moisture > .62f && soil.Y < Harbor.Sea + 1.6f && roll < .7f;
                    bool scree = soil.Fertility < .22f && soil.Cover < .28f && roll < .35f;
                    bool shrub = soil.Cover > .4f && roll < .28f;
                    bool grass = soil.Cover > .16f && roll < .52f;
                    if (!wet && !scree && !shrub && !grass) continue;
                    float span = shrub || wet ? 1.05f : .7f;
                    if (!ClearVerge(p, span, soil.Wear)) continue;
                    placed++;
                    V foot = Ground(p);
                    // Tuft reserves its own footprint. A claim here would make it refuse the spot.
                    if (wet || !scree && !shrub) Tuft(foot, Y, key, wet, soil);
                    else if (!Claim(p, span, span * .45f)) continue;
                    else if (scree) Boulder(foot - Y * .047f, key, .11f + .2f * Rules.Unit(key, 5));
                    else Shrub(foot, key, soil);
                    if (vertices.Count > 7000) yield return Take();
                }
                if (HasMesh) yield return Take();
            }
            finally { shadeMeshes = true; }
        }

        void Shrub(V foot, ulong key, Surface soil)
        {
            float h = .48f + .85f * Rules.Unit(key, 4);
            int bark = Mix(0x5a4636, 0x3d4a32, soil.Moisture);
            int leaf = Mix(0x6e8a3a, 0x2f6a48, soil.Moisture);
            float twist = Tau * Rules.Unit(key, 6);
            int spars = Rules.Unit(key, 7) > .5f ? 4 : 3;
            for (int i = 0; i < spars; i++)
            {
                V ray = Rad(twist + i * Tau / spars);
                float lift = h * (.5f + .38f * Rules.Unit(key, (ulong)(10 + i)));
                V tip = foot + Y * lift + ray * (h * .42f);
                Spar(foot + Y * .04f, tip, .016f, .005f, bark, Wood, 3, false);
                Shoot(tip, h * .26f, leaf, Rules.Stream(key, (ulong)(20 + i)), false, soil.Moisture);
            }
        }

        void Tuft(V foot, V up, ulong key, bool reed, Surface soil)
        {
            float fertility = soil.Fertility;
            float scale = (reed ? .765f : .17f+.36f*fertility)*(.6f+.78f*Rules.Unit(key,8));
            int c = Mix(0x3c774e,0xa7a541,Rules.Unit(key,9)*.77f);
            float angle = Tau*Rules.Unit(key,10);
            bool fern = !reed && fertility > .417f && Rules.Unit(key,11) > .712f;
            if (parts != null && fern)
            {
                // Ferns need sustained rain and shelter as well as damp
                // ground. An isolated wet ditch can still support reeds.
                float rain = island.Climate.RainMm;
                float shade = Rules.Ease(soil.Cover)*Rules.Ease((soil.Moisture-.28f)*1.55f)*rain/(rain+85);
                if (Rules.Unit(key,27) < shade && up.Y > .8f)
                {
                    V ray = Rad(angle);
                    Frond(foot,up,V.Normalize(ray-up*V.Dot(ray,up)),key,soil);
                    return;
                }
                fern = false;
            }
            V p = foot-Y*.047f;
            int count = reed ? 8 : fern ? 7 : 5;
            float reach = .014f*(count-1)+scale*1.14f*(reed ? .328f : fern ? 1.103f : .786f);
            var at = new Point(p.X,p.Z);
            float sweep = reach+WindReach(scale);
            if (parts == null ? OnTimber(at,reach) :
                up.Y < .65f || !ClearVerge(at,sweep,soil.Wear) || !Claim(at,sweep,.54f*reach)) return;
            int first = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                V ray = Rad(angle+i*2.39996f);
                V across = V.Cross(Y,ray)*(reed ? .016f : fern ? .074f : .028f)*(.62f+scale);
                float h = scale*(.46f+.68f*Rules.Unit(key,(ulong)(i+12)));
                V a = p+ray*(.014f*i);
                if (parts != null) a.Y -= V.Dot(a-p,up)/up.Y;
                V bend = a+Y*(h*.74f)+ray*(h*.286f);
                V tip = a+Y*h+ray*(h*(reed ? .328f : .786f));
                V n = Y-ray;
                int tipColor = Mix(c,0xd6c760,.497f);
                if (fern)
                {
                    tip += (ray*.317f-Y*.346f)*h;
                    V ridge = bend+Y*.037f;
                    Tri(a,bend-across,ridge,n,0x245942,Leaf,c);
                    Tri(a,bend+across,ridge,n,0x397544,Leaf,c);
                    Tri(ridge,bend-across,tip,Y,c,Leaf,tipColor);
                    Tri(ridge,bend+across,tip,Y,Tint(c,.783f),Leaf,c);
                    continue;
                }
                Panel(a-across*.54f,a+across*.54f,bend+across,bend-across,n,0x345b3d,Leaf,c);
                Tri(bend-across,bend+across,tip,n,c,Leaf,tipColor);
                if (reed && i == 2)
                {
                    // Round stems stay visible edge-on to the reed blades.
                    V stem = V.Normalize(Y+ray*.132f);
                    V head = a+stem*(scale*.919f);
                    Spar(a,head+stem*.061f,.019f,.012f,0x5d7133,Leaf,5,false);
                    Spar(head,head+stem*.139f,.026f,.022f,0x854331,Leaf,6);
                    Spar(head+stem*.139f,head+stem*.19f,.008f,.003f,0xa47c46,Leaf,4,false);
                }
            }
            if (!reed && Rules.Unit(key,24) <= .164f)
            {
                V flower = p+Y*(scale*1.16f);
                Spar(p,flower,.012f,.007f,0x58764a,Leaf,4,false);
                int blossom = Rules.Unit(key,25) < .48f ? 0xffcc58 : 0xffebcf;
                for (int k = 0; k < 5; k++)
                {
                    V r = Rad(k*Tau/5), t = V.Cross(r,Y);
                    Tri(flower+t*.024f,flower-t*.024f,flower+r*.093f+Y*.039f,Y,Gold,Leaf,blossom);
                }
            }
            Bend(first,foot,up,scale*1.14f*up.Y,Min(1,scale));
        }

        void Boulder(V p, ulong key, float size)
        {
            if (OnTimber(new Point(p.X,p.Z),size*1.15f)) return;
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
