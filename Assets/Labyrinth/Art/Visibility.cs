using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    public static partial class District
    {
        // A single visible triangle used to submit an entire water sheet,
        // valley or ruin to the Web driver. Give the renderer real bounds to
        // cull. Cap the split at nine batches regardless of island diameter.
        // The broad outer bins also contain the sparse horizon geometry.
        public static IEnumerable<Chunk> VisibleSections(Chunk source)
        {
            const int minimumTriangles = 48000;
            if (source.Group == 1 || source.Group == 3 || source.Indices.Length < 3 * minimumTriangles ||
                source.LeafCorners.Length != 0 || source.Bark || source.PlantDetail)
            {
                yield return source;
                yield break;
            }
            var vertices = source.Vertices;
            var faces = source.Indices;
            float lowX = float.MaxValue, lowZ = float.MaxValue, highX = float.MinValue, highZ = float.MinValue;
            for (int i = 0; i < vertices.Length; ++i)
            {
                // Lanterns are grouped by consecutive glass corners on upload.
                // Preserve their order and keep every lamp on a single renderer.
                if (vertices[i].Material == 5) { yield return source; yield break; }
                lowX = Min(lowX, vertices[i].X); highX = Max(highX, vertices[i].X);
                lowZ = Min(lowZ, vertices[i].Z); highZ = Max(highZ, vertices[i].Z);
            }
            if (Max(highX - lowX, highZ - lowZ) < 48) { yield return source; yield break; }
            float cx = (lowX + highX) * .5f, cz = (lowZ + highZ) * .5f;
            float dx = Min(32, (highX - lowX) / 6), dz = Min(32, (highZ - lowZ) / 6);
            static int Band(float delta, float half) => delta < -half ? 0 : delta > half ? 2 : 1;
            var counts = new int[9];
            var owner = new byte[faces.Length / 3];
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                float x = (vertices[a].X + vertices[b].X + vertices[c].X) / 3;
                float z = (vertices[a].Z + vertices[b].Z + vertices[c].Z) / 3;
                int section = Band(x - cx, dx) + 3 * Band(z - cz, dz);
                counts[section] += 3;
                owner[i / 3] = (byte)section;
            }

            var bins = new int[counts.Length][];
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == faces.Length) { yield return source; yield break; }
                if (counts[i] != 0) bins[i] = new int[counts[i]];
                counts[i] = 0;
            }
            for (int i = 0; i < faces.Length; i += 3)
            {
                int group = owner[i / 3];
                int first = counts[group];
                var to = bins[group];
                to[first] = faces[i]; to[first + 1] = faces[i + 1]; to[first + 2] = faces[i + 2];
                counts[group] += 3;
            }
            // Reuse one lookup. Whole triangles, owners, normals and flex
            // stay intact even when an edge appears in two separate meshes.
            var lookup = new int[vertices.Length];
            List<(Point A, Point B, Point C)>[] paving = null;
            if (source.Flagstones != null)
            {
                paving = new List<(Point, Point, Point)>[bins.Length];
                foreach (var face in source.Flagstones)
                {
                    float x = (face.A.X + face.B.X + face.C.X) / 3;
                    float z = (face.A.Z + face.B.Z + face.C.Z) / 3;
                    int i = Band(x - cx, dx) + 3 * Band(z - cz, dz);
                    (paving[i] ??= new List<(Point, Point, Point)>()).Add(face);
                }
            }
            for (int k = 0; k < bins.Length; k++)
            {
                var section = bins[k];
                if (section == null) continue;
                int size = 0;
                foreach (int v in section)
                    if (lookup[v] == 0) lookup[v] = ++size;
                var corners = new Vertex[size];
                var flex = source.LeafFlex.Length == 0 ? null : new byte[size];
                var bank = source.Waterline.Length == 0 ? null : new byte[size];
                int next = 0;
                for (int i = 0; i < section.Length; i++)
                {
                    int v = section[i], id = lookup[v] - 1;
                    if (id == next)
                    {
                        corners[id] = vertices[v];
                        if (flex != null) flex[id] = source.LeafFlex[v];
                        if (bank != null) bank[id] = source.Waterline[v];
                        ++next;
                    }
                    section[i] = id;
                }
                Array.Clear(lookup, 0, lookup.Length);
                yield return new Chunk(source.Group, corners, section, flex, source.CastsShadow, waterline: bank)
                    { Quarry = source.Quarry, Flagstones = paving?[k] };
            }
        }
    }
}
