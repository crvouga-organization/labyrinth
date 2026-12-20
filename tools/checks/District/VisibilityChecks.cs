using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Compare the multiset of complete oriented triangles, including UV
        // inputs, pigment and wind response. Index order can change at a cut.
        static int[] Faces(IEnumerable<Chunk> chunks)
        {
            var result = new List<int>();
            foreach (var chunk in chunks)
            {
                for (int i = 0; i < chunk.Indices.Length; i += 3)
                {
                    var face = new HashCode();
                    for (int k = i; k < i + 3; k++)
                    {
                        int index = chunk.Indices[k];
                        face.AddBytes(MemoryMarshal.AsBytes(chunk.Vertices.AsSpan(index, 1)));
                        if (chunk.LeafFlex.Length > 0) face.Add(chunk.LeafFlex[index]);
                    }
                    result.Add(face.ToHashCode());
                }
            }
            result.Sort();
            return result.ToArray();
        }

        static void CheckSections(Chunk[] chunks)
        {
            int extra = 0, split = 0;
            foreach (var source in chunks)
            {
                var parts = District.VisibleSections(source).ToArray();
                if (parts.Length == 1)
                {
                    Require(ReferenceEquals(source, parts[0]), "copied unsplit district batch");
                    continue;
                }
                Require(parts.Length >= 2 && parts.Length <= 9 &&
                        (source.Group == 0 || source.Group == 2) &&
                        source.LeafCorners.Length == 0 && !source.Bark &&
                        !source.Vertices.Any(v => v.Material == 5), "split a lamp or moving prop");
                Require(parts.All(p => p.CastsShadow == source.CastsShadow && p.Group == source.Group) &&
                        Faces(new[] { source }).SequenceEqual(Faces(parts)), "culling changed surface or shadow");
                foreach (var part in parts) CheckMesh(part);
                extra += parts.Length - 1;
                ++split;
            }
            Require(split >= 2 && extra <= 48, "missing or excessive culling sections");
            Console.WriteLine($"Spatial culling partitioned {split} district meshes, {extra} extra batches.");
        }
    }
}
