using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using V = System.Numerics.Vector3;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckMeadow(CoverBeds beds)
        {
            var soil = new Surface(0,Harbor.Sea,.8f,.68f,0,.8f,0,default);
            var undisturbed = beds.Read(beds.Forest,soil);
            var trail = beds.Read(beds.Trail,soil);
            var clearing = beds.Read(beds.Cut,soil);
            var cropped = beds.Read(beds.Forest,soil,true);
            float Standing(CoverSpot spot) => CoverScatter.HeadHeight(.48f,spot);
            Require(Standing(undisturbed) > .27f && Standing(trail) == 0 && Standing(clearing) == 0 &&
                    Standing(cropped) == 0 && undisturbed.Moisture == trail.Moisture &&
                    undisturbed.Bed.HeatC == cropped.Bed.HeatC,
                    "Felling, traffic or grazing failed to crop the seed heads independently of the soil");

            // Repeat a single grass plot with only the rain stored in
            // the soil, exposure, grazing or foot pressure changed.
            var wet = beds.Read(beds.Moist,soil);
            var dry = beds.Read(beds.Dry,soil);
            var cut = beds.Read(beds.Moist,soil,true);
            var walked = wet;
            walked.Pressed = .72f;
            var shallow = beds.Read(beds.Shingle,soil);
            float Leaves(CoverSpot s) => RegionalCover.Leaves(s,true);
            Require(Leaves(wet) > Leaves(dry) && Leaves(dry) > .18f && Leaves(shallow) == 0 &&
                    Leaves(cut) == 0 && Leaves(walked) < .31f * Leaves(wet) &&
                    wet.Bed.SoilCm == dry.Bed.SoilCm && wet.Moisture == cut.Moisture &&
                    wet.Moisture == walked.Moisture && wet.Tall == walked.Tall,
                    $"Dry {Leaves(dry):F2}, wet {Leaves(wet):F2}, shallow {Leaves(shallow):F2}, " +
                    $"walked {Leaves(walked):F2}, pasture {Leaves(cut):F2} m of standing grass");
            Require(RegionalCover.Standing(wet.Bed) > RegionalCover.Standing(dry.Bed) &&
                    RegionalCover.Standing(dry.Bed) > RegionalCover.Standing(shallow.Bed) &&
                    RegionalCover.Standing(undisturbed.Bed) > RegionalCover.Standing(trail.Bed) &&
                    RegionalCover.Standing(undisturbed.Bed) > RegionalCover.Standing(clearing.Bed),
                    "Shade, browsing, soil or water no longer reach the distant meadow");
            var spot = new LandMottle(default);
            Require(spot.Lush(dry.Moisture) < spot.Lush(wet.Moisture),
                    "A dry flank and the wet hollow below it carried the same grass colour");

            foreach (var kind in new[] { PlantKind.Oat, PlantKind.Plume, PlantKind.Tussock })
            {
                Require(!CoverPlants.At(kind).Casts,"Meadow grass was batched into the shadow atlas");
                for (int level = 0; level < 2; level++)
                {
                    CoverPlants.Build(kind,level,out var points,out var faces);
                    Require(faces.Length <= 3 * (level == 0 ? 48 : kind == PlantKind.Tussock ? 15 : 8) &&
                            points.All(p => p.Skin == 128 && p.Phase == points[0].Phase) &&
                            points.Min(p => p.Y) < 0 && points.Max(p => p.Sway) > 0,
                            $"A {kind} tussock lost its roots, shared bend or surface budget");
                }
            }
        }

        static void CheckStandingGround(IIsland island)
        {
            if (island is not ILayeredIsland land) return;
            // A ground vertex has the same surface, family and water
            // bytes before and after folding cover into its last tint.
            const int n = 17, stride = 32;
            var corners = new DistrictCorner[n*n];
            var bytes = MemoryMarshal.AsBytes(corners.AsSpan());
            Require(bytes.Length == stride * corners.Length, "District vertex layout changed");
            var faces = new List<int>();
            Point at = island.Road[island.Road.Count / 2];
            for (int j = 0; j < n; ++j)
            for (int i = 0; i < n; ++i)
            {
                int k = j*n+i;
                Point p = at + new Point(i-n/2,j-n/2) * 1.5f;
                float y = island.Sample(p).Y;
                var root = new GroundFacts(land,p,y,1);
                var v = new Vertex(new V(p.X,y,p.Z),V.UnitY,0x8b183f,7);
                var c = corners[k] = new DistrictCorner(v,null,0,false,water:land);
                int tag = bytes[stride*k+27];
                Require(c.Material == 7 && !c.Plain && c.R == 139 && c.G == 24 && c.B == 63 &&
                        c.LeafFlex == WaterBrook.Sounding(land,p,y,0) && c.Pigment == root.Sand &&
                        c.Wheel == root.Litter && c.Detail == root.Moisture &&
                        (land.Atlas?.StandHistory == true ?
                        MathF.Abs((tag-8)/247f - RegionalCover.Standing(root)) <= .51f/247 : tag == 7),
                        $"Ground upload changed the survey at {p} on {island.Seed}");
                // On the same patch the mineral may occupy only the
                // untilled corners, even along a field edge or a grazed bank.
                byte field = (byte)(i % 5 == 0 ? 255 : i % 5 == 1 ? 89 : 0);
                var sample = new Vertex(new V(p.X,y,p.Z),V.UnitY,0x8b1800 | field,7);
                var layer = corners[k] = new DistrictCorner(sample,null,0,false,water:land);
                Require(layer.PaintBlue == field && (field == 0 || layer.B == field) &&
                        layer.R == c.R && layer.G == c.G && layer.LeafFlex == c.LeafFlex &&
                        layer.Pigment == c.Pigment && layer.Wheel == c.Wheel && layer.Detail == c.Detail &&
                        bytes[stride*k+27] == tag,
                        $"A stone crossed a field edge or changed water at {p} on {island.Seed}");
                if (i == 0 || j == 0) continue;
                faces.AddRange(new[] { k-n-1,k-1,k-n,k-n,k-1,k });
            }
            var original = (DistrictCorner[])corners.Clone();
            var old = MemoryMarshal.AsBytes(original.AsSpan());
            for (int i = 0; i < original.Length; i++)
            {
                old[stride*i+26] = corners[i].PaintBlue;
                old[stride*i+27] = 7;
            }
            var ids = faces.ToArray();
            Shape Reduced(DistrictCorner[] input) => new Reducer().Reduce(new Shape(input,ids),.25f);
            var earlier = Reduced(original);
            var later = Reduced(corners);
            Require(earlier.Faces.SequenceEqual(later.Faces) &&
                    earlier.Corners.Select(c => c.Position).SequenceEqual(later.Corners.Select(c => c.Position)),
                    $"Fitting the mineral or grass changed the ground mesh on {island.Seed}");
        }

        static void CheckSeedHeads(IIsland island, CoverSurvey survey, CoverScatter scatter)
        {
            CheckStandingGround(island);
            var atlas = (island as ILayeredIsland)?.Atlas;
            var visits = new Dictionary<int,Point>();
            if (atlas?.StandHistory != true)
            {
                Require(!scatter.All.Any(t => t.Planted && (PlantKind)(t.Part - Scans.Count) is PlantKind.Oat or PlantKind.Plume or PlantKind.Tussock),
                        $"New seed heads were retrofitted to an earlier chart on {island.Seed}");
                return;
            }
            int missed = 0;
            foreach (var r in WildlifeRoutes.For(island).Ranges)
            {
                int i = r.Colony.Food;
                if ((uint)i >= SurveyGrid.Count) continue;
                var crop = atlas.Regrowth[i];
                if (!CoverScatter.EatsGrass(r,crop)) continue;
                crop.Leaves = crop.Seeds = 0;
                Require(!CoverScatter.EatsGrass(r,crop) && crop.Herb == atlas.Regrowth[i].Herb,
                        $"An empty plant still supplied a meal at {i} on {island.Seed}");
                bool found = false;
                Point food = default;
                for (int tick = 0; tick < Rules.Day && r.Slots > 0; tick += Rules.Hz)
                    if (r.ObserveSlot(tick,0,out _,out var body) && body.Action == WildAction.Feed)
                    {
                        food = body.At;
                        found = true;
                        break;
                    }
                Require(found == r.TryFirstMeal(out var visit) && (!found || food.Distance(visit.At) < .001f),
                        $"The ordinary visit disagreed with the day on {island.Seed} for {r.Index} {r.Species.Name}, " +
                        $"slot0={found} meal={visit.Action} home={r.HomeStatus} end={r.Food.End} length={r.Food.Length:F2}");
                if (!found) { missed++; continue; }
                if (SurveyGrid.Index(island.Frame.ToGeographic(food)) == i) visits[i] = food;
            }
            var patches = new Dictionary<int,int>();
            var roots = new HashSet<Point>();
            var nearest = new Dictionary<int,float>();
            var tufts = new HashSet<Point>();
            int high = 0;
            foreach (var t in scatter.All)
            {
                if (!t.Planted) continue;
                var kind = (PlantKind)(t.Part - Scans.Count);
                if (kind is not (PlantKind.Oat or PlantKind.Plume or PlantKind.Tussock)) continue;
                var p = new Point(t.At.X,t.At.Z);
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(p));
                var crop = atlas.Regrowth[cell];
                var bed = survey.At(p);
                if (kind == PlantKind.Tussock)
                {
                    var form = FieldGuide.Plant(crop.Herb).Form;
                    float highLeaf = t.Size * CoverPlants.At(kind).Height;
                    Require(tufts.Add(p) && crop.Cover > 0 && form is GrowthForm.Grass or GrowthForm.TallGrass &&
                            RegionalCover.TakesRoot(atlas,cell,bed,crop.Herb) && !t.Visited &&
                            bed.Lane > 1.85f && highLeaf >= .179f &&
                            highLeaf <= 1.151f * RegionalCover.Leaves(bed,form == GrowthForm.TallGrass) &&
                            t.At.Y <= bed.Height + .005f && t.Reach <= 110,
                            $"An uprooted grass tuft at {p} on {island.Seed} ({cell}, {form}, {highLeaf:F2} m)");
                    continue;
                }
                if (kind == PlantKind.Plume) high++;
                patches.TryGetValue(cell, out int stems);
                patches[cell] = stems + 1;
                Require(atlas.StandHistory && roots.Add(p) && stems < 5 && crop.Seeds > 0 &&
                        FieldGuide.Plant(crop.Herb).Form == (kind == PlantKind.Oat ? GrowthForm.Grass : GrowthForm.TallGrass) &&
                        RegionalCover.TakesRoot(atlas,cell,bed,crop.Herb) && bed.Grain == 0 && bed.Lane > 1.7f &&
                        bed.Wear < .30f && t.At.Y <= bed.Height + .005f && !t.Visited,
                        $"A {kind} tussock lost its source at {p} on {island.Seed}");
                if (!visits.TryGetValue(cell,out var at)) continue;
                if (!nearest.TryGetValue(cell,out float previous) || previous > at.Distance(p))
                    nearest[cell] = at.Distance(p);
            }
            float reach = nearest.Count > 0 ? nearest.Values.Max() : 0;
            Require(reach < .361f,$"A tassel left the reachable meal by {reach:F2} m on {island.Seed}");
            Console.WriteLine($"island {island.Seed}: {tufts.Count} grass tufts, {patches.Count} seed patches, {roots.Count} roots, {high} plumes, {nearest.Count} food stops, " +
                              $"visitors up to {reach:F3} m from a root, {missed} missed meals on the island");
        }
    }
}
