using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        internal static void CheckRefuges(IIsland island, WildRange source, WildRange branch)
        {
            var art = new Workshop(island);
            var forms = new HashSet<Refuge>();
            int max = 0, signs = 0;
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
                    var d = new V(v.X, v.Y, v.Z) - origin;
                    low = MathF.Min(low, d.Length());
                    Require(d.Length() < .53f + 3 * site.Radius, "detached animal structure");
                }
                Require(low < .02f + .7f * site.Radius && triangles <= 140, "unsupported or overbuilt shelter");
                art.HomeSign(r, origin, up, 0);
                Require(Same(fit, art.Take()), "neighbour order changed an animal shelter");
            }
            Require(forms.Count == (int)Refuge.Hollow, "missing refuge family");
            Console.WriteLine($"{forms.Count} refuge types, {signs} fitted signs plus integral roosts and hollows, max {max} triangles");
        }
    }
}
