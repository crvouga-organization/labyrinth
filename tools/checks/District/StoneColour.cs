using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Bright green slabs stood on the hills of seed 3. Their feet had
        // taken "how bare is the ground here" for the green of its colour.
        internal static void StoneColour()
        {
            const int turf = 7;
            static float Green(float r, float g, float b) => g / MathF.Max(1e-4f, r + g + b);
            static float Linear(float v) => v <= .04045f ? v / 12.92f : MathF.Pow((v + .055f) / 1.055f, 2.4f);
            var grass = new FrameFacts().Values[FrameFacts.Clad + turf];
            float limit = Green(grass.X, grass.Y, grass.Z);
            int outcrops = 0;
            // Seed 4 has a cave, whose walls lie in the same mesh.
            foreach (ulong seed in new ulong[] { 3, 4, 7, 21, 40 })
            {
                var island = Surveyor.Survey(seed, 1, null, default);
                var art = new Workshop(island);
                var ground = art.Landscape().ToArray()[0];
                var rock = art.WildGround().First();
                CheckMesh(rock);
                var sites = island.Atlas.Land.Sites;
                var exposed = Enumerable.Range(0, sites.Count).Where(i => sites[i].Kind is Feature.Boulder or Feature.Outcrop && island.Atlas.Exposed(i))
                    .Select(i => sites[i].Kind).ToArray();
                Require(exposed.Length > 0, $"no stone to look at on seed {seed}");
                outcrops += exposed.Count(k => k == Feature.Outcrop);
                float most = 0;
                foreach (ref readonly var v in rock.Vertices.AsSpan())
                {
                    float green = Green(Linear(v.R), Linear(v.G), Linear(v.B));
                    most = MathF.Max(most, green);
                    Require(Finishes.Family((int)v.Material) == 0 && green < .94f * limit,
                        $"stone as green as turf on seed {seed} at {v.X:F1},{v.Z:F1}: {v.R:F2} {v.G:F2} {v.B:F2}, material {v.Material}");
                    // The earth over the mouth of a cave is the one thing here that is no stone.
                    if ((int)v.Material == Finishes.SoilClad) continue;
                    Require(new DistrictCorner(v, null, 0, false, quarry: Finishes.Quarry(rock.Quarry)).Pigment == Finishes.Cliff + 1,
                        $"one rock in two scans on seed {seed} at {v.X:F1},{v.Z:F1}");
                }
                // The other way round, paint in the ground's facts tilled the
                // old roads and the mouths of caves. Only a farm is tilled.
                int tilled = 0;
                foreach (ref readonly var v in ground.Vertices.AsSpan())
                {
                    if (v.B < .02f) continue;
                    tilled++;
                    Require(Farmstead.Cultivated(island, new Point(v.X, v.Z), 6), $"tilled soil far from any farm on seed {seed} at {v.X:F1},{v.Z:F1}");
                }
                Console.WriteLine($"Stone of seed {seed}: {exposed.Count(k => k == Feature.Outcrop)} outcrops and {exposed.Count(k => k == Feature.Boulder)} boulders, " +
                    $"first a {exposed[0]}, green at most {most:F3} where turf has {limit:F3}, {tilled} tilled corners, all on the farm.");
            }
            Require(outcrops > 0, "no outcrop to look at on any seed");
        }
    }
}
