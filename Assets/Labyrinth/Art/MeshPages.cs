using System;
using System.Collections.Generic;

namespace Labyrinth.Art
{
    // The builder keeps its scratch pages for the duration of one island.
    // Growing a large batch never copies the earlier pages. Each completed
    // mesh owns its exact-sized arrays and remains usable after the next yield.
    internal sealed class MeshPages<T> where T : struct
    {
        const int Shift = 11, Size = 1 << Shift, Mask = Size - 1;
        readonly List<T[]> pages = new List<T[]>();
        T[] current;
        internal int Count { get; private set; }

        internal ref T this[int i] => ref pages[i >> Shift][i & Mask];

        internal void Add(T value)
        {
            int offset = Count & Mask;
            if (offset == 0) NextPage();
            current[offset] = value;
            Count++;
        }

        void NextPage()
        {
            int page = Count >> Shift;
            if (page == pages.Count) pages.Add(new T[Size]);
            current = pages[page];
        }

        internal T[] Take()
        {
            T[] array = new T[Count];
            for (int i = 0; i < Count; i += Size)
                Array.Copy(pages[i >> Shift], 0, array, i, Math.Min(Size, Count - i));
            Clear();
            return array;
        }

        internal void Clear() => Count = 0;
    }

    internal sealed partial class Workshop
    {
        readonly MeshPages<Vertex> vertices = new MeshPages<Vertex>();
        readonly MeshPages<int> indices = new MeshPages<int>();
        const int BucketBits = 17;
        readonly int[] corners = new int[1 << BucketBits];

        static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

        static int Bucket(in Vertex v)
        {
            unchecked
            {
                uint key = (uint)Bits(v.X)*73856093u ^ (uint)Bits(v.Y)*19349663u ^
                           (uint)Bits(v.Z)*83492791u ^ (uint)Bits(v.NX)*2654435761u;
                return (int)(key >> (32 - BucketBits));
            }
        }

        static bool Same(in Vertex a, in Vertex b) =>
            Bits(a.X) == Bits(b.X) && Bits(a.Y) == Bits(b.Y) && Bits(a.Z) == Bits(b.Z) &&
            Bits(a.NX) == Bits(b.NX) && Bits(a.NY) == Bits(b.NY) && Bits(a.NZ) == Bits(b.NZ) &&
            Bits(a.R) == Bits(b.R) && Bits(a.G) == Bits(b.G) && Bits(a.B) == Bits(b.B) &&
            Bits(a.Material) == Bits(b.Material);

        internal Chunk Take(byte group = 0)
        {
            // The water lattice shares all corners at construction.
            if (group == 2) return new Chunk(group, vertices.Take(), indices.Take());
            int[] faces = indices.Take();
            Array.Clear(corners, 0, corners.Length);
            int used = 0;
            // Reuse the scratch index pages as collision chains. A negative
            // entry refers to the first identical corner. The complete key
            // preserves hard edges, colour boundaries and material changes.
            for (int i = 0; i < vertices.Count; i++)
            {
                ref Vertex vertex = ref vertices[i];
                int slot = Bucket(vertex);
                int link = corners[slot];
                while (link != 0 && !Same(vertices[link-1],vertex)) link = indices[link-1];
                if (link != 0) indices.Add(-link);
                else
                {
                    indices.Add(corners[slot]);
                    corners[slot] = i + 1;
                    used++;
                }
            }
            return Pack(group, faces, used);
        }

        Chunk TakeGround()
        {
            // Deep seabed cells have no triangles. Their samples still feed
            // the shoreline and river, but the renderer needs no vertex there.
            int[] faces = indices.Take();
            for (int i = 0; i < vertices.Count; i++) indices.Add(int.MinValue);
            int used = 0;
            foreach (int i in faces)
            {
                if (indices[i] >= 0) continue;
                indices[i] = 0;
                used++;
            }
            return Pack(0, faces, used);
        }

        Chunk Pack(byte group, int[] faces, int used)
        {
            if (used == vertices.Count)
            {
                indices.Clear();
                return new Chunk(group, vertices.Take(), faces);
            }
            var packed = new Vertex[used];
            int next = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                int link = indices[i];
                if (link == int.MinValue) continue;
                if (link < 0) indices[i] = indices[~link];
                else
                {
                    packed[next] = vertices[i];
                    indices[i] = next++;
                }
            }
            for (int i = 0; i < faces.Length; i++) faces[i] = indices[faces[i]];
            vertices.Clear();
            indices.Clear();
            return new Chunk(group, packed, faces);
        }
    }
}
