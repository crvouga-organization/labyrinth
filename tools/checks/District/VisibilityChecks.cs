using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector4;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Compare the multiset of complete oriented triangles, including UV
        // inputs, pigment and wind response. Index order can change at a cut.
        static int[] Faces(IEnumerable<Chunk> chunks, bool finish = false)
        {
            var result = new List<int>();
            foreach (var chunk in chunks)
            {
                var panels = finish ? DistrictPanels.Fit(chunk) : Array.Empty<byte>();
                for (int i = 0; i < chunk.Indices.Length; i += 3)
                {
                    var face = new HashCode();
                    for (int k = i; k < i + 3; k++)
                    {
                        int index = chunk.Indices[k];
                        face.AddBytes(MemoryMarshal.AsBytes(chunk.Vertices.AsSpan(index, 1)));
                        face.Add(chunk.LeafFlex.Length > 0 ? chunk.LeafFlex[index] : (byte)0);
                        if (panels.Length > 0) face.Add(panels[index]);
                        if (chunk.Waterline.Length > 0) face.Add(chunk.Waterline[index]);
                    }
                    result.Add(face.ToHashCode());
                }
            }
            result.Sort();
            return result.ToArray();
        }

        static V[] Lamps(IEnumerable<Chunk> groups)
        {
            var lamps = new List<V>();
            foreach (var group in groups)
            {
                Lantern lamp = default;
                void Record()
                {
                    if (lamp.Radius >= .04f)
                        lamps.Add(new V(lamp.Center.X,lamp.Center.Y,lamp.Center.Z,lamp.Radius));
                    lamp = default;
                }
                foreach (var v in group.Vertices)
                {
                    if (lamp.Lit && (v.Material != 5 || !lamp.Accepts(At(v)))) Record();
                    if (v.Material == 5) lamp.Extend(At(v));
                }
                if (lamp.Lit) Record();
            }
            return lamps.OrderBy(p => p.X).ThenBy(p => p.Z).ThenBy(p => p.Y).ThenBy(p => p.W).ToArray();
        }

        // Group whole addresses in the player before ordinary sectioning.
        // Compare the actual rendered corner stream with the single workshop
        // batch, including the grain selected from a complete panel and each
        // point light's volume (from which range and power are derived).
        static void StreetChecks(IIsland island, IngredientLibrary library, Chunk village)
        {
            var stock = new[] { village };
            // Creepers hang beside their street in a cut-out batch of their own.
            var streets = District.Build(island,library,groupByStreet: true).Skip(6)
                .TakeWhile(c => c.Group != 3).Where(c => c.LeafCorners.Length == 0)
                .SelectMany(District.VisibleSections).ToArray();
            Require(streets.Length >= 3 && streets.Length <= 7 &&
                    streets.All(c => c.Group == village.Group && c.CastsShadow == village.CastsShadow &&
                                c.LeafCorners.Length == 0 && !c.Bark),"street batch, movement or shadow changed");
            foreach (var street in streets) CheckMesh(street);
            Require(Faces(stock,true).SequenceEqual(Faces(streets,true)),"street cut through a panel or fitting");
            var expected = Lamps(stock);
            Require(expected.Length > 0 && expected.AsSpan().SequenceEqual(Lamps(streets)),
                    "street split a lamp or changed its reach");
            Console.WriteLine($"Village {streets.Length} sections with {expected.Length} lamps, " +
                $"largest {streets.Max(c => c.Vertices.Length)} vertices.");
        }

        static void CheckSections(Chunk[] chunks, IIsland island, IngredientLibrary library)
        {
            StreetChecks(island,library,chunks[6]);
            Require(chunks.Any(c => c.Flagstones?.Count > 0), "old paving lost before the meadow grew");
            int extra = 0, split = 0;
            foreach (var source in chunks)
            {
                var steps = District.VisibleSteps(source).ToArray();
                var parts = steps.Where(piece => piece != null).ToArray();
                if (parts.Length == 1)
                {
                    Require(ReferenceEquals(source, parts[0]), "copied unsplit district batch");
                    continue;
                }
                Require(steps[0] == null && steps.Length > 2 * parts.Length,
                    "a large visibility cut left no work breaks before upload");
                Require(parts.Length >= 2 && parts.Length <= 9 &&
                        (source.Group == 0 || source.Group == 2) &&
                        source.LeafCorners.Length == 0 && !source.Bark &&
                        !source.Vertices.Any(v => v.Material == 5), "split a lamp or moving prop");
                Require(parts.All(p => p.CastsShadow == source.CastsShadow && p.Group == source.Group) &&
                        Faces(new[] { source }).SequenceEqual(Faces(parts)), "culling changed surface or shadow");
                foreach (var part in parts) CheckMesh(part);
                if (source.Flagstones != null)
                {
                    // Browser geometry is released before the court is
                    // fitted. Cutting for culling must preserve each joint.
                    var empty = Array.Empty<(Point, Point)>();
                    var before = new CourtPaving(empty, new[] { source });
                    foreach (var part in parts) part.LetGo();
                    var after = new CourtPaving(empty, parts);
                    Require(parts.Sum(p => p.Flagstones?.Count ?? 0) == source.Flagstones.Count &&
                        before.Low.Distance(after.Low) == 0 && before.Width == after.Width && before.Height == after.Height &&
                        before.Stones.Any(b => b != 0) && before.Stones.SequenceEqual(after.Stones), "paving changed at a culling cut");
                }
                extra += parts.Length - 1;
                ++split;
            }
            Require(split >= 2 && extra <= 48, "missing or excessive culling sections");
            Console.WriteLine($"Spatial culling partitioned {split} district meshes, {extra} extra batches.");
        }
    }
}
