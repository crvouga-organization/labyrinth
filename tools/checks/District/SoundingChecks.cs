using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;
using static System.MathF;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Project onto the final render meshes independently of the terrain
        // fitter. A valid height in the chart alone cannot support a foot.
        sealed class CoastProbe
        {
            readonly Chunk mesh;
            readonly Dictionary<(int,int),List<int>> bins = new Dictionary<(int,int),List<int>>();
            static int Bin(float x) => (int)Floor(x*.25f);
            ref readonly Vertex Corner(int i) => ref mesh.Vertices[mesh.Indices[i]];

            internal CoastProbe(Chunk mesh, Point middle)
            {
                // Omit the horizon ring beyond the rotated survey.
                float radius = SurveyGrid.Span*Sqrt(2)+SurveyGrid.Step;
                int x0 = Bin(middle.X-radius), z0 = Bin(middle.Z-radius);
                int x1 = Bin(middle.X+radius), z1 = Bin(middle.Z+radius);
                this.mesh = mesh;
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    ref readonly var a = ref Corner(i);
                    ref readonly var b = ref Corner(i+1);
                    ref readonly var c = ref Corner(i+2);
                    int east = Math.Min(x1,Bin(Max(a.X,Max(b.X,c.X))));
                    int north = Math.Min(z1,Bin(Max(a.Z,Max(b.Z,c.Z))));
                    for (int x = Math.Max(x0,Bin(Min(a.X,Min(b.X,c.X)))); x <= east; x++)
                    for (int z = Math.Max(z0,Bin(Min(a.Z,Min(b.Z,c.Z)))); z <= north; z++)
                    {
                        if (!bins.TryGetValue((x,z),out var faces)) bins.Add((x,z),faces = new List<int>());
                        faces.Add(i);
                    }
                }
            }

            internal float Height(Point p)
            {
                if (bins.TryGetValue((Bin(p.X),Bin(p.Z)),out var faces))
                    foreach (int i in faces)
                    {
                        ref readonly var a = ref Corner(i);
                        ref readonly var b = ref Corner(i+1);
                        ref readonly var c = ref Corner(i+2);
                        double ux = b.X-a.X, uz = b.Z-a.Z, vx = c.X-a.X, vz = c.Z-a.Z;
                        double x = p.X-a.X, z = p.Z-a.Z, area = uz*vx-ux*vz;
                        if (area <= 0) continue;
                        double u = (z*vx-x*vz)/area, v = (uz*x-ux*z)/area;
                        if (u >= -1e-6 && v >= -1e-6 && u+v <= 1.000001)
                            return (float)(a.Y+u*(b.Y-a.Y)+v*(c.Y-a.Y));
                    }
                throw new InvalidOperationException($"no supporting face at {p}");
            }
        }

        // A fold between the endpoints of two 32 m profiles. The loss
        // of relief was largest where these ran beside half-metre strips.
        sealed class Fold : Yard, IIsland, ILayeredIsland
        {
            public IslandAtlas Atlas { get; } = new IslandAtlas(
                new LayerMap<LandCell>(new LandCell[SurveyGrid.Count]),null,null,
                new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),
                new LayerMap<RuinCell>(new RuinCell[SurveyGrid.Count]),null,null,
                new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]));

            internal bool Raised;
            internal Point Spur => SurveyGrid.At(SurveyGrid.Index(Frame.ToGeographic(new Point(-185,451))));
            internal Point Shoal => Frame.ToWorld(SurveyGrid.At(SurveyGrid.Index(
                Frame.ToGeographic(new Point(486,466)))));

            Surface IIsland.Sample(Point p)
            {
                if (Max(p.X,p.Z) < 400) return base.Sample(p);
                // A six-facet ridge with its crest on a survey node,
                // strictly inside the rotated presentation lattice.
                if (Abs(p.X+185) < 20 && Abs(p.Z-451) < 20)
                {
                    Point q = Frame.ToGeographic(p)-Spur;
                    float r = Max(Abs(q.X-q.Z),Max(Abs(q.X),Abs(q.Z)));
                    float ySpur = Raised ? Max(0,6-.75f*r) : 0;
                    return new Surface(ySpur,Harbor.Sea,.18f,.32f,.17f,0,0,default);
                }
                if (Abs(p.X-486) < 40 && Abs(p.Z-466) < 40)
                {
                    // The entire survey square has deep corners, but one
                    // occupied station can emerge between all of them.
                    float rise = Raised ? Max(0,8-2*p.Distance(Shoal)) : 0;
                    return new Surface(Harbor.Sea-5+rise,Harbor.Sea,.18f,.32f,.17f,0,0,default);
                }
                float flank = Max(0,Min(1,(160-Abs(Min(p.X,p.Z)))*.125f));
                float y = Raised ? flank*Max(0,3-.75f*Abs(Max(p.X,p.Z)-452)) : 0;
                return new Surface(y,Harbor.Sea,.18f,.32f,.17f,0,0,default);
            }
        }

        static void CheckBankNormals(Fold bank)
        {
            // The survey slope descends to the north. Add a millimetre
            // return on the other side of its rim and keep the first face.
            var a = new Workshop(bank).SlopeRim(false);
            var b = new Workshop(bank).SlopeRim(true);
            var split = new Workshop(bank).SlopeRim(true,split:true);
            Require(b.Vertices.SequenceEqual(split.Vertices) && b.Indices.SequenceEqual(split.Indices) &&
                    b.Waterline.SequenceEqual(split.Waterline),"a pause on the crease changed the bank");
            CheckMesh(a);
            CheckMesh(b);
            Require(a.Indices.Length == 3 && b.Indices.Length == 6 &&
                    b.Waterline.Length == b.Vertices.Length,"incomplete bank fold");
            for (int k = 0; k < 3; ++k)
            {
                int i = a.Indices[k], j = b.Indices[k];
                Require(At(a.Vertices[i]) == At(b.Vertices[j]) &&
                        Normal(a.Vertices[i]) == Normal(b.Vertices[j]) &&
                        a.Waterline[i] == b.Waterline[j],"return changed adjoining rock");
            }
            foreach (int k in new[] { 0, 2 })
            {
                int i = b.Indices[k], j = b.Indices[k == 0 ? 3 : 4];
                Require(At(b.Vertices[i]) == At(b.Vertices[j]) &&
                        b.Waterline[i] != 0 && b.Waterline[i] == b.Waterline[j] &&
                        Normal(b.Vertices[i]).Z > .5f && Normal(b.Vertices[j]).Z < -.5f,
                        "crease lost its place, stage or facing");
            }
        }

        static void CheckRidgeEdges(Chunk mesh, Point crest)
        {
            // A split belongs to both faces, including when the second
            // one approaches a subdivided edge from the other direction.
            var edges = new HashSet<(V from,V to)>();
            var corners = new Dictionary<(V point,V normal),int>();
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int index = mesh.Indices[i+k];
                var from = At(mesh.Vertices[index]);
                var to = At(mesh.Vertices[mesh.Indices[i+(k+1)%3]]);
                var middle = new Point((from.X+to.X)*.5f,(from.Z+to.Z)*.5f);
                if ((middle-crest).Squared > 8*8) continue;
                Require(edges.Add((from,to)), "two ridge faces used the same side of an edge");
                // A folded corner can have two normals. A smooth one must
                // retain its original index on both sides of the row.
                var key = (from,Normal(mesh.Vertices[index]));
                Require(!corners.TryGetValue(key,out int prior) || prior == index,
                        $"ridge corner at {from} was fitted twice");
                corners[key] = index;
            }
            Require(edges.Count > 0, "no fitted ridge edges");
            foreach (var edge in edges)
                Require(edges.Contains((edge.to,edge.from)), "a ridge edge split on only one face");
        }

        static void SurveyFold()
        {
            var bank = new Fold();
            CheckBankNormals(bank);
            var flat = new Workshop(bank).Landscape().First();
            bank.Raised = true;
            var crest = new Workshop(bank).Landscape().First();
            CheckRidgeEdges(crest,bank.Frame.ToWorld(bank.Spur));
            // The long terrace crosses consecutive half-metre rows.
            CheckRidgeEdges(crest,new Point(452,0));
            var before = new CoastProbe(flat,default);
            var after = new CoastProbe(crest,default);
            int extra = (crest.Indices.Length-flat.Indices.Length)/3;
            Require(extra < 10000,$"refitting two ridges used {extra} extra triangles");
            var sections = District.VisibleSections(crest).ToArray();
            Require(crest.Waterline.Length == crest.Vertices.Length && sections.Length > 1 &&
                    sections.All(part => ReferenceEquals(DistrictPanels.Fit(part),part.Waterline)) &&
                    Faces(new[] { crest }).SequenceEqual(Faces(sections)),
                    "repacking ground for visibility changed the bank material");
            foreach (float across in new[] { 1.25f, 43.5f, 76.5f })
            for (int k = 0; k <= 32; k++)
            {
                float station = 446+k;
                float y = Max(0,3-.75f*Abs(station-452));
                Point p = new Point(across,station), q = new Point(station,across);
                Require(before.Height(p) == 0 && before.Height(q) == 0 &&
                        Abs(after.Height(p)-y) < .001f && Abs(after.Height(q)-y) < .001f,
                        $"lost or invented a terrace at {p} or {q}");
            }
            for (int x = -32; x <= 32; x++)
            for (int z = -32; z <= 32; z++)
            {
                Point p = bank.Frame.ToWorld(bank.Spur + new Point(x*.25f,z*.25f));
                float y = ((IIsland)bank).Sample(p).Y;
                Require(before.Height(p) == 0 && Abs(after.Height(p)-y) < .12f,
                        $"missed a tilted survey ridge at {p}, fitted {after.Height(p):F3} against {y:F3}");
            }
            Require(before.Height(bank.Shoal) < Harbor.Sea-3 &&
                    Abs(after.Height(bank.Shoal)-Harbor.Sea-3) < .005f,
                    "lost a surveyed shoal between four deep soundings");
            Point yard = new Point(9.25f,1.5f);
            Require(before.Height(yard) == after.Height(yard),"raising the ridge moved the quay");
        }

        // One block above a receiver. Reverse the current without
        // changing the rock or sounding, then drown the strike point.
        static void RockShelter()
        {
            var bank = new GravelBank(Lithology.Granite,false);
            var rock = new RockProfile(bank.Block,bank.Frame,bank.Atlas.Land,true,((IIsland)bank).Sample);
            var old = new RockProfile(bank.Block,bank.Frame,bank.Atlas.Land,false);
            const int silt = 0x975876;
            static Vertex Bed(Point p, float y) => new Vertex(new V(p.X,y,p.Z),V.UnitY,0x776655,7);
            var here = Bed(rock.Center,rock.Base);
            float loss = Workshop.RockShade(rock,here);
            Require(loss > .32f && loss <= .44f && Workshop.RockShade(old,here) == 0 &&
                    Workshop.RockShade(rock,Bed(rock.Center,rock.Top)) == 0 &&
                    Workshop.RockShade(rock,Bed(rock.Center+rock.Axis*3,rock.Base)) == 0,
                    "buried, distant or historic rock shaded the occupied bank");
            var joint = rock.Joints;
            var peak = joint[joint.Sides];
            Point p = peak.At-rock.Axis*.08f;
            int Break(float speed, float emerged) =>
                Workshop.WaterContact(joint,p,peak.Y-emerged,rock.Axis*speed,silt);
            int front = Break(.75f,.25f);
            Require((front & 0xffff00) == (silt & 0xffff00) && (front & 255) < 3 &&
                    front < Break(-.75f,.25f) && front < Break(.25f,.25f) && front < Break(.75f,.05f) &&
                    Break(.07f,.25f) == silt && Break(.75f,0) == silt && Break(.75f,-.1f) == silt &&
                    Workshop.WaterContact(joint,p+rock.Axis*3,rock.Base,rock.Axis,silt) == silt,
                    "strike escaped the contact or ignored current, emergence or direction");
        }

        static void RockBeds(SurveyedIsland island, CoastProbe bed, Chunk water)
        {
            float gap = float.PositiveInfinity, high = 0, touch = 0;
            int count = 0;
            foreach (var rock in island.Relief.Rocks)
            {
                JointBlock joints = rock.Joints;
                if (joints == null) continue;
                for (int side = 0; side < joints.Sides; side++)
                {
                    int toe = joints.Count-joints.Sides;
                    var a = joints[toe+side];
                    var b = joints[toe+(side+1)%joints.Sides];
                    for (int k = 0; k < 17; k++)
                    {
                        float t = k/17f;
                        Point p = a.At+(b.At-a.At)*t;
                        float support = bed.Height(p);
                        float heel = a.Y+(b.Y-a.Y)*t;
                        float expected = island.Sample(p).Y;
                        float error = Abs(support-expected);
                        if (k == 0) touch = Max(touch,error);
                        gap = Min(gap,support-heel);
                        high = Max(high,error);
                        count++;
                        if (support-heel < .01f || error >= (k == 0 ? .01f : .05f))
                            throw new InvalidOperationException(
                                $"rock profile {island.Seed} {rock.Center} at {p}, bed {support:F4}/{expected:F4}, heel {heel:F4}");
                    }
                }
            }
            int breaks = 0;
            foreach (var v in water.Vertices)
            {
                if (v.B*255 >= 64) continue;
                var p = new Point(v.X,v.Z);
                var s = island.Sample(p);
                bool strike = false;
                foreach (var rock in island.Relief.Rocks)
                {
                    var joint = rock.Joints;
                    if (joint == null || rock.Center.Distance(p) > rock.Radius+.5f) continue;
                    var peak = joint[joint.Sides];
                    var crest = island.Sample(peak.At);
                    if (peak.Y > Max(v.Y,crest.Water) && crest.Depth > 0 && crest.Flow.Length > .08f &&
                        v.Y > s.Y && s.Flow.Length > .08f && joint.Clearance(p,v.Y) < .075f)
                        strike = true;
                }
                if (!strike) throw new InvalidOperationException($"seed {island.Seed}, unsupported breaking water at {p}");
                breaks++;
            }
            // Without a ring of fitted edges, one corner on the lip
            // can light an unrelated face far downstream. Test both
            // directions at quarter intervals on actual wet edges.
            if (breaks > 0)
            for (int i = 0; i < water.Indices.Length; i += 3)
            {
                var a = water.Vertices[water.Indices[i]];
                var b = water.Vertices[water.Indices[i+1]];
                var c = water.Vertices[water.Indices[i+2]];
                Margin(a,b); Margin(b,c); Margin(c,a);
            }
            void Margin(Vertex a, Vertex b)
            {
                static float Code(Vertex vertex) => Max(0,1-Round(255*vertex.B)/64);
                if (a.B*255 >= 64 && b.B*255 >= 64) return;
                for (int k = 1; k < 4; k++)
                {
                    float t = k*.25f;
                    if (Code(a)*(1-t)+Code(b)*t < .125f) continue;
                    Point p = new Point(a.X+t*(b.X-a.X),a.Z+t*(b.Z-a.Z));
                    float y = a.Y+t*(b.Y-a.Y);
                    float clearance = float.PositiveInfinity;
                    foreach (var rock in island.Relief.Rocks)
                        if (rock.Joints != null && rock.Center.Distance(p) <= rock.Radius+.5f)
                            clearance = Min(clearance,rock.Joints.Clearance(p,y));
                    if (clearance > .20f)
                        throw new InvalidOperationException($"seed {island.Seed}, wake escaped the joint at {p}");
                }
            }
            if (count == 0) return;
            Console.WriteLine($"Bedrock {island.Seed}, {count} samples, toe within {1000*touch:F3} mm, " +
                              $"edge within {1000*high:F3} mm, heel depth {gap:F3} m, {breaks} wake pins.");
        }

        // Independent of the boat-frame rows, roads and occupied paths.
        // Check the dry survey stations and their half-step neighbours
        // against the final terrain mesh, including any detached islets.
        static void OpenCountry(SurveyedIsland island, CoastProbe bed)
        {
            if (!island.Atlas.JointedRock) return;
            int count = 0;
            float rise = 0, drop = 0;
            var east = new Point(.5f*SurveyGrid.Step,0);
            var north = new Point(0,.5f*SurveyGrid.Step);
            for (int i = 0; i < SurveyGrid.Count; i++)
            {
                if (island.Atlas.Land[i].Depth > 0) continue;
                var p = SurveyGrid.At(i);
                Check(p); Check(p+east); Check(p+north); Check(p+east+north);
            }
            Require(count > 0,"no dry ground in the open-country survey");
            Console.WriteLine($"Open country {count} probes, peak rise {rise:F3} m and drop {drop:F3} m.");

            void Check(Point geographic)
            {
                var p = island.Frame.ToWorld(geographic);
                if (island.Relief.Cut(p,out _)) return;
                float y = ((IIslandLevels)island).Elevation(p,out float water);
                if (y < water) return;
                float gap = bed.Height(p)-y;
                if (!(Abs(gap) < .15f))
                    throw new InvalidOperationException($"open ground differs by {gap:F3} m at {p}");
                rise = Max(rise,gap);
                drop = Max(drop,-gap);
                count++;
            }
        }

        static void BankPigment(SurveyedIsland chart, Chunk ground)
        {
            if (!chart.Atlas.JointedRock)
            {
                Require(ground.Waterline.Length == 0,"archived ground acquired a waterline");
                return;
            }
            Require(ground.Waterline.Length == ground.Vertices.Length,"ground lost its occupied stage");
            int damp = 0, dry = 0;
            for (int i=0; i < ground.Vertices.Length; i++)
            {
                ref readonly var v = ref ground.Vertices[i];
                Point p = new Point(v.X,v.Z);
                if (v.Material != 7 || chart.Relief.Cut(p,out _)) continue;
                ((IIslandLevels)chart).Elevation(p,out float water);
                int code = (int)Max(0,Min(255,128+Round((Max(water,Harbor.Sea)-v.Y)*64)));
                if (ground.Waterline[i] != code)
                    throw new InvalidOperationException($"ground face at {p} expected {code} got {ground.Waterline[i]}");
                if (code == 0) dry++;
                if (code >= 107 && code < 128) damp++;
            }
            Require(damp > 0 && dry > 0,"waterline omitted the dry or damp side of this shore");
        }

        static void DrinkingPlaces(SurveyedIsland island, WildlifeRoutes routes, CoastProbe bed, CoastProbe stage)
        {
            int count = 0;
            float largest = 0;
            foreach (var group in routes.Ranges)
            {
                if (group.HomeStatus != TrailEnd.Resource || WildMuzzle.For(group.Species.Form).High <= 0) continue;
                bool arrived = group.Water.End == TrailEnd.Resource;
                Require(group.DrinkingAt.HasValue == arrived, "mammal water contact disagrees with its walk");
                if (!arrived) continue;
                Point at = group.DrinkingAt.Value;
                var bank = island.Sample(at);
                float ground = bed.Height(at), water = stage.Height(at);
                float error = Max(Abs(ground-bank.Y),Abs(water-bank.Water));
                if (!(bank.Depth > 0 && water > ground && error < .005f))
                    throw new InvalidOperationException(
                        $"seed {island.Seed} drink {group.Index} at {at}, depth {water-ground:F4}/{bank.Depth:F4}, bed {ground:F4}/{bank.Y:F4}, surface {water:F4}/{bank.Water:F4}");
                largest = Max(largest,error);
                Point pool = group.DrinkingSource.Value;
                Require(SurveyGrid.Index(island.Frame.ToGeographic(pool)) == group.Colony.Water &&
                        island.Sample(pool).Depth > 0, "a drinking trail left its recorded pool");
                // Check between the fitter's own stations. Even a thin
                // fan from the dry bank can separate a shallow edge.
                float width = pool.Distance(at);
                int countAlong = (int)Ceiling(width/(width < .5f ? .002f : .025f));
                for (int j = 1; j <= countAlong; ++j)
                {
                    Point p = at+(pool-at)*(j/(float)countAlong);
                    if (island.Sample(p).Depth <= .005f || stage.Height(p) > bed.Height(p)) continue;
                    throw new InvalidOperationException($"seed {island.Seed} detached drink {group.Index} at {p}");
                }
                ++count;
            }
            Console.WriteLine($"Drinks {island.Seed}, {count} wet contacts within {largest*1000:F2} mm.");
        }

        static void Soundings(SurveyedIsland island, WildlifeRoutes routes, Chunk ground, Chunk water)
        {
            BankPigment(island,ground);
            Point middle = island.Frame.ToWorld(default);
            var bed = new CoastProbe(ground,middle);
            var stage = new CoastProbe(water,middle);
            var land = island.Atlas.Land;
            DrinkingPlaces(island,routes,bed,stage);
            RockBeds(island,bed,water);
            OpenCountry(island,bed);
            int wet = 0, contacts = 0;
            float greatest = 0, gap = 0;
            void River(Point p)
            {
                Surface s = island.Sample(p);
                if (s.Depth < .03f) return;
                float y = bed.Height(p), top = stage.Height(p);
                float error = Max(Abs(s.Y-y),Abs(s.Water-top));
                if (!(top > y && error < .05f))
                    throw new InvalidOperationException(
                        $"seed {island.Seed} wet reach {p}, depth {top-y:F4}/{s.Depth:F4}, bed {y:F4}/{s.Y:F4}");
                greatest = Max(greatest,error);
                wet++;
            }
            for (int i = 0; i < land.Cells.Count; i++)
            {
                var here = land[i];
                if (here.Depth <= 0 || (here.Form & Landform.Sea) != 0) continue;
                Point a = island.Frame.ToWorld(SurveyGrid.At(i));
                River(a);
                if ((here.Form & Landform.Channel) == 0 || here.Downstream < 0 ||
                    land[here.Downstream].Depth <= 0) continue;
                Point b = island.Frame.ToWorld(SurveyGrid.At(here.Downstream));
                for (int j = 1; j <= 16; j++) River(a+(b-a)*(j/16f));
            }

            CoastProbe bark = null;
            void Touch(TrailPoint step)
            {
                if (step.Support is not (WildSupport.Water or WildSupport.Ground)) return;
                float floor = bed.Height(step.At);
                if (step.Support == WildSupport.Ground && island.Relief.OnTimber(step.At, out float top) &&
                    top > floor && step.Y >= top - .05f)
                {
                    // Sound the actual bark. A small animal on the bed
                    // beneath the timber still needs the lower face.
                    if (bark == null)
                    {
                        var wood = new Workshop(island);
                        wood.Landscape().First();
                        wood.Masonry();
                        bark = new CoastProbe(wood.Take(), middle);
                    }
                    floor = bark.Height(step.At);
                }
                float error = step.Support == WildSupport.Ground ? Abs(step.Y-floor) :
                    Max(0,Max(floor-step.Y,step.Y-stage.Height(step.At)));
                if (!(error < .05f))
                    throw new InvalidOperationException(
                        $"seed {island.Seed} wildlife {step.Support} at {step.At} misses by {error:F4} m");
                gap = Max(gap,error);
                contacts++;
            }
            void Walk(WildTrail path)
            {
                for (int k = 0; k < path.Count; k++)
                {
                    Touch(path[k]);
                    if (k == 0) continue;
                    for (int j = 1; j < 4; j++)
                    {
                        path.At(path[k-1].Along+(path[k].Along-path[k-1].Along)*(j*.25f),
                                out var step,out _,out _);
                        Touch(step);
                    }
                }
                if (path.Inbound != path) Walk(path.Inbound);
            }
            foreach (var range in routes.Ranges)
                if (range.HomeStatus == TrailEnd.Resource)
                {
                    Walk(range.Food);
                    Walk(range.Water);
                }
            Console.WriteLine($"Soundings {island.Seed}, {wet} wet sections within {greatest*1000:F2} mm, " +
                              $"{contacts} wildlife contacts within {gap*1000:F2} mm.");
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal Chunk SlopeRim(bool folded, bool split = false)
        {
            V up = V.Normalize(Y+Z);
            stages = new MeshPages<float>();
            void Corner(V p)
            {
                Add(p,up,0x83665a,Earth);
                stages.Add(p.Y+.125f);
            }
            Corner(V.Zero);
            Corner(Z-Y);
            Corner(2*X);
            Face(0,1,2);
            if (folded)
            {
                Corner(X-.001f*Z-.04f*Y);
                Face(0,2,3);
            }
            if (split) FinishGround(0,3);
            FinishGround(split ? 3 : 0,indices.Count);
            return TakeGround();
        }
    }
}
