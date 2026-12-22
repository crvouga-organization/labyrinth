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

        // Distance in world metres, capped to avoid sampling distant lanes.
        // The finer contact fans, the open country and the verge all use the
        // surveyed centreline even where no coarse grid sample hits it.
        float LaneDistance(Point p, float limit)
        {
            float nearest = limit*limit;
            var road = island.Road;
            for (int i = 1; i < road.Count; i++)
            {
                Point a = road[i-1], b = road[i];
                if (p.X < Min(a.X,b.X)-limit || p.X > Max(a.X,b.X)+limit ||
                    p.Z < Min(a.Z,b.Z)-limit || p.Z > Max(a.Z,b.Z)+limit) continue;
                Point ab = b-a, rel = p-a;
                var offset = rel-ab*Rules.Clamp(rel.Dot(ab)/Max(.00001f,ab.Squared),0,1);
                nearest = Min(nearest,offset.Squared);
            }
            return Sqrt(nearest);
        }

        static float WheelRuts(float d) => .84f*Rules.Ease((1.94f-d)*.79f);

        // Transfer the alignment of the survey road to the same ground vertices as wear.
        float[] LaneDistances(float[] x, float[] z)
        {
            var distances = new float[x.Length*z.Length];
            System.Array.Fill(distances,2f);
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
                        distances[id] = Min(distances[id],d);
                    }
                }
            }
            return distances;
        }

        // Skewed, continuous patches in metres keep the dry sward and its
        // stems together across changes of tessellation and graded banks.
        float Colony(Point p, float rate)
        {
            float u = (.8f*p.X+.6f*p.Z)*rate, v = (.8f*p.Z-.6f*p.X)*rate;
            int x = (int)Floor(u), z = (int)Floor(v);
            float a = Rules.Ease(u-x), b = Rules.Ease(v-z);
            ulong seed = island.Seed ^ 0x534f494cUL;
            float Row(int j)
            {
                ulong key = unchecked((ulong)(uint)j << 32);
                return Rules.Unit(seed,key | unchecked((uint)x))*(1-a) +
                       Rules.Unit(seed,key | unchecked((uint)(x+1)))*a;
            }
            return Row(z)*(1-b)+Row(z+1)*b;
        }

        static float Vigour(Surface s, float patch) => Rules.Clamp(.39f*s.Fertility+.38f*s.Moisture+
            .24f*s.Cover+.47f*(patch-.5f),0,1);

        static float Exposure(Surface s, V normal, float patch) =>
            Rules.Ease((1-normal.Y)*4.7f+.45f*(1-s.Fertility)+.48f*(patch-.5f)-.23f);

        // A hard bed weathers more slowly and breaks into exposed blocks.
        // Let it dip in geographic space, independent of the landing frame.
        const float BedsPerMetre = .139f;
        float Bedding(Point p, float elevation, float patch)
        {
            Point site = island.Frame.ToGeographic(p);
            float dip = site.X*.0097f-site.Z*.0043f;
            return elevation*BedsPerMetre+dip+.36f*patch;
        }

        float HardBed(Point p, float elevation, float patch) =>
            .5f+.5f*Cos(Tau*Bedding(p,elevation,patch));

        int GroundCorner(Surface s, Point p, V normal, float lane)
        {
            float edge = Colony(p,.243f), district = Colony(p,.044f);
            float patch = .43f*edge+.57f*district;
            float meadow = Vigour(s,patch);
            int c = Mix(0xcba260,0x798643,Rules.Ease(meadow*2.1f));
            c = Mix(c,0x1b432f,Rules.Ease((meadow-.32f)*1.78f));
            V finish = normal;
            if (geology != null && LandSurface.Sample(geology,island.Frame.ToGeographic(p),out var bed))
            {
                RootPigment(s,p,normal,ref c);
                c = BankColor(bed,s,normal,c,edge,district);
            }
            else
            {
                float bare = Exposure(s,normal,edge);
                if (bare > 0) c = Mix(c,ExposedBed(p,s,normal,district,edge,out finish),bare);
                c = Mix(c,0x615f48,s.Flood*.81f);
                if (s.Y < Harbor.Sea+2.4f) c = Beach(c,s,normal,edge,district);
            }
            FarmSoil(p,s,ref c);
            // A dry lane picks up crushed brick and shell. Flood-prone tracks
            // compact to darker silt, even where the same number of feet pass.
            float compacted = Rules.Ease(Max(s.Wear,WheelRuts(lane))*1.07f);
            int clay = Mix(0xb08a60,0x644d3c,s.Flood*.74f+s.Moisture*.52f);
            if (lane < 2)
            {
                // Worn strips stay legible across changes of ground pitch.
                // Fine deposits and the edge of each wheel rut break up
                // with the same patches of turf that carry the vegetation.
                float dust = Colony(p,.85f);
                float track = Abs(lane-.67f-.29f*(edge-.5f));
                float rut = Rules.Ease((.51f-track)*2.38f);
                float seam = Rules.Ease((.43f-lane)*2.53f)*Rules.Ease((dust-.22f)*1.47f);
                clay = Tint(clay,.88f+.22f*dust+rut*(.1f-.32f*s.Flood));
                clay = Mix(clay,c,seam*.65f);
                compacted *= Rules.Clamp(1+(dust-.53f)*Rules.Ease((lane-1)*1.8f),0,1);
            }
            c = Mix(c,clay,compacted);
            c = Mix(c,0x40615b,Rules.Ease((Max(Harbor.Sea,s.Water)-s.Y+.19f)*1.24f));
            c = WeatheredGround(p,s,normal,c);
            int index = Add(At(p,s.Y),finish,Tint(c,.73f+.29f*edge+.24f*district),Earth);
            if (stages != null)
            {
                // Fitting the bank may have inserted additional vertices
                // which are never part of the water lattice.
                while (stages.Count < index) stages.Add(float.MinValue);
                stages.Add(Max(Harbor.Sea,s.Water));
            }
            return index;
        }

        // Surveyed communities claim their fitted supports once. Archived
        // charts without a succession layer retain the historical verge.
        partial void FitCommunities(GroundGrid grid, ref bool fitted);
        partial void SetStoneGrid(GroundGrid grid);
        partial void RootPigment(Surface s, Point p, V normal, ref int grass);
        Chunk atlasRock;
        MeshPages<float> stages;

        internal IEnumerable<Chunk> Landscape() => District.Finished(LandscapeSteps());

        internal IEnumerable<Chunk> LandscapeSteps()
        {
            SurveyWalls();
            geology = (island as ILayeredIsland)?.Atlas?.Land;
            if (geology != null) stages = new MeshPages<float>();
            Point center = island.Port.Center;
            float[] x = Axis(center.X,Abs(harbor.Landing.X-center.X)+Harbor.PierHalfWidth+.5f);
            float[] z = Axis(center.Z);
            int stride = x.Length, size = x.Length*z.Length;
            var samples = new Surface[size];
            var distance = LaneDistances(x,z);
            var wet = new bool[size];
            var depth = new float[size];
            for (int j = 0; j < z.Length; j++)
            for (int k = 0; k < stride; k++)
            {
                if (k == 0) yield return null;
                int id = j*stride+k;
                var p = new Point(x[k],z[j]);
                Surface s = samples[id] = island.Sample(p);
                depth[id] = Max(Harbor.Sea,s.Water)-s.Y;
                wet[id] = depth[id] > .001f;
            }
            for (int j = 0; j < z.Length; j++)
            for (int k = 0; k < stride; k++)
            {
                if (k == 0) yield return null;
                int id = j*stride+k;
                var p = new Point(x[k],z[j]);
                int l = k > 0 ? k-1 : k, r = k+1 < stride ? k+1 : k;
                int b = j > 0 ? j-1 : j, t = j+1 < z.Length ? j+1 : j;
                V up = V.Normalize(new V((samples[j*stride+l].Y-samples[j*stride+r].Y)/(x[r]-x[l]),1,
                                         (samples[b*stride+k].Y-samples[t*stride+k].Y)/(z[t]-z[b])));
                Surface s = samples[id];
                if (Max(x[r]-x[l],z[t]-z[b]) > 4 && depth[id] < 3) up = Gradient(p);
                GroundCorner(s,p,up,distance[id]);
            }
            var cells = parts == null && geology == null ? null : new int[size];
            foreach (var rest in FitGround(x,z,depth,cells)) yield return rest;
            var rivers = this.rivers;
            var ground = HasMesh ? TakeGround() : null;
            stages = null;
            var grid = new GroundGrid(ground,x,z,cells,samples,wet,rivers);
            Dictionary<Point,JointBlock> rocks = null;
            if (ground != null && cells != null && island is ILayeredIsland { Atlas: { } atlas })
            {
                SetStoneGrid(grid);
                if (atlas.JointedRock) rocks = grid.RockContacts(island,IslandRelief.For(island).Rocks);
            }
            if (ground != null && parts != null)
            {
                SeatTrees(grid);
                townGrid = grid;
            }
            if (ground != null) yield return ground;

            WaterSheet(grid,x,z,samples,wet,depth,rivers,rocks);
            if (HasMesh) yield return Take(2);
            bool communities = false;
            if (geology != null && ground != null) FitRock(grid);
            if (parts != null && ground != null)
            {
                FitCommunities(grid,ref communities);
                if (!communities && geology == null) Strand(grid,x,z,samples);
            }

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
                    p.Distance(island.Port.Well) < Wellhead.Apron || p.Distance(island.Port.Wheel) < 2.26f) continue;
                float wear = Max(s.Wear,WheelRuts(distance[i]));
                if ((communities || geology != null) && wear <= .32f) continue;
                bool margin = wet[i-1] || wet[i+1] || wet[i-stride] || wet[i+stride];
                bool shore = s.Y < Harbor.Sea+1.03f || margin;
                // Keep the individually modelled seed heads and reeds
                // above the lighter understorey fitted below.
                float cover = .019f*s.Fertility+.029f*s.Cover+.014f*s.Moisture;
                float chance = wear > .32f ? .19f+wear*.18f : margin ? .49f : shore ? .25f : cover;
                if (parts != null && wear <= .32f && shore && s.Water < Harbor.Sea+.085f)
                    chance *= margin ? .31f : .19f;
                if (Rules.Unit(key,1) > chance) continue;
                Surface root = island.Sample(p);
                if (Farmstead.Cultivated(island,p,.31f)) continue;
                if (root.Depth > .14f || Abs(root.Y-s.Y) > .26f) continue;
                bool path = Max(wear,root.Wear) > .32f;
                // The larger fitted footprints test the doors in ClearVerge.
                if ((parts == null || path) && AtDoor(p,.11f)) continue;
                if (path)
                {
                    if (s.Wear > .68f && !island.Port.Abandoned && Rules.Unit(key,19) < .77f)
                        Paving(grid,p,key,s.Flood);
                    else Gravel(grid,p,key,root.Moisture);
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
                bool reed = (depth[i] > -.347f || margin) && s.Moisture > .36f &&
                            (s.Water > Harbor.Sea+.085f || s.Cover > .25f && s.Moisture > .73f);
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
            if (parts != null && ground != null && !communities && geology == null) SurveyVerge(grid);
        }

        void WaterSheet(GroundGrid grid, float[] x, float[] z, Surface[] samples, bool[] wet, float[] depth,
                        RiverBed rivers, Dictionary<Point,JointBlock> rocks)
        {
            int stride = x.Length;
            // One connected water sheet for the sea and the mouth. Never stretch
            // a missing river sample up a dry bank. End the last patch under soil.
            var waterIndex = new int[samples.Length];
            var corners = rivers == null ? null : new Dictionary<Point,int>();
            int AtLevel(Point p, float stage, float sounding)
            {
                if (corners != null && corners.TryGetValue(p,out int id)) return id;
                float shoal = 1/(1+Max(0,sounding)*.73f);
                int c = Mix(0x155566,0x63bca0,shoal);
                if (stage > Harbor.Sea+.025f)
                    c = rivers == null ? Mix(c,0x69a992,.45f) : Mix(0x163f45,0x668775,shoal);
                if (rocks != null && sounding > .001f && rocks.TryGetValue(p,out var joint))
                    c = WaterContact(joint,p,stage,island.Sample(p).Flow,c);
                // The two end colours lie on one line, so green also
                // determines red. Use that byte for the signed sounding.
                if (rivers != null) c = (WaterFlow.Sounding(sounding)<<16) | (c&0xffff);
                int v = Add(At(p,stage),Y,c,Water);
                corners?.Add(p,v);
                return v;
            }
            int WaterVertex(int id)
            {
                if (waterIndex[id] != 0) return waterIndex[id]-1;
                int j = id/stride, k = id%stride;
                int v = AtLevel(new Point(x[k],z[j]),grid.WaterStage(id),depth[id]);
                waterIndex[id] = v+1;
                return v;
            }
            int RiverVertex(RiverBed.Sounding at) =>
                AtLevel(new Point(at.Surface.X,at.Surface.Z),at.Surface.Y,at.Depth);
            System.Func<RiverBed.Sounding,int> riverVertex = RiverVertex;

            // Preserve all banks, shoals and the full launch channel. On
            // the open sea, a single fan can span an eight-cell square,
            // retaining every boundary vertex so the swells never split.
            const int width = 8;
            bool OpenSea(int i, int j)
            {
                if (i+width >= stride || j+width >= z.Length) return false;
                if (x[i] < harbor.Landing.X+24 && x[i+width] > harbor.Landing.X-24 &&
                    z[j] < harbor.Landing.Z+8 && z[j+width] > harbor.Ship.Z-Harbor.ShipHalfLength-18) return false;
                for (int row = j; row <= j+width; row++)
                for (int col = i; col <= i+width; col++)
                {
                    int id = row*stride+col;
                    // The chart holds centimetres. An interpolated sample
                    // at the tide line can round a few ulps above sea level.
                    if (depth[id] < 1.8f || samples[id].Water > Harbor.Sea+.001f ||
                        (rivers != null && rivers.Covers(id))) return false;
                }
                return true;
            }
            for (int row = 0; row+1 < z.Length; row += width)
            for (int col = 0; col+1 < stride; col += width)
            {
                if (OpenSea(col,row))
                {
                    int sw = row*stride+col, nw = sw+stride*width, ne = nw+width, se = sw+width;
                    int pivot = WaterVertex(sw+(stride+1)*(width/2));
                    for (int k = 0; k < width; k++)
                    {
                        Face(pivot,WaterVertex(sw+k*stride),WaterVertex(sw+(k+1)*stride));
                        Face(pivot,WaterVertex(nw+k),WaterVertex(nw+k+1));
                        Face(pivot,WaterVertex(ne-k*stride),WaterVertex(ne-(k+1)*stride));
                        Face(pivot,WaterVertex(se-k),WaterVertex(se-k-1));
                    }
                    continue;
                }
                for (int j = row+1; j <= row+width && j < z.Length; j++)
                for (int k = col+1; k <= col+width && k < stride; k++)
                {
                    int i = j*stride+k;
                    if (rivers != null && rivers.Covers(i-stride-1))
                    {
                        rivers.Pour(i-stride-1,this,riverVertex);
                        continue;
                    }
                    if (!wet[i] && !wet[i-1] && !wet[i-stride] && !wet[i-stride-1]) continue;
                    int a = WaterVertex(i-stride-1), b = WaterVertex(i-1), c = WaterVertex(i), d = WaterVertex(i-stride);
                    Face(a,b,c); Face(a,c,d);
                }
            }
        }

        // Worn setts on the busiest ground. A crown stands a few
        // millimetres proud, with chamfered corners fading into the bank.
        // Seat the stone on the fitted triangle, as for the verge.
        void Paving(GroundGrid grid, Point at, ulong key, float flood)
        {
            float w = .132f+.063f*Rules.Unit(key,42), d = .079f+.078f*Rules.Unit(key,43);
            float reach = Sqrt(w*w+d*d);
            if (OnTimber(at,reach) || AtDoor(at,reach)) return;
            V foot, up;
            if (parts == null) { foot = Ground(at); up = Gradient(at); }
            else if (!grid.Bearing(at,out foot,out up) || up.Y < .74f) return;
            float angle = (Rules.Unit(key,39)-.5f)*.73f;
            V x = V.Normalize(V.Cross(up,Rad(angle))), z = V.Cross(x,up);
            int colour = Mix(0x79634a,0xb29571,Rules.Unit(key,41));
            colour = Mix(colour,0x656a60,.56f*flood);
            V crest = foot+up*(.011f+.019f*Rules.Unit(key,61))+x*(w*.23f)+z*(d*.13f);
            int apex = Add(crest,up,colour,Matte);
            for (int i = 0; i < 8; i++)
            {
                float cut = .48f+.26f*Rules.Unit(key,(ulong)i+51);
                float r = .85f+.15f*Rules.Unit(key,(ulong)i+70);
                // Two vertices per corner, one on each adjoining side.
                bool end = i == 0 || i == 3 || i == 4 || i == 7;
                float u = (i < 2 || i > 5 ? w : -w)*(end ? r : cut);
                float v = (i < 4 ? d : -d)*(end ? cut : r);
                V edge = x*u+z*v;
                float depth = .004f+.021f*Rules.Unit(key,(ulong)i+82);
                V normal = V.Normalize(up+1.97f*edge);
                Add(foot+edge-up*depth,normal,Tint(colour,.62f+.2f*r),Matte);
            }
            for (int i = 0; i < 8; i++) Face(apex,apex+1+(i+1)%8,apex+1+i);
        }

        // Crushed shell and small stones settle into traffic. Each chip
        // takes its own bearing from the local slope.
        void Gravel(GroundGrid grid, Point at, ulong key, float moisture)
        {
            int count = 1+(int)(Rules.Stream(key,88)%3);
            for (int i = 0; i < count; i++)
            {
                ulong id = Rules.Stream(key,(ulong)i);
                Point center = at+Point.Forward(Tau*Rules.Unit(id,1))*(i*.119f);
                float r = (.033f+.103f*Rules.Unit(id,2))*(1-.174f*i);
                if (OnTimber(center,r) || AtDoor(center,r)) continue;
                V foot, up;
                if (parts == null) { foot = Ground(center); up = Gradient(center); }
                else if (!grid.Bearing(center,out foot,out up) || up.Y < .65f) continue;
                Grit(foot,up,id,r,moisture);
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
            int count = reed ? 6 : fern ? 7 : 5;
            float reach = .014f*(count-1)+scale*1.14f*(reed ? .328f : fern ? 1.103f : .786f);
            var at = new Point(p.X,p.Z);
            float sweep = reach+WindReach(scale);
            if (parts == null ? OnTimber(at,reach) :
                up.Y < .65f || !ClearVerge(at,sweep,soil.Wear) || !Claim(at,sweep,.54f*reach)) return;
            int first = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                V ray = Rad(angle+i*2.39996f);
                V across = V.Cross(Y,ray)*(reed ? .009f : fern ? .074f : .017f)*(.62f+scale);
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
                    Spar(a,head+stem*.061f,.015f,.009f,0x637040,Leaf,3,false);
                    Spar(head,head+stem*.139f,.022f,.018f,0x744532,Leaf,4);
                    Spar(head+stem*.139f,head+stem*.19f,.008f,.003f,0x986d40,Leaf,3,false);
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
