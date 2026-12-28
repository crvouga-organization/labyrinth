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
            foreach (var part in VisibleSteps(source))
                if (part != null) yield return part;
        }

        // Only a complete section can go to the renderer. Null returns
        // the loading budget to the browser between blocks of work.
        public static IEnumerable<Chunk> VisibleSteps(Chunk source)
        {
            const int batch = 32768;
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
            for (int from = 0; from < vertices.Length; from += batch)
            {
                int end = Math.Min(from + batch, vertices.Length);
                if (!Bounds(vertices, from, end, ref lowX, ref lowZ, ref highX, ref highZ))
                {
                    yield return source;
                    yield break;
                }
                yield return null;
            }
            if (Max(highX - lowX, highZ - lowZ) < 48) { yield return source; yield break; }
            float cx = (lowX + highX) * .5f, cz = (lowZ + highZ) * .5f;
            float dx = Min(32, (highX - lowX) / 6), dz = Min(32, (highZ - lowZ) / 6);
            static int Band(float delta, float half) => delta < -half ? 0 : delta > half ? 2 : 1;
            var counts = new int[9];
            var owner = new byte[faces.Length / 3];
            for (int from = 0; from < faces.Length; from += 3 * batch)
            {
                int end = Math.Min(from + 3 * batch, faces.Length);
                CountFaces(vertices, faces, from, end, cx, cz, dx, dz, counts, owner);
                yield return null;
            }
            var bins = new int[counts.Length][];
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == faces.Length) { yield return source; yield break; }
                if (counts[i] != 0) bins[i] = new int[counts[i]];
                counts[i] = 0;
            }
            for (int from = 0; from < faces.Length; from += 3 * batch)
            {
                int end = Math.Min(from + 3 * batch, faces.Length);
                Place(faces, from, end, bins, counts, owner);
                yield return null;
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
            // Give each section its own range of corner numbers. A
            // previous number then reads as empty without clearing the
            // entire island's lookup after each section.
            int start = 0;
            for (int k = 0; k < bins.Length; k++)
            {
                var section = bins[k];
                if (section == null) continue;
                int limit = start;
                for (int from = 0; from < section.Length; from += 3 * batch)
                {
                    int end = Math.Min(from + 3 * batch, section.Length);
                    limit = Index(section, from, end, lookup, start, limit);
                    yield return null;
                }
                int size = limit - start;
                var corners = new Vertex[size];
                var flex = source.LeafFlex.Length == 0 ? null : new byte[size];
                var bank = source.Waterline.Length == 0 ? null : new byte[size];
                int next = 0;
                for (int from = 0; from < section.Length; from += 3 * batch)
                {
                    int end = Math.Min(from + 3 * batch, section.Length);
                    next = CopySection(source, section, from, end, lookup, start, corners, flex, bank, next);
                    yield return null;
                }
                start = limit;
                yield return new Chunk(source.Group, corners, section, flex, source.CastsShadow, waterline: bank)
                    { Quarry = source.Quarry, Flagstones = paving?[k] };
            }

            static bool Bounds(Vertex[] vertices, int from, int end,
                               ref float lowX, ref float lowZ, ref float highX, ref float highZ)
            {
                for (int i = from; i < end; ++i)
                {
                    // Lanterns are grouped by consecutive glass corners on upload.
                    // Preserve their order and keep every lamp on a single renderer.
                    if (vertices[i].Material == 5) return false;
                    lowX = Min(lowX, vertices[i].X); highX = Max(highX, vertices[i].X);
                    lowZ = Min(lowZ, vertices[i].Z); highZ = Max(highZ, vertices[i].Z);
                }
                return true;
            }

            static void CountFaces(Vertex[] vertices, int[] faces, int from, int end, float cx, float cz,
                                   float dx, float dz, int[] counts, byte[] owner)
            {
                for (int i = from; i < end; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    float x = (vertices[a].X + vertices[b].X + vertices[c].X) / 3;
                    float z = (vertices[a].Z + vertices[b].Z + vertices[c].Z) / 3;
                    int section = Band(x - cx, dx) + 3 * Band(z - cz, dz);
                    counts[section] += 3;
                    owner[i / 3] = (byte)section;
                }
            }

            static void Place(int[] faces, int from, int end, int[][] bins, int[] counts, byte[] owner)
            {
                for (int i = from; i < end; i += 3)
                {
                    int group = owner[i / 3];
                    int first = counts[group];
                    var to = bins[group];
                    to[first] = faces[i]; to[first + 1] = faces[i + 1]; to[first + 2] = faces[i + 2];
                    counts[group] += 3;
                }
            }

            static int Index(int[] section, int from, int end, int[] lookup, int start, int limit)
            {
                for (int i = from; i < end; i++)
                {
                    int v = section[i];
                    if (lookup[v] <= start) lookup[v] = ++limit;
                }
                return limit;
            }

            static int CopySection(Chunk source, int[] section, int from, int end, int[] lookup, int start,
                                   Vertex[] corners, byte[] flex, byte[] bank, int next)
            {
                for (int i = from; i < end; i++)
                {
                    int v = section[i], id = lookup[v] - start - 1;
                    if (id == next)
                    {
                        corners[id] = source.Vertices[v];
                        if (flex != null) flex[id] = source.LeafFlex[v];
                        if (bank != null) bank[id] = source.Waterline[v];
                        ++next;
                    }
                    section[i] = id;
                }
                return next;
            }
        }
    }
}
