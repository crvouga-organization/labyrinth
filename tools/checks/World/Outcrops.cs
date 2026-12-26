using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // The circle used for broad-phase indexing can cross a survey
        // edge. Every physical corner of a bedded exposure must stay
        // inside its own closed square, including on the bare map.
        static bool OwnsRoot(SiteRecord site, LayerMap<LandCell> land)
        {
            Point at = SurveyGrid.At(site.Cell);
            const float half = SurveyGrid.Step * .5f;
            if (site.Kind != Feature.Outcrop) return site.At.Distance(at) + site.Radius < half;
            if (site.Source != site.Cell || site.Radius > JointBlock.SectionReach ||
                site.Radius + Sqrt(2) * Mechanics.BallastHalf >= 3) return false;
            var frame = new Geography(default, new Point(0, 1));
            var joints = new RockProfile(site, frame, land).Joints;
            for (int i = 0; i < joints.Count; i++)
            {
                var p = joints[i].At;
                if (p.Distance(site.At) > site.Radius || Abs(p.X-at.X) > half || Abs(p.Z-at.Z) > half)
                    return false;
            }
            return true;
        }

        // On the switchback of 14 a loose boulder made the whole summit
        // draw its rock-exposure channel as green paint. Every submitted
        // triangle in a batch shares its first corner's material family.
        internal static void CheckRockSurfaces(SurveyedIsland island, IEnumerable<Chunk> pieces)
        {
            var fitted = new HashSet<(float X, float Y, float Z, bool Attached)>();
            foreach (var part in pieces)
            {
                bool attached = part.Vertices[0].Material == 7;
                foreach (ref readonly var vertex in part.Vertices.AsSpan())
                {
                    Require((vertex.Material == 7) == attached,
                            "attached mineral and loose stone were given the same shader");
                    fitted.Add((vertex.X, vertex.Y, vertex.Z, attached));
                }
            }
            int i = 0;
            var sites = island.Atlas.Land.Sites;
            for (int k = 0; k < sites.Count; k++)
            {
                var site = sites[k];
                if (site.Kind is not (Feature.Boulder or Feature.Outcrop) || !island.Atlas.Exposed(k)) continue;
                var block = island.Relief.Rocks[i++];
                if (block.Joints == null) continue;
                bool attached = island.Atlas.BeddedRock && site.Kind == Feature.Outcrop;
                for (int j = 0; j < 3 * block.Joints.RoofFaces; j++)
                {
                    var point = block.Joints[block.Joints.Index(j)];
                    Require(fitted.Contains((point.At.X, point.Y, point.At.Z, attached)),
                            "a visible rock facet left its measured support or changed material");
                }
            }
        }

        static partial void CheckOutcrops(SurveyedIsland island)
        {
            var land = island.Atlas.Land;
            var relief = island.Relief;
            CheckDiagonalRim();
            CheckRunout();
            int blocks = 0, caves = 0, faces = 0;
            var falls = new List<Point>();
            var beds = new Dictionary<int,RockProfile>();
            float residual = 0, clearance = float.PositiveInfinity;
            var forms = new HashSet<(int Sides, int Width, int Height, int Cut, int Rise)>();
            Require(island.Atlas.JointedRock && island.Atlas.BeddedRock, "New survey fitted historical rock contacts");
            for (int i = 0; i < land.Sites.Count; i++)
            {
                SiteRecord site = land.Sites[i];
                if (site.Kind == Feature.Cavern)
                {
                    Cavern c = relief.Caves[caves++];
                    clearance = Min(clearance, CheckOutlets(island, c));
                    CheckBankChange(island,site,c);
                    _ = new Vault(island,c);
                    continue;
                }
                if (site.Kind is not (Feature.Boulder or Feature.Outcrop) || !island.Atlas.Exposed(i)) continue;
                RockProfile r = relief.Rocks[blocks++];
                Require(r.Joints != null && r.Center.Equals(island.Frame.ToWorld(site.At)) &&
                        r.Contains(r.Center) && r.Intersects(r.Center, r.Axis, .02f, .02f),
                        $"Missing block at {site.Cell}");
                Access(island, r, i);
                if (site.Kind == Feature.Outcrop) beds.Add(site.Cell,r);
                if (site.Why == Cause.Rockfall) falls.Add(site.At);
                JointBlock mesh = r.Joints;
                faces += mesh.Triangles;
                for (int j = 0; j < mesh.Count; j++)
                {
                    Point p = island.Frame.ToGeographic(mesh[j].At) - SurveyGrid.At(site.Cell);
                    Require(Max(Abs(p.X),Abs(p.Z)) < SurveyGrid.Step*.5f+.0003f &&
                            r.Center.Distance(mesh[j].At) <= site.Radius+.0002f,
                            $"Fitted corner {j} escaped root {site.Cell} or contact index");
                }
                for (int j = 0; j < mesh.Sides; j++)
                {
                    Point p = r.Edge(j);
                    var heel = mesh[mesh.Count - mesh.Sides + j];
                    Require(r.Contains(p,.0002f) && !r.Contains(p,-.0002f) &&
                            p.Distance(r.Center) <= r.Radius + .0002f && heel.At.Equals(p) &&
                            heel.Y < island.Sample(p).Y, $"Rock {i} hangs over the bank or crosses its root");
                }
                float error = 0;
                for (int j = 0; j < mesh.RoofFaces; j++)
                {
                    var a = mesh[mesh.Index(3*j)];
                    var b = mesh[mesh.Index(3*j+1)];
                    var c = mesh[mesh.Index(3*j+2)];
                    Point u = b.At-a.At, v = c.At-a.At;
                    Point p = a.At + (u+v)*(1/3f);
                    Require(v.Dot(u.Right) > 0 && r.Contains(p,.0002f), $"Inverted rock facet {i}/{j}");
                    float top = (a.Y+b.Y+c.Y)/3;
                    error = Max(error, Abs(r.Roof(p)-top));
                    Require(Abs(mesh.Clearance(p,top)) < .0005f, "Ground tint left a rock facet");
                    error = Max(error, Abs(r.Roof(a.At)-a.Y));
                    error = Max(error, Abs(r.Roof(b.At)-b.Y));
                    error = Max(error, Abs(r.Roof(c.At)-c.Y));
                }
                residual = Max(residual,error);
                Require(error < (site.Why == Cause.Rockfall ? .0005f : .003f),
                        $"Rock {i} left a {error} m step across a shared facet");
                Require(mesh.Clearance(r.Center,r.Base) <= 0 && mesh.Clearance(r.Center,r.Top+.1f) > 0 &&
                        mesh.Blocks(r.Center-r.Axis*r.Radius, r.Center+r.Axis*r.Radius, 0, r.Base) &&
                        !mesh.Blocks(r.Center,r.Center,0,r.Top+.001f), $"Swept access missed block {i}");
                int Relative(float distance) => (int)Round(distance / r.Radius * 1000);
                forms.Add((mesh.Sides, Relative(r.Width), Relative(r.Height),
                           Relative(r.Edge(1).Distance(r.Edge(0))), Relative(r.Roof(r.Center)-r.Base)));
                if (blocks == 1) CheckSourceChange(island, site, r);
            }
            int seams = CheckBearings(island,beds);
            CheckFallSpacing(island.Seed, falls);
            Require(blocks == relief.Rocks.Count && caves == relief.Caves.Count &&
                    forms.Count * 20 >= blocks * 19 && faces <= blocks * 84,
                    "Repeated rock form, missing contact or excessive joint mesh");
            string cover = caves == 0 ? "no dry recess" : $"{caves} dry, least headroom {clearance:F3} m";
            Console.WriteLine($"Outcrops {island.Seed} {forms.Count}/{blocks} profiles, {seams} bed contacts, {faces} faces, " +
                              $"{residual*1000:F3} mm worst roof difference, {cover}");
        }

        // A pair of falls can share the grid pitch by chance. Three
        // intervals in a row are evidence of a sampled cliff shedding
        // a copy at each sounding. Measure in geographical metres.
        static void CheckFallSpacing(ulong seed, List<Point> falls)
        {
            bool Near(Point p)
            {
                foreach (Point at in falls)
                    if (at.Distance(p) < .15f) return true;
                return false;
            }
            foreach (Point at in falls)
            foreach (Point end in falls)
            {
                Point span = end-at;
                if (span.Length < 11.5f || span.Length > 48) continue;
                Point d = span*(1f/3);
                Require(!Near(at+d) || !Near(at+d*2),
                        $"Repeated fall down a continuous scarp on {seed} at {at} to {end}, step {d}");
            }
        }

        static void CheckSourceChange(SurveyedIsland island, SiteRecord site, RockProfile original)
        {
            var land = island.Atlas.Land;
            var cells = land.Cells.ToArray();
            byte strength = cells[site.Source].Resistance;
            cells[site.Source].Resistance = (byte)(strength < 128 ? 255 : 0);
            var changed = new RockProfile(site,island.Frame,new LayerMap<LandCell>(cells,land.Sites.ToArray()),true,island.Sample);
            var prior = new RockProfile(site,island.Frame,land,false);
            Require(Abs(original.Width-changed.Width) > .0001f && original.Center.Equals(changed.Center) &&
                    original.Top == changed.Top && land[site.Source].Resistance == strength &&
                    prior.Joints == null && prior.Sides == 8 && prior.Roof(prior.Center) == prior.Top,
                    "Strength failed to reshape the fragment or moved an independent sounding");
        }

        static void Access(SurveyedIsland island, RockProfile rock, int site)
        {
            foreach (var cave in island.Relief.Caves)
            {
                Point toe = cave.Mouth-cave.Inward*cave.Apron;
                float distance = Geometry.Segment(rock.Center,toe,cave.Rear);
                Require(distance > cave.Radius+rock.Radius,
                        $"seed {island.Seed}, rock {site} crossed a throat or approach");
            }
            var east = new Point(1,0);
            foreach (var plot in island.Plots)
                Require(!BeforeTime.Intersects(rock,plot.Walls.Center,east,plot.Walls.Half.X,plot.Walls.Half.Z) &&
                        !BeforeTime.Intersects(rock,plot.Door,east,1,1),
                        $"seed {island.Seed}, rock {site} crossed a house or threshold");
            var lane = island.Road;
            for (int i = 1; i < lane.Count; i++)
            {
                Point a = lane[i-1], b = lane[i], d = b-a;
                if (d.Squared < .000001f) continue;
                Require(!BeforeTime.Intersects(rock,(a+b)*.5f,d.Unit,d.Length*.5f+Travel.Load,Travel.Load),
                        $"seed {island.Seed}, rock {site} narrowed the loaded lane");
            }
        }

        static float CheckOutlets(SurveyedIsland island, Cavern cave)
        {
            Require(cave.Jointed && cave.Bedded, "New passage lost its joint section");
            foreach (var other in island.Relief.Caves)
            {
                if (other.Mouth.Equals(cave.Mouth)) continue;
                float span = cave.Depth+other.Depth+3*(cave.Radius+other.Radius);
                Require(other.Mouth.Distance(cave.Mouth) >= span-.001f, "Competing outlets opened on one face");
            }
            const float radius = Mechanics.SailorRadius + .005f, height = Mechanics.SailorHeight;
            Point rear = cave.Rear-cave.Inward*.54f;
            float y = cave.Floor+1.5f;
            Require(cave.Clip(cave.Mouth,y,rear,y,out float enter,out float exit) &&
                    enter == 0 && exit == 1 && cave.Clip(rear,y,cave.Mouth,y,out enter,out exit) &&
                    enter == 0 && exit == 1 && island.Sample(rear).Y > cave.Roof(rear)+.1f,
                    $"Closed sight line or missing cap at {cave.Mouth}");
            float room = float.PositiveInfinity;
            for (int step = 0; step <= 64; step++)
            {
                float z = (cave.Depth+cave.Apron-.54f)*(step/64f)-cave.Apron+.0002f;
                Point p = cave.Mouth+cave.Inward*z;
                var ground = island.Sample(p);
                float feet = cave.FloorAt(p,ground.Y);
                room = Min(room,cave.Roof(p,radius)-feet);
                Require(ground.Depth < .001f && feet <= ground.Y+.0001f &&
                        cave.Open(p,feet,radius,height,ground.Y) &&
                        !island.Relief.HitsEdge(p,feet,ground.Y,radius,height) &&
                        !island.Relief.InsideRock(p,feet,radius),
                        $"Blocked approach at {cave.Mouth}, depth {z}, headroom {room}");
                if (z <= .05f) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    Point edge = p+cave.Inward.Right*(side*cave.Reach(z,side > 0));
                    Require(cave.Contains(edge,-.0002f) && !cave.Contains(edge,.0002f) &&
                            cave.Roof(edge) > cave.FloorAt(edge), "Vault failed to meet its side");
                    Point sample = p+(edge-p)*.85f;
                    float foot = cave.FloorAt(sample), head = cave.Roof(sample);
                    float below = cave.Floor-.1f, length = cave.Height+1;
                    Require(cave.Clip(sample,below,sample,below+length,out float a,out float b) &&
                            Abs(below+a*length-foot) < .0005f && Abs(below+b*length-head) < .0005f,
                            "Sight ray escaped a deposited shoulder or ceiling");
                    Point test = (p+edge)*.5f;
                    float roof = cave.Roof(test,radius);
                    float sill = cave.FloorAt(test,float.PositiveInfinity,radius);
                    foreach (var d in Geometry.Bearings)
                        Require(roof <= cave.Roof(test+d*radius)+.0005f &&
                                sill >= cave.FloorAt(test+d*radius)-.0005f,
                                "Loaded shoulder passed a low joint or raised sill");
                }
            }
            return room;
        }
    }
}
