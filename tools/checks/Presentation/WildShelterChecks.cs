using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void CheckReed(Geography frame)
        {
            var beam = new HistoricalSlab(new SiteRecord { Kind = Feature.Bridge, At = frame.Origin,
                Direction = new Point(0, 1), Radius = .8f, Subtype = 8, Height = .28f, Y = .6f }, frame);
            // The blade enters the shade part way up. A second blade
            // grows clear of the stone despite starting at the same foot.
            var side = new V(beam.Along.Z, 0, -beam.Along.X);
            var root = side * .47f;
            var high = V.UnitY * .405f;
            var tip = high + side * .37f;
            var clear = high + side * .57f;
            V whole = clear;
            Require(Workshop.UnderSpan(beam, root, ref tip) &&
                    tip.Y < beam.Bottom && tip.Y > beam.Bottom - .03f &&
                    V.Cross(tip - root, high - side * .1f).Length() < .0001f &&
                    Workshop.UnderSpan(beam, root, ref clear) && clear == whole,
                    "an underpass cut the reed bed or stunted an unobstructed blade");
        }

        internal static void CheckRefuges(IIsland island, WildRange source, WildRange branch)
        {
            var art = new Workshop(island);
            CheckReed(island.Frame);
            var forms = new HashSet<Refuge>();
            int max = 0, signs = 0, soils = 0;
            for (int i = 1; i <= FieldGuide.AnimalCount; ++i)
            {
                AnimalSpecies species = FieldGuide.Animal(i);
                bool tree = WildRange.Flies(species.Form) && (species.Habitat & Rooting.Tree) != 0;
                var at = tree ? branch : source;
                var colony = at.Colony;
                colony.Species = species.Id;
                colony.Home = species.Home;
                colony.Population = 73;
                var site = at.Site;
                site.Radius = MathF.Max(.04f, .65f * species.Length);
                var r = new WildRange(0, colony, site, species, at.Facing, at.Food, at.Water, TrailEnd.Resource);
                V up = tree ? V.UnitY : V.Normalize(new V(.13f, 1, -.064f));
                var p = r.Food[0];
                var origin = new V(p.At.X, p.Y, p.At.Z);
                art.HomeSign(r, origin, up, 0);
                forms.Add(colony.Home);
                if (colony.Home == Refuge.Roost || tree && colony.Home == Refuge.Hollow)
                {
                    Require(!art.HasMesh, "detached roost or hollow through a supporting limb");
                    continue;
                }
                Require(art.HasMesh, "missing refuge for " + species.Name);
                var fit = art.Take();
                CheckMesh(fit);
                if (species.Home == Refuge.Nest && species.Form != Creature.Ant)
                    CheckCup(fit, r, origin);
                ++signs;
                int triangles = fit.Indices.Length / 3;
                max = Math.Max(max, triangles);
                float low = float.MaxValue;
                foreach (var v in fit.Vertices)
                {
                    Require(v.Material != 7, "A shelter selected the terrain shader for the whole bed");
                    if (v.Material == Finishes.DugSoil)
                    {
                        var corner = new DistrictCorner(v,null,0,false,bark:true,meadow:true);
                        Require(corner.Material == 0 && corner.Pigment == (byte)Skin.Soil + 1 &&
                                corner.Wheel == 0 && corner.Detail == 0, "Loose earth sampled the water or bark");
                        ++soils;
                    }
                    var d = new V(v.X, v.Y, v.Z) - origin;
                    low = MathF.Min(low, d.Length());
                    Require(d.Length() < .53f + 3 * site.Radius, "detached animal structure");
                }
                Require(low < .02f + .7f * site.Radius && triangles <= 140, "unsupported or overbuilt shelter");
                art.HomeSign(r, origin, up, 0);
                Require(Same(fit, art.Take()), "neighbour order changed an animal shelter");
            }
            Require(soils > 0, "No excavated lip was checked");
            Require(forms.Count == (int)Refuge.Hollow, "missing refuge family");
            Console.WriteLine($"{forms.Count} refuge types, {signs} fitted signs plus integral roosts and hollows, max {max} triangles");
        }
    }
}
