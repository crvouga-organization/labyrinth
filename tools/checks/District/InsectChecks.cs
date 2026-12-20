using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // A sand bank has a narrow swale leading to water and a much
        // shallower ripple in the dry sand. Keep the survey fixed and
        // change only whether the animals use it.
        sealed class SandBank : Yard, IIsland, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            static readonly Point Pool = new Point(-132,156);
            static readonly Point Field = new Point(-172,128);

            internal SandBank(bool occupied, bool graded)
            {
                var land = new LandCell[SurveyGrid.Count];
                int water = SurveyGrid.Index(Pool);
                land[water] = new LandCell { Form = Landform.Pond, BedCm = 0, WaterCm = 21, Downstream = -1 };
                var homes = new Colony[2];
                var sites = new SiteRecord[6];
                void Track(int i, int species, Point goal)
                {
                    var animal = FieldGuide.Animal(species);
                    var root = goal-new Point(8,0);
                    int cell = SurveyGrid.Index(goal);
                    homes[i] = new Colony { Species = animal.Id, Home = animal.Home, Population = 2,
                        Cell = SurveyGrid.Index(root), Root = root, RangeMetres = 12,
                        Food = i == 1 ? cell : -1, Water = i == 0 ? cell : -1 };
                    sites[i*3] = new SiteRecord { Kind = Feature.Colony, At = root,
                        Subtype = animal.Id, Radius = .04f, Direction = new Point(1,0) };
                    for (int j = 0; j < 2; ++j)
                        sites[i*3+j+1] = new SiteRecord { Kind = Feature.Trail, Parent = i*3+1,
                            Subtype = (byte)(2-i), Source = cell, At = j == 0 ? root : goal };
                }
                var guide = Enumerable.Range(1,FieldGuide.AnimalCount).Select(FieldGuide.Animal).ToArray();
                Track(0,guide.First(a => a.Form == Creature.Bee && a.Home == Refuge.Burrow).Id,Pool);
                Track(1,guide.First(a => a.Form == Creature.Ant).Id,Field);
                var wild = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count],sites),homes);
                Atlas = new IslandAtlas(new LayerMap<LandCell>(land),null,null,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),null,null,occupied ? wild : null,
                    new LayerMap<TownCell>(new TownCell[SurveyGrid.Count]),graded);
            }

            Surface IIsland.Sample(Point at)
            {
                Point p = Frame.ToGeographic(at);
                if (Abs(p.Z-Pool.Z) < 6 && Abs(p.X-Pool.X) < 12)
                {
                    float y = Max(0,Min(1.2f,2*(Abs(p.Z-Pool.Z)-.24f)));
                    return new Surface(y,p.X > Pool.X-1 ? .21f : Harbor.Sea,.24f,.4f,0,0,0,default);
                }
                if (Abs(p.Z-Field.Z) < 6 && Abs(p.X-Field.X) < 12)
                {
                    float y = 1.2f+.006f*Cos(4.5f*(p.X-Field.X));
                    return new Surface(y,Harbor.Sea,.24f,.4f,0,0,0,default);
                }
                return base.Sample(at);
            }
        }

        static void CheckSmallCrossings()
        {
            foreach (bool graded in new[] { false, true })
            {
                var island = new SandBank(true,graded);
                var survey = new Workshop(island);
                var routes = new WildlifeRoutes(island);
                survey.SurveyRefuges(routes);
                var parts = survey.Landscape().ToArray();
                var ground = parts[0];
                var water = parts.Single(p => p.Group == 2);
                var bed = new CoastProbe(ground,default);
                var stage = new CoastProbe(water,default);
                var control = new Workshop(new SandBank(false,graded)).Landscape().First();
                var aside = new Point(5,14);
                int extra = (ground.Indices.Length-control.Indices.Length)/3;
                Require(extra <= 300, $"two small trails added {extra} terrain triangles");
                Require(routes.Ranges.Count == 2 && bed.Height(aside) == new CoastProbe(control,default).Height(aside),
                        "a drinking visit moved the distant lane");
                foreach (var r in routes.Ranges)
                {
                    bool bee = r.Species.Form == Creature.Bee;
                    var trail = bee ? r.Water : r.Food;
                    Require(trail.End == TrailEnd.Resource && trail.Length > 7.9f, "lost insect route");
                    foreach (var line in new[] { trail,trail.Inbound })
                    {
                        float loss = 0;
                        for (int j = 0; j <= 256; ++j)
                        {
                            line.At(line.Length*(j/256f),out var p,out _,out _);
                            float miss = p.Y-bed.Height(p.At);
                            loss = Max(loss,bee ? -miss : Abs(miss));
                        }
                        var last = line[line.Count-1];
                        float gap = bee ? last.Y-stage.Height(last.At)-WildTrail.Hover*r.Species.Length : 0;
                        Require(loss < .15f*r.Species.Length && Abs(gap) < .0005f,
                                $"{r.Species.Name} missed the bank by {loss*1000:F2} mm, stage by {gap*1000:F2} mm");
                    }
                }
            }
        }
    }
}
