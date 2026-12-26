using System;
using System.Collections.Generic;
using System.Linq;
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

            foreach (var kind in new[] { PlantKind.Oat, PlantKind.Plume })
            {
                Require(!CoverPlants.At(kind).Casts,"Meadow grass was batched into the shadow atlas");
                for (int level = 0; level < 2; level++)
                {
                    CoverPlants.Build(kind,level,out var points,out var faces);
                    Require(faces.Length <= 3 * (level == 0 ? 48 : 8) &&
                            points.All(p => p.Skin == 128 && p.Phase == points[0].Phase) &&
                            points.Min(p => p.Y) < 0 && points.Max(p => p.Sway) > 0,
                            $"A {kind} tussock lost its roots, shared bend or surface budget");
                }
            }
        }

        static void CheckSeedHeads(IIsland island, CoverSurvey survey, CoverScatter scatter)
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            var visits = new Dictionary<int,Point>();
            if (atlas?.StandHistory != true)
            {
                Require(!scatter.All.Any(t => t.Planted && (PlantKind)(t.Part - Scans.Count) is PlantKind.Oat or PlantKind.Plume),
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
            int high = 0;
            foreach (var t in scatter.All)
            {
                if (!t.Planted) continue;
                var kind = (PlantKind)(t.Part - Scans.Count);
                if (kind is not (PlantKind.Oat or PlantKind.Plume)) continue;
                var p = new Point(t.At.X,t.At.Z);
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(p));
                var crop = atlas.Regrowth[cell];
                var bed = survey.At(p);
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
            Console.WriteLine($"island {island.Seed}: {patches.Count} seed patches, {roots.Count} roots, {high} plumes, {nearest.Count} food stops, " +
                              $"visitors up to {reach:F3} m from a root, {missed} missed meals on the island");
        }
    }
}
