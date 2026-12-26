using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckFarmArt(SurveyedIsland island) => VerifyFarm(island);

        internal static void VerifyFarm(IIsland map)
        {
            var fold = new Farmstead(map);
            // In play the undergrowth comes from CoverScatter. The farm
            // must still carry all its fitted grain in that configuration.
            var shop = new Workshop(map) { Undergrowth = false };
            shop.FitFarm();
            if (map.Port.Abandoned || map.Farm.Outward.Squared == 0 || map.Farm.Farmer < 0)
            {
                Require(fold.Count == 0 && !shop.HasMesh, "Stock installed on a vacant holding");
                Console.WriteLine($"Farm {map.Seed} vacant");
                return;
            }
            Require(fold.Count == 5 && shop.HasMesh, "Missing a working shelter");
            Chunk mesh = shop.Take();
            int faces = mesh.Indices.Length/3;
            long bytes = mesh.Vertices.Length*40L+mesh.Indices.Length*4L+mesh.LeafFlex.Length;
            Require(faces <= 30000 && bytes <= 3*1024*1024, $"Farm over budget at {faces} tris, {bytes} bytes");
            var check = new FarmFit(map,fold,mesh);
            check.Measure();
            // Hold the surface level, roads, vegetation, grant and climate
            // fixed. Exhaust the topsoil on the drills alone.
            if (map is ISettlement town)
            {
                var stripped = new Workshop(new SpentSoil(town)) { Undergrowth = false };
                stripped.FitFarm();
                check.Change(stripped.Take());
            }
            string gate = fold.Field.Raised ? "tied" : fold.Field.LaidDown ? "lifted" : "sockets";
            Console.WriteLine($"Farm {map.Seed} gate={gate} posts=4 rack=1 beds=3 " +
                              $"grainCorners={check.Tips} walks={check.Steps} faces={faces} bytes={bytes}");
        }

        sealed class SpentSoil : ISettlement, ILayeredIsland, IIslandRelief
        {
            readonly ISettlement town;
            public SpentSoil(ISettlement town) { this.town = town; }
            public IslandAtlas Atlas => (town as ILayeredIsland)?.Atlas;
            public IslandRelief Relief => IslandRelief.For(town);
            public ulong Seed => town.Seed;
            public Geography Frame => town.Frame;
            public Climate Climate => town.Climate;
            public Port Port => town.Port;
            public Works Works => town.Works;
            public Farm Farm => town.Farm;
            public IReadOnlyList<Plot> Plots => town.Plots;
            public IReadOnlyList<Block> Walls => town.Walls;
            public IReadOnlyList<Stem> Trees => town.Trees;
            public IReadOnlyList<Point> Road => town.Road;
            public MillDrive Drive => town.Drive;
            public IReadOnlyList<Residence> Homes => town.Homes;
            public int Attendant => town.Attendant;
            public IReadOnlyList<Point> ToCounter => town.ToCounter;
            public Point FarmTrailhead => town.FarmTrailhead;
            public IReadOnlyList<Point> Grazing => town.Grazing;
            public Surface Sample(Point at)
            {
                var s = town.Sample(at);
                Point p = at-Farm.Near, d = Farm.Far-Farm.Near;
                if (Abs(p.Dot(d.Unit.Right)) > 3.3f || p.Dot(d) < 0 || p.Dot(d) > d.Squared) return s;
                return new Surface(s.Y,s.Water,s.Moisture,0,s.Flood,s.Cover,s.Wear,s.Flow);
            }
        }

        sealed class FarmFit
        {
            readonly IIsland map;
            readonly Farmstead fold;
            readonly Chunk mesh;
            readonly Ground on, off;
            readonly MotionFrame frame = new MotionFrame();
            readonly ContactReport report = new ContactReport();
            readonly SurveyContacts body = new SurveyContacts();
            public int Tips, Steps;
            float Y(Point p) => map.Sample(p).Y;

            internal FarmFit(IIsland map, Farmstead fold, Chunk mesh)
            {
                this.map = map;
                this.fold = fold;
                this.mesh = mesh;
                on = new Ground(map,true);
                off = new Ground(map,false);
            }

            void Check(bool ok, string what) => Require(ok,$"Farm {map.Seed} {what}");

            // Intersect the emitted faces, including back faces. A position
            // inside the right bounding box does not prove a post or a roof.
            float Distance(Point at, float y, Point axis, float rise = 0)
            {
                var p = new V(at.X,y,at.Z);
                var d = new V(axis.X,rise,axis.Z);
                float hit = float.PositiveInfinity;
                V Vertex(int i)
                {
                    ref readonly var v = ref mesh.Vertices[mesh.Indices[i]];
                    return new V(v.X,v.Y,v.Z);
                }
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    V a = Vertex(i), ab = Vertex(i+1)-a, ac = Vertex(i+2)-a;
                    V h = V.Cross(d,ac);
                    float det = V.Dot(ab,h);
                    if (Abs(det) < 1e-8f) continue;
                    V s = p-a;
                    float u = V.Dot(s,h)/det;
                    if (u < -.0001f || u > 1.0001f) continue;
                    V q = V.Cross(s,ab);
                    float v = V.Dot(d,q)/det;
                    if (v < -.0001f || u+v > 1.0001f) continue;
                    float t = V.Dot(ac,q)/det;
                    if (t >= 0) hit = Min(hit,t);
                }
                return hit;
            }

            // A real portable fixed step resolves into or away from a
            // measured footprint. Also walk the aisle and gate in both
            // directions with the same dimensions as the crew.
            void Step(Point a, Point b, bool free)
            {
                var start = new Body(a,Y(a),support: Support.Ground);
                frame.Bodies[0] = new BodyDrive(start,Mechanics.SailorKg,Mechanics.SailorRadius,
                    Mechanics.SailorHeight,(b-a)*Rules.Hz,(Y(b)-start.Y)*Rules.Hz);
                report.Begin();
                body.Solve(frame,report);
                var end = report.Read(BodyId.Seat0,frame.Bodies[0]);
                Check(end.Position.Distance(free ? b : a) < .001f,$"contact {a} to {b}, free={free}");
                if (free)
                    Check(end.On(Support.Ground) && Abs(end.Y-Y(b)) < .002f,$"lost footing at {b}");
                Steps++;
            }

            void Walk(Point a, Point b)
            {
                Check(on.Clear(a,b,.31f) && on.Clear(b,a,.31f) && off.Clear(a,b,.31f),$"lost aisle {a} to {b}");
                int count = (int)Ceiling(a.Distance(b)/.093f);
                Point last = a;
                for (int i = 1; i <= count; ++i)
                {
                    Point at = a+(b-a)*(i/(float)count);
                    Step(last,at,true);
                    Step(at,last,true);
                    last = at;
                }
            }

            void Contact(Point p, Point axis, float width, float face)
            {
                Point a = p-axis*.85f, b = p+axis*.85f;
                Check(!off.Blocked(a,b,.30f) && on.Blocked(a,b,.30f) && on.Blocked(b,a,.30f),$"sweep {p}");
                Check(!body.Clear(a,face,b,face),$"sight through solid {p}");
                for (int side = -1; side <= 1; side += 2)
                {
                    Point dir = axis*side;
                    Point start = p+dir*(width+Mechanics.SailorRadius+.046f);
                    Step(start,start-dir*.092f,false);
                    Step(start,start+dir*.092f,true);
                    float d = Distance(p+dir*.64f,face,-dir);
                    Check(Abs(d+width-.64f) < .053f,$"missing face {p}, hit {d}");
                }
            }

            // Rebind the old holding with a saved sailor under a post
            // and a dropped load in the manger. Neither may be trapped.
            // Clearing one footprint leaves the other deferred.
            void Restore()
            {
                var post = fold[0];
                var rack = fold[4];
                int load = (int)BodyId.Tideglass;
                bool Free(Farmstead.Foot foot)
                {
                    Point d = fold.Forward*.56f;
                    float y = foot.Ground+.32f;
                    return body.Clear(foot.At-d,y,foot.At+d,y);
                }
                void Load(Point p, float y)
                {
                    frame.Bodies[load] = new BodyDrive(new Body(p,y),Harbor.CargoKg,
                        Harbor.CargoRadius,2*Harbor.CargoHalfHeight,default,0);
                }
                void Release()
                {
                    frame.Bodies[load] = default;
                    report.Begin();
                    body.Solve(frame,report);
                }
                frame.Bodies[0] = new BodyDrive(new Body(post.At,post.Ground),Mechanics.SailorKg,
                    Mechanics.SailorRadius,Mechanics.SailorHeight,default,0);
                Load(rack.At,rack.Ground);
                body.Bind(map,frame);
                Check(Free(post) && Free(rack),"installed on a saved person or load");
                body.Bind(map,frame);
                frame.Bodies[0] = default;
                report.Begin();
                body.Solve(frame,report);
                Check(!Free(post) && Free(rack),"coupled frame and tub clearance");
                Release();
                Check(!Free(rack),"did not reinstate a cleared tub");

                // The flat end of a portable body clips this lip even
                // when the end of a Unity capsule would clear it.
                Point edgeOfTub = rack.At+fold.Forward*(rack.Radius+.8f*Mechanics.SailorRadius);
                frame.Bodies[0] = new BodyDrive(new Body(edgeOfTub,rack.Top-.015f),Mechanics.SailorKg,
                    Mechanics.SailorRadius,Mechanics.SailorHeight,default,0);
                body.Bind(map,frame);
                Check(Free(rack) && !Free(post),"trapped a saved boot on the lip");
                frame.Bodies[0] = default;
                Release();
                Check(!Free(rack),"missing tub after clearing the lip");

                Load(fold.Center+fold.Forward.Right,fold.Plane(1)-.07f);
                body.Bind(map,frame);
                Check(Free(post) && !Free(rack),"built a partial frame over a high load");
                Release();
                Check(!Free(post),"missing frame after clearing the roof");
                if (fold.Field.Raised)
                {
                    var gate = fold.Field;
                    Point d = gate.Row.Right*.84f;
                    float y = gate.Top-.44f;
                    bool Open() => body.Clear(gate.Center-d,y,gate.Center+d,y);
                    // Portable sweeps include the corner of the pad.
                    float edge = Harbor.CargoRadius*.89f;
                    Load(gate.Center+gate.Row*(FieldMargin.Half.Z+edge)+gate.Row.Right*(FieldMargin.Half.X+edge),y);
                    body.Bind(map,frame);
                    Check(Open() && !Free(post),"gate corner ignored a saved load");
                    Release();
                    Check(!Open(),"gate stayed absent after unloading");
                }
            }

            // A carried load can be put down over the lip. It must
            // resolve onto the fitting and be able to slide off again.
            void Deposit(Point at, float top, Point along)
            {
                int load = (int)BodyId.Tideglass;
                Body Move(Body start, Point velocity)
                {
                    frame.Bodies[load] = new BodyDrive(start,Harbor.CargoKg,Harbor.CargoRadius,
                        2*Harbor.CargoHalfHeight,velocity,-1.2f);
                    report.Begin();
                    body.Solve(frame,report);
                    return report.Read(BodyId.Tideglass,frame.Bodies[load]);
                }
                var rest = Move(new Body(at,top+.006f),default);
                Check(rest.On(Support.Other) && Abs(rest.Y-top) < .001f,
                      $"load passed through the lip at {at}, y={rest.Y}, top={top}");
                var released = Move(rest,along*2.1f);
                Check((released.Position-at).Dot(along) > .02f,"load stuck on the lip");
                frame.Bodies[load] = default;
            }

            public void Measure()
            {
                frame.Boat = frame.BoatTo = map.Port.Harbor.Berth;
                for (int i = 0; i < frame.Guides.Length; i++)
                    frame.Guides[i] = Mechanics.Drive((DoorId)i,map.Works,default,false,false,false);
                var sled = new Body(map.Works.Ballast,map.Works.Lock.Base);
                frame.Bodies[(int)BodyId.Ballast] = new BodyDrive(sled,Mechanics.BallastKg,
                    Mechanics.BallastHalf,1,default,0,fixedBody: true);
                using var contacts = body;
                Restore();
                contacts.Bind(map,frame);
                Farm f = map.Farm;
                Point n = f.Outward, u = n.Right, row = (f.Far-f.Near).Unit;
                Point hub = f.Shelter;
                Deposit(fold[4].At,fold[4].Top,n);
                if (fold.Field.Raised) Deposit(fold.Field.Center,fold.Field.Top,row.Right);
                for (int i = 0; i < 4; i++)
                {
                    Point p = hub+u*((i&1) == 0 ? -1.4f : 1.4f)+n*(i < 2 ? -2 : 2);
                    Check(fold[i].At.Distance(p) < .001f && fold[i].Bottom < Y(p),$"post axis {i}");
                    Contact(p,n,.11f,Y(p)+1.04f);
                    Check(Distance(p-n*.35f,Y(p)-.035f,n) < .28f,$"unsupported post {i}");
                }
                Point rack = hub+u*1.24f, muzzle = hub+u*.21f;
                float rim = Y(rack)+.43f;
                Contact(rack,n,.38f,rim-.031f);
                float bottom = Distance(rack,rim+.1f,default,-1);
                Check(bottom > .24f && bottom < .39f,"missing or full tub");
                Check(on.Visible(hub,Y(hub)+.7f,rack,Y(rack)+.7f) && hub.Distance(rack) <= 1.55f &&
                      muzzle.Distance(rack) <= 1.07f && on.Visible(muzzle,Y(muzzle)+.60f,rack,rim+.06f) &&
                      body.Clear(muzzle,Y(muzzle)+.60f,rack,rim+.06f),"unreachable fodder");
                for (int i = 0; i < 3; ++i)
                {
                    Point p = hub+n*((i-1)*1.05f)-u*.86f;
                    float y = Y(p);
                    float cover = Distance(p,y+.25f,default,1);
                    Check(!on.Blocked(p,p,.35f) && cover > 1.52f && cover < 4.9f &&
                          !body.Clear(p,y+.6f,p,fold.Ridge+.4f) && !on.Visible(p,y+.6f,p,fold.Ridge+.4f),
                          $"bare or blocked bed {p}");
                    Check(Distance(p,y+.18f,default,-1) < .18f,$"missing bedding {p}");
                }
                // Look across the pitched panels in both directions.
                // The air inside the gables must remain continuous.
                for (int side = -1; side <= 1; side += 2)
                {
                    Point edge = hub+u*(side*2.2f);
                    float y = fold.Plane(.91f);
                    Check(!body.Clear(hub,y,edge,y) && !on.Visible(edge,y,hub,y),"open roof slope");
                    Check(body.Clear(hub,y,hub+n*2.7f,y) && body.Clear(hub+n*2.7f,y,hub,y),
                          "the gable became a solid wall");
                    Check(body.Clear(hub,fold.Ridge+.3f,edge,fold.Ridge+.3f),"air above the ridge blocked");
                }
                Walk(hub-n*2.34f,hub+n*2.34f);
                Walk(f.Gate,f.Near);
                Walk(f.Near,f.Far);
                Check(Distance(hub-n*2.5f,Y(hub)+1.52f,n) >= 5,"obstructed gables");
                Check(on.Blocked(map.Port.Counter,map.Port.Counter,.3f) == off.Blocked(map.Port.Counter,map.Port.Counter,.3f),
                      "farm contact changed the counter");
                var gate = fold.Field;
                for (int side = -1; side <= 1; side += 2)
                {
                    Point socket = f.Gate+row*gate.Inset+row.Right*((FieldMargin.Socket+.1f)*side);
                    float hit = Distance(socket,Y(socket)+.25f,default,-1);
                    Check(hit < .213f,$"missing gate shoe {side}");
                }
                if (gate.LaidDown)
                    Check(Distance(gate.Rest,Y(gate.Rest)+.28f,default,-1) < .28f,"missing lifted gate");
                if (gate.Raised)
                {
                    Contact(gate.Center,row.Right,FieldMargin.Half.X,gate.Top-.46f);
                    Check(body.Clear(gate.Center-row.Right,gate.Top+.1f,gate.Center+row.Right,gate.Top+.1f),
                          "false contact above an open gate");
                }
                Tips = Grain(mesh);
                Check(Tips > 0,"empty drills");
            }

            int Grain(Chunk batch)
            {
                int high = 0;
                Point row = (map.Farm.Far-map.Farm.Near).Unit;
                for (int i = 0; i < batch.Vertices.Length; i++)
                {
                    ref readonly var v = ref batch.Vertices[i];
                    if (batch.LeafFlex.Length == 0 || batch.LeafFlex[i] == 0) continue;
                    Point p = new Point(v.X,v.Z);
                    Point local = p-map.Farm.Near;
                    float offset = Abs(local.Dot(row.Right));
                    Check(v.Material == 4,"wind on timber");
                    if (offset < .68f && Farmstead.Cultivated(map.Farm,p,0) && !Farmstead.Browsed(map,p,0))
                        Check(false,$"growth inside the working aisle at {p}");
                    if (offset < 3.15f && local.Dot(row) > 0 && v.Y-Y(p) > .30f) high++;
                }
                return high;
            }

            public void Change(Chunk stripped)
            {
                Check(Grain(stripped) < Tips,"removing fertility had no effect");
                // Shelter is assembled before the first drill. Its corner
                // positions and pigments must survive the soil change.
                int matched = 0;
                foreach (int k in mesh.Indices)
                {
                    var a = mesh.Vertices[k];
                    if (new Point(a.X,a.Z).Distance(map.Farm.Shelter) > 3.5f) break;
                    var b = stripped.Vertices[stripped.Indices[matched++]];
                    Check(a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.R == b.R && a.G == b.G && a.B == b.B,
                          "topsoil changed the covered yard");
                }
                Check(matched > 500,"no fixed shelter control");
            }
        }
    }
}
