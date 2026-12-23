using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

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

        // The pages too, for as long as nothing is written.
        internal void LetGo() { Clear(); pages.Clear(); current = null; }
    }

    internal sealed partial class Workshop
    {
        readonly MeshPages<Vertex> vertices = new MeshPages<Vertex>();
        readonly MeshPages<int> indices = new MeshPages<int>();
        readonly MeshPages<byte> flex = new MeshPages<byte>();
        readonly MeshPages<byte> leafCorners = new MeshPages<byte>();
        const int BucketBits = 17;
        readonly int[] corners = new int[1 << BucketBits];

        // After the largest mesh, or whoever cuts it has both in memory.
        internal void PutAway() { vertices.LetGo(); indices.LetGo(); flex.LetGo(); leafCorners.LetGo(); }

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

        // Only batches with growth need a wind channel. Project from the
        // attachment along the stem, leaving the foot and its seam fixed.
        void Bend(int first, V root, V direction, float length, float response)
        {
            if (first == vertices.Count) return;
            while (flex.Count < first) flex.Add(0);
            V axis = direction/length;
            for (int i = first; i < vertices.Count; i++)
            {
                ref readonly var v = ref vertices[i];
                float t = V.Dot(new V(v.X,v.Y,v.Z)-root,axis);
                flex.Add((byte)Byte(255*response*Rules.Ease(t)));
            }
        }

        // Every baked twig and every field tuft is an isolated quad. Keep
        // both ends of its lower edge on the root even under full wind.
        void WeightCards(int first, byte mask, float response)
        {
            byte wind = (byte)Byte(255*response);
            for (int i = first; i < vertices.Count; i += 4)
            {
                flex.Add(0); flex.Add(0); flex.Add(wind); flex.Add(wind);
                for (int j = 0; j < 4; j++) leafCorners.Add((byte)(mask+j));
            }
        }

        // Already indexed as two triangles per shoot. Never weld the same
        // location on different quads, which can have different masks.
        Chunk TakeCards(bool castsShadow) =>
            new Chunk(0,vertices.Take(),indices.Take(),flex.Take(),castsShadow,leafCorners.Take());

        internal Chunk Take(byte group = 0)
        {
            // The water lattice shares all corners at construction.
            if (group == 2) return new Chunk(group, vertices.Take(), indices.Take(), castsShadow: false);
            int[] faces = indices.Take();
            Array.Clear(corners, 0, corners.Length);
            int used = 0;
            bool weighted = flex.Count != 0;
            if (weighted) while (flex.Count < vertices.Count) flex.Add(0);
            // Reuse the scratch index pages as collision chains. A negative
            // entry refers to the first identical corner. The complete key
            // preserves hard edges, colour boundaries and material changes.
            for (int i = 0; i < vertices.Count; i++)
            {
                ref Vertex vertex = ref vertices[i];
                int slot = Bucket(vertex);
                int link = corners[slot];
                while (link != 0 && (!Same(vertices[link-1],vertex) ||
                       weighted && flex[link-1] != flex[i])) link = indices[link-1];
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
            // The fit still holds the occupied stage for each ground
            // corner. Carry it through compaction without a second survey.
            byte[] bank = null;
            if (stages != null && island is ILayeredIsland { Atlas: { JointedRock: true } })
            {
                bank = new byte[used];
                int next = 0;
                for (int i = 0; i < vertices.Count; ++i)
                {
                    if (indices[i] == int.MinValue) continue;
                    if (vertices[i].Material == Earth)
                    {
                        float level = i < stages.Count && stages[i] != float.MinValue ? stages[i] :
                            System.MathF.Max(Harbor.Sea,island.Sample(new Point(vertices[i].X,vertices[i].Z)).Water);
                        bank[next] = WaterFlow.Sounding(level-vertices[i].Y);
                    }
                    ++next;
                }
            }
            return Pack(0, faces, used, bank);
        }

        Chunk Pack(byte group, int[] faces, int used, byte[] bank = null)
        {
            if (used == vertices.Count)
            {
                indices.Clear();
                return new Chunk(group, vertices.Take(), faces, flex.Count == 0 ? null : flex.Take(), shadeMeshes, waterline: bank);
            }
            var packed = new Vertex[used];
            var weights = flex.Count == 0 ? null : new byte[used];
            int next = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                int link = indices[i];
                if (link == int.MinValue) continue;
                if (link < 0) indices[i] = indices[~link];
                else
                {
                    packed[next] = vertices[i];
                    if (weights != null) weights[next] = flex[i];
                    indices[i] = next++;
                }
            }
            for (int i = 0; i < faces.Length; i++) faces[i] = indices[faces[i]];
            vertices.Clear();
            indices.Clear();
            flex.Clear();
            return new Chunk(group, packed, faces, weights, shadeMeshes, waterline: bank);
        }
    }
}
