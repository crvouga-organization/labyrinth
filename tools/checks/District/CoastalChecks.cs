using System;
using System.Diagnostics;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        sealed class GravelBank : Yard, IIsland, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            internal readonly SiteRecord Block;
            internal readonly Point Pool = new Point(-186,15);

            internal readonly Point Gauge;
            internal readonly Point Outlet;
            readonly bool channel;

            public GravelBank(Lithology source, bool mined, bool channel = false)
            {
                var cells = new LandCell[SurveyGrid.Count];
                this.channel = channel;
                int from = SurveyGrid.Index(new Point(-168,112)), to = from+1;
                Gauge = Frame.ToWorld(SurveyGrid.At(from));
                Outlet = Frame.ToWorld(SurveyGrid.At(to));
                if (channel)
                {
                    cells[from] = new LandCell { Form = Landform.Channel, BedCm = -87, WaterCm = -51, Downstream = to };
                    cells[to] = new LandCell { Form = Landform.Pond, BedCm = -99, WaterCm = -63, Downstream = -1 };
                }
                var at = new Point(70,31);
                var here = Frame.ToGeographic(at);
                int origin = SurveyGrid.Index(here+new Point(4,4));
                cells[origin].Rock = source;
                cells[origin].Form = Landform.Cliff;
                Block = new SiteRecord
                {
                    At = here, Kind = Feature.Boulder, Why = Cause.Rockfall, Source = origin,
                    Y = base.Sample(at).Y, Direction = new Point(1,0), Radius = .81f, Height = 1.27f
                };
                var removed = new SiteRecord
                {
                    At = here, Kind = Feature.Quarry, From = Epoch.Land, Source = Block.Cell, Parent = 1
                };
                var flood = new SiteRecord
                {
                    At = Frame.ToGeographic(Pool), Kind = Feature.Flood, Height = .37f, Radius = .96f
                };
                Atlas = new IslandAtlas(new LayerMap<LandCell>(cells,new[] { Block }),null,null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count],mined ? new[] { removed } : null),
                    new LayerMap<RuinCell>(new RuinCell[SurveyGrid.Count],new[] { flood }),null,null,
                    new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]));
            }

            Surface IIsland.Sample(Point p)
            {
                if (channel)
                {
                    Point reach = Outlet-Gauge;
                    float t = Rules.Clamp((p-Gauge).Dot(reach)/reach.Squared,0,1);
                    float d = p.Distance(Gauge+reach*t);
                    if (d < 2) return new Surface(Min(0,-.87f-.12f*t+.88f*d),-.51f-.12f*t,.85f,.35f,1,0,0,default);
                }
                if (p.Distance(Pool) > 2) return base.Sample(p);
                return new Surface(Min(0,p.Distance(Pool)-1),-.63f,.95f,.45f,1,0,0,default);
            }
        }

        // The turn joins the two wet corners. Verify the centre and each
        // bank independently, with identical pigment and water samples.
        static void ReachTurn()
        {
            var cells = new LandCell[SurveyGrid.Count];
            int sw = SurveyGrid.Index(default);
            int nw = sw+SurveyGrid.Side;
            cells[sw] = new LandCell { SoilCm = 8 };
            cells[sw+1] = new LandCell { Form = Landform.Channel, Vx = 22 };
            cells[nw] = new LandCell { Form = Landform.Channel, Vx = 42 };
            cells[nw+1] = new LandCell { SoilCm = 22 };
            void Gauge(LayerMap<LandCell> land, int x, int z, float soil, float wet, float current)
            {
                Require(LandSurface.Sample(land,new Point(x,z),out var s),"missing bend");
                float speed = s.U*s.A.Vx+s.V*s.B.Vx+s.W*s.C.Vx;
                Require(s.Soil == soil && s.Area(Landform.Channel) == wet && speed == current,
                        $"bank tint or flow left the occupied triangle at {x}, {z}");
            }
            var straight = new LayerMap<LandCell>(cells);
            Gauge(straight,2,2,15,0,0);
            cells[sw].CrossBank = true;
            var turn = new LayerMap<LandCell>(cells);
            Gauge(turn,2,2,0,1,32);
            Gauge(turn,1,1,4,.5f,16);
            Gauge(turn,3,3,11,.5f,16);
            Gauge(turn,1,3,0,1,37);
            Gauge(turn,0,0,8,0,0);
        }

        static void ExposedBank()
        {
            ReachTurn();
            static (Chunk rock, Chunk soil, Chunk water) Fit(GravelBank bank)
            {
                var art = new Workshop(bank);
                var parts = art.Landscape().ToArray();
                return (art.WildGround().FirstOrDefault(),parts[0],parts.Single(c => c.Group == 2));
            }

            var dark = new GravelBank(Lithology.Basalt,false);
            var light = new GravelBank(Lithology.Limestone,false);
            var quarry = new GravelBank(Lithology.Basalt,true);
            var a = Fit(dark);
            var b = Fit(light);
            var c = Fit(quarry);
            Require(dark.Atlas.Exposed(0) && a.rock != null && b.rock != null &&
                    !quarry.Atlas.Exposed(0) && c.rock == null,"quarried rock still visible or exposed rock lost");
            CheckMesh(a.rock);
            CheckMesh(b.rock);
            var top = a.rock.Vertices.OrderByDescending(v => v.Y).First();
            var block = new RockProfile(dark.Block,dark.Frame,dark.Atlas.Land);
            Require(Abs(top.Y-block.Top) < .0001f &&
                    b.rock.Vertices.Max(v => v.R) > a.rock.Vertices.Max(v => v.R)+.15f &&
                    Same(a.water,b.water) && Same(a.water,c.water),
                    "detached boulder ignored source rock or altered unrelated water");
            for (int i = 0; i < block.Sides; i++)
            {
                Point tip = block.Edge(i);
                var foot = a.rock.Vertices.Where(v => new Point(v.X,v.Z).Distance(tip) < .0001f)
                    .OrderBy(v => v.Y).First();
                Require(foot.Y < BedHeight(a.soil,At(foot)),"unsupported boulder skirt");
            }
            var pool = new V(dark.Pool.X,0,dark.Pool.Z);
            Require(Abs(BedHeight(a.water,pool)+.63f) < .0001f &&
                    Abs(BedHeight(a.soil,pool)+1) < .0001f,
                    "a narrow pool disappeared between coarse survey corners");
            CheckWater(dark,a.water);

            // Both ends lie between the nearby two-metre vertices. A wet
            // patch at each end alone still loses the intervening bed.
            var reach = new GravelBank(Lithology.Basalt,false,channel:true);
            var d = Fit(reach);
            CheckMesh(d.soil);
            CheckWater(reach,d.water);
            for (int i = 0; i <= 32; i++)
            {
                float t = i/32f;
                Point p = reach.Gauge+(reach.Outlet-reach.Gauge)*t;
                var at = new V(p.X,0,p.Z);
                Require(Abs(BedHeight(d.soil,at)+.87f+.12f*t) < .02f &&
                        Abs(BedHeight(d.water,at)+.51f+.12f*t) < .02f,"rotated channel lost its occupied bed or stage");
            }
            Require(Same(a.rock,d.rock) && BedHeight(a.water,pool) == BedHeight(d.water,pool),
                    "a new stream moved the unrelated rock or pool");
            var fitted = new Workshop.RiverBed(1);
            Workshop.RiverBed.Sounding AtStage(float x, float z, float stage) =>
                new Workshop.RiverBed.Sounding(new Vertex(new V(x,0,z),V.UnitY,0,7),stage);
            fitted.Add(0,AtStage(0,0,.5f),AtStage(0,1,.7f),AtStage(1,0,1.3f));
            Require(Abs(fitted.Depth(0,new V(.4f,.1f,.2f))-.76f) < .00001f &&
                    fitted.Depth(0,new V(.8f,0,.9f)) == 0,"fitted stage diverged from water triangle");
        }

        internal static void Coast(SurveyedIsland island)
        {
            var clock = Stopwatch.StartNew();
            var art = new Workshop(island);
            var routes = new WildlifeRoutes(island);
            art.SurveyRefuges(routes);
            var parts = art.Landscape().ToArray();
            // The bank material and loose minerals have independent
            // index buffers. Preserve survey order within each one.
            var rocks = art.StoneFaces().ToDictionary(c => c.Vertices[0].Material == 7);
            clock.Stop();
            var soil = parts[0];
            var sheet = parts.Single(c => c.Group == 2);
            CheckMesh(soil);
            CheckMesh(sheet);
            CheckWater(island,sheet);
            Soundings(island,routes,soil,sheet);
            float depthError = 0, speedError = 0;
            int moving = 0;
            foreach (ref readonly var v in sheet.Vertices.AsSpan())
            {
                var p = new Point(v.X,v.Z);
                var here = island.Sample(p);
                var encoded = new WaterFlow(island,p,v.Y);
                var current = new Point(encoded.X-128,encoded.Z-128)*.025f;
                float sounding = (Round(v.R*255)-128)/64f;
                float actual = Max(Harbor.Sea,here.Water)-here.Y;
                depthError = Max(depthError,Abs(sounding-Max(-2,Min(127/64f,actual))));
                speedError = Max(speedError,current.Distance(here.Flow));
                if (encoded.Agitation > 0) moving++;
            }
            Require(depthError < .008f && speedError <= .018f,
                    $"seed {island.Seed}, water encoding error {depthError:F5} m or {speedError:F5} m/s");
            foreach (var mesh in rocks.Values) CheckMesh(mesh);
            WorldSuite.CheckRockSurfaces(island, rocks.Values);
            var atlas = island.Atlas;
            int blocks = 0;
            int loose = 0, attached = 0;
            for (int i = 0; i < atlas.Land.Sites.Count; i++)
            {
                SiteRecord site = atlas.Land.Sites[i];
                if (site.Kind is not (Feature.Boulder or Feature.Outcrop) || !atlas.Exposed(i)) continue;
                var profile = new RockProfile(site,island.Frame,atlas.Land,atlas.JointedRock,island.Sample,atlas.BeddedRock);
                var joints = profile.Joints;
                int faces = joints?.Triangles ?? 56;
                bool joined = joints != null && atlas.BeddedRock && site.Kind == Feature.Outcrop;
                int triangles = joined ? attached : loose;
                Require(rocks.TryGetValue(joined, out var rock) && (triangles+faces)*3 <= rock.Indices.Length,
                        $"seed {island.Seed}, rock site {i} omitted");
                for (int j = 0; j < (joints == null ? 1 : faces*3); j++)
                {
                    var expected = new V(profile.Center.X,profile.Top,profile.Center.Z);
                    if (joints != null)
                    {
                        var p = joints[joints.Index(j)];
                        expected = new V(p.At.X,p.Y,p.At.Z);
                    }
                    Require(At(rock.Vertices[rock.Indices[triangles*3+j]]) == expected,
                            $"seed {island.Seed}, rock site {i} corner {j} displaced");
                }
                if (atlas.BeddedRock && site.Kind == Feature.Outcrop)
                {
                    for (int t = triangles; t < triangles+faces; t++)
                    {
                        Vertex a = rock.Vertices[rock.Indices[3*t]], b = rock.Vertices[rock.Indices[3*t+1]],
                               c = rock.Vertices[rock.Indices[3*t+2]];
                        V n = V.Normalize(V.Cross(At(b)-At(a),At(c)-At(a)));
                        bool x = Abs(n.X) > Abs(n.Z);
                        float axis = x ? n.X : n.Z;
                        if (Abs(axis) <= 2*Max(Abs(n.Y),Abs(x ? n.Z : n.X))) continue;
                        bool Follows(Vertex p) => Sign(axis)*(x ? p.NX : p.NZ) > Abs(x ? p.NZ : p.NX);
                        Require(Follows(a) && Follows(b) && Follows(c),
                                $"seed {island.Seed}, rock site {i} turned its grain edge-on at face {t}");
                    }
                }
                if (joined) attached += faces; else loose += faces;
                blocks++;
            }
            int count = 0;
            float worst = 0;
            foreach (var site in atlas.Ancients.Sites.Concat(atlas.Ruins.Sites).Concat(atlas.Town.Sites))
            {
                if (site.Kind is not (Feature.Cistern or Feature.Canal or Feature.Flood)) continue;
                Point p = island.Frame.ToWorld(site.At);
                var at = new V(p.X,0,p.Z);
                var sample = island.Sample(p);
                if (sample.Depth <= .001f) continue;
                float stage = BedHeight(sheet,at);
                float depth = stage-BedHeight(soil,at);
                worst = Max(worst,Max(Abs(stage-sample.Water),Abs(depth-sample.Depth)));
                Require(worst < .001f,$"seed {island.Seed}, {site.Kind} lost its occupied stage or depth");
                count++;
            }
            Console.WriteLine($"Coast {island.Seed} in {clock.ElapsedMilliseconds} ms, " +
                $"{soil.Indices.Length/3} bed and {sheet.Indices.Length/3} water triangles, " +
                $"{blocks} exposed blocks, {count} held pools, {worst*1000:F3} mm worst stage or depth error, " +
                $"{moving} agitated samples, encoding within {depthError*1000:F2} mm and {speedError*1000:F2} mm/s.");
        }
    }
}
