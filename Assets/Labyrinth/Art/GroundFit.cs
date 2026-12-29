using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        partial void FitAncientBeds(System.Action<Point,Point> bed);

        // Tolerance in metres between a fitted face and the surveyed surface,
        // and the steepest fold (rise over run) a new corner may leave beside
        // an edge already accepted within it. Beyond a quarter-turn of slope
        // the wall is a sliver a few millimetres wide, facing no light.
        const float HeightTolerance = .046f;
        // In the old works slabs and boards lie closer to it than that.
        const float PavedTolerance = .026f;
        const float MaxFold = 4;

        readonly struct Edge
        {
            public readonly Point A, B;
            public readonly float Ya, Yb;
            public Edge(Point a, Point b, float ya, float yb) { A = a; B = b; Ya = ya; Yb = yb; }
        }

        // The fit asks these two about five million times an island. The Web
        // player shares one compiled body between all generic collections,
        // which made the asking dearer than the answers.
        sealed class EdgeStack
        {
            public Edge[] Edges = new Edge[64];
            public int Count;
            public void Push(in Edge e)
            {
                if (Count == Edges.Length) System.Array.Resize(ref Edges,2*Count);
                Edges[Count++] = e;
            }
        }

        // An edge belongs to the higher numbered of its two vertices.
        // Each vertex has very few earlier neighbours. Link those decisions
        // in mesh pages instead of growing a hash table for every edge.
        readonly struct SplitEdge
        {
            public readonly int Other, Cut, Next;
            public SplitEdge(int other, int cut, int next) { Other = other; Cut = cut; Next = next; }
        }

        // Only new positions need a spatial lookup.
        sealed class Lookup
        {
            // Additional points come after the original grid, so their indices
            // are always positive. A zero slot has no point on this row.
            const int StartBits = 12;
            ulong[] keys = new ulong[1 << StartBits];
            int[] values = new int[1 << StartBits];
            int count, shift = 64 - StartBits;

            public void Clear()
            {
                if (count == 0) return;
                System.Array.Clear(values,0,values.Length);
                count = 0;
            }

            // Adding zero gives both signs of it one key, as Point.Equals does.
            public static ulong At(Point p) => (ulong)(uint)System.BitConverter.SingleToInt32Bits(p.X+0f) << 32 |
                                               (uint)System.BitConverter.SingleToInt32Bits(p.Z+0f);

            // Use the high bits of the product. Points at half-metre
            // intervals in one row have many equal low bits.
            int Slot(ulong key)
            {
                int mask = keys.Length-1;
                int i = (int)(unchecked(key*0x9e3779b97f4a7c15UL) >> shift);
                while (values[i] != 0 && keys[i] != key) i = i+1 & mask;
                return i;
            }

            public bool Find(ulong key, out int value)
            {
                value = values[Slot(key)];
                return value != 0;
            }

            public void Add(ulong key, int value)
            {
                if (2*++count > keys.Length)
                {
                    var (old, held) = (keys, values);
                    shift--;
                    keys = new ulong[2*old.Length];
                    values = new int[2*old.Length];
                    for (int k = 0; k < old.Length; k++)
                    {
                        if (held[k] == 0) continue;
                        int to = Slot(old[k]);
                        keys[to] = old[k]; values[to] = held[k];
                    }
                }
                int i = Slot(key);
                keys[i] = key; values[i] = value;
            }
        }

        static int Cell(float[] coords, float at)
        {
            int k = System.Array.BinarySearch(coords,at);
            return k < 0 ? ~k-1 : k;
        }

        // The island's query interface is fixed for the whole fit. Heights
        // still come from the exact sample point, including graded banks.
        float Level(Point p) => levels != null ? levels.Elevation(p,out _) : island.Sample(p).Y;

        V Gradient(Point p) => GroundFacts.Gradient(island,p);

        // A two-metre lattice supports the trees. At a threshold or under a
        // movable load, match the contact mesh down to its half-metre diagonal.
        // Transition fans use exactly the same edge vertices as the finer grid.
        // Each null lets the browser check its budget. The rivers are ready
        // once the last one has been taken.
        RiverBed rivers;
        IEnumerable<Chunk> FitGround(float[] x, float[] z, float[] depth, int[] cells)
        {
            rivers = null;
            var courts = Maze.For(island);
            int stride = x.Length;
            bool graded = island is ILayeredIsland { Atlas: { JointedRock: true } };
            var fine = new bool[depth.Length];
            var near = new bool[depth.Length];
            var wide = new bool[depth.Length];
            var beds = new HashSet<(int, int)>();
            void Fit(Point p)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                if (i < 1 || j < 1 || i+2 >= stride || j+2 >= z.Length) return;
                int a = j*stride+i;
                float w = x[i+1]-x[i], h = z[j+1]-z[j];
                if (Max(w,h) > 2) fine[a] = true;
            }
            foreach (var stem in island.Trees) Fit(stem.At);
            // A hill can fold back on itself inside a long valley cell.
            // Probe the missing diagonal against the same survey. Refine
            // sharp changes near the occupied banks and the open country.
            for (int j = 1; j+2 < z.Length; j++)
            for (int i = 1; i+2 < stride; i++)
            {
                int a = j*stride+i, b = a+stride;
                if (i == 1 && j % 32 == 0) yield return null;
                float span = Max(x[i+1]-x[i],z[j+1]-z[j]);
                if (fine[a] || span <= 4 || Min(Min(depth[a],depth[b]),Min(depth[b+1],depth[a+1])) > 3) continue;
                var mid = new Point((x[i]+x[i+1])*.5f,(z[j]+z[j+1])*.5f);
                float distance = Min(Min(mid.Distance(island.Port.Center),mid.Distance(island.Works.Entrance.Center)),
                                     LaneDistance(mid,141));
                // Beyond the roads both axes can cross a valley in a single
                // step. Give these patches at least the survey resolution.
                if (graded && Min(x[i+1]-x[i],z[j+1]-z[j]) >= SurveyGrid.Step) wide[a] = true;
                if (distance > 140) continue;
                float y = Level(mid);
                float error = Max(Abs(y-(vertices[a].Y+vertices[b+1].Y)*.5f),
                                  Abs(y-(vertices[b].Y+vertices[a+1].Y)*.5f));
                if (distance < 19+span*.5f || error > .21f+.008f*distance) fine[a] = true;
            }
            // Keep half-metre contact patches under the track. Its edges
            // retain the same transition fan as the working beds below.
            yield return null;
            var road = island.Road;
            for (int k = 1; k < road.Count; k++)
            {
                Point a = road[k-1], b = road[k], axis = b-a;
                int pieces = (int)Max(1,Ceiling(axis.Length));
                for (int i = 0; i <= pieces; i++)
                    Bed(a+axis*(i/(float)pieces),new Point(1.56f,1.56f));
            }
            foreach (Block wall in finishedWalls)
            {
                Point pad = wall.Half + new Point(2,2);
                int i0 = System.Math.Max(1,Cell(x,wall.Center.X-pad.X));
                int i1 = System.Math.Min(stride-3,Cell(x,wall.Center.X+pad.X));
                int j0 = System.Math.Max(1,Cell(z,wall.Center.Z-pad.Z));
                int j1 = System.Math.Min(z.Length-3,Cell(z,wall.Center.Z+pad.Z));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++) fine[j*stride+i] = true;
            }
            void Bed(Point p, Point half)
            {
                int west = (int)Floor((p.X-half.X)*.5f), east = (int)Ceiling((p.X+half.X)*.5f);
                int south = (int)Floor((p.Z-half.Z)*.5f), north = (int)Ceiling((p.Z+half.Z)*.5f);
                for (int j = south; j < north; j++)
                for (int i = west; i < east; i++) beds.Add((i,j));
                // Include a ring of two-metre cells for the change in spacing.
                int i0 = System.Math.Max(1,Cell(x,2*west-2)), i1 = System.Math.Min(stride-3,Cell(x,2*east+2));
                int j0 = System.Math.Max(1,Cell(z,2*south-2)), j1 = System.Math.Min(z.Length-3,Cell(z,2*north+2));
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++) near[j*stride+i] = fine[j*stride+i] = true;
            }
            var works = island.Works;
            foreach (Portal gate in new[] { works.Entrance, works.Lock, works.Shortcut, works.Sluice })
            {
                if (gate.HalfWidth <= 0) continue;
                Point d = gate.Outward;
                float width = gate.HalfWidth+1;
                Bed(gate.Center,new Point(3*Abs(d.X)+width*Abs(d.Z),3*Abs(d.Z)+width*Abs(d.X)));
            }
            var reach = new Point(Harbor.Reach,Harbor.Reach);
            static Point Bearing(float half) => new Point(half,half) +
                new Point(2*Foundations.Cell,2*Foundations.Cell);
            if (island is ILayeredIsland { Atlas: { } })
            {
                FitAncientBeds(Bed);
                FitGuardianBeds(Bed);
                FitFeedingBeds(Bed);
                foreach (var rock in IslandRelief.For(island).Rocks)
                {
                    if (rock.Joints == null) continue;
                    float width = rock.Radius+.25f;
                    Bed(rock.Center,new Point(width,width));
                }
            }
            FitFarmBeds(Bed);
            if (works.Lock.HalfWidth > 0)
            {
                Bed(works.Pan,Bearing(Foundations.PanHalf));
                Bed(works.Ballast,reach);
            }
            if (works.Sluice.HalfWidth > 0)
            {
                Bed(works.Chest,Chest.WorldHalf(works)+reach);
                Bed(works.Plate,Bearing(Foundations.PlateHalf));
                Bed(works.Barrel,reach);
                Bed(works.Fruit,reach);
                Bed(works.Latch,reach);
            }

            yield return null;
            bool[] inland = Headwaters(x,z,fine,Bed);
            BankSites survey = null;
            if (inland != null)
            {
                survey = new BankSites(this,x,z,fine,inland);
                foreach (var rest in Soundings(survey,x,z,graded ? depth : null)) yield return rest;
            }
            yield return null;
            SurveyHollows(x,z,Bed);
            rivers = inland == null ? null : new RiverBed(depth.Length);
            int catchment = -1;
            RiverBed.Sounding WaterAt(int i) => new RiverBed.Sounding(vertices[i],stages[i]);
            bool opening = false;
            bool measured = false;
            // A straight line on the boat grid can miss a narrow ridge
            // in the rotated land survey. Share each split across the
            // two incident faces, before fitting banks and cutting caves.
            var frame = island.Frame;
            // Every edge a face accepts stays an edge of everything inside it.
            // Corners later placed beside one must not hang a fold on it (Folds).
            var accepted = new EdgeStack();
            var heads = new MeshPages<int>();
            // Edge numbers keep increasing even when their storage is
            // reused. A shared boundary can refer to the preceding row,
            // never an earlier one. Leave the mesh and its indices intact.
            var previous = new MeshPages<SplitEdge>();
            var decided = new MeshPages<SplitEdge>();
            int retired = 0, offset = 0;
            int enclosing = 0;
            void TerrainFace(int a, int b, int c)
            {
                if (graded)
                {
                    int start = accepted.Count, outer = enclosing;
                    int d = Cut(a,b,outer), e = Cut(b,c,outer), f = Cut(c,a,outer);
                    if (d >= 0 || e >= 0 || f >= 0)
                    {
                        Accept(a,b,d); Accept(b,c,e); Accept(c,a,f);
                        enclosing = start;
                        if (d >= 0 && e >= 0 && f >= 0)
                        {
                            TerrainFace(a,d,f); TerrainFace(d,b,e);
                            TerrainFace(f,e,c); TerrainFace(d,e,f);
                        }
                        else if (d >= 0 && f < 0) Divide(a,b,c,d,e);
                        else if (e >= 0 && d < 0) Divide(b,c,a,e,f);
                        else Divide(c,a,b,f,d);
                        enclosing = outer;
                        accepted.Count = start;
                        return;
                    }
                }
                if (measured) survey.Split(a,b,c);
                else Emit(a,b,c);
            }
            // An edge on the boundary of the enclosing face also borders faces
            // outside it, which cannot see what is accepted in here. Only the
            // diagonals made inside it are tested, so both faces that share
            // one reach the same answer.
            int Cut(int a, int b, int outer = int.MaxValue)
            {
                // The lookup and the geometric test use the same direction,
                // including when a child face meets this boundary again.
                if (a > b) (a,b) = (b,a);
                while (heads.Count <= b) heads.Add(0);
                int first = heads[b];
                for (int id = first; id > retired;)
                {
                    ref readonly var edge = ref (id > offset
                        ? ref decided[id - offset - 1]
                        : ref previous[id - retired - 1]);
                    if (edge.Other == a) return edge.Cut;
                    id = edge.Next;
                }
                int made = Crease(a,b,outer);
                // No older row can share this edge. A cut of -1 records
                // a decision to keep it intact on both faces.
                decided.Add(new SplitEdge(a,made,first));
                heads[b] = offset + decided.Count;
                return made;
            }
            void Accept(int a, int b, int cut)
            {
                if (cut >= 0)
                {
                    Accept(a,cut,Cut(a,cut));
                    Accept(cut,b,Cut(cut,b));
                    return;
                }
                var v = vertices[a]; var w = vertices[b];
                accepted.Push(new Edge(new Point(v.X,v.Z),new Point(w.X,w.Z),v.Y,w.Y));
            }
            bool OnBoundary(Point p, int from)
            {
                for (int i = from; i < accepted.Count; i++)
                {
                    ref Edge e = ref accepted.Edges[i];
                    Point ab = e.B-e.A, rel = p-e.A;
                    if ((rel-ab*Rules.Clamp(rel.Dot(ab)/Max(.00001f,ab.Squared),0,1)).Length < .0001f) return true;
                }
                return false;
            }
            void Divide(int a, int b, int c, int d, int e)
            {
                if (e < 0)
                {
                    TerrainFace(a,d,c);
                    TerrainFace(d,b,c);
                    return;
                }
                TerrainFace(d,b,e);
                if (Separation(d,c) < Separation(a,e))
                {
                    TerrainFace(a,d,c);
                    TerrainFace(d,e,c);
                }
                else
                {
                    TerrainFace(a,d,e);
                    TerrainFace(a,e,c);
                }
            }
            float Separation(int a, int b)
            {
                ref readonly var v = ref vertices[a];
                ref readonly var w = ref vertices[b];
                float u = v.X-w.X, t = v.Z-w.Z;
                return u*u+t*t;
            }
            int Crease(int a, int b, int outer)
            {
                // Halves and quarters on the same 1/1024 m lattice preserve collinearity
                // through recursion, even on the long thin transition faces.
                ref readonly var v = ref vertices[a];
                ref readonly var w = ref vertices[b];
                float u = w.X-v.X, t = w.Z-v.Z;
                float length2 = u*u+t*t, cover = Min(stages[a]-v.Y,stages[b]-w.Y);
                if (length2 < .13f*.13f || cover >= 3) return -1;
                // Count half-edge steps of 1/1024 m. Whole steps permit
                // a midpoint. Even counts on both axes permit quarters.
                float xSteps = u*512, zSteps = t*512;
                int ix = (int)xSteps, iz = (int)zSteps;
                if (ix != xSteps || iz != zSteps) return -1;
                Point p = new Point(v.X,v.Z), q = new Point(w.X,w.Z), d = q-p;
                Point start = frame.ToGeographic(p), end = frame.ToGeographic(q);
                float ya = v.Y, dy = w.Y-ya, error = courts != null && courts.Contains(p+d*.5f) ? PavedTolerance : HeightTolerance, split = 0;
                // The four-metre samples meet on both axes and one of
                // the two diagonals. Occupied grades can bend between them.
                Plane(start.X,end.X);
                Plane(start.Z,end.Z);
                Plane(start.X-start.Z,end.X-end.Z);
                Plane(start.X+start.Z,end.X+end.Z);
                if (split == 0) Check(.5f);
                // Beds and banks were cut into the courts between those planes.
                if (split == 0 && error == PavedTolerance) { Check(.25f); Check(.75f); }
                if (split == 0) return -1;
                float fraction = .5f;
                if (length2 <= 9 && ((ix | iz) & 1) == 0)
                    fraction = split < 1f/3 ? .25f : split > 2f/3 ? .75f : .5f;
                float px = v.X+u*fraction, pz = v.Z+t*fraction;
                // Only a proposed cut can fold a face. The candidate
                // search above never changes the accepted boundary.
                if (outer < accepted.Count &&
                    !OnBoundary(new Point((v.X+w.X)*.5f,(v.Z+w.Z)*.5f),outer) &&
                    Folds(new Point(px,pz))) return -1;
                return Extra(px,pz);

                void Check(float at)
                {
                    Point sample = p+d*at;
                    float y = Level(sample);
                    float y0 = ya+dy*at;
                    if (Max(y,y0) < Harbor.Sea-.7f && cover > .5f) return;
                    float e = Abs(y-y0);
                    if (e <= error) return;
                    error = e; split = at;
                }
                void Plane(float from, float to)
                {
                    float edge = (Floor(Min(from,to)/SurveyGrid.Step)+1)*SurveyGrid.Step;
                    for (; edge < Max(from,to); edge += SurveyGrid.Step)
                        Check((edge-from)/(to-from));
                }
            }
            // An accepted edge lies within HeightTolerance of the surface, and
            // the faces beside it keep it straight. A corner at the surface
            // height a hair from that edge would hang a wall of the edge's own
            // error across the gap: vertical at a millimetre, with the fold
            // facing away from every light. Refuse the split.
            bool Folds(Point at)
            {
                float run = float.MaxValue, along = 0;
                var edge = default(Edge);
                for (int i = 0; i < accepted.Count; i++)
                {
                    ref Edge e = ref accepted.Edges[i];
                    Point ab = e.B-e.A, rel = at-e.A;
                    float t = Rules.Clamp(rel.Dot(ab)/Max(.00001f,ab.Squared),0,1);
                    float d = (rel-ab*t).Length;
                    if (d >= run) continue;
                    run = d; edge = e; along = t;
                }
                if (run >= HeightTolerance/MaxFold) return false;
                float drift = Abs(Level(edge.A+(edge.B-edge.A)*along)-(edge.Ya+along*(edge.Yb-edge.Ya)));
                return drift > run*MaxFold;
            }
            void Emit(int a, int b, int c)
            {
                if (catchment >= 0) rivers.Add(catchment,WaterAt(a),WaterAt(b),WaterAt(c));
                if (opening) hollows.Split(a,b,c);
                else GroundFace(a,b,c);
            }

            // A patch only introduces points inside its closed cell, including
            // those on a bank or crease. Only the points on the northern
            // edge can therefore occur on the following row.
            var points = new Lookup();
            var border = new Lookup();
            float northEdge = 0;
            int Extra(float px, float pz)
            {
                Point point = new Point(px,pz);
                var added = pz == northEdge ? border : points;
                ulong key = Lookup.At(point);
                if (added.Find(key,out int id)) return id;
                V up = Gradient(point);
                var s = island.Sample(point);
                id = GroundCorner(s,point,up);
                added.Add(key,id);
                return id;
            }

            if (survey != null) survey.Attach(vertices,Extra,Emit);

            // The longest survey interval is 64 m. Keep one bit per
            // interior two-metre station. A road or tree many metres
            // away can force one axis to half metres while the other
            // crosses a whole hillside. Fit both sides of that strip
            // from the same survey, in the same direction on each side.
            float[] bank = graded ? new float[33] : null;
            // Adjacent patches meet along the same measured profile.
            // One row plus the last vertical edge is enough to reuse
            // both sides. Check the start index in case a bed intervenes.
            var profiles = graded ? new (int start, uint cuts)[stride+1] : null;
            uint Profile(int a, int b, int count, bool vertical)
            {
                if (!graded || count < 2) return 0;
                ref var edge = ref profiles[vertical ? stride : a % stride];
                if (edge.start == a) return edge.cuts;
                var start = vertices[a];
                Point p = new Point(start.X,start.Z);
                Point step = vertical ? new Point(0,2) : new Point(2,0);
                bank[0] = start.Y;
                bank[count] = vertices[b].Y;
                bool seen = depth[a] <= 3 || depth[b] <= 3;
                for (int k = 1; k < count; k++)
                {
                    bank[k] = Level(p+step*k);
                    seen |= bank[k] >= Harbor.Sea-3;
                }
                edge = (a,seen ? Split(0,count) : 0u);
                return edge.cuts;
            }
            // Preserve the largest height discrepancy first. Both sides
            // of a seam see the same profile and retain the same corners.
            uint Split(int lo, int hi)
            {
                float slope = (bank[hi]-bank[lo])/(hi-lo);
                int m = -1;
                float worst = .11f;
                for (int k = lo+1; k < hi; k++)
                {
                    float e = Abs(bank[k]-bank[lo]-slope*(k-lo));
                    if (e <= worst) continue;
                    worst = e;
                    m = k;
                }
                return m < 0 ? 0 : (1u << m) | Split(lo,m) | Split(m,hi);
            }

            bool OnBed(float px, float pz) => beds.Contains(((int)Floor(px*.5f),(int)Floor(pz*.5f)));
            int Patch(int a, int b, int c, int d, bool contact, int firstRow = 0)
            {
                float x0 = vertices[a].X, z0 = vertices[a].Z;
                float w = vertices[c].X-x0, h = vertices[c].Z-z0;
                float spacing = contact ? Foundations.Cell : 2;
                int nx = System.Math.Max((int)(w/spacing),1), nz = System.Math.Max((int)(h/spacing),1);
                int AtGrid(int k, int l)
                {
                    if (k == 0 && l == 0) return a;
                    if (k == 0 && l == nz) return b;
                    if (k == nx && l == nz) return c;
                    if (k == nx && l == 0) return d;
                    return Extra(x0+k*w/nx,z0+l*h/nz);
                }
                if (contact ? OnBed(x0,z0) : fine[a])
                {
                    // Each two-metre station can reach a finer bed or
                    // the mouth of a cave. Stop only between complete
                    // rows. The next row reuses the same bank and cuts.
                    int end = contact || !(near[a] || opening) ? nz : System.Math.Min(nz,firstRow+4);
                    for (int row = firstRow; row < end; row++)
                    for (int col = 0; col < nx; col++)
                    {
                        int lo = AtGrid(col,row), hi = AtGrid(col+1,row+1);
                        int nw = AtGrid(col,row+1), se = AtGrid(col+1,row);
                        if (contact)
                        {
                            TerrainFace(lo,nw,se); TerrainFace(se,nw,hi);
                        }
                        else if (near[a]) Patch(lo,nw,hi,se,true);
                        else
                        {
                            TerrainFace(lo,nw,hi); TerrainFace(lo,hi,se);
                        }
                    }
                    return end == nz ? 0 : end;
                }
                if (graded && !contact && wide[a])
                {
                    catchment = a;
                    for (int j = 0; j < nz; j += 2)
                    for (int i = 0; i < nx; i += 2)
                        Square(AtGrid(i,j),AtGrid(i,j+2),AtGrid(i+2,j+2),AtGrid(i+2,j),i,j);
                    return 0;
                }
                // Stitch the four-metre face to adjacent two-metre
                // profiles before testing both sides for a change of grade.
                void Square(int sw, int nw, int ne, int se, int i, int j)
                {
                    float cx = x0+2*i+2, cz = z0+2*j+2;
                    int west  = i == 0 && fine[a-1] ? Extra(cx-2,cz) : -1;
                    int north = j+2 == nz && fine[b] ? Extra(cx,cz+2) : -1;
                    int east  = i+2 == nx && fine[d] ? Extra(cx+2,cz) : -1;
                    int south = j == 0 && fine[a-stride] ? Extra(cx,cz-2) : -1;
                    if (west < 0 && east < 0 && north < 0 && south < 0)
                    {
                        TerrainFace(sw,nw,ne); TerrainFace(sw,ne,se);
                        return;
                    }
                    int mid = Extra(cx,cz);
                    Attach(sw,west,nw); Attach(nw,north,ne);
                    Attach(ne,east,se); Attach(se,south,sw);
                    void Attach(int m, int cut, int n)
                    {
                        if (cut < 0) TerrainFace(m,n,mid);
                        else { TerrainFace(m,cut,mid); TerrainFace(cut,n,mid); }
                    }
                }

                uint EdgeCuts(int lo, int hi, int count, int neighbour, bool vertical, float px, float pz)
                {
                    if (count <= 1) return 0;
                    if (contact) return OnBed(px,pz) ? uint.MaxValue : 0;
                    if (fine[neighbour]) return uint.MaxValue;
                    if (wide[neighbour]) return 0x55555555u; // every second station
                    return Profile(lo,hi,count,vertical);
                }
                uint left = EdgeCuts(a,b,nz,a-1,true,x0-.5f*Foundations.Cell,z0);
                uint right = EdgeCuts(d,c,nz,d,true,vertices[c].X,z0);
                uint south = EdgeCuts(a,d,nx,a-stride,false,x0,z0-.5f*Foundations.Cell);
                uint north = EdgeCuts(b,c,nx,b,false,x0,vertices[c].Z);
                if ((left | right | south | north) == 0)
                {
                    if (!contact && !measured && depth[a] > 3 && depth[b] > 3 && depth[c] > 3 && depth[d] > 3) return 0;
                    TerrainFace(a,b,c); TerrainFace(a,c,d);
                    return 0;
                }
                // A new bank edge must also split the water on both sides.
                if (graded && !contact && rivers != null) catchment = a;
                if (graded && !contact && (nx == 1 || nz == 1) && Max(nx,nz) >= 2)
                {
                    // Join the opposite profiles in increasing distance
                    // along the strip. Nothing in the middle is sampled.
                    bool vertical = nx == 1;
                    int n = vertical ? nz : nx;
                    uint first = vertical ? left : north, second = vertical ? right : south;
                    int lo = vertical ? a : b, hi = vertical ? d : a;
                    for (int k = 1; k <= n; k++)
                    {
                        if (k == n || (first & (1u << k)) != 0)
                        {
                            int next = vertical ? AtGrid(0,k) : AtGrid(k,1);
                            TerrainFace(lo,next,hi);
                            lo = next;
                        }
                        if (k == n || (second & (1u << k)) != 0)
                        {
                            int next = vertical ? AtGrid(1,k) : AtGrid(k,0);
                            TerrainFace(lo,next,hi);
                            hi = next;
                        }
                    }
                    return 0;
                }
                int center = Extra(x0+w*.5f,z0+h*.5f);
                int previous = a;
                void Edge(int next)
                {
                    TerrainFace(previous,next,center);
                    previous = next;
                }
                for (int k = 1; k < nz; k++)
                    if ((left & (1u << k)) != 0) Edge(AtGrid(0,k));
                Edge(b);
                for (int k = 1; k < nx; k++)
                    if ((north & (1u << k)) != 0) Edge(AtGrid(k,nz));
                Edge(c);
                for (int k = nz-1; k > 0; k--)
                    if ((right & (1u << k)) != 0) Edge(AtGrid(nx,k));
                Edge(d);
                for (int k = nx-1; k > 0; k--)
                    if ((south & (1u << k)) != 0) Edge(AtGrid(k,0));
                Edge(a);
                return 0;
            }
            yield return null;
            for (int j = 1; j+2 < z.Length; j++)
            {
                northEdge = z[j+1];
                int start = indices.Count;
                for (int i = 1; i+2 < stride; i++)
                {
                    int a = j*stride+i, b = a+stride;
                    if (cells != null) cells[a] = indices.Count;
                    // A fitted neighbour also splits the edge of a transition
                    // fan. Include that cell to keep both sides of a wet edge.
                    float shoal = Min(Min(depth[a],depth[a+1]),Min(depth[b],depth[b+1]));
                    catchment = inland != null && ((graded && shoal < 3) || inland[a] || fine[a] ||
                                fine[a-1] || fine[a+1] || fine[a-stride] || fine[b]) ? a : -1;
                    opening = hollows != null && hollows.Select(a);
                    measured = survey != null && survey.Present(a);
                    int row = 0;
                    while ((row = Patch(a,b,b+1,a+1,false,row)) != 0)
                    {
                        yield return null;
                        start = indices.Count;
                    }
                    if (cells != null) cells[a+1] = indices.Count;
                    // A single row can cross many tightly fitted banks.
                    if (indices.Count-start >= 3*2048)
                    {
                        yield return null;
                        start = indices.Count;
                    }
                }
                // The next strip starts at this border. Retire links by
                // number before reusing the older strip's pages.
                (points,border) = (border,points);
                border.Clear();
                retired = offset;
                offset += decided.Count;
                (previous,decided) = (decided,previous);
                decided.Clear();
                yield return null;
            }
            hollows?.Stain();
            SeatTimber();
            // Finish whole faces. A folded corner gets a new index, so
            // the next batch still sees its original shared vertices.
            const int batch = 3*8192;
            for (int first = 0; first < indices.Count; first += batch)
            {
                yield return null;
                FinishGround(first,System.Math.Min(first+batch,indices.Count));
            }
            yield return null;
        }

        // Face ranges survive bank cuts and corner packing. Intersect the
        // rendered triangle in this cell, including the finer contact fans.
        internal readonly partial struct GroundGrid
        {
            readonly Chunk ground;
            readonly float[] x, z;
            readonly int[] cells;

            readonly Surface[] samples;
            readonly float[] surveyedStages;
            readonly bool[] wet;
            readonly RiverBed rivers;

            // A distant survey interval spans up to 64 metres. A fitted road
            // can divide one such cell into thousands of triangles. The fitting
            // order keeps neighbouring faces together. Index their extents on
            // first use and always visit candidates in the original order.
            readonly Dictionary<int, FaceBounds[]> groups;

            readonly struct FaceBounds
            {
                public const int Step = 8 * 3;
                public readonly float Left, Right, South, North;
                public FaceBounds(Chunk ground, int first, int end)
                {
                    Left = South = float.PositiveInfinity;
                    Right = North = float.NegativeInfinity;
                    for (int i = first; i < end; ++i)
                    {
                        ref readonly var v = ref ground.Vertices[ground.Indices[i]];
                        if (v.X < Left) Left = v.X;
                        if (v.X > Right) Right = v.X;
                        if (v.Z < South) South = v.Z;
                        if (v.Z > North) North = v.Z;
                    }
                }
            }

            struct FaceSearch
            {
                readonly FaceBounds[] bounds;
                readonly float left, right, south, north;
                readonly int end;
                int at, limit, group;

                public FaceSearch(FaceBounds[] bounds, int first, int end, float x0, float x1, float z0, float z1)
                {
                    this.bounds = bounds;
                    at = first;
                    this.end = end;
                    limit = bounds == null ? end : first;
                    group = 0;
                    left = x0; right = x1; south = z0; north = z1;
                }

                public bool Next(out int index)
                {
                    while (at >= limit)
                    {
                        if (at >= end) { index = 0; return false; }
                        ref readonly var box = ref bounds[group++];
                        limit = System.Math.Min(end, at + FaceBounds.Step);
                        if (box.Left > right || box.Right < left || box.South > north || box.North < south)
                            at = limit;
                    }
                    index = at;
                    at += 3;
                    return true;
                }
            }

            FaceSearch Within(int cell, float x0, float x1, float z0, float z1)
            {
                int first = cells[cell], end = cells[cell + 1];
                FaceBounds[] bounds = null;
                if (end - first > 3 * FaceBounds.Step && !groups.TryGetValue(cell, out bounds))
                {
                    bounds = new FaceBounds[(end - first + FaceBounds.Step - 1) / FaceBounds.Step];
                    for (int j = 0; j < bounds.Length; j++)
                    {
                        int start = first + j * FaceBounds.Step;
                        bounds[j] = new FaceBounds(ground, start, System.Math.Min(start + FaceBounds.Step, end));
                    }
                    groups.Add(cell, bounds);
                }
                return new FaceSearch(bounds, first, end, x0, x1, z0, z1);
            }

            internal bool GroundPlane(int cell, Point p, out V foot, out V up)
            {
                static V Corner(in Vertex v) => new V(v.X,v.Y,v.Z);
                var faces = Within(cell, p.X, p.X, p.Z, p.Z);
                while (faces.Next(out int i))
                {
                    V a = Corner(ground.Vertices[ground.Indices[i]]);
                    V b = Corner(ground.Vertices[ground.Indices[i+1]]);
                    V c = Corner(ground.Vertices[ground.Indices[i+2]]);
                    if (!HeightOn(a,b,c,p,out float y)) continue;
                    foot = At(p,y);
                    up = V.Normalize(V.Cross(b-a,c-a));
                    return true;
                }
                foot = up = default;
                return false;
            }

            public GroundGrid(Chunk ground, float[] x, float[] z, int[] cells, Surface[] samples, bool[] wet,
                              RiverBed rivers = null, float[] surveyedStages = null)
            {
                this.ground = ground;
                this.x = x;
                this.z = z;
                this.cells = cells;
                this.samples = samples; this.wet = wet; this.surveyedStages = surveyedStages;
                this.rivers = rivers;
                groups = new Dictionary<int, FaceBounds[]>();
            }

            // The ground transition fans and water sheet can have different
            // diagonals. Measure both at the root. A dry corner adjoining a
            // stream terminates just inside the soil at the highest wet reach.
            public bool Bearing(Point p, out V foot, out V up, out float depth)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                depth = 0;
                foot = up = default;
                if (i < 1 || i+2 >= x.Length || j < 1 || j+2 >= z.Length) return false;
                int sw = j*x.Length+i, nw = sw+x.Length, ne = nw+1, se = sw+1;
                if (!GroundPlane(sw,p,out foot,out up)) return false;
                if (rivers != null && rivers.Covers(sw)) depth = rivers.Depth(sw,foot);
                else if (wet[sw] || wet[nw] || wet[ne] || wet[se])
                {
                    float u = (p.X-x[i])/(x[i+1]-x[i]), v = (p.Z-z[j])/(z[j+1]-z[j]);
                    float stage = WaterStage(sw)*(1-Max(u,v)) + WaterStage(ne)*Min(u,v) +
                                  WaterStage(v > u ? nw : se)*Abs(u-v);
                    depth = Max(0,stage-foot.Y);
                }
                return true;
            }

            internal float WaterStage(int id)
            {
                if (surveyedStages != null) return surveyedStages[id];
                var s = samples[id];
                if (rivers != null || wet[id]) return Max(Harbor.Sea,s.Water);
                float highest = Harbor.Sea;
                int j = id/x.Length, k = id%x.Length;
                for (int row = System.Math.Max(0,j-1); row <= System.Math.Min(z.Length-1,j+1); row++)
                for (int col = System.Math.Max(0,k-1); col <= System.Math.Min(x.Length-1,k+1); col++)
                {
                    int other = row*x.Length+col;
                    if (wet[other]) highest = Max(highest,samples[other].Water);
                }
                return Max(Harbor.Sea,Min(s.Y-.018f,highest));
            }

            internal float Lowest(Point center, float radius)
            {
                float floor = float.PositiveInfinity;
                int west = Cell(x,center.X-radius), east = Cell(x,center.X+radius);
                int south = Cell(z,center.Z-radius), north = Cell(z,center.Z+radius);
                for (int j = south; j <= north; j++)
                for (int i = west; i <= east; i++)
                {
                    if (i < 1 || i+2 >= x.Length || j < 1 || j+2 >= z.Length) continue;
                    int cell = j*x.Length+i;
                    var faces = Within(cell, center.X-radius, center.X+radius, center.Z-radius, center.Z+radius);
                    while (faces.Next(out int k))
                    {
                        Vertex a = ground.Vertices[ground.Indices[k]], b = ground.Vertices[ground.Indices[k+1]];
                        Vertex c = ground.Vertices[ground.Indices[k+2]];
                        if (Max(a.X,Max(b.X,c.X)) < center.X-radius || Min(a.X,Min(b.X,c.X)) > center.X+radius ||
                            Max(a.Z,Max(b.Z,c.Z)) < center.Z-radius || Min(a.Z,Min(b.Z,c.Z)) > center.Z+radius) continue;
                        floor = Min(floor,Min(a.Y,Min(b.Y,c.Y)));
                    }
                }
                return floor;
            }

            public bool Bearing(Point p, out V foot, out V up)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                if (i >= 1 && i+2 < x.Length && j >= 1 && j+2 < z.Length)
                    return GroundPlane(j*x.Length+i,p,out foot,out up);
                foot = up = default;
                return false;
            }
        }

        // An edge is sometimes much shorter than the distance from the
        // third vertex. Use three independent signed areas so both sides
        // accept a point on the common edge, including a narrow return path.
        static double Turn(Point a, Point b, Point p) =>
            ((double)b.Z-a.Z)*((double)p.X-a.X)-((double)b.X-a.X)*((double)p.Z-a.Z);

        static bool HeightOn(V a, V b, V c, Point p, out float y)
        {
            Point u = new Point(a.X,a.Z), v = new Point(b.X,b.Z), w = new Point(c.X,c.Z);
            y = 0;
            double wa = Turn(v,w,p);
            if (wa < 0) return false;
            double wb = Turn(w,u,p);
            if (wb < 0) return false;
            double wc = Turn(u,v,p);
            if (wc < 0 || wa+wb+wc <= 0) return false;
            y = (float)((wa*a.Y + wb*b.Y + wc*c.Y)/(wa+wb+wc));
            return true;
        }

        // A face folded back across a slope may see the back of a shared
        // normal. Give just that corner a new normal, preserving the common
        // edge and the exact stage. A narrow return must not turn the whole
        // neighbouring bank towards the sky.
        void FinishGround(int first, int end)
        {
            static V Position(in Vertex v) => new V(v.X,v.Y,v.Z);
            void Limit(int corner, int index, in Vertex v, V face)
            {
                float across = v.NX*face.X+v.NZ*face.Z;
                float rise = v.NY*face.Y;
                if (across+rise >= 0) return;
                V n = V.Normalize(face);
                if (stages != null)
                {
                    while (stages.Count < vertices.Count) stages.Add(float.MinValue);
                    stages.Add(stages[index]);
                }
                indices[corner] = vertices.Count;
                vertices.Add(new Vertex(v,n));
            }
            for (int k = first; k < end; k += 3)
            {
                int i = indices[k], j = indices[k+1], l = indices[k+2];
                ref readonly var v = ref vertices[i];
                ref readonly var w = ref vertices[j];
                ref readonly var u = ref vertices[l];
                V a = Position(v), b = Position(w), c = Position(u);
                V face = V.Cross(b-a,c-a);
                Limit(k,i,v,face); Limit(k+1,j,w,face); Limit(k+2,l,u,face);
                if (loose.Count == 0) continue;
                PlaceFragments(i,a,b,c,face);
                PlaceFragments(j,b,c,a,face);
                PlaceFragments(l,c,a,b,face);
            }
        }
    }
}
