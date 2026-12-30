using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // A builder shares scratch pages between the batches for one island.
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

        internal T[] Take() => Take(Count);

        internal T[] Take(int count) => Take(new T[count]);

        // Give the first array.Length items to the next owner. Reuse
        // an exact-size buffer when its previous work is finished.
        internal T[] Take(T[] array)
        {
            int count = array.Length;
            if (count > Count) throw new ArgumentOutOfRangeException(nameof(array));
            for (int i = 0; i < count; i += Size)
                Array.Copy(pages[i >> Shift], 0, array, i, Math.Min(Size, count - i));
            Clear();
            return array;
        }

        internal void Clear() => Count = 0;

        internal int Capacity => pages.Count << Shift;

        // Trim only empty scratch storage. A finished mesh owns its copy.
        internal void Retain(int items)
        {
            if (Count != 0 || items < 0) throw new InvalidOperationException();
            if (items >= Capacity) return;
            int keep = (items + Mask) >> Shift;
            pages.RemoveRange(keep, pages.Count - keep);
            current = null;
        }
    }

    internal sealed partial class Workshop
    {
        readonly MeshPages<Vertex> vertices = new MeshPages<Vertex>();
        readonly MeshPages<int> indices = new MeshPages<int>();
        readonly MeshPages<byte> flex = new MeshPages<byte>();
        readonly MeshPages<byte> leafCorners = new MeshPages<byte>();
        int[] slots = Array.Empty<int>();

        static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

        static int Bucket(in Vertex v)
        {
            unchecked
            {
                uint key = (uint)Bits(v.X)*73856093u ^ (uint)Bits(v.Y)*19349663u ^
                           (uint)Bits(v.Z)*83492791u ^ (uint)Bits(v.NX)*2654435761u ^
                           (uint)Bits(v.NY)*2016143423u ^ (uint)Bits(v.NZ)*3266489917u;
                return (int)(key ^ (key >> 16));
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

        // Keep the first complete corner, including hard edges, wind
        // response, tint and signed zeroes. Leave at least half the slots
        // free even for a wall with very few repeated corners.
        int[] PrepareWeld(out bool weighted, out int mask)
        {
            var faces = indices.Take();
            weighted = flex.Count != 0;
            if (weighted) while (flex.Count < vertices.Count) flex.Add(0);
            int size = 256;
            while (size / 2 < vertices.Count) size = checked(size * 2);
            ClearSlots(size);
            mask = size - 1;
            return faces;
        }

        int Weld(int first, int end, int used, int mask, bool weighted)
        {
            for (int i = first; i < end; i++)
            {
                ref readonly var v = ref vertices[i];
                int bucket = Bucket(v) & mask;
                while (true)
                {
                    int other = slots[bucket] - 1;
                    if (other < 0)
                    {
                        if (used != i)
                        {
                            vertices[used] = v;
                            if (weighted) flex[used] = flex[i];
                        }
                        indices.Add(used);
                        slots[bucket] = ++used;
                        break;
                    }
                    if (Same(vertices[other], v) && (!weighted || flex[other] == flex[i]))
                    {
                        indices.Add(other);
                        break;
                    }
                    bucket = (bucket + 1) & mask;
                }
            }
            return used;
        }

        Chunk FinishWeld(byte group, int[] faces, int used, bool weighted)
        {
            if (used != vertices.Count)
                for (int i = 0; i < faces.Length; i++) faces[i] = indices[faces[i]];
            indices.Clear();
            return new Chunk(group, vertices.Take(used), faces, weighted ? flex.Take(used) : null, shadeMeshes);
        }

        internal Chunk Take(byte group = 0)
        {
            if (group == 2) return new Chunk(group, vertices.Take(), indices.Take(), castsShadow: false);
            int[] faces = PrepareWeld(out bool weighted, out int mask);
            int used = Weld(0, vertices.Count, 0, mask, weighted);
            return FinishWeld(group, faces, used, weighted);
        }

        // A whole workshop batch shares this index. Interruption must
        // leave the same first owner even across a page or a frame boundary.
        internal IEnumerable<Chunk> WeldSteps()
        {
            int[] faces = PrepareWeld(out bool weighted, out int mask);
            int used = 0;
            const int batch = 16384;
            for (int i = 0; i < vertices.Count; i += batch)
            {
                used = Weld(i, Math.Min(vertices.Count, i + batch), used, mask, weighted);
                yield return null;
            }
            yield return FinishWeld(0, faces, used, weighted);
        }

        void ClearSlots(int size)
        {
            if (slots.Length < size) slots = new int[size];
            else Array.Clear(slots, 0, size);
        }

        IEnumerable<Chunk> GroundSteps(int samples)
        {
            // Deep samples still feed the water sheet even when there are
            // no triangles. Reuse the weld table to mark the ones we draw.
            const int batch = 32768;
            int[] faces = indices.Take();
            // Keep enough pages for one unwelded quad per grid sample
            // (four corners and six indices). Later batches reuse those
            // pages, but do not need all of the ground subdivision.
            indices.Retain(6 * samples);
            yield return null;
            ClearSlots(vertices.Count);
            int used = 0;
            for (int from = 0; from < faces.Length; from += 3 * batch)
            {
                int end = Math.Min(from + 3 * batch, faces.Length);
                for (int f = from; f < end; f++)
                {
                    int i = faces[f];
                    if (slots[i] != 0) continue;
                    slots[i] = 1;
                    used++;
                }
                yield return null;
            }
            // Keep the original corner order. Read the water stage before
            // renumbering so duplicated banks still use their own sample.
            var packed = new Vertex[used];
            byte[] bank = stages != null && island is ILayeredIsland { Atlas: { JointedRock: true } }
                ? new byte[used] : null;
            int next = 0;
            for (int from = 0; from < vertices.Count; from += batch)
            {
                next = PackGround(packed, bank, from, Math.Min(from + batch, vertices.Count), next);
                yield return null;
            }
            if (used != vertices.Count)
                for (int from = 0; from < faces.Length; from += 3 * batch)
                {
                    int end = Math.Min(from + 3 * batch, faces.Length);
                    for (int i = from; i < end; i++) faces[i] = slots[faces[i]];
                    yield return null;
                }
            vertices.Clear();
            vertices.Retain(4 * samples);
            yield return new Chunk(0, packed, faces, castsShadow: shadeMeshes, waterline: bank);
        }

        int PackGround(Vertex[] packed, byte[] bank, int first, int end, int next)
        {
            for (int i = first; i < end; i++)
            {
                if (slots[i] == 0) continue;
                ref readonly var v = ref vertices[i];
                packed[next] = v;
                slots[i] = next;
                if (bank != null && v.Material == Earth)
                {
                    float level = i < stages.Count && stages[i] != float.MinValue ? stages[i] :
                        System.MathF.Max(Harbor.Sea,island.Sample(new Point(v.X,v.Z)).Water);
                    bank[next] = WaterFlow.Sounding(level-v.Y);
                }
                next++;
            }
            return next;
        }
    }
}
