using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The occupied survey and the terrain patches rotate independently.
        // A surveyed low point can vanish between all four terrain corners.
        // Preserve the measured vertices of the drainage and active ground
        // routes before separating the dry bed, wet triangles and cut bank.
        IEnumerable<Chunk> Soundings(BankSites sites, float[] x, float[] z, float[] depth)
        {
            for (int i = 0; i < geology.Cells.Count; i++)
            {
                if (i % 8192 == 0) yield return null;
                var s = geology[i];
                if ((s.Form & Landform.Sea) != 0 || (s.Depth <= 0 && depth == null)) continue;
                Point p = island.Frame.ToWorld(SurveyGrid.At(i));
                // All four boat-frame corners may be soundings several
                // metres under water even when a surveyed spur rises
                // above the tide between them.
                if (s.Depth <= 0)
                {
                    int col = Cell(x,p.X), row = Cell(z,p.Z);
                    if (col < 1 || row < 1 || col+2 >= x.Length || row+2 >= z.Length) continue;
                    int a = row*x.Length+col, b = a+x.Length;
                    if (Min(Min(depth[a],depth[a+1]),Min(depth[b],depth[b+1])) > 3 && Level(p) >= Harbor.Sea)
                        sites.Add(p);
                    continue;
                }
                sites.Add(p);
                if ((s.Form & Landform.Channel) == 0 || s.Downstream < 0 || geology[s.Downstream].Depth <= 0)
                    continue;
                // Quarter-metre checks follow the occupied bed between
                // survey gauges, including the final approach to the sea.
                Point q = island.Frame.ToWorld(SurveyGrid.At(s.Downstream));
                sites.Link(p,q);
                sites.Add(q);
                for (int k = 1; k < 16; k++) sites.Add(p+(q-p)*(k/16f),false);
            }
            int stones = 0;
            foreach (var rock in IslandRelief.For(island).Rocks)
            {
                if (stones++ % 64 == 0) yield return null;
                if (rock.Joints == null) continue;
                // Sample each support and every possible crease of the
                // rotated survey it crosses. The active diagonal can
                // change at a bend in a stream.
                sites.Add(rock.Center);
                sites.Wake(rock);
                for (int side = 0; side < rock.Sides; side++)
                {
                    Point edge = rock.Edge(side);
                    sites.Add(edge,pitch:BankSites.Toe);
                    Point next = rock.Edge(side+1);
                    sites.Link(edge,next,pitch:BankSites.Toe);
                    Point a = island.Frame.ToGeographic(edge);
                    Point b = island.Frame.ToGeographic(next);
                    Bend(a.X,b.X);
                    Bend(a.Z,b.Z);
                    Bend(a.X-a.Z,b.X-b.Z);
                    Bend(a.X+a.Z,b.X+b.Z);
                    void Bend(float from, float to)
                    {
                        float station = (Floor(Min(from,to)/SurveyGrid.Step)+1)*SurveyGrid.Step;
                        for (; station < Max(from,to); station += SurveyGrid.Step)
                            sites.Add(edge+(next-edge)*((station-from)/(to-from)),pitch:BankSites.Toe);
                    }
                }
            }
            yield return null;
            foreach (var tree in island.Trees) sites.Add(tree.At);
            // A plant-only survey can contain pollinator homes without
            // the travel records needed to resolve occupied wildlife routes.
            if (refuges == null && ((ILayeredIsland)island).Atlas.Wildlife?.Map.Sites.Count > 0)
                SurveyRefuges(null);
            if (refuges == null) yield break;
            var shallows = new HashSet<int>();
            foreach (var area in refuges)
            {
                if (area == null) continue;
                foreach (var r in area.Homes)
                {
                    yield return null;
                    Path(r.Food,r.Species.Length);
                    Path(r.Water,r.Species.Length);
                    if (r.DrinkingAt is Point lip) Pool(lip,r.DrinkingSource.Value,r.Colony.Water);
                    for (int j = 0; j < r.BedCount; ++j) Path(r.Bed(j),r.Species.Length);
                }
            }

            void Pool(Point lip, Point pool, int cell)
            {
                // A lone wet vertex can leave a detached puddle. Continue
                // the measured bed and sheet from the lip to its source.
                sites.Add(lip,pitch:BankSites.Toe);
                sites.Link(lip,pool,pitch:BankSites.Toe,tolerance:.002f);
                // Use the same 12 cm intervals as the trail. On the first
                // half metre resolve the underside of small muzzles too.
                // Only the lip needs the finer lattice. Regular stations
                // leave more exact intervals for cutting narrow overlaps.
                int n = (int)Ceiling(pool.Distance(lip)/.12f);
                for (int i = 1; i < 3*n; i += i < 12 ? 1 : 3)
                    sites.Add(lip+(pool-lip)*(i/(3f*n)),false,tolerance:.002f);
                // A shallow pool can fit inside one terrain square. Resolve
                // the first metre along the rotated survey axes and creases
                // once, even if several herds use the same water.
                if (geology[cell].Depth >= .16f || !shallows.Add(cell)) return;
                Point north = island.Frame.North;
                for (int j = -1; j <= 1; ++j)
                for (int k = -1; k <= 1; ++k)
                {
                    if (j == 0 && k == 0) continue;
                    Point ray = north*j+north.Right*k;
                    sites.Link(pool,pool+ray,tolerance:.004f);
                    sites.Add(pool+ray*.5f,false,tolerance:.004f);
                }
            }

            void Path(WildTrail path, float length)
            {
                // Inside the usual tolerance a walking insect can vanish.
                // Bound contact error by a fraction of its own body size.
                float tread = length*.15f;
                for (int i = 0; i < path.Count; i++)
                {
                    var step = path[i];
                    bool air = step.Support is WildSupport.Air or WildSupport.Perch;
                    if (!air) sites.Add(step.At,i == 0 || i+1 == path.Count,tolerance:tread);
                    if (i == 0) continue;
                    var from = path[i-1];
                    if (!air && from.Support is not (WildSupport.Air or WildSupport.Perch))
                        sites.Link(from.At,step.At,tolerance:tread);
                    else
                    {
                        // Compare a flight with the original bank before
                        // grading it. Only refine where the nearest bank
                        // could cover the animal or its drinking surface.
                        Point mid = (from.At+step.At)*.5f;
                        float low = Min(from.Y,step.Y)-length*.25f;
                        if (Above(from.At,low) && Above(step.At,low) && Above(mid,low)) continue;
                        sites.Add(from.At,i == 1);
                        sites.Add(step.At,i+1 == path.Count);
                        sites.Add(mid,false);
                        sites.Link(from.At,step.At);
                    }
                }
                if (path.Inbound != path) Path(path.Inbound,length);
            }

            // Compare both diagonals. A neighbouring patch can split the
            // opposite edge and change the diagonal in the final fan.
            bool Above(Point p, float y)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                if (i < 1 || j < 1 || i+2 >= x.Length || j+2 >= z.Length) return true;
                float u = (p.X-x[i])/(x[i+1]-x[i]), v = (p.Z-z[j])/(z[j+1]-z[j]);
                int cell = j*x.Length+i, north = cell+x.Length;
                float sw = vertices[cell].Y, se = vertices[cell+1].Y;
                float nw = vertices[north].Y, ne = vertices[north+1].Y;
                float twist = sw+ne-se-nw;
                float upper = sw+(se-sw)*u+(nw-sw)*v+
                              twist*(twist > 0 ? Min(u,v) : Max(0,u+v-1));
                return y > upper;
            }
        }

        sealed class BankSites
        {
            // Check the highest residual first. Committing every waypoint
            // as a vertex would subdivide long, already planar reaches.
            const float Station = .00045f, Wet = .008f, Dry = .015f;
            readonly Workshop art;
            readonly struct Spot
            {
                public readonly Point At, To;
                public readonly float Y, Water, Error;
                public bool Segment => !At.Equals(To);
                public Spot(Point p, Point q, IIsland chart, bool fixedPoint, bool rim, float tolerance)
                {
                    At = p; To = q;
                    if (!p.Equals(q)) { Y = Water = 0; Error = rim ? -1 : tolerance; return; }
                    float water;
                    if (chart is IIslandLevels levels) Y = levels.Elevation(p,out water);
                    else { var s = chart.Sample(p); Y = s.Y; water = s.Water; }
                    Water = Max(Harbor.Sea,water);
                    // A contact pin carries pigment too, even on level water.
                    Error = rim ? -1 : fixedPoint ? Station : Min(tolerance, Water > Y ? Wet : Dry);
                }

                public float Residual(float bed, float water)
                {
                    float error = Abs(bed-Y);
                    if (bed < water || Y < Water) error = Max(error,Abs(water-Water));
                    return error-Error;
                }
            }

            readonly float[] x, z;
            readonly bool[] fine, inland, present;
            readonly Dictionary<(int,int),List<Spot>> bins = new Dictionary<(int,int),List<Spot>>();
            MeshPages<Vertex> vertices;
            Func<float,float,int> extra;
            Action<int,int,int> face;

            internal BankSites(Workshop art, float[] x, float[] z, bool[] fine, bool[] inland)
            {
                this.art = art; this.x = x; this.z = z; this.fine = fine; this.inland = inland;
                present = new bool[fine.Length];
            }

            internal void Attach(MeshPages<Vertex> vertices, Func<float,float,int> extra, Action<int,int,int> face)
            {
                this.vertices = vertices;
                this.extra = extra;
                this.face = face;
            }

            internal bool Present(int cell) => present[cell];

            // Snap XZ by at most 0.7 mm. Choose one exact binary lattice
            // for the whole bank before cutting the first facet. Reserve
            // two metres around each measurement for the enclosing patch.
            const float PinGrid = 1024, Margin = .0009f;
            // A sharp toe can sit only millimetres from a surveyed
            // crease. Keep the perimeter at quarter-millimetre
            // spacing so endpoints and crossings share a lattice
            // with spare intervals for cuts on both sides of a pin.
            internal const float Toe = 4*PinGrid;
            float grid = 16384;
            static Point Fixed(Point p, float pitch) => new Point(Round(p.X*pitch)/pitch, Round(p.Z*pitch)/pitch);
            internal void Add(Point p, bool fixedPoint = true, float pitch = PinGrid, float tolerance = Dry) =>
                Link(p,p,fixedPoint,pitch:pitch,tolerance:tolerance);

            // Keep samples on both sides of a raised, wet joint. On flat
            // water a height-only fit can skip the entire contact.
            internal void Wake(in RockProfile stone)
            {
                var joint = stone.Joints;
                if (!BreaksSurface(art.island,joint)) return;
                var peak = joint[joint.Sides];
                void Pin(Point p) => Link(p,p,rim:true);
                Pin(peak.At);
                Point first = default, last = default;
                for (int i = 0; i < joint.Sides; i++)
                {
                    Point ray = joint[i].At-peak.At;
                    float lo = 0, hi = 1;
                    for (int k = 0; k < 7; k++)
                    {
                        float mid = (lo+hi)*.5f;
                        Point p = peak.At+ray*mid;
                        if (stone.Roof(p) < art.island.Sample(p).Water) hi = mid;
                        else lo = mid;
                    }
                    Point hit = peak.At+ray*lo;
                    Pin(hit);
                    // Connect the fringe. A long triangle from a single
                    // active corner would carry foam far past this edge.
                    Point fringe = hit+ray.Unit*.135f;
                    Pin(fringe);
                    if (i == 0) first = fringe;
                    else Link(last,fringe,rim:true);
                    last = fringe;
                }
                Link(last,first,rim:true);
            }

            internal void Link(Point p, Point q, bool fixedPoint = false, bool rim = false, float pitch = PinGrid,
                               float tolerance = Dry)
            {
                p = Fixed(p,pitch);
                q = Fixed(q,pitch);
                float x0 = Min(p.X,q.X)-Margin, x1 = Max(p.X,q.X)+Margin;
                float z0 = Min(p.Z,q.Z)-Margin, z1 = Max(p.Z,q.Z)+Margin;
                int i = Cell(x,x0), end = Cell(x,x1), j = Cell(z,z0), last = Cell(z,z1);
                if (i < 1 || end+2 >= x.Length || j < 1 || last+2 >= z.Length) return;
                if (x0 < -1022 || z0 < -1022 || x1 > 1022 || z1 > 1022) grid = 8192;
                for (int k = i; k <= end; k++)
                for (int l = j; l <= last; l++)
                {
                    int id = l*x.Length+k;
                    present[id] = inland[id] = true;
                    if (Max(x[k+1]-x[k],z[l+1]-z[l]) > 2) fine[id] = true;
                }
                var point = new Spot(p,q,art.island,fixedPoint,rim,tolerance);
                int col = (int)Floor(x1*.5f), row = (int)Floor(z1*.5f);
                for (int k = (int)Floor(x0*.5f); k <= col; k++)
                for (int l = (int)Floor(z0*.5f); l <= row; l++)
                {
                    if (!bins.TryGetValue((k,l),out var list)) bins.Add((k,l),list = new List<Spot>());
                    list.Add(point);
                }
            }

            static Point At(in Vertex v) => new Point(v.X,v.Z);

            readonly Stack<(int,int,int)> pending = new Stack<(int,int,int)>();

            internal void Split(int a, int b, int c)
            {
                Point m = (At(vertices[a])+At(vertices[b])+At(vertices[c]))*(1f/6f);
                if (!bins.TryGetValue(((int)Floor(m.X),(int)Floor(m.Z)),out var points)) face(a,b,c);
                else
                {
                    pending.Push((a,b,c));
                    while (pending.Count > 0)
                    {
                        var (i,j,k) = pending.Pop();
                        Cut(i,j,k,points);
                    }
                }
            }

            // Both incident triangles measure an edge in the same direction.
            // For a linear route, the greatest discrepancy occurs at a route
            // station or where the route enters or leaves a fitted facet.
            int Cross(int a, int b, List<Spot> points)
            {
                if (a > b) (a,b) = (b,a);
                Point u = At(vertices[a]), v = At(vertices[b]), d = v-u;
                float span = d.Squared;
                if (span < 16*Margin*Margin) return -1;
                double eps = Margin*Sqrt(span);
                float ya = vertices[a].Y, yb = vertices[b].Y;
                float wa = art.stages[a], wb = art.stages[b];
                float worst = 0;
                Point cut = default;
                for (int i = 0; i < points.Count; i++)
                {
                    var spot = points[i];
                    Point p = spot.At;
                    if (Max(p.X,spot.To.X)+Margin < Min(u.X,v.X) || Min(p.X,spot.To.X)-Margin > Max(u.X,v.X) ||
                        Max(p.Z,spot.To.Z)+Margin < Min(u.Z,v.Z) || Min(p.Z,spot.To.Z)-Margin > Max(u.Z,v.Z)) continue;
                    double from = Turn(u,v,p);
                    if (spot.Segment)
                    {
                        double to = Turn(u,v,spot.To);
                        if (from*to >= 0) continue;
                        p += (spot.To-p)*(float)(from/(from-to));
                    }
                    else if (Math.Abs(from) > eps) continue;
                    float t = (p-u).Dot(d)/span;
                    if (t <= 0 || t >= 1) continue;
                    Point pos = u + d*t;
                    if ((pos-u).Squared < 4*Margin*Margin || (pos-v).Squared < 4*Margin*Margin) continue;
                    var test = !spot.Segment && spot.At.Equals(pos) ? spot :
                        new Spot(pos,pos,art.island,false,spot.Error < 0,spot.Error);
                    float error = test.Residual(ya+(yb-ya)*t,wa+(wb-wa)*t);
                    if (error > worst)
                    {
                        cut = pos;
                        worst = error;
                    }
                }
                if (worst <= 0) return -1;
                // The GCD counts exact intervals on this edge. Splitting
                // only there makes each child strictly smaller and prevents
                // a rounded intersection from inverting a narrow triangle.
                int dx = (int)(d.X*grid), dz = (int)(d.Z*grid);
                int m = Math.Abs(dx), n = Math.Abs(dz);
                while (n != 0) (m,n) = (n,m%n);
                if (m < 2) return -1;
                // Leave exact intervals on both children for subsequent
                // crossings between the cut and a third station.
                int count = m;
                while (count >= 8 && count%2 == 0 && m/count < grid/PinGrid) count >>= 1;
                int k = (int)Rules.Clamp(Round((cut-u).Dot(d)/span*count),1,count-1)*(m/count);
                return extra(u.X+(dx/m*k)/grid,u.Z+(dz/m*k)/grid);
            }

            void Cut(int a, int b, int c, List<Spot> points)
            {
                Point u = At(vertices[a]), v = At(vertices[b]), w = At(vertices[c]);
                float ya = vertices[a].Y, yb = vertices[b].Y, yc = vertices[c].Y;
                float wa = art.stages[a], wb = art.stages[b], wc = art.stages[c];
                double scale = 1/Turn(u,v,w);
                float worst = 0;
                Point cut = default;
                float denA = (v-u).Squared*Margin*Margin, denB = (w-v).Squared*Margin*Margin,
                      denC = (u-w).Squared*Margin*Margin;
                for (int i = 0; i < points.Count; i++)
                {
                    var at = points[i];
                    if (at.Segment) continue;
                    Point p = at.At;
                    // A near-edge sample belongs to both incident faces.
                    // Let Cross handle it from their common boundary.
                    double ab = Turn(u,v,p);
                    if (ab < 0 || ab*ab <= denA) continue;
                    double bc = Turn(v,w,p);
                    if (bc < 0 || bc*bc <= denB) continue;
                    double ca = Turn(w,u,p);
                    if (ca < 0 || ca*ca <= denC) continue;
                    float bed = (float)((ya*bc+yb*ca+yc*ab)*scale);
                    float water = (float)((wa*bc+wb*ca+wc*ab)*scale);
                    float error = at.Residual(bed,water);
                    if (error > worst) { cut = p; worst = error; }
                }
                if (worst > 0)
                {
                    int h = extra(cut.X,cut.Z);
                    pending.Push((a,b,h));
                    pending.Push((b,c,h));
                    pending.Push((c,a,h));
                    return;
                }
                int d = Cross(a,b,points), e = Cross(b,c,points), f = Cross(c,a,points);
                // Subdivide every edge independently of the opposite point.
                // Each neighbour then makes the identical cut.
                if (d >= 0 && e >= 0 && f >= 0)
                {
                    pending.Push((a,d,f)); pending.Push((b,e,d));
                    pending.Push((c,f,e)); pending.Push((d,e,f));
                    return;
                }
                if (d >= 0 && e >= 0) { Pair(a,d,b,e,c); return; }
                if (e >= 0 && f >= 0) { Pair(b,e,c,f,a); return; }
                if (f >= 0 && d >= 0) { Pair(c,f,a,d,b); return; }
                if (d >= 0) { pending.Push((a,d,c)); pending.Push((d,b,c)); return; }
                if (e >= 0) { pending.Push((b,e,a)); pending.Push((e,c,a)); return; }
                if (f >= 0) { pending.Push((c,f,b)); pending.Push((f,a,b)); return; }

                // Two cuts leave a quadrilateral. Use its shorter diagonal.
                void Pair(int i, int l, int j, int m, int k)
                {
                    pending.Push((l,j,m));
                    if ((At(vertices[i])-At(vertices[m])).Squared < (At(vertices[k])-At(vertices[l])).Squared)
                    {
                        pending.Push((i,l,m)); pending.Push((i,m,k));
                    }
                    else
                    {
                        pending.Push((i,l,k)); pending.Push((l,m,k));
                    }
                }
                face(a,b,c);
            }
        }
    }
}
