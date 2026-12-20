using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Height of the actual supporting face under each vertex. Looking
        // only at the branch centre misses air under separated claws.
        static float ReliefAt(Chunk mesh, V foot, bool underside, float ceiling)
        {
            float high = float.NegativeInfinity;
            for (int k = 0; k < mesh.Indices.Length; k += 3)
            {
                V a = At(mesh.Vertices[mesh.Indices[k]]);
                V b = At(mesh.Vertices[mesh.Indices[k+1]]) - a;
                V c = At(mesh.Vertices[mesh.Indices[k+2]]) - a;
                float d = b.X*c.Z - b.Z*c.X;
                if (underside ? d < 1e-10f : d > -1e-10f) continue;
                V delta = foot - a;
                float u = (delta.X*c.Z - delta.Z*c.X)/d;
                float v = (delta.Z*b.X - delta.X*b.Z)/d;
                if (u < -.0002f || v < -.0002f || u+v > 1.0002f) continue;
                float y = a.Y + u*b.Y + v*c.Y;
                float above = underside ? foot.Y-y : y-foot.Y;
                if (above < ceiling) high = Max(high, above);
            }
            return high;
        }

        static void CheckCup(Chunk cup, WildRange r, V origin)
        {
            foreach (bool detail in new[] { false, true })
            {
                var body = new WildBody(r.Species, detail);
                var frame = new AnimalSkin.Frame[body.Coat.Length];
                for (int i = 0; i < 4; ++i)
                {
                    var facing = Point.Forward(r.Facing.Yaw+i*1.17f);
                    var pose = new WildPose(r.Food[0].At, origin.Y, facing, 0, 0, 0,
                                            WildAction.Rest, r.Food[0].Support, 0);
                    body.Pose(pose, i*.57f, 0, frame);
                    int touches = 0;
                    foreach (var v in frame)
                    {
                        if (v.At.Y-origin.Y > .31f*r.Species.Length) continue;
                        float cover = ReliefAt(cup, v.At, false, float.PositiveInfinity);
                        Require(cover <= .0001f, r.Species.Name + " through nest lining");
                        if (Abs(v.At.Y-origin.Y) > .0001f) continue;
                        Require(cover >= -.0001f, r.Species.Name + " misses its nest");
                        ++touches;
                    }
                    Require(touches >= 2, r.Species.Name + " has an unplanted foot");
                }
            }
        }

        // Change the first tree from a heron nest to an owl hollow.
        // Keep the same stand, the support and a separate bat roost.
        sealed class Rookery : Yard, IIsland, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            IReadOnlyList<Stem> IIsland.Trees => stems;
            readonly List<Stem> stems = new List<Stem>();

            public Rookery(Nursery stand, bool hollow)
            {
                var atlas = stand.Atlas;
                var homes = new List<Colony>();
                var events = new List<SiteRecord>();
                var birds = Enumerable.Range(1,FieldGuide.AnimalCount).Select(i => FieldGuide.Animal(i)).ToArray();
                foreach (var tree in atlas.Regrowth.Sites)
                {
                    if (tree.Kind != Feature.Tree) continue;
                    // Mount the surveyed geographic root exactly as an installed tree.
                    stems.Add(new Stem(Frame.ToWorld(tree.At),tree.Height,1));
                    var animal = homes.Count == 0 ?
                        birds.First(s => hollow ? s.Form == Creature.Owl :
                                              s.Form == Creature.Waterbird && s.Activity == Behaviour.Fish) :
                        birds.First(s => s.Form == Creature.Bat);
                    Point food = tree.At + new Point(5, 0);
                    int cell = SurveyGrid.Index(food), parent = events.Count+1;
                    homes.Add(new Colony { Species = animal.Id, Population = 1, Home = animal.Home,
                        Cell = tree.Cell, Root = tree.At, Food = cell, Water = -1, RangeMetres = 20 });
                    events.Add(new SiteRecord { Kind = Feature.Colony, At = tree.At, Subtype = animal.Id,
                        Direction = tree.Direction, Radius = .65f*animal.Length });
                    foreach (Point at in new[] { tree.At, food })
                        events.Add(new SiteRecord { Kind = Feature.Trail, Subtype = 1, At = at,
                            Parent = parent, Source = cell });
                }
                var map = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count],events.ToArray()),
                                        homes.ToArray());
                Atlas = new IslandAtlas(atlas.Land,atlas.Plants,atlas.Animals,atlas.Ancients,atlas.Ruins,
                                        atlas.Regrowth,map,atlas.Town);
            }
        }

        static void CheckForks(Nursery empty, IngredientLibrary library)
        {
            var parts = new DistrictParts(library);
            Workshop Fit(bool hollow, out IReadOnlyList<WildRange> ranges)
            {
                var stand = new Rookery(empty,hollow);
                var routes = new WildlifeRoutes(stand);
                var forest = new Workshop(stand,parts);
                forest.SurveyRefuges(routes);
                _ = forest.Landscape().ToArray();
                ranges = routes.Ranges;
                return forest;
            }
            var art = Fit(true,out var occupied);
            var prior = Fit(false,out var before);
            Require(occupied.Count == 2 && before.Count == 2, "missing occupied fork");
            foreach (var r in occupied)
            {
                var p = r.Food[0];
                bool inverted = r.Species.Form == Creature.Bat;
                int tile = SurveyGrid.Owner(r.Colony.Root);
                Chunk Bark() => art.PlantBed(tile).Single(c => c.Bark);
                var bark = Bark();
                CheckMesh(bark);
                var control = prior.PlantBed(tile).Single(c => c.Bark);
                var baseline = before[r.Index].Food[0];
                Require(baseline.At.Equals(p.At) && baseline.Y == p.Y && Same(bark,control) == inverted,
                        "hollow missed the limb, shifted the support or disturbed a separate tree");
                Require(r.HomeStatus == TrailEnd.Resource && p.Support == WildSupport.Perch &&
                        bark.Indices.Length < 3*160, $"{r.Species.Name} lost or exceeded its branch budget");
                bool away = false, returned = false;
                for (int tick = 0; tick < Rules.Day; ++tick)
                {
                    r.Observe(tick, 0, out var pose);
                    away |= pose.At.Distance(p.At) > 1;
                    if (!away || pose.Support != WildSupport.Perch || !pose.At.Equals(p.At)) continue;
                    returned = true;
                    break;
                }
                Require(away && returned && Same(bark, Bark()), "branch moved during a visit");
                var support = new V(p.At.X,p.Y,p.At.Z);
                if (!inverted)
                {
                    // Substituting a bare hollow for a lined nest moves
                    // the upper bark by the depth of the bedding only.
                    var bedding = new Workshop(empty);
                    var heron = before[r.Index];
                    bedding.HomeSign(heron, support, V.UnitY, 0);
                    var cup = bedding.Take();
                    float depth = ReliefAt(cup, support, true, 1);
                    float bearing = ReliefAt(control, support, false, .002f);
                    Require(depth > .005f && Abs(depth + bearing) < .0001f &&
                            Abs(ReliefAt(cup, support, false, .002f)) < .0001f,
                            "branch through the nest lining or air under the bed");
                    CheckCup(cup, heron, support);
                }
                Require(Abs(ReliefAt(bark,support,inverted,r.Species.Length*1.2f)) < .0001f,
                        "missing or obstructed bearing");
                foreach (bool detail in new[] { false, true })
                {
                    var body = new WildBody(r.Species,detail);
                    var frame = new AnimalSkin.Frame[body.Coat.Length];
                    var pose = new WildPose(p.At,p.Y,r.Facing,0,0,0,WildAction.Rest,p.Support,0,inverted ? 1 : 0);
                    body.Pose(pose,0,0,frame);
                    bool left = false, right = false;
                    foreach (var v in frame)
                    {
                        float h = Abs(v.At.Y-p.Y);
                        if (h > .0001f) continue;
                        float bearing = ReliefAt(bark,v.At,inverted,r.Species.Length*.5f);
                        Require(Abs(bearing) < .0001f, r.Species.Name + " missed its bearing");
                        var step = new Point(v.At.X,v.At.Z) - p.At;
                        left |= step.Dot(r.Facing.Right) < 0;
                        right |= step.Dot(r.Facing.Right) > 0;
                    }
                    Require(left && right, "one foot did not reach the fork");
                }
            }
        }
    }
}
