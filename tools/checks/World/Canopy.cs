using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckCanopy(SurveyedIsland island) => DistrictChecks.TreeCrowns(island);
    }

    internal static partial class DistrictChecks
    {
        internal static void TreeCrowns(SurveyedIsland island)
        {
            var forest = new Workshop(island);
            var routes = new WildlifeRoutes(island);
            forest.SurveyRefuges(routes);
            var nests = routes.Ranges.Where(r => r.HomeStatus == TrailEnd.Resource &&
                r.Food[0].Support == WildSupport.Perch && r.Colony.Home == Refuge.Nest &&
                r.Species.Form != Creature.Ant).ToLookup(r => r.Colony.Root);
            _ = forest.Landscape().ToArray();
            WorldSuite.CheckRockSurfaces(island, forest.StoneFaces());
            forest.SurveyTreeBed();
            var cut = new PlantCut(island);
            int total = 0, trees = 0, packets = 0, peak = 0, peakTree = 0, pins = 0;
            long size = 0;
            bool changed = false;
            float spread = 0, height = 0;
            int climbers = 0, segments = 0, sparsest = int.MaxValue;
            float clearance = float.PositiveInfinity, far = float.NegativeInfinity;
            for (int tile = 0; tile < SurveyGrid.Chunks*SurveyGrid.Chunks; ++tile)
            {
                var patch = cut.Resolve(tile);
                var bed = patch.Where(p => p.Tier == PlantTier.Tree).ToArray();
                var (wood, leaves) = forest.Canopy(bed);
                if (bed.Length == 0)
                {
                    Require(wood == null && leaves == null, "Unplanted tree");
                    continue;
                }
                Require(wood != null && wood.Bark && leaves != null && leaves.LeafCorners.Length > 0,
                        "Missing wood or foliage batch");
                int budget = 0;
                foreach (var chunk in new[] { wood, leaves })
                {
                    Require(chunk.CastsShadow && !chunk.PlantDetail && chunk.Group == 0 &&
                            chunk.Vertices.Length < 65536, "Wide or short range canopy");
                    budget += chunk.Indices.Length/3;
                    size += 40L*chunk.Vertices.Length+4L*chunk.Indices.Length+
                            chunk.LeafFlex.Length+chunk.LeafCorners.Length;
                    peak = Math.Max(peak,chunk.Indices.Length/3);
                    ++packets;
                }
                int pieces = 0;
                foreach (var plant in bed)
                {
                    var site = plant.Site;
                    var form = FieldGuide.Plant(site.Subtype).Form;
                    var (bark, sprigs) = forest.Canopy(new[] { plant });
                    var at = island.Frame.ToWorld(site.At);
                    string name = $"Canopy {island.Seed} at {plant.Sample}, species {site.Subtype}";
                    ++trees;
                    forest.CheckWood(plant,bark,name);
                    Require(sprigs != null,name+" lost its living crown");
                    sparsest = Math.Min(sparsest,sprigs.Vertices.Length/4);
                    int n = (bark.Indices.Length+sprigs.Indices.Length)/3;
                    pieces += n;
                    peakTree = Math.Max(peakTree,n);
                    try
                    {
                        CheckMesh(bark);
                        CheckMesh(sprigs);
                    }
                    catch (Exception e) { throw new InvalidOperationException(name,e); }
                    PlantSupport.Perch(site,out Point bearing,out float y,out _);
                    Point p = island.Frame.ToWorld(bearing);
                    V surface = new V(p.X,y,p.Z);
                    var nestsHere = nests[site.At];
                    if (nestsHere.Any())
                    {
                        float load = ReliefAt(bark,surface,false,.002f);
                        foreach (var r in nestsHere)
                        {
                            var art = new Workshop(island);
                            art.HomeSign(r,surface,V.UnitY,0);
                            var cup = art.Take();
                            Require(Abs(ReliefAt(cup,surface,false,.002f)) < .0003f &&
                                load <= .0003f && load + ReliefAt(cup,surface,true,1) >= -.0003f,
                                name+" lost the lining or the bearing under it");
                        }
                    }
                    else Require(bark.Vertices.Any(w => V.DistanceSquared(At(w),surface) < 1e-7f) ||
                                 Abs(ReliefAt(bark,surface,false,.002f)) < .0003f,name+" lost the perch");
                    foreach (var vine in patch)
                    {
                        if (vine.Site.Kind != Feature.Vine || vine.Support != Rooting.Tree ||
                            vine.Stem != plant.Stem) continue;
                        var runner = forest.SampleRunner(vine);
                        Require(runner != null,name+" missing vine");
                        CheckMesh(runner);
                        CheckRunner(bark,runner,ref clearance,ref far,name);
                        segments += runner.Vertices.Length/4;
                        ++climbers;
                    }
                    var v = sprigs.Vertices;
                    for (int i = 0; i < v.Length; ++i)
                    {
                        spread = Max(spread, new Point(v[i].X,v[i].Z).Distance(at)/site.Radius);
                        height = Max(height, (v[i].Y-site.Y)/site.Height);
                        if (i%4 != 0 || form == GrowthForm.Palm || form == GrowthForm.Conifer) continue;
                        V pin = (At(v[i])+At(v[i+1]))*.5f;
                        Require(bark.Vertices.Any(w => V.DistanceSquared(pin,At(w)) < 1e-7f),
                                "Spray separated from its twig");
                        ++pins;
                    }
                    if (changed || form != GrowthForm.Broadleaf) continue;
                    // Change just incident light on one broadleaf. The bark,
                    // animals' support and all other stems must stay fixed.
                    var altered = new PlantObservation(site,plant.Tier,plant.Support,plant.Sample,
                        plant.Donor,plant.Stem,plant.Cover,plant.Light > 127 ? (byte)0 : byte.MaxValue,plant.Moisture);
                    var alt = forest.Canopy(new[] { altered });
                    Require(Same(bark,alt.Bark) && alt.Leaves != null && !Same(sprigs,alt.Leaves),
                            "Sun changed the fork or left every leaf identical");
                    changed = true;
                }
                Require(budget == pieces, "Missing or duplicated stem");
                var again = forest.Canopy(bed);
                Require(Same(wood,again.Bark) && Same(leaves,again.Leaves), "Refitting a tree changed the tile");
                total += budget;
            }
            CheckWallVines(forest,island.Seed);
            Require(trees == island.Trees.Count, "Canopy lost an installed tree");
            Require(spread <= 1.001f && height <= 1.001f,"Unbounded sprays");
            Require(peakTree <= 390 && total <= trees*284L && size <= trees*20100L,
                    $"Tree or canopy packet over budget at {peakTree} peak, {total}/{trees} triangles, {size} bytes");
            Console.WriteLine($"Canopy {island.Seed} {trees} trees, {packets} batches, {peak} busiest, " +
                $"{peakTree} largest, {total} triangles, {size} bytes, {pins} pinned sprays, " +
                $"{(trees == 0 ? 0 : sparsest)} sparsest, light {changed}, " +
                $"reach {spread:0.000}, height {height:0.000}, {climbers} vines, {segments} spans"+
                (climbers == 0 ? "" : $", {clearance*1000:0.000} to {far*1000:0.000} mm above bark"));
        }

        // Recover the half-spaces of the emitted trunk itself. Test the full
        // runner between leaf contacts against the correct set of faces,
        // including both edges and the bend at the waist.
        static void CheckRunner(Chunk bark, Chunk runner, ref float clearance, ref float far, string name)
        {
            int sides = bark.Indices[2]-1;
            Require(sides >= 5 && sides <= 7 && runner.Vertices.Length%4 == 0, name+" malformed host");
            V P(int index) => At(bark.Vertices[index]);
            V center = default, axis = default;
            for (int i = 0; i < sides; i++)
            {
                center += P(sides+i);
                axis += P(2*sides+i)-P(i);
            }
            center /= sides;
            float Signed(V point)
            {
                float outside = float.NegativeInfinity;
                int row = V.Dot(point-center,axis) >= 0 ? sides : 0;
                for (int j = 0; j < sides; ++j)
                {
                    V a = P(row+j), b = P(row+(j+1)%sides), c = P(row+j+sides);
                    V normal = V.Normalize(V.Cross(b-a,c-a));
                    outside = Max(outside,V.Dot(point-a,normal));
                }
                return outside;
            }
            var v = runner.Vertices;
            for (int i = 0; i < v.Length; i+=4)
            {
                V a = (At(v[i])+At(v[i+1]))*.5f, b = (At(v[i+2])+At(v[i+3]))*.5f;
                if (i > 0)
                    Require(V.DistanceSquared(a,(At(v[i-1])+At(v[i-2]))*.5f) < .0000001f,"Broken vine joint");
                for (int k = 0; k <= 16; k++)
                {
                    float t = k/16f;
                    float d = Signed(V.Lerp(a,b,t));
                    clearance = Min(clearance,d);
                    far = Max(far,d);
                    Require(d > -.0002f && d < .0092f,name+" vine inside or clear of host");
                    Require(Signed(V.Lerp(At(v[i]),At(v[i+3]),t)) >= -.0002f &&
                            Signed(V.Lerp(At(v[i+1]),At(v[i+2]),t)) >= -.0002f,name+" ribbon through bark");
                }
            }
        }
    }
}

// The checks run without the optional ingredient library. Use the same
// measured ground grid that also supports the masonry on that path.
namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Keep the foundation in the same bark batch at every range.
        // Each shoot is emitted only after all its supports have been fitted.
        internal (Chunk Bark, Chunk Leaves) Canopy(IReadOnlyList<PlantObservation> bed)
        {
            for (int i = 0; i < bed.Count; ++i)
                if (bed[i].Tier == PlantTier.Tree) CanopyStem(bed[i]);
            if (!HasMesh) return default;
            var bark = new Chunk(0,vertices.Take(),indices.Take(),bark:true);
            foreach (var shoot in crownLeaves) shoot.Open(this);
            crownLeaves.Clear();
            return (bark,HasMesh ? TakeCards(true) : null);
        }

        // Walk a tall animal and a short one under the same fixed tree.
        // The bole is the first three rings in the fitted wood. Use the
        // held measurements for all other bark, including low laterals.
        internal void CheckWood(PlantObservation plant, Chunk bark, string name)
        {
            var site = plant.Site;
            var g = new Habit(this,plant);
            var fan = g.Roots;
            float foot = g.Stem.Foot.Y;
            float low = PlantSupport.RootReach(site,.40f);
            float high = PlantSupport.RootReach(site,1.80f);
            float bole = PlantSupport.TrunkReach(site,0);
            Require(high >= low && PlantSupport.TrunkReach(site,site.Height+.01f) == 0,
                    name+" inconsistent headroom");
            for (int i = 0; i < bark.Vertices.Length; ++i)
            {
                ref readonly var v = ref bark.Vertices[i];
                float span = fan.Origin.Distance(new Point(v.X,v.Z))-.0003f;
                if (i < 3*g.Stem.Sides) Require(span <= bole,name+" leaning bole");
                if (v.Y <= foot+.4f) Require(span <= low,name+" low root");
                if (v.Y <= foot+1.8f) Require(span <= high,name+" low branch");
            }
            // Each projected edge is straight. The furthest point
            // relative to a linear allowance is at an endpoint or at
            // its crossing of the foot plane.
            for (int i = 0; i < 12*g.Stem.Sides; ++i)
            {
                ref readonly var p = ref bark.Vertices[bark.Indices[i]];
                ref readonly var q = ref bark.Vertices[bark.Indices[i%3 == 2 ? i-2 : i+1]];
                var a = new Point(p.X,p.Z);
                float h = p.Y-foot;
                if (h < 0 && q.Y > foot)
                {
                    a += (new Point(q.X,q.Z)-a)*(-h/(q.Y-p.Y));
                    h = 0;
                }
                Require(fan.Origin.Distance(a) <= PlantSupport.LowerTrunkReach(site,h)+.0003f,
                        name+" lower trunk");
            }
            // Some arms are suppressed by the verge or masonry. Locate
            // the actual projected bend and toe of each surviving rib.
            var form = FieldGuide.Plant(site.Subtype).Form;
            RootFlare(g,form);
            if (!HasMesh) return;
            var ribs = vertices.Take();
            var faces = indices.Take();
            bool stilt = form == GrowthForm.Mangrove;
            float reach = PlantSupport.RootReach(site);
            Point At(int i) => new Point(ribs[i].X,ribs[i].Z);
            Point Mid(int i) => stilt ? (At(i)+At(i+1)+At(i+2))*(1f/3) : (At(i)+At(i+2))*.5f;
            V Read(Vertex v) => new V(v.X,v.Y,v.Z);
            // Check the emitted triangles independently of the planned
            // arm. A buried skirt can meet the bank. Daylight wood
            // cannot cut through a standing face on the other side.
            if (habitat.BeddedRock)
            foreach (var rock in IslandRelief.For(island).Rocks)
            {
                if (rock.Center.Distance(fan.Origin) > reach+rock.Radius) continue;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    V a = Read(ribs[faces[i]]);
                    V u = Read(ribs[faces[i+1]])-a, v = Read(ribs[faces[i+2]])-a;
                    for (int s = 0; s <= 8; s++)
                    for (int t = 0; t <= 8-s; t++)
                    {
                        V p = a+u*(s/8f)+v*(t/8f);
                        Point at = Horizontal(p);
                        if (rock.Joints.Clearance(at,p.Y) >= -.001f) continue;
                        float ground = island.Sample(at).Y;
                        Require(p.Y <= ground+.01f || rock.Roof(at) <= ground+.05f,
                                name+" root entered exposed rock at "+at);
                    }
                }
            }
            if (!stilt)
                for (int i = 0; i < faces.Length; i += 3)
                {
                    V p = Read(ribs[faces[i]]);
                    V normal = V.Cross(Read(ribs[faces[i+1]])-p,Read(ribs[faces[i+2]])-p);
                    Require(normal.Y > 0,name+" folded root");
                }
            for (int i = 0; i < ribs.Length; ++i)
                Require(At(i).Distance(fan.Origin) <= reach+.0003f,name+" flared root");
            int step = stilt ? 3 : 6, row = 0;
            for (int i = 0; i < fan.Count && row < ribs.Length; ++i)
            {
                var arm = fan[i];
                if (arm.Bend.Distance(Mid(row+step)) > .0003f) continue;
                Point tip = stilt ? Mid(row+6) : At(row+9);
                Require(arm.Toe.Distance(tip) <= .0003f,name+" root tip");
                if (!stilt)
                {
                    Require(roots.Bearing(arm.Toe,out V toe,out _,out _) &&
                            Abs(toe.Y-ribs[row+9].Y-.025f-arm.TipRadius*.56f) < .0003f,
                            name+" root tip depth");
                    Require(roots.Bearing(arm.Bend,out V ankle,out _,out _),name+" missing root bend");
                    Point axis = arm.Bend-fan.Origin;
                    float t = (Mid(row+3)-fan.Origin).Dot(axis)/axis.Squared;
                    Require(t > .4f && t < .7f,name+" missing knee");
                    float knee = foot+(ankle.Y-foot)*t;
                    Rib(row,fan.Origin,arm.HeelRadius,foot);
                    Rib(row+3,fan.Origin+axis*t,arm.HeelRadius+(arm.Radius-arm.HeelRadius)*t,knee);
                    Rib(row+6,arm.Bend,arm.Radius,ankle.Y);

                    V top = Read(ribs[row+1]);
                    Require(top.Y > g.Stem.Start.Y && top.Y <= foot+arm.Rise+.0003f &&
                            At(row+1).Distance(fan.Origin) <= arm.HeelRadius+.0003f,name+" high root");
                    // A tilted bole cuts the support obliquely. Check
                    // each side of the actual segment containing the top.
                    int sides = g.Stem.Sides;
                    int first = V.Dot(top-g.Stem.Waist,g.Stem.Fork-g.Stem.Start) < 0 ? 0 : sides;
                    for (int j = 0; j < sides; ++j)
                    {
                        V a = Read(bark.Vertices[first+j]);
                        V b = Read(bark.Vertices[first+(j+1)%sides]);
                        V c = Read(bark.Vertices[first+j+sides]);
                        Require(V.Dot(V.Cross(b-a,c-a),top-a) < 0,name+" detached root shoulder");
                    }
                    Require(ribs[row+4].Y <= knee+arm.Rise*.46f+.0003f &&
                            ribs[row+7].Y <= ankle.Y+arm.Rise*.22f+.0003f,name+" raised root ridge");
                }
                row += stilt ? 9 : 10;
                if (arm.HasSpur && row < ribs.Length && arm.Bend.Distance(Mid(row)) <= .0003f)
                {
                    Require(arm.Spur.Distance(Mid(row+step)) <= .0003f,name+" stilt toe");
                    row += 2*step;
                }
            }
            Require(row == ribs.Length,name+" root bend");

            // The middle projection is an interpolation of the two
            // shared widths. Check both sides against their own soil.
            void Rib(int i, Point centre, float width, float level)
            {
                Require(Mid(i).Distance(centre) < .0003f,name+" shifted root");
                if (i != row)
                    Require(At(i+1).Distance(centre) <= width+.0003f,name+" wide root ridge");
                for (int j = i; j <= i+2; j += 2)
                {
                    Require(Abs(At(j).Distance(centre)-width) < .0003f,name+" root width");
                    if (roots.Bearing(At(j),out V ground,out _,out _))
                    {
                        float depth = Min(ground.Y,level)-ribs[j].Y;
                        Require(depth >= .0155f && depth <= .0475f,name+" root edge depth");
                    }
                }
            }
        }

        internal Chunk SampleRunner(PlantObservation vine)
        {
            Epiphyte(vine);
            smallLeaves.Clear();
            return HasMesh ? new Chunk(0,vertices.Take(),indices.Take(),castsShadow:false,plantDetail:true) : null;
        }

        internal void SurveyTreeBed()
        {
            bool ready = false;
            FitCommunities(stoneGrid.Value,ref ready);
            Require(ready,"Unfitted tree bed");
        }
    }
}
